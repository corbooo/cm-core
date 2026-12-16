using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;

namespace CMCore.Services;

public class DeskflowService
{
    private const string ServerPath = @"C:\Program Files\Deskflow\deskflow-core.exe";
    private const int Port = 24800;
    private const string Unit = "cm-core-deskflow.service";
    private readonly SshService _sshService;
    private Process? _server;
    private bool _clientMayBeRunning;

    public DeskflowService(SshService sshService) { _sshService = sshService; }

    public bool HasSession => _server != null || _clientMayBeRunning;
    public bool LocalRunning => _server != null && !_server.HasExited;
 
    public async Task<bool> StartAsync()
    {
        if (HasSession) throw new InvalidOperationException("Stop the current CM Core Deskflow session first.");
        if (!File.Exists(ServerPath)) throw new FileNotFoundException("Deskflow executable not found.", ServerPath);
        if (IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(p => p.Port == Port)) throw new InvalidOperationException("Deskflow port is already in use. Stop the existing server first.");

        await _sshService.ExecuteAsync("if pgrep -x deskflow-core >/dev/null; then echo 'Stop the existing Ubuntu Deskflow client first.' >&2; exit 1; fi", commandTimeout: TimeSpan.FromSeconds(10));

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = ServerPath,
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("server");
            _server = Process.Start(startInfo) ?? throw new Exception("Unable to start Deskflow server.");

            _clientMayBeRunning = true;
            await _sshService.ExecuteAsync("systemd-run --user --unit=cm-core-deskflow --collect --service-type=exec /usr/bin/deskflow-core client \"${SSH_CONNECTION%% *}\"", commandTimeout: TimeSpan.FromSeconds(12));

            bool connected = false;
            for (int i = 0; i < 40; i++)
            {
                if (!LocalRunning) throw new Exception("Deskflow server exited during startup.");
                connected = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections().Any(c => c.LocalEndPoint.Port == Port && c.State == TcpState.Established);
                if (connected) break;
                await Task.Delay(250);
            }

            await _sshService.ExecuteAsync($"systemctl --user is-active --quiet {Unit}", commandTimeout: TimeSpan.FromSeconds(10));
            if (!LocalRunning) throw new Exception("Deskflow server exited during startup.");

            return connected;
        }
        catch (Exception ex)
        {
            try { await StopAsync(); }
            catch (Exception cleanup) { throw new Exception($"{ex.Message} Cleanup incomplete: {cleanup.Message}", ex); }
            throw;
        }
    }

    public async Task StopAsync()
    {
        var errors = new List<string>();

        if (_server != null)
        {
            try
            {
                if (!await ProcessCleanup.StopAsync(_server)) { throw new InvalidOperationException("Unable to stop the Deskflow server."); }

                _server.Dispose();
                _server = null;
            }
            catch (Exception ex) { errors.Add($"Windows: {ex.Message}"); }
        }

        if (_clientMayBeRunning)
        {
            try
            {
                await _sshService.ExecuteAsync($"if [ \"$(systemctl --user show -p LoadState --value {Unit})\" = not-found ]; then exit 0; fi; systemctl --user stop {Unit}", commandTimeout: TimeSpan.FromSeconds(12));
                _clientMayBeRunning = false;
            }
            catch (Exception ex) { errors.Add($"Ubuntu: {ex.Message}"); }
        }

        if (errors.Count > 0) throw new Exception(string.Join("; ", errors));
    }

    internal static string GetLocalDiagnosticStatus()
    {
        if (!File.Exists(ServerPath)) { throw new FileNotFoundException("Deskflow executable was not found."); }

        var properties = IPGlobalProperties.GetIPGlobalProperties();
        bool listening = properties.GetActiveTcpListeners().Any(p => p.Port == Port);
        bool connected = properties.GetActiveTcpConnections().Any(c => c.LocalEndPoint.Port == Port && c.State == TcpState.Established);

        if (connected)  return $"Installed. TCP connection on port {Port}.";
        if (listening) return $"Installed. Port {Port} is listening.";

        return $"Installed. Port {Port} is idle.";
    }

    internal async Task<string> GetClientDiagnosticStatusAsync()
    {
        string state = await _sshService.ExecuteAsync($"systemctl --user show -p ActiveState --value {Unit}", commandTimeout: TimeSpan.FromSeconds(10));

        return $"Ubuntu client service: {state}.";
    }
}
