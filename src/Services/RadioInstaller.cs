using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using Covenant.Models;

namespace Covenant.Services;

public sealed class RadioInstallOptions
{
    public string StationName { get; set; } = "Covenant";
    public bool PauseOnVehicleExit { get; set; } = true;
    public bool ResumeExactPosition { get; set; } = true;
    public int FadeDurationMs { get; set; } = 450;
    public bool SpatialMuffling { get; set; } = true;
    public bool ShuffleOnStart { get; set; } = false;
    public bool LoopPlaylist { get; set; } = true;
    public bool NormalizeVolume { get; set; } = true;
    public string MenuHotkey { get; set; } = "Ctrl + Shift + K";
}

public static class RadioInstaller
{
    private const string ViseReleaseApi = "https://api.github.com/repos/letilav0/VISE/releases/latest";
    private const string RadioReleaseApi = "https://api.github.com/repos/kunaiss/GTA-6-Custom-Radio-Station/releases/latest";

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CovenantInstaller/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static string ResolvePluginDirectory(string portRoot, PortDefinition port)
    {
        var altFull = Path.Combine(portRoot, port.AltPluginSubPath);
        var altParent = Path.GetDirectoryName(altFull);
        if (!string.IsNullOrEmpty(altParent) && Directory.Exists(altParent))
            return altFull;

        return Path.Combine(portRoot, port.PluginSubPath);
    }

    public static List<string> ResolveAllPluginDirectories(string portRoot, PortDefinition port)
    {
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var primary = Path.Combine(portRoot, port.PluginSubPath);
        dirs.Add(primary);

        var altFull = Path.Combine(portRoot, port.AltPluginSubPath);
        var altParent = Path.GetDirectoryName(altFull);
        if (!string.IsNullOrEmpty(altParent) && (Directory.Exists(altParent) || Directory.Exists(Path.Combine(portRoot, "vicemods"))))
            dirs.Add(altFull);

        // Also mirror into any existing gta6-custom-radio directory under the port folder
        try
        {
            foreach (var candidate in Directory.EnumerateDirectories(portRoot, "gta6-custom-radio", SearchOption.AllDirectories))
            {
                if (!PortDetector.IsForbiddenRoot(candidate))
                    dirs.Add(candidate);
            }
        }
        catch { }

        return dirs.ToList();
    }

    public static async Task<int> InstallToPortsAsync(
        IEnumerable<PortDefinition> selectedPorts,
        IReadOnlyList<TrackItem> tracks,
        RadioInstallOptions options,
        string appBaseDir,
        Action<string> onStatus,
        Action<string> onLog)
    {
        int installedCount = 0;

        foreach (var port in selectedPorts)
        {
            if (string.IsNullOrWhiteSpace(port.DetectedPath) || !Directory.Exists(port.DetectedPath))
            {
                onLog($"Skipping {port.Name}: folder is not set.");
                continue;
            }

            if (PortDetector.IsForbiddenRoot(port.DetectedPath))
            {
                onLog($"SAFETY STOP for {port.Name}: refusing to extract mod files into '{port.DetectedPath}'. Please click Browse and pick the actual game folder.");
                continue;
            }

            try
            {
                // 1. Install VISE if missing from the port directory
                bool hasVise = port.ViseFiles.Any(f => File.Exists(Path.Combine(port.DetectedPath, f)));
                if (!hasVise)
                {
                    onStatus($"Downloading VISE for {port.Name}...");
                    bool viseOk = await EnsureViseInstalledAsync(port.DetectedPath, onLog, tag => UpdateChecker.SaveInstalledVersion("vise", tag));
                    port.HasVise = viseOk || PortDetector.DetectVise(port.DetectedPath, port);
                }
                else
                {
                    onLog($"{port.Name}: VISE is already installed.");
                }

                // 2. Install GTA-6-Custom-Radio-Station plugin (.asi / .dll / .vmod) if missing
                bool hasRadioPlugin = HasCustomRadioPlugin(port.DetectedPath, port);
                if (!hasRadioPlugin)
                {
                    onStatus($"Downloading GTA-6-Custom-Radio-Station plugin for {port.Name}...");
                    await EnsureRadioPluginInstalledAsync(port.DetectedPath, port, onLog, tag => UpdateChecker.SaveInstalledVersion("custom-radio", tag));
                }
                else
                {
                    onLog($"{port.Name}: Custom Radio plugin is already present.");
                }

                // 3. Prepare folders and copy logo.png (256x256), music and radio.ini
                var targetDir = ResolvePluginDirectory(port.DetectedPath, port);
                var musicDir = Path.Combine(targetDir, "music");
                Directory.CreateDirectory(musicDir);

                onStatus($"Copying logo and music to {port.Name}...");
                var logoOut = Path.Combine(targetDir, "logo.png");
                var logoStream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/logo.png"));
                if (logoStream != null)
                {
                    using var fs = File.Create(logoOut);
                    logoStream.Stream.CopyTo(fs);
                }

                // Kopiraj preinstalirane numere iz payload/music ako postoje
                var payloadMusic = Path.Combine(appBaseDir, "payload", "music");
                int copiedTracks = 0;
                if (Directory.Exists(payloadMusic))
                {
                    foreach (var file in Directory.EnumerateFiles(payloadMusic))
                    {
                        if (Path.GetFileName(file).Equals(".keep", StringComparison.OrdinalIgnoreCase)) continue;
                        File.Copy(file, Path.Combine(musicDir, Path.GetFileName(file)), overwrite: true);
                        copiedTracks++;
                    }
                }

                // Kopiraj numere koje je korisnik prevukao u prozor
                foreach (var track in tracks)
                {
                    if (!File.Exists(track.FilePath)) continue;
                    var dest = Path.Combine(musicDir, track.FileName);
                    File.Copy(track.FilePath, dest, overwrite: true);
                    copiedTracks++;
                }

                // 4. Pametno ažuriraj postojeći radio.ini (sa bekapom) ili kreiraj početni
                var iniPath = Path.Combine(targetDir, "radio.ini");
                WriteOrMergeRadioIni(iniPath, options);

                // 5. Upis playlist.json sa izvođačem i nazivom pesme
                var manifest = new
                {
                    stationName = options.StationName,
                    logoFile = "logo.png",
                    pauseOnVehicleExit = options.PauseOnVehicleExit,
                    resumeExactPosition = options.ResumeExactPosition,
                    fadeDurationMs = options.FadeDurationMs,
                    spatialMuffling = options.SpatialMuffling,
                    tracks = tracks.Select((t, i) => new
                    {
                        index = i + 1,
                        fileName = t.FileName,
                        artist = t.Artist,
                        title = t.Title,
                        durationSec = (int)Math.Round(t.DurationSec),
                    }).ToList(),
                };
                var manifestJson = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(Path.Combine(targetDir, "playlist.json"), manifestJson);

                // 6. Kopiraj prateći VISE Luau skript ako postoji
                var luaSource = Path.Combine(appBaseDir, "plugin", "gta6_covenant_radio.lua");
                if (File.Exists(luaSource))
                {
                    var scriptsDir = Path.Combine(port.DetectedPath, "scripts");
                    Directory.CreateDirectory(scriptsDir);
                    File.Copy(luaSource, Path.Combine(scriptsDir, "gta6_covenant_radio.lua"), overwrite: true);
                }

                // Kopiraj numere, logo.png, radio.ini i playlist.json u SVE relevantne plugin foldere porta
                var allTargets = ResolveAllPluginDirectories(port.DetectedPath, port);

                foreach (var dir in allTargets)
                {
                    if (string.Equals(dir, targetDir, StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        var dirMusic = Path.Combine(dir, "music");
                        Directory.CreateDirectory(dirMusic);
                        if (File.Exists(logoOut)) File.Copy(logoOut, Path.Combine(dir, "logo.png"), overwrite: true);
                        if (File.Exists(iniPath)) File.Copy(iniPath, Path.Combine(dir, "radio.ini"), overwrite: true);
                        File.WriteAllText(Path.Combine(dir, "playlist.json"), manifestJson);

                        if (Directory.Exists(payloadMusic))
                        {
                            foreach (var file in Directory.EnumerateFiles(payloadMusic))
                            {
                                if (Path.GetFileName(file).Equals(".keep", StringComparison.OrdinalIgnoreCase)) continue;
                                File.Copy(file, Path.Combine(dirMusic, Path.GetFileName(file)), overwrite: true);
                            }
                        }

                        foreach (var track in tracks)
                        {
                            if (!File.Exists(track.FilePath)) continue;
                            File.Copy(track.FilePath, Path.Combine(dirMusic, track.FileName), overwrite: true);
                        }
                    }
                    catch { }
                }

                onLog($"Installed to {port.Name} ({copiedTracks} tracks across {allTargets.Count} folder(s)) -> {targetDir}");
                installedCount++;
            }
            catch (Exception ex)
            {
                onLog($"Error for {port.Name}: {ex.Message}");
            }
        }

        return installedCount;
    }

    private static bool HasCustomRadioPlugin(string portRoot, PortDefinition port)
    {
        var checkDirs = new[]
        {
            Path.Combine(portRoot, "plugins"),
            Path.Combine(portRoot, port.PluginSubPath),
            Path.Combine(portRoot, port.AltPluginSubPath),
            Path.Combine(portRoot, "vicemods", "plugins"),
        };

        foreach (var dir in checkDirs)
        {
            if (!Directory.Exists(dir)) continue;
            try
            {
                bool match = Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories)
                    .Any(f =>
                    {
                        var lower = Path.GetFileName(f).ToLowerInvariant();
                        bool isPlugin = lower.EndsWith(".asi") || lower.EndsWith(".dll") || lower.EndsWith(".vmod");
                        return isPlugin && (lower.Contains("radio") || lower.Contains("custom-radio"));
                    });
                if (match) return true;
            }
            catch { }
        }
        return false;
    }

    public static async Task<bool> EnsureViseInstalledAsync(string portRoot, Action<string> onLog, Action<string>? onTagInstalled = null)
    {
        var (assetUrl, assetName, tagName) = await FindLatestReleaseAssetAsync(
            ViseReleaseApi,
            name => name.Contains("windows", StringComparison.OrdinalIgnoreCase) &&
                    name.Contains("runner-bundle", StringComparison.OrdinalIgnoreCase) &&
                    name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase),
            name => name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                    !name.Contains("linux", StringComparison.OrdinalIgnoreCase) &&
                    !name.Contains("sdk", StringComparison.OrdinalIgnoreCase));

        if (string.IsNullOrEmpty(assetUrl))
        {
            onLog("Could not find a VISE Windows release ZIP on GitHub Releases.");
            return false;
        }

        var tempDir = Path.Combine(Path.GetTempPath(), $"covenant_vise_{Guid.NewGuid():N}");
        var zipPath = Path.Combine(tempDir, assetName ?? "vise.zip");
        var extractDir = Path.Combine(tempDir, "extract");

        try
        {
            Directory.CreateDirectory(tempDir);
            await DownloadFileAsync(assetUrl, zipPath);
            ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);

            // Backup existing xinput1_4.dll if present
            var existingProxy = Path.Combine(portRoot, "xinput1_4.dll");
            var backupProxy = Path.Combine(portRoot, "xinput1_4.dll.covenant_bak");
            if (File.Exists(existingProxy) && !File.Exists(backupProxy))
                File.Copy(existingProxy, backupProxy, overwrite: false);

            var payloadRoot = UnwrapSingleRootDirectory(extractDir);
            CopyDirectoryRecursive(payloadRoot, portRoot);
            Directory.CreateDirectory(Path.Combine(portRoot, "plugins"));
            if (!string.IsNullOrWhiteSpace(tagName))
                onTagInstalled?.Invoke(tagName);
            onLog($"VISE installed successfully ({tagName ?? assetName}).");
            return true;
        }
        catch (Exception ex)
        {
            onLog($"Automatic VISE install failed: {ex.Message}");
            return false;
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    public static async Task<bool> EnsureRadioPluginInstalledAsync(string portRoot, PortDefinition port, Action<string> onLog, Action<string>? onTagInstalled = null)
    {
        var (assetUrl, assetName, tagName) = await FindLatestReleaseAssetAsync(
            RadioReleaseApi,
            name => name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".vmod", StringComparison.OrdinalIgnoreCase),
            name => name.EndsWith(".asi", StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));

        if (string.IsNullOrEmpty(assetUrl))
        {
            onLog("Warning: GTA-6-Custom-Radio-Station has no downloadable ZIP/ASI asset on GitHub Releases — install it manually from github.com/kunaiss/GTA-6-Custom-Radio-Station.");
            return false;
        }

        var pluginsRoot = Path.Combine(portRoot, "plugins");
        Directory.CreateDirectory(pluginsRoot);
        var tempDir = Path.Combine(Path.GetTempPath(), $"covenant_radio_{Guid.NewGuid():N}");
        var dlPath = Path.Combine(tempDir, assetName ?? "custom-radio.zip");

        try
        {
            Directory.CreateDirectory(tempDir);
            await DownloadFileAsync(assetUrl, dlPath);

            var lowerName = (assetName ?? "").ToLowerInvariant();
            if (lowerName.EndsWith(".asi") || lowerName.EndsWith(".dll"))
            {
                File.Copy(dlPath, Path.Combine(pluginsRoot, assetName!), overwrite: true);
            }
            else
            {
                var extractDir = Path.Combine(tempDir, "extract");
                ZipFile.ExtractToDirectory(dlPath, extractDir, overwriteFiles: true);
                var payloadRoot = UnwrapSingleRootDirectory(extractDir);

                if (Directory.Exists(Path.Combine(payloadRoot, "plugins")) ||
                    Directory.Exists(Path.Combine(payloadRoot, "vicemods")))
                {
                    CopyDirectoryRecursive(payloadRoot, portRoot);
                }
                else
                {
                    CopyDirectoryRecursive(payloadRoot, pluginsRoot);
                }
            }

            if (!string.IsNullOrWhiteSpace(tagName))
                onTagInstalled?.Invoke(tagName);
            onLog($"Custom Radio plugin installed ({tagName ?? assetName}).");
            return true;
        }
        catch (Exception ex)
        {
            onLog($"Automatic Custom Radio plugin install failed: {ex.Message}");
            return false;
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    public static async Task<bool> InstallZipAssetToDirectoryAsync(string assetUrl, string assetName, string destinationDir, Action<string> onLog)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"covenant_upd_{Guid.NewGuid():N}");
        var dlPath = Path.Combine(tempDir, assetName);

        try
        {
            Directory.CreateDirectory(tempDir);
            Directory.CreateDirectory(destinationDir);
            await DownloadFileAsync(assetUrl, dlPath);

            var lowerName = assetName.ToLowerInvariant();
            if (lowerName.EndsWith(".zip") || lowerName.EndsWith(".vmod"))
            {
                var extractDir = Path.Combine(tempDir, "extract");
                ZipFile.ExtractToDirectory(dlPath, extractDir, overwriteFiles: true);
                var payloadRoot = UnwrapSingleRootDirectory(extractDir);
                CopyDirectoryRecursive(payloadRoot, destinationDir);
            }
            else
            {
                File.Copy(dlPath, Path.Combine(destinationDir, assetName), overwrite: true);
            }

            onLog($"Updated from {assetName} -> {destinationDir}");
            return true;
        }
        catch (Exception ex)
        {
            onLog($"Update failed ({assetName}): {ex.Message}");
            return false;
        }
        finally
        {
            try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private static async Task<(string? Url, string? Name, string? Tag)> FindLatestReleaseAssetAsync(
        string apiUrl,
        Func<string, bool> primaryMatch,
        Func<string, bool> fallbackMatch)
    {
        try
        {
            using var resp = await Http.GetAsync(apiUrl);
            if (!resp.IsSuccessStatusCode) return (null, null, null);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            string? tag = doc.RootElement.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() : null;
            if (!doc.RootElement.TryGetProperty("assets", out var assets)) return (null, null, tag);

            string? fbUrl = null, fbName = null;
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? "";
                var url = asset.GetProperty("browser_download_url").GetString();
                if (string.IsNullOrEmpty(url)) continue;

                if (primaryMatch(name))
                    return (url, name, tag);
                if (fbUrl == null && fallbackMatch(name))
                {
                    fbUrl = url;
                    fbName = name;
                }
            }
            return (fbUrl, fbName, tag);
        }
        catch
        {
            return (null, null, null);
        }
    }

    private static async Task DownloadFileAsync(string url, string destinationPath)
    {
        using var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        resp.EnsureSuccessStatusCode();
        using var src = await resp.Content.ReadAsStreamAsync();
        using var dst = File.Create(destinationPath);
        await src.CopyToAsync(dst);
    }

    private static string UnwrapSingleRootDirectory(string extractDir)
    {
        var files = Directory.GetFiles(extractDir);
        var dirs = Directory.GetDirectories(extractDir);
        if (files.Length == 0 && dirs.Length == 1)
            return dirs[0];
        return extractDir;
    }

    private static void CopyDirectoryRecursive(string sourceDir, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        foreach (var file in Directory.GetFiles(sourceDir))
        {
            var dest = Path.Combine(destinationDir, Path.GetFileName(file));
            File.Copy(file, dest, overwrite: true);
        }
        foreach (var dir in Directory.GetDirectories(sourceDir))
        {
            var destSub = Path.Combine(destinationDir, Path.GetFileName(dir));
            CopyDirectoryRecursive(dir, destSub);
        }
    }

    private static void WriteOrMergeRadioIni(string iniPath, RadioInstallOptions options)
    {
        if (File.Exists(iniPath))
        {
            File.Copy(iniPath, iniPath + ".bak", overwrite: true);
            var lines = File.ReadAllLines(iniPath).ToList();
            var replacements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["name"] = options.StationName,
                ["station_name"] = options.StationName,
                ["stationname"] = options.StationName,
                ["logo"] = "logo.png",
                ["logofile"] = "logo.png",
                ["music_dir"] = "music",
                ["musicfolder"] = "music",
                ["pause_on_exit"] = options.PauseOnVehicleExit ? "1" : "0",
                ["pauseonvehicleexit"] = options.PauseOnVehicleExit ? "1" : "0",
                ["resume_position"] = options.ResumeExactPosition ? "1" : "0",
                ["resumeexactposition"] = options.ResumeExactPosition ? "1" : "0",
                ["shuffle"] = options.ShuffleOnStart ? "1" : "0",
                ["shuffleonstart"] = options.ShuffleOnStart ? "1" : "0",
                ["loop"] = options.LoopPlaylist ? "1" : "0",
                ["loopplaylist"] = options.LoopPlaylist ? "1" : "0",
                ["normalize"] = options.NormalizeVolume ? "1" : "0",
                ["normalizevolume"] = options.NormalizeVolume ? "1" : "0",
                ["hotkey"] = options.MenuHotkey,
                ["menuhotkey"] = options.MenuHotkey,
            };

            bool changed = false;
            for (int i = 0; i < lines.Count; i++)
            {
                var m = Regex.Match(lines[i], @"^\s*([A-Za-z0-9_]+)\s*=");
                if (!m.Success) continue;
                var key = m.Groups[1].Value;
                if (replacements.TryGetValue(key, out var newVal))
                {
                    lines[i] = $"{key}={newVal}";
                    changed = true;
                }
            }

            if (changed)
            {
                File.WriteAllLines(iniPath, lines);
                return;
            }
        }

        var iniContent = string.Join(Environment.NewLine, new[]
        {
            "; Generated by Covenant",
            "[Station]",
            $"Name={options.StationName}",
            "Subtitle=Local music",
            "LogoFile=logo.png",
            "MusicFolder=music",
            "PlaylistManifest=playlist.json",
            "ShowHudTrackInfo=1",
            "HudLayout=logo_station_artist_title",
            "",
            "[Playback]",
            $"PauseOnVehicleExit={(options.PauseOnVehicleExit ? 1 : 0)}",
            $"ResumeExactPosition={(options.ResumeExactPosition ? 1 : 0)}",
            $"FadeDurationMs={options.FadeDurationMs}",
            $"SpatialMuffling={(options.SpatialMuffling ? 1 : 0)}",
            $"ShuffleOnStart={(options.ShuffleOnStart ? 1 : 0)}",
            $"LoopPlaylist={(options.LoopPlaylist ? 1 : 0)}",
            $"NormalizeVolume={(options.NormalizeVolume ? 1 : 0)}",
            "",
            "[Controls]",
            $"MenuHotkey={options.MenuHotkey}",
            "NextTrackHotkey=N",
            "PrevTrackHotkey=B",
            "PlayPauseHotkey=P",
            "",
            "[Sources]",
            "LocalEnabled=1",
            "DefaultSource=local",
            "SpotifyEnabled=1",
            "YouTubeFile=youtube.txt",
        });
        File.WriteAllText(iniPath, iniContent);
    }

    public static (int HealthyPorts, int IssuePorts, string Report) CheckPorts(
        IEnumerable<PortDefinition> selectedPorts)
    {
        var lines = new List<string>();
        int healthy = 0;
        int issues = 0;

        foreach (var port in selectedPorts)
        {
            lines.Add($"=== {port.Name} ===");
            if (string.IsNullOrWhiteSpace(port.DetectedPath) || !Directory.Exists(port.DetectedPath))
            {
                lines.Add("  [MISSING] Port folder is not set or does not exist.");
                issues++;
                continue;
            }

            bool portOk = true;
            lines.Add($"  [OK] Folder: {port.DetectedPath}");

            bool hasVise = port.ViseFiles.Any(f => File.Exists(Path.Combine(port.DetectedPath, f)));
            lines.Add(hasVise ? "  [OK] VISE installed" : "  [MISSING] VISE not found (xinput1_4.dll / vise_core.dll)");
            if (!hasVise) portOk = false;

            bool hasRadioPlugin = HasCustomRadioPlugin(port.DetectedPath, port);
            lines.Add(hasRadioPlugin ? "  [OK] Custom Radio plugin present" : "  [MISSING] GTA-6-Custom-Radio-Station plugin not found");
            if (!hasRadioPlugin) portOk = false;

            var targetDir = ResolvePluginDirectory(port.DetectedPath, port);
            var logoPath = Path.Combine(targetDir, "logo.png");
            bool hasLogo = File.Exists(logoPath) && new FileInfo(logoPath).Length > 100;
            lines.Add(hasLogo ? "  [OK] logo.png present" : "  [MISSING] logo.png is missing or empty");
            if (!hasLogo) portOk = false;

            var iniPath = Path.Combine(targetDir, "radio.ini");
            bool hasIni = File.Exists(iniPath) && new FileInfo(iniPath).Length > 0;
            lines.Add(hasIni ? "  [OK] radio.ini present" : "  [MISSING] radio.ini is missing");
            if (!hasIni) portOk = false;

            var playlistPath = Path.Combine(targetDir, "playlist.json");
            bool hasPlaylist = false;
            if (File.Exists(playlistPath))
            {
                try
                {
                    using var _ = JsonDocument.Parse(File.ReadAllText(playlistPath));
                    hasPlaylist = true;
                }
                catch { hasPlaylist = false; }
            }
            lines.Add(hasPlaylist ? "  [OK] playlist.json valid" : "  [MISSING] playlist.json is missing or invalid");
            if (!hasPlaylist) portOk = false;

            var musicDir = Path.Combine(targetDir, "music");
            int trackCount = 0;
            if (Directory.Exists(musicDir))
            {
                var exts = new[] { ".mp3", ".flac", ".wav", ".ogg", ".m4a", ".aac", ".opus" };
                trackCount = Directory.EnumerateFiles(musicDir)
                    .Count(f => exts.Contains(Path.GetExtension(f).ToLowerInvariant()));
            }
            lines.Add(trackCount > 0 ? $"  [OK] Music: {trackCount} track(s)" : "  [INFO] music/ folder is empty");

            var luaPath = Path.Combine(port.DetectedPath, "scripts", "gta6_covenant_radio.lua");
            bool hasLua = File.Exists(luaPath);
            lines.Add(hasLua ? "  [OK] Companion script present" : "  [MISSING] scripts/gta6_covenant_radio.lua is missing");
            if (!hasLua) portOk = false;

            lines.Add(portOk ? "  Status: ALL GOOD" : "  Status: REPAIR NEEDED (click Repair)");
            lines.Add("");

            if (portOk) healthy++; else issues++;
        }

        return (healthy, issues, string.Join(Environment.NewLine, lines));
    }

    public static async Task<int> RepairPortsAsync(
        IEnumerable<PortDefinition> selectedPorts,
        IReadOnlyList<TrackItem> tracks,
        RadioInstallOptions options,
        string appBaseDir,
        Action<string> onStatus,
        Action<string> onLog)
    {
        onLog("Starting repair: verifying VISE, plugin, logo.png, radio.ini, playlist.json and tracks...");
        return await InstallToPortsAsync(selectedPorts, tracks, options, appBaseDir, onStatus, onLog);
    }

    public static int UninstallFromPorts(
        IEnumerable<PortDefinition> selectedPorts,
        Action<string> onLog)
    {
        int removedPorts = 0;

        foreach (var port in selectedPorts)
        {
            if (string.IsNullOrWhiteSpace(port.DetectedPath) || !Directory.Exists(port.DetectedPath))
            {
                onLog($"Skipping {port.Name}: folder is not set.");
                continue;
            }

            int removedFiles = 0;
            var candidateDirs = new[]
            {
                ResolvePluginDirectory(port.DetectedPath, port),
                Path.Combine(port.DetectedPath, port.PluginSubPath),
                Path.Combine(port.DetectedPath, port.AltPluginSubPath),
            }.Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var targetDir in candidateDirs)
            {
                if (!Directory.Exists(targetDir)) continue;

                // Remove only tracks listed in Covenant playlist.json
                var playlistPath = Path.Combine(targetDir, "playlist.json");
                var musicDir = Path.Combine(targetDir, "music");
                if (File.Exists(playlistPath))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(playlistPath));
                        if (doc.RootElement.TryGetProperty("tracks", out var tracksEl) && Directory.Exists(musicDir))
                        {
                            foreach (var t in tracksEl.EnumerateArray())
                            {
                                if (t.TryGetProperty("fileName", out var fnEl))
                                {
                                    var fn = fnEl.GetString();
                                    if (!string.IsNullOrWhiteSpace(fn))
                                    {
                                        var fp = Path.Combine(musicDir, fn);
                                        if (File.Exists(fp)) { File.Delete(fp); removedFiles++; }
                                    }
                                }
                            }
                        }
                    }
                    catch { }

                    File.Delete(playlistPath);
                    removedFiles++;
                }

                // Remove logo.png
                var logoPath = Path.Combine(targetDir, "logo.png");
                if (File.Exists(logoPath)) { File.Delete(logoPath); removedFiles++; }

                // Restore previous radio.ini.bak if present, otherwise remove Covenant radio.ini
                var iniPath = Path.Combine(targetDir, "radio.ini");
                var bakPath = iniPath + ".bak";
                if (File.Exists(bakPath))
                {
                    File.Copy(bakPath, iniPath, overwrite: true);
                    File.Delete(bakPath);
                    onLog($"{port.Name}: restored previous radio.ini backup.");
                }
                else if (File.Exists(iniPath))
                {
                    File.Delete(iniPath);
                    removedFiles++;
                }

                // Clean empty folders without touching unrelated user files
                TryDeleteIfEmpty(musicDir);
                TryDeleteIfEmpty(targetDir);
            }

            // Remove only Covenant companion Luau script
            var luaPath = Path.Combine(port.DetectedPath, "scripts", "gta6_covenant_radio.lua");
            if (File.Exists(luaPath)) { File.Delete(luaPath); removedFiles++; }

            onLog($"{port.Name}: removed {removedFiles} Covenant file(s) (game and other mods untouched).");
            removedPorts++;
        }

        return removedPorts;
    }

    private static void TryDeleteIfEmpty(string dir)
    {
        try
        {
            if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                Directory.Delete(dir);
        }
        catch { }
    }
}
