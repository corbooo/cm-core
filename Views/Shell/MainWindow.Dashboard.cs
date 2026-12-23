using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace CMCore;

public partial class MainWindow
{
    private readonly DispatcherTimer _dashboardTimer = new();
    private int _dashboardRefreshSeconds;

    private bool CanRefreshDashboard => _dashboardRefreshSeconds > 0 && WindowState != WindowState.Minimized && DashboardView.Visibility == Visibility.Visible && !_appLifetime.IsCancellationRequested;

    private void InitializeDashboard()
    {
        _dashboardTimer.Tick += async (_, _) =>
        {
            if (CanRefreshDashboard) await RefreshDashboardAsync();
        };
    }

    private Task RefreshDashboardAsync(bool manual = false) => Task.WhenAll(RefreshStatusAsync(manual), RefreshTvStatusAsync());

    private async void RefreshDashboard_Click(object sender, RoutedEventArgs e) { await RefreshDashboardAsync(true); }
    private void RefreshRate_Click(object sender, RoutedEventArgs e) { RefreshRatePopup.IsOpen = !RefreshRatePopup.IsOpen; }

    private async void RefreshOption_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || !int.TryParse(button.Tag?.ToString(), out int seconds) || seconds < 0) return;

        _dashboardRefreshSeconds = seconds;
        UpdateDashboardTimer();
        if (CanRefreshDashboard) await RefreshDashboardAsync();
    }

    private void UpdateDashboardTimer()
    {
        _dashboardTimer.Stop();
        RefreshRatePopup.IsOpen = false;
        RefreshRateButton.Content = _dashboardRefreshSeconds == 0 ? "Refresh · Manual ▾" : $"Refresh · {_dashboardRefreshSeconds}s ▾";

        if (!CanRefreshDashboard) return;

        _dashboardTimer.Interval = TimeSpan.FromSeconds(_dashboardRefreshSeconds);
        _dashboardTimer.Start();
    }
}
