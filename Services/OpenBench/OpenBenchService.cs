using System.IO;
using System.Text.Json;

namespace CMCore.Services;

public record HardwareSnapshot(
    double CpuPercent, double? CpuTemp,
    double MemoryPercent, double MemoryUsedGiB, double MemoryTotalGiB,
    double StoragePercent, double StorageUsedGiB, double StorageTotalGiB,
    double? GpuPercent, double? GpuTemp);

public record MediaSnapshot(string Status, string Track);

public class OpenBenchService
{
    private static readonly Lazy<string> HardwareScript = new(LoadHardwareScript);
    private readonly SshService _sshService;

    public OpenBenchService(SshService sshService) { _sshService = sshService; }

    public async Task<HardwareSnapshot> GetHardwareAsync(bool includeGpu, CancellationToken cancellationToken = default)
    {
        string command = includeGpu ? "timeout 7s python3 - gpu" : "timeout 7s python3 - no-gpu";
        string output = await _sshService.ExecuteAsync(command, HardwareScript.Value, TimeSpan.FromSeconds(12), cancellationToken);

        return JsonSerializer.Deserialize<HardwareSnapshot>(output) ?? throw new Exception("Invalid hardware response.");
    }

    public async Task<MediaSnapshot> GetMediaAsync(string? action = null, CancellationToken cancellationToken = default)
    {
        string prefix = action switch
        {
            null => "",
            "previous" => "playerctl previous && ",
            "play-pause" => "playerctl play-pause && ",
            "next" => "playerctl next && ",
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };

        string command = "timeout 7s sh -c \"" + prefix + "playerctl status && playerctl metadata --format '{{artist}} — {{title}}'\"";
        string output = await _sshService.ExecuteAsync(command, commandTimeout: TimeSpan.FromSeconds(12), cancellationToken: cancellationToken);
        string[] lines = output.Split('\n', 2);

        return new MediaSnapshot(lines[0].Trim(), lines.Length > 1 ? lines[1].Trim() : "No track information");
    }

    private static string LoadHardwareScript()
    {
        using var stream = typeof(OpenBenchService).Assembly.GetManifestResourceStream("CMCore.OpenBench.hardware.py")
            ?? throw new InvalidOperationException("Embedded OpenBench hardware script not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
