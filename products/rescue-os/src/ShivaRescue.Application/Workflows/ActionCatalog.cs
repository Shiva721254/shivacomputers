using ShivaRescue.Domain;

namespace ShivaRescue.Application.Workflows;

/// <summary>Product-wide description of one action ID, whether or not this build implements it.</summary>
public sealed record ActionDescriptor(string Id, SafetyClass SafetyClass, string PlannedRelease, string Description);

/// <summary>
/// The controlled vocabulary of workflow actions. Workflows may only use IDs listed here.
/// An ID can be known (so workflows can be written and reviewed) before it is implemented;
/// the validator then reports it as not available in this build instead of running anything.
/// </summary>
public static class ActionCatalog
{
    public static readonly IReadOnlyList<ActionDescriptor> All =
    [
        new("DetectEnvironment", SafetyClass.Read, "R0", "Identify the host: Linux rescue, Windows, WinPE."),
        new("CollectHardwareInventory", SafetyClass.Read, "R0", "System, processor, memory and graphics."),
        new("CheckFirmwareSecurity", SafetyClass.Read, "R0", "Boot mode, Secure Boot and TPM."),
        new("CheckBatteryHealth", SafetyClass.Read, "R0", "Battery wear against design capacity."),
        new("CollectStorageInventory", SafetyClass.Read, "R0", "Disks, partitions, write protection."),
        new("CheckBitLockerStatus", SafetyClass.Read, "R0", "Detect BitLocker-protected volumes."),
        new("CheckDiskHealth", SafetyClass.Read, "R0", "SMART / NVMe health of customer disks."),
        new("DetectOemLicense", SafetyClass.Read, "R0", "OEM key presence in firmware (masked)."),
        new("GenerateDiagnosticReport", SafetyClass.Read, "R0", "Assemble findings and remediation into a report."),
        new("RequestRepairApproval", SafetyClass.Read, "R0", "Gate: all later changing steps must be approved."),
        new("CheckNetworkConnectivity", SafetyClass.Read, "R1", "Link, DHCP, DNS and internet reachability."),
        new("DetectWindowsInstallation", SafetyClass.Read, "R1", "Find Windows installations, edition and build."),
        new("CheckBootConfiguration", SafetyClass.Read, "R2", "Inspect the Windows boot configuration (BCD)."),
        new("GenerateRepairReport", SafetyClass.Read, "R1", "Customer PDF report in Dutch or English."),
        new("CreateDiskImage", SafetyClass.CopyOut, "R2", "Image a disk to encrypted technician storage."),
        new("CreateRecoveryBackup", SafetyClass.CopyOut, "R2", "Copy customer files to encrypted storage."),
        new("RepairBootConfiguration", SafetyClass.Write, "R2", "Rebuild boot files with supported Windows tools."),
        new("RepairSystemFiles", SafetyClass.Write, "R2", "Offline DISM and SFC servicing."),
        new("InstallWindows", SafetyClass.Destructive, "R2", "Clean Windows installation from genuine media."),
        new("SecureErase", SafetyClass.Destructive, "R2", "Sanitise a disk and verify the result."),
    ];

    private static readonly Dictionary<string, ActionDescriptor> ById = All.ToDictionary(a => a.Id, StringComparer.Ordinal);

    public static ActionDescriptor? Find(string id) => ById.GetValueOrDefault(id);
}
