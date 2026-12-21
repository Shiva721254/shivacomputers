using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Rules;
using ShivaRescue.Application.Workflows;
using ShivaRescue.Domain;

namespace ShivaRescue.Application.Modules.Diagnostics;

/// <summary>Base for read-only actions: converts a capability result into a standard operation result.</summary>
public abstract class ReadOnlyAction : IWorkflowAction
{
    public abstract string Id { get; }

    public virtual TimeSpan DefaultTimeout => TimeSpan.FromSeconds(30);

    public abstract Task<OperationResult> ExecuteAsync(WorkflowContext context, CancellationToken cancellationToken);

    protected OperationResult FromCapability<T>(CapabilityResult<T> capability, Func<T, IReadOnlyList<Finding>> assess)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(assess);
        return capability.Status switch
        {
            CapabilityStatus.Supported when capability.Value is not null => OperationResult.Success(Id, assess(capability.Value)),
            CapabilityStatus.Unsupported => OperationResult.Of(Id, OperationOutcome.Unsupported, capability.Reason ?? "Not supported on this host."),
            CapabilityStatus.Denied => OperationResult.Of(Id, OperationOutcome.Denied, capability.Reason ?? "Denied by policy."),
            _ => OperationResult.Of(Id, OperationOutcome.Unavailable, capability.Reason ?? "Not available right now."),
        };
    }
}

public sealed class DetectEnvironmentAction : ReadOnlyAction
{
    public override string Id => "DetectEnvironment";

    public override TimeSpan DefaultTimeout => TimeSpan.FromSeconds(5);

    public override Task<OperationResult> ExecuteAsync(WorkflowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var host = context.Platform.Environment.Detect();
        context.Host = host;
        var summary = host.Description + (host.IsPrivileged ? " · administrator rights" : " · no administrator rights");
        var status = host.Platform == HostPlatform.Unknown ? FindingStatus.Error : FindingStatus.Info;
        var finding = new Finding("environment.host", status, summary)
        {
            Evidence = new Dictionary<string, string> { ["platform"] = host.Platform.ToString(), ["privileged"] = host.IsPrivileged ? "true" : "false" },
            CollectedAt = context.Time.GetUtcNow(),
        };
        return Task.FromResult(OperationResult.Success(Id, [finding]));
    }
}

public sealed class CollectHardwareInventoryAction : ReadOnlyAction
{
    public override string Id => "CollectHardwareInventory";

    public override async Task<OperationResult> ExecuteAsync(WorkflowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var result = await context.Platform.Hardware.GetInventoryAsync(cancellationToken);
        return FromCapability(result, inv => HardwareRules.Assess(inv, context.Time.GetUtcNow()));
    }
}

public sealed class CheckFirmwareSecurityAction : ReadOnlyAction
{
    public override string Id => "CheckFirmwareSecurity";

    public override async Task<OperationResult> ExecuteAsync(WorkflowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var result = await context.Platform.Firmware.GetSecurityAsync(cancellationToken);
        return FromCapability(result, info => FirmwareRules.Assess(info, context.Time.GetUtcNow()));
    }
}

public sealed class CheckBatteryHealthAction : ReadOnlyAction
{
    public override string Id => "CheckBatteryHealth";

    public override async Task<OperationResult> ExecuteAsync(WorkflowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var result = await context.Platform.Power.GetBatteriesAsync(cancellationToken);
        return FromCapability(result, list => BatteryRules.Assess(list, context.Time.GetUtcNow()));
    }
}

public sealed class CollectStorageInventoryAction : ReadOnlyAction
{
    public override string Id => "CollectStorageInventory";

    public override async Task<OperationResult> ExecuteAsync(WorkflowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var result = await context.GetStorageInventoryAsync(cancellationToken);
        return FromCapability(result, devices => StorageRules.AssessInventory(devices, context.Time.GetUtcNow()));
    }
}

public sealed class CheckBitLockerStatusAction : ReadOnlyAction
{
    public override string Id => "CheckBitLockerStatus";

    public override async Task<OperationResult> ExecuteAsync(WorkflowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var result = await context.GetStorageInventoryAsync(cancellationToken);
        return FromCapability(result, devices => StorageRules.AssessEncryption(devices, context.Time.GetUtcNow()));
    }
}

public sealed class CheckDiskHealthAction : ReadOnlyAction
{
    public override string Id => "CheckDiskHealth";

    public override TimeSpan DefaultTimeout => TimeSpan.FromMinutes(4);

    public override async Task<OperationResult> ExecuteAsync(WorkflowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var inventory = await context.GetStorageInventoryAsync(cancellationToken);
        if (!inventory.IsSupported)
        {
            return FromCapability(inventory, _ => []);
        }

        var customerDisks = StorageRules.CustomerDisks(inventory.Value!).ToList();
        var report = await context.Platform.Storage.GetHealthAsync(customerDisks, cancellationToken);
        return report.Status switch
        {
            CapabilityStatus.Supported => OperationResult.Success(Id, StorageRules.AssessHealth(report, context.Time.GetUtcNow())),
            _ => FromCapability(new CapabilityResult<StorageHealthReport>(report.Status, null, report.Reason), _ => []),
        };
    }
}

public sealed class DetectOemLicenseAction : ReadOnlyAction
{
    public override string Id => "DetectOemLicense";

    public override TimeSpan DefaultTimeout => TimeSpan.FromSeconds(10);

    public override async Task<OperationResult> ExecuteAsync(WorkflowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var result = await context.Platform.Licensing.GetOemKeyAsync(cancellationToken);
        return FromCapability(result, info => [LicensingRules.Assess(info, context.Time.GetUtcNow())]);
    }
}

/// <summary>Marks the point where the report is assembled; the host writes it from the run result.</summary>
public sealed class GenerateDiagnosticReportAction : ReadOnlyAction
{
    public override string Id => "GenerateDiagnosticReport";

    public override TimeSpan DefaultTimeout => TimeSpan.FromSeconds(10);

    public override Task<OperationResult> ExecuteAsync(WorkflowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Task.FromResult(OperationResult.Success(Id, [], Reporting.RemediationAdvisor.From(context.Findings)));
    }
}

/// <summary>Wired and wireless adapters, link, DHCP address, DNS and internet (FR-09). Reads no customer data.</summary>
public sealed class CheckNetworkConnectivityAction : ReadOnlyAction
{
    public override string Id => "CheckNetworkConnectivity";

    /// <summary>Two outbound steps of at most 4 s each, plus sysfs reads.</summary>
    public override TimeSpan DefaultTimeout => TimeSpan.FromSeconds(15);

    public override async Task<OperationResult> ExecuteAsync(WorkflowContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var result = await context.Platform.Network.GetNetworkAsync(cancellationToken);
        return FromCapability(result, report => NetworkRules.Assess(report, context.Time.GetUtcNow()));
    }
}
