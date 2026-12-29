namespace ShivaRescue.Application.Backup;

/// <summary>Consent-gated request to copy customer files read-only onto a separate technician backup drive.</summary>
public sealed record BackupRequest(
    string JobNumber,
    string CustomerSourceRoot,
    string TechnicianDestinationRoot,
    bool CustomerConsentRecorded);

/// <summary>One verified file entry recorded in the technician backup manifest.</summary>
public sealed record BackedUpFileRecord(
    string RelativePath,
    long SizeBytes,
    string Sha256);

/// <summary>Auditable manifest written exclusively to the technician backup destination.</summary>
public sealed record BackupManifest(
    string Schema,
    string JobNumber,
    DateTimeOffset CompletedAtUtc,
    int FilesCopied,
    long TotalBytesCopied,
    IReadOnlyList<BackedUpFileRecord> Files,
    IReadOnlyList<string> SkippedEntries);

/// <summary>Result of a read-only customer data backup run.</summary>
public sealed record BackupResult(
    bool Succeeded,
    string? Error,
    BackupManifest? Manifest,
    string? ManifestPath)
{
    public static BackupResult Ok(BackupManifest manifest, string manifestPath) =>
        new(true, null, manifest, manifestPath);

    public static BackupResult Fail(string error) =>
        new(false, error, null, null);
}
