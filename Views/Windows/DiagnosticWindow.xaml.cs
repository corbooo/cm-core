using System.Linq;
using System.Windows;
using System.Windows.Media;

using CMCore.Services;

namespace CMCore;

public partial class DiagnosticsWindow : Window
{
    private readonly DiagnosticsService _diagnosticsService;

    private bool _running;

    public DiagnosticsWindow(DiagnosticsService diagnosticsService)
    {
        InitializeComponent();

        _diagnosticsService = diagnosticsService;

        Closing += (_, e) =>
        {
            if (_running)
                e.Cancel = true;
        };
    }

    private async void Run_Click(object sender, RoutedEventArgs e)
    {
        if (_running) return;

        _running = true;

        RunButton.IsEnabled = false;
        CloseButton.IsEnabled = false;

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
            _running = false;

            RunButton.IsEnabled = true;
            CloseButton.IsEnabled = true;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) { Close(); }
}