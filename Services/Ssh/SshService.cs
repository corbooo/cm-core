using System.Diagnostics;
using System.Text;

namespace CMCore.Services;

public class SshService
{
    public async Task<string> ExecuteAsync(string command, string? standardInput = null, TimeSpan? commandTimeout = null, CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(commandTimeout ?? TimeSpan.FromSeconds(15));
        timeout.Token.ThrowIfCancellationRequested();

        var startInfo = SshProcessFactory.Create();

        startInfo.RedirectStandardInput = standardInput != null;
        startInfo.RedirectStandardOutput = true;
        startInfo.StandardOutputEncoding = Encoding.UTF8;
        startInfo.StandardErrorEncoding = Encoding.UTF8;

        if (standardInput != null) { startInfo.StandardInputEncoding = new UTF8Encoding(false); }

        SshProcessFactory.AddOption(startInfo, "ClearAllForwardings=yes");

        startInfo.ArgumentList.Add(SshProcessFactory.GetHost());
        startInfo.ArgumentList.Add(command);

        using var process = Process.Start(startInfo) ?? throw new Exception("Failed to start SSH.");
        using var registration = timeout.Token.Register(() => ProcessCleanup.RequestStop(process));

        var outputTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
        var errorTask = process.StandardError.ReadToEndAsync(timeout.Token);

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
        finally
        {
            timeout.Cancel();

            await ProcessCleanup.StopAsync(process).ConfigureAwait(false);

            try { await Task.WhenAll(outputTask, errorTask).WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false); }
            catch (Exception) { /* Do not replace the original command error with a secondary stream cleanup error. */ }
        }
    }
}
