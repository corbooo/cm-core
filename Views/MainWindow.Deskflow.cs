using System.ComponentModel;
using System.Windows;
using CMCore.Services;

namespace CMCore;

public partial class MainWindow
{
    private DeskflowService? _deskflowService;
    private bool _deskflowBusy;

    private async void Deskflow_Click(object sender, RoutedEventArgs e)
    {
        if (_deskflowBusy || _linuxPowerBusy || _openBenchLifetime.IsCancellationRequested) return;

        if (_deskflowService == null)
        {
            _deskflowService = new DeskflowService(_sshService);
        }

        _deskflowBusy = true;
        DeskflowButton.IsEnabled = false;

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
            DeskflowButton.Content = _deskflowService.HasSession ? "Stop Deskflow" : "Start Deskflow";
            DeskflowButton.IsEnabled = true;
        }
    }
}
