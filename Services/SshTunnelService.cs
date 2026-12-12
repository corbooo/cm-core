using System.Diagnostics;
using System.Net.NetworkInformation;

using CMCore.Models;

namespace CMCore.Services;

public class SshTunnelService
{
    private const int LocalPort = 13389;

    public async Task<Process> StartAsync()
    {
        if (IsPortInUse()) throw new Exception("Port 13389 is already in use.");

        var startInfo = new ProcessStartInfo
        {
            FileName = "ssh.exe",
            Arguments = "-N -T -o BatchMode=yes " +
                        "-o ExitOnForwardFailure=yes " +
                        "-o ConnectTimeout=5 " +
                        "-o ServerAliveInterval=5 " +
                        "-o ServerAliveCountMax=3 " +
                        $"-L 127.0.0.1:13389:127.0.0.1:3389 {AppSettings.Current.SshHost}",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true
        };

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
            await StopAsync(process);
            process.Dispose();
            throw;
        }
    }

    private bool IsPortInUse() { return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(endpoint => endpoint.Port == LocalPort);  }

    public async Task StopAsync(Process process)
    {
        if (!process.HasExited)
        {
            try
            {
                process.Kill();
            }
            catch (InvalidOperationException) when (process.HasExited)
            {
                // SSH already exited.
            }
        }

        await process.WaitForExitAsync();
    }
}