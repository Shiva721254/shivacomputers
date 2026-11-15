using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Reporting;
using ShivaRescue.Application.Rules;
using ShivaRescue.Domain;

namespace ShivaRescue.UnitTests;

/// <summary>
/// The shared rules are platform-independent: these tests feed normalized data, exactly as any
/// adapter (Linux today, Windows later) would deliver it.
/// </summary>
public class StorageRulesTests
{
    private static Finding Assess(DriveHealthMetrics metrics) =>
        StorageRules.AssessHealth(new DeviceHealth(Fixtures.Disk(), CapabilityStatus.Supported, metrics, null), Fixtures.Now);

    private static DriveHealthMetrics Metrics(string protocol = "NVMe") => new() { Protocol = protocol, Tool = "test", OverallPassed = true };

    [Fact]
    public void Nvme_critical_warning_bits_are_decoded()
    {
        var finding = Assess(Metrics() with { NvmeCriticalWarning = 0x01 | 0x08 });
        Assert.Equal(FindingStatus.Critical, finding.Status);
        Assert.Contains("available spare below threshold", finding.Summary, StringComparison.Ordinal);
        Assert.Contains("drive switched to read-only mode", finding.Summary, StringComparison.Ordinal);
        Assert.Equal("0x09", finding.Evidence["criticalWarning"]);
    }

    [Fact]
    public void Unreadable_sectors_are_critical_even_if_the_drive_says_it_passed()
    {
        var finding = Assess(Metrics("ATA") with { PendingSectors = 8, OfflineUncorrectable = 8, ReallocatedSectors = 56 });
        Assert.Equal(FindingStatus.Critical, finding.Status);
        Assert.Contains("16 unreadable sectors", finding.Summary, StringComparison.Ordinal);
        Assert.Contains("56 reallocated sectors", finding.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Wear_and_media_errors_are_degraded_not_critical()
    {
        var finding = Assess(Metrics() with { PercentageUsed = 104, MediaErrors = 3 });
        Assert.Equal(FindingStatus.Degraded, finding.Status);
    }

    [Fact]
    public void A_healthy_drive_is_described_factually_without_promising_lifetime()
    {
        var finding = Assess(Metrics("ATA") with { PowerOnHours = 12345, TemperatureC = 33, ReallocatedSectors = 0 });
        Assert.Equal(FindingStatus.Pass, finding.Status);
        Assert.Equal("No health problems reported · 12,345 power-on hours · 33 °C", finding.Summary);
    }

    [Fact]
    public void Missing_health_data_becomes_an_error_finding_with_the_reason()
    {
        var finding = StorageRules.AssessHealth(new DeviceHealth(Fixtures.Disk(), CapabilityStatus.Unavailable, null, "permission denied (run as root)"), Fixtures.Now);
        Assert.Equal(FindingStatus.Error, finding.Status);
        Assert.EndsWith("(run as root)", finding.Summary, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(512110190592, "512 GB")]
    [InlineData(1000204886016, "1 TB")]
    [InlineData(32212254720, "32.2 GB")]
    public void Sizes_use_decimal_units_like_the_disk_label(long bytes, string expected) =>
        Assert.Equal(expected, StorageRules.FormatSize(bytes));

    [Fact]
    public void The_rescue_medium_is_never_reported_as_a_customer_disk()
    {
        var rescue = Fixtures.Disk("sda") with { IsRescueMedium = true };
        var findings = StorageRules.AssessInventory([rescue, Fixtures.Disk()], Fixtures.Now);
        Assert.DoesNotContain(findings, f => f.Target == "sda");
    }

    [Fact]
    public void A_writable_partition_on_a_read_only_disk_is_flagged()
    {
        var disk = Fixtures.Disk() with { Partitions = [new StoragePartition("nvme0n1p4", 1024, "ntfs", "Recovery", ReadOnly: false, VolumeEncryption.None)] };
        var protection = Assert.Single(StorageRules.AssessInventory([disk], Fixtures.Now), f => f.Check == "storage.write-protection");
        Assert.Equal(FindingStatus.Degraded, protection.Status);
        Assert.Equal("nvme0n1p4", protection.Evidence["writable"]);
    }
}

public class OtherRulesTests
{
    [Theory]
    [InlineData(42, FindingStatus.Degraded)]
    [InlineData(65, FindingStatus.Info)]
    [InlineData(91, FindingStatus.Pass)]
    public void Battery_health_is_graded_by_remaining_capacity(int percent, FindingStatus expected)
    {
        var finding = BatteryRules.Assess(new BatteryInfo("BAT0", null, null, null, null, 500_000L * percent, 50_000_000), Fixtures.Now);
        Assert.Equal(expected, finding.Status);
        Assert.StartsWith($"{percent}% of design capacity", finding.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void No_battery_is_information_not_a_problem() =>
        Assert.Equal(FindingStatus.Info, Assert.Single(BatteryRules.Assess([], Fixtures.Now)).Status);

    [Fact]
    public void Firmware_rules_follow_windows_11_requirements()
    {
        var good = FirmwareRules.Assess(new FirmwareSecurityInfo(BootMode.Uefi, true, 2), Fixtures.Now);
        Assert.All(good, f => Assert.Equal(FindingStatus.Pass, f.Status));

        var old = FirmwareRules.Assess(new FirmwareSecurityInfo(BootMode.Legacy, null, 1), Fixtures.Now);
        Assert.Contains("Windows 11 requires UEFI", old[0].Summary, StringComparison.Ordinal);
        Assert.Contains("Windows 11 requires TPM 2.0", old[2].Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Oem_key_finding_shows_only_the_suffix()
    {
        var finding = LicensingRules.Assess(new OemKeyInfo(true, true, "VWXY9", "ACPI MSDM"), Fixtures.Now);
        Assert.Equal(FindingStatus.Detected, finding.Status);
        Assert.Contains("ends in VWXY9", finding.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void Memory_estimate_rounds_up_to_the_installed_size() =>
        Assert.Equal(16, HardwareRules.EstimateInstalledGb(16_127_400));

    [Fact]
    public void Imaging_a_failing_disk_is_the_first_recommendation()
    {
        Finding[] findings =
        [
            new("hardware.memory", FindingStatus.Info, "16 GB"),
            new("storage.health", FindingStatus.Critical, "failing", "nvme0n1"),
        ];
        var first = RemediationAdvisor.From(findings)[0];
        Assert.Equal("image-failing-disk", first.Id);
        Assert.Equal(SafetyClass.CopyOut, first.SafetyClass);
        Assert.Equal("nvme0n1", first.Target);
    }
}
