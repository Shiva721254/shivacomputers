using ShivaRescue.Core;
using ShivaRescue.Linux.Checks;

namespace ShivaRescue.Linux;

/// <summary>Builds the standard read-only scan in its fixed order (development plan, objective O1).</summary>
public static class RescueChecks
{
    public static IReadOnlyList<IDiagnosticCheck> Standard(SystemRoot system, ICommandRunner runner, SerialHasher hasher, TimeProvider? time = null)
    {
        var disks = new BlockDeviceReader(runner);
        return
        [
            new HardwareInventoryCheck(system, hasher, time),
            new FirmwareSecurityCheck(system, time),
            new BatteryCheck(system, time),
            new StorageInventoryCheck(disks, hasher, time),
            new SmartHealthCheck(disks, runner, time),
            new OemLicenseCheck(system, time),
        ];
    }

    /// <summary>
    /// Reads the installation key for serial hashing from <c>/etc/shiva-rescue/hash.key</c>.
    /// Falls back to a fixed development key, which is fine for testing but must not be used in production.
    /// </summary>
    public static SerialHasher CreateHasher(string keyFile = "/etc/shiva-rescue/hash.key")
    {
        var key = File.Exists(keyFile) ? File.ReadAllBytes(keyFile) : "shiva-rescue-development-key-not-for-production"u8.ToArray();
        return new SerialHasher(key);
    }

    public static bool UsesDevelopmentKey(string keyFile = "/etc/shiva-rescue/hash.key") => !File.Exists(keyFile);
}
