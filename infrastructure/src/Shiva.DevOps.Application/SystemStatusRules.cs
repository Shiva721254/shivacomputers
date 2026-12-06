namespace Shiva.DevOps.Application;

/// <summary>Turns raw signals into the states shown on the System page. Pure: no I/O, the clock is passed in.</summary>
public static class SystemStatusRules
{
    /// <summary>The worker beats every 30 s; two minutes of silence means it stopped or cannot reach the database.</summary>
    public static readonly TimeSpan WorkerSilenceLimit = TimeSpan.FromMinutes(2);

    /// <summary>The backup runs daily; older than 26 hours means a run was missed.</summary>
    public static readonly TimeSpan BackupAgeLimit = TimeSpan.FromHours(26);

    public const int LowDiskPercent = 10;

    public static string WorkerState(DateTimeOffset? seenAt, DateTimeOffset now) => seenAt switch
    {
        null => "NotSeen",
        { } t when now - t <= WorkerSilenceLimit => "Running",
        _ => "Stale",
    };

    public static BackupStatusDto Backup(BackupFiles? files, DateTimeOffset now)
    {
        if (files is null)
        {
            return new BackupStatusDto("NotConfigured", null, null, 0);
        }

        if (files.Count == 0 || files.LatestAt is null)
        {
            return new BackupStatusDto("None", null, null, files.Count);
        }

        var state = now - files.LatestAt.Value <= BackupAgeLimit ? "Recent" : "Old";
        return new BackupStatusDto(state, files.LatestAt, files.LatestBytes, files.Count);
    }

    public static DiskStatusDto? Disk(DiskSpace? space)
    {
        if (space is null || space.TotalBytes <= 0)
        {
            return null;
        }

        var percent = (int)Math.Floor(space.FreeBytes * 100.0 / space.TotalBytes);
        return new DiskStatusDto(space.FreeBytes, space.TotalBytes, percent, percent < LowDiskPercent ? "Low" : "Ok");
    }

    /// <summary>Unavailable without a database; Degraded when anything needs attention; otherwise Healthy.</summary>
    public static string Overall(bool database, string worker, BackupStatusDto backup, DiskStatusDto? disk, int failedOutbox)
    {
        if (!database)
        {
            return "Unavailable";
        }

        var attention = worker != "Running" || backup.State is "None" or "Old" || disk?.State == "Low" || failedOutbox > 0;
        return attention ? "Degraded" : "Healthy";
    }
}

/// <summary>What the backup folder holds: file count and the newest file.</summary>
public sealed record BackupFiles(int Count, DateTimeOffset? LatestAt, long? LatestBytes);

public sealed record DiskSpace(long FreeBytes, long TotalBytes);

/// <summary>Reads the host: the backup folder (if configured) and free disk space. Never writes.</summary>
public interface IHostInspector
{
    BackupFiles? ReadBackups();

    DiskSpace? ReadDisk();
}
