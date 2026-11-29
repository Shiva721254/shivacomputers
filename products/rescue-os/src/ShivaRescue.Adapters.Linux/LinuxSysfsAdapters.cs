using System.Globalization;
using System.Text;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Security;

namespace ShivaRescue.Adapters.Linux;

/// <summary>System, processor, memory and graphics from sysfs and procfs. Needs no external tools.</summary>
public sealed class LinuxHardwareInventory(SystemRoot system, SerialHasher hasher) : IHardwareInventory
{
    public Task<CapabilityResult<HardwareInventory>> GetInventoryAsync(CancellationToken cancellationToken)
    {
        string? Dmi(string name) => system.ReadText("/sys/class/dmi/id/" + name);

        var identity = new SystemIdentity(
            Dmi("sys_vendor"), Dmi("product_name"), Dmi("product_version"),
            Dmi("board_vendor"), Dmi("board_name"),
            Dmi("bios_vendor"), Dmi("bios_version"), Dmi("bios_date"),
            hasher.Hash(Dmi("product_serial")));

        var lines = (system.ReadText("/proc/cpuinfo") ?? string.Empty).Split('\n');
        var model = lines.FirstOrDefault(l => l.StartsWith("model name", StringComparison.Ordinal))?.Split(':', 2)[1].Trim();
        var threads = lines.Count(l => l.StartsWith("processor", StringComparison.Ordinal));
        var cpu = model is null ? null : new ProcessorInfo(model, threads);

        var memLine = (system.ReadText("/proc/meminfo") ?? string.Empty).Split('\n').FirstOrDefault(l => l.StartsWith("MemTotal:", StringComparison.Ordinal));
        long? memKiB = memLine is null ? null : long.Parse(memLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1], CultureInfo.InvariantCulture);

        var graphics = new List<GraphicsAdapter>();
        foreach (var device in system.ListDirectories("/sys/bus/pci/devices"))
        {
            var basePath = "/sys/bus/pci/devices/" + device;
            if (system.ReadText(basePath + "/class") is { } cls && cls.StartsWith("0x03", StringComparison.Ordinal))
            {
                graphics.Add(new GraphicsAdapter(device, system.ReadText(basePath + "/vendor") ?? "?", system.ReadText(basePath + "/device") ?? "?"));
            }
        }

        return Task.FromResult(Capability.Ok(new HardwareInventory(identity, cpu, memKiB, graphics)));
    }
}

/// <summary>Boot mode, Secure Boot state (EFI variable) and TPM version from sysfs.</summary>
public sealed class LinuxFirmwareSecurity(SystemRoot system) : IFirmwareSecurity
{
    /// <summary>EFI global variable; data is 4 attribute bytes followed by 1 value byte.</summary>
    public const string SecureBootVariable = "/sys/firmware/efi/efivars/SecureBoot-8be4df61-93ca-11d2-aa0d-00e098032b8c";

    public Task<CapabilityResult<FirmwareSecurityInfo>> GetSecurityAsync(CancellationToken cancellationToken)
    {
        var uefi = system.Exists("/sys/firmware/efi");
        bool? secureBoot = null;
        if (uefi && system.TryReadBytes(SecureBootVariable, out var data) == ReadOutcome.Ok && data.Length >= 5)
        {
            secureBoot = data[4] == 1;
        }

        int? tpm = null;
        if (system.Exists("/sys/class/tpm/tpm0"))
        {
            tpm = int.TryParse(system.ReadText("/sys/class/tpm/tpm0/tpm_version_major"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var major) ? major : 0;
        }

        return Task.FromResult(Capability.Ok(new FirmwareSecurityInfo(uefi ? BootMode.Uefi : BootMode.Legacy, secureBoot, tpm)));
    }
}

/// <summary>Batteries from <c>/sys/class/power_supply</c>; peripheral batteries (mice, keyboards) are skipped.</summary>
public sealed class LinuxPowerDiagnostics(SystemRoot system) : IPowerDiagnostics
{
    public Task<CapabilityResult<IReadOnlyList<BatteryInfo>>> GetBatteriesAsync(CancellationToken cancellationToken)
    {
        var batteries = new List<BatteryInfo>();
        foreach (var supply in system.ListDirectories("/sys/class/power_supply"))
        {
            var p = "/sys/class/power_supply/" + supply;
            if (system.ReadText(p + "/type") != "Battery" || system.ReadText(p + "/scope") == "Device")
            {
                continue;
            }

            // Drivers report energy (µWh) or charge (µAh); the ratio is what matters.
            batteries.Add(new BatteryInfo(
                supply,
                system.ReadText(p + "/manufacturer"),
                system.ReadText(p + "/model_name"),
                system.ReadText(p + "/technology"),
                (int?)system.ReadLong(p + "/cycle_count"),
                system.ReadLong(p + "/energy_full") ?? system.ReadLong(p + "/charge_full"),
                system.ReadLong(p + "/energy_full_design") ?? system.ReadLong(p + "/charge_full_design")));
        }

        return Task.FromResult(Capability.Ok<IReadOnlyList<BatteryInfo>>(batteries));
    }
}

/// <summary>
/// OEM product key presence from the ACPI MSDM table. The full key never leaves this method:
/// only presence and the last five characters are returned.
/// </summary>
public sealed class LinuxLicensingDiagnostics(SystemRoot system) : ILicensingDiagnostics
{
    public const string MsdmPath = "/sys/firmware/acpi/tables/MSDM";

    // ACPI header (36) + version (4) + reserved (4) + data type (4) + reserved (4) + data length (4) = 56.
    private const int KeyOffset = 56;
    private const int KeyLength = 29;

    public Task<CapabilityResult<OemKeyInfo>> GetOemKeyAsync(CancellationToken cancellationToken)
    {
        var outcome = system.TryReadBytes(MsdmPath, out var table);
        try
        {
            var info = outcome switch
            {
                ReadOutcome.Missing => new OemKeyInfo(false, false, null, "ACPI MSDM"),
                ReadOutcome.AccessDenied => new OemKeyInfo(true, false, null, "ACPI MSDM"),
                _ => FromTable(table),
            };
            return Task.FromResult(Capability.Ok(info));
        }
        finally
        {
            Array.Clear(table);
        }
    }

    private static OemKeyInfo FromTable(byte[] table)
    {
        if (table.Length < KeyOffset + KeyLength || Encoding.ASCII.GetString(table, 0, 4) != "MSDM")
        {
            return new OemKeyInfo(true, true, null, "ACPI MSDM");
        }

        var key = Encoding.ASCII.GetString(table, KeyOffset, KeyLength);
        return new OemKeyInfo(true, true, Redactor.IsProductKey(key) ? key[^5..] : null, "ACPI MSDM");
    }
}
