using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

using CMCore.Services;

namespace CMCore;

public partial class MainWindow : Window
{
    private TvRemoteView? _tvRemoteView;
    private bool? _openBenchOnline;
    private int _openBenchGeneration;
    private bool _tvCommandBusy;

    private readonly SshService _sshService = new();
    private readonly WakeOnLanService _wakeService = new();
    private readonly RemoteDesktopService _desktopService = new();
    private readonly SamsungTvService _tvService = new();
    private bool _desktopSessionActive;
    private bool _linuxStatusChecking, _linuxPowerBusy, _tvStatusChecking;
    private int _dashboardRefreshSeconds = 0;

    private readonly CancellationTokenSource _appLifetime = new();

    private readonly DispatcherTimer _statusTimer = new();
    private readonly DispatcherTimer _tvStatusTimer = new();

    public MainWindow()
    {
        InitializeComponent();
        InitializeOpenBench();
        UpdatePowerButtons();

        _desktopService.SessionChanged += active =>
        {
            DisconnectButton.IsEnabled = active;
            DisconnectButton.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        };

        _statusTimer.Tick += async (_, _) => await RefreshStatusAsync();
        _tvStatusTimer.Tick += async (_, _) => await RefreshTvStatusAsync();

        Loaded += async (_, _) =>
        {
            UpdateStatusTimers();
            UpdateHardwareTimer();
            await Task.WhenAll(RefreshStatusAsync(), RefreshTvStatusAsync());
        };

        StateChanged += (_, _) => { if (IsLoaded) UpdateStatusTimers(); };

        Closing += MainWindow_Closing;
        Closed += MainWindow_Closed;
    }

    private async Task RefreshStatusAsync(bool manual = false)
    {
        if (_linuxStatusChecking || _linuxPowerBusy || _appLifetime.IsCancellationRequested) return;

        _linuxStatusChecking = true;
        int generation = _openBenchGeneration;

        if (manual)
        {
            StatusText.Text = "Checking...";
            StatusText.Foreground = Brushes.Gray;
            OutputText.Text = "";
        }

        try
        {
            string uptime = await _sshService.ExecuteAsync("uptime -p", commandTimeout: TimeSpan.FromSeconds(10), cancellationToken: _appLifetime.Token);
            if (_linuxPowerBusy || _appLifetime.IsCancellationRequested || generation != _openBenchGeneration) return;

            StatusText.Text = "Online";
            StatusText.Foreground = Brushes.LightGreen;
            UptimeText.Text = $"Uptime: {uptime}";
            SetOpenBenchAvailability(true);
        }
        catch (OperationCanceledException) when (_appLifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (_linuxPowerBusy || _appLifetime.IsCancellationRequested || generation != _openBenchGeneration) return;
            StatusText.Text = "Unavailable";
            StatusText.Foreground = Brushes.OrangeRed;
            UptimeText.Text = "Uptime: Unknown";
            SetOpenBenchAvailability(false);
            if (manual) OutputText.Text = ex.Message;
        }
        finally { _linuxStatusChecking = false; }
    }

    private void SetOpenBenchAvailability(bool? online)
    {
        bool changed = _openBenchOnline != online;

        _openBenchOnline = online;

        if (changed)
        {
            if (online != true)
            {
                _openBenchGeneration++;
                ClearOpenBenchReadings();
            }
            else { MediaStatusText.Text = "Refresh to read the active player"; }

            UpdateHardwareTimer();
        }

        UpdatePowerButtons();
    }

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
        MediaControls.IsEnabled = canAccess && !_mediaBusy;
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) { SystemCommands.MinimizeWindow(this); }
    private void Maximize_Click(object sender, RoutedEventArgs e) { if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this); else SystemCommands.MaximizeWindow(this); }
    private void Close_Click(object sender, RoutedEventArgs e) { Close(); }

    private async void ShowDashboard_Click(object sender, RoutedEventArgs e)
    {
        if (_tvRemoteView?.IsBusy == true || DashboardView.Visibility == Visibility.Visible) return;
        ShowScreen(DashboardView, DashboardNav);
        await Task.WhenAll(RefreshStatusAsync(), RefreshTvStatusAsync());
    }

    private async void RefreshDashboard_Click(object sender, RoutedEventArgs e) { await Task.WhenAll(RefreshStatusAsync(true), RefreshTvStatusAsync()); }

    private async void ShowOpenBench_Click(object sender, RoutedEventArgs e)
    {
        if (_tvRemoteView?.IsBusy == true || OpenBenchHost.Visibility == Visibility.Visible) return;
        ShowScreen(OpenBenchHost, OpenBenchNav);
        await RefreshStatusAsync();
    }

    private async void OpenTvRemote_Click(object sender, RoutedEventArgs e)
    {
        if (TvRemoteHost.Visibility == Visibility.Visible || _tvCommandBusy) return;
        _tvRemoteView ??= new TvRemoteView(_tvService);
        TvRemoteHost.Content = _tvRemoteView;
        ShowScreen(TvRemoteHost, TvNav);
        await _tvRemoteView.RefreshAsync();
    }

    private void ShowScreen(FrameworkElement screen, Button navigation)
    {
        DashboardView.Visibility = screen == DashboardView ? Visibility.Visible : Visibility.Collapsed;
        OpenBenchHost.Visibility = screen == OpenBenchHost ? Visibility.Visible : Visibility.Collapsed;
        TvRemoteHost.Visibility = screen == TvRemoteHost ? Visibility.Visible : Visibility.Collapsed;
        SettingsHost.Visibility = screen == SettingsHost ? Visibility.Visible : Visibility.Collapsed;

        foreach (Button button in new[] { DashboardNav, OpenBenchNav, TvNav, SettingsNav })
        {
            bool selected = button == navigation;

            (string tintKey, string backgroundKey) = button == OpenBenchNav
                ? ("OpenBenchTintBrush", "OpenBenchSurfaceBrush")
                : button == TvNav
                    ? ("TvTintBrush", "TvSurfaceBrush")
                    : ("AccentBrush", "SelectedNavBrush");

            Brush tint = (Brush)FindResource(tintKey);

            button.Background = (Brush)FindResource(selected ? backgroundKey : "SurfaceBrush");
            button.Foreground = selected || button == OpenBenchNav || button == TvNav
                ? tint
                : (Brush)FindResource("MutedBrush");

            button.BorderBrush = selected ? tint : Brushes.Transparent;
        }

        UpdateStatusTimers();
        UpdateHardwareTimer();
    }

    private void RefreshRate_Click(object sender, RoutedEventArgs e) { RefreshRatePopup.IsOpen = !RefreshRatePopup.IsOpen; }

    private async void RefreshOption_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || !int.TryParse(button.Tag?.ToString(), out int seconds) || seconds < 0) return;
        _dashboardRefreshSeconds = seconds;
        UpdateStatusTimers();
        if (seconds > 0 && DashboardView.Visibility == Visibility.Visible && WindowState != WindowState.Minimized) await Task.WhenAll(RefreshStatusAsync(), RefreshTvStatusAsync());
    }

    private void UpdateStatusTimers()
    {
        _statusTimer.Stop();
        _tvStatusTimer.Stop();
        RefreshRatePopup.IsOpen = false;
        RefreshRateButton.Content = _dashboardRefreshSeconds == 0 ? "Refresh · Manual ▾" : $"Refresh · {_dashboardRefreshSeconds}s ▾";
        if (_dashboardRefreshSeconds == 0 || WindowState == WindowState.Minimized || DashboardView.Visibility != Visibility.Visible) return;
        TimeSpan interval = TimeSpan.FromSeconds(_dashboardRefreshSeconds);
        _statusTimer.Interval = interval;
        _tvStatusTimer.Interval = interval;
        _statusTimer.Start();
        _tvStatusTimer.Start();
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

    private async void Refresh_Click(object sender, RoutedEventArgs e) { await RefreshStatusAsync(true); }
    private async void Mirror_Click(object sender, RoutedEventArgs e) { await ConnectDesktopAsync(false); }
    private async void Extend_Click(object sender, RoutedEventArgs e) { await ConnectDesktopAsync(true); }

    private void Disconnect_Click(object sender, RoutedEventArgs e)
    {
        try { OutputText.Text = _desktopService.Disconnect() ? "Disconnect requested..." : "Unable to close Remote Desktop"; }
        catch (Exception ex) { OutputText.Text = $"Error: {ex.Message}"; }
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (_tvRemoteView?.IsBusy == true || SettingsHost.Visibility == Visibility.Visible || _linuxPowerBusy || _deskflowBusy || _tvCommandBusy) return;
        SettingsHost.Content ??= new SettingsView(new DiagnosticsService(_sshService, _tvService));
        ShowScreen(SettingsHost, SettingsNav);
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

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (SettingsHost.Content is SettingsView { IsBusy: true })
        {
            e.Cancel = true;
            CoreDialog.Notice(this, "Diagnostics Running", "Wait for diagnostics to finish before exiting CM Core.");
            return;
        }
    
        if (_tvRemoteView?.IsBusy == true || _tvCommandBusy || _linuxPowerBusy || _deskflowBusy)
        {
            e.Cancel = true;
            return;
        }

        if (_desktopSessionActive)
        {
            e.Cancel = true;

            CoreDialog.Notice(this, "Remote Desktop Active", "Disconnect Remote Desktop before exiting CM Core.");
            return;
        }

        if (_deskflowService?.HasSession != true) return;

        if (!_deskflowService.LocalRunning)
        {
            e.Cancel = !CoreDialog.Confirm(this, "Deskflow Cleanup", "The Ubuntu Deskflow client may still be running. Close CM Core anyway?");
            return;
        }

        e.Cancel = true;

        CoreDialog.Notice(this, "Deskflow Active", "Stop Deskflow before exiting CM Core.");
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        _statusTimer.Stop();
        _tvStatusTimer.Stop();
        _hardwareTimer.Stop();

        _appLifetime.Cancel();
    }
}
