using System.Security.Cryptography;
using System.Text.Json;

namespace ShivaRescue.Application.Backup;

public interface IReadOnlyBackupEngine
{
    Task<BackupResult> CopyVerifiedAsync(BackupRequest request, CancellationToken ct);
}

/// <summary>
/// Strictly read-only customer data backup engine.
/// Never writes to the customer source tree; verifies every copied file with SHA-256 read-back.
/// </summary>
public sealed class ReadOnlyBackupEngine : IReadOnlyBackupEngine
{
    private const string ManifestSchema = "shiva.rescue.backup-manifest/1.0";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly Func<DateTimeOffset> clock;

    public ReadOnlyBackupEngine(Func<DateTimeOffset>? clock = null)
    {
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public async Task<BackupResult> CopyVerifiedAsync(BackupRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.CustomerConsentRecorded)
            return BackupResult.Fail("Customer consent must be recorded before copying data.");
        if (string.IsNullOrWhiteSpace(request.JobNumber))
            return BackupResult.Fail("Job number is required for backup auditability.");
        return await ExecuteCopyAsync(request, ct).ConfigureAwait(false);
    }

    private async Task<BackupResult> ExecuteCopyAsync(BackupRequest request, CancellationToken ct)
    {
        var (srcRoot, dstRoot) = BackupPathGuard.EnsureIsolated(request.CustomerSourceRoot, request.TechnicianDestinationRoot);
        Directory.CreateDirectory(dstRoot);
        var files = new List<BackedUpFileRecord>();
        var skipped = new List<string>();
        await CopyDirectoryAsync(srcRoot, srcRoot, dstRoot, files, skipped, ct).ConfigureAwait(false);
        var manifest = new BackupManifest(
            ManifestSchema, request.JobNumber.Trim(), clock(),
            files.Count, files.Sum(f => f.SizeBytes), files, skipped);
        var manifestPath = WriteManifest(dstRoot, manifest);
        return BackupResult.Ok(manifest, manifestPath);
    }

    private static async Task CopyDirectoryAsync(
        string srcRoot, string currentDir, string dstRoot,
        List<BackedUpFileRecord> files, List<string> skipped, CancellationToken ct)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(currentDir))
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(srcRoot, entry);
            if (BackupPathGuard.IsReparsePoint(entry)) { skipped.Add($"symlink:{rel}"); continue; }
            if (Directory.Exists(entry))
                await CopyDirectoryAsync(srcRoot, entry, dstRoot, files, skipped, ct).ConfigureAwait(false);
            else
                files.Add(await CopyAndVerifyFileAsync(entry, rel, dstRoot, ct).ConfigureAwait(false));
        }
    }

    private static async Task<BackedUpFileRecord> CopyAndVerifyFileAsync(
        string sourceFile, string relativePath, string dstRoot, CancellationToken ct)
    {
        var destFile = BackupPathGuard.SafeDestinationFile(dstRoot, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(destFile)!);
        var (size, sourceSha) = await CopyReadOnlyAsync(sourceFile, destFile, ct).ConfigureAwait(false);
        var destSha = await HashFileAsync(destFile, ct).ConfigureAwait(false);
        if (!string.Equals(sourceSha, destSha, StringComparison.Ordinal))
            throw new IOException($"SHA-256 read-back verification failed for '{relativePath}'.");
        return new BackedUpFileRecord(relativePath.Replace('\\', '/'), size, destSha);
    }

    private static async Task<(long Size, string Sha256)> CopyReadOnlyAsync(string src, string dst, CancellationToken ct)
    {
        using var input = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536, useAsync: true);
        using var output = new FileStream(dst, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, useAsync: true);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[65536];
        long total = 0;
        int read;
        while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            sha.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            total += read;
        }
        await output.FlushAsync(ct).ConfigureAwait(false);
        return (total, Convert.ToHexStringLower(sha.GetHashAndReset()));
    }

    private static async Task<string> HashFileAsync(string path, CancellationToken ct)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
        var hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        return Convert.ToHexStringLower(hash);
    }

    private static string WriteManifest(string dstRoot, BackupManifest manifest)
    {
        var path = Path.Combine(dstRoot, "backup-manifest.json");
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(manifest, JsonOptions));
        File.Move(temp, path, overwrite: true);
        return path;
    }
}
