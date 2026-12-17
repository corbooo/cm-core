using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

using CMCore.Models;

namespace CMCore.Services;

internal static class SshProcessFactory
{
    public static ProcessStartInfo Create(bool interactive = false)
    {
        HomeNetwork.RequireConnection();
        
        string executable = Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh.exe");

        if (!File.Exists(executable)) throw new FileNotFoundException("Windows OpenSSH client was not found.");

        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory = Environment.SystemDirectory,
            UseShellExecute = interactive,
            CreateNoWindow = !interactive,
            RedirectStandardError = !interactive
        };

        startInfo.ArgumentList.Add(interactive ? "-t" : "-T");

        AddOption(startInfo, "BatchMode=yes");
        AddOption(startInfo, "ConnectTimeout=5");
        AddOption(startInfo, "StrictHostKeyChecking=yes");
        AddOption(startInfo, "ForwardAgent=no");
        AddOption(startInfo, "ForwardX11=no");
        AddOption(startInfo, "PermitLocalCommand=no");

        return startInfo;
    }

    public static void AddOption(ProcessStartInfo startInfo, string option)
    {
        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add(option);
    }

    public static string GetHost()
    {
        string host = AppSettings.Current.SshHost;

        if (string.IsNullOrWhiteSpace(host) || !Regex.IsMatch(host, @"\A[A-Za-z0-9][A-Za-z0-9._-]*\z")) { throw new InvalidOperationException("Invalid SSH host configuration."); }

        return host;
    }
}