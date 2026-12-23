using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using CMCore.Services;

namespace CMCore;

public partial class SettingsView : UserControl
{
    private readonly DiagnosticsService _diagnosticsService;

    public bool IsBusy { get; private set; }

    public SettingsView(DiagnosticsService diagnosticsService)
    {
        InitializeComponent();

        _diagnosticsService = diagnosticsService;

        string? version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3);

        VersionText.Text = $"Version {version}";
    }

    private async void Diagnostics_Click(object sender, RoutedEventArgs e)
    {
        if (IsBusy) return;

        IsBusy = true;
        RunDiagnosticsButton.IsEnabled = false;
        ResultsList.ItemsSource = null;

        DiagnosticStatusText.Text = "Running diagnostics...";
        DiagnosticStatusText.Foreground = Brushes.Gray;

        try
        {
            var results = await _diagnosticsService.RunAsync();

            ResultsList.ItemsSource = results;

            int failed = results.Count(r => r.Status == "FAILED");
            int skipped = results.Count(r => r.Status == "SKIPPED");

            DiagnosticStatusText.Text = $"Complete. {failed} failed, {skipped} skipped.";
            DiagnosticStatusText.Foreground = failed > 0 || skipped > 0 ? Brushes.Goldenrod : Brushes.LightGreen;
        }
        catch (Exception ex)
        {
            DiagnosticStatusText.Text = ex.Message;
            DiagnosticStatusText.Foreground = Brushes.OrangeRed;
        }
        finally
        {
            IsBusy = false;
            RunDiagnosticsButton.IsEnabled = true;
        }
    }

    private void Configuration_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            AppPaths.EnsureDataDirectory();

            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = AppPaths.DataDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex) { CoreDialog.Notice(Window.GetWindow(this)!, "Configuration", ex.Message); }
    }
}