using ShivaRescue.Domain;

namespace ShivaRescue.Core;

public sealed record Recommendation(string Id, SafetyClass SafetyClass, string Text, string? Target = null);

/// <summary>
/// Turns findings into ordered advice for the Plan stage. Data protection always comes first:
/// if storage is failing, imaging it is the first recommendation, before any repair.
/// </summary>
public static class RecommendationEngine
{
    public static IReadOnlyList<Recommendation> From(IEnumerable<Finding> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);
        var list = findings.ToList();
        var result = new List<Recommendation>();

        foreach (var disk in list.Where(f => f.Check == "storage.health" && f.Status == FindingStatus.Critical))
        {
            result.Add(new Recommendation(
                "image-failing-disk",
                SafetyClass.CopyOut,
                "Image this disk to encrypted technician storage before any repair. Avoid file-system scans and other extra reads.",
                disk.Target));
        }

        foreach (var disk in list.Where(f => f.Check == "storage.health" && f.Status == FindingStatus.Degraded))
        {
            result.Add(new Recommendation(
                "backup-degraded-disk",
                SafetyClass.CopyOut,
                "Back up the customer's data and discuss replacing this disk.",
                disk.Target));
        }

        if (list.Exists(f => f.Check == "storage.bitlocker"))
        {
            result.Add(new Recommendation(
                "bitlocker-key",
                SafetyClass.Read,
                "Ask the customer for the BitLocker recovery key before any data recovery. Never store the key."));
        }

        if (list.Exists(f => f.Check == "storage.write-protection" && f.Status != FindingStatus.Pass))
        {
            result.Add(new Recommendation(
                "enable-read-only-guard",
                SafetyClass.Read,
                "Customer disks are writable. Enable the read-only guard before continuing."));
        }

        if (list.Exists(f => f.Check == "hardware.memory"))
        {
            result.Add(new Recommendation(
                "memory-test",
                SafetyClass.Read,
                "Run the extended memory test (Memtest86+) from the boot menu if the symptoms include crashes or freezes."));
        }

        if (list.Exists(f => f.Check == "hardware.battery" && f.Status == FindingStatus.Degraded))
        {
            result.Add(new Recommendation(
                "replace-battery",
                SafetyClass.Read,
                "Battery capacity is low. Offer a battery replacement quote."));
        }

        return result;
    }
}
