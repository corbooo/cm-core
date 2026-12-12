using System.Diagnostics;
using System.IO;

namespace CMCore.Services;

public class RemoteDesktopService
{
    private readonly SshService _sshService = new();

    private const string Schema = "org.gnome.desktop.remote-desktop.rdp";

    public async Task ConnectAsync(bool extend)
    {
        string launcherPath = Path.Combine(AppContext.BaseDirectory, "RemoteDesktop", "Connect.cmd");

        if (!File.Exists(launcherPath)) throw new FileNotFoundException("Remote Desktop launcher not found.", launcherPath);

        string mode = extend ? "extend" : "mirror-primary";

        string currentMode = await _sshService.ExecuteAsync($"gsettings get {Schema} screen-share-mode");

        if (currentMode.Trim('\'') != mode)
        {
            await _sshService.ExecuteAsync($"gsettings set {Schema} screen-share-mode {mode}");
            await _sshService.ExecuteAsync("systemctl --user restart gnome-remote-desktop");
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = launcherPath,
            WorkingDirectory = Path.GetDirectoryName(launcherPath),
            UseShellExecute = true
        })?.Dispose();
    }
}