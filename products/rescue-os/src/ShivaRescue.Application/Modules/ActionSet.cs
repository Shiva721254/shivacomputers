using ShivaRescue.Application.Modules.Diagnostics;
using ShivaRescue.Application.Modules.Repair;
using ShivaRescue.Application.Workflows;

namespace ShivaRescue.Application.Modules;

/// <summary>All actions implemented in this build. Hosts register exactly this set.</summary>
public static class ActionSet
{
    public static ActionRegistry CreateRegistry() => new(
    [
        new DetectEnvironmentAction(),
        new CollectHardwareInventoryAction(),
        new CheckFirmwareSecurityAction(),
        new CheckBatteryHealthAction(),
        new CollectStorageInventoryAction(),
        new CheckBitLockerStatusAction(),
        new CheckDiskHealthAction(),
        new DetectOemLicenseAction(),
        new CheckNetworkConnectivityAction(),
        new GenerateDiagnosticReportAction(),
        new RequestRepairApprovalAction(),
    ]);
}
