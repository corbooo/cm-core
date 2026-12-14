
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

using CMCore.Services;

namespace CMCore;

public partial class TvRemoteView : UserControl
{
    private readonly SamsungTvService _tvService;
    private bool _busy;

    public TvRemoteView(SamsungTvService tvService)
    {
        _tvService = tvService;
        InitializeComponent();
    }

    public bool IsBusy => _busy;

    public async Task RefreshAsync() { await RunAsync(RefreshVolumeAsync); }


    private async void Wake_Click(object sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            await _tvService.WakeAsync();
            return "Wake requested.";
        });
    }

    private async void Key_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string key) return;

        await RunAsync(async () =>
        {
            await _tvService.SendKeyAsync(key);

            if (key == "KEY_POWER") CurrentVolumeText.Text = "Current: Unknown";
            return $"{button.Content} command sent.";
        });
    }

    private async void RefreshVolume_Click(object sender, RoutedEventArgs e) { await RunAsync(RefreshVolumeAsync); }

    private async Task<string> RefreshVolumeAsync()
    {
        int volume = await _tvService.GetVolumeAsync();
        UpdateVolume(volume);
        return "Volume synchronized.";
    }

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && int.TryParse(button.Tag?.ToString(), out int volume))
        {
            VolumeSlider.Value = volume;
        }
    }

    private async void ApplyVolume_Click( object sender, RoutedEventArgs e)
    {
        int desired = (int)VolumeSlider.Value;
        await RunAsync(() => ChangeVolumeAsync(desired, false));
    }

    private async void RelativeVolume_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || !int.TryParse(button.Tag?.ToString(), out int change)) return;
        await RunAsync(() => ChangeVolumeAsync(change, true));
    }

    private async Task<string> ChangeVolumeAsync(int value, bool relative)
    {
        int? volume = await _tvService.ChangeVolumeAsync(value, relative, ConfirmVolume);

        if (volume is null)
        {
            UpdateVolume(await _tvService.GetVolumeAsync());
            return "Volume change cancelled.";
        }

        UpdateVolume(volume.Value);
        return $"Volume set to {volume.Value}.";
    }

    private void UpdateVolume(int volume)
    {
        CurrentVolumeText.Text = $"Current: {volume}";
        VolumeSlider.Value = volume;
    }

    private bool ConfirmVolume(int current, int desired)
    {
        return CoreDialog.Confirm(
            Window.GetWindow(this)!,
            "High Volume Warning",
            $"Increase TV volume from {current} to {desired}?\n\n" +
            "This may be excessively loud.");
    }
    
    private async Task RunAsync(Func<Task<string>> action)
    {
        if (_busy) return;

        _busy = true;
        RemoteControls.IsEnabled = false;

        try
        {
            FeedbackText.Text = "Working...";
            FeedbackText.Foreground = Brushes.Gray;

            FeedbackText.Text = await action();
            FeedbackText.Foreground = Brushes.LightGreen;
        }
        catch (Exception ex)
        {
            FeedbackText.Text = ex.Message;
            FeedbackText.Foreground = Brushes.OrangeRed;
        }
        finally
        {
            _busy = false;
            RemoteControls.IsEnabled = true;
        }
    }
}
