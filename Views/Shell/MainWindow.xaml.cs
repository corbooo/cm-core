using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using CMCore.Services;

namespace CMCore;

public partial class MainWindow : Window
{
    private TvRemoteView? _tvRemoteView;
    private readonly SshService _sshService = new();
    private readonly SamsungTvService _tvService = new();

    private readonly CancellationTokenSource _appLifetime = new();

    public MainWindow()
    {
        InitializeComponent();
        InitializeOpenBench();
        InitializeRemoteAccess();
        InitializeDashboard();
        UpdatePowerButtons();

        Loaded += async (_, _) =>
        {
            UpdateDashboardTimer();
            UpdateHardwareTimer();
            await RefreshDashboardAsync();
        };

        StateChanged += (_, _) =>
        {
            if (!IsLoaded) return;
            UpdateDashboardTimer();
            UpdateHardwareTimer();
        };

        Closing += MainWindow_Closing;
        Closed += MainWindow_Closed;
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) { SystemCommands.MinimizeWindow(this); }
    private void Maximize_Click(object sender, RoutedEventArgs e) { if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this); else SystemCommands.MaximizeWindow(this); }
    private void Close_Click(object sender, RoutedEventArgs e) { Close(); }

    private async void ShowDashboard_Click(object sender, RoutedEventArgs e)
    {
        if (_tvRemoteView?.IsBusy == true || DashboardView.Visibility == Visibility.Visible) return;
        ShowScreen(DashboardView, DashboardNav);
        await RefreshDashboardAsync();
    }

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
            button.Foreground = selected || button == OpenBenchNav || button == TvNav ? tint : (Brush)FindResource("MutedBrush");

            button.BorderBrush = selected ? tint : Brushes.Transparent;
        }

        UpdateDashboardTimer();
        UpdateHardwareTimer();
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (_tvRemoteView?.IsBusy == true || SettingsHost.Visibility == Visibility.Visible || _linuxPowerBusy || _deskflowBusy || _tvCommandBusy) return;
        SettingsHost.Content ??= new SettingsView(new DiagnosticsService(_sshService, _tvService));
        ShowScreen(SettingsHost, SettingsNav);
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
            CoreDialog.Notice(this, "Operation in Progress", "Wait for the current operation to finish before exiting CM Core.");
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
        _dashboardTimer.Stop();
        _hardwareTimer.Stop();

        _appLifetime.Cancel();
    }
}
