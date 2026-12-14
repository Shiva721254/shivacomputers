using ShivaRescue.Adapters.Linux;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Infrastructure.Platform;

namespace ShivaRescue.UnitTests;

public sealed class LinuxDeviceAdmissionTests : IDisposable
{
    private readonly FakeSystem _sys = new();

    public void Dispose() => _sys.Dispose();

    private FakeSystem Disk(string name = "sda", string ro = "1", string serial = "WD-123")
    {
        return _sys.File($"/sys/class/block/{name}/dev", "8:0")
            .File($"/sys/class/block/{name}/size", "1000215216")
            .File($"/sys/class/block/{name}/ro", ro)
            .File($"/sys/class/block/{name}/device/serial", serial)
            .Dir($"/sys/class/block/{name}/holders");
    }

    private FakeSystem Partition(string disk, string part, string ro = "1")
    {
        return _sys.File($"/sys/class/block/{disk}/{part}/partition", "1")
            .File($"/sys/class/block/{disk}/{part}/ro", ro)
            .Dir($"/sys/class/block/{disk}/{part}/holders");
    }

    private DeviceAdmissionResult Check(string path = "/dev/sda", bool enforce = true) =>
        new LinuxDeviceAdmission(_sys.SysRoot, enforce).Check(path);

    [Fact]
    public void A_read_only_disk_with_read_only_partitions_is_admitted_with_its_identity()
    {
        Disk();
        Partition("sda", "sda1");

        var result = Check();

        Assert.True(result.Admitted);
        Assert.Equal(new DeviceIdentity("sda", "8:0", 1000215216, "WD-123"), result.Identity);
    }

    [Fact]
    public void A_writable_disk_is_refused_in_the_rescue_system()
    {
        Disk(ro: "0");
        var result = Check();
        Assert.False(result.Admitted);
        Assert.Contains("read-only guard failed or did not run", result.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_writable_partition_on_a_read_only_disk_is_refused()
    {
        Disk();
        Partition("sda", "sda2", ro: "0");
        var result = Check();
        Assert.False(result.Admitted);
        Assert.Contains("sda2 is writable", result.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_disk_with_a_stacked_device_on_a_partition_is_refused()
    {
        Disk();
        Partition("sda", "sda3").Dir("/sys/class/block/sda/sda3/holders/dm-0");
        var result = Check();
        Assert.False(result.Admitted);
        Assert.Contains("dm-0", result.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unreadable_read_only_state_is_refused()
    {
        Disk();
        System.IO.File.Delete(Path.Combine(_sys.Root, "sys/class/block/sda/ro"));
        Assert.False(Check().Admitted);
    }

    [Theory]
    [InlineData("/dev/sdz")]
    [InlineData("/dev/../etc/shadow")]
    [InlineData("/dev/disk/by-id/ata-x")]
    [InlineData("sda")]
    [InlineData("")]
    public void Missing_devices_and_non_plain_paths_are_refused(string path)
    {
        Disk();
        Assert.False(Check(path).Admitted);
    }

    [Fact]
    public void A_development_host_admits_a_writable_disk_but_says_so()
    {
        Disk(ro: "0");
        var result = Check(enforce: false);
        Assert.True(result.Admitted);
        Assert.StartsWith("Development host, not enforced", result.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Hosts_without_a_device_adapter_refuse_every_device() =>
        Assert.False(new NoDeviceAdmission("Windows 11").Check("/dev/sda").Admitted);
}

public class RescueDetectionTests
{
    [Fact]
    public void The_image_build_info_alone_marks_the_rescue_system_so_admission_fails_safe()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var buildInfo = Path.GetTempFileName();
        try
        {
            var host = new ShivaRescue.Infrastructure.Hosting.EnvironmentService("/nonexistent-live-medium", buildInfo).Detect();
            Assert.Equal(HostPlatform.LinuxRescue, host.Platform);
        }
        finally
        {
            File.Delete(buildInfo);
        }
    }
}
