using System.ComponentModel;
using System.Diagnostics;

namespace CMCore.Services;

internal static class ProcessCleanup
{
    public static void RequestStop(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { /* Process is no longer available. */ }
        catch (Exception ex) when (ex is Win32Exception or AggregateException) { Trace.TraceWarning($"Process termination failed: {ex.Message}"); }
    }

    public static async Task<bool> StopAsync(Process process)
    {
        RequestStop(process);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));

        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is OperationCanceledException or Win32Exception or InvalidOperationException)
        {
            Trace.TraceWarning($"Process cleanup failed: {ex.Message}");

            return false;
        }
    }
}