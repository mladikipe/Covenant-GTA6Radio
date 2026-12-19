using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using Covenant.Models;
using Covenant.Services;

namespace Covenant;

public partial class UpdatesWindow : Window
{
    private readonly IReadOnlyList<PortDefinition> _ports;
    private readonly ObservableCollection<UpdateEntry> _entries = new();

    public UpdatesWindow(IReadOnlyList<PortDefinition> ports)
    {
        InitializeComponent();
        _ports = ports;
        UpdatesList.ItemsSource = _entries;

        foreach (var e in UpdateChecker.CreateDefaultEntries())
            _entries.Add(e);

        _ = CheckAsync();
    }

    private async Task CheckAsync()
    {
        RefreshBtn.IsEnabled = false;
        UpdateAllBtn.IsEnabled = false;
        StatusText.Text = "Checking GitHub Releases...";

        try
        {
            await UpdateChecker.CheckAllAsync(_entries.ToList(), _ports);
            var available = _entries.Count(e => e.HasUpdate);
            StatusText.Text = available > 0
                ? $"Found {available} component(s) with available release/update."
                : "Everything is up to date.";
        }
        finally
        {
            RefreshBtn.IsEnabled = true;
            UpdateAllBtn.IsEnabled = _entries.Any(e => e.CanAutoUpdate && e.HasUpdate);
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await CheckAsync();

    private async void UpdateSingle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not UpdateEntry entry) return;
        RefreshBtn.IsEnabled = false;
        UpdateAllBtn.IsEnabled = false;
        var logs = new List<string>();
        try
        {
            StatusText.Text = $"Updating {entry.DisplayName}...";
            await UpdateChecker.ApplyUpdateAsync(entry, _ports, logs.Add);
            StatusText.Text = logs.LastOrDefault() ?? "Done.";
            MessageBox.Show(string.Join(Environment.NewLine, logs), "Covenant — Update Report", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        finally
        {
            RefreshBtn.IsEnabled = true;
            UpdateAllBtn.IsEnabled = _entries.Any(x => x.CanAutoUpdate && x.HasUpdate);
        }
    }

    private async void UpdateAll_Click(object sender, RoutedEventArgs e)
    {
        var targets = _entries.Where(x => x.CanAutoUpdate && x.HasUpdate).ToList();
        if (targets.Count == 0)
        {
            MessageBox.Show("No auto-updatable items available right now. Use the GitHub button for launcher/external updates.", "Covenant", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        RefreshBtn.IsEnabled = false;
        UpdateAllBtn.IsEnabled = false;
        var logs = new List<string>();
        try
        {
            foreach (var entry in targets)
            {
                StatusText.Text = $"Updating {entry.DisplayName}...";
                await UpdateChecker.ApplyUpdateAsync(entry, _ports, logs.Add);
            }
            StatusText.Text = "All updates finished.";
            MessageBox.Show(string.Join(Environment.NewLine, logs), "Covenant — Update Report", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        finally
        {
            RefreshBtn.IsEnabled = true;
            UpdateAllBtn.IsEnabled = _entries.Any(x => x.CanAutoUpdate && x.HasUpdate);
        }
    }

    private void OpenGithub_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not UpdateEntry entry) return;
        var url = !string.IsNullOrWhiteSpace(entry.ReleasePageUrl) ? entry.ReleasePageUrl : entry.FallbackWebUrl;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not open browser: {ex.Message}", "Covenant", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
