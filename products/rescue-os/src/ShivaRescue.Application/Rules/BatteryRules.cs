using System.Globalization;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Domain;

namespace ShivaRescue.Application.Rules;

/// <summary>Battery wear thresholds. One definition for every platform.</summary>
public static class BatteryRules
{
    public const double PassThreshold = 80;
    public const double DegradedThreshold = 50;

    public static IReadOnlyList<Finding> Assess(IReadOnlyList<BatteryInfo> batteries, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(batteries);
        if (batteries.Count == 0)
        {
            return [new Finding("hardware.battery", FindingStatus.Info, "No battery found (desktop, or battery removed)") { CollectedAt = now }];
        }

        return [.. batteries.Select(b => Assess(b, now))];
    }

    public static Finding Assess(BatteryInfo battery, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(battery);
        var evidence = new Dictionary<string, string>();
        void Add(string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                evidence[key] = value;
            }
        }

        Add("manufacturer", battery.Manufacturer);
        Add("model", battery.Model);
        Add("technology", battery.Technology);
        Add("cycleCount", battery.CycleCount?.ToString(CultureInfo.InvariantCulture));

        if (battery.FullCapacity is not { } full || battery.DesignCapacity is not { } design || design <= 0)
        {
            return new Finding("hardware.battery", FindingStatus.Info, "Battery present; capacity not reported by firmware", battery.Name)
            {
                Evidence = evidence,
                CollectedAt = now,
            };
        }

        var health = Math.Round(100d * full / design, 0);
        evidence["fullCapacity"] = full.ToString(CultureInfo.InvariantCulture);
        evidence["designCapacity"] = design.ToString(CultureInfo.InvariantCulture);
        evidence["healthPercent"] = health.ToString(CultureInfo.InvariantCulture);

        var status = health >= PassThreshold ? FindingStatus.Pass
            : health >= DegradedThreshold ? FindingStatus.Info
            : FindingStatus.Degraded;
        var summary = string.Create(CultureInfo.InvariantCulture, $"{health:0}% of design capacity");
        if (status == FindingStatus.Degraded)
        {
            summary += "; replacement advised";
        }

        return new Finding("hardware.battery", status, summary, battery.Name) { Evidence = evidence, CollectedAt = now };
    }
}
