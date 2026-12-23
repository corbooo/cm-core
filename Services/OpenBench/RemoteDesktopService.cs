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

    public async Task ConnectAsync(bool extend, Func<string?> requestPassword)
    {
        string rdpPath = Path.Combine(AppContext.BaseDirectory, "RemoteDesktop", "OpenBench.rdp");

        if (!File.Exists(rdpPath)) throw new FileNotFoundException("RDP configuration not found. Copy RemoteDesktop/OpenBench.example.rdp to RemoteDesktop/OpenBench.rdp in the project and rebuild.", rdpPath);

        await UnlockKeyringAsync(requestPassword);

        string mode = extend ? "extend" : "mirror-primary";
        string currentMode = await _sshService.ExecuteAsync($"gsettings get {Schema} screen-share-mode", commandTimeout: TimeSpan.FromSeconds(15));

        if (currentMode.Trim('\'') != mode)
        {
            await _sshService.ExecuteAsync($"gsettings set {Schema} screen-share-mode {mode}", commandTimeout: TimeSpan.FromSeconds(15));
            await _sshService.ExecuteAsync("systemctl --user restart gnome-remote-desktop", commandTimeout: TimeSpan.FromSeconds(15));
        }

        using var tunnel = await _tunnelService.StartAsync();

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "mstsc.exe"),
                WorkingDirectory = Environment.SystemDirectory,
                UseShellExecute = false
            };

            startInfo.ArgumentList.Add(rdpPath);

            using var desktop = Process.Start(startInfo) ?? throw new Exception("Failed to launch Remote Desktop.");
            _desktopProcess = desktop;

            try
            {
                SessionChanged?.Invoke(true);

                Task desktopExitTask = desktop.WaitForExitAsync();
                Task tunnelExitTask = tunnel.WaitForExitAsync();

                Task completedTask = await Task.WhenAny(desktopExitTask, tunnelExitTask);

                if (completedTask == tunnelExitTask && !desktop.HasExited)
                {
                    if (!await ProcessCleanup.StopAsync(desktop)) { throw new InvalidOperationException( "SSH tunnel disconnected. Close Remote Desktop manually."); }

                    throw new InvalidOperationException("Remote Desktop connection lost: SSH tunnel disconnected.");
                }

                await desktopExitTask;
            }
            finally
            {
                _desktopProcess = null;
                SessionChanged?.Invoke(false);
            }
        }
        finally {  await _tunnelService.StopAsync(tunnel); }
    }

    private async Task UnlockKeyringAsync(Func<string?> requestPassword)
    {
        string status = await _sshService.ExecuteAsync(
            "busctl --user get-property " +
            "org.freedesktop.secrets " +
            "/org/freedesktop/secrets/collection/login " +
            "org.freedesktop.Secret.Collection Locked",
            commandTimeout: TimeSpan.FromSeconds(15)
        );

        if (status == "b false") return;
        if (status != "b true") throw new Exception("Unknown keyring status.");

        string? password = requestPassword();
        if (password == null) throw new OperationCanceledException();

        await _sshService.ExecuteAsync("python3 ~/.local/bin/cm-core-unlock.py --stdin", password, commandTimeout: TimeSpan.FromSeconds(15));
    }

    public bool Disconnect()
    {
        if (_desktopProcess == null || _desktopProcess.HasExited) return false;
        return _desktopProcess.CloseMainWindow();
    }
}