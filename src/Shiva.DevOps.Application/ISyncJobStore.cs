using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

/// <summary>Proof of a current lease. The fencing version is checked inside every write transaction.</summary>
public sealed record LeaseToken(Guid JobId, Guid InstallationId, string WorkerId, long FencingVersion, int Attempt);

public sealed record RepositorySnapshot(
    ObservedRepository Repository,
    IReadOnlyList<ObservedRef> Refs,
    IReadOnlyList<ObservedPullRequest> PullRequests,
    IReadOnlyList<ObservedPipeline> Pipelines);

/// <summary>Everything one run decided; applied atomically or not at all.</summary>
public sealed record SyncPlan(
    SyncDisposition Disposition,
    bool CompleteInventory,
    string? ErrorCode,
    IReadOnlyList<RepositorySnapshot> Repositories,
    bool MarkMissingAsLost,
    bool MarkKnownAsStale,
    InstallationStatus? InstallationStatus,
    SyncJobState NextState,
    DateTimeOffset? NextAttemptAt,
    ProviderMode ProviderMode,
    DateTimeOffset ObservedAt);

public enum CreateJobOutcome
{
    Created = 0,
    Existing = 1,
    Conflict = 2,
}

public interface ISyncJobStore
{
    /// <summary>
    /// Persists a job and its outbox message in one transaction, or returns the job already stored under the same key.
    /// </summary>
    Task<(CreateJobOutcome Outcome, SyncJob Job)> CreateOrGetAsync(SyncJob job, AuditEvent audit, CancellationToken ct);

    Task<SyncJob?> GetAsync(Guid jobId, CancellationToken ct);

    Task<SyncRun?> GetLastRunAsync(Guid jobId, CancellationToken ct);

    Task<SyncJob?> GetLatestForInstallationAsync(Guid installationId, CancellationToken ct);

    /// <summary>
    /// Atomically leases the next eligible job (queued, due for retry, or with an expired lease), skipping installations
    /// that already have a live lease. Increments the fencing version.
    /// </summary>
    Task<LeaseToken?> ClaimNextAsync(string workerId, TimeSpan leaseDuration, DateTimeOffset now, CancellationToken ct);

    /// <summary>Extends a lease. Returns false when the lease was lost (fencing version changed or expired).</summary>
    Task<bool> RenewLeaseAsync(LeaseToken lease, TimeSpan leaseDuration, DateTimeOffset now, CancellationToken ct);

    /// <summary>
    /// Applies a plan in one transaction after verifying the fencing version. Returns false and writes nothing
    /// (except nothing) when the lease is stale.
    /// </summary>
    Task<bool> ApplyAsync(LeaseToken lease, SyncPlan plan, DateTimeOffset now, CancellationToken ct);
}
