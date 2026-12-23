using System.Windows;
using System.Windows.Media;
using CMCore.Services;

namespace CMCore;

public partial class MainWindow
{
    private readonly RemoteDesktopService _desktopService = new();
    private bool _desktopSessionActive;

    private DeskflowService? _deskflowService;
    private bool _deskflowBusy;

    private void InitializeRemoteAccess()
    {
        _desktopService.SessionChanged += active =>
        {
            DisconnectButton.IsEnabled = active;
            DisconnectButton.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        };
    }

    private async void Mirror_Click(object sender, RoutedEventArgs e) { await ConnectDesktopAsync(false); }
    private async void Extend_Click(object sender, RoutedEventArgs e) { await ConnectDesktopAsync(true); }

    private void Disconnect_Click(object sender, RoutedEventArgs e)
    {
        try { OutputText.Text = _desktopService.Disconnect() ? "Disconnect requested..." : "Unable to close Remote Desktop"; }
        catch (Exception ex) { OutputText.Text = $"Error: {ex.Message}"; }
    }

    private async Task ConnectDesktopAsync(bool extend)
    {
        if (_desktopSessionActive || _linuxPowerBusy) return;

        _desktopSessionActive = true;
        UpdatePowerButtons();

        try
        {
            OutputText.Text = "Opening Remote Desktop...";
            await _desktopService.ConnectAsync(extend, RequestKeyringPassword);
            OutputText.Text = "Remote Desktop session ended.";
        }
        catch (OperationCanceledException) { OutputText.Text = "Connection cancelled."; }
        catch (Exception ex) { OutputText.Text = $"Error: {ex.Message}"; }
        finally
        {
            _desktopSessionActive = false;
            UpdatePowerButtons();

            await RefreshStatusAsync();
        }
    }

    private string? RequestKeyringPassword()
    {
        var dialog = new KeyringWindow { Owner = this };
        if (dialog.ShowDialog() == true) return dialog.TakePassword();
        return null;
    }

    private void SshTerminal_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            SshTerminalService.Open();
            OutputText.Text = "SSH terminal launched.";
        }
        catch (Exception ex) { OutputText.Text = $"SSH terminal: {ex.Message}"; }
    }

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
