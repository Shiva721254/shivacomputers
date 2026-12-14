namespace ShivaRescue.Application.Abstractions;

// ---------------------------------------------------------------------------------------------
// Platform contracts. The application depends on these; each host (Linux, Windows, WinPE) provides
// adapters. Adapters return normalized data; the rules that judge that data live once, in Rules/.
// ---------------------------------------------------------------------------------------------

public enum HostPlatform
{
    /// <summary>Shiva Rescue OS Linux live system booted from the rescue drive.</summary>
    LinuxRescue,

    /// <summary>Any other Linux system (development machine, CI).</summary>
    Linux,

    /// <summary>A running Windows installation.</summary>
    Windows,

    /// <summary>Windows Preinstallation Environment.</summary>
    WinPE,

    Unknown,
}

public sealed record HostEnvironment(HostPlatform Platform, string Description, bool IsPrivileged);

public interface IEnvironmentService
{
    HostEnvironment Detect();
}

// ----- Hardware ------------------------------------------------------------------------------

public sealed record SystemIdentity(
    string? Manufacturer,
    string? Model,
    string? Version,
    string? BoardVendor,
    string? BoardModel,
    string? FirmwareVendor,
    string? FirmwareVersion,
    string? FirmwareDate,
    string? SerialHash);

public sealed record ProcessorInfo(string Model, int LogicalProcessors);

public sealed record GraphicsAdapter(string Address, string VendorId, string DeviceId);

public sealed record HardwareInventory(
    SystemIdentity System,
    ProcessorInfo? Processor,
    long? MemoryTotalKiB,
    IReadOnlyList<GraphicsAdapter> Graphics);

public interface IHardwareInventory
{
    Task<CapabilityResult<HardwareInventory>> GetInventoryAsync(CancellationToken cancellationToken);
}

// ----- Firmware ------------------------------------------------------------------------------

public enum BootMode
{
    Uefi,
    Legacy,
}

/// <param name="SecureBootEnabled">Null when the firmware does not report the state.</param>
/// <param name="TpmMajorVersion">Null when no TPM is visible; 0 when present but the version is unknown.</param>
public sealed record FirmwareSecurityInfo(BootMode BootMode, bool? SecureBootEnabled, int? TpmMajorVersion);

public interface IFirmwareSecurity
{
    Task<CapabilityResult<FirmwareSecurityInfo>> GetSecurityAsync(CancellationToken cancellationToken);
}

// ----- Power ---------------------------------------------------------------------------------

/// <param name="FullCapacity">Current full-charge capacity (µWh or µAh, same unit as design).</param>
public sealed record BatteryInfo(
    string Name,
    string? Manufacturer,
    string? Model,
    string? Technology,
    int? CycleCount,
    long? FullCapacity,
    long? DesignCapacity);

public interface IPowerDiagnostics
{
    Task<CapabilityResult<IReadOnlyList<BatteryInfo>>> GetBatteriesAsync(CancellationToken cancellationToken);
}

// ----- Storage -------------------------------------------------------------------------------

public enum VolumeEncryption
{
    None,
    BitLocker,
    Luks,
}

public sealed record StoragePartition(
    string Name,
    long SizeBytes,
    string? FileSystem,
    string? Label,
    bool ReadOnly,
    VolumeEncryption Encryption);

/// <summary>
/// A physical disk with its identity. <see cref="SerialHash"/> lets approvals name the exact disk
/// without storing its serial number.
/// </summary>
public sealed record StorageDevice(
    string Name,
    string Path,
    string? Model,
    long SizeBytes,
    string? Transport,
    string? PartitionTable,
    bool Removable,
    bool ReadOnly,
    string? SerialHash,
    bool IsRescueMedium,
    IReadOnlyList<StoragePartition> Partitions);

/// <summary>Normalized drive health data. Every adapter maps its native source to this shape.</summary>
public sealed record DriveHealthMetrics
{
    public required string Protocol { get; init; }

    public required string Tool { get; init; }

    public int? ToolExitCode { get; init; }

    /// <summary>The drive's own overall verdict, if it reports one.</summary>
    public bool? OverallPassed { get; init; }

    public string? Model { get; init; }

    public string? Firmware { get; init; }

    public long? PowerOnHours { get; init; }

    public int? TemperatureC { get; init; }

    // NVMe health log
    public int? NvmeCriticalWarning { get; init; }

    public int? PercentageUsed { get; init; }

    public int? AvailableSpare { get; init; }

    public int? AvailableSpareThreshold { get; init; }

    public long? MediaErrors { get; init; }

    // ATA SMART attributes
    public long? ReallocatedSectors { get; init; }

    public long? PendingSectors { get; init; }

    public long? OfflineUncorrectable { get; init; }

    public long? ReportedUncorrectable { get; init; }
}

public sealed record DeviceHealth(StorageDevice Device, CapabilityStatus Status, DriveHealthMetrics? Metrics, string? Reason);

/// <summary>Standardized storage health report (architecture specification, section 7.1).</summary>
public sealed record StorageHealthReport(CapabilityStatus Status, IReadOnlyList<DeviceHealth> Devices, string? Reason);

public interface IStorageDiagnostics
{
    /// <summary>All disks, including the rescue medium (marked), with partitions and encryption.</summary>
    Task<CapabilityResult<IReadOnlyList<StorageDevice>>> GetInventoryAsync(CancellationToken cancellationToken);

    /// <summary>Health data for the given customer disks. Reads drive logs only; no surface scan.</summary>
    Task<StorageHealthReport> GetHealthAsync(IReadOnlyList<StorageDevice> devices, CancellationToken cancellationToken);
}

// ----- Licensing -----------------------------------------------------------------------------

/// <summary>Firmware OEM key status. Adapters must never put the full key in this object.</summary>
public sealed record OemKeyInfo(bool Present, bool Readable, string? KeySuffix, string Source);

public interface ILicensingDiagnostics
{
    Task<CapabilityResult<OemKeyInfo>> GetOemKeyAsync(CancellationToken cancellationToken);
}

// ----- Network -------------------------------------------------------------------------------

public enum NetworkKind
{
    Wired,
    Wireless,
}

/// <summary>A physical network adapter of the device. MAC addresses are deliberately not collected.</summary>
/// <param name="Name">Kernel interface name, for example <c>enp0s31f6</c> or <c>wlp2s0</c>.</param>
/// <param name="Driver">Kernel driver, for example <c>e1000e</c> or <c>iwlwifi</c>; null when unknown.</param>
/// <param name="LinkUp">The adapter reports a working link (cable plugged in, or associated with Wi-Fi).</param>
/// <param name="IPv4Addresses">Addresses assigned to the adapter, without prefix length.</param>
/// <param name="HasDefaultGateway">A default route leaves through this adapter.</param>
public sealed record NetworkAdapterInfo(string Name, NetworkKind Kind, string? Driver, bool LinkUp, IReadOnlyList<string> IPv4Addresses, bool HasDefaultGateway);

/// <summary>Result of the outbound test: name lookup (DNS) of a fixed host, then a TCP connection to port 443.</summary>
/// <param name="Attempted">False when no adapter had a usable address, so nothing was sent.</param>
public sealed record ConnectivityProbe(bool Attempted, string Target, bool DnsResolved, bool InternetReachable, string? Detail);

public sealed record NetworkReport(IReadOnlyList<NetworkAdapterInfo> Adapters, IReadOnlyList<string> DnsServers, ConnectivityProbe Probe);

public interface INetworkDiagnostics
{
    /// <summary>Adapters, link, addresses and (only when an address exists) a short DNS and internet test.</summary>
    Task<CapabilityResult<NetworkReport>> GetNetworkAsync(CancellationToken cancellationToken);
}

/// <summary>The set of platform adapters for the current host, chosen by the composition root.</summary>
public sealed record PlatformServices(
    IEnvironmentService Environment,
    IHardwareInventory Hardware,
    IFirmwareSecurity Firmware,
    IPowerDiagnostics Power,
    IStorageDiagnostics Storage,
    ILicensingDiagnostics Licensing,
    INetworkDiagnostics Network);
