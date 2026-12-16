using System.Net;
using System.Net.Sockets;

namespace CMCore.Services;

public class WakeOnLanService
{
    public async Task WakeAsync(string macAddress, string broadcastAddress)
    {
        HomeNetwork.RequireConnection();
        
        byte[] mac = Convert.FromHexString(macAddress.Replace(":", "").Replace("-", ""));

        if (mac.Length != 6) throw new ArgumentException("Invalid MAC address.");

        byte[] packet = new byte[102];
        Array.Fill(packet, (byte)0xFF, 0, 6);

        for (int i = 0; i < 16; i++)
        {
            Array.Copy(mac, 0, packet, 6 + i * 6, 6);
        }

        using var client = new UdpClient();
        client.EnableBroadcast = true;

        var endpoint = new IPEndPoint(IPAddress.Parse(broadcastAddress), 9);
        await client.SendAsync(packet, packet.Length, endpoint);
    }
}