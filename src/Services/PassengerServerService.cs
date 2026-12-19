using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Covenant.Models;
using QRCoder;

namespace Covenant.Services;

public sealed class PassengerServerService : IDisposable
{
    private const int DefaultPort = 47821;
    private const byte VK_OEM_PLUS = 0xBB;  // = / +
    private const byte VK_OEM_MINUS = 0xBD; // -

    private readonly Func<string> _getStationName;
    private readonly Func<bool> _isGameRunning;
    private readonly Func<IReadOnlyList<PortDefinition>> _getPorts;
    private readonly Func<IReadOnlyList<TrackItem>> _getTracks;
    private readonly Func<IntPtr> _getGameHwnd;

    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private string _token = GenerateToken();
    private string _localIp = "127.0.0.1";
    private string _activeSource = "local";

    public bool IsRunning => _listener != null;
    public int Port { get; private set; } = DefaultPort;
    public string AccessUrl => $"http://{_localIp}:{Port}/?t={_token}";

    public PassengerServerService(
        Func<string> getStationName,
        Func<bool> isGameRunning,
        Func<IReadOnlyList<PortDefinition>> getPorts,
        Func<IReadOnlyList<TrackItem>> getTracks,
        Func<IntPtr> getGameHwnd)
    {
        _getStationName = getStationName;
        _isGameRunning = isGameRunning;
        _getPorts = getPorts;
        _getTracks = getTracks;
        _getGameHwnd = getGameHwnd;
    }

    public bool Start()
    {
        Stop();
        _localIp = GetLocalLanIp();
        _cts = new CancellationTokenSource();

        foreach (var candidatePort in new[] { DefaultPort, 47822, 47823, 0 })
        {
            try
            {
                var l = new TcpListener(IPAddress.Any, candidatePort);
                l.Start();
                Port = ((IPEndPoint)l.LocalEndpoint).Port;
                _listener = l;
                _ = AcceptLoopAsync(l, _cts.Token);
                return true;
            }
            catch { }
        }

        return false;
    }

    public void RegenerateToken()
    {
        _token = GenerateToken();
    }

    public byte[] GenerateQrPngBytes()
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(AccessUrl, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data);
        return png.GetGraphic(8, new byte[] { 12, 12, 16, 255 }, new byte[] { 255, 255, 255, 255 });
    }

    public void Stop()
    {
        try
        {
            _cts?.Cancel();
            _listener?.Stop();
        }
        catch { }
        _listener = null;
        _cts?.Dispose();
        _cts = null;
    }

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var client = await listener.AcceptTcpClientAsync(ct);
                _ = HandleClientAsync(client, ct);
            }
            catch
            {
                break;
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 4000;
                client.SendTimeout = 4000;
                using var stream = client.GetStream();
                var buffer = new byte[4096];
                int read = await stream.ReadAsync(buffer, ct);
                if (read <= 0) return;

                var request = Encoding.UTF8.GetString(buffer, 0, read);
                var firstLineEnd = request.IndexOf("\r\n", StringComparison.Ordinal);
                if (firstLineEnd <= 0) return;

                var parts = request[..firstLineEnd].Split(' ');
                if (parts.Length < 2) return;

                var method = parts[0].ToUpperInvariant();
                var rawTarget = parts[1];

                var qIdx = rawTarget.IndexOf('?');
                var path = qIdx >= 0 ? rawTarget[..qIdx] : rawTarget;
                var query = qIdx >= 0 ? ParseQuery(rawTarget[(qIdx + 1)..]) : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                if (!query.TryGetValue("t", out var token) || !string.Equals(token, _token, StringComparison.Ordinal))
                {
                    await WriteResponseAsync(stream, "403 Forbidden", "text/plain; charset=utf-8", "Scan the QR code in Covenant to connect.");
                    return;
                }

                if (path == "/" || path == "/index.html")
                {
                    var html = BuildMobileHtml(_token, _getStationName());
                    await WriteResponseAsync(stream, "200 OK", "text/html; charset=utf-8", html);
                    return;
                }

                if (path == "/api/state")
                {
                    var spotify = GameWatcherService.GetCurrentSpotifyTrack();
                    var pluginDirs = _getPorts()
                        .Where(p => p.IsDetected && !string.IsNullOrWhiteSpace(p.DetectedPath))
                        .SelectMany(p => RadioInstaller.ResolveAllPluginDirectories(p.DetectedPath, p))
                        .ToList();
                    var live = GameWatcherService.GetLiveRadioStatus(pluginDirs);
                    var displayTrack = !string.IsNullOrWhiteSpace(live.Track)
                        ? live.Track
                        : (!string.IsNullOrWhiteSpace(spotify) ? spotify : "Covenant Radio");
                    var tracks = _getTracks().Take(40).Select(t => new { title = t.Title, artist = t.Artist, duration = t.DurationDisplay }).ToList();
                    var payload = JsonSerializer.Serialize(new
                    {
                        station = _getStationName(),
                        gameRunning = _isGameRunning(),
                        track = displayTrack,
                        radioTrack = live.Track ?? string.Empty,
                        street = live.Street ?? string.Empty,
                        isSpotifyPlaying = string.IsNullOrWhiteSpace(live.Track) && !string.IsNullOrWhiteSpace(spotify),
                        source = _activeSource,
                        tracks
                    });
                    await WriteResponseAsync(stream, "200 OK", "application/json; charset=utf-8", payload);
                    return;
                }

                if (path == "/api/cmd" && method == "POST")
                {
                    query.TryGetValue("a", out var action);
                    var msg = ExecuteAction(action ?? string.Empty);
                    var payload = JsonSerializer.Serialize(new { ok = true, message = msg, source = _activeSource });
                    await WriteResponseAsync(stream, "200 OK", "application/json; charset=utf-8", payload);
                    return;
                }

                await WriteResponseAsync(stream, "404 Not Found", "text/plain; charset=utf-8", "Not found");
            }
            catch { }
        }
    }

    private string ExecuteAction(string action)
    {
        var gameHwnd = _getGameHwnd();
        switch (action.ToLowerInvariant())
        {
            case "prev":
                _ = Task.Run(() => GlobalHotkeyService.SendVirtualKey(GlobalHotkeyService.VK_HOME, gameHwnd));
                return "Previous track";
            case "playpause":
                _ = Task.Run(() => GlobalHotkeyService.SendVirtualKey(GlobalHotkeyService.VK_PAUSE, gameHwnd));
                return "Play / Pause";
            case "next":
                _ = Task.Run(() => GlobalHotkeyService.SendVirtualKey(GlobalHotkeyService.VK_END, gameHwnd));
                return "Next track";
            case "voldown":
                _ = Task.Run(() => GlobalHotkeyService.SendVirtualKey(VK_OEM_MINUS, gameHwnd));
                return "Volume down";
            case "volup":
                _ = Task.Run(() => GlobalHotkeyService.SendVirtualKey(VK_OEM_PLUS, gameHwnd));
                return "Volume up";
            case "cycle":
                _ = Task.Run(() => GlobalHotkeyService.SendVirtualKey(GlobalHotkeyService.VK_NEXT, gameHwnd));
                return "Switched source";
            case "src_local":
                SetSourceOnDisk("local", enableSpotify: false);
                return "Local Music selected";
            case "src_spotify":
                SetSourceOnDisk("spotify", enableSpotify: true);
                return "Spotify selected";
            case "src_youtube":
                SetSourceOnDisk("youtube", enableSpotify: false);
                return "YouTube selected";
            default:
                return "Unknown action";
        }
    }

    private void SetSourceOnDisk(string source, bool enableSpotify)
    {
        _activeSource = source;
        try
        {
            foreach (var port in _getPorts().Where(p => p.IsDetected && !string.IsNullOrWhiteSpace(p.DetectedPath)))
            {
                foreach (var dir in RadioInstaller.ResolveAllPluginDirectories(port.DetectedPath, port))
                {
                    var iniPath = Path.Combine(dir, "radio.ini");
                    if (!File.Exists(iniPath)) continue;
                    var lines = File.ReadAllLines(iniPath).ToList();
                    bool hasDefault = false;
                    bool hasSpotify = false;
                    for (int i = 0; i < lines.Count; i++)
                    {
                        if (Regex.IsMatch(lines[i], @"^\s*DefaultSource\s*=", RegexOptions.IgnoreCase))
                        {
                            lines[i] = $"DefaultSource={source}";
                            hasDefault = true;
                        }
                        else if (Regex.IsMatch(lines[i], @"^\s*SpotifyEnabled\s*=", RegexOptions.IgnoreCase))
                        {
                            lines[i] = enableSpotify ? "SpotifyEnabled=1" : "SpotifyEnabled=0";
                            hasSpotify = true;
                        }
                    }
                    if (!hasDefault) lines.Add($"DefaultSource={source}");
                    if (!hasSpotify) lines.Add(enableSpotify ? "SpotifyEnabled=1" : "SpotifyEnabled=0");
                    File.WriteAllLines(iniPath, lines);
                }
            }
        }
        catch { }
    }

    private static async Task WriteResponseAsync(NetworkStream stream, string status, string contentType, string body)
    {
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var header = $"HTTP/1.1 {status}\r\nContent-Type: {contentType}\r\nContent-Length: {bodyBytes.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
        var headerBytes = Encoding.ASCII.GetBytes(header);
        await stream.WriteAsync(headerBytes);
        await stream.WriteAsync(bodyBytes);
    }

    private static Dictionary<string, string> ParseQuery(string raw)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in raw.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var idx = pair.IndexOf('=');
            if (idx > 0)
                dict[Uri.UnescapeDataString(pair[..idx])] = Uri.UnescapeDataString(pair[(idx + 1)..]);
        }
        return dict;
    }

    private static string GenerateToken()
    {
        const string chars = "abcdefghjkmnpqrstuvwxyz23456789";
        var bytes = RandomNumberGenerator.GetBytes(6);
        var sb = new StringBuilder(6);
        foreach (var b in bytes) sb.Append(chars[b % chars.Length]);
        return sb.ToString();
    }

    private static string GetLocalLanIp()
    {
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var desc = ni.Description.ToLowerInvariant();
                if (desc.Contains("virtual") || desc.Contains("vmware") || desc.Contains("vbox") || desc.Contains("hyper-v"))
                    continue;

                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var ip = ua.Address.ToString();
                    if (ip.StartsWith("192.168.") || ip.StartsWith("10.") || ip.StartsWith("172."))
                        return ip;
                }
            }
        }
        catch { }
        return "127.0.0.1";
    }

    private static string BuildMobileHtml(string token, string stationName)
    {
        var safeStation = WebUtility.HtmlEncode(stationName);
        return $@"<!doctype html>
<html lang=""en"">
<head>
<meta charset=""utf-8""/>
<meta name=""viewport"" content=""width=device-width,initial-scale=1,maximum-scale=1,user-scalable=no""/>
<title>{safeStation} — Passenger Mode</title>
<style>
  *{{box-sizing:border-box;-webkit-tap-highlight-color:transparent}}
  body{{margin:0;min-height:100vh;background:#09090b;color:#f4f4f5;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;padding:20px 18px 40px}}
  .wrap{{max-width:420px;margin:0 auto}}
  .top{{display:flex;align-items:center;justify-content:space-between;margin-bottom:22px}}
  .brand{{font-size:20px;font-weight:700;letter-spacing:.02em}}
  .sub{{font-size:11px;color:#9e9ea6;letter-spacing:.12em;text-transform:uppercase}}
  .pill{{display:inline-flex;align-items:center;gap:6px;padding:6px 10px;border-radius:999px;background:#141418;border:1px solid #26262e;font-size:11px;color:#9e9ea6}}
  .dot{{width:7px;height:7px;border-radius:50%;background:#52525b;animation:pulse 2.2s infinite}}
  .dot.live{{background:#4ade80}}
  @keyframes pulse{{0%,100%{{opacity:1}}50%{{opacity:.4}}}}
  .card{{background:#121216;border:1px solid #24242c;border-radius:16px;padding:20px;margin-bottom:14px}}
  .label{{font-size:10px;color:#71717a;letter-spacing:.12em;text-transform:uppercase;margin-bottom:8px}}
  .now{{font-size:19px;font-weight:600;line-height:1.3;margin-bottom:4px;word-break:break-word}}
  .meta{{font-size:12px;color:#e2be63}}
  .controls{{display:grid;grid-template-columns:1fr 1.25fr 1fr;gap:10px;margin-top:18px}}
  button{{border:1px solid #2c2c35;background:#191920;color:#f4f4f5;border-radius:12px;padding:14px 10px;font-size:14px;font-weight:600;cursor:pointer;transition:transform .12s,background .15s,border-color .15s}}
  button:active{{transform:scale(.95)}}
  .gold{{background:#e2be63;color:#09090b;border-color:#e2be63}}
  .gold-outline{{background:#17150f;color:#e2be63;border-color:#574824}}
  .row2{{display:grid;grid-template-columns:1fr 1fr;gap:10px;margin-top:10px}}
  .seg{{display:grid;grid-template-columns:1fr 1fr 1fr;gap:6px;background:#0e0e12;padding:4px;border-radius:11px;border:1px solid #24242c}}
  .seg button{{padding:10px 6px;font-size:12px;border:0;background:transparent;color:#9e9ea6;border-radius:8px}}
  .seg button.active{{background:#e2be63;color:#09090b}}
  .tracks{{max-height:220px;overflow:auto}}
  .tr{{display:flex;justify-content:space-between;align-items:center;padding:10px 2px;border-bottom:1px solid #1d1d24;gap:10px}}
  .tr:last-child{{border-bottom:0}}
  .tt{{font-size:13px;font-weight:500}}
  .ta{{font-size:11px;color:#8e8e98}}
  .td{{font-size:11px;color:#71717a;font-family:monospace}}
  .toast{{text-align:center;font-size:12px;color:#e2be63;min-height:18px;margin-top:8px}}
</style>
</head>
<body>
<div class=""wrap"">
  <div class=""top"">
    <div><div class=""brand"">{safeStation}</div><div class=""sub"">Passenger Mode</div></div>
    <div class=""pill""><span id=""dot"" class=""dot""></span><span id=""gstatus"">Connecting</span></div>
  </div>
  <div class=""card"">
    <div class=""label"">Now Playing</div>
    <div id=""track"" class=""now"">Loading...</div>
    <div id=""meta"" class=""meta"">Vice City Radio</div>
    <div class=""controls"">
      <button onclick=""cmd('prev')"">Prev</button>
      <button class=""gold"" onclick=""cmd('playpause')"">Play / Pause</button>
      <button onclick=""cmd('next')"">Next</button>
    </div>
    <div class=""row2"">
      <button onclick=""cmd('voldown')"">Vol −</button>
      <button onclick=""cmd('volup')"">Vol +</button>
    </div>
  </div>
  <div class=""card"">
    <div class=""label"">Audio Source</div>
    <div class=""seg"">
      <button id=""s_local"" onclick=""cmd('src_local')"">Local</button>
      <button id=""s_spotify"" onclick=""cmd('src_spotify')"">Spotify</button>
      <button id=""s_youtube"" onclick=""cmd('src_youtube')"">YouTube</button>
    </div>
    <button class=""gold-outline"" style=""width:100%;margin-top:10px"" onclick=""cmd('cycle')"">Switch source in-game (Page Down)</button>
    <div id=""toast"" class=""toast""></div>
  </div>
  <div class=""card"">
    <div class=""label"">Local Playlist</div>
    <div id=""tracks"" class=""tracks""><div class=""ta"">No local tracks loaded.</div></div>
  </div>
</div>
<script>
const T = '{token}';
async function refresh(){{
  try{{
    const r = await fetch('/api/state?t=' + encodeURIComponent(T));
    if(!r.ok) return;
    const d = await r.json();
    document.getElementById('track').textContent = d.track || d.station;
    const baseMeta = d.isSpotifyPlaying ? 'Spotify Live' : (d.radioTrack ? (d.station + ' Radio Live') : (d.station + ' Radio'));
    document.getElementById('meta').textContent = d.street ? (baseMeta + ' · ' + d.street) : baseMeta;
    document.getElementById('gstatus').textContent = d.gameRunning ? 'GTA 6 Active' : 'Standby';
    document.getElementById('dot').classList.toggle('live', !!d.gameRunning);
    ['local','spotify','youtube'].forEach(s => {{
      const el = document.getElementById('s_' + s);
      if(el) el.classList.toggle('active', d.source === s);
    }});
    const list = document.getElementById('tracks');
    if(d.tracks && d.tracks.length){{
      list.innerHTML = d.tracks.map(x => '<div class=""tr""><div><div class=""tt"">' + esc(x.title) + '</div><div class=""ta"">' + esc(x.artist) + '</div></div><div class=""td"">' + esc(x.duration) + '</div></div>').join('');
    }}
  }}catch{{}}
}}
async function cmd(a){{
  try{{
    const r = await fetch('/api/cmd?t=' + encodeURIComponent(T) + '&a=' + encodeURIComponent(a), {{method:'POST'}});
    if(r.ok){{
      const d = await r.json();
      const t = document.getElementById('toast');
      t.textContent = d.message || 'Done';
      setTimeout(() => {{ if(t.textContent === (d.message || 'Done')) t.textContent = ''; }}, 1800);
      refresh();
    }}
  }}catch{{}}
}}
function esc(s){{ return String(s||'').replace(/[&<>""']/g, c => ({{'&':'&amp;','<':'&lt;','>':'&gt;','""':'&quot;',""'"":'&#39;'}}[c])); }}
refresh();
setInterval(refresh, 2500);
</script>
</body>
</html>";
    }

    public void Dispose() => Stop();
}
