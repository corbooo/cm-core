using System.IO;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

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

    public async Task SendKeyAsync(string key)
    {
        string tokenPath = GetTokenPath();

        if (!File.Exists(tokenPath)) throw new Exception("TV authentication token not found.");

        string token = (await File.ReadAllTextAsync(tokenPath)).Trim();

        if (string.IsNullOrWhiteSpace(token)) throw new Exception("TV authentication token is empty.");

        string name = Convert.ToBase64String(Encoding.UTF8.GetBytes("SamsungTvRemoteCli"));
        string fingerprint = AppSettings.Current.TvCertificateSha256;

        if (fingerprint.Length != 64) throw new Exception("TV certificate fingerprint is missing or invalid.");

        var uri = new UriBuilder("wss", AppSettings.Current.TvHost, 8002, "/api/v2/channels/samsung.remote.control")
        {
            Query = $"name={Uri.EscapeDataString(name)}" + $"&token={Uri.EscapeDataString(token)}"
        }.Uri;

        using var socket = new ClientWebSocket();

        socket.Options.RemoteCertificateValidationCallback = (_, certificate, _, _) => {
            if (certificate == null) return false;

            string hash = Convert.ToHexString(SHA256.HashData(certificate.GetRawCertData()));

            return string.Equals(hash, fingerprint, StringComparison.OrdinalIgnoreCase);
        };

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));

        try
        {
            await socket.ConnectAsync(uri, timeout.Token);

            while (true)
            {
                string response = await ReceiveMessageAsync(socket, timeout.Token);
                using var document = JsonDocument.Parse(response);
                var root = document.RootElement;

                if (!root.TryGetProperty("event", out var eventProperty)) continue;

                string? eventName = eventProperty.GetString();

                if (eventName == "ms.channel.unauthorized") throw new Exception("TV authorization denied.");

                if (eventName == "ms.channel.connect")
                {
                    if (root.TryGetProperty("data", out var data) && data.TryGetProperty("token", out var newToken))
                    {
                        string? updatedToken = newToken.GetString();

                        if (!string.IsNullOrWhiteSpace(updatedToken) && updatedToken != token)
                        {
                            await File.WriteAllTextAsync(tokenPath, updatedToken, timeout.Token);
                        }
                    }
                    break;
                }
            }
            
            var command = new
            {
                method = "ms.remote.control",
                @params = new
                {
                    Cmd = "Click",
                    DataOfCmd = key,
                    Option = "false",
                    TypeOfRemote = "SendRemoteKey"
                }
            };

            byte[] payload = JsonSerializer.SerializeToUtf8Bytes(command);

            await socket.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Text, true, timeout.Token);
            await Task.Delay(500);
        }
        catch (OperationCanceledException)
        {
            throw new Exception("TV connection timed out.");
        }
        catch (WebSocketException)
        {
            throw new Exception("TV connection failed. Check connectivity and certificate.");
        }
    }

    private string GetTokenPath()
    {
        string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CMCore", "tv-token.txt");

        if (File.Exists(path)) return path;

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "tv-token.txt");
    }

    private async Task<string> ReceiveMessageAsync(ClientWebSocket socket, CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[4096];

        using var message = new MemoryStream();

        WebSocketReceiveResult result;

        do
        {
            result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);

            if (result.MessageType == WebSocketMessageType.Close) throw new Exception("TV closed the connection.");

            message.Write(buffer, 0, result.Count);

            if (message.Length > 65536) throw new Exception("TV response is too large.");
        }
        while (!result.EndOfMessage);

        return Encoding.UTF8.GetString(message.ToArray());
    }
}