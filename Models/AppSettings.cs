using System.IO;
using System.Text.Json;

namespace CMCore.Models;

public class AppSettings
{
    public int RefreshSeconds { get; set; } = 5;

    public string SshHost { get; set; } = "";
    public string MacAddress { get; set; } = "";
    public string BroadcastAddress { get; set; } = "";
    public string TvHost { get; set; } = "";
    public string TvMacAddress { get; set; } = "";
    public string TvCertificateSha256 { get; set; } = "";

    public static AppSettings Current { get; } = Load();

    private static AppSettings Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");

        string json = File.ReadAllText(path);

        return JsonSerializer.Deserialize<AppSettings>(json) ?? throw new Exception("Invalid application settings.");
    }
}