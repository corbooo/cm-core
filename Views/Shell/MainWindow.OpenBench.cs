using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using CMCore.Services;

namespace CMCore;

public partial class MainWindow
{
    private bool? _openBenchOnline;
    private int _openBenchGeneration;
    private bool _linuxStatusChecking;

    private OpenBenchService _openBenchService = null!;
    private readonly DispatcherTimer _hardwareTimer = new();
    private int _hardwareRefreshSeconds;
    private bool _hardwareBusy, _mediaBusy;
    private DateTime? _hardwareUpdated;
    private double _hardwareDuration;
    private string? _hardwareError;
    private long? _lastOpenBenchFailureCheck;

    private void InitializeOpenBench()
    {
        _openBenchService = new OpenBenchService(_sshService);

        _hardwareTimer.Tick += async (_, _) =>
        {
            if (_hardwareRefreshSeconds > 0) await RefreshHardwareAsync();
        };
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
            OutputText.Text = "Ready";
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

    private async void Refresh_Click(object sender, RoutedEventArgs e) { await RefreshStatusAsync(true); }

    private bool CanMonitorHardware => OpenBenchHost.Visibility == Visibility.Visible && WindowState != WindowState.Minimized && _openBenchOnline == true && !_linuxPowerBusy && !_appLifetime.IsCancellationRequested;

    private void UpdateHardwareTimer()
    {
        _hardwareTimer.Stop();
        HardwareRatePopup.IsOpen = false;
        HardwareRateButton.Content = _hardwareRefreshSeconds == 0 ? "Monitoring · Off ▾" : $"Monitoring · {_hardwareRefreshSeconds}s ▾";

        if (_hardwareRefreshSeconds > 0 && CanMonitorHardware)
        {
            _hardwareTimer.Interval = TimeSpan.FromSeconds(_hardwareRefreshSeconds);
            _hardwareTimer.Start();
        }

        UpdateHardwareStatus();
    }

    private void HardwareRate_Click(object sender, RoutedEventArgs e) { HardwareRatePopup.IsOpen = !HardwareRatePopup.IsOpen; }

    private async void HardwareRateOption_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || !int.TryParse(button.Tag?.ToString(), out int seconds) || seconds < 0) return;

        _hardwareRefreshSeconds = seconds;
        UpdateHardwareTimer();
        if (seconds > 0) await RefreshHardwareAsync();
    }

    private async void HardwareRefresh_Click(object sender, RoutedEventArgs e) { await RefreshHardwareAsync(); }

    private async Task RefreshHardwareAsync()
    {
        if (_hardwareBusy || !CanMonitorHardware) return;

        int generation = _openBenchGeneration;

        _hardwareBusy = true;
        UpdatePowerButtons();
        bool includeGpu = IncludeGpuCheckBox.IsChecked == true;
        var watch = Stopwatch.StartNew();
        UpdateHardwareStatus();

        try
        {
            var data = await _openBenchService.GetHardwareAsync(includeGpu, _appLifetime.Token);
            if (_appLifetime.IsCancellationRequested || generation != _openBenchGeneration) return;

            CpuText.Text = $"{data.CpuPercent:0}% · {Temperature(data.CpuTemp)}";
            CpuBar.Value = Math.Clamp(data.CpuPercent, 0, 100);
            MemoryText.Text = $"{data.MemoryPercent:0}% · {data.MemoryUsedGiB:0.0}/{data.MemoryTotalGiB:0.0} GiB";
            MemoryBar.Value = Math.Clamp(data.MemoryPercent, 0, 100);
            StorageText.Text = $"{data.StoragePercent:0}% · {data.StorageUsedGiB:0.0}/{data.StorageTotalGiB:0.0} GiB";
            StorageBar.Value = Math.Clamp(data.StoragePercent, 0, 100);
            GpuText.Text = !includeGpu ? "Excluded" : data.GpuPercent is double gpu ? $"{gpu:0}% · {Temperature(data.GpuTemp)}" : $"— · {Temperature(data.GpuTemp)}";
            GpuBar.Value = Math.Clamp(data.GpuPercent ?? 0, 0, 100);

            _hardwareUpdated = DateTime.Now;
            _hardwareDuration = watch.Elapsed.TotalMilliseconds;
            _hardwareError = null;
        }
        catch (OperationCanceledException) when (_appLifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (generation != _openBenchGeneration || _appLifetime.IsCancellationRequested) return;

            _hardwareError = ex.Message;
            await CheckOpenBenchConnectionAfterFailureAsync(generation);
        }
        finally
        {
            _hardwareBusy = false;

            if (!_appLifetime.IsCancellationRequested)
            {
                UpdatePowerButtons();
                UpdateHardwareStatus();
            }
        }
    }

    private async Task CheckOpenBenchConnectionAfterFailureAsync(int generation)
    {
        if (generation != _openBenchGeneration || _openBenchOnline != true || _linuxStatusChecking || _linuxPowerBusy || _appLifetime.IsCancellationRequested) return;

        if (_lastOpenBenchFailureCheck is long last && Stopwatch.GetElapsedTime(last) < TimeSpan.FromSeconds(15)) return;

        _lastOpenBenchFailureCheck = Stopwatch.GetTimestamp();
        await RefreshStatusAsync();
    }

    private static string Temperature(double? value) => value is double temp ? $"{temp:0}°C" : "—°C";

    private void UpdateHardwareStatus()
    {
        string mode = _hardwareRefreshSeconds == 0
            ? "Monitoring off"
            : _openBenchOnline != true || _linuxPowerBusy
                ? "Monitoring paused · Waiting for OpenBench"
                : CanMonitorHardware ? $"Every {_hardwareRefreshSeconds}s" : "Monitoring paused";

        string last = _hardwareUpdated is DateTime time ? $" · {time:HH:mm:ss} · {_hardwareDuration:0} ms" : " · No readings yet";

        HardwareStatusText.Text = mode + (_hardwareBusy && CanMonitorHardware ? " · Reading..." : _hardwareError != null ? " · Update failed" + last : last);
        HardwareStatusText.Foreground = _hardwareError != null && !_hardwareBusy ? Brushes.OrangeRed : (Brush)FindResource("MutedBrush");
        HardwareStatusText.ToolTip = _hardwareError ?? "Last successful update and total request duration. Off disables automatic polling.";
    }

    private void ClearOpenBenchReadings()
    {
        CpuText.Text = GpuText.Text = MemoryText.Text = StorageText.Text = "—";

        CpuBar.Value = GpuBar.Value = MemoryBar.Value = StorageBar.Value = 0;

        _hardwareUpdated = null;
        _hardwareDuration = 0;
        _hardwareError = null;
        _lastOpenBenchFailureCheck = null;

        MediaTrackText.Text = "No track retrieved";
        MediaStatusText.Text = "Waiting for OpenBench";
        MediaPlayButton.Content = "Play / Pause";
    }

    private async void MediaRefresh_Click(object sender, RoutedEventArgs e) { await RefreshMediaAsync(); }
    private async void MediaAction_Click(object sender, RoutedEventArgs e) { if (sender is Button button && button.Tag is string action) await RefreshMediaAsync(action); }

    private async Task RefreshMediaAsync(string? action = null)
    {
        if (_mediaBusy || _linuxPowerBusy || _openBenchOnline != true || _appLifetime.IsCancellationRequested) return;

        int generation = _openBenchGeneration;

        _mediaBusy = true;
        MediaControls.IsEnabled = false;
        MediaStatusText.Text = "Contacting player...";

        try
        {
            var media = await _openBenchService.GetMediaAsync(action, _appLifetime.Token);

            if (_appLifetime.IsCancellationRequested || generation != _openBenchGeneration) return;

            MediaTrackText.Text = media.Track;
            MediaStatusText.Text = media.Status;
            MediaPlayButton.Content = media.Status == "Playing" ? "Pause" : "Play";
        }
        catch (OperationCanceledException) when (_appLifetime.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (generation != _openBenchGeneration || _appLifetime.IsCancellationRequested) return;

            MediaTrackText.Text = "Player unavailable";
            MediaStatusText.Text = ex.Message;
            await CheckOpenBenchConnectionAfterFailureAsync(generation);
        }
        finally
        {
            _mediaBusy = false;

            if (!_appLifetime.IsCancellationRequested) UpdatePowerButtons();
        }
    }
}
