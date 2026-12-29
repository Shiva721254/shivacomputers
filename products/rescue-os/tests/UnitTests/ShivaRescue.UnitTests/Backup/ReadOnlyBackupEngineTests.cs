using ShivaRescue.Application.Backup;
using Xunit;

namespace ShivaRescue.UnitTests.Backup;

public sealed class ReadOnlyBackupEngineTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 30, 0, 40, 0, TimeSpan.Zero);

    private static (string Source, string Dest) CreateIsolatedDirs()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), $"shiva-r2-{Guid.NewGuid():N}");
        var src = Path.Combine(baseDir, "customer-disk");
        var dst = Path.Combine(baseDir, "tech-backup");
        Directory.CreateDirectory(src);
        return (src, dst);
    }

    [Fact]
    public async Task RefusesBackupWithoutRecordedConsent()
    {
        var (src, dst) = CreateIsolatedDirs();
        try
        {
            var result = await new ReadOnlyBackupEngine(() => FixedNow)
                .CopyVerifiedAsync(new BackupRequest("SC-2026-0001", src, dst, CustomerConsentRecorded: false), CancellationToken.None);
            Assert.False(result.Succeeded);
            Assert.False(Directory.Exists(dst));
        }
        finally { Directory.Delete(Path.GetDirectoryName(src)!, recursive: true); }
    }

    [Fact]
    public async Task RefusesOverlappingSourceAndDestination()
    {
        var (src, _) = CreateIsolatedDirs();
        try
        {
            var nested = Path.Combine(src, "backup-inside-customer");
            var req = new BackupRequest("SC-2026-0002", src, nested, CustomerConsentRecorded: true);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new ReadOnlyBackupEngine(() => FixedNow).CopyVerifiedAsync(req, CancellationToken.None));
        }
        finally { Directory.Delete(Path.GetDirectoryName(src)!, recursive: true); }
    }

    [Fact]
    public async Task CopiesFilesReadOnlyWithSha256VerificationAndManifest()
    {
        var (src, dst) = CreateIsolatedDirs();
        try
        {
            Directory.CreateDirectory(Path.Combine(src, "Docs"));
            await File.WriteAllTextAsync(Path.Combine(src, "Docs", "notes.txt"), "Customer important document");
            var req = new BackupRequest("SC-2026-0003", src, dst, CustomerConsentRecorded: true);
            var result = await new ReadOnlyBackupEngine(() => FixedNow).CopyVerifiedAsync(req, CancellationToken.None);
            Assert.True(result.Succeeded);
            Assert.Equal(1, result.Manifest?.FilesCopied);
            Assert.True(File.Exists(result.ManifestPath));
            Assert.False(File.Exists(Path.Combine(src, "backup-manifest.json")));
            Assert.Equal("Customer important document", await File.ReadAllTextAsync(Path.Combine(dst, "Docs", "notes.txt")));
        }
        finally { Directory.Delete(Path.GetDirectoryName(src)!, recursive: true); }
    }

    [Fact]
    public async Task RefusesToOverwriteExistingDestinationFile()
    {
        var (src, dst) = CreateIsolatedDirs();
        try
        {
            await File.WriteAllTextAsync(Path.Combine(src, "photo.jpg"), "original");
            Directory.CreateDirectory(dst);
            await File.WriteAllTextAsync(Path.Combine(dst, "photo.jpg"), "existing");
            var req = new BackupRequest("SC-2026-0004", src, dst, CustomerConsentRecorded: true);
            await Assert.ThrowsAsync<IOException>(() =>
                new ReadOnlyBackupEngine(() => FixedNow).CopyVerifiedAsync(req, CancellationToken.None));
        }
        finally { Directory.Delete(Path.GetDirectoryName(src)!, recursive: true); }
    }
}
