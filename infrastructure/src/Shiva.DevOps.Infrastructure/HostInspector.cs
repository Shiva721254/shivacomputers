using Shiva.DevOps.Application;

namespace Shiva.DevOps.Infrastructure;

/// <summary>Options: Health:BackupDirectory (the backup volume mounted read-only into the API; empty = not configured).</summary>
public sealed class HostInspectorOptions
{
    public string? BackupDirectory { get; init; }
}

/// <summary>Looks at sdm-*.dump files in the backup folder and the free space of the disk that holds it.</summary>
public sealed class HostInspector(HostInspectorOptions options) : IHostInspector
{
    private const string BackupPattern = "sdm-*.dump";

    public BackupFiles? ReadBackups()
    {
        var dir = options.BackupDirectory;
        if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
        {
            return null;
        }

        try
        {
            var files = new DirectoryInfo(dir).GetFiles(BackupPattern, SearchOption.TopDirectoryOnly);
            var latest = files.OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
            return new BackupFiles(files.Length, latest is null ? null : new DateTimeOffset(latest.LastWriteTimeUtc, TimeSpan.Zero), latest?.Length);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null; // folder not readable by the API user: shown as "not configured", never as a false alarm
        }
    }

    public DiskSpace? ReadDisk()
    {
        var path = string.IsNullOrWhiteSpace(options.BackupDirectory) || !Directory.Exists(options.BackupDirectory)
            ? AppContext.BaseDirectory
            : options.BackupDirectory;
        try
        {
            var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path)) ?? "/");
            return new DiskSpace(drive.AvailableFreeSpace, drive.TotalSize);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
