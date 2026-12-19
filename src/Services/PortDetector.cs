using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Covenant.Models;
using Microsoft.Win32;

namespace Covenant.Services;

public static class PortDetector
{
    private static readonly Regex VersionRegex = new(@"(?<![a-zA-Z0-9])v?(\d+\.\d+(?:\.\d+){0,2})(?![a-zA-Z0-9])", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly HashSet<string> SkipFolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "WinSxS", "System32", "SysWOW64", "$Recycle.Bin", "System Volume Information",
        "ProgramData", "WindowsApps", "Recovery", "PerfLogs", "node_modules", ".git", "obj", "bin"
    };

    public static string ExtractVersionLabel(string folder)
    {
        try
        {
            var leaf = Path.GetFileName(folder.TrimEnd('\\'));
            var m = VersionRegex.Match(leaf);
            if (m.Success) return m.Groups[1].Value;

            var parent = Path.GetDirectoryName(folder.TrimEnd('\\'));
            if (!string.IsNullOrEmpty(parent))
            {
                var parentLeaf = Path.GetFileName(parent.TrimEnd('\\'));
                var pm = VersionRegex.Match(parentLeaf);
                if (pm.Success) return pm.Groups[1].Value;
            }

            foreach (var exe in Directory.EnumerateFiles(folder, "*.exe", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileName(exe).ToLowerInvariant();
                if (name.Contains("covenant") || name.Contains("setup") || name.Contains("installer") || name.Contains("uninstall"))
                    continue;
                try
                {
                    var vi = FileVersionInfo.GetVersionInfo(exe);
                    var raw = !string.IsNullOrWhiteSpace(vi.ProductVersion) ? vi.ProductVersion : vi.FileVersion;
                    if (!string.IsNullOrWhiteSpace(raw))
                    {
                        var em = VersionRegex.Match(raw);
                        if (em.Success && em.Groups[1].Value != "0.0" && em.Groups[1].Value != "0.0.0")
                            return em.Groups[1].Value;
                    }
                }
                catch { }
            }

            return string.IsNullOrWhiteSpace(leaf) ? "Installed" : leaf;
        }
        catch
        {
            return "Installed";
        }
    }

    private static Version ParseVersionSortKey(string label)
    {
        var m = VersionRegex.Match(label ?? string.Empty);
        if (m.Success)
        {
            var parts = m.Groups[1].Value.Split('.');
            int maj = parts.Length > 0 && int.TryParse(parts[0], out var a) ? a : 0;
            int min = parts.Length > 1 && int.TryParse(parts[1], out var b) ? b : 0;
            int pat = parts.Length > 2 && int.TryParse(parts[2], out var c) ? c : 0;
            return new Version(maj, min, pat);
        }
        return new Version(0, 0, 0);
    }

    public static List<PortDefinition> LoadAndScan(string configPath)
    {
        if (!File.Exists(configPath))
            return new List<PortDefinition>();

        var json = File.ReadAllText(configPath);
        var manifest = JsonSerializer.Deserialize<PortsManifest>(json);
        if (manifest?.Ports == null)
            return new List<PortDefinition>();

        var drives = DriveInfo.GetDrives()
            .Where(d => d.DriveType == DriveType.Fixed && d.IsReady)
            .Select(d => d.RootDirectory.FullName)
            .ToList();

        // 1. Collect folders of previously launched or currently running executables (fast registry + process check)
        var discoveredExeDirs = CollectKnownExeDirectories();

        // 2. Collect shallow scan roots (OneDrive Desktop, Downloads, Documents, AppData, Games, Tools, drives)
        var scanRoots = CollectScanRoots(drives);

        // 3. Shallow scan folders (depth <= 4) so portable ports & target\release builds are detected without freezing
        var foundFolders = ShallowScanForExecutables(scanRoots, maxDepth: 4);

        var allCandidateDirs = new HashSet<string>(discoveredExeDirs, StringComparer.OrdinalIgnoreCase);
        foreach (var f in foundFolders) allCandidateDirs.Add(f);

        foreach (var port in manifest.Ports)
        {
            var exactCandidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rawPath in port.SearchPaths)
            {
                var expanded = Environment.ExpandEnvironmentVariables(rawPath);
                exactCandidates.Add(expanded);

                if (expanded.Length > 3 && expanded[1] == ':' && expanded[2] == '\\')
                {
                    var relativePart = expanded.Substring(3);
                    foreach (var drive in drives)
                        exactCandidates.Add(Path.Combine(drive, relativePart));
                }
            }

            var matchedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var dir in exactCandidates.Concat(allCandidateDirs))
            {
                if (!Directory.Exists(dir) || IsForbiddenRoot(dir)) continue;
                var full = Path.GetFullPath(dir).TrimEnd('\\');
                if (MatchesPort(full, port))
                {
                    matchedDirs.Add(full);
                }
            }

            // Expand sibling & direct child version folders (e.g. Victory/2.7.0, 2.6.0, 2.5.0)
            foreach (var seed in matchedDirs.ToList())
            {
                try
                {
                    foreach (var child in Directory.EnumerateDirectories(seed))
                    {
                        var full = Path.GetFullPath(child).TrimEnd('\\');
                        if (!IsForbiddenRoot(full) && MatchesPort(full, port))
                            matchedDirs.Add(full);
                    }

                    var parent = Directory.GetParent(seed)?.FullName;
                    if (!string.IsNullOrEmpty(parent) && !IsForbiddenRoot(parent))
                    {
                        foreach (var sibling in Directory.EnumerateDirectories(parent))
                        {
                            var full = Path.GetFullPath(sibling).TrimEnd('\\');
                            if (!IsForbiddenRoot(full) && MatchesPort(full, port))
                                matchedDirs.Add(full);
                        }
                    }
                }
                catch { }
            }

            port.AvailableVersions.Clear();
            var ranked = matchedDirs
                .Select(d => new { Path = d, Ver = ExtractVersionLabel(d), Score = ScorePortFolder(d) })
                .OrderByDescending(x => ParseVersionSortKey(x.Ver))
                .ThenByDescending(x => x.Score)
                .ToList();

            foreach (var item in ranked)
            {
                var hasVise = DetectVise(item.Path, port);
                var label = hasVise ? $"{item.Ver} · Installed (VISE)" : $"{item.Ver} · Installed";
                port.AvailableVersions.Add(new PortVersionOption
                {
                    Label = label,
                    VersionTag = item.Ver,
                    FolderPath = item.Path
                });
            }

            port.NotifyVersionsChanged();

            if (port.AvailableVersions.Count > 0)
            {
                port.SelectedVersion = port.AvailableVersions[0];
            }
            else
            {
                port.DetectedPath = string.Empty;
                port.IsDetected = false;
                port.HasVise = false;
                port.IsSelected = false;
            }
        }

        return manifest.Ports;
    }

    public static bool IsForbiddenRoot(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return true;
        try
        {
            var full = Path.GetFullPath(dir).TrimEnd('\\');
            // Drive root such as C: or D:
            if (full.Length <= 3) return true;

            var forbidden = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OneDrive"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "OneDrive", "Desktop"),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            };

            foreach (var f in forbidden)
            {
                if (string.IsNullOrWhiteSpace(f)) continue;
                var norm = Path.GetFullPath(f).TrimEnd('\\');
                if (string.Equals(full, norm, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            // Also refuse generic top-level C:\Games or D:\Tools container folders directly
            var leaf = Path.GetFileName(full);
            var parent = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(parent) && parent.TrimEnd('\\').Length <= 2 &&
                (leaf.Equals("Games", StringComparison.OrdinalIgnoreCase) ||
                 leaf.Equals("Tools", StringComparison.OrdinalIgnoreCase) ||
                 leaf.Equals("Downloads", StringComparison.OrdinalIgnoreCase) ||
                 leaf.Equals("Desktop", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            return false;
        }
        catch
        {
            return true;
        }
    }

    private static int ScorePortFolder(string dir)
    {
        int score = 0;
        try
        {
            if (File.Exists(Path.Combine(dir, "game_scarlett_master.exe"))) score += 100;
            if (File.Exists(Path.Combine(dir, "xinput1_4.dll"))) score += 40;
            if (File.Exists(Path.Combine(dir, "vise_core.dll"))) score += 40;
            if (Directory.Exists(Path.Combine(dir, "plugins"))) score += 20;
            if (Directory.Exists(Path.Combine(dir, "vicemods"))) score += 20;
        }
        catch { }
        return score;
    }

    private static bool MatchesPort(string dir, PortDefinition port)
    {
        if (IsForbiddenRoot(dir)) return false;

        try
        {
            var files = Directory.EnumerateFiles(dir, "*.exe", SearchOption.TopDirectoryOnly)
                .Select(Path.GetFileName)
                .Where(n => !string.IsNullOrEmpty(n))
                .Where(n =>
                {
                    var l = n!.ToLowerInvariant();
                    return !l.Contains("covenant") && !l.Contains("setup") &&
                           !l.Contains("installer") && !l.Contains("uninstall") && !l.Contains("updater");
                })
                .ToList();

            if (files.Count == 0) return false;

            // Exact match on .exe filename
            foreach (var exe in port.Executables)
            {
                if (files.Any(f => string.Equals(f, exe, StringComparison.OrdinalIgnoreCase)))
                {
                    // Distinguish AMD vs LarpCity for generic larp.exe
                    if (string.Equals(exe, "larp.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        bool looksAmd = dir.Contains("amd", StringComparison.OrdinalIgnoreCase)
                                        || files.Any(f => f!.Contains("amd", StringComparison.OrdinalIgnoreCase));
                        if (port.Id == "larp-amd" && !looksAmd) continue;
                        if (port.Id == "larp-city" && looksAmd) continue;
                    }
                    return true;
                }
            }

            // Flexible match for renamed or newer port builds
            return port.Id switch
            {
                "victory-bogdy" => files.Any(f =>
                    f!.Contains("victory", StringComparison.OrdinalIgnoreCase) ||
                    f.Contains("bogdy", StringComparison.OrdinalIgnoreCase)),
                "vodka" => files.Any(f => f!.Contains("vodka", StringComparison.OrdinalIgnoreCase)),
                "larp-amd" => files.Any(f => (f!.Contains("larp", StringComparison.OrdinalIgnoreCase) || f.Contains("cnf", StringComparison.OrdinalIgnoreCase)) &&
                    (f.Contains("amd", StringComparison.OrdinalIgnoreCase) || dir.Contains("amd", StringComparison.OrdinalIgnoreCase))),
                "larp-city" => files.Any(f => f!.Contains("larpcity", StringComparison.OrdinalIgnoreCase) ||
                    f.Contains("larp-city", StringComparison.OrdinalIgnoreCase) ||
                    ((f.Contains("larp", StringComparison.OrdinalIgnoreCase) || f.Contains("cnf", StringComparison.OrdinalIgnoreCase)) &&
                     !f.Contains("amd", StringComparison.OrdinalIgnoreCase) &&
                     !dir.Contains("amd", StringComparison.OrdinalIgnoreCase))),
                _ => false,
            };
        }
        catch
        {
            return false;
        }
    }

    private static HashSet<string> CollectKnownExeDirectories()
    {
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Running processes
        try
        {
            foreach (var proc in Process.GetProcesses())
            {
                try
                {
                    var name = proc.ProcessName.ToLowerInvariant();
                    if (name.Contains("victory") || name.Contains("bogdy") || name.Contains("vodka") ||
                        name.Contains("larp") || name.Contains("cnf") || name.Contains("scarlett"))
                    {
                        var path = proc.MainModule?.FileName;
                        if (!string.IsNullOrEmpty(path))
                        {
                            var d = Path.GetDirectoryName(path);
                            if (!string.IsNullOrEmpty(d)) dirs.Add(d);
                        }
                    }
                }
                catch { }
            }
        }
        catch { }

        // Windows AppCompatFlags Store remembers exact paths of launched .exe files
        ReadRegistryExeDirs(dirs, Registry.CurrentUser,
            @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store");

        // Windows MuiCache also records launched executable paths
        ReadRegistryExeDirs(dirs, Registry.CurrentUser,
            @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache");

        return dirs;
    }

    private static void ReadRegistryExeDirs(HashSet<string> dirs, RegistryKey hive, string subKeyPath)
    {
        try
        {
            using var key = hive.OpenSubKey(subKeyPath);
            if (key == null) return;
            foreach (var rawName in key.GetValueNames())
            {
                var clean = rawName;
                int dotExe = clean.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (dotExe <= 0) continue;
                clean = clean.Substring(0, dotExe + 4);

                if (clean.Length < 4 || clean[1] != ':') continue;
                var lower = clean.ToLowerInvariant();
                if (lower.Contains("victory") || lower.Contains("bogdy") || lower.Contains("vodka") ||
                    lower.Contains("larp") || lower.Contains("cnf") || lower.Contains("scarlett") ||
                    lower.Contains("gta6") || lower.Contains("game_scarlett_master"))
                {
                    var dir = Path.GetDirectoryName(clean);
                    if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                        dirs.Add(dir);
                }
            }
        }
        catch { }
    }

    private static List<string> CollectScanRoots(List<string> drives)
    {
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string? p)
        {
            if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
                roots.Add(p);
        }

        // Automatski pokriva i OneDrive\Desktop!
        TryAdd(Environment.GetFolderPath(Environment.SpecialFolder.Desktop));
        TryAdd(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        TryAdd(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
        TryAdd(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AmericasLauncher"));
        TryAdd(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AmericasLauncher", "sources"));
        TryAdd(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CNF-Larp-Community"));
        TryAdd(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"));

        foreach (var drive in drives)
        {
            TryAdd(Path.Combine(drive, "Games"));
            TryAdd(Path.Combine(drive, "Tools"));
            TryAdd(Path.Combine(drive, "G6"));
            TryAdd(drive);
        }

        return roots.ToList();
    }

    private static List<string> ShallowScanForExecutables(List<string> roots, int maxDepth)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<(string Dir, int Depth)>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in roots)
        {
            if (visited.Add(root))
                queue.Enqueue((root, 0));
        }

        int processedDirs = 0;
        const int maxDirsBudget = 2400;

        while (queue.Count > 0 && processedDirs < maxDirsBudget)
        {
            var (current, depth) = queue.Dequeue();
            processedDirs++;

            // Skip scanning Covenant's own install directory
            if (current.Equals(AppContext.BaseDirectory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                continue;

            if (!IsForbiddenRoot(current))
            {
                try
                {
                    foreach (var exe in Directory.EnumerateFiles(current, "*.exe", SearchOption.TopDirectoryOnly))
                    {
                        var name = Path.GetFileName(exe).ToLowerInvariant();
                        if (name.Contains("covenant") || name.Contains("setup") || name.Contains("installer") || name.Contains("uninstall")) continue;
                        if (name.Contains("victory") || name.Contains("bogdy") || name.Contains("vodka") ||
                            name.Contains("larp") || name.Contains("cnf") || name.Contains("scarlett") ||
                            name.Contains("gta6") || name == "game_scarlett_master.exe")
                        {
                            found.Add(current);
                            break;
                        }
                    }
                }
                catch { }
            }

            if (depth >= maxDepth) continue;

            try
            {
                foreach (var sub in Directory.EnumerateDirectories(current))
                {
                    var folderName = Path.GetFileName(sub);
                    if (SkipFolderNames.Contains(folderName)) continue;
                    // At drive root (e.g. C:\), descend only into port-relevant folders
                    bool isDriveRoot = current.Length <= 3;
                    if (isDriveRoot)
                    {
                        var fl = folderName.ToLowerInvariant();
                        bool relevant = fl.Contains("game") || fl.Contains("tool") || fl.Contains("gta") ||
                                        fl.Contains("vi") || fl.Contains("bogdy") || fl.Contains("vodka") ||
                                        fl.Contains("larp") || fl.Contains("cnf") || fl.Contains("city") ||
                                        fl.Contains("americas") || fl.Contains("scarlett") || fl.Contains("amd") ||
                                        fl.Contains("vice") || fl.Contains("rockstar") || fl.Contains("launcher") ||
                                        fl.Contains("g6") || fl.Contains("port");
                        if (!relevant) continue;
                    }
                    if (visited.Add(sub))
                        queue.Enqueue((sub, depth + 1));
                }
            }
            catch { }
        }

        return found.ToList();
    }

    public static bool DetectVise(string folder, PortDefinition port)
    {
        if (port.ViseFiles.Any(f => File.Exists(Path.Combine(folder, f))))
            return true;
        if (Directory.Exists(Path.Combine(folder, port.AltPluginSubPath)))
            return true;
        if (Directory.Exists(Path.Combine(folder, "plugins")))
            return true;
        return false;
    }
}
