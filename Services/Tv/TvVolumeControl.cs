using System.IO;
using System.Net.Http;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace CMCore.Services;

internal sealed class TvVolumeControl
{
    private readonly DeviceDiscoveryService _discovery;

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

    public TvVolumeControl(DeviceDiscoveryService discovery) { _discovery = discovery; }

    private async Task<XDocument> SendVolumeRequestAsync(string host, string action, string arguments = "")
    {
        HomeNetwork.RequireConnection();
        if (!HomeNetwork.ContainsAddress(host)) throw new InvalidOperationException("Invalid TV address.");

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
        string host = await _discovery.ResolveTvHostAsync();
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
            string host = await _discovery.ResolveTvHostAsync();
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
