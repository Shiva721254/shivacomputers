using ShivaRescue.Application.Abstractions;
using ShivaRescue.Domain;

namespace ShivaRescue.Application.Rules;

/// <summary>OEM key findings. A key in firmware is not, by itself, proof of licensing rights.</summary>
public static class LicensingRules
{
    public static Finding Assess(OemKeyInfo info, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(info);
        const string check = "license.oem";

        if (!info.Present)
        {
            return new Finding(check, FindingStatus.Info, "No OEM product key in firmware") { CollectedAt = now };
        }

        if (!info.Readable)
        {
            return new Finding(check, FindingStatus.Detected, "OEM key table present; run as root to verify the key format") { CollectedAt = now };
        }

        if (info.KeySuffix is not { Length: 5 } suffix)
        {
            return new Finding(check, FindingStatus.Info, "OEM key table present but the key is not in the expected format") { CollectedAt = now };
        }

        return new Finding(check, FindingStatus.Detected, $"OEM key in firmware (ends in {suffix}); verify the Windows edition and activation")
        {
            Evidence = new Dictionary<string, string> { ["keyPresent"] = "true", ["keySuffix"] = suffix, ["source"] = info.Source },
            CollectedAt = now,
        };
    }
}
