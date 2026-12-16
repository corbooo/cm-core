using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using CMCore.Services;

namespace CMCore;

public partial class MainWindow
{
    private DeskflowService? _deskflowService;
    private bool _deskflowBusy;

    private async void Deskflow_Click(object sender, RoutedEventArgs e)
    {
        if (_deskflowBusy || _linuxPowerBusy || _appLifetime.IsCancellationRequested) return;
        if (_openBenchOnline != true && _deskflowService?.HasSession != true) return;

        _deskflowService ??= new DeskflowService(_sshService);

        _deskflowBusy = true;
        UpdatePowerButtons();

        try
        {
            if (_deskflowService.HasSession)
            {
                OutputText.Text = "Stopping Deskflow...";
                await _deskflowService.StopAsync();
                OutputText.Text = "Deskflow stopped.";
            }
            else
            {
                OutputText.Text = "Starting Deskflow...";
                bool connected = await _deskflowService.StartAsync();
                OutputText.Text = connected ? "Deskflow connected (TCP). Test your mouse." : "Deskflow started; connection not confirmed. Check Ubuntu permissions.";
            }
        }
        catch (Exception ex) { OutputText.Text = $"Deskflow: {ex.Message}"; }
        finally
        {
            _deskflowBusy = false;

            bool active = _deskflowService.HasSession;

            DeskflowButton.Content = active ? "Stop Deskflow" : "Start Deskflow";
            DeskflowButton.Background = (Brush)FindResource(active ? "PowerDownBrush" : "ButtonBrush");
            DeskflowButton.Foreground = (Brush)FindResource(active ? "PowerDownTextBrush" : "TextBrush");

            UpdatePowerButtons();
        }
    }
}
