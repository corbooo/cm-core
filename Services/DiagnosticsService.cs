namespace CMCore.Services;

public record DiagnosticResult(
    string Name,
    string Status,
    string Details);

public class DiagnosticsService
{
    private readonly SshService _sshService;
    private readonly SamsungTvService _tvService;
    private readonly DeskflowService _deskflowService;

    public DiagnosticsService(SshService sshService, SamsungTvService tvService)
    {
        _sshService = sshService;
        _tvService = tvService;
        _deskflowService = new DeskflowService(sshService);
    }

    public async Task<IReadOnlyList<DiagnosticResult>> RunAsync()
    {
        var results = new List<DiagnosticResult>();

        async Task<bool> AddCheckAsync(string name, Func<Task<string>> check, string successStatus = "OK")
        {
            try
            {
                string details = await check();

                results.Add(new DiagnosticResult(name, successStatus, details));

                return true;
            }
            catch (Exception ex)
            {
                results.Add(new DiagnosticResult(name, "FAILED", ex.Message));

                return false;
            }
        }

        // Home network
        bool homeNetwork = await AddCheckAsync(
            "Home network",
            () =>
            {
                DeviceDiscoveryService.RequireHomeNetwork();

                return Task.FromResult("Configured network detected.");
            });

        // Local Deskflow installation
        await AddCheckAsync(
            "Deskflow - Windows",
            () => Task.FromResult(
                DeskflowService.GetLocalDiagnosticStatus()),
            "INFO");

        // Saved TV authorization
        await AddCheckAsync(
            "TV token",
            async () =>
            {
                string? token = await TvTokenStore.LoadAsync();

                if (string.IsNullOrWhiteSpace(token)) { throw new InvalidOperationException("No saved token. Pair the TV first."); }

                return "Saved authorization token is readable.";
            });

        // Avoid remote checks on an incorrect network.
        if (!homeNetwork)
        {
            foreach (string name in new[]
            {
                "OpenBench SSH",
                "Deskflow - Ubuntu",
                "Samsung TV"
            })
            {
                results.Add(new DiagnosticResult(name, "SKIPPED", "Connect to the configured home network."));
            }

            return results;
        }

        // OpenBench authentication
        bool sshAvailable = await AddCheckAsync(
            "OpenBench SSH",
            async () =>
            {
                DeviceDiscoveryService.RequireHomeNetwork();

                await _sshService.ExecuteAsync("true", commandTimeout: TimeSpan.FromSeconds(10));

                return "SSH connection and authentication successful.";
            });

        // Ubuntu Deskflow client
        if (sshAvailable)
        {
            await AddCheckAsync(
                "Deskflow - Ubuntu",
                async () =>
                {
                    DeviceDiscoveryService.RequireHomeNetwork();

                    return await _deskflowService.GetClientDiagnosticStatusAsync();
                },
                "INFO");
        }
        else
        {
            results.Add(new DiagnosticResult(
                "Deskflow - Ubuntu",
                "SKIPPED",
                "OpenBench SSH is unavailable."));
        }

        // Samsung TV discovery and certificate
        await AddCheckAsync(
            "Samsung TV",
            async () =>
            {
                DeviceDiscoveryService.RequireHomeNetwork();

                if (!await _tvService.IsReachableAsync()) { throw new InvalidOperationException("TV unavailable or certificate not verified."); }

                return "TV discovered and certificate verified.";
            });

        return results;
    }
}