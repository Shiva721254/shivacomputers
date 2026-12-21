using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Security;

namespace ShivaRescue.Adapters.Linux;

/// <summary>Factory for the Linux adapter set (Adapter + Factory patterns, architecture specification section 7).</summary>
public static class LinuxPlatform
{
    public static PlatformServices Create(IEnvironmentService environment, SystemRoot system, ICommandExecutor executor, SerialHasher hasher) =>
        new(
            environment,
            new LinuxHardwareInventory(system, hasher),
            new LinuxFirmwareSecurity(system),
            new LinuxPowerDiagnostics(system),
            new LinuxStorageDiagnostics(executor, hasher),
            new LinuxLicensingDiagnostics(system),
            new LinuxNetworkDiagnostics(system, new SocketConnectivityTester(), ManagedAddressSource.Lookup));
}
