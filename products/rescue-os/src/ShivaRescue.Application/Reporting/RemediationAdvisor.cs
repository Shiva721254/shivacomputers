using ShivaRescue.Domain;

namespace ShivaRescue.Application.Reporting;

/// <summary>
/// Turns findings into ordered advice for the Plan stage. Data protection always comes first:
/// if storage is failing, imaging it is the first recommendation, before any repair.
/// </summary>
public static class RemediationAdvisor
{
    public static IReadOnlyList<Remediation> From(IEnumerable<Finding> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);
        var list = findings.ToList();
        var result = new List<Remediation>();

        result.AddRange(list.Where(f => f.Check == "storage.health" && f.Status == FindingStatus.Critical).Select(f => new Remediation(
            "image-failing-disk",
            SafetyClass.CopyOut,
            "Image this disk to encrypted technician storage before any repair. Avoid file-system scans and other extra reads.",
            f.Target)));

        result.AddRange(list.Where(f => f.Check == "storage.health" && f.Status == FindingStatus.Degraded).Select(f => new Remediation(
            "backup-degraded-disk",
            SafetyClass.CopyOut,
            "Back up the customer's data and discuss replacing this disk.",
            f.Target)));

        if (list.Exists(f => f.Check == "storage.bitlocker" && f.Status != FindingStatus.Pass))
        {
            result.Add(new Remediation("bitlocker-key", SafetyClass.Read, "Ask the customer for the BitLocker recovery key before any data recovery. Never store the key."));
        }

        if (list.Exists(f => f.Check == "storage.write-protection" && f.Status != FindingStatus.Pass))
        {
            result.Add(new Remediation("enable-read-only-guard", SafetyClass.Read, "Customer disks are writable. Enable the read-only guard before continuing."));
        }

        if (list.Exists(f => f.Check == "hardware.memory"))
        {
            result.Add(new Remediation("memory-test", SafetyClass.Read, "Run the extended memory test (Memtest86+) from the boot menu if the symptoms include crashes or freezes."));
        }

        if (list.Exists(f => f.Check == "hardware.battery" && f.Status == FindingStatus.Degraded))
        {
            result.Add(new Remediation("replace-battery", SafetyClass.Read, "Battery capacity is low. Offer a battery replacement quote."));
        }

        return result;
    }
}
