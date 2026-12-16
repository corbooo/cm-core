using System.Diagnostics;

namespace CMCore.Services;

internal static class SshTerminalService
{
    public static void Open()
    {
        var startInfo = SshProcessFactory.Create(interactive: true);

        SshProcessFactory.AddOption(startInfo, "ClearAllForwardings=yes");

        startInfo.ArgumentList.Add(SshProcessFactory.GetHost());

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Unable to launch SSH terminal.");
    }
}