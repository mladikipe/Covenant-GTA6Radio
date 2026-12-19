using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using Covenant.Models;
using Covenant.Services;

namespace Covenant;

public partial class QuickMenuWindow : Window
{
    private readonly Func<IReadOnlyList<PortDefinition>> _getPorts;
    private readonly Func<IReadOnlyList<TrackItem>> _getTracks;
    private string _activeSource = "local";
    private IntPtr _targetGameHwnd = IntPtr.Zero;

    public QuickMenuWindow(
        Func<IReadOnlyList<PortDefinition>> getPorts,
        Func<IReadOnlyList<TrackItem>> getTracks,
        string hotkeyText)
    {
        InitializeComponent();
        _getPorts = getPorts;
        _getTracks = getTracks;
        HotkeyHintText.Text = $"Press {hotkeyText} or Esc to close";
        RefreshState();
    }

    public void RefreshState(string? hotkeyText = null, IntPtr targetGameHwnd = default)
    {
        if (targetGameHwnd != IntPtr.Zero)
            _targetGameHwnd = targetGameHwnd;

        if (!string.IsNullOrWhiteSpace(hotkeyText))
            HotkeyHintText.Text = $"Press {hotkeyText} or Esc to close";

        LoadCurrentSourceFromIni();

        var tracks = _getTracks();
        QuickTracksList.ItemsSource = tracks;
        EmptyHint.Visibility = tracks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ApplySourceButtonStyles();
    }

    private void LoadCurrentSourceFromIni()
    {
        try
        {
            var firstPort = _getPorts().FirstOrDefault(p => p.IsDetected && !string.IsNullOrWhiteSpace(p.DetectedPath));
            if (firstPort == null) return;
            var iniPath = Path.Combine(RadioInstaller.ResolvePluginDirectory(firstPort.DetectedPath, firstPort), "radio.ini");
            if (!File.Exists(iniPath)) return;

            foreach (var raw in File.ReadAllLines(iniPath))
            {
                var m = Regex.Match(raw, @"^\s*DefaultSource\s*=\s*(.+)$", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    var val = m.Groups[1].Value.Trim().ToLowerInvariant();
                    if (val is "local" or "spotify" or "youtube")
                        _activeSource = val;
                    break;
                }
            }
        }
        catch { }
    }

    private void ApplySourceButtonStyles()
    {
        var primary = (Style)Application.Current.FindResource("PrimaryGoldButton");
        var ghost = (Style)Application.Current.FindResource("GhostButton");

        SrcLocalBtn.Style = _activeSource == "local" ? primary : ghost;
        SrcSpotifyBtn.Style = _activeSource == "spotify" ? primary : ghost;
        SrcYouTubeBtn.Style = _activeSource == "youtube" ? primary : ghost;
    }

    private void SetSource(string source, string label, bool enableSpotify)
    {
        _activeSource = source;
        ApplySourceButtonStyles();

        int updated = 0;
        foreach (var port in _getPorts().Where(p => p.IsDetected && !string.IsNullOrWhiteSpace(p.DetectedPath)))
        {
            foreach (var targetDir in RadioInstaller.ResolveAllPluginDirectories(port.DetectedPath, port))
            {
                var iniPath = Path.Combine(targetDir, "radio.ini");
                if (!File.Exists(iniPath)) continue;

                try
                {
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
                    updated++;
                }
                catch { }
            }
        }

        if (source == "local")
        {
            QuickStatusText.Text = updated > 0
                ? "Local Music saved (Spotify OFF in radio.ini). Restart game or press Page Down."
                : "Local Music selected (close Spotify or press Page Down in-game).";
        }
        else if (source == "spotify")
        {
            QuickStatusText.Text = updated > 0
                ? "Spotify enabled in radio.ini. Keep Spotify open & press Page Down in-game."
                : "Spotify selected.";
        }
        else
        {
            QuickStatusText.Text = updated > 0
                ? "YouTube saved (Spotify OFF in radio.ini). Add links to youtube.txt."
                : "YouTube selected.";
        }
    }

    private void SelectLocal_Click(object sender, RoutedEventArgs e) => SetSource("local", "Local Music", enableSpotify: false);
    private void SelectSpotify_Click(object sender, RoutedEventArgs e) => SetSource("spotify", "Spotify", enableSpotify: true);
    private void SelectYouTube_Click(object sender, RoutedEventArgs e) => SetSource("youtube", "YouTube", enableSpotify: false);

    private void SendKeyToGame(byte vk, string message)
    {
        var target = _targetGameHwnd;
        QuickStatusText.Text = message;
        if (target != IntPtr.Zero)
        {
            Hide();
            _ = Task.Run(() => GlobalHotkeyService.SendVirtualKey(vk, target));
        }
        else
        {
            _ = Task.Run(() => GlobalHotkeyService.SendVirtualKey(vk));
        }
    }

    private void CycleInGameSource_Click(object sender, RoutedEventArgs e) =>
        SendKeyToGame(GlobalHotkeyService.VK_NEXT, "Sent Page Down to game to switch source.");

    private void OpenMusicFolder_Click(object sender, RoutedEventArgs e)
    {
        var port = _getPorts().FirstOrDefault(p => p.IsDetected && !string.IsNullOrWhiteSpace(p.DetectedPath));
        if (port == null)
        {
            QuickStatusText.Text = "No detected port folder yet.";
            return;
        }
        var musicDir = Path.Combine(RadioInstaller.ResolvePluginDirectory(port.DetectedPath, port), "music");
        try
        {
            Directory.CreateDirectory(musicDir);
            Process.Start(new ProcessStartInfo { FileName = musicDir, UseShellExecute = true });
            QuickStatusText.Text = "Opened music folder.";
        }
        catch (Exception ex)
        {
            QuickStatusText.Text = $"Could not open folder: {ex.Message}";
        }
    }

    private void PrevTrack_Click(object sender, RoutedEventArgs e) =>
        SendKeyToGame(GlobalHotkeyService.VK_HOME, "Sent Previous track (Home).");

    private void PlayPause_Click(object sender, RoutedEventArgs e) =>
        SendKeyToGame(GlobalHotkeyService.VK_PAUSE, "Sent Play / Pause (Pause).");

    private void NextTrack_Click(object sender, RoutedEventArgs e) =>
        SendKeyToGame(GlobalHotkeyService.VK_END, "Sent Next track (End).");

    private void Header_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
            Hide();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Hide();
}
