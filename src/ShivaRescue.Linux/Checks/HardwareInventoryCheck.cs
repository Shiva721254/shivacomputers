using System.Globalization;
using ShivaRescue.Core;
using ShivaRescue.Domain;

namespace ShivaRescue.Linux.Checks;

/// <summary>System, processor, memory and graphics inventory from sysfs and procfs. Needs no external tools.</summary>
public sealed class HardwareInventoryCheck(SystemRoot system, SerialHasher hasher, TimeProvider? time = null) : IDiagnosticCheck
{
    private static readonly Dictionary<string, string> GpuVendors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["0x8086"] = "Intel",
        ["0x1002"] = "AMD",
        ["0x10de"] = "NVIDIA",
        ["0x1414"] = "Microsoft (virtual)",
        ["0x15ad"] = "VMware (virtual)",
        ["0x1234"] = "QEMU (virtual)",
        ["0x1af4"] = "VirtIO (virtual)",
    };

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public string Id => "hardware.inventory";

    public string Title => "Hardware inventory";

    public TimeSpan Timeout => TimeSpan.FromSeconds(20);

    public Task<IReadOnlyList<Finding>> RunAsync(CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        IReadOnlyList<Finding> findings = [System(now), Processor(now), Memory(now), .. Graphics(now)];
        return Task.FromResult(findings);
    }

    private Finding System(DateTimeOffset now)
    {
        string? Dmi(string name) => system.ReadText("/sys/class/dmi/id/" + name);

        var vendor = Dmi("sys_vendor");
        var product = Dmi("product_name");
        var evidence = new Dictionary<string, string>();
        Add(evidence, "manufacturer", vendor);
        Add(evidence, "model", product);
        Add(evidence, "version", Dmi("product_version"));
        Add(evidence, "boardVendor", Dmi("board_vendor"));
        Add(evidence, "boardModel", Dmi("board_name"));
        Add(evidence, "firmwareVendor", Dmi("bios_vendor"));
        Add(evidence, "firmwareVersion", Dmi("bios_version"));
        Add(evidence, "firmwareDate", Dmi("bios_date"));
        Add(evidence, "serialHash", hasher.Hash(Dmi("product_serial")));

        var name = string.Join(' ', new[] { vendor, product }.Where(s => s is not null));
        var summary = name.Length > 0 ? name : "System manufacturer and model not reported by firmware";
        if (evidence.TryGetValue("firmwareVersion", out var fw))
        {
            summary += $" · firmware {fw}";
        }

        return new Finding("hardware.system", FindingStatus.Info, summary) { Evidence = evidence, CollectedAt = now };
    }

    private Finding Processor(DateTimeOffset now)
    {
        var cpuinfo = system.ReadText("/proc/cpuinfo") ?? string.Empty;
        var lines = cpuinfo.Split('\n');
        var model = lines.FirstOrDefault(l => l.StartsWith("model name", StringComparison.Ordinal))?.Split(':', 2)[1].Trim();
        var threads = lines.Count(l => l.StartsWith("processor", StringComparison.Ordinal));

        if (model is null)
        {
            return new Finding("hardware.cpu", FindingStatus.Error, "Processor could not be identified") { CollectedAt = now };
        }

        var evidence = new Dictionary<string, string>
        {
            ["model"] = model,
            ["logicalProcessors"] = threads.ToString(CultureInfo.InvariantCulture),
        };
        return new Finding("hardware.cpu", FindingStatus.Pass, $"{model} · {threads} threads") { Evidence = evidence, CollectedAt = now };
    }

    private Finding Memory(DateTimeOffset now)
    {
        var meminfo = system.ReadText("/proc/meminfo") ?? string.Empty;
        var line = meminfo.Split('\n').FirstOrDefault(l => l.StartsWith("MemTotal:", StringComparison.Ordinal));
        var kib = line is null ? 0 : long.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1], CultureInfo.InvariantCulture);
        if (kib == 0)
        {
            return new Finding("hardware.memory", FindingStatus.Error, "Installed memory could not be read") { CollectedAt = now };
        }

        // MemTotal excludes firmware-reserved memory; round up to the installed size most people recognise.
        var gib = kib / 1024d / 1024d;
        var rounded = gib > 3 ? Math.Ceiling(gib / 2) * 2 : Math.Round(gib, 1);
        var evidence = new Dictionary<string, string>
        {
            ["memTotalKiB"] = kib.ToString(CultureInfo.InvariantCulture),
            ["estimatedInstalledGB"] = rounded.ToString(CultureInfo.InvariantCulture),
        };
        var summary = string.Create(CultureInfo.InvariantCulture, $"{rounded:0.#} GB detected; run the extended test to verify");
        return new Finding("hardware.memory", FindingStatus.Info, summary) { Evidence = evidence, CollectedAt = now };
    }

    private IEnumerable<Finding> Graphics(DateTimeOffset now)
    {
        foreach (var device in system.ListDirectories("/sys/bus/pci/devices"))
        {
            var basePath = "/sys/bus/pci/devices/" + device;
            var cls = system.ReadText(basePath + "/class");
            if (cls is null || !cls.StartsWith("0x03", StringComparison.Ordinal))
            {
                continue;
            }

            var vendorId = system.ReadText(basePath + "/vendor") ?? "?";
            var deviceId = system.ReadText(basePath + "/device") ?? "?";
            var vendor = GpuVendors.GetValueOrDefault(vendorId, "Unknown vendor");
            var evidence = new Dictionary<string, string>
            {
                ["pciAddress"] = device,
                ["vendorId"] = vendorId,
                ["deviceId"] = deviceId,
            };
            yield return new Finding("hardware.gpu", FindingStatus.Pass, $"{vendor} graphics ({vendorId[2..]}:{deviceId[2..]})", device)
            {
                Evidence = evidence,
                CollectedAt = now,
            };
        }
    }

    private static void Add(Dictionary<string, string> evidence, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            evidence[key] = value;
        }
    }
}
