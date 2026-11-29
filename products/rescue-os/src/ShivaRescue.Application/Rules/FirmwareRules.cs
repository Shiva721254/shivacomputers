using ShivaRescue.Application.Abstractions;
using ShivaRescue.Domain;

namespace ShivaRescue.Application.Rules;

/// <summary>Boot mode, Secure Boot and TPM findings, judged against Windows 11 requirements.</summary>
public static class FirmwareRules
{
    public static IReadOnlyList<Finding> Assess(FirmwareSecurityInfo info, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(info);

        var bootMode = info.BootMode == BootMode.Uefi
            ? new Finding("firmware.bootmode", FindingStatus.Pass, "UEFI boot") { CollectedAt = now }
            : new Finding("firmware.bootmode", FindingStatus.Info, "Legacy (BIOS/CSM) boot; Windows 11 requires UEFI") { CollectedAt = now };

        var secureBoot = (info.BootMode, info.SecureBootEnabled) switch
        {
            (BootMode.Legacy, _) => new Finding("firmware.secureboot", FindingStatus.Info, "Secure Boot not available in legacy boot mode"),
            (_, true) => new Finding("firmware.secureboot", FindingStatus.Pass, "Secure Boot enabled"),
            (_, false) => new Finding("firmware.secureboot", FindingStatus.Info, "Secure Boot disabled"),
            _ => new Finding("firmware.secureboot", FindingStatus.Info, "Secure Boot state not reported by firmware"),
        };

        var tpm = info.TpmMajorVersion switch
        {
            null => new Finding("firmware.tpm", FindingStatus.Info, "No TPM found; it may be disabled in the firmware settings"),
            2 => new Finding("firmware.tpm", FindingStatus.Pass, "TPM 2.0 present"),
            1 => new Finding("firmware.tpm", FindingStatus.Info, "TPM 1.2 present; Windows 11 requires TPM 2.0"),
            _ => new Finding("firmware.tpm", FindingStatus.Info, "TPM present; version not reported"),
        };

        return [bootMode, secureBoot with { CollectedAt = now }, tpm with { CollectedAt = now }];
    }
}
