namespace Shiva.DevOps.Application;

/// <summary>Operational signals for the System page: worker heartbeat and background-work backlog. Read-only except the heartbeat.</summary>
public interface ISystemStatusStore
{
    /// <summary>Called by the worker on a timer; stores when it was last alive and which version it runs.</summary>
    Task RecordWorkerHeartbeatAsync(string version, DateTimeOffset now, CancellationToken ct);

    Task<SystemActivity> ReadActivityAsync(CancellationToken ct);
}

/// <param name="WorkerSeenAt">Last heartbeat; null when the worker never ran against this database.</param>
/// <param name="PendingOutbox">Outbox messages not yet dispatched.</param>
/// <param name="FailedOutbox">Outbox messages that gave up.</param>
/// <param name="LastSyncFinishedAt">Most recent finished repository synchronization run.</param>
/// <param name="LastSyncDisposition">Its result, e.g. Completed or Partial.</param>
public sealed record SystemActivity(
    DateTimeOffset? WorkerSeenAt,
    string? WorkerVersion,
    int PendingOutbox,
    int FailedOutbox,
    DateTimeOffset? LastSyncFinishedAt,
    string? LastSyncDisposition);

/// <summary>Everything the System page shows. Contains no secrets, paths of credentials or connection strings.</summary>
public sealed record SystemStatusDto(
    string Status,
    string Database,
    string Worker,
    DateTimeOffset? WorkerSeenAt,
    string? WorkerVersion,
    int PendingOutbox,
    int FailedOutbox,
    DateTimeOffset? LastSyncFinishedAt,
    string? LastSyncDisposition,
    BackupStatusDto Backup,
    DiskStatusDto? Disk,
    string ProviderMode,
    string Version,
    DateTimeOffset CheckedAt);

/// <param name="State">NotConfigured, None, Recent or Old.</param>
public sealed record BackupStatusDto(string State, DateTimeOffset? LatestAt, long? LatestBytes, int Count);

public sealed record DiskStatusDto(long FreeBytes, long TotalBytes, int FreePercent, string State);
