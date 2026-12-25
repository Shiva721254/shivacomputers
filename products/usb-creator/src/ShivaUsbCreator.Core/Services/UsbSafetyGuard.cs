using ShivaUsbCreator.Core.Models;

namespace ShivaUsbCreator.Core.Services;

public static class UsbSafetyGuard
{
    public static void EnsureSafeTarget(UsbDiskInfo disk, long requiredBytes)
    {
        ArgumentNullException.ThrowIfNull(disk);
        if (disk.DiskNumber < 0)
        {
            throw new InvalidOperationException("Invalid disk number.");
        }

        if (!disk.IsRemovableUsb)
        {
            throw new InvalidOperationException(
                $"Refusing to write to Disk {disk.DiskNumber} ({disk.Model}): only removable USB disks are allowed.");
        }

        if (disk.IsSystemOrBootDisk)
        {
            throw new InvalidOperationException(
                $"Refusing to write to Disk {disk.DiskNumber} ({disk.Model}): system/boot disks are strictly blocked.");
        }

        if (disk.SizeBytes < requiredBytes)
        {
            throw new InvalidOperationException(
                $"Disk {disk.DiskNumber} ({disk.SizeBytes} bytes) is smaller than the ISO ({requiredBytes} bytes).");
        }
    }
}
