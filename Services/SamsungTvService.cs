using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

using CMCore.Models;

namespace CMCore.Services;

public class SamsungTvService
{
    private readonly WakeOnLanService _wakeService = new();
    private readonly DeviceDiscoveryService _discovery = new();

    private const int SafeVolumeLimit = 5;

    private readonly SemaphoreSlim _volumeGate = new(1, 1);

    private static readonly HttpClient _httpClient = new(
        new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false
        })
    {
        Timeout = TimeSpan.FromSeconds(5),
        MaxResponseContentBufferSize = 64 * 1024
    };

    public async Task WakeAsync()
    {
        for (int i = 0; i < 5; i++)
        {
            DeviceDiscoveryService.RequireHomeNetwork();

            await _wakeService.WakeAsync(AppSettings.Current.TvMacAddress, AppSettings.Current.BroadcastAddress);

            if (i < 4) await Task.Delay(1000);
        }
    }

    public async Task<bool> IsReachableAsync()
    {
        return await _discovery.FindTvAsync() is not null;
    }

    public async Task SendKeyAsync(string key)
    {
        string host = await ResolveTvHostAsync();
        string tokenPath = GetTokenPath();

        if (!File.Exists(tokenPath)) throw new Exception("TV authentication token not found.");
        string token = (await File.ReadAllTextAsync(tokenPath)).Trim();

        if (string.IsNullOrWhiteSpace(token)) throw new Exception("TV authentication token is empty.");

        string name = Convert.ToBase64String(Encoding.UTF8.GetBytes("SamsungTvRemoteCli"));
        var uri = new UriBuilder("wss", host, 8002, "/api/v2/channels/samsung.remote.control") { Query = $"name={Uri.EscapeDataString(name)}" + $"&token={Uri.EscapeDataString(token)}" }.Uri;

        using var socket = new ClientWebSocket();

        socket.Options.RemoteCertificateValidationCallback = (_, certificate, _, _) => DeviceDiscoveryService.MatchesCertificate(certificate);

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
        catch (OperationCanceledException) { throw new Exception("TV connection timed out."); }
        catch (WebSocketException) { throw new Exception("TV connection failed. Check connectivity and certificate."); }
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

    private async Task<string> ResolveTvHostAsync()
    {
        DeviceDiscoveryService.RequireHomeNetwork();
        return await _discovery.FindTvAsync() ?? throw new InvalidOperationException("TV unavailable or certificate not verified.");
    }

    private async Task<XDocument> SendVolumeRequestAsync(string host, string action, string arguments = "")
    {
        DeviceDiscoveryService.RequireHomeNetwork();
        if (!DeviceDiscoveryService.IsHomeAddress(host)) throw new InvalidOperationException("Invalid TV address.");

        const string service = "urn:schemas-upnp-org:service:RenderingControl:1";

        string body = $"""
            <?xml version="1.0"?>
            <s:Envelope
                xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"
                s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/">
                <s:Body>
                    <u:{action} xmlns:u="{service}">
                        <InstanceID>0</InstanceID>
                        <Channel>Master</Channel>
                        {arguments}
                    </u:{action}>
                </s:Body>
            </s:Envelope>
            """;

        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://{host}:9197/upnp/control/RenderingControl1");

        request.Headers.TryAddWithoutValidation("SOAPACTION", $"\"{service}#{action}\"");
        request.Content = new StringContent(body, Encoding.UTF8, "text/xml");

        using var response = await _httpClient.SendAsync(request);
        response.EnsureSuccessStatusCode();

        string xml = await response.Content.ReadAsStringAsync();

        using var reader = XmlReader.Create(
            new StringReader(xml),
            new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 65536
            });

        return XDocument.Load(reader);
    }

    public async Task<int> GetVolumeAsync()
    {
        string host = await ResolveTvHostAsync();
        return await GetVolumeAsync(host);
    }

    private async Task<int> GetVolumeAsync(string host)
    {
        var response = await SendVolumeRequestAsync(host, "GetVolume");
        string? value = response.Descendants().FirstOrDefault(e => e.Name.LocalName == "CurrentVolume")?.Value;

        if (!int.TryParse(value, out int volume) ||volume < 0 || volume > 100) { throw new InvalidOperationException("Invalid TV volume response."); }

        return volume;
    }

    private async Task SetVolumeAsync(string host, int volume)
    {
        if (volume < 0 || volume > 100) throw new ArgumentOutOfRangeException(nameof(volume));

        await SendVolumeRequestAsync(host, "SetVolume",  $"<DesiredVolume>{volume}</DesiredVolume>");
    }

    public async Task<(int Volume, bool Cancelled)> ChangeVolumeAsync(int value, bool relative, Func<int, int, bool> confirm)
    {
        if (relative && value != -1 && value != 1) throw new ArgumentOutOfRangeException(nameof(value));
        if (!relative && (value < 0 || value > 100)) throw new ArgumentOutOfRangeException(nameof(value));

        await _volumeGate.WaitAsync();

        try
        {
            string host = await ResolveTvHostAsync();
            int current = await GetVolumeAsync(host);
            int desired = relative ? Math.Clamp(current + value, 0, 100) : value;

            if (desired == current) return (current, false);

            if (!relative && desired > SafeVolumeLimit && desired > current)
            {
                bool approved = confirm(current, desired);

                if (!await DeviceDiscoveryService.VerifyTvAsync(host)) { throw new InvalidOperationException("TV connection lost. Refresh and try again."); }

                current = await GetVolumeAsync(host);

                if (!approved)  return (current, true);
                if (desired == current) return (current, false);
            }

            await SetVolumeAsync(host, desired);

            return (await GetVolumeAsync(host), false);
        }
        finally { _volumeGate.Release(); }
    }
}