using System.Globalization;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Domain;

namespace ShivaRescue.Application.Rules;

/// <summary>Turns a hardware inventory into findings. Platform-independent.</summary>
public static class HardwareRules
{
    private static readonly Dictionary<string, string> GpuVendors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["8086"] = "Intel",
        ["1002"] = "AMD",
        ["10de"] = "NVIDIA",
        ["1414"] = "Microsoft (virtual)",
        ["15ad"] = "VMware (virtual)",
        ["1234"] = "QEMU (virtual)",
        ["1af4"] = "VirtIO (virtual)",
    };

    public static IReadOnlyList<Finding> Assess(HardwareInventory inventory, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        List<Finding> findings = [System(inventory.System, now), Processor(inventory.Processor, now), Memory(inventory.MemoryTotalKiB, now)];
        findings.AddRange(inventory.Graphics.Select(g => Graphics(g, now)));
        return findings;
    }

    /// <summary>Estimates installed memory from the OS-visible total (firmware reserves part of it).</summary>
    public static double EstimateInstalledGb(long totalKiB)
    {
        var gib = totalKiB / 1024d / 1024d;
        return gib > 3 ? Math.Ceiling(gib / 2) * 2 : Math.Round(gib, 1);
    }

    private static Finding System(SystemIdentity s, DateTimeOffset now)
    {
        var evidence = new Dictionary<string, string>();
        Add(evidence, "manufacturer", s.Manufacturer);
        Add(evidence, "model", s.Model);
        Add(evidence, "version", s.Version);
        Add(evidence, "boardVendor", s.BoardVendor);
        Add(evidence, "boardModel", s.BoardModel);
        Add(evidence, "firmwareVendor", s.FirmwareVendor);
        Add(evidence, "firmwareVersion", s.FirmwareVersion);
        Add(evidence, "firmwareDate", s.FirmwareDate);
        Add(evidence, "serialHash", s.SerialHash);

        var name = string.Join(' ', new[] { s.Manufacturer, s.Model }.Where(v => !string.IsNullOrWhiteSpace(v)));
        var summary = name.Length > 0 ? name : "System manufacturer and model not reported by firmware";
        if (!string.IsNullOrWhiteSpace(s.FirmwareVersion))
        {
            summary += $" · firmware {s.FirmwareVersion}";
        }

        return new Finding("hardware.system", FindingStatus.Info, summary) { Evidence = evidence, CollectedAt = now };
    }

    private static Finding Processor(ProcessorInfo? cpu, DateTimeOffset now)
    {
        if (cpu is null)
        {
            return new Finding("hardware.cpu", FindingStatus.Error, "Processor could not be identified") { CollectedAt = now };
        }

        return new Finding("hardware.cpu", FindingStatus.Pass, $"{cpu.Model} · {cpu.LogicalProcessors} threads")
        {
            Evidence = new Dictionary<string, string>
            {
                ["model"] = cpu.Model,
                ["logicalProcessors"] = cpu.LogicalProcessors.ToString(CultureInfo.InvariantCulture),
            },
            CollectedAt = now,
        };
    }

    private static Finding Memory(long? totalKiB, DateTimeOffset now)
    {
        if (totalKiB is null or <= 0)
        {
            return new Finding("hardware.memory", FindingStatus.Error, "Installed memory could not be read") { CollectedAt = now };
        }

        var gb = EstimateInstalledGb(totalKiB.Value);
        return new Finding("hardware.memory", FindingStatus.Info, string.Create(CultureInfo.InvariantCulture, $"{gb:0.#} GB detected; run the extended test to verify"))
        {
            Evidence = new Dictionary<string, string>
            {
                ["memTotalKiB"] = totalKiB.Value.ToString(CultureInfo.InvariantCulture),
                ["estimatedInstalledGB"] = gb.ToString(CultureInfo.InvariantCulture),
            },
            CollectedAt = now,
        };
    }

    private static Finding Graphics(GraphicsAdapter g, DateTimeOffset now)
    {
        var vendorId = Strip(g.VendorId);
        var deviceId = Strip(g.DeviceId);
        var vendor = GpuVendors.GetValueOrDefault(vendorId, "Unknown vendor");
        return new Finding("hardware.gpu", FindingStatus.Pass, $"{vendor} graphics ({vendorId}:{deviceId})", g.Address)
        {
            Evidence = new Dictionary<string, string> { ["address"] = g.Address, ["vendorId"] = vendorId, ["deviceId"] = deviceId },
            CollectedAt = now,
        };
    }

    private static string Strip(string id) => id.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? id[2..].ToLowerInvariant() : id.ToLowerInvariant();

    private static void Add(Dictionary<string, string> evidence, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            evidence[key] = value.Trim();
        }
    }
}
