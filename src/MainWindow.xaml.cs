using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Covenant.Models;
using Covenant.Services;
using Microsoft.Win32;

namespace Covenant;

public partial class MainWindow : Window
{
    private static readonly string[] AllowedExt = { ".mp3", ".flac", ".wav", ".ogg", ".m4a", ".aac", ".opus" };
    private readonly ObservableCollection<PortDefinition> _ports = new();
    private readonly ObservableCollection<TrackItem> _tracks = new();
    private readonly DiscordRpcService _discord = new();
    private readonly GlobalHotkeyService _hotkey = new();
    private readonly GameWatcherService _watcher = new();
    private readonly TrayIconService _tray = new();
    private readonly PassengerServerService _passenger;
    private readonly DispatcherTimer _rpcTimer = new();
    private readonly bool _watchMode;
    private bool _lifecycleLoading = true;
    private bool _discordLoading = true;
    private bool _trayTipShown;
    private IntPtr _lastGameHwnd = IntPtr.Zero;
    private QuickMenuWindow? _quickMenu;

    public MainWindow()
    {
        InitializeComponent();
        _watchMode = Environment.GetCommandLineArgs()
            .Any(a => a.Equals("--watch", StringComparison.OrdinalIgnoreCase));

        PortsList.ItemsSource = _ports;
        TracksList.ItemsSource = _tracks;
        _hotkey.HotkeyPressed += () => Dispatcher.Invoke(ToggleQuickMenu);

        _passenger = new PassengerServerService(
            () => string.IsNullOrWhiteSpace(StationNameBox.Text) ? "Covenant" : StationNameBox.Text.Trim(),
            () => _watcher.IsGameRunning,
            () => _ports.ToList(),
            () => _tracks.ToList(),
            GetActiveGameWindowHandle);

        _tray.ShowRequested += () => Dispatcher.Invoke(RestoreFromTray);
        _tray.QuickMenuRequested += () => Dispatcher.Invoke(ToggleQuickMenu);
        _tray.CheckUpdatesRequested += () => Dispatcher.Invoke(() =>
        {
            RestoreFromTray();
            CheckUpdates_Click(this, new RoutedEventArgs());
        });
        _tray.ExitRequested += () => Dispatcher.Invoke(() => ShutdownCleanly(restoreVolume: true));
        _tray.Initialize();

        LoadLifecycleUi();
        InitDiscordRpc();

        _watcher.GameStarted += name => Dispatcher.Invoke(() => OnGameStarted(name));
        _watcher.GameStopped += () => Dispatcher.Invoke(OnGameStopped);

        _rpcTimer.Interval = TimeSpan.FromSeconds(4);
        _rpcTimer.Tick += (_, _) => UpdateDiscordTrackPresence();

        if (_watchMode)
        {
            ShowInTaskbar = false;
            WindowState = WindowState.Minimized;
        }

        Loaded += MainWindow_Loaded;
    }

    private IntPtr GetActiveGameWindowHandle()
    {
        var fg = GlobalHotkeyService.GetForegroundWindow();
        var selfHwnd = new WindowInteropHelper(this).Handle;
        var quickHwnd = _quickMenu != null ? new WindowInteropHelper(_quickMenu).Handle : IntPtr.Zero;
        if (fg != IntPtr.Zero && fg != selfHwnd && fg != quickHwnd)
        {
            _lastGameHwnd = fg;
        }
        return _lastGameHwnd;
    }

    private void StartPassengerMode()
    {
        try
        {
            if (!_passenger.IsRunning)
                _passenger.Start();
            RenderPassengerQr();
        }
        catch { }
    }

    private void RenderPassengerQr()
    {
        try
        {
            var bytes = _passenger.GenerateQrPngBytes();
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.StreamSource = new MemoryStream(bytes);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            QrCodeImage.Source = bmp;
            PhoneUrlBox.Text = _passenger.AccessUrl;
        }
        catch { }
    }

    private void CopyPhoneUrl_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(PhoneUrlBox.Text))
            {
                Clipboard.SetText(PhoneUrlBox.Text);
                StatusText.Text = "Copied Passenger Mode link to clipboard.";
            }
        }
        catch { }
    }

    private void RefreshQr_Click(object sender, RoutedEventArgs e)
    {
        _passenger.RegenerateToken();
        RenderPassengerQr();
        StatusText.Text = "Generated new Passenger Mode QR code.";
    }

    private void RestoreVolume_Click(object sender, RoutedEventArgs e)
    {
        var (count, names) = VolumeMixerService.RestoreSnapshot();
        StatusText.Text = count > 0
            ? $"Restored Volume Mixer for: {string.Join(", ", names)}"
            : "Volume Mixer is already at saved levels.";
    }

    private void ShutdownCleanly(bool restoreVolume = true)
    {
        if (restoreVolume) VolumeMixerService.RestoreSnapshot();
        Close();
        Application.Current.Shutdown();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (_watchMode && !_watcher.IsGameRunning)
        {
            HideToTray(showTip: false);
        }
        else if (!_watchMode)
        {
            // Bring window cleanly to front after installer Launch or shortcut click
            RestoreFromTray();
            Topmost = true;
            Topmost = false;
            Focus();
            StartDiscordIfEnabled();
        }

        // Snapshot healthy Windows Volume Mixer levels before GTA 6 launches
        _ = Task.Run(() => VolumeMixerService.CaptureSnapshot(onlyUpgradeHealthy: false));
        StartPassengerMode();

        await LoadPortsAsync();
        _watcher.RegisterPortExecutables(_ports.SelectMany(p => p.Executables));
        // On normal interactive launch, don't immediately auto-minimize if a game/matching process is already running
        _watcher.Start(suppressInitialEvent: !_watchMode);
        _rpcTimer.Start();

        _ = LoadPortReleaseVersionsAsync();
        _ = CheckUpdatesSilentAsync();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (!_lifecycleLoading && WindowState == WindowState.Minimized && MinimizeToTrayCheck?.IsChecked == true)
        {
            HideToTray(showTip: true);
        }
    }

    private void HideToTray(bool showTip)
    {
        ShowInTaskbar = false;
        Hide();
        if (showTip && !_trayTipShown)
        {
            _trayTipShown = true;
            _tray.ShowBalloon("Covenant", "Running in the system tray. Press Ctrl + Shift + K for Quick Menu.");
        }
    }

    private void RestoreFromTray()
    {
        ShowInTaskbar = true;
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private async Task LoadPortReleaseVersionsAsync()
    {
        try
        {
            var list = _ports.ToList();
            if (list.Count == 0) return;
            await UpdateChecker.FetchPortVersionTagsAsync(list);
        }
        catch { }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (_watchMode)
        {
            new WindowInteropHelper(this).EnsureHandle();
        }
        RegisterQuickMenuHotkey();
    }

    private void LoadLifecycleUi()
    {
        _lifecycleLoading = true;
        try
        {
            var cfg = GameWatcherService.LoadLifecycleSettings();
            MinimizeToTrayCheck.IsChecked = cfg.MinimizeToTray;
            AutoMinimizeCheck.IsChecked = cfg.AutoMinimizeOnGameStart;
            AutoCloseCheck.IsChecked = cfg.AutoCloseOnGameExit;
            AutoStartWatchCheck.IsChecked = cfg.WatchWithWindows;
        }
        finally
        {
            _lifecycleLoading = false;
        }
    }

    private void Lifecycle_Changed(object sender, RoutedEventArgs e)
    {
        if (_lifecycleLoading || MinimizeToTrayCheck == null || AutoMinimizeCheck == null || AutoCloseCheck == null || AutoStartWatchCheck == null)
            return;

        var cfg = new LifecycleSettings
        {
            MinimizeToTray = MinimizeToTrayCheck.IsChecked == true,
            AutoMinimizeOnGameStart = AutoMinimizeCheck.IsChecked == true,
            AutoCloseOnGameExit = AutoCloseCheck.IsChecked == true,
            WatchWithWindows = AutoStartWatchCheck.IsChecked == true,
        };
        GameWatcherService.SaveLifecycleSettings(cfg);
        GameWatcherService.SetAutoStartWithWindows(cfg.WatchWithWindows);
    }

    private void OnGameStarted(string processName)
    {
        // Refresh healthy volume snapshot right as GTA 6 starts (never overwrites good levels with 0%/1% glitches)
        _ = Task.Run(() => VolumeMixerService.CaptureSnapshot(onlyUpgradeHealthy: true));

        StartDiscordIfEnabled();
        UpdateDiscordTrackPresence();

        // Always hide cleanly to system tray when entering GTA 6 so Discord RPC, Ctrl+Shift+K and Phone Mode stay alive quietly
        if (_watchMode || AutoMinimizeCheck.IsChecked == true)
        {
            HideToTray(showTip: false);
        }

        StatusText.Text = $"GTA 6 detected ({processName}) — running quietly in system tray.";
    }

    private void OnGameStopped()
    {
        _discord.Stop();
        _passenger.Stop();
        _quickMenu?.Hide();

        // Restore any apps (Firefox, Spotify, Chrome, Discord...) muted or lowered by audio hooks
        VolumeMixerService.RestoreSnapshot();

        if (AutoCloseCheck.IsChecked == true)
        {
            ShutdownCleanly(restoreVolume: false);
            return;
        }

        if (_watchMode)
        {
            HideToTray(showTip: false);
            return;
        }

        StatusText.Text = "GTA 6 closed — Volume Mixer restored.";
    }

    private void RegisterQuickMenuHotkey()
    {
        var hk = string.IsNullOrWhiteSpace(MenuHotkeyBox.Text) ? "Ctrl + Shift + K" : MenuHotkeyBox.Text.Trim();
        var ok = _hotkey.Register(this, hk);
        if (!ok)
        {
            StatusText.Text = $"Could not register hotkey '{hk}' — try a different combination.";
        }
        else if (_hotkey.IsUsingFallbackHook)
        {
            StatusText.Text = $"Hotkey '{hk}' active (compatibility hook).";
        }
    }

    private void ToggleQuickMenu()
    {
        var hk = string.IsNullOrWhiteSpace(MenuHotkeyBox.Text) ? "Ctrl + Shift + K" : MenuHotkeyBox.Text.Trim();
        if (_quickMenu == null)
            _quickMenu = new QuickMenuWindow(() => _ports.ToList(), () => _tracks.ToList(), hk);

        if (_quickMenu.IsVisible)
        {
            _quickMenu.Hide();
        }
        else
        {
            var fgHwnd = GlobalHotkeyService.GetForegroundWindow();
            var selfHwnd = new WindowInteropHelper(this).Handle;
            var quickHwnd = new WindowInteropHelper(_quickMenu).Handle;
            var targetHwnd = (fgHwnd != IntPtr.Zero && fgHwnd != selfHwnd && fgHwnd != quickHwnd)
                ? fgHwnd
                : IntPtr.Zero;

            _quickMenu.RefreshState(hk, targetHwnd);
            _quickMenu.Show();
            _quickMenu.Activate();
        }
    }

    private void OpenQuickMenu_Click(object sender, RoutedEventArgs e)
    {
        RegisterQuickMenuHotkey();
        ToggleQuickMenu();
    }

    private void InitDiscordRpc()
    {
        _discordLoading = true;
        try
        {
            var iniPath = Path.Combine(AppContext.BaseDirectory, "config", "radio.ini");
            _discord.LoadSettings(iniPath);
            DiscordEnabledCheck.IsChecked = _discord.Current.Enabled;
            DiscordRadioTrackCheck.IsChecked = _discord.Current.ShowRadioTrack;
            DiscordSpotifyCheck.IsChecked = _discord.Current.ShowSpotifyTrack;
            DiscordStreetCheck.IsChecked = _discord.Current.ShowStreetName;
            DiscordShowBadgeCheck.IsChecked = _discord.Current.ShowSmallBadge;
            DiscordTimerCheck.IsChecked = _discord.Current.ShowElapsedTimer;
            DiscordAppIdBox.Text = _discord.Current.AppId;
            DiscordDetailsBox.Text = _discord.Current.Details;
            DiscordIdleStateBox.Text = string.IsNullOrWhiteSpace(_discord.Current.IdleState)
                ? "Covenant Radio \u00B7 Vice City"
                : _discord.Current.IdleState;
            DiscordAssetKeyBox.Text = _discord.Current.LargeImageKey;
            DiscordSmallAssetKeyBox.Text = _discord.Current.SmallImageKey;
            DiscordSmallAssetKeyBox.IsEnabled = _discord.Current.ShowSmallBadge;
        }
        finally
        {
            _discordLoading = false;
        }
        UpdateDiscordPreviewCard();
    }

    private void DiscordPreview_Changed(object sender, RoutedEventArgs e)
    {
        if (_discordLoading) return;
        if (DiscordSmallAssetKeyBox != null && DiscordShowBadgeCheck != null)
            DiscordSmallAssetKeyBox.IsEnabled = DiscordShowBadgeCheck.IsChecked == true;
        UpdateDiscordPreviewCard();
    }

    private void DiscordPreview_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_discordLoading) return;
        UpdateDiscordPreviewCard();
    }

    private void UpdateDiscordPreviewCard()
    {
        if (DiscordPreviewDetails == null || DiscordPreviewState == null || DiscordPreviewBadge == null || DiscordPreviewTimer == null)
            return;
        var details = string.IsNullOrWhiteSpace(DiscordDetailsBox?.Text) ? "Grand Theft Auto VI" : DiscordDetailsBox.Text.Trim();
        DiscordPreviewDetails.Text = details;
        DiscordPreviewState.Text = BuildPresenceState();
        DiscordPreviewBadge.Visibility = DiscordShowBadgeCheck?.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        DiscordPreviewTimer.Visibility = DiscordTimerCheck?.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void StartDiscordIfEnabled()
    {
        if (_discord.Current.Enabled && !string.IsNullOrWhiteSpace(_discord.Current.AppId) && !_discord.IsActive)
        {
            _discord.Apply(_discord.Current, StationNameBox.Text, BuildPresenceState());
        }
    }

    private List<string> GetActivePluginDirectories()
    {
        var dirs = new List<string>();
        try
        {
            foreach (var port in _ports.Where(p => p.IsDetected && !string.IsNullOrWhiteSpace(p.DetectedPath)))
            {
                dirs.AddRange(RadioInstaller.ResolveAllPluginDirectories(port.DetectedPath, port));
                var rootScripts = Path.Combine(port.DetectedPath, "scripts");
                if (Directory.Exists(rootScripts)) dirs.Add(rootScripts);
            }
        }
        catch { }
        return dirs;
    }

    private string BuildPresenceState()
    {
        var station = string.IsNullOrWhiteSpace(StationNameBox.Text) ? "Covenant" : StationNameBox.Text.Trim();
        var allowRadio = DiscordRadioTrackCheck != null ? DiscordRadioTrackCheck.IsChecked == true : _discord.Current.ShowRadioTrack;
        var allowSpotify = DiscordSpotifyCheck != null ? DiscordSpotifyCheck.IsChecked == true : _discord.Current.ShowSpotifyTrack;
        var allowStreet = DiscordStreetCheck != null ? DiscordStreetCheck.IsChecked == true : _discord.Current.ShowStreetName;

        var live = (allowRadio || allowStreet)
            ? GameWatcherService.GetLiveRadioStatus(GetActivePluginDirectories())
            : new RadioLiveStatus();

        string primary;
        if (allowRadio && !string.IsNullOrWhiteSpace(live.Track))
        {
            primary = $"\U0001F4FB {live.Track}";
        }
        else if (allowSpotify)
        {
            var spotifyTrack = GameWatcherService.GetCurrentSpotifyTrack();
            if (!string.IsNullOrWhiteSpace(spotifyTrack))
            {
                primary = $"\U0001F3A7 {spotifyTrack}";
            }
            else
            {
                var idle = DiscordIdleStateBox != null && !string.IsNullOrWhiteSpace(DiscordIdleStateBox.Text)
                    ? DiscordIdleStateBox.Text.Trim()
                    : (!string.IsNullOrWhiteSpace(_discord.Current.IdleState)
                        ? _discord.Current.IdleState
                        : $"{station} Radio \u00B7 Vice City");
                primary = $"\U0001F4FB {idle}";
            }
        }
        else
        {
            var idle = DiscordIdleStateBox != null && !string.IsNullOrWhiteSpace(DiscordIdleStateBox.Text)
                ? DiscordIdleStateBox.Text.Trim()
                : (!string.IsNullOrWhiteSpace(_discord.Current.IdleState)
                    ? _discord.Current.IdleState
                    : $"{station} Radio \u00B7 Vice City");
            primary = $"\U0001F4FB {idle}";
        }

        if (allowStreet && !string.IsNullOrWhiteSpace(live.Street))
        {
            return $"{primary} \u00B7 \U0001F4CD {live.Street}";
        }

        return primary;
    }

    private void UpdateDiscordTrackPresence()
    {
        UpdateDiscordPreviewCard();
        if (!_discord.IsActive) return;
        _discord.UpdatePresence(BuildPresenceState(), StationNameBox.Text);
    }

    private void ApplyDiscord_Click(object sender, RoutedEventArgs e)
    {
        var cfg = new DiscordSettings
        {
            Enabled = DiscordEnabledCheck.IsChecked == true,
            ShowRadioTrack = DiscordRadioTrackCheck.IsChecked == true,
            ShowSpotifyTrack = DiscordSpotifyCheck.IsChecked == true,
            ShowStreetName = DiscordStreetCheck.IsChecked == true,
            ShowSmallBadge = DiscordShowBadgeCheck.IsChecked == true,
            ShowElapsedTimer = DiscordTimerCheck.IsChecked == true,
            AppId = DiscordAppIdBox.Text.Trim(),
            Details = string.IsNullOrWhiteSpace(DiscordDetailsBox.Text) ? "Grand Theft Auto VI" : DiscordDetailsBox.Text.Trim(),
            IdleState = string.IsNullOrWhiteSpace(DiscordIdleStateBox.Text) ? "Covenant Radio \u00B7 Vice City" : DiscordIdleStateBox.Text.Trim(),
            LargeImageKey = string.IsNullOrWhiteSpace(DiscordAssetKeyBox.Text) ? "gta6_logo" : DiscordAssetKeyBox.Text.Trim(),
            SmallImageKey = DiscordSmallAssetKeyBox.Text.Trim(),
        };
        StatusText.Text = _discord.Apply(cfg, StationNameBox.Text, BuildPresenceState());
        UpdateDiscordPreviewCard();
    }

    private void ResetDiscord_Click(object sender, RoutedEventArgs e)
    {
        _discordLoading = true;
        try
        {
            var station = string.IsNullOrWhiteSpace(StationNameBox.Text) ? "Covenant" : StationNameBox.Text.Trim();
            DiscordEnabledCheck.IsChecked = true;
            DiscordRadioTrackCheck.IsChecked = true;
            DiscordSpotifyCheck.IsChecked = true;
            DiscordStreetCheck.IsChecked = true;
            DiscordShowBadgeCheck.IsChecked = true;
            DiscordTimerCheck.IsChecked = true;
            DiscordDetailsBox.Text = "Grand Theft Auto VI";
            DiscordIdleStateBox.Text = $"{station} Radio \u00B7 Vice City";
            DiscordAssetKeyBox.Text = "gta6_logo";
            DiscordSmallAssetKeyBox.Text = "covenant_logo";
            DiscordSmallAssetKeyBox.IsEnabled = true;
        }
        finally
        {
            _discordLoading = false;
        }
        UpdateDiscordPreviewCard();
        StatusText.Text = "Reset Discord defaults — click Apply & Save to update Discord.";
    }

    private async Task CheckUpdatesSilentAsync()
    {
        try
        {
            await Task.Delay(1500);
            var entries = UpdateChecker.CreateDefaultEntries();
            await UpdateChecker.CheckAllAsync(entries, _ports.ToList());
            var updatesCount = entries.Count(e => e.HasUpdate);
            if (updatesCount > 0 && IsVisible)
            {
                StatusDot.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#F5C542"));
                StatusText.Text = $"{updatesCount} update(s) available — click Check updates.";
            }
        }
        catch { }
    }

    protected override void OnClosed(EventArgs e)
    {
        _rpcTimer.Stop();
        _passenger.Dispose();
        _watcher.Dispose();
        _tray.Dispose();
        _hotkey.Dispose();
        _quickMenu?.Close();
        _discord.Dispose();
        base.OnClosed(e);
    }

    private async Task LoadPortsAsync()
    {
        StatusText.Text = "Scanning drives and registry for installed ports...";
        var configPath = Path.Combine(AppContext.BaseDirectory, "config", "ports.json");
        var scanned = await Task.Run(() => PortDetector.LoadAndScan(configPath));

        _ports.Clear();
        foreach (var p in scanned)
            _ports.Add(p);

        var found = _ports.Count(p => p.IsDetected);
        StatusText.Text = found > 0
            ? $"Auto-detected ports: {found}"
            : "No ports detected automatically — click Browse.";
    }

    private async void RescanPorts_Click(object sender, RoutedEventArgs e)
    {
        await LoadPortsAsync();
        _watcher.RegisterPortExecutables(_ports.SelectMany(p => p.Executables));
        _ = LoadPortReleaseVersionsAsync();
    }

    private void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        var win = new UpdatesWindow(_ports.ToList()) { Owner = this };
        win.ShowDialog();
    }

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (PortsPanel == null || PlaybackPanel == null || DiscordPanel == null || PhonePanel == null) return;
        ShowPanelWithAnim(PortsPanel, TabPorts.IsChecked == true);
        ShowPanelWithAnim(PlaybackPanel, TabPlayback.IsChecked == true);
        ShowPanelWithAnim(DiscordPanel, TabDiscord.IsChecked == true);
        ShowPanelWithAnim(PhonePanel, TabPhone.IsChecked == true);
    }

    private static void ShowPanelWithAnim(Border panel, bool visible)
    {
        if (!visible)
        {
            panel.Visibility = Visibility.Collapsed;
            return;
        }
        if (panel.Visibility == Visibility.Visible) return;

        panel.Visibility = Visibility.Visible;
        var slide = new TranslateTransform(0, 8);
        panel.RenderTransform = slide;
        panel.Opacity = 0;

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
        slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
    }

    private void UpdateTracksUi()
    {
        TrackCountBadge.Text = _tracks.Count.ToString();
        EmptyTracksState.Visibility = _tracks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BrowsePort_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not PortDefinition port) return;
        var dialog = new OpenFolderDialog { Title = $"Select game folder for {port.Name}" };
        if (dialog.ShowDialog() == true)
        {
            if (PortDetector.IsForbiddenRoot(dialog.FolderName))
            {
                MessageBox.Show(
                    "Please select the actual game subfolder — not Desktop, Downloads, Documents, or a drive root.",
                    "Covenant — Safety Warning",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }
            var ver = PortDetector.ExtractVersionLabel(dialog.FolderName);
            var hasVise = PortDetector.DetectVise(dialog.FolderName, port);
            var existing = port.AvailableVersions.FirstOrDefault(v =>
                string.Equals(v.FolderPath, dialog.FolderName, StringComparison.OrdinalIgnoreCase));
            if (existing == null)
            {
                existing = new PortVersionOption
                {
                    Label = hasVise ? $"{ver} · Installed (VISE)" : $"{ver} · Installed",
                    VersionTag = ver,
                    FolderPath = dialog.FolderName
                };
                port.AvailableVersions.Insert(0, existing);
                port.NotifyVersionsChanged();
            }
            port.SelectedVersion = existing;
        }
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
            AddFiles(files);
    }

    private void AddTracks_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Multiselect = true,
            Filter = "Audio files|*.mp3;*.flac;*.wav;*.ogg;*.m4a;*.aac;*.opus"
        };
        if (dialog.ShowDialog() == true)
            AddFiles(dialog.FileNames);
    }

    private void AddFiles(IEnumerable<string> paths)
    {
        int added = 0;
        foreach (var path in paths)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (!AllowedExt.Contains(ext)) continue;
            if (_tracks.Any(t => string.Equals(t.FilePath, path, StringComparison.OrdinalIgnoreCase))) continue;

            var item = new TrackItem { FilePath = path };
            try
            {
                using var tagFile = TagLib.File.Create(path);
                item.Artist = tagFile.Tag.FirstPerformer ?? "Unknown Artist";
                item.Title = tagFile.Tag.Title ?? Path.GetFileNameWithoutExtension(path);
                item.DurationSec = tagFile.Properties.Duration.TotalSeconds;
            }
            catch
            {
                var raw = Path.GetFileNameWithoutExtension(path);
                var sep = raw.IndexOf(" - ", StringComparison.Ordinal);
                if (sep > 0)
                {
                    item.Artist = raw[..sep].Trim();
                    item.Title = raw[(sep + 3)..].Trim();
                }
                else
                {
                    item.Title = raw;
                }
            }

            _tracks.Add(item);
            added++;
        }

        if (added > 0)
        {
            UpdateTracksUi();
            StatusText.Text = $"Added {added} track(s) ({_tracks.Count} total)";
        }
    }

    private void RemoveTrack_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is TrackItem item)
        {
            _tracks.Remove(item);
            UpdateTracksUi();
        }
    }

    private void SetActionButtonsEnabled(bool enabled)
    {
        InstallBtn.IsEnabled = enabled;
        CheckBtn.IsEnabled = enabled;
        RepairBtn.IsEnabled = enabled;
        UninstallBtn.IsEnabled = enabled;
    }

    private RadioInstallOptions ReadOptions() => new()
    {
        StationName = string.IsNullOrWhiteSpace(StationNameBox.Text) ? "Covenant" : StationNameBox.Text.Trim(),
        PauseOnVehicleExit = PauseOnExitCheck.IsChecked == true,
        ResumeExactPosition = ResumeExactCheck.IsChecked == true,
        SpatialMuffling = SpatialMuffleCheck.IsChecked == true,
        ShuffleOnStart = ShuffleCheck.IsChecked == true,
        MenuHotkey = string.IsNullOrWhiteSpace(MenuHotkeyBox.Text) ? "Ctrl + Shift + K" : MenuHotkeyBox.Text.Trim(),
    };

    private void Check_Click(object sender, RoutedEventArgs e)
    {
        var selected = _ports.Where(p => p.IsSelected).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("Select at least one PC port to check.", "Covenant", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var (healthy, issues, report) = RadioInstaller.CheckPorts(selected);
        StatusText.Text = issues == 0
            ? $"Check complete: all good ({healthy} port(s))."
            : $"Check complete: {healthy} OK, {issues} with issues.";

        MessageBox.Show(
            report,
            "Covenant — Installation Check",
            MessageBoxButton.OK,
            issues == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private async void Repair_Click(object sender, RoutedEventArgs e)
    {
        var selected = _ports.Where(p => p.IsSelected).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("Select at least one PC port to repair.", "Covenant", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SetActionButtonsEnabled(false);
        var logs = new List<string>();
        try
        {
            var count = await RadioInstaller.RepairPortsAsync(
                selected,
                _tracks,
                ReadOptions(),
                AppContext.BaseDirectory,
                status => Dispatcher.Invoke(() => StatusText.Text = status),
                line => logs.Add(line));

            StatusText.Text = $"Repair finished ({count} port(s)).";
            MessageBox.Show(string.Join(Environment.NewLine, logs), "Covenant — Repair Report", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        finally
        {
            SetActionButtonsEnabled(true);
        }
    }

    private void Uninstall_Click(object sender, RoutedEventArgs e)
    {
        var selected = _ports.Where(p => p.IsSelected).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("Select at least one PC port to uninstall from.", "Covenant", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var confirm = MessageBox.Show(
            "Remove all Covenant files (logo.png, playlist.json, radio.ini and Covenant tracks) from the selected ports?\n\nYour game and other mods (including VISE) will NOT be deleted.",
            "Covenant — Confirm Uninstall",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes) return;

        var logs = new List<string>();
        var count = RadioInstaller.UninstallFromPorts(selected, logs.Add);
        StatusText.Text = $"Uninstalled from {count} port(s).";
        MessageBox.Show(string.Join(Environment.NewLine, logs), "Covenant — Uninstall Complete", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private async void Install_Click(object sender, RoutedEventArgs e)
    {
        var selected = _ports.Where(p => p.IsSelected).ToList();
        if (selected.Count == 0)
        {
            MessageBox.Show("Select at least one PC port.", "Covenant", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SetActionButtonsEnabled(false);
        var logs = new List<string>();
        try
        {
            var count = await RadioInstaller.InstallToPortsAsync(
                selected,
                _tracks,
                ReadOptions(),
                AppContext.BaseDirectory,
                status => Dispatcher.Invoke(() => StatusText.Text = status),
                line => logs.Add(line));

            StatusText.Text = $"Done — processed {count} port(s).";
            MessageBox.Show(string.Join(Environment.NewLine, logs), "Covenant — Installation Report", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        finally
        {
            SetActionButtonsEnabled(true);
        }
    }
}
