using System.Globalization;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Domain;

namespace ShivaRescue.Application.Rules;

/// <summary>
/// Storage judgments: disk descriptions, write protection, encryption and drive health.
/// The thresholds here apply to every adapter, so a Windows and a Linux scan of the same disk agree.
/// </summary>
public static class StorageRules
{
    private static readonly (int Bit, string Meaning)[] NvmeWarnings =
    [
        (0x01, "available spare below threshold"),
        (0x02, "temperature outside safe range"),
        (0x04, "reliability degraded by media errors"),
        (0x08, "drive switched to read-only mode"),
        (0x10, "volatile memory backup failed"),
        (0x20, "persistent memory region read-only"),
    ];

    public static IEnumerable<StorageDevice> CustomerDisks(IEnumerable<StorageDevice> devices) => devices.Where(d => !d.IsRescueMedium);

    public static IReadOnlyList<Finding> AssessInventory(IReadOnlyList<StorageDevice> devices, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(devices);
        var findings = new List<Finding>();
        foreach (var disk in CustomerDisks(devices))
        {
            findings.Add(Describe(disk, now));
            findings.Add(WriteProtection(disk, now));
        }

        if (findings.Count == 0)
        {
            findings.Add(new Finding("storage.inventory", FindingStatus.Info, "No internal disks found; check the storage mode (Intel VMD/RST) in the firmware") { CollectedAt = now });
        }

        return findings;
    }

    public static IReadOnlyList<Finding> AssessEncryption(IReadOnlyList<StorageDevice> devices, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(devices);
        var findings = CustomerDisks(devices)
            .SelectMany(d => d.Partitions.Where(p => p.Encryption == VolumeEncryption.BitLocker).Select(p => (Disk: d, Part: p)))
            .Select(x => new Finding("storage.bitlocker", FindingStatus.Info, $"BitLocker-protected volume {x.Part.Name}; the recovery key is needed to read its data", x.Part.Name)
            {
                Evidence = new Dictionary<string, string> { ["disk"] = x.Disk.Name, ["sizeBytes"] = x.Part.SizeBytes.ToString(CultureInfo.InvariantCulture) },
                CollectedAt = now,
            })
            .ToList();

        if (findings.Count == 0)
        {
            findings.Add(new Finding("storage.bitlocker", FindingStatus.Pass, "No BitLocker-protected volumes") { CollectedAt = now });
        }

        return findings;
    }

    public static IReadOnlyList<Finding> AssessHealth(StorageHealthReport report, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(report);
        return [.. report.Devices.Select(d => AssessHealth(d, now))];
    }

    public static Finding AssessHealth(DeviceHealth health, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(health);
        const string check = "storage.health";
        var disk = health.Device.Name;

        if (health.Status != CapabilityStatus.Supported || health.Metrics is null)
        {
            return new Finding(check, FindingStatus.Error, "Health data not available: " + (health.Reason ?? health.Status.ToString()), disk) { CollectedAt = now };
        }

        var m = health.Metrics;
        var evidence = Evidence(m);
        var problems = new List<string>();
        var status = FindingStatus.Pass;
        void Raise(FindingStatus level, string problem)
        {
            problems.Add(problem);
            if (level > status)
            {
                status = level;
            }
        }

        if (m.OverallPassed == false)
        {
            Raise(FindingStatus.Critical, "drive reports failing health status");
        }

        foreach (var (bit, meaning) in NvmeWarnings)
        {
            if (((m.NvmeCriticalWarning ?? 0) & bit) != 0)
            {
                Raise(FindingStatus.Critical, "NVMe critical warning: " + meaning);
            }
        }

        if (m.PercentageUsed >= 100)
        {
            Raise(FindingStatus.Degraded, string.Create(CultureInfo.InvariantCulture, $"rated endurance used up ({m.PercentageUsed}%)"));
        }

        if (m.MediaErrors > 0)
        {
            Raise(FindingStatus.Degraded, string.Create(CultureInfo.InvariantCulture, $"{m.MediaErrors} media errors logged"));
        }

        var unreadable = (m.PendingSectors ?? 0) + (m.OfflineUncorrectable ?? 0);
        if (unreadable > 0)
        {
            Raise(FindingStatus.Critical, string.Create(CultureInfo.InvariantCulture, $"{unreadable} unreadable sectors"));
        }

        if (m.ReallocatedSectors > 0)
        {
            Raise(FindingStatus.Degraded, string.Create(CultureInfo.InvariantCulture, $"{m.ReallocatedSectors} reallocated sectors"));
        }

        if (m.ReportedUncorrectable > 0)
        {
            Raise(FindingStatus.Degraded, string.Create(CultureInfo.InvariantCulture, $"{m.ReportedUncorrectable} uncorrectable errors reported"));
        }

        if (m.OverallPassed is null && problems.Count == 0 && m.NvmeCriticalWarning is null && m.ReallocatedSectors is null)
        {
            return new Finding(check, FindingStatus.Info, "Drive does not report health data", disk) { Evidence = evidence, CollectedAt = now };
        }

        // SMART data is evidence, not a guarantee of remaining lifetime; the wording stays factual.
        var summary = problems.Count > 0 ? Capitalize(string.Join("; ", problems.Distinct())) : "No health problems reported" + Detail(m);
        return new Finding(check, status, summary, disk) { Evidence = evidence, CollectedAt = now };
    }

    public static string FormatSize(long bytes)
    {
        // Disk vendors use decimal units, and so do customers when they read the label.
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

    private static Finding Describe(StorageDevice disk, DateTimeOffset now)
    {
        var parts = new List<string> { FormatSize(disk.SizeBytes) };
        if (disk.Transport is not null)
        {
            parts.Add(disk.Transport.ToUpperInvariant());
        }

        parts.Add(disk.PartitionTable?.ToUpperInvariant() ?? "no partition table");
        parts.Add(disk.Partitions.Count == 1 ? "1 partition" : $"{disk.Partitions.Count} partitions");

        var evidence = new Dictionary<string, string>
        {
            ["path"] = disk.Path,
            ["sizeBytes"] = disk.SizeBytes.ToString(CultureInfo.InvariantCulture),
            ["removable"] = disk.Removable ? "true" : "false",
            ["fileSystems"] = string.Join(",", disk.Partitions.Select(p => p.FileSystem ?? "unknown")),
        };
        if (disk.Model is not null)
        {
            evidence["model"] = disk.Model;
        }

        if (disk.Transport is not null)
        {
            evidence["transport"] = disk.Transport;
        }

        if (disk.SerialHash is not null)
        {
            evidence["serialHash"] = disk.SerialHash;
        }

        return new Finding("storage.inventory", FindingStatus.Info, $"{disk.Model ?? "Disk"} · {string.Join(" · ", parts)}", disk.Name) { Evidence = evidence, CollectedAt = now };
    }

    private static Finding WriteProtection(StorageDevice disk, DateTimeOffset now)
    {
        var writable = new List<string>();
        if (!disk.ReadOnly)
        {
            writable.Add(disk.Name);
        }

        writable.AddRange(disk.Partitions.Where(p => !p.ReadOnly).Select(p => p.Name));

        return writable.Count == 0
            ? new Finding("storage.write-protection", FindingStatus.Pass, "Read-only at kernel level", disk.Name) { CollectedAt = now }
            : new Finding("storage.write-protection", FindingStatus.Degraded, "Writable: the read-only guard is not active for this disk", disk.Name)
            {
                Evidence = new Dictionary<string, string> { ["writable"] = string.Join(",", writable) },
                CollectedAt = now,
            };
    }

    private static Dictionary<string, string> Evidence(DriveHealthMetrics m)
    {
        var e = new Dictionary<string, string> { ["tool"] = m.Tool, ["protocol"] = m.Protocol };
        void Add(string key, object? value)
        {
            if (value is not null)
            {
                e[key] = Convert.ToString(value, CultureInfo.InvariantCulture)!;
            }
        }

        Add("exitCode", m.ToolExitCode);
        Add("model", m.Model);
        Add("firmware", m.Firmware);
        Add("powerOnHours", m.PowerOnHours);
        Add("temperatureC", m.TemperatureC);
        if (m.NvmeCriticalWarning is { } w)
        {
            e["criticalWarning"] = "0x" + w.ToString("x2", CultureInfo.InvariantCulture);
        }

        Add("percentageUsed", m.PercentageUsed);
        Add("availableSpare", m.AvailableSpare);
        Add("availableSpareThreshold", m.AvailableSpareThreshold);
        Add("mediaErrors", m.MediaErrors);
        Add("reallocatedSectors", m.ReallocatedSectors);
        Add("pendingSectors", m.PendingSectors);
        Add("offlineUncorrectable", m.OfflineUncorrectable);
        Add("reportedUncorrectable", m.ReportedUncorrectable);
        return e;
    }

    private static string Detail(DriveHealthMetrics m)
    {
        var parts = new List<string>();
        if (m.PowerOnHours is { } h)
        {
            parts.Add(h.ToString("N0", CultureInfo.InvariantCulture) + " power-on hours");
        }

        if (m.PercentageUsed is { } u)
        {
            parts.Add(u.ToString(CultureInfo.InvariantCulture) + "% endurance used");
        }

        if (m.TemperatureC is { } t)
        {
            parts.Add(t.ToString(CultureInfo.InvariantCulture) + " °C");
        }

        return parts.Count == 0 ? string.Empty : " · " + string.Join(" · ", parts);
    }

    private static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
