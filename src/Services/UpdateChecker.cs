using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Covenant.Models;

namespace Covenant.Services;

public sealed class UpdateEntry : INotifyPropertyChanged
{
    private string _installedVersion = "Unknown";
    private string _latestVersion = "Checking...";
    private string _status = "Pending";
    private string _statusColor = "#9E9EA6";
    private bool _canAutoUpdate;
    private bool _hasUpdate;
    private bool _isUpdating;

    public string Key { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string Repo { get; init; } = string.Empty;
    public string FallbackWebUrl { get; init; } = string.Empty;
    public string ReleasePageUrl { get; set; } = string.Empty;
    public string? AssetUrl { get; set; }
    public string? AssetName { get; set; }
    public string? PortIdMatch { get; init; }
    public bool IsSharedPlugin { get; init; }

    public string InstalledVersion
    {
        get => _installedVersion;
        set { if (_installedVersion != value) { _installedVersion = value; OnPropertyChanged(); } }
    }

    public string LatestVersion
    {
        get => _latestVersion;
        set { if (_latestVersion != value) { _latestVersion = value; OnPropertyChanged(); } }
    }

    public string Status
    {
        get => _status;
        set { if (_status != value) { _status = value; OnPropertyChanged(); } }
    }

    public string StatusColor
    {
        get => _statusColor;
        set { if (_statusColor != value) { _statusColor = value; OnPropertyChanged(); } }
    }

    public bool CanAutoUpdate
    {
        get => _canAutoUpdate;
        set { if (_canAutoUpdate != value) { _canAutoUpdate = value; OnPropertyChanged(); OnPropertyChanged(nameof(ShowUpdateButton)); } }
    }

    public bool HasUpdate
    {
        get => _hasUpdate;
        set { if (_hasUpdate != value) { _hasUpdate = value; OnPropertyChanged(); OnPropertyChanged(nameof(ShowUpdateButton)); } }
    }

    public bool IsUpdating
    {
        get => _isUpdating;
        set { if (_isUpdating != value) { _isUpdating = value; OnPropertyChanged(); OnPropertyChanged(nameof(ShowUpdateButton)); } }
    }

    public bool ShowUpdateButton => CanAutoUpdate && HasUpdate && !IsUpdating;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? propName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
}

public static class UpdateChecker
{
    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CovenantInstaller/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    private static string VersionsFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Covenant", "versions.json");

    public static Dictionary<string, string> LoadInstalledVersions()
    {
        try
        {
            if (File.Exists(VersionsFilePath))
            {
                var data = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(VersionsFilePath));
                if (data != null) return new Dictionary<string, string>(data, StringComparer.OrdinalIgnoreCase);
            }
        }
        catch { }
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public static void SaveInstalledVersion(string key, string versionTag)
    {
        try
        {
            var dir = Path.GetDirectoryName(VersionsFilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var map = LoadInstalledVersions();
            map[key] = versionTag.Trim();
            File.WriteAllText(VersionsFilePath, JsonSerializer.Serialize(map, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    public static List<UpdateEntry> CreateDefaultEntries() => new()
    {
        new UpdateEntry
        {
            Key = "vise",
            DisplayName = "VISE (Script Extender)",
            Repo = "letilav0/VISE",
            FallbackWebUrl = "https://github.com/letilav0/VISE/releases",
            ReleasePageUrl = "https://github.com/letilav0/VISE/releases",
            IsSharedPlugin = true
        },
        new UpdateEntry
        {
            Key = "custom-radio",
            DisplayName = "Custom Radio Plugin",
            Repo = "kunaiss/GTA-6-Custom-Radio-Station",
            FallbackWebUrl = "https://github.com/kunaiss/GTA-6-Custom-Radio-Station/releases",
            ReleasePageUrl = "https://github.com/kunaiss/GTA-6-Custom-Radio-Station/releases",
            IsSharedPlugin = true
        },
        new UpdateEntry
        {
            Key = "vodka",
            DisplayName = "VODKA Port",
            Repo = "skuza-oss/vodka",
            FallbackWebUrl = "https://github.com/skuza-oss/vodka/releases",
            ReleasePageUrl = "https://github.com/skuza-oss/vodka/releases",
            PortIdMatch = "vodka"
        },
        new UpdateEntry
        {
            Key = "larp",
            DisplayName = "LARP / LarpCity Port",
            Repo = "larpcity/larp",
            FallbackWebUrl = "https://github.com/larpcity/larp/releases",
            ReleasePageUrl = "https://github.com/larpcity/larp/releases",
            PortIdMatch = "larp"
        },
        new UpdateEntry
        {
            Key = "victory-bogdy",
            DisplayName = "Victory / Bogdy (AmericasLauncher)",
            Repo = "isaac-btw/AmericasLauncher",
            FallbackWebUrl = "https://github.com/isaac-btw/AmericasLauncher/releases",
            ReleasePageUrl = "https://github.com/isaac-btw/AmericasLauncher/releases",
            PortIdMatch = "victory-bogdy"
        }
    };

    public static async Task CheckAllAsync(IReadOnlyList<UpdateEntry> entries, IReadOnlyList<PortDefinition> detectedPorts)
    {
        var saved = LoadInstalledVersions();
        var tasks = entries.Select(entry => CheckSingleAsync(entry, saved, detectedPorts));
        await Task.WhenAll(tasks);
    }

    private static async Task CheckSingleAsync(
        UpdateEntry entry,
        Dictionary<string, string> saved,
        IReadOnlyList<PortDefinition> detectedPorts)
    {
        entry.InstalledVersion = saved.TryGetValue(entry.Key, out var ver) && !string.IsNullOrWhiteSpace(ver)
            ? ver
            : "Unknown";
        entry.Status = "Checking GitHub...";
        entry.StatusColor = "#9E9EA6";
        entry.HasUpdate = false;
        entry.CanAutoUpdate = false;
        entry.AssetUrl = null;
        entry.AssetName = null;

        try
        {
            var apiUrl = $"https://api.github.com/repos/{entry.Repo}/releases/latest";
            using var resp = await Http.GetAsync(apiUrl);

            if (resp.StatusCode == HttpStatusCode.NotFound)
            {
                entry.LatestVersion = "Unavailable";
                entry.Status = "Repo moved / DMCA";
                entry.StatusColor = "#F87171";
                return;
            }

            if (resp.StatusCode == HttpStatusCode.Forbidden || (int)resp.StatusCode == 429)
            {
                entry.LatestVersion = "Rate limited";
                entry.Status = "GitHub limit — try later";
                entry.StatusColor = "#E2BE63";
                return;
            }

            if (!resp.IsSuccessStatusCode)
            {
                entry.LatestVersion = "Error";
                entry.Status = $"HTTP {(int)resp.StatusCode}";
                entry.StatusColor = "#F87171";
                return;
            }

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var root = doc.RootElement;

            var tag = root.TryGetProperty("tag_name", out var tagEl) ? (tagEl.GetString() ?? "Unknown") : "Unknown";
            var htmlUrl = root.TryGetProperty("html_url", out var urlEl) ? (urlEl.GetString() ?? entry.FallbackWebUrl) : entry.FallbackWebUrl;
            entry.LatestVersion = tag;
            entry.ReleasePageUrl = htmlUrl;

            // Pick best downloadable Windows asset
            if (root.TryGetProperty("assets", out var assets))
            {
                string? fallbackUrl = null, fallbackName = null;
                foreach (var asset in assets.EnumerateArray())
                {
                    var name = asset.GetProperty("name").GetString() ?? "";
                    var url = asset.GetProperty("browser_download_url").GetString();
                    if (string.IsNullOrEmpty(url)) continue;

                    var lower = name.ToLowerInvariant();
                    bool isBadOs = lower.Contains("linux") || lower.Contains("macos") || lower.Contains("darwin") || lower.Contains("source");
                    if (isBadOs) continue;

                    if (entry.Key == "vise")
                    {
                        if (lower.Contains("runner-bundle") && lower.Contains("windows") && lower.EndsWith(".zip"))
                        {
                            entry.AssetUrl = url;
                            entry.AssetName = name;
                            break;
                        }
                        if (fallbackUrl == null && lower.EndsWith(".zip") && !lower.Contains("sdk"))
                        {
                            fallbackUrl = url; fallbackName = name;
                        }
                    }
                    else if (entry.Key == "custom-radio")
                    {
                        if (lower.EndsWith(".zip") || lower.EndsWith(".vmod"))
                        {
                            entry.AssetUrl = url;
                            entry.AssetName = name;
                            break;
                        }
                        if (fallbackUrl == null && (lower.EndsWith(".asi") || lower.EndsWith(".dll")))
                        {
                            fallbackUrl = url; fallbackName = name;
                        }
                    }
                    else
                    {
                        if (lower.Contains("win") && lower.EndsWith(".zip"))
                        {
                            entry.AssetUrl = url;
                            entry.AssetName = name;
                            break;
                        }
                        if (fallbackUrl == null && lower.EndsWith(".zip"))
                        {
                            fallbackUrl = url; fallbackName = name;
                        }
                    }
                }

                if (entry.AssetUrl == null && fallbackUrl != null)
                {
                    entry.AssetUrl = fallbackUrl;
                    entry.AssetName = fallbackName;
                }
            }

            var matchingPorts = FindTargetPorts(entry, detectedPorts);
            bool hasTargetDir = matchingPorts.Count > 0;
            bool isAutoSupported = entry.IsSharedPlugin || (entry.Key is "vodka" or "larp");
            entry.CanAutoUpdate = isAutoSupported && hasTargetDir && !string.IsNullOrEmpty(entry.AssetUrl);

            if (entry.InstalledVersion != "Unknown" && NormalizeTag(entry.InstalledVersion) == NormalizeTag(tag))
            {
                entry.Status = "Up to date";
                entry.StatusColor = "#4ADE80";
                entry.HasUpdate = false;
            }
            else if (entry.InstalledVersion == "Unknown")
            {
                entry.Status = entry.CanAutoUpdate
                    ? "Latest found — click Update"
                    : "Release available (GitHub)";
                entry.StatusColor = "#E2BE63";
                entry.HasUpdate = true;
            }
            else
            {
                entry.Status = entry.CanAutoUpdate
                    ? "Update available"
                    : "New version on GitHub";
                entry.StatusColor = "#E2BE63";
                entry.HasUpdate = true;
            }
        }
        catch
        {
            entry.LatestVersion = "Offline";
            entry.Status = "Could not reach GitHub";
            entry.StatusColor = "#F87171";
        }
    }

    public static async Task<bool> ApplyUpdateAsync(
        UpdateEntry entry,
        IReadOnlyList<PortDefinition> detectedPorts,
        Action<string> onLog)
    {
        var targets = FindTargetPorts(entry, detectedPorts);
        if (targets.Count == 0)
        {
            onLog($"{entry.DisplayName}: no detected port folder. Select a folder in the main window first.");
            return false;
        }

        entry.IsUpdating = true;
        entry.Status = "Updating...";
        entry.StatusColor = "#E2BE63";

        try
        {
            int okCount = 0;
            foreach (var port in targets)
            {
                bool ok;
                if (entry.Key == "vise")
                {
                    ok = await RadioInstaller.EnsureViseInstalledAsync(port.DetectedPath, onLog, tag => SaveInstalledVersion("vise", tag));
                }
                else if (entry.Key == "custom-radio")
                {
                    ok = await RadioInstaller.EnsureRadioPluginInstalledAsync(port.DetectedPath, port, onLog, tag => SaveInstalledVersion("custom-radio", tag));
                }
                else if (!string.IsNullOrEmpty(entry.AssetUrl) && !string.IsNullOrEmpty(entry.AssetName))
                {
                    ok = await RadioInstaller.InstallZipAssetToDirectoryAsync(entry.AssetUrl, entry.AssetName, port.DetectedPath, onLog);
                    if (ok && !string.IsNullOrWhiteSpace(entry.LatestVersion) && entry.LatestVersion != "Unknown")
                        SaveInstalledVersion(entry.Key, entry.LatestVersion);
                }
                else
                {
                    ok = false;
                }

                if (ok) okCount++;
            }

            if (okCount > 0)
            {
                entry.InstalledVersion = entry.LatestVersion;
                entry.HasUpdate = false;
                entry.Status = "Up to date";
                entry.StatusColor = "#4ADE80";
                return true;
            }

            entry.Status = "Update failed";
            entry.StatusColor = "#F87171";
            return false;
        }
        finally
        {
            entry.IsUpdating = false;
        }
    }

    public static List<PortDefinition> FindTargetPorts(UpdateEntry entry, IReadOnlyList<PortDefinition> ports)
    {
        var valid = ports.Where(p => p.IsDetected && !string.IsNullOrWhiteSpace(p.DetectedPath) && Directory.Exists(p.DetectedPath));
        if (entry.IsSharedPlugin)
            return valid.ToList();

        if (string.IsNullOrEmpty(entry.PortIdMatch))
            return new List<PortDefinition>();

        return valid.Where(p =>
            p.Id.Equals(entry.PortIdMatch, StringComparison.OrdinalIgnoreCase) ||
            (entry.PortIdMatch == "larp" && p.Id.StartsWith("larp", StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    public static async Task FetchPortVersionTagsAsync(IReadOnlyList<PortDefinition> ports)
    {
        var repoByPort = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["victory-bogdy"] = "isaac-btw/AmericasLauncher",
            ["vodka"] = "skuza-oss/vodka",
            ["larp-amd"] = "larpcity/larp",
            ["larp-city"] = "larpcity/larp",
        };

        var tagsCache = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var port in ports)
        {
            if (!repoByPort.TryGetValue(port.Id, out var repo)) continue;
            if (!tagsCache.TryGetValue(repo, out var tags))
            {
                tags = new List<string>();
                try
                {
                    using var resp = await Http.GetAsync($"https://api.github.com/repos/{repo}/releases?per_page=10");
                    if (resp.IsSuccessStatusCode)
                    {
                        var body = await resp.Content.ReadAsStringAsync();
                        using var doc = JsonDocument.Parse(body);
                        if (doc.RootElement.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var rel in doc.RootElement.EnumerateArray())
                            {
                                if (rel.TryGetProperty("tag_name", out var tagEl))
                                {
                                    var tag = tagEl.GetString()?.Trim();
                                    if (!string.IsNullOrWhiteSpace(tag))
                                        tags.Add(tag);
                                }
                            }
                        }
                    }
                }
                catch { }
                tagsCache[repo] = tags;
            }

            bool addedAny = false;
            foreach (var tag in tags)
            {
                var norm = NormalizeTag(tag);
                if (port.AvailableVersions.Any(v => NormalizeTag(v.VersionTag) == norm))
                    continue;

                port.AvailableVersions.Add(new PortVersionOption
                {
                    Label = $"{tag} · GitHub",
                    VersionTag = tag,
                    FolderPath = null
                });
                addedAny = true;
            }

            if (addedAny)
            {
                port.NotifyVersionsChanged();
                if (port.SelectedVersion == null && port.AvailableVersions.Count > 0)
                    port.SelectedVersion = port.AvailableVersions[0];
            }
        }
    }

    private static string NormalizeTag(string tag) =>
        tag.Trim().TrimStart('v', 'V').ToLowerInvariant();
}
