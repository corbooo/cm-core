using System.Diagnostics;

namespace CMCore.Services;

public class SshService
{
    public async Task<string> ExecuteAsync(string command)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "ssh",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add("BatchMode=yes");
        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add("ConnectTimeout=5");
        startInfo.ArgumentList.Add("openbench");
        startInfo.ArgumentList.Add(command);

        using var process = Process.Start(startInfo) ?? throw new Exception("Failed to start SSH.");

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync();

        string output = await outputTask;
        string error = await errorTask;

        if (process.ExitCode != 0)
            throw new Exception(error.Trim());

        return output.Trim();
    }
}