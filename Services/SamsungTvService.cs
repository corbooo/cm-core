using System.Net.Sockets;

using CMCore.Models;

namespace CMCore.Services;

public class SamsungTvService
{
    private readonly WakeOnLanService _wakeService = new();

    public async Task WakeAsync()
    {
        for (int i = 0; i < 5; i++)
        {
            await _wakeService.WakeAsync(AppSettings.Current.TvMacAddress, AppSettings.Current.BroadcastAddress);

            if (i < 4) await Task.Delay(1000);
        }
    }

    public async Task<bool> IsReachableAsync()
    {
        using var client = new TcpClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        try
        {
            await client.ConnectAsync(AppSettings.Current.TvHost, 8002, timeout.Token);

            return true;
        }
        catch (SocketException)
        {
            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}