using System.Text;
using ShivaRescue.Core;
using ShivaRescue.Domain;

namespace ShivaRescue.Linux.Checks;

/// <summary>
/// Detects whether the firmware carries an embedded OEM Windows product key (ACPI MSDM table).
/// The full key never leaves this class: only its presence and last five characters are reported.
/// A key in firmware is not, by itself, proof of licensing rights.
/// </summary>
public sealed class OemLicenseCheck(SystemRoot system, TimeProvider? time = null) : IDiagnosticCheck
{
    public const string MsdmPath = "/sys/firmware/acpi/tables/MSDM";

    // ACPI header (36) + version (4) + reserved (4) + data type (4) + reserved (4) + data length (4) = 56.
    private const int KeyOffset = 56;
    private const int KeyLength = 29;

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public string Id => "license.oem";

    public string Title => "OEM licence in firmware";

    public TimeSpan Timeout => TimeSpan.FromSeconds(5);

    public Task<IReadOnlyList<Finding>> RunAsync(CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        Finding finding = system.TryReadBytes(MsdmPath, out var table) switch
        {
            ReadOutcome.Missing => new Finding(Id, FindingStatus.Info, "No OEM product key in firmware") { CollectedAt = now },
            ReadOutcome.AccessDenied => new Finding(Id, FindingStatus.Detected, "OEM key table present; run as root to verify the key format") { CollectedAt = now },
            _ => FromTable(table, now),
        };
        Array.Clear(table);
        return Task.FromResult<IReadOnlyList<Finding>>([finding]);
    }

    private Finding FromTable(byte[] table, DateTimeOffset now)
    {
        if (table.Length < KeyOffset + KeyLength || Encoding.ASCII.GetString(table, 0, 4) != "MSDM")
        {
            return new Finding(Id, FindingStatus.Info, "OEM key table present but not in the expected format") { CollectedAt = now };
        }

        var key = Encoding.ASCII.GetString(table, KeyOffset, KeyLength);
        if (!Redactor.IsProductKey(key))
        {
            return new Finding(Id, FindingStatus.Info, "OEM key table present but the key is not in the expected format") { CollectedAt = now };
        }

        var evidence = new Dictionary<string, string>
        {
            ["keyPresent"] = "true",
            ["keySuffix"] = key[^5..],
            ["source"] = "ACPI MSDM",
        };
        return new Finding(Id, FindingStatus.Detected, $"OEM key in firmware (ends in {key[^5..]}); verify the Windows edition and activation")
        {
            Evidence = evidence,
            CollectedAt = now,
        };
    }
}
