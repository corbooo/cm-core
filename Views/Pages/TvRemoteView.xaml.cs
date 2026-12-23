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
            CurrentVolumeText.Text = "—";
            await _tvService.WakeAsync();
            return "Wake requested.";
        });
    }

    private async void Key_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string key) return;

        await RunAsync(async () =>
        {
            if (key == "KEY_POWER") CurrentVolumeText.Text = "—";

            await _tvService.SendKeyAsync(key);
            return $"{button.Content} command sent.";
        });
    }

    private async void RefreshVolume_Click(object sender, RoutedEventArgs e) { await RunAsync(RefreshVolumeAsync); }

    private async Task<string> RefreshVolumeAsync()
    {
        CurrentVolumeText.Text = "—";
        int volume = await _tvService.GetVolumeAsync();
        UpdateVolume(volume);
        return "Volume synchronized.";
    }

    private async void ApplyVolume_Click(object sender, RoutedEventArgs e)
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
        CurrentVolumeText.Text = "—";
        var (volume, cancelled) = await _tvService.ChangeVolumeAsync(value, relative, ConfirmVolume);

        UpdateVolume(volume);
        return cancelled ? "Volume change cancelled." : $"Volume set to {volume}.";
    }

    private void UpdateVolume(int volume)
    {
        CurrentVolumeText.Text = volume.ToString();
        VolumeSlider.Value = volume;
    }

    private bool ConfirmVolume(int current, int desired) { return CoreDialog.Confirm(Window.GetWindow(this)!, "High Volume Warning", $"Increase TV volume from {current} to {desired}?\n\nThis may be excessively loud."); }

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

    private async void PairTv_Click(object sender, RoutedEventArgs e)
    {
        await RunAsync(async () =>
        {
            FeedbackText.Text = "Approve pairing on the TV if prompted...";

            await _tvService.PairAsync();
            return "TV pairing verified.";
        });
    }

    private async void ResetPairing_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;

        bool confirmed = CoreDialog.Confirm(Window.GetWindow(this)!, "Reset TV Pairing", "Remove the saved TV authorization?\n\n" + "You will need to pair with the TV again.");

        if (!confirmed) return;

        await RunAsync(async () =>
        {
            await _tvService.ResetPairingAsync();
            return "Pairing cleared. Select Pair TV.";
        });
    }
}
