using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;

namespace CMCore;

public partial class MainWindow
{
    private bool _tvCommandBusy, _tvStatusChecking;

    private async Task RunDashboardTvAsync(Func<Task<string>> action, int refreshDelay = 0)
    {
        if (_tvCommandBusy || _appLifetime.IsCancellationRequested) return;

        _tvCommandBusy = true;
        TvKeysPanel.IsEnabled = false;

        try
        {
            TvStatusText.Text = "Sending command...";
            TvStatusText.Foreground = Brushes.Gray;

            TvStatusText.Text = await action();
            TvStatusText.Foreground = Brushes.LightGreen;
        }
        catch (Exception ex)
        {
            TvStatusText.Text = ex.Message;
            TvStatusText.Foreground = Brushes.OrangeRed;
        }
        finally
        {
            _tvCommandBusy = false;
            TvKeysPanel.IsEnabled = true;
        }

        if (refreshDelay > 0) await RefreshAfterPowerAsync(true, refreshDelay);
    }

    private async void TvRefresh_Click(object sender, RoutedEventArgs e) { await RefreshTvStatusAsync(); }

    private async Task RefreshTvStatusAsync()
    {
        if (_tvStatusChecking || _appLifetime.IsCancellationRequested) return;
        _tvStatusChecking = true;
        TvRefreshButton.IsEnabled = false;
        try
        {
            bool reachable = await _tvService.IsReachableAsync(_appLifetime.Token);
            if (_appLifetime.IsCancellationRequested) return;
            TvAvailabilityText.Text = reachable ? "Control available" : "Control unavailable";
            TvAvailabilityText.Foreground = reachable ? Brushes.LightGreen : Brushes.OrangeRed;
        }
        catch (Exception)
        {
            if (_appLifetime.IsCancellationRequested) return;
            TvAvailabilityText.Text = "Status unknown";
            TvAvailabilityText.Foreground = Brushes.Gray;
        }
        finally
        {
            _tvStatusChecking = false;
            if (!_appLifetime.IsCancellationRequested) TvRefreshButton.IsEnabled = true;
        }
    }

    private async void TvWake_Click(object sender, RoutedEventArgs e)
    {
        await RunDashboardTvAsync(async () =>
        {
            await _tvService.WakeAsync();
            return "Wake requested.";
        }, refreshDelay: 4);
    }

    private async void TvKey_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string key) return;

        await RunDashboardTvAsync(async () =>
        {
            if (key == "KEY_VOLUP" || key == "KEY_VOLDOWN")
            {
                var (volume, cancelled) = await _tvService.ChangeVolumeAsync(key == "KEY_VOLUP" ? 1 : -1, true, ConfirmVolume);

                return cancelled ? "Volume change cancelled." : $"Volume: {volume}";
            }

            await _tvService.SendKeyAsync(key);

            return "Command sent.";
        }, refreshDelay: key == "KEY_POWER" ? 3 : 0);
    }

    private bool ConfirmVolume(int current, int desired) { return CoreDialog.Confirm(this, "High Volume Warning", $"Increase TV volume from {current} to {desired}?\n\nThis may be excessively loud."); }
}
