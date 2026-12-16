using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace CMCore.Models;

public class AppSettings
{
    public string SshHost { get; init; } = "";
    public string MacAddress { get; init; } = "";
    public string BroadcastAddress { get; init; } = "";
    public string TvMacAddress { get; init; } = "";
    public string TvCertificateSha256 { get; init; } = "";

    private static readonly Lazy<AppSettings> _current = new(Load);

    public static AppSettings Current => _current.Value;

    private static AppSettings Load()
    {
        AppPaths.EnsureDataDirectory();
        string path = AppPaths.SettingsFile;

        if (!File.Exists(path))
        {
            string legacyPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");

            if (File.Exists(legacyPath)) { File.Copy(legacyPath, path); }
            else
            {
                string template = JsonSerializer.Serialize(new AppSettings(), new JsonSerializerOptions { WriteIndented = true });

                File.WriteAllText(path, template);
            }
        }

        string json = File.ReadAllText(path);

        var settings = JsonSerializer.Deserialize<AppSettings>(json) ?? throw new InvalidOperationException("Invalid application settings.");
        settings.Validate();

        return settings;
    }

    private void Validate()
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(SshHost) || !Regex.IsMatch(SshHost, @"\A[A-Za-z0-9][A-Za-z0-9._-]*\z")) { errors.Add("Invalid SSH host.");  }
        if (!IsValidMac(MacAddress)) errors.Add("Invalid OpenBench MAC address.");
        if (!IsValidMac(TvMacAddress))  errors.Add("Invalid TV MAC address.");

        if (!IPAddress.TryParse(BroadcastAddress, out var broadcast) || broadcast.AddressFamily != AddressFamily.InterNetwork || broadcast.ToString() != BroadcastAddress || broadcast.GetAddressBytes()[3] != 255)
        {
            errors.Add("Invalid IPv4 /24 broadcast address.");
        }
        if (string.IsNullOrWhiteSpace(TvCertificateSha256) || TvCertificateSha256.Length != 64 || !TvCertificateSha256.All(Uri.IsHexDigit))
        {
            errors.Add("Invalid TV certificate fingerprint.");
        }

        if (errors.Count > 0) { throw new InvalidOperationException( "Invalid application settings:\n\n" + string.Join("\n", errors)); }
    }

    private static bool IsValidMac(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;

        string[] parts = value.Contains(':') ? value.Split(':') : value.Split('-');

        return parts.Length == 6 && parts.All(part => part.Length == 2 && part.All(Uri.IsHexDigit));
    }
}