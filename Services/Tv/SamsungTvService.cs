using CMCore.Models;

namespace CMCore.Services;

public class SamsungTvService
{
    private readonly WakeOnLanService _wakeService = new();
    private readonly DeviceDiscoveryService _discovery = new();
    private readonly TvRemoteConnection _remote;
    private readonly TvVolumeControl _volume;

    public SamsungTvService()
    {
        _remote = new TvRemoteConnection(_discovery);
        _volume = new TvVolumeControl(_discovery);
    }

    public async Task WakeAsync()
    {
        for (int i = 0; i < 5; i++)
        {
            await _wakeService.WakeAsync(AppSettings.Current.TvMacAddress, AppSettings.Current.BroadcastAddress);

            if (i < 4) await Task.Delay(1000);
        }
    }

    public async Task<bool> IsReachableAsync(CancellationToken cancellationToken = default) { return await _discovery.FindTvAsync(cancellationToken) is not null; }

    public Task PairAsync() => _remote.PairAsync();
    public Task SendKeyAsync(string key) => _remote.SendKeyAsync(key);
    public Task ResetPairingAsync() => _remote.ResetPairingAsync();

    public Task<int> GetVolumeAsync() => _volume.GetVolumeAsync();
    public Task<(int Volume, bool Cancelled)> ChangeVolumeAsync(int value, bool relative, Func<int, int, bool> confirm) => _volume.ChangeVolumeAsync(value, relative, confirm);
}
