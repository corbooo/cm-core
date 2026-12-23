using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

using CMCore.Models;

namespace CMCore.Services;

internal static class HomeNetwork
{
    public static string GetSubnetPrefix()
    {
        if (!IPAddress.TryParse(AppSettings.Current.BroadcastAddress, out var broadcast) || broadcast.AddressFamily != AddressFamily.InterNetwork || broadcast.GetAddressBytes()[3] != 255)
        {
            throw new InvalidOperationException("Configure a valid IPv4 /24 broadcast address.");
        }

        byte[] bytes = broadcast.GetAddressBytes();

        return $"{bytes[0]}.{bytes[1]}.{bytes[2]}.";
    }

    public static bool ContainsAddress(string host) { return IPAddress.TryParse(host, out var address) && address.AddressFamily == AddressFamily.InterNetwork && address.ToString() == host && host.StartsWith(GetSubnetPrefix(), StringComparison.Ordinal) && address.GetAddressBytes()[3] is > 0 and < 255; }

    public static bool IsConnected()
    {
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(network => network.OperationalStatus == OperationalStatus.Up && network.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(network => network.GetIPProperties().UnicastAddresses)
            .Any(address => address.PrefixLength == 24 && ContainsAddress(address.Address.ToString()));
    }

    public static void RequireConnection() { if (!IsConnected()) { throw new InvalidOperationException("Connect to the configured home network."); } }
}