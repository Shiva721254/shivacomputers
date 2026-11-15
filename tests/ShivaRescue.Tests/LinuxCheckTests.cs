using System.Text;
using ShivaRescue.Core;
using ShivaRescue.Domain;
using ShivaRescue.Linux;
using ShivaRescue.Linux.Checks;

namespace ShivaRescue.Tests;

public class BlockDeviceReaderTests
{
    [Fact]
    public void Parses_physical_disks_and_skips_loop_and_zram_devices()
    {
        var disks = BlockDeviceReader.Parse(Fixtures.Read("lsblk-laptop.json"));
        Assert.Equal(new[] { "sda", "nvme0n1" }, disks.Select(d => d.Name));

        var nvme = disks[1];
        Assert.Equal(512110190592, nvme.SizeBytes);
        Assert.Equal("nvme", nvme.Transport);
        Assert.Equal(4, nvme.Children.Count);
        Assert.Equal("BitLocker", nvme.Children[2].FileSystem);
    }

    [Fact]
    public void Recognises_the_rescue_medium_by_label_or_live_mount()
    {
        var disks = BlockDeviceReader.Parse(Fixtures.Read("lsblk-laptop.json"));
        Assert.True(BlockDeviceReader.IsRescueMedium(disks[0]));
        Assert.False(BlockDeviceReader.IsRescueMedium(disks[1]));
    }

    [Fact]
    public void Understands_older_lsblk_output_with_string_flags_and_sizes()
    {
        var disk = Assert.Single(BlockDeviceReader.Parse(Fixtures.Read("lsblk-legacy-flags.json")));
        Assert.True(disk.ReadOnly);
        Assert.False(disk.Removable);
        Assert.Equal(500107862016, disk.SizeBytes);
        Assert.Equal("ntfs", disk.Children[0].FileSystem);
    }
}

public class StorageInventoryCheckTests
{
    private static async Task<IReadOnlyList<Finding>> Run()
    {
        var runner = new FakeRunner().On("lsblk", "NAME,PATH,TYPE,SIZE,MODEL,SERIAL,TRAN,RO,RM,FSTYPE,LABEL,PTTYPE,MOUNTPOINTS", Fixtures.Read("lsblk-laptop.json"));
        return await new StorageInventoryCheck(new BlockDeviceReader(runner), Fixtures.Hasher).RunAsync(CancellationToken.None);
    }

    [Fact]
    public async Task The_rescue_medium_is_not_reported_as_a_customer_disk()
    {
        var findings = await Run();
        Assert.DoesNotContain(findings, f => f.Target == "sda");
        Assert.Contains(findings, f => f.Check == "storage.inventory" && f.Target == "nvme0n1");
    }

    [Fact]
    public async Task Describes_the_disk_without_storing_its_serial()
    {
        var disk = Assert.Single(await Run(), f => f.Check == "storage.inventory");
        Assert.Equal("SAMPLE NVMe SSD 512GB · 512 GB · NVME · GPT · 4 partitions", disk.Summary);
        Assert.StartsWith("hmac:", disk.Evidence["serialHash"], StringComparison.Ordinal);
        Assert.DoesNotContain(disk.Evidence.Values, v => v.Contains("SAMPLE0000000001", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Flags_bitlocker_volumes()
    {
        var bitlocker = Assert.Single(await Run(), f => f.Check == "storage.bitlocker");
        Assert.Equal("nvme0n1p3", bitlocker.Target);
    }

    [Fact]
    public async Task A_writable_partition_on_a_read_only_disk_is_flagged()
    {
        var protection = Assert.Single(await Run(), f => f.Check == "storage.write-protection");
        Assert.Equal(FindingStatus.Degraded, protection.Status);
        Assert.Equal("nvme0n1p4", protection.Evidence["writable"]);
    }

    [Theory]
    [InlineData(512110190592, "512 GB")]
    [InlineData(1000204886016, "1 TB")]
    [InlineData(256060514304, "256 GB")]
    [InlineData(32212254720, "32.2 GB")]
    public void Sizes_use_decimal_units_like_the_disk_label(long bytes, string expected) =>
        Assert.Equal(expected, StorageInventoryCheck.FormatSize(bytes));
}

public class SmartHealthCheckTests
{
    private static Finding Interpret(string fixture, int exitCode = 0) =>
        SmartHealthCheck.Interpret("disk", new CommandResult(exitCode, Fixtures.Read(fixture), string.Empty, TimeSpan.Zero), Fixtures.Now);

    [Fact]
    public void Failing_nvme_drive_is_critical_with_the_reason()
    {
        var finding = Interpret("smartctl-nvme-failing.json", 8);
        Assert.Equal(FindingStatus.Critical, finding.Status);
        Assert.Contains("available spare below threshold", finding.Summary, StringComparison.Ordinal);
        Assert.Contains("endurance used up (104%)", finding.Summary, StringComparison.Ordinal);
        Assert.Equal("0x01", finding.Evidence["criticalWarning"]);
        Assert.Equal("smartctl 7.4", finding.Evidence["tool"]);
        Assert.Equal("8", finding.Evidence["exitCode"]);
    }

    [Fact]
    public void Healthy_sata_drive_passes_with_details()
    {
        var finding = Interpret("smartctl-sata-healthy.json");
        Assert.Equal(FindingStatus.Pass, finding.Status);
        Assert.Equal("Healthy · 12,345 power-on hours · 33 °C", finding.Summary);
    }

    [Fact]
    public void Pending_sectors_are_critical_even_when_the_overall_status_passes()
    {
        var finding = Interpret("smartctl-sata-pending.json", 192);
        Assert.Equal(FindingStatus.Critical, finding.Status);
        Assert.Contains("16 unreadable sectors", finding.Summary, StringComparison.Ordinal);
        Assert.Contains("56 reallocated sectors", finding.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Permission_problem_is_an_error_with_a_hint()
    {
        var finding = Interpret("smartctl-permission-denied.json", 2);
        Assert.Equal(FindingStatus.Error, finding.Status);
        Assert.EndsWith("(run as root)", finding.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_tool_and_garbage_output_are_errors_not_crashes()
    {
        Assert.Equal(FindingStatus.Error, SmartHealthCheck.Interpret("d", CommandResult.NotFound("smartctl"), Fixtures.Now).Status);
        Assert.Equal(FindingStatus.Error, SmartHealthCheck.Interpret("d", new CommandResult(4, "not json", "", TimeSpan.Zero), Fixtures.Now).Status);
    }

    [Fact]
    public async Task Only_customer_disks_are_queried_and_a_hanging_disk_does_not_stop_the_check()
    {
        var runner = new FakeRunner()
            .On("lsblk", "NAME,PATH,TYPE,SIZE,MODEL,SERIAL,TRAN,RO,RM,FSTYPE,LABEL,PTTYPE,MOUNTPOINTS", Fixtures.Read("lsblk-laptop.json"))
            .Throws("smartctl", "/dev/nvme0n1", new TimeoutException("smartctl did not finish within 45 s and was stopped."));

        var findings = await new SmartHealthCheck(new BlockDeviceReader(runner), runner).RunAsync(CancellationToken.None);

        Assert.DoesNotContain(runner.Calls, c => c.EndsWith("/dev/sda", StringComparison.Ordinal));
        var finding = Assert.Single(findings);
        Assert.Equal(FindingStatus.Error, finding.Status);
        Assert.Contains("image it", finding.Summary, StringComparison.Ordinal);
    }
}

public class SysfsCheckTests
{
    [Theory]
    [InlineData(42, FindingStatus.Degraded)]
    [InlineData(65, FindingStatus.Info)]
    [InlineData(91, FindingStatus.Pass)]
    public async Task Battery_health_is_graded_by_remaining_capacity(int percent, FindingStatus expected)
    {
        using var sys = new FakeSystem()
            .File("/sys/class/power_supply/BAT0/type", "Battery")
            .File("/sys/class/power_supply/BAT0/energy_full_design", "50000000")
            .File("/sys/class/power_supply/BAT0/energy_full", (500000 * percent).ToString(System.Globalization.CultureInfo.InvariantCulture))
            .File("/sys/class/power_supply/AC/type", "Mains");

        var finding = Assert.Single(await new BatteryCheck(sys.SysRoot).RunAsync(CancellationToken.None));
        Assert.Equal(expected, finding.Status);
        Assert.StartsWith($"{percent}% of design capacity", finding.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Battery_check_reads_charge_values_and_ignores_peripheral_batteries()
    {
        using var sys = new FakeSystem()
            .File("/sys/class/power_supply/BAT1/type", "Battery")
            .File("/sys/class/power_supply/BAT1/charge_full_design", "4000000")
            .File("/sys/class/power_supply/BAT1/charge_full", "3400000")
            .File("/sys/class/power_supply/hidpp_battery_0/type", "Battery")
            .File("/sys/class/power_supply/hidpp_battery_0/scope", "Device");

        var finding = Assert.Single(await new BatteryCheck(sys.SysRoot).RunAsync(CancellationToken.None));
        Assert.Equal("BAT1", finding.Target);
        Assert.Equal("85", finding.Evidence["healthPercent"]);
    }

    [Fact]
    public async Task No_battery_is_information_not_a_problem()
    {
        using var sys = new FakeSystem().Dir("/sys/class/power_supply");
        var finding = Assert.Single(await new BatteryCheck(sys.SysRoot).RunAsync(CancellationToken.None));
        Assert.Equal(FindingStatus.Info, finding.Status);
    }

    [Fact]
    public async Task Firmware_check_reads_uefi_secure_boot_and_tpm()
    {
        using var sys = new FakeSystem()
            .Dir("/sys/firmware/efi")
            .File(FirmwareSecurityCheck.SecureBootVariable, [0x06, 0x00, 0x00, 0x00, 0x01])
            .File("/sys/class/tpm/tpm0/tpm_version_major", "2");

        var findings = await new FirmwareSecurityCheck(sys.SysRoot).RunAsync(CancellationToken.None);

        Assert.All(findings, f => Assert.Equal(FindingStatus.Pass, f.Status));
        Assert.Equal(new[] { "UEFI boot", "Secure Boot enabled", "TPM 2.0 present" }, findings.Select(f => f.Summary));
    }

    [Fact]
    public async Task Firmware_check_reports_secure_boot_off()
    {
        using var sys = new FakeSystem()
            .Dir("/sys/firmware/efi")
            .File(FirmwareSecurityCheck.SecureBootVariable, [0x06, 0x00, 0x00, 0x00, 0x00]);

        var findings = await new FirmwareSecurityCheck(sys.SysRoot).RunAsync(CancellationToken.None);
        Assert.Equal("Secure Boot disabled", findings[1].Summary);
        Assert.Equal(FindingStatus.Info, findings[2].Status);
    }

    [Fact]
    public async Task Hardware_inventory_reads_dmi_cpu_memory_and_gpu()
    {
        using var sys = new FakeSystem()
            .File("/sys/class/dmi/id/sys_vendor", "Dell Inc.")
            .File("/sys/class/dmi/id/product_name", "Latitude 5420")
            .File("/sys/class/dmi/id/bios_version", "1.30.0")
            .File("/sys/class/dmi/id/product_serial", "ABC1234")
            .File("/proc/cpuinfo", "processor\t: 0\nmodel name\t: 11th Gen Intel(R) Core(TM) i5-1145G7 @ 2.60GHz\n\nprocessor\t: 1\nmodel name\t: 11th Gen Intel(R) Core(TM) i5-1145G7 @ 2.60GHz")
            .File("/proc/meminfo", "MemTotal:       16127400 kB\nMemFree:         1000000 kB")
            .File("/sys/bus/pci/devices/0000:00:02.0/class", "0x030000")
            .File("/sys/bus/pci/devices/0000:00:02.0/vendor", "0x8086")
            .File("/sys/bus/pci/devices/0000:00:02.0/device", "0x9a49")
            .File("/sys/bus/pci/devices/0000:00:14.0/class", "0x0c0330");

        var findings = await new HardwareInventoryCheck(sys.SysRoot, Fixtures.Hasher).RunAsync(CancellationToken.None);

        Assert.Equal("Dell Inc. Latitude 5420 · firmware 1.30.0", Assert.Single(findings, f => f.Check == "hardware.system").Summary);
        Assert.Equal("11th Gen Intel(R) Core(TM) i5-1145G7 @ 2.60GHz · 2 threads", Assert.Single(findings, f => f.Check == "hardware.cpu").Summary);
        Assert.StartsWith("16 GB detected", Assert.Single(findings, f => f.Check == "hardware.memory").Summary, StringComparison.Ordinal);
        Assert.Equal("Intel graphics (8086:9a49)", Assert.Single(findings, f => f.Check == "hardware.gpu").Summary);
        Assert.DoesNotContain(findings.SelectMany(f => f.Evidence.Values), v => v == "ABC1234");
    }

    [Fact]
    public async Task Oem_key_is_detected_but_never_reported_in_full()
    {
        const string key = "ABCDE-FGHIJ-KLMNO-PQRST-VWXY9";
        var table = new byte[56 + 29];
        Encoding.ASCII.GetBytes("MSDM").CopyTo(table, 0);
        Encoding.ASCII.GetBytes(key).CopyTo(table, 56);
        using var sys = new FakeSystem().File(OemLicenseCheck.MsdmPath, table);

        var finding = Assert.Single(await new OemLicenseCheck(sys.SysRoot).RunAsync(CancellationToken.None));
        var report = new ScanReport(null, "test", Fixtures.Now, Fixtures.Now, [finding], []);

        Assert.Equal(FindingStatus.Detected, finding.Status);
        Assert.Equal("VWXY9", finding.Evidence["keySuffix"]);
        Assert.DoesNotContain("ABCDE", finding.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain(finding.Evidence.Values, v => v.Contains("ABCDE", StringComparison.Ordinal));
        Assert.DoesNotContain("ABCDE", ScanJsonWriter.Write(report), StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_msdm_table_means_no_oem_key()
    {
        using var sys = new FakeSystem();
        var finding = Assert.Single(await new OemLicenseCheck(sys.SysRoot).RunAsync(CancellationToken.None));
        Assert.Equal(FindingStatus.Info, finding.Status);
    }

    [Fact]
    public void System_root_refuses_paths_that_escape_it()
    {
        using var sys = new FakeSystem();
        Assert.Throws<ArgumentException>(() => sys.SysRoot.Resolve("/../../etc/shadow"));
    }
}
