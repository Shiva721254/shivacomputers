using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Security;

namespace ShivaRescue.Adapters.Linux;

/// <summary>Linux storage adapter: lsblk for the inventory, smartctl for health. All calls go through the executor.</summary>
public sealed class LinuxStorageDiagnostics(ICommandExecutor executor, SerialHasher hasher) : IStorageDiagnostics
{
    private static readonly TimeSpan PerDiskTimeout = TimeSpan.FromSeconds(45);

    public async Task<CapabilityResult<IReadOnlyList<StorageDevice>>> GetInventoryAsync(CancellationToken cancellationToken)
    {
        var request = new CommandRequest("storage.inventory", "lsblk",
        [
            CommandArgument.Flag("--json"),
            CommandArgument.Flag("--bytes"),
            CommandArgument.Flag("--tree"),
            CommandArgument.Flag("--output"),
            CommandArgument.Literal(string.Join(',', LsblkParser.Columns)),
        ]);

        var result = await executor.ExecuteAsync(request, cancellationToken);
        if (Unusable(result) is { } failure)
        {
            return new CapabilityResult<IReadOnlyList<StorageDevice>>(failure.Status, null, failure.Reason);
        }

        if (result.ExitCode != 0)
        {
            return Capability.Unavailable<IReadOnlyList<StorageDevice>>($"lsblk failed (exit {result.ExitCode}).");
        }

        return Capability.Ok(LsblkParser.Parse(result.StandardOutput, hasher));
    }

    public async Task<StorageHealthReport> GetHealthAsync(IReadOnlyList<StorageDevice> devices, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(devices);
        var results = new List<DeviceHealth>();

        foreach (var device in devices)
        {
            var request = new CommandRequest("storage.health." + device.Name, "smartctl",
                [CommandArgument.Flag("--json=c"), CommandArgument.Flag("--all"), CommandArgument.Device(device.Path)])
            {
                Target = device.Path,
                Timeout = PerDiskTimeout,
            };

            var result = await executor.ExecuteAsync(request, cancellationToken);
            if (result.Outcome == CommandOutcome.TimedOut)
            {
                results.Add(new DeviceHealth(device, CapabilityStatus.Unavailable, null,
                    "smartctl did not answer in time; the drive may be failing. Image it before further tests."));
                continue;
            }

            if (Unusable(result) is { } failure)
            {
                results.Add(new DeviceHealth(device, failure.Status, null, failure.Reason));
                continue;
            }

            var (metrics, error) = SmartctlParser.Parse(result.StandardOutput, result.ExitCode);
            results.Add(metrics is null
                ? new DeviceHealth(device, CapabilityStatus.Unavailable, null, error)
                : new DeviceHealth(device, CapabilityStatus.Supported, metrics, null));
        }

        return new StorageHealthReport(CapabilityStatus.Supported, results, null);
    }

    private static (CapabilityStatus Status, string Reason)? Unusable(CommandResult result) => result.Outcome switch
    {
        CommandOutcome.Completed => null,
        CommandOutcome.Denied => (CapabilityStatus.Denied, result.Message ?? "Denied."),
        CommandOutcome.Unsupported => (CapabilityStatus.Unsupported, result.Message ?? "Unsupported."),
        CommandOutcome.Cancelled => throw new OperationCanceledException(),
        _ => (CapabilityStatus.Unavailable, result.Message ?? result.Outcome.ToString()),
    };
}
