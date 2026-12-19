using System.IO;
using System.Text.Json;
using DiscordRPC;

namespace Covenant.Services;

public sealed class DiscordSettings
{
    public bool Enabled { get; set; } = true;
    public string AppId { get; set; } = "";
    public string LargeImageKey { get; set; } = "gta6_logo";
    public string SmallImageKey { get; set; } = "covenant_logo";
    public bool ShowSmallBadge { get; set; } = true;
    public bool ShowRadioTrack { get; set; } = true;
    public bool ShowSpotifyTrack { get; set; } = true;
    public bool ShowStreetName { get; set; } = true;
    public bool ShowElapsedTimer { get; set; } = true;
    public string Details { get; set; } = "Grand Theft Auto VI";
    public string IdleState { get; set; } = "Covenant Radio \u00B7 Vice City";
}

public sealed class DiscordRpcService : IDisposable
{
    private DiscordRpcClient? _client;
    private readonly Timestamps _sessionStart = Timestamps.Now;
    private string? _lastSignature;

    private static string SettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Covenant", "discord.json");

    public DiscordSettings Current { get; private set; } = new();
    public bool IsActive => _client != null && !_client.IsDisposed && Current.Enabled;

    public void LoadSettings(string radioIniPath)
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var saved = JsonSerializer.Deserialize<DiscordSettings>(File.ReadAllText(SettingsPath));
                if (saved != null)
                {
                    if (string.IsNullOrWhiteSpace(saved.LargeImageKey)) saved.LargeImageKey = "gta6_logo";
                    if (saved.SmallImageKey == null) saved.SmallImageKey = "covenant_logo";
                    if (string.IsNullOrWhiteSpace(saved.Details)) saved.Details = "Grand Theft Auto VI";
                    if (string.IsNullOrWhiteSpace(saved.IdleState)) saved.IdleState = "Covenant Radio \u00B7 Vice City";
                    Current = saved;
                    return;
                }
            }
        }
        catch { }

        // Fallback to defaults embedded in config/radio.ini
        var cfg = new DiscordSettings();
        try
        {
            if (File.Exists(radioIniPath))
            {
                bool inDiscord = false;
                foreach (var raw in File.ReadAllLines(radioIniPath))
                {
                    var line = raw.Trim();
                    if (line.StartsWith("["))
                    {
                        inDiscord = line.Equals("[Discord]", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }
                    if (!inDiscord || line.StartsWith(";") || !line.Contains("=")) continue;
                    var idx = line.IndexOf('=');
                    var key = line[..idx].Trim();
                    var val = line[(idx + 1)..].Trim();
                    if (key.Equals("Enabled", StringComparison.OrdinalIgnoreCase))
                        cfg.Enabled = val == "1" || val.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (key.Equals("AppId", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(val))
                        cfg.AppId = val;
                    else if (key.Equals("LargeImageKey", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(val))
                        cfg.LargeImageKey = val;
                    else if (key.Equals("SmallImageKey", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(val))
                        cfg.SmallImageKey = val;
                    else if (key.Equals("Details", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(val))
                        cfg.Details = val;
                }
            }
        }
        catch { }
        Current = cfg;
    }

    public void SaveSettings(DiscordSettings settings)
    {
        Current = settings;
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public string Apply(DiscordSettings settings, string stationName = "Covenant", string state = "\U0001F4FB Covenant Radio \u00B7 Vice City")
    {
        SaveSettings(settings);
        Stop();

        if (!settings.Enabled)
            return "Discord Rich Presence disabled.";

        var appId = settings.AppId.Trim();
        if (string.IsNullOrWhiteSpace(appId) || !appId.All(char.IsDigit))
            return "Enter a valid numeric Discord Application ID to enable Rich Presence.";

        try
        {
            _client = new DiscordRpcClient(appId);
            _client.Initialize();
            _lastSignature = null;
            UpdatePresence(state, stationName);
            return "Discord Rich Presence active.";
        }
        catch (Exception ex)
        {
            Stop();
            return $"Discord RPC unavailable: {ex.Message}";
        }
    }

    private static string Clamp(string? value, int maxLen, string fallback)
    {
        var text = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        if (text.Length > maxLen) text = text[..(maxLen - 1)] + "\u2026";
        return text;
    }

    public void UpdatePresence(string state, string stationName = "Covenant")
    {
        if (_client == null || _client.IsDisposed || !Current.Enabled) return;
        try
        {
            var details = Clamp(Current.Details, 128, "Grand Theft Auto VI");
            var safeState = Clamp(state, 128, "\U0001F4FB Covenant Radio \u00B7 Vice City");
            var largeKey = string.IsNullOrWhiteSpace(Current.LargeImageKey) ? "gta6_logo" : Current.LargeImageKey.Trim();
            var smallKey = (!Current.ShowSmallBadge || string.IsNullOrWhiteSpace(Current.SmallImageKey))
                ? null
                : Current.SmallImageKey.Trim();
            var stationLabel = string.IsNullOrWhiteSpace(stationName) ? "Covenant" : stationName.Trim();

            var sig = $"{details}|{safeState}|{largeKey}|{smallKey ?? string.Empty}|{stationLabel}|{Current.ShowElapsedTimer}";
            if (sig == _lastSignature) return;
            _lastSignature = sig;

            _client.SetPresence(new RichPresence
            {
                Details = details,
                State = safeState,
                Timestamps = Current.ShowElapsedTimer ? _sessionStart : null,
                Assets = new Assets
                {
                    LargeImageKey = largeKey,
                    LargeImageText = details,
                    SmallImageKey = smallKey,
                    SmallImageText = smallKey != null ? $"{stationLabel} Radio" : null
                }
            });
        }
        catch { }
    }

    public void Stop()
    {
        _lastSignature = null;
        try
        {
            if (_client != null)
            {
                if (!_client.IsDisposed)
                {
                    _client.ClearPresence();
                    _client.Dispose();
                }
                _client = null;
            }
        }
        catch { }
    }

    public void Dispose() => Stop();
}
