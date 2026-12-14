using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

using CMCore.Models;
using CMCore.Services;

namespace CMCore;

public partial class MainWindow : Window
{
    private TvRemoteView? _tvRemoteView;

    private readonly SshService _sshService = new();
    private readonly WakeOnLanService _wakeService = new();
    private readonly RemoteDesktopService _desktopService = new();
    private readonly SamsungTvService _tvService = new();
    private bool _desktopSessionActive = false;

    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(AppSettings.Current.RefreshSeconds) };
    private bool _tvStatusChecking = false;
    private readonly DispatcherTimer _tvStatusTimer = new() { Interval = TimeSpan.FromSeconds(AppSettings.Current.RefreshSeconds) };

    public MainWindow()
    {
        InitializeComponent();

        _desktopService.SessionChanged += active => {
            DisconnectButton.IsEnabled = active;
            DisconnectButton.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        };

        _statusTimer.Tick += async (_, _) => await RefreshStatusAsync();

        Closing += (_, e) =>
        {
            if (_tvRemoteView?.IsBusy == true) { e.Cancel = true; return;}
            if (_desktopSessionActive)
            {
                e.Cancel = true;
                CoreDialog.Notice(this, "Remote Desktop Active", "Disconnect Remote Desktop before exiting CM Core.");
            }
        };

        Loaded += async (_, _) => { _statusTimer.Start(); await RefreshStatusAsync(); };
        Closed += (_, _) => _statusTimer.Stop();

        _tvStatusTimer.Tick += async (_, _) => await RefreshTvStatusAsync();
        Loaded += async (_, _) => { _tvStatusTimer.Start(); await RefreshTvStatusAsync(); };
        Closed += (_, _) => _tvStatusTimer.Stop();
    }

    private async Task RefreshStatusAsync(bool manual = false)
    {
        if (!ControlsPanel.IsEnabled) return;

        ControlsPanel.IsEnabled = false;

        if (manual)
        {
            StatusText.Text = "Checking...";
            StatusText.Foreground = Brushes.Gray;
            OutputText.Text = "";
        }


        try
        {
            string uptime = await _sshService.ExecuteAsync("uptime -p");

            StatusText.Text = "Online";
            StatusText.Foreground = Brushes.LightGreen;
            UptimeText.Text = $"Uptime: {uptime}";

            SetPowerButtons(true);
        }
        catch (Exception ex)
        {
            StatusText.Text = "Unavailable";
            StatusText.Foreground = Brushes.OrangeRed;
            UptimeText.Text = "Uptime: Unknown";

            SetPowerButtons(false);

            if (manual) OutputText.Text = ex.Message;
        }
        finally
        {
            ControlsPanel.IsEnabled = true;
        }
    }

    private void SetPowerButtons(bool online)
    {
        WakeButton.IsEnabled = !online;
        RestartButton.IsEnabled = online;
        ShutdownButton.IsEnabled = online;

        MirrorButton.IsEnabled = online && !_desktopSessionActive;
        ExtendButton.IsEnabled = online && !_desktopSessionActive;
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) { SystemCommands.MinimizeWindow(this); }
    private void Maximize_Click(object sender, RoutedEventArgs e) { if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this); else SystemCommands.MaximizeWindow(this); }
    private void Close_Click(object sender, RoutedEventArgs e) { Close(); }

    private void ShowDashboard_Click(object sender, RoutedEventArgs e)
    {
        if (_tvRemoteView?.IsBusy == true) return;
        ShowScreen(DashboardView, DashboardNav, true);
    }
    private void ShowOpenBench_Click(object sender, RoutedEventArgs e)
    {
        if (_tvRemoteView?.IsBusy == true) return;
        ShowScreen(OpenBenchHost, OpenBenchNav, false);
    }
    private async void OpenTvRemote_Click(object sender, RoutedEventArgs e)
    {
        if (TvRemoteHost.Visibility == Visibility.Visible) return;
        if (!TvKeysPanel.IsEnabled || !TvWakeButton.IsEnabled) return;

        _tvRemoteView ??= new TvRemoteView(_tvService);
        TvRemoteHost.Content = _tvRemoteView;

        ShowScreen(TvRemoteHost, TvNav, false);
        await _tvRemoteView.RefreshAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) { await RefreshStatusAsync(true); }
    private async void Restart_Click(object sender, RoutedEventArgs e) { await PowerActionAsync("reboot", "restart"); }
    private async void Shutdown_Click(object sender, RoutedEventArgs e) { await PowerActionAsync("poweroff", "shut down"); }

    private async void Mirror_Click(object sender, RoutedEventArgs e) { await ConnectDesktopAsync(false); }
    private async void Extend_Click(object sender, RoutedEventArgs e) { await ConnectDesktopAsync(true); }
    private async void Disconnect_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_desktopService.Disconnect()) { OutputText.Text = "Disconnect requested..."; }
            else { OutputText.Text = "Unable to close Remote Desktop"; }
        }
        catch (Exception ex)
        {
            OutputText.Text = $"Error: {ex.Message}";
        }
    }

    private async void TvRefresh_Click(object sender, RoutedEventArgs e) { await RefreshTvStatusAsync(); }
    private async void TvWake_Click(object sender, RoutedEventArgs e)
    {
        TvWakeButton.IsEnabled = false;

        try
        {
            TvStatusText.Text = "Sending wake request...";
            TvStatusText.Foreground = Brushes.Goldenrod;

            await _tvService.WakeAsync();

            TvStatusText.Text = "Wake requested";
        }
        catch (Exception ex)
        {
            TvStatusText.Text = ex.Message;
            TvStatusText.Foreground = Brushes.OrangeRed;
        }
        finally
        {
            TvWakeButton.IsEnabled = true;
        }
    }

    private void ShowScreen(FrameworkElement screen, Button navigation, bool compact)
    {
        DashboardView.Visibility = screen == DashboardView ? Visibility.Visible : Visibility.Collapsed;
        OpenBenchHost.Visibility = screen == OpenBenchHost ? Visibility.Visible : Visibility.Collapsed;
        TvRemoteHost.Visibility = screen == TvRemoteHost ? Visibility.Visible : Visibility.Collapsed;

        foreach (Button button in new[] { DashboardNav, OpenBenchNav, TvNav })
        {
            bool selected = button == navigation;

            button.Background = selected ? new SolidColorBrush(Color.FromRgb(32, 59, 62)) : (Brush)FindResource("SurfaceBrush");
            button.Foreground = (Brush)FindResource(selected ? "AccentBrush" : "MutedBrush");
        }

        MinWidth = compact ? 580 : 760;
        MinHeight = compact ? 400 : 500;

        if (WindowState == WindowState.Normal)
        {
            Width = compact ? 580 : 880;
            Height = compact ? 400 : 560;
        }
    }

    private async Task RefreshTvStatusAsync()
    {
        if (_tvStatusChecking) return;

        _tvStatusChecking = true;
        TvRefreshButton.IsEnabled = false;

        try
        {
            bool reachable = await _tvService.IsReachableAsync();

            TvAvailabilityText.Text = reachable ? "Control available" : "Control unavailable";
            TvAvailabilityText.Foreground = reachable ? Brushes.LightGreen : Brushes.OrangeRed;
        }
        catch (Exception)
        {
            TvAvailabilityText.Text = "Status unknown";
            TvAvailabilityText.Foreground = Brushes.Gray;
        }
        finally
        {
            _tvStatusChecking = false;
            TvRefreshButton.IsEnabled = true;
        }
    }

    private async void TvKey_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string key) return;

        TvKeysPanel.IsEnabled = false;

        try
        {
            TvStatusText.Text = "Sending command...";
            TvStatusText.Foreground = Brushes.Gray;

            if (key == "KEY_VOLUP" || key == "KEY_VOLDOWN")
            {
                int? volume = await _tvService.ChangeVolumeAsync(key == "KEY_VOLUP" ? 1 : -1, true, ConfirmVolume);

                if (volume is null)
                {
                    TvStatusText.Text = "Volume change cancelled.";
                    return;
                }

                TvStatusText.Text = $"Volume: {volume}";
                TvStatusText.Foreground = Brushes.LightGreen;
                return;
            }

            await _tvService.SendKeyAsync(key);

            TvStatusText.Text = "Command sent";
            TvStatusText.Foreground = Brushes.LightGreen;
        }
        catch (Exception ex)
        {
            TvStatusText.Text = ex.Message;
            TvStatusText.Foreground = Brushes.OrangeRed;
        }
        finally
        {
            TvKeysPanel.IsEnabled = true;
        }
    }

    private async Task PowerActionAsync(string command, string action)
    {
        if (!CoreDialog.Confirm(this, $"{char.ToUpper(action[0])}{action[1..]} OpenBench", $"Are you sure you want to {action} OpenBench?")) return;

        ControlsPanel.IsEnabled = false;

        try
        {
            OutputText.Text = "Sending power command...";

            await _sshService.ExecuteAsync($"sudo -n /usr/bin/systemctl {command}");

            OutputText.Text = "Power command sent.";
        }
        catch (Exception ex)
        {
            OutputText.Text = $"Power request not confirmed: {ex.Message}";
        }
        finally
        {
            StatusText.Text = "Status unknown";
            StatusText.Foreground = Brushes.Gray;
            UptimeText.Text = "Uptime: Unknown";

            SetPowerButtons(false);
            ControlsPanel.IsEnabled = true;
        }
    }

    private async void Wake_Click(object sender, RoutedEventArgs e)
    {
        ControlsPanel.IsEnabled = false;

        try
        {
            await _wakeService.WakeAsync(AppSettings.Current.MacAddress, AppSettings.Current.BroadcastAddress);

            StatusText.Text = "Wake requested";
            StatusText.Foreground = Brushes.Goldenrod;
            OutputText.Text = "Magic packet sent.";
        }
        catch (Exception ex)
        {
            OutputText.Text = ex.Message;
        }
        finally
        {
            ControlsPanel.IsEnabled = true;
        }
    }

    private async Task ConnectDesktopAsync(bool extend)
    {
        if (_desktopSessionActive) return;

        _desktopSessionActive = true;

        MirrorButton.IsEnabled = false;
        ExtendButton.IsEnabled = false;

        try
        {
            OutputText.Text = "Opening Remote Desktop...";

            await _desktopService.ConnectAsync(extend, RequestKeyringPassword);

            OutputText.Text = "Remote Desktop session ended.";
        }
        catch (OperationCanceledException)
        {
            OutputText.Text = "Connection cancelled.";
        }
        catch (Exception ex)
        {
            OutputText.Text = $"Error: {ex.Message}";
        }
        finally
        {
            _desktopSessionActive = false;

            await RefreshStatusAsync();
        }
    }

    private string? RequestKeyringPassword()
    {
        var dialog = new KeyringWindow { Owner = this };

        if (dialog.ShowDialog() == true) return dialog.TakePassword();

        return null;
    }

    private bool ConfirmVolume(int current, int desired)
    {
        return CoreDialog.Confirm(this, "High Volume Warning", $"Increase TV volume from {current} to {desired}?\n\n" +"This may be excessively loud.");
    }
}