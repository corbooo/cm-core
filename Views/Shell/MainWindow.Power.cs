using System.Windows;
using System.Windows.Media;
using CMCore.Models;
using CMCore.Services;

namespace CMCore;

public partial class MainWindow
{
    private readonly WakeOnLanService _wakeService = new();
    private bool _linuxPowerBusy;

    private void UpdatePowerButtons()
    {
        bool online = _openBenchOnline == true;
        bool unavailable = _openBenchOnline == false;
        bool deskflowSession = _deskflowService?.HasSession == true;

        bool canChangePower = !_linuxPowerBusy && !_desktopSessionActive && !_deskflowBusy && !deskflowSession;
        bool canAccess = online && !_linuxPowerBusy;

        WakeButton.IsEnabled = unavailable && !_linuxPowerBusy;

        RestartButton.IsEnabled = online && canChangePower;
        ShutdownButton.IsEnabled = online && canChangePower;

        MirrorButton.IsEnabled = canAccess && !_desktopSessionActive;
        ExtendButton.IsEnabled = canAccess && !_desktopSessionActive;
        SshTerminalButton.IsEnabled = canAccess;

        DeskflowButton.IsEnabled = !_linuxPowerBusy && !_deskflowBusy && (online || deskflowSession);

        HardwareRefreshButton.IsEnabled = canAccess && !_hardwareBusy;
        IncludeGpuCheckBox.IsEnabled = !_hardwareBusy;
        MediaControls.IsEnabled = canAccess && !_mediaBusy;
    }

    private async Task RefreshAfterPowerAsync(bool tv, int delaySeconds)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(delaySeconds), _appLifetime.Token);
            if (_appLifetime.IsCancellationRequested) return;
            if (tv) await RefreshTvStatusAsync();
            else await RefreshStatusAsync();
        }
        catch (OperationCanceledException) when (_appLifetime.IsCancellationRequested) { }
    }

    private async void Restart_Click(object sender, RoutedEventArgs e) { await PowerActionAsync("reboot", "restart"); }
    private async void Shutdown_Click(object sender, RoutedEventArgs e) { await PowerActionAsync("poweroff", "shut down"); }

    private async Task PowerActionAsync(string command, string action)
    {
        if (_linuxPowerBusy) return;
        if (!CoreDialog.Confirm(this, $"{char.ToUpper(action[0])}{action[1..]} OpenBench", $"Are you sure you want to {action} OpenBench?")) return;
        if (_deskflowBusy || _deskflowService?.HasSession == true)
        {
            CoreDialog.Notice(this, "Deskflow Active", "Stop Deskflow before restarting or shutting down OpenBench.");
            return;
        }
        if (_desktopSessionActive)
        {
            CoreDialog.Notice(this, "Remote Desktop Active", "Disconnect Remote Desktop before restarting or shutting down OpenBench.");
            return;
        }

        BeginPowerTransition();
        try
        {
            OutputText.Text = "Sending power command...";
            await _sshService.ExecuteAsync($"sudo -n /usr/bin/systemctl {command}", commandTimeout: TimeSpan.FromSeconds(15));
            OutputText.Text = "Power command sent.";
        }
        catch (Exception ex) { OutputText.Text = $"Power request not confirmed: {ex.Message}"; }
        finally { EndPowerTransition(); }

        await RefreshAfterPowerAsync(false, 12);
    }

    private async void Wake_Click(object sender, RoutedEventArgs e)
    {
        if (_linuxPowerBusy) return;

        BeginPowerTransition();
        try
        {
            await _wakeService.WakeAsync(AppSettings.Current.MacAddress, AppSettings.Current.BroadcastAddress);
            StatusText.Text = "Wake requested";
            StatusText.Foreground = Brushes.Goldenrod;
            OutputText.Text = "Magic packet sent.";
        }
        catch (Exception ex) { OutputText.Text = $"Wake request failed: {ex.Message}"; }
        finally { EndPowerTransition(); }

        await RefreshAfterPowerAsync(false, 12);
    }

    private void BeginPowerTransition()
    {
        _linuxPowerBusy = true;
        ControlsPanel.IsEnabled = false;
        StatusText.Text = "Status unknown";
        StatusText.Foreground = Brushes.Gray;
        UptimeText.Text = "Uptime: Unknown";
        SetOpenBenchAvailability(null);
    }

    private void EndPowerTransition()
    {
        _linuxPowerBusy = false;
        ControlsPanel.IsEnabled = true;
        UpdatePowerButtons();
    }
}
