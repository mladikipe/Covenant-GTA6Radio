using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace Covenant.Models;

public sealed class PortVersionOption
{
    public string Label { get; set; } = string.Empty;
    public string VersionTag { get; set; } = string.Empty;
    public string? FolderPath { get; set; }
    public bool IsInstalled => !string.IsNullOrWhiteSpace(FolderPath);
    public override string ToString() => Label;
}

public sealed class PortsManifest
{
    [JsonPropertyName("version")]
    public string Version { get; set; } = "1.0.0";

    [JsonPropertyName("ports")]
    public List<PortDefinition> Ports { get; set; } = new();
}

public sealed class PortDefinition : INotifyPropertyChanged
{
    private bool _isSelected;
    private string _detectedPath = string.Empty;
    private bool _isDetected;
    private bool _hasVise;
    private PortVersionOption? _selectedVersion;
    private string _targetVersion = string.Empty;

    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("shortName")]
    public string ShortName { get; set; } = string.Empty;

    [JsonPropertyName("enabledByDefault")]
    public bool EnabledByDefault { get; set; }

    [JsonPropertyName("executables")]
    public List<string> Executables { get; set; } = new();

    [JsonPropertyName("gameExecutable")]
    public string GameExecutable { get; set; } = "game_scarlett_master.exe";

    [JsonPropertyName("searchPaths")]
    public List<string> SearchPaths { get; set; } = new();

    [JsonPropertyName("pluginSubPath")]
    public string PluginSubPath { get; set; } = @"plugins\gta6-custom-radio";

    [JsonPropertyName("altPluginSubPath")]
    public string AltPluginSubPath { get; set; } = @"vicemods\plugins\vicemods\vise-menu\vise\plugins\gta6-custom-radio";

    [JsonPropertyName("viseFiles")]
    public List<string> ViseFiles { get; set; } = new();

    [JsonIgnore]
    public ObservableCollection<PortVersionOption> AvailableVersions { get; } = new();

    [JsonIgnore]
    public bool HasVersions => AvailableVersions.Count > 0;

    [JsonIgnore]
    public PortVersionOption? SelectedVersion
    {
        get => _selectedVersion;
        set
        {
            if (ReferenceEquals(_selectedVersion, value)) return;
            _selectedVersion = value;
            OnPropertyChanged();

            if (value != null)
            {
                _targetVersion = value.VersionTag;
                OnPropertyChanged(nameof(TargetVersion));

                if (value.IsInstalled && !string.IsNullOrWhiteSpace(value.FolderPath))
                {
                    DetectedPath = value.FolderPath;
                    IsDetected = true;
                    HasVise = Services.PortDetector.DetectVise(value.FolderPath, this);
                    IsSelected = true;
                }
                else
                {
                    OnPropertyChanged(nameof(StatusText));
                }
            }
        }
    }

    [JsonIgnore]
    public string TargetVersion
    {
        get => _targetVersion;
        set { if (_targetVersion != value) { _targetVersion = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusText)); } }
    }

    public void NotifyVersionsChanged() => OnPropertyChanged(nameof(HasVersions));

    [JsonIgnore]
    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
    }

    [JsonIgnore]
    public string DetectedPath
    {
        get => _detectedPath;
        set { if (_detectedPath != value) { _detectedPath = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusText)); } }
    }

    [JsonIgnore]
    public bool IsDetected
    {
        get => _isDetected;
        set { if (_isDetected != value) { _isDetected = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusText)); OnPropertyChanged(nameof(DotColor)); } }
    }

    [JsonIgnore]
    public string DotColor => IsDetected ? "#4ADE80" : "#52525B";

    [JsonIgnore]
    public bool HasVise
    {
        get => _hasVise;
        set { if (_hasVise != value) { _hasVise = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusText)); } }
    }

    [JsonIgnore]
    public string StatusText
    {
        get
        {
            if (!IsDetected || string.IsNullOrWhiteSpace(DetectedPath))
            {
                return !string.IsNullOrWhiteSpace(TargetVersion)
                    ? $"Selected {TargetVersion} (GitHub) — browse folder or install port"
                    : "Not found — browse manually";
            }
            var vise = HasVise ? "VISE ready" : "VISE missing (will auto-install)";
            var verNote = SelectedVersion != null && !SelectedVersion.IsInstalled && !string.IsNullOrWhiteSpace(TargetVersion)
                ? $" · Target: {TargetVersion} (GitHub)"
                : string.Empty;
            return $"Found · {vise}{verNote} · {DetectedPath}";
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? propName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
}

public sealed class TrackItem : INotifyPropertyChanged
{
    private string _artist = "Unknown Artist";
    private string _title = string.Empty;

    public string FilePath { get; set; } = string.Empty;
    public string FileName => System.IO.Path.GetFileName(FilePath);
    public double DurationSec { get; set; }

    public string Artist
    {
        get => _artist;
        set { if (_artist != value) { _artist = value; OnPropertyChanged(); } }
    }

    public string Title
    {
        get => _title;
        set { if (_title != value) { _title = value; OnPropertyChanged(); } }
    }

    public string DurationDisplay
    {
        get
        {
            var ts = TimeSpan.FromSeconds(Math.Max(0, DurationSec));
            return $"{(int)ts.TotalMinutes}:{ts.Seconds:D2}";
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? propName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));
}
