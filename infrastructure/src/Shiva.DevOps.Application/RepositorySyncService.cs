using System.Security.Cryptography;
using System.Text;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

/// <summary>
/// Requests and executes repository synchronization. Execution observes the provider first (no database transaction
/// is held during provider calls), then applies one atomic, fenced plan.
/// </summary>
public sealed class RepositorySyncService(IProjectStore projects, ISyncJobStore jobs, IAuditStore audit, IGitHubObserver observer, TimeProvider time)
{
    public async Task<Result<SyncAcceptedDto>> RequestAsync(Actor actor, Guid installationId, string? idempotencyKey, CancellationToken ct)
    {
        if (!AccessEvaluator.IsOwnerOperationAllowed(actor))
        {
            await audit.AppendAsync(AuditEvent.Record(actor.Name, "sync.request", AuditOutcome.Denied, actor.CorrelationId, time.GetUtcNow()), ct);
            return Result<SyncAcceptedDto>.Error(ResultStatus.Forbidden, "forbidden", "Owner with MFA required.");
        }

        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            return Result<SyncAcceptedDto>.Error(ResultStatus.Invalid, "idempotency_key_required", "Send an Idempotency-Key header.");
        }

        var installation = await projects.GetInstallationAsync(installationId, ct);
        if (installation is null)
        {
            return Result<SyncAcceptedDto>.Error(ResultStatus.NotFound, "not_found", "Installation not found.");
        }

        var now = time.GetUtcNow();
        var fingerprint = Fingerprint($"installation:{installationId}|scope:full");
        var job = SyncJob.Request(installationId, idempotencyKey, fingerprint, actor.Name, now);
        var (outcome, stored) = await jobs.CreateOrGetAsync(job,
            AuditEvent.Record(actor.Name, "sync.requested", AuditOutcome.Succeeded, actor.CorrelationId, now, detail: $"installation {installationId}", operationId: job.Id), ct);

        return outcome switch
        {
            CreateJobOutcome.Conflict => Result<SyncAcceptedDto>.Error(ResultStatus.Conflict, "idempotency_conflict",
                "This idempotency key was already used for a different request."),
            _ => Result<SyncAcceptedDto>.Success(new SyncAcceptedDto(stored.Id, stored.State.ToString(),
                installation.Value.Installation.ProviderMode.ToString(), $"/api/v1/sync-jobs/{stored.Id}"), ResultStatus.Accepted),
        };
    }

    public async Task<Result<SyncJobDto>> GetJobAsync(Actor actor, Guid jobId, CancellationToken ct)
    {
        if (!AccessEvaluator.IsOwnerOperationAllowed(actor))
        {
            await audit.AppendAsync(AuditEvent.Record(actor.Name, "sync.read", AuditOutcome.Denied, actor.CorrelationId, time.GetUtcNow()), ct);
            return Result<SyncJobDto>.Error(ResultStatus.Forbidden, "forbidden", "Owner with MFA required.");
        }

        var job = await jobs.GetAsync(jobId, ct);
        return job is null
            ? Result<SyncJobDto>.Error(ResultStatus.NotFound, "not_found", "Sync job not found.")
            : Result<SyncJobDto>.Success(ToDto(job, await jobs.GetLastRunAsync(jobId, ct)));
    }

    /// <summary>Observes the provider for a leased job and builds the plan to apply. Never writes.</summary>
    public async Task<SyncPlan> ObserveAsync(LeaseToken lease, double jitter, CancellationToken ct)
    {
        var installationRow = await projects.GetInstallationAsync(lease.InstallationId, ct);
        var now = time.GetUtcNow();
        if (installationRow is null)
        {
            return Terminal(SyncDisposition.InvalidResponse, "installation_missing", SyncJobState.Failed, now);
        }

        var installation = new InstallationReference(installationRow.Value.Installation.InstallationId, installationRow.Value.Installation.ProviderMode);
        var inventory = await observer.GetRepositoriesAsync(installation, ct);
        if (inventory.Error != ObserverError.None)
        {
            return FromError(inventory.Error, inventory.RetryAfter, lease.Attempt, jitter, now);
        }

        var snapshots = new List<RepositorySnapshot>();
        foreach (var repository in inventory.Items)
        {
            var reference = new RepositoryReference(repository.ExternalId, repository.FullName);
            var refs = await observer.GetRefsAsync(installation, reference, ct);
            var pulls = await observer.GetPullRequestsAsync(installation, reference, ct);
            var pipelines = await observer.GetPipelinesAsync(installation, reference, ct);
            var failed = new[] { refs.Error, pulls.Error, pipelines.Error }.FirstOrDefault(e => e is not ObserverError.None and not ObserverError.NotModified);
            if (failed != ObserverError.None)
            {
                return FromError(failed, refs.RetryAfter ?? pulls.RetryAfter ?? pipelines.RetryAfter, lease.Attempt, jitter, now);
            }

            snapshots.Add(new RepositorySnapshot(repository, refs.Items, pulls.Items, pipelines.Items,
                CollectionState.Of(refs), CollectionState.Of(pulls), CollectionState.Of(pipelines)));
        }

        // Inventory completeness governs repository-level access loss; child completeness governs whether the run
        // may be reported as complete. Either being partial yields a Partial run, never a false success.
        var complete = inventory.Status == ObservationStatus.Complete;
        var childrenComplete = snapshots.All(s => s.ChildrenComplete);
        var fullyComplete = complete && childrenComplete;
        var childStates = snapshots.SelectMany(s => new[] { s.RefsCompleteness, s.PullRequestsCompleteness, s.PipelinesCompleteness }).ToList();
        var childCode = childStates.Any(c => !c.IsAuthoritative && !c.IsNotModified)
            ? "incomplete_child_observation"     // at least one collection is genuinely partial
            : "child_not_modified_unverified";   // only unsolicited 304s: data preserved, freshness unverified
        return new SyncPlan(
            fullyComplete ? SyncDisposition.Complete : SyncDisposition.Partial,
            complete,
            !complete ? "incomplete_inventory" : childrenComplete ? null : childCode,
            snapshots,
            MarkMissingAsLost: complete, // only a complete, authoritative inventory may report lost access
            MarkKnownAsStale: false,
            InstallationStatus.Active,
            fullyComplete ? SyncJobState.Succeeded : SyncJobState.Partial,
            null,
            observer.Mode,
            inventory.ObservedAt);
    }

    private SyncPlan FromError(ObserverError error, TimeSpan? retryAfter, int attempt, double jitter, DateTimeOffset now)
    {
        bool canRetry = attempt < SyncJob.MaxAttempts;
        return error switch
        {
            ObserverError.RateLimited => Retry(SyncDisposition.RateLimited, "rate_limited", canRetry, attempt, retryAfter, jitter, now, markStale: false),
            // An unsolicited inventory 304 cannot prove anything: keep data, mark it stale, retry later.
            ObserverError.NotModified => Retry(SyncDisposition.Partial, "inventory_not_modified_unverified", canRetry, attempt, retryAfter, jitter, now, markStale: true),
            ObserverError.ProviderUnavailable => Retry(SyncDisposition.ProviderUnavailable, "provider_unavailable", canRetry, attempt, retryAfter, jitter, now, markStale: true),
            ObserverError.PermissionDenied => Blocked(SyncDisposition.PermissionDenied, "permission_denied", InstallationStatus.Restricted, now),
            ObserverError.Unauthorized => Blocked(SyncDisposition.PermissionDenied, "credential_rejected", InstallationStatus.Restricted, now),
            ObserverError.NotFound => Blocked(SyncDisposition.PermissionDenied, "installation_not_found", InstallationStatus.Suspended, now),
            _ => Terminal(SyncDisposition.InvalidResponse, "invalid_response", SyncJobState.Failed, now),
        };
    }

    private SyncPlan Retry(SyncDisposition disposition, string code, bool canRetry, int attempt, TimeSpan? retryAfter, double jitter, DateTimeOffset now, bool markStale) =>
        new(disposition, false, code, [], false, markStale, null,
            canRetry ? SyncJobState.Retrying : SyncJobState.Failed,
            canRetry ? now + SyncJob.Backoff(attempt, retryAfter, jitter) : null,
            observer.Mode, now);

    private SyncPlan Blocked(SyncDisposition disposition, string code, InstallationStatus status, DateTimeOffset now) =>
        new(disposition, false, code, [], false, MarkKnownAsStale: true, status, SyncJobState.Blocked, null, observer.Mode, now);

    private SyncPlan Terminal(SyncDisposition disposition, string code, SyncJobState state, DateTimeOffset now) =>
        new(disposition, false, code, [], false, false, null, state, null, observer.Mode, now);

    public static SyncJobDto ToDto(SyncJob job, SyncRun? run) =>
        new(job.Id, job.InstallationId, job.State.ToString(), job.Attempts, job.NextAttemptAt, job.LastErrorCode, job.CreatedAt, job.UpdatedAt,
            run is null ? null : new SyncRunDto(run.Id, run.StartedAt, run.FinishedAt, run.Disposition?.ToString(), run.CompleteInventory, run.ErrorCode));

    private static string Fingerprint(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
