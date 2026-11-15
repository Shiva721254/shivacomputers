using System.Globalization;
using ShivaRescue.Core;
using ShivaRescue.Domain;

namespace ShivaRescue.Linux.Checks;

/// <summary>Battery wear: current full capacity compared with the design capacity.</summary>
public sealed class BatteryCheck(SystemRoot system, TimeProvider? time = null) : IDiagnosticCheck
{
    public const double PassThreshold = 80;
    public const double DegradedThreshold = 50;

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public string Id => "hardware.battery";

    public string Title => "Battery health";

    public TimeSpan Timeout => TimeSpan.FromSeconds(10);

    public Task<IReadOnlyList<Finding>> RunAsync(CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var findings = new List<Finding>();

        foreach (var supply in system.ListDirectories("/sys/class/power_supply"))
        {
            var basePath = "/sys/class/power_supply/" + supply;
            if (!string.Equals(system.ReadText(basePath + "/type"), "Battery", StringComparison.Ordinal)
                || string.Equals(system.ReadText(basePath + "/scope"), "Device", StringComparison.Ordinal))
            {
                continue; // skip mains adapters and peripheral batteries (mice, keyboards)
            }

            findings.Add(Assess(supply, basePath, now));
        }

        if (findings.Count == 0)
        {
            findings.Add(new Finding(Id, FindingStatus.Info, "No battery found (desktop, or battery removed)") { CollectedAt = now });
        }

        return Task.FromResult<IReadOnlyList<Finding>>(findings);
    }

    private Finding Assess(string name, string basePath, DateTimeOffset now)
    {
        // Drivers report either energy (µWh) or charge (µAh); the ratio is the same.
        var full = system.ReadLong(basePath + "/energy_full") ?? system.ReadLong(basePath + "/charge_full");
        var design = system.ReadLong(basePath + "/energy_full_design") ?? system.ReadLong(basePath + "/charge_full_design");

        var evidence = new Dictionary<string, string>();
        void Add(string key, string? value)
        {
            if (value is not null)
            {
                evidence[key] = value;
            }
        }

        Add("manufacturer", system.ReadText(basePath + "/manufacturer"));
        Add("model", system.ReadText(basePath + "/model_name"));
        Add("technology", system.ReadText(basePath + "/technology"));
        Add("cycleCount", system.ReadText(basePath + "/cycle_count"));
        Add("chargeStatus", system.ReadText(basePath + "/status"));

        if (full is null || design is null || design <= 0)
        {
            return new Finding(Id, FindingStatus.Info, "Battery present; capacity not reported by firmware", name) { Evidence = evidence, CollectedAt = now };
        }

        var health = Math.Round(100d * full.Value / design.Value, 0);
        evidence["fullCapacity"] = full.Value.ToString(CultureInfo.InvariantCulture);
        evidence["designCapacity"] = design.Value.ToString(CultureInfo.InvariantCulture);
        evidence["healthPercent"] = health.ToString(CultureInfo.InvariantCulture);

        var status = health >= PassThreshold ? FindingStatus.Pass
            : health >= DegradedThreshold ? FindingStatus.Info
            : FindingStatus.Degraded;
        var summary = string.Create(CultureInfo.InvariantCulture, $"{health:0}% of design capacity");
        if (status == FindingStatus.Degraded)
        {
            summary += "; replacement advised";
        }

        return new Finding(Id, status, summary, name) { Evidence = evidence, CollectedAt = now };
    }
}
