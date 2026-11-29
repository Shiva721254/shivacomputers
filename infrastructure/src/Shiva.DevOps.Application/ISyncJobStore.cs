using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

/// <summary>Proof of a current lease. The fencing version is checked inside every write transaction.</summary>
public sealed record LeaseToken(Guid JobId, Guid InstallationId, string WorkerId, long FencingVersion, int Attempt);

/// <summary>
/// One repository as observed in a run, with the independent completeness of each child collection.
/// Partial, failed or not-modified collections never remove previously observed entries. Phase 1 has no
/// collection-specific validator cache, so an (unsolicited) HTTP 304 is never authoritative: it preserves the
/// last-known observations but leaves that collection incomplete.
/// </summary>
public sealed record RepositorySnapshot(
    ObservedRepository Repository,
    IReadOnlyList<ObservedRef> Refs,
    IReadOnlyList<ObservedPullRequest> PullRequests,
    IReadOnlyList<ObservedPipeline> Pipelines,
    CollectionState? RefsState = null,
    CollectionState? PullRequestsState = null,
    CollectionState? PipelinesState = null)
{
    public CollectionState RefsCompleteness => RefsState ?? CollectionState.Complete;

    public CollectionState PullRequestsCompleteness => PullRequestsState ?? CollectionState.Complete;

    public CollectionState PipelinesCompleteness => PipelinesState ?? CollectionState.Complete;

    /// <summary>True only when every child collection was completely and authoritatively retrieved in this run.</summary>
    public bool ChildrenComplete => new[] { RefsCompleteness, PullRequestsCompleteness, PipelinesCompleteness }.All(c => c.IsAuthoritative);

    /// <summary>True when at least one child collection was answered with HTTP 304 (preserved, not refreshed).</summary>
    public bool AnyNotModified => new[] { RefsCompleteness, PullRequestsCompleteness, PipelinesCompleteness }.Any(c => c.IsNotModified);
}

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
    /// that already have a live lease. Increments the fencing version. In the same transaction, jobs that already used
    /// <see cref="SyncJob.MaxAttempts"/> attempts are moved to a terminal, audited Failed state and their leases released,
    /// so the attempt budget also bounds expired-lease (crash) recovery.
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
