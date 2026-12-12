using System.Diagnostics;
using System.Text;

using CMCore.Models;

namespace CMCore.Services;

public class SshService
{
    public async Task<string> ExecuteAsync(string command, string? standardInput = null)
    {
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

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();

        if (standardInput != null)
        {
            await process.StandardInput.WriteAsync(standardInput);
            process.StandardInput.Close();
        }

        await process.WaitForExitAsync();

        string output = await outputTask;
        string error = await errorTask;

        if (process.ExitCode != 0) throw new Exception(error.Trim());

        return output.Trim();
    }
}