using System.Globalization;
using ShivaRescue.Core;
using ShivaRescue.Domain;

namespace ShivaRescue.Linux.Checks;

/// <summary>
/// Lists customer disks, their partitions and file systems, flags BitLocker volumes,
/// and verifies that the kernel has customer disks set to read-only (ADR-07).
/// </summary>
public sealed class StorageInventoryCheck(BlockDeviceReader reader, SerialHasher hasher, TimeProvider? time = null) : IDiagnosticCheck
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public string Id => "storage.inventory";

    public string Title => "Disks and partitions";

    public TimeSpan Timeout => TimeSpan.FromSeconds(30);

    public async Task<IReadOnlyList<Finding>> RunAsync(CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var disks = await reader.ReadDisksAsync(cancellationToken);
        var findings = new List<Finding>();

        foreach (var disk in disks)
        {
            if (BlockDeviceReader.IsRescueMedium(disk))
            {
                continue; // our own boot medium is not a customer disk
            }

            findings.Add(Describe(disk, now));
            findings.Add(WriteProtection(disk, now));
            findings.AddRange(disk.SelfAndDescendants()
                .Where(d => string.Equals(d.FileSystem, "BitLocker", StringComparison.OrdinalIgnoreCase))
                .Select(d => new Finding("storage.bitlocker", FindingStatus.Info, $"BitLocker-protected volume {d.Name}; the recovery key is needed to read its data", d.Name)
                {
                    Evidence = new Dictionary<string, string> { ["disk"] = disk.Name, ["sizeBytes"] = d.SizeBytes.ToString(CultureInfo.InvariantCulture) },
                    CollectedAt = now,
                }));
        }

        if (findings.Count == 0)
        {
            findings.Add(new Finding(Id, FindingStatus.Info, "No internal disks found; check the storage mode (Intel VMD/RST) in the firmware") { CollectedAt = now });
        }

        return findings;
    }

    private Finding Describe(BlockDevice disk, DateTimeOffset now)
    {
        var partitions = disk.Children.Where(c => c.Type == "part").ToList();
        var parts = new List<string> { FormatSize(disk.SizeBytes) };
        if (disk.Transport is not null)
        {
            parts.Add(disk.Transport.ToUpperInvariant());
        }

        parts.Add(disk.PartitionTable?.ToUpperInvariant() ?? "no partition table");
        parts.Add(partitions.Count == 1 ? "1 partition" : $"{partitions.Count} partitions");

        var evidence = new Dictionary<string, string>
        {
            ["path"] = disk.Path,
            ["sizeBytes"] = disk.SizeBytes.ToString(CultureInfo.InvariantCulture),
            ["removable"] = disk.Removable ? "true" : "false",
            ["fileSystems"] = string.Join(",", partitions.Select(p => p.FileSystem ?? "unknown")),
        };
        if (disk.Model is not null)
        {
            evidence["model"] = disk.Model;
        }

        if (disk.Transport is not null)
        {
            evidence["transport"] = disk.Transport;
        }

        if (hasher.Hash(disk.Serial) is { } serialHash)
        {
            evidence["serialHash"] = serialHash;
        }

        var name = disk.Model ?? "Disk";
        return new Finding(Id, FindingStatus.Info, $"{name} · {string.Join(" · ", parts)}", disk.Name) { Evidence = evidence, CollectedAt = now };
    }

    private static Finding WriteProtection(BlockDevice disk, DateTimeOffset now)
    {
        var writable = disk.SelfAndDescendants().Where(d => !d.ReadOnly).Select(d => d.Name).ToList();
        return writable.Count == 0
            ? new Finding("storage.write-protection", FindingStatus.Pass, "Read-only at kernel level", disk.Name) { CollectedAt = now }
            : new Finding("storage.write-protection", FindingStatus.Degraded, "Writable: the read-only guard is not active for this disk", disk.Name)
            {
                Evidence = new Dictionary<string, string> { ["writable"] = string.Join(",", writable) },
                CollectedAt = now,
            };
    }

    public static string FormatSize(long bytes)
    {
        // Disk vendors use decimal units; so do customers when they read the label.
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double size = bytes;
        var unit = 0;
        while (size >= 1000 && unit < units.Length - 1)
        {
            size /= 1000;
            unit++;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{(size >= 100 ? Math.Round(size) : Math.Round(size, 1))} {units[unit]}");
    }
}
