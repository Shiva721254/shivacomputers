using ShivaRescue.Core;
using ShivaRescue.Domain;

namespace ShivaRescue.Linux.Checks;

/// <summary>Boot mode (UEFI or legacy), Secure Boot state and TPM version.</summary>
public sealed class FirmwareSecurityCheck(SystemRoot system, TimeProvider? time = null) : IDiagnosticCheck
{
    // EFI global variable GUID; the variable data is 4 attribute bytes followed by 1 value byte.
    public const string SecureBootVariable = "/sys/firmware/efi/efivars/SecureBoot-8be4df61-93ca-11d2-aa0d-00e098032b8c";

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public string Id => "firmware.security";

    public string Title => "Firmware, Secure Boot and TPM";

    public TimeSpan Timeout => TimeSpan.FromSeconds(10);

    public Task<IReadOnlyList<Finding>> RunAsync(CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var uefi = system.Exists("/sys/firmware/efi");

        IReadOnlyList<Finding> findings =
        [
            uefi
                ? new Finding("firmware.bootmode", FindingStatus.Pass, "UEFI boot") { CollectedAt = now }
                : new Finding("firmware.bootmode", FindingStatus.Info, "Legacy (BIOS/CSM) boot; Windows 11 requires UEFI") { CollectedAt = now },
            SecureBoot(uefi, now),
            Tpm(now),
        ];
        return Task.FromResult(findings);
    }

    private Finding SecureBoot(bool uefi, DateTimeOffset now)
    {
        if (!uefi)
        {
            return new Finding("firmware.secureboot", FindingStatus.Info, "Secure Boot not available in legacy boot mode") { CollectedAt = now };
        }

        return system.TryReadBytes(SecureBootVariable, out var data) switch
        {
            ReadOutcome.Ok when data.Length >= 5 && data[4] == 1 =>
                new Finding("firmware.secureboot", FindingStatus.Pass, "Secure Boot enabled") { CollectedAt = now },
            ReadOutcome.Ok when data.Length >= 5 =>
                new Finding("firmware.secureboot", FindingStatus.Info, "Secure Boot disabled") { CollectedAt = now },
            _ => new Finding("firmware.secureboot", FindingStatus.Info, "Secure Boot state not reported by firmware") { CollectedAt = now },
        };
    }

    private Finding Tpm(DateTimeOffset now)
    {
        if (!system.Exists("/sys/class/tpm/tpm0"))
        {
            return new Finding("firmware.tpm", FindingStatus.Info, "No TPM found; it may be disabled in the firmware settings") { CollectedAt = now };
        }

        var major = system.ReadText("/sys/class/tpm/tpm0/tpm_version_major");
        var evidence = new Dictionary<string, string> { ["versionMajor"] = major ?? "unknown" };

        return major switch
        {
            "2" => new Finding("firmware.tpm", FindingStatus.Pass, "TPM 2.0 present") { Evidence = evidence, CollectedAt = now },
            "1" => new Finding("firmware.tpm", FindingStatus.Info, "TPM 1.2 present; Windows 11 requires TPM 2.0") { Evidence = evidence, CollectedAt = now },
            _ => new Finding("firmware.tpm", FindingStatus.Info, "TPM present; version not reported") { Evidence = evidence, CollectedAt = now },
        };
    }
}
