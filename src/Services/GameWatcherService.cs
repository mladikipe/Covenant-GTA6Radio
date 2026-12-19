using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Timers;
using Microsoft.Win32;
using Timer = System.Timers.Timer;

namespace Covenant.Services;

public sealed class RadioLiveStatus
{
    public string? Track { get; set; }
    public string? Street { get; set; }
}

public sealed class LifecycleSettings
{
    public bool MinimizeToTray { get; set; } = true;
    public bool AutoMinimizeOnGameStart { get; set; } = true;
    public bool AutoCloseOnGameExit { get; set; } = true;
    public bool WatchWithWindows { get; set; } = false;
}

public sealed class GameWatcherService : IDisposable
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "CovenantWatcher";

    private static readonly string[] DefaultProcessNames =
    {
        "game_scarlett_master",
        "victory",
        "victory-amd",
        "victory-nvidia",
        "victorybogdy",
        "bogdy",
        "vodka",
        "vodka-amd",
        "vodka-nvidia",
        "larp",
        "larp-amd",
        "larp-nvidia",
        "larpcity"
    };

    private static readonly HashSet<string> IgnoredExeNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "covenant",
        "covenantsetup",
        "americaslauncher",
        "launcher",
        "setup",
        "installer",
        "updater",
        "uninstall"
    };

    private static string SettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Covenant", "lifecycle.json");

    private readonly HashSet<string> _targetNames = new(DefaultProcessNames, StringComparer.OrdinalIgnoreCase);
    private readonly Timer _timer;
    private bool _isGameRunning;
    private int _checking;

    public bool IsGameRunning => _isGameRunning;
    public event Action<string>? GameStarted;
    public event Action? GameStopped;

    public GameWatcherService()
    {
        _timer = new Timer(2500) { AutoReset = true };
        _timer.Elapsed += OnTick;
    }

    public void RegisterPortExecutables(IEnumerable<string> executableNames)
    {
        foreach (var raw in executableNames)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var name = Path.GetFileNameWithoutExtension(raw.Trim());
            if (name.Length < 3 || IgnoredExeNames.Contains(name)) continue;
            _targetNames.Add(name);
        }
    }

    public void Start(bool suppressInitialEvent = false)
    {
        if (suppressInitialEvent)
            _isGameRunning = TryFindRunningGame(out _);
        else
            CheckOnce();
        _timer.Start();
    }

    public void Stop() => _timer.Stop();

    private void OnTick(object? sender, ElapsedEventArgs e) => CheckOnce();

    private void CheckOnce()
    {
        if (Interlocked.Exchange(ref _checking, 1) == 1) return;
        try
        {
            var runningNow = TryFindRunningGame(out var matchedName);
            if (runningNow && !_isGameRunning)
            {
                _isGameRunning = true;
                GameStarted?.Invoke(matchedName ?? "GTA 6");
            }
            else if (!runningNow && _isGameRunning)
            {
                _isGameRunning = false;
                GameStopped?.Invoke();
            }
        }
        finally
        {
            Interlocked.Exchange(ref _checking, 0);
        }
    }

    public bool TryFindRunningGame(out string? matchedProcess)
    {
        matchedProcess = null;
        try
        {
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    var name = proc.ProcessName;
                    if (_targetNames.Contains(name))
                    {
                        matchedProcess = name;
                        return true;
                    }
                }
                catch { }
                finally
                {
                    proc.Dispose();
                }
            }
        }
        catch { }
        return false;
    }

    public static string? GetCurrentSpotifyTrack()
    {
        try
        {
            foreach (var proc in Process.GetProcessesByName("Spotify"))
            {
                try
                {
                    var title = proc.MainWindowTitle?.Trim();
                    if (string.IsNullOrWhiteSpace(title)) continue;
                    if (title.Equals("Spotify", StringComparison.OrdinalIgnoreCase) ||
                        title.Equals("Spotify Free", StringComparison.OrdinalIgnoreCase) ||
                        title.Equals("Spotify Premium", StringComparison.OrdinalIgnoreCase) ||
                        title.Equals("Drag", StringComparison.OrdinalIgnoreCase) ||
                        title.Contains("AngleHiddenWindow", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (title.Contains(" - ", StringComparison.Ordinal))
                    {
                        return title.Length > 120 ? title[..119] + "\u2026" : title;
                    }
                }
                catch { }
                finally
                {
                    proc.Dispose();
                }
            }
        }
        catch { }
        return null;
    }

    public static RadioLiveStatus GetLiveRadioStatus(IEnumerable<string> pluginDirs)
    {
        var result = new RadioLiveStatus();
        var jsonNames = new[] { "covenant_status.json", "now_playing.json", "status.json", "state.json" };
        var trackTxtNames = new[] { "now_playing.txt", "current_track.txt", "nowplaying.txt" };
        var streetTxtNames = new[] { "street.txt", "location.txt" };

        DateTime newestTrackTime = DateTime.MinValue;
        DateTime newestStreetTime = DateTime.MinValue;
        var streetCutoff = DateTime.UtcNow.AddSeconds(-120);
        var logCutoff = DateTime.UtcNow.AddMinutes(-10);

        foreach (var dir in pluginDirs.Where(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            // 1. JSON status files (e.g. written by gta6_covenant_radio.lua or custom radio mod)
            foreach (var name in jsonNames)
            {
                var path = Path.Combine(dir, name);
                if (!File.Exists(path)) continue;
                try
                {
                    var mtime = File.GetLastWriteTimeUtc(path);
                    using var doc = JsonDocument.Parse(File.ReadAllText(path));
                    var root = doc.RootElement;
                    if (root.ValueKind != JsonValueKind.Object) continue;

                    var artist = TryReadJsonString(root, "artist");
                    var track = TryReadJsonString(root, "track")
                        ?? TryReadJsonString(root, "title")
                        ?? TryReadJsonString(root, "song")
                        ?? TryReadJsonString(root, "now_playing")
                        ?? TryReadJsonString(root, "nowPlaying");

                    if (!string.IsNullOrWhiteSpace(track) && mtime >= newestTrackTime)
                    {
                        var formatted = !string.IsNullOrWhiteSpace(artist) && !track.Contains(artist, StringComparison.OrdinalIgnoreCase)
                            ? $"{artist} - {track}"
                            : track;
                        result.Track = TrimStatus(formatted, 100);
                        newestTrackTime = mtime;
                    }

                    if (mtime >= streetCutoff && mtime >= newestStreetTime)
                    {
                        var street = TryReadJsonString(root, "street")
                            ?? TryReadJsonString(root, "zone")
                            ?? TryReadJsonString(root, "district")
                            ?? TryReadJsonString(root, "location");
                        if (!string.IsNullOrWhiteSpace(street))
                        {
                            result.Street = TrimStatus(street, 48);
                            newestStreetTime = mtime;
                        }
                    }
                }
                catch { }
            }

            // 2. Plain text now-playing files
            foreach (var name in trackTxtNames)
            {
                var path = Path.Combine(dir, name);
                if (!File.Exists(path)) continue;
                try
                {
                    var mtime = File.GetLastWriteTimeUtc(path);
                    if (mtime < newestTrackTime) continue;
                    var text = File.ReadAllText(path).Trim();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        result.Track = TrimStatus(text.Split('\r', '\n')[0].Trim(), 100);
                        newestTrackTime = mtime;
                    }
                }
                catch { }
            }

            // 3. Plain text street/location files (recent only)
            foreach (var name in streetTxtNames)
            {
                var path = Path.Combine(dir, name);
                if (!File.Exists(path)) continue;
                try
                {
                    var mtime = File.GetLastWriteTimeUtc(path);
                    if (mtime < streetCutoff || mtime < newestStreetTime) continue;
                    var text = File.ReadAllText(path).Trim();
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        result.Street = TrimStatus(text.Split('\r', '\n')[0].Trim(), 48);
                        newestStreetTime = mtime;
                    }
                }
                catch { }
            }

            // 4. Fallback: check recent .log files in gta6-custom-radio for "Now Playing:" lines
            if (result.Track == null)
            {
                try
                {
                    foreach (var logPath in Directory.EnumerateFiles(dir, "*.log", SearchOption.TopDirectoryOnly))
                    {
                        var mtime = File.GetLastWriteTimeUtc(logPath);
                        if (mtime < logCutoff || mtime < newestTrackTime) continue;

                        using var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        var start = Math.Max(0, fs.Length - 8192);
                        fs.Seek(start, SeekOrigin.Begin);
                        using var sr = new StreamReader(fs);
                        var tail = sr.ReadToEnd();
                        var matches = Regex.Matches(tail, @"(?:Now\s+Playing|Track\s+Playing|Playing)\s*[:=]\s*(.+)", RegexOptions.IgnoreCase);
                        if (matches.Count > 0)
                        {
                            var lastVal = matches[^1].Groups[1].Value.Trim();
                            if (!string.IsNullOrWhiteSpace(lastVal))
                            {
                                result.Track = TrimStatus(lastVal, 100);
                                newestTrackTime = mtime;
                            }
                        }
                    }
                }
                catch { }
            }
        }

        return result;
    }

    private static string? TryReadJsonString(JsonElement obj, string propName)
    {
        foreach (var p in obj.EnumerateObject())
        {
            if (p.Name.Equals(propName, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
            {
                var v = p.Value.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(v)) return v;
            }
        }
        return null;
    }

    private static string TrimStatus(string text, int maxLen) =>
        text.Length > maxLen ? text[..(maxLen - 1)] + "\u2026" : text;

    public static LifecycleSettings LoadLifecycleSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var saved = JsonSerializer.Deserialize<LifecycleSettings>(File.ReadAllText(SettingsPath));
                if (saved != null)
                {
                    saved.WatchWithWindows = IsAutoStartWithWindowsEnabled();
                    return saved;
                }
            }
        }
        catch { }

        return new LifecycleSettings
        {
            WatchWithWindows = IsAutoStartWithWindowsEnabled()
        };
    }

    public static void SaveLifecycleSettings(LifecycleSettings settings)
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public static bool IsAutoStartWithWindowsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var val = key?.GetValue(RunValueName) as string;
            return !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public static void SetAutoStartWithWindows(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key == null) return;
            if (enabled)
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath))
                    exePath = Process.GetCurrentProcess().MainModule?.FileName;
                if (!string.IsNullOrWhiteSpace(exePath))
                    key.SetValue(RunValueName, $"\"{exePath}\" --watch");
            }
            else
            {
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
            }
        }
        catch { }
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Dispose();
    }
}
