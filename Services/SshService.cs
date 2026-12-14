using System.Diagnostics;
using System.Text;

using CMCore.Models;

namespace CMCore.Services;

public class SshService
{
    public async Task<string> ExecuteAsync(string command, string? standardInput = null, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (commandTimeout is not null) timeout.CancelAfter(commandTimeout.Value);
        timeout.Token.ThrowIfCancellationRequested();

        var startInfo = new ProcessStartInfo
        {
            FileName = "ssh",
            RedirectStandardInput = standardInput != null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        if (standardInput != null) { startInfo.StandardInputEncoding = new UTF8Encoding(false); }

        startInfo.ArgumentList.Add("-T");
        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add("BatchMode=yes");
        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add("ConnectTimeout=5");
        startInfo.ArgumentList.Add(AppSettings.Current.SshHost);
        startInfo.ArgumentList.Add(command);

        using var process = Process.Start(startInfo) ?? throw new Exception("Failed to start SSH.");
        using var registration = timeout.Token.Register(() =>
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        });

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();

        try
        {
            if (standardInput != null)
            {
                await process.StandardInput.WriteAsync(standardInput.AsMemory(), timeout.Token).ConfigureAwait(false);
                process.StandardInput.Close();
            }

            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            string output = await outputTask.ConfigureAwait(false);
            string error = await errorTask.ConfigureAwait(false);
            timeout.Token.ThrowIfCancellationRequested();

            if (process.ExitCode != 0) throw new Exception(string.IsNullOrWhiteSpace(error) ? $"SSH command failed ({process.ExitCode})." : error.Trim());

            return output.Trim();
        }
        catch (Exception) when (timeout.IsCancellationRequested)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException("SSH command timed out.");
        }
    }
}
