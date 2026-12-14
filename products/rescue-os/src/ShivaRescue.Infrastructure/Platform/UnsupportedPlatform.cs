using ShivaRescue.Application.Abstractions;

namespace ShivaRescue.Infrastructure.Platform;

/// <summary>
/// Adapters for a host that has no implementation yet (Windows and WinPE in this release).
/// Every call returns an explicit Unsupported result; nothing falls back to another method.
/// </summary>
public sealed class UnsupportedPlatform(string hostName) :
    IHardwareInventory, IFirmwareSecurity, IPowerDiagnostics, IStorageDiagnostics, ILicensingDiagnostics, INetworkDiagnostics
{
    private string Reason => $"Not implemented for {hostName} in this release.";

    public Task<CapabilityResult<HardwareInventory>> GetInventoryAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Capability.Unsupported<HardwareInventory>(Reason));

    public Task<CapabilityResult<FirmwareSecurityInfo>> GetSecurityAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Capability.Unsupported<FirmwareSecurityInfo>(Reason));

    public Task<CapabilityResult<IReadOnlyList<BatteryInfo>>> GetBatteriesAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Capability.Unsupported<IReadOnlyList<BatteryInfo>>(Reason));

    Task<CapabilityResult<IReadOnlyList<StorageDevice>>> IStorageDiagnostics.GetInventoryAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Capability.Unsupported<IReadOnlyList<StorageDevice>>(Reason));

    public Task<StorageHealthReport> GetHealthAsync(IReadOnlyList<StorageDevice> devices, CancellationToken cancellationToken) =>
        Task.FromResult(new StorageHealthReport(CapabilityStatus.Unsupported, [], Reason));

    public Task<CapabilityResult<OemKeyInfo>> GetOemKeyAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Capability.Unsupported<OemKeyInfo>(Reason));

    public Task<CapabilityResult<NetworkReport>> GetNetworkAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Capability.Unsupported<NetworkReport>(Reason));

    public static PlatformServices Create(IEnvironmentService environment, string hostName)
    {
        var adapter = new UnsupportedPlatform(hostName);
        return new PlatformServices(environment, adapter, adapter, adapter, adapter, adapter, adapter);
    }
}
