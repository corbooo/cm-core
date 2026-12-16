using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;

using CMCore.Models;

namespace CMCore.Services;

public class DeviceDiscoveryService
{
    private string? _host;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private DateTime _nextScan = DateTime.MinValue;

    public async Task<string?> FindTvAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);

        try
        {
            if (!IsOnHomeNetwork()) return null;

            string fingerprint = AppSettings.Current.TvCertificateSha256;

            if (string.IsNullOrWhiteSpace(fingerprint) || fingerprint.Length != 64 || !fingerprint.All(Uri.IsHexDigit)) { throw new InvalidOperationException("TV certificate fingerprint is missing or invalid."); }

            string prefix = GetSubnetPrefix();
            var candidates = await ReadCacheAsync(cancellationToken);

            if (_host is not null && candidates.Contains(_host) && await VerifyTvAsync(_host, cancellationToken)) { return _host; }

            foreach (string ip in candidates.Where(ip => ip != _host)) { if (await VerifyTvAsync(ip, cancellationToken)) return _host = ip; }

            _host = null;

            if (DateTime.UtcNow < _nextScan) return null;

            _nextScan = DateTime.UtcNow.AddMinutes(1);

            await ScanSubnetAsync(prefix, cancellationToken);

            if (!IsOnHomeNetwork()) return null;

            foreach (string ip in await ReadCacheAsync(cancellationToken)) { if (await VerifyTvAsync(ip, cancellationToken)) return _host = ip; }

            return null;
        }
        finally { _gate.Release(); }
    }

    private static string GetSubnetPrefix()
    {
        if (!IPAddress.TryParse(AppSettings.Current.BroadcastAddress, out var broadcast) || broadcast.AddressFamily != AddressFamily.InterNetwork || broadcast.GetAddressBytes()[3] != 255)
        {
            throw new InvalidOperationException("Configure a valid IPv4 /24 broadcast address.");
        }

        byte[] bytes = broadcast.GetAddressBytes();

        return $"{bytes[0]}.{bytes[1]}.{bytes[2]}.";
    }

    internal static bool IsHomeAddress(string host)
    {
        return IPAddress.TryParse(host, out var address) &&
            address.AddressFamily == AddressFamily.InterNetwork &&
            address.ToString() == host &&
            host.StartsWith(GetSubnetPrefix(), StringComparison.Ordinal) &&
            address.GetAddressBytes()[3] is > 0 and < 255;
    }

    internal static bool IsOnHomeNetwork()
    {
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(network => network.OperationalStatus == OperationalStatus.Up && network.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(network => network.GetIPProperties().UnicastAddresses)
            .Any(address => address.Address.AddressFamily == AddressFamily.InterNetwork && address.PrefixLength == 24 && IsHomeAddress(address.Address.ToString()));
    }

    internal static void RequireHomeNetwork() { if (!IsOnHomeNetwork()) { throw new InvalidOperationException("Connect to the configured home network."); } }

    private async Task<string[]> ReadCacheAsync(CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "arp.exe"),
            WorkingDirectory = Environment.SystemDirectory,
            Arguments = "-a",
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = Process.Start(startInfo) ?? throw new Exception("Unable to read ARP cache.");

        using var registration = cancellationToken.Register(() => ProcessCleanup.RequestStop(process));

        string output = await process.StandardOutput.ReadToEndAsync(cancellationToken);

        await process.WaitForExitAsync(cancellationToken);

        string mac = AppSettings.Current.TvMacAddress.Replace(':', '-');
        var addresses = new List<string>();

        foreach (string line in output.Split('\n'))
        {
            string[] parts = Regex.Split(line.Trim(), @"\s+");

            if (parts.Length >= 2 && IsHomeAddress(parts[0]) && parts[1].Equals(mac, StringComparison.OrdinalIgnoreCase)) { addresses.Add(parts[0]); }
        }

        return addresses.Distinct().ToArray();
    }

    private async Task ScanSubnetAsync(string prefix, CancellationToken cancellationToken)
    {
        if (!IsOnHomeNetwork()) return;

        await Parallel.ForEachAsync(
            Enumerable.Range(1, 254),
            new ParallelOptions
            {
                MaxDegreeOfParallelism = 24,
                CancellationToken = cancellationToken
            },
            async (number, _) =>
            {
                using var ping = new Ping();

                try { await ping.SendPingAsync($"{prefix}{number}", 300); }
                catch (PingException) { /* Device unavailable. */ }
            });
    }

    internal static async Task<bool> VerifyTvAsync(string host, CancellationToken cancellationToken = default)
    {
        if (!IsOnHomeNetwork() || !IsHomeAddress(host)) return false;

        using var client = new TcpClient(AddressFamily.InterNetwork);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        timeout.CancelAfter(TimeSpan.FromSeconds(3));

        try
        {
            await client.ConnectAsync(host, 8002, timeout.Token);

            using var ssl = new SslStream(client.GetStream(), false, (_, certificate, _, _) => MatchesCertificate(certificate));

            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host }, timeout.Token);

            return ssl.IsAuthenticated && ssl.IsEncrypted && IsOnHomeNetwork();
        }
        catch (Exception ex) when (ex is SocketException or IOException or AuthenticationException or OperationCanceledException) { return false; }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
    }

    internal static bool MatchesCertificate(X509Certificate? certificate)
    {
        if (certificate is null) return false;

        string hash = Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData()));

        return hash.Equals(AppSettings.Current.TvCertificateSha256, StringComparison.OrdinalIgnoreCase);
    }
}