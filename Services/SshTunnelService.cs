using System.Diagnostics;
using System.Net.NetworkInformation;

namespace CMCore.Services;

public class SshTunnelService
{
    private const int LocalPort = 13389;

    public async Task<Process> StartAsync()
    {
        if (IsPortInUse()) throw new Exception("Port 13389 is already in use.");

        var startInfo = SshProcessFactory.Create();

        startInfo.ArgumentList.Add("-N");

        SshProcessFactory.AddOption(startInfo, "ExitOnForwardFailure=yes");
        SshProcessFactory.AddOption(startInfo, "ServerAliveInterval=5");
        SshProcessFactory.AddOption(startInfo, "ServerAliveCountMax=3");
        SshProcessFactory.AddOption(startInfo, "GatewayPorts=no");

        startInfo.ArgumentList.Add("-L");
        startInfo.ArgumentList.Add($"127.0.0.1:{LocalPort}:127.0.0.1:3389");

        startInfo.ArgumentList.Add(SshProcessFactory.GetHost());

        var process = Process.Start(startInfo) ?? throw new Exception("Failed to start SSH tunnel.");
        var errorTask = process.StandardError.ReadToEndAsync();

        try
        {
            for (int i = 0; i < 100; i++)
            {
                if (process.HasExited) throw new Exception(await errorTask);
                if (IsPortInUse()) return process;

                await Task.Delay(100);
            }

            throw new TimeoutException("SSH tunnel timed out.");
        }
        catch
        {
            try {  await ProcessCleanup.StopAsync(process); }
            finally { process.Dispose(); }
            throw;
        }
    }

    private bool IsPortInUse() { return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(endpoint => endpoint.Port == LocalPort);  }

    public async Task StopAsync(Process process) { if (!await ProcessCleanup.StopAsync(process)) { throw new InvalidOperationException("Unable to stop the SSH tunnel."); } }
}