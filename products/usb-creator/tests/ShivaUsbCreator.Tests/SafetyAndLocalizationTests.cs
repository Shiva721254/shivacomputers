using ShivaUsbCreator.Core.Localization;
using ShivaUsbCreator.Core.Models;
using ShivaUsbCreator.Core.Services;
using Xunit;

namespace ShivaUsbCreator.Tests;

public sealed class SafetyAndLocalizationTests
{
    private const long OneGiB = 1024L * 1024L * 1024L;

    [Fact]
    public void EnsureSafeTarget_RejectsNonUsbDisk()
    {
        var internalSsd = new UsbDiskInfo(0, "Samsung NVMe", OneGiB * 500, false, false, ['C']);
        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(
            () => UsbSafetyGuard.EnsureSafeTarget(internalSsd, OneGiB));
        Assert.Contains("removable USB", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EnsureSafeTarget_RejectsSystemOrBootDisk()
    {
        var bootUsb = new UsbDiskInfo(1, "WindowsToGo USB", OneGiB * 32, true, true, ['C']);
        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(
            () => UsbSafetyGuard.EnsureSafeTarget(bootUsb, OneGiB));
        Assert.Contains("system/boot", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EnsureSafeTarget_RejectsUndersizedUsbDisk()
    {
        var tinyUsb = new UsbDiskInfo(2, "Old USB", OneGiB / 2, true, false, ['E']);
        InvalidOperationException ex = Assert.Throws<InvalidOperationException>(
            () => UsbSafetyGuard.EnsureSafeTarget(tinyUsb, OneGiB));
        Assert.Contains("smaller than the ISO", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EnsureSafeTarget_AllowsSafeRemovableUsbDisk()
    {
        var safeUsb = new UsbDiskInfo(2, "SanDisk Ultra", OneGiB * 16, true, false, ['E']);
        UsbSafetyGuard.EnsureSafeTarget(safeUsb, OneGiB);
    }

    [Fact]
    public void Catalog_EnglishAndDutchKeysHaveExactParity()
    {
        string[] enKeys = Catalog.EnglishKeys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        string[] nlKeys = Catalog.DutchKeys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        Assert.Equal(enKeys, nlKeys);
    }
}
