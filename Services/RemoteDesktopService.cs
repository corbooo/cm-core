using System.Diagnostics;
using System.IO;

namespace CMCore.Services;

public class RemoteDesktopService
{
    private readonly SshService _sshService = new();
    private readonly SshTunnelService _tunnelService = new();
    private Process? _desktopProcess;

    public event Action<bool>? SessionChanged;

    private const string Schema = "org.gnome.desktop.remote-desktop.rdp";

    public async Task ConnectAsync(bool extend)
    {
        string rdpPath = Path.Combine(AppContext.BaseDirectory, "RemoteDesktop", "OpenBench.rdp");

        if (!File.Exists(rdpPath)) throw new FileNotFoundException("RDP configuation not found.", rdpPath);

        string mode = extend ? "extend" : "mirror-primary";

        string currentMode = await _sshService.ExecuteAsync($"gsettings get {Schema} screen-share-mode");

        if (currentMode.Trim('\'') != mode)
        {
            await _sshService.ExecuteAsync($"gsettings set {Schema} screen-share-mode {mode}");
            await _sshService.ExecuteAsync("systemctl --user restart gnome-remote-desktop");
        }

        await UnlockKeyringAsync();

        using var tunnel = await _tunnelService.StartAsync();

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "mstsc.exe",
                UseShellExecute = false,
            };

            startInfo.ArgumentList.Add(rdpPath);

            using var desktop = Process.Start(startInfo) ?? throw new Exception("Failed to launch Remote Desktop.");

            _desktopProcess = desktop;

            try
            {
                SessionChanged?.Invoke(true);

                await desktop.WaitForExitAsync();
            }
            finally{
                _desktopProcess = null;

                SessionChanged?.Invoke(false);
            }
        }
        finally
        {
            await _tunnelService.StopAsync(tunnel);
        }
    }

    private async Task UnlockKeyringAsync()
    {
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c ssh -tt -o BatchMode=yes openbench " +
                        "\"python3 ~/.local/bin/cm-core-unlock.py\"",
            UseShellExecute = true
        }) ?? throw new Exception("Failed to open keyring prompt.");

        await process.WaitForExitAsync();

        if (process.ExitCode != 0) throw new Exception("Keyring unlock failed.");
    }

    public bool Disconnect()
    {
        if (_desktopProcess == null || _desktopProcess.HasExited) return false;

        return _desktopProcess.CloseMainWindow();
    }
}