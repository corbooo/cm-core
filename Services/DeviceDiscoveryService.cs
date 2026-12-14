using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using CMCore.Models;

namespace CMCore.Services;

public class DeviceDiscoveryService
{
    private string _host = AppSettings.Current.TvHost;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private DateTime _nextScan = DateTime.MinValue;

    public async Task<string?> FindTvAsync()
    {
        await _gate.WaitAsync();

        try
        {
            // Our current network uses a /24 subnet.
            string broadcast = AppSettings.Current.BroadcastAddress;

            string prefix = broadcast[..(broadcast.LastIndexOf('.') + 1)];

            // Try the last known address first.
            bool reachable = await CanConnectAsync(_host);

            var candidates = await ReadCacheAsync(prefix);

            if (reachable && candidates.Contains(_host)) return _host;

            foreach (string ip in candidates)
            {
                if (await CanConnectAsync(ip)) return _host = ip;
            }

            // Limit active discovery to once per minute.
            if (DateTime.UtcNow < _nextScan) return null;

            bool localSubnet = NetworkInterface
                .GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Any(a => a.PrefixLength == 24 && a.Address.ToString().StartsWith(prefix));

            if (!localSubnet) return null;

            await ScanSubnetAsync(prefix);

            _nextScan = DateTime.UtcNow.AddMinutes(1);

            foreach (string ip in await ReadCacheAsync(prefix))
            {
                if (await CanConnectAsync(ip)) return _host = ip;
            }

            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<string[]> ReadCacheAsync(string prefix)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "arp.exe"),
            Arguments = "-a",
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(startInfo) ?? throw new Exception("Unable to read ARP cache.");

        string output = await process.StandardOutput.ReadToEndAsync();

        await process.WaitForExitAsync();

        string mac = AppSettings.Current.TvMacAddress.Replace(':', '-');

        var addresses = new List<string>();

        foreach (string line in output.Split('\n'))
        {
            string[] parts = Regex.Split(line.Trim(), @"\s+");

            if (parts.Length >= 2 && parts[0].StartsWith(prefix) && parts[1].Equals(mac, StringComparison.OrdinalIgnoreCase))
            {
                addresses.Add(parts[0]);
            }
        }

        return addresses.Distinct().ToArray();
    }

    private async Task ScanSubnetAsync(string prefix)
    {
        await Parallel.ForEachAsync(
            Enumerable.Range(1, 254),
            new ParallelOptions { MaxDegreeOfParallelism = 24 },
            async (number, _) =>
            {
                using var ping = new Ping();

                try
                {
                    await ping.SendPingAsync($"{prefix}{number}", 300);
                }
                catch (PingException)
                {
                    // Device unavailable.
                }
            });
    }

    private async Task<bool> CanConnectAsync(string host)
    {
        using var client = new TcpClient();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        try
        {
            await client.ConnectAsync(host, 8002, timeout.Token);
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