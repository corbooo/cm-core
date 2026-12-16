using System.IO;

namespace CMCore;

internal static class AppPaths
{
    public static string DataDirectory { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CMCore");
    public static string SettingsFile => Path.Combine(DataDirectory, "appsettings.json");
    public static string TvTokenFile => Path.Combine(DataDirectory, "tv-token.dat");

    public static void EnsureDataDirectory() { Directory.CreateDirectory(DataDirectory); }
}