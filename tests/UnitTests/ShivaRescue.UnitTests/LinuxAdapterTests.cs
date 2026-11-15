using System.Text;
using ShivaRescue.Adapters.Linux;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Rules;
using ShivaRescue.Domain;

namespace ShivaRescue.UnitTests;

public class LsblkParserTests
{
    [Fact]
    public void Parses_physical_disks_and_skips_loop_and_zram_devices()
    {
        var disks = LsblkParser.Parse(Fixtures.Read("lsblk-laptop.json"), Fixtures.Hasher);
        Assert.Equal(new[] { "sda", "nvme0n1" }, disks.Select(d => d.Name));

        var nvme = disks[1];
        Assert.Equal(512110190592, nvme.SizeBytes);
        Assert.Equal(4, nvme.Partitions.Count);
        Assert.Equal(VolumeEncryption.BitLocker, nvme.Partitions[2].Encryption);
        Assert.StartsWith("hmac:", nvme.SerialHash, StringComparison.Ordinal);
    }

    [Fact]
    public void Marks_the_rescue_medium_by_label_or_live_mount()
    {
        var disks = LsblkParser.Parse(Fixtures.Read("lsblk-laptop.json"), Fixtures.Hasher);
        Assert.True(disks[0].IsRescueMedium);
        Assert.False(disks[1].IsRescueMedium);
    }

    [Fact]
    public void Understands_older_lsblk_output_with_string_flags_and_sizes()
    {
        var disk = Assert.Single(LsblkParser.Parse(Fixtures.Read("lsblk-legacy-flags.json"), Fixtures.Hasher));
        Assert.True(disk.ReadOnly);
        Assert.Equal(500107862016, disk.SizeBytes);
        Assert.Equal("ntfs", disk.Partitions[0].FileSystem);
    }
}

public class SmartctlParserTests
{
    private static Finding Judge(string fixture, int exitCode)
    {
        var (metrics, error) = SmartctlParser.Parse(Fixtures.Read(fixture), exitCode);
        var health = metrics is null
            ? new DeviceHealth(Fixtures.Disk(), CapabilityStatus.Unavailable, null, error)
            : new DeviceHealth(Fixtures.Disk(), CapabilityStatus.Supported, metrics, null);
        return StorageRules.AssessHealth(health, Fixtures.Now);
    }

    [Fact]
    public void Failing_nvme_drive_is_critical_with_the_reason()
    {
        var finding = Judge("smartctl-nvme-failing.json", 8);
        Assert.Equal(FindingStatus.Critical, finding.Status);
        Assert.Contains("available spare below threshold", finding.Summary, StringComparison.Ordinal);
        Assert.Contains("endurance used up (104%)", finding.Summary, StringComparison.Ordinal);
        Assert.Equal("smartctl 7.4", finding.Evidence["tool"]);
    }

    [Fact]
    public void Healthy_sata_drive_passes_with_details() =>
        Assert.Equal("No health problems reported · 12,345 power-on hours · 33 °C", Judge("smartctl-sata-healthy.json", 0).Summary);

    [Fact]
    public void Pending_sectors_are_critical_even_when_the_overall_status_passes() =>
        Assert.Equal(FindingStatus.Critical, Judge("smartctl-sata-pending.json", 192).Status);

    [Fact]
    public void Permission_problem_is_an_error_with_a_hint()
    {
        var finding = Judge("smartctl-permission-denied.json", 2);
        Assert.Equal(FindingStatus.Error, finding.Status);
        Assert.EndsWith("(run as root)", finding.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Garbage_output_is_reported_not_thrown() =>
        Assert.Null(SmartctlParser.Parse("not json", 4).Metrics);
}

public class LinuxStorageDiagnosticsTests
{
    private const string LsblkColumns = "NAME,PATH,TYPE,SIZE,MODEL,SERIAL,TRAN,RO,RM,FSTYPE,LABEL,PTTYPE,MOUNTPOINTS";

    [Fact]
    public async Task Inventory_goes_through_the_executor_with_typed_arguments()
    {
        var executor = new FakeExecutor().On("lsblk", LsblkColumns, Fixtures.Read("lsblk-laptop.json"));
        var result = await new LinuxStorageDiagnostics(executor, Fixtures.Hasher).GetInventoryAsync(CancellationToken.None);

        Assert.True(result.IsSupported);
        var request = Assert.Single(executor.Requests);
        Assert.Equal("lsblk", request.ToolId);
        Assert.All(request.Arguments, a => Assert.NotEqual(ArgumentKind.Device, a.Kind));
    }

    [Fact]
    public async Task Health_requests_are_scoped_to_the_disk_they_read()
    {
        var executor = new FakeExecutor().On("smartctl", "/dev/nvme0n1", Fixtures.Read("smartctl-nvme-failing.json"), 8);
        var report = await new LinuxStorageDiagnostics(executor, Fixtures.Hasher).GetHealthAsync([Fixtures.Disk()], CancellationToken.None);

        var request = Assert.Single(executor.Requests);
        Assert.Equal("/dev/nvme0n1", request.Target);
        Assert.Equal(ArgumentKind.Device, request.Arguments[^1].Kind);
        Assert.Equal(CapabilityStatus.Supported, Assert.Single(report.Devices).Status);
    }

    [Fact]
    public async Task A_disk_that_does_not_answer_is_reported_with_imaging_advice()
    {
        var executor = new FakeExecutor().Outcome("smartctl", "/dev/nvme0n1", CommandOutcome.TimedOut, "Stopped after 45 s.");
        var report = await new LinuxStorageDiagnostics(executor, Fixtures.Hasher).GetHealthAsync([Fixtures.Disk()], CancellationToken.None);

        var device = Assert.Single(report.Devices);
        Assert.Equal(CapabilityStatus.Unavailable, device.Status);
        Assert.Contains("Image it", device.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_denied_command_is_reported_as_denied_not_hidden()
    {
        var executor = new FakeExecutor().Outcome("lsblk", LsblkColumns, CommandOutcome.Denied, "not allowed");
        var result = await new LinuxStorageDiagnostics(executor, Fixtures.Hasher).GetInventoryAsync(CancellationToken.None);
        Assert.Equal(CapabilityStatus.Denied, result.Status);
    }
}

public class LinuxSysfsAdapterTests
{
    [Fact]
    public async Task Battery_adapter_reads_charge_values_and_skips_peripheral_batteries()
    {
        using var sys = new FakeSystem()
            .File("/sys/class/power_supply/BAT1/type", "Battery")
            .File("/sys/class/power_supply/BAT1/charge_full_design", "4000000")
            .File("/sys/class/power_supply/BAT1/charge_full", "3400000")
            .File("/sys/class/power_supply/hidpp_battery_0/type", "Battery")
            .File("/sys/class/power_supply/hidpp_battery_0/scope", "Device")
            .File("/sys/class/power_supply/AC/type", "Mains");

        var result = await new LinuxPowerDiagnostics(sys.SysRoot).GetBatteriesAsync(CancellationToken.None);
        var battery = Assert.Single(result.Value!);
        Assert.Equal("BAT1", battery.Name);
        Assert.Equal(3_400_000, battery.FullCapacity);
    }

    [Fact]
    public async Task Firmware_adapter_reads_uefi_secure_boot_and_tpm()
    {
        using var sys = new FakeSystem()
            .Dir("/sys/firmware/efi")
            .File(LinuxFirmwareSecurity.SecureBootVariable, [0x06, 0x00, 0x00, 0x00, 0x01])
            .File("/sys/class/tpm/tpm0/tpm_version_major", "2");

        var info = (await new LinuxFirmwareSecurity(sys.SysRoot).GetSecurityAsync(CancellationToken.None)).Value!;
        Assert.Equal(new FirmwareSecurityInfo(BootMode.Uefi, true, 2), info);
    }

    [Fact]
    public async Task Hardware_adapter_reads_dmi_cpu_memory_and_gpu_without_storing_the_serial()
    {
        using var sys = new FakeSystem()
            .File("/sys/class/dmi/id/sys_vendor", "Dell Inc.")
            .File("/sys/class/dmi/id/product_name", "Latitude 5420")
            .File("/sys/class/dmi/id/product_serial", "ABC1234")
            .File("/proc/cpuinfo", "processor\t: 0\nmodel name\t: 11th Gen Intel(R) Core(TM) i5-1145G7 @ 2.60GHz\n\nprocessor\t: 1\nmodel name\t: 11th Gen Intel(R) Core(TM) i5-1145G7 @ 2.60GHz")
            .File("/proc/meminfo", "MemTotal:       16127400 kB")
            .File("/sys/bus/pci/devices/0000:00:02.0/class", "0x030000")
            .File("/sys/bus/pci/devices/0000:00:02.0/vendor", "0x8086")
            .File("/sys/bus/pci/devices/0000:00:02.0/device", "0x9a49");

        var inventory = (await new LinuxHardwareInventory(sys.SysRoot, Fixtures.Hasher).GetInventoryAsync(CancellationToken.None)).Value!;
        var findings = HardwareRules.Assess(inventory, Fixtures.Now);

        Assert.Equal(2, inventory.Processor!.LogicalProcessors);
        Assert.Equal("Intel graphics (8086:9a49)", Assert.Single(findings, f => f.Check == "hardware.gpu").Summary);
        Assert.DoesNotContain(findings.SelectMany(f => f.Evidence.Values), v => v == "ABC1234");
    }

    [Fact]
    public async Task Oem_key_adapter_never_returns_the_full_key()
    {
        var table = new byte[56 + 29];
        Encoding.ASCII.GetBytes("MSDM").CopyTo(table, 0);
        Encoding.ASCII.GetBytes("ABCDE-FGHIJ-KLMNO-PQRST-VWXY9").CopyTo(table, 56);
        using var sys = new FakeSystem().File(LinuxLicensingDiagnostics.MsdmPath, table);

        var info = (await new LinuxLicensingDiagnostics(sys.SysRoot).GetOemKeyAsync(CancellationToken.None)).Value!;
        Assert.Equal(new OemKeyInfo(true, true, "VWXY9", "ACPI MSDM"), info);
    }

    [Fact]
    public void System_root_refuses_paths_that_escape_it()
    {
        using var sys = new FakeSystem();
        Assert.Throws<ArgumentException>(() => sys.SysRoot.Resolve("/../../etc/shadow"));
    }
}
