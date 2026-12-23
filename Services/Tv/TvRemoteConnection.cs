using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace CMCore.Services;

internal sealed class TvRemoteConnection
{
    private readonly DeviceDiscoveryService _discovery;

    public TvRemoteConnection(DeviceDiscoveryService discovery) { _discovery = discovery; }

    public Task PairAsync() { return ExecuteRemoteAsync(null); }

    public Task SendKeyAsync(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return ExecuteRemoteAsync(key);
    }

    private async Task ExecuteRemoteAsync(string? key)
    {
        bool pairing = key is null;

        string host = await _discovery.ResolveTvHostAsync();
        string? token = await TvTokenStore.LoadAsync();

        if (!pairing && string.IsNullOrWhiteSpace(token)) { throw new InvalidOperationException("TV not paired. Select Pair TV."); }

        string name = Convert.ToBase64String(Encoding.UTF8.GetBytes("SamsungTvRemoteCli"));
        string query = $"name={Uri.EscapeDataString(name)}";

        if (!string.IsNullOrWhiteSpace(token)) { query += $"&token={Uri.EscapeDataString(token)}"; }

        var uri = new UriBuilder("wss", host, 8002, "/api/v2/channels/samsung.remote.control") { Query = query }.Uri;

        using var socket = new ClientWebSocket();

        socket.Options.RemoteCertificateValidationCallback = (_, certificate, _, _) => DeviceDiscoveryService.MatchesCertificate(certificate);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(pairing ? 45 : 20));

        try
        {
            HomeNetwork.RequireConnection();

            await socket.ConnectAsync(uri, timeout.Token);

            while (true)
            {
                string response = await ReceiveMessageAsync(socket, timeout.Token);

                using var document = JsonDocument.Parse(response);
                var root = document.RootElement;

                if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("event", out var eventProperty)) { continue; }

                string? eventName = eventProperty.GetString();

                if (eventName == "ms.channel.unauthorized") { throw new InvalidOperationException("TV authorization denied. Reset pairing and try again."); }
                if (eventName != "ms.channel.connect") continue;

                if (root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object && data.TryGetProperty("token", out var newToken))
                {
                    string? updatedToken = newToken.ValueKind switch
                    {
                        JsonValueKind.String => newToken.GetString(),
                        JsonValueKind.Number => newToken.GetRawText(),
                        _ => null
                    };

                    if (!string.IsNullOrWhiteSpace(updatedToken) && updatedToken != token)
                    {
                        await TvTokenStore.SaveAsync(updatedToken);
                        token = updatedToken;
                    }
                }

                if (string.IsNullOrWhiteSpace(token)) { throw new InvalidOperationException( "TV did not provide a pairing token."); }

                break;
            }

            // Pairing does not require sending a remote command.
            if (pairing) return;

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

            HomeNetwork.RequireConnection();

            await socket.SendAsync(new ArraySegment<byte>(payload), WebSocketMessageType.Text, true, timeout.Token);
            await Task.Delay(500);
        }
        catch (OperationCanceledException) { throw new TimeoutException(pairing ? "Pairing timed out. Check the TV for an approval request." : "TV connection timed out."); }
        catch (WebSocketException) { throw new InvalidOperationException("TV connection failed. Check connectivity and certificate."); }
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

    public Task ResetPairingAsync() { return TvTokenStore.ResetAsync(); }
}
