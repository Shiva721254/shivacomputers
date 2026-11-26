using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure;

/// <summary>
/// Durable jobs with database-backed leases and fencing. Every write that depends on a lease re-reads the job row
/// with FOR UPDATE inside the same transaction and compares the fencing version, so a stale worker can never write.
/// </summary>
public sealed class SyncJobStore(SdmDbContext db) : ISyncJobStore
{
    private const long ClaimLockKey = 0x5D4D_0001;

    public async Task<(CreateJobOutcome Outcome, SyncJob Job)> CreateOrGetAsync(SyncJob job, AuditEvent audit, CancellationToken ct)
    {
        var existing = await FindByKeyAsync(job.InstallationId, job.IdempotencyKey, ct);
        if (existing is not null)
        {
            return (existing.RequestFingerprint == job.RequestFingerprint ? CreateJobOutcome.Existing : CreateJobOutcome.Conflict, existing);
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.SyncJobs.Add(job);
        db.OutboxMessages.Add(OutboxMessage.Create("sync.requested",
            JsonSerializer.Serialize(new { jobId = job.Id, installationId = job.InstallationId }), job.CreatedAt));
        db.AuditEvents.Add(audit);
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return (CreateJobOutcome.Created, job);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A concurrent request with the same key won the race.
            await tx.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            var winner = await FindByKeyAsync(job.InstallationId, job.IdempotencyKey, ct)
                ?? throw new InvalidOperationException("Idempotency conflict without a stored job.");
            return (winner.RequestFingerprint == job.RequestFingerprint ? CreateJobOutcome.Existing : CreateJobOutcome.Conflict, winner);
        }
    }

    public Task<SyncJob?> GetAsync(Guid jobId, CancellationToken ct) =>
        db.SyncJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, ct);

    public Task<SyncRun?> GetLastRunAsync(Guid jobId, CancellationToken ct) =>
        db.SyncRuns.AsNoTracking().Where(r => r.JobId == jobId).OrderByDescending(r => r.StartedAt).ThenByDescending(r => r.Id).FirstOrDefaultAsync(ct);

    public Task<SyncJob?> GetLatestForInstallationAsync(Guid installationId, CancellationToken ct) =>
        db.SyncJobs.AsNoTracking().Where(j => j.InstallationId == installationId).OrderByDescending(j => j.CreatedAt).ThenByDescending(j => j.Id).FirstOrDefaultAsync(ct);

    public async Task<LeaseToken?> ClaimNextAsync(string workerId, TimeSpan leaseDuration, DateTimeOffset now, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // Claims are serialized so two workers can never both pass the "no other running job" check.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock({0})", [ClaimLockKey], ct);

        var conn = (NpgsqlConnection)db.Database.GetDbConnection();

        // Attempt budget: a job that already used every attempt is never leased again, neither through a due retry nor
        // through expired-lease recovery. It moves to a terminal, audited Failed state; its lease is released in this
        // transaction and its fencing version is kept, so the worker that last held it can no longer write.
        await using (var exhaust = new NpgsqlCommand(
            """
            UPDATE sdm.sync_jobs
               SET state = 'Failed', lease_owner = NULL, lease_until = NULL, last_error_code = @code, updated_at = @now
             WHERE attempts >= @max
               AND ((state = 'Running' AND lease_until < @now) OR state IN ('Queued', 'Retrying'))
            RETURNING id, attempts, fencing_version
            """, conn, (NpgsqlTransaction)tx.GetDbTransaction()))
        {
            exhaust.Parameters.AddWithValue("now", now.UtcDateTime);
            exhaust.Parameters.AddWithValue("max", SyncJob.MaxAttempts);
            exhaust.Parameters.AddWithValue("code", SyncJob.AttemptsExhaustedCode);
            var exhausted = new List<(Guid Id, int Attempts, long Fencing)>();
            await using (var reader = await exhaust.ExecuteReaderAsync(ct))
            {
                while (await reader.ReadAsync(ct))
                {
                    exhausted.Add((reader.GetGuid(0), reader.GetInt32(1), reader.GetInt64(2)));
                }
            }

            foreach (var (id, attempts, fencing) in exhausted)
            {
                db.AuditEvents.Add(AuditEvent.Record("system:sync-worker", "sync.job.exhausted", AuditOutcome.Failed, id.ToString("N")[..16], now,
                    detail: $"attempts {attempts} of {SyncJob.MaxAttempts}; lease released; fencing {fencing}", operationId: id));
            }
        }

        await using var cmd = new NpgsqlCommand(
            """
            WITH candidate AS (
                SELECT j.id FROM sdm.sync_jobs j
                WHERE ((j.state IN ('Queued', 'Retrying') AND j.next_attempt_at <= @now)
                       OR (j.state = 'Running' AND j.lease_until < @now))
                  AND j.attempts < @max
                  AND NOT EXISTS (SELECT 1 FROM sdm.sync_jobs o
                                  WHERE o.installation_id = j.installation_id AND o.id <> j.id AND o.state = 'Running')
                ORDER BY (j.state = 'Running') DESC, j.next_attempt_at, j.id
                LIMIT 1
                FOR UPDATE SKIP LOCKED)
            UPDATE sdm.sync_jobs s
               SET state = 'Running', lease_owner = @worker, lease_until = @until,
                   fencing_version = s.fencing_version + 1, attempts = s.attempts + 1, updated_at = @now
              FROM candidate
             WHERE s.id = candidate.id
            RETURNING s.id, s.installation_id, s.fencing_version, s.attempts
            """, conn, (NpgsqlTransaction)tx.GetDbTransaction());
        cmd.Parameters.AddWithValue("now", now.UtcDateTime);
        cmd.Parameters.AddWithValue("until", (now + leaseDuration).UtcDateTime);
        cmd.Parameters.AddWithValue("worker", workerId);
        cmd.Parameters.AddWithValue("max", SyncJob.MaxAttempts);

        LeaseToken? lease = null;
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            if (await reader.ReadAsync(ct))
            {
                lease = new LeaseToken(reader.GetGuid(0), reader.GetGuid(1), workerId, reader.GetInt64(2), reader.GetInt32(3));
            }
        }

        if (lease is not null)
        {
            db.AuditEvents.Add(AuditEvent.Record("system:sync-worker", "sync.lease.acquired", AuditOutcome.Succeeded, lease.JobId.ToString("N")[..16], now,
                detail: $"attempt {lease.Attempt}, fencing {lease.FencingVersion}", operationId: lease.JobId));
        }

        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        await tx.CommitAsync(ct);
        return lease;
    }

    public async Task<bool> RenewLeaseAsync(LeaseToken lease, TimeSpan leaseDuration, DateTimeOffset now, CancellationToken ct)
    {
        var updated = await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE sdm.sync_jobs SET lease_until = {(now + leaseDuration).UtcDateTime}, updated_at = {now.UtcDateTime}
             WHERE id = {lease.JobId} AND state = 'Running' AND lease_owner = {lease.WorkerId}
               AND fencing_version = {lease.FencingVersion} AND lease_until >= {now.UtcDateTime}
            """, ct);
        return updated == 1;
    }

    public async Task<bool> ApplyAsync(LeaseToken lease, SyncPlan plan, DateTimeOffset now, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // Fencing check: lock the job row and verify this worker still holds the current, unexpired lease.
        var job = await db.SyncJobs.FromSqlInterpolated($"SELECT * FROM sdm.sync_jobs WHERE id = {lease.JobId} FOR UPDATE").SingleOrDefaultAsync(ct);
        if (job is null || job.State != SyncJobState.Running || job.FencingVersion != lease.FencingVersion
            || job.LeaseOwner != lease.WorkerId || job.LeaseUntil is null || job.LeaseUntil < now)
        {
            await tx.RollbackAsync(ct);
            db.ChangeTracker.Clear();
            return false;
        }

        var installation = await db.GitHubInstallations.SingleAsync(i => i.Id == job.InstallationId, ct);
        var run = SyncRun.Start(job.Id, lease.FencingVersion, now);
        db.SyncRuns.Add(run);

        var seenRepositoryIds = new HashSet<Guid>();
        var childDataUnavailable = false;
        foreach (var snapshot in plan.Repositories)
        {
            var (repository, previouslyObserved) = await UpsertRepositoryAsync(snapshot.Repository, plan, ct);
            seenRepositoryIds.Add(repository.Id);
            var access = await UpsertAccessAsync(installation.Id, repository.Id, snapshot.Repository.Archived, plan.ObservedAt, ct);

            // A 304 only proves "unchanged" when cached observations from an earlier run exist.
            var states = new[] { snapshot.RefsCompleteness, snapshot.PullRequestsCompleteness, snapshot.PipelinesCompleteness };
            var notModifiedWithoutCache = !previouslyObserved && states.Any(c => c.IsNotModified);
            childDataUnavailable |= notModifiedWithoutCache;

            await ApplyRefsAsync(repository.Id, snapshot.Refs, snapshot.RefsCompleteness, plan.ObservedAt, ct);
            await ApplyPullRequestsAsync(repository.Id, snapshot.PullRequests, snapshot.PullRequestsCompleteness, plan.ObservedAt, ct);
            await ApplyPipelinesAsync(repository.Id, snapshot.Pipelines, snapshot.PipelinesCompleteness, plan.ObservedAt, ct);
            if (!snapshot.ChildrenComplete || notModifiedWithoutCache)
            {
                access.MarkStale(); // repository is reachable, but part of its last-known data was not refreshed
            }

            db.SyncInventoryEntries.Add(SyncInventoryEntry.Create(run.Id, repository.Id,
                snapshot.Repository.Archived ? AccessState.Archived : AccessState.Accessible));
        }

        var known = await db.InstallationRepositories.Where(x => x.InstallationId == installation.Id).ToListAsync(ct);
        var lostCount = 0;
        foreach (var access in known.Where(k => !seenRepositoryIds.Contains(k.RepositoryId)))
        {
            if (plan.MarkMissingAsLost && access.AccessState != AccessState.AccessLost)
            {
                access.MarkAccessLost(); // association rows and observations are kept; nothing is deleted
                db.SyncInventoryEntries.Add(SyncInventoryEntry.Create(run.Id, access.RepositoryId, AccessState.AccessLost));
                lostCount++;
            }
            else if (plan.MarkKnownAsStale)
            {
                access.MarkStale();
            }
        }

        if (plan.InstallationStatus is { } status)
        {
            installation.SetStatus(status);
        }

        // Never report success when a child collection could not be established from fresh or cached data.
        var nextState = plan.NextState;
        var disposition = plan.Disposition;
        var errorCode = plan.ErrorCode;
        if (childDataUnavailable && nextState == SyncJobState.Succeeded)
        {
            (nextState, disposition, errorCode) = (SyncJobState.Partial, SyncDisposition.Partial, "not_modified_without_cache");
        }

        run.Finish(disposition, plan.CompleteInventory, errorCode, now);

        // Release the lease and record the outcome; the fencing version is kept so later writers stay ordered.
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE sdm.sync_jobs SET state = {nextState.ToString()}, lease_owner = NULL, lease_until = NULL,
                   next_attempt_at = {(plan.NextAttemptAt ?? now).UtcDateTime}, last_error_code = {errorCode}, updated_at = {now.UtcDateTime}
             WHERE id = {job.Id} AND fencing_version = {lease.FencingVersion}
            """, ct);

        db.AuditEvents.Add(AuditEvent.Record("system:sync-worker", "sync.run.finished",
            nextState is SyncJobState.Succeeded or SyncJobState.Partial or SyncJobState.Retrying ? AuditOutcome.Succeeded : AuditOutcome.Failed,
            job.Id.ToString("N")[..16], now,
            detail: $"{disposition}; state {nextState}; repositories {plan.Repositories.Count}; lost {lostCount}; mode {plan.ProviderMode}"
                    + (errorCode is null ? string.Empty : $"; error {errorCode}"),
            operationId: job.Id));

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        db.ChangeTracker.Clear();
        return true;
    }

    private Task<SyncJob?> FindByKeyAsync(Guid installationId, string key, CancellationToken ct) =>
        db.SyncJobs.AsNoTracking().FirstOrDefaultAsync(j => j.InstallationId == installationId && j.IdempotencyKey == key, ct);

    private async Task<(Repository Repository, bool PreviouslyObserved)> UpsertRepositoryAsync(ObservedRepository observed, SyncPlan plan, CancellationToken ct)
    {
        var account = await db.GitHubAccounts.FirstOrDefaultAsync(a => a.Provider == ProviderKind.GitHub && a.ExternalId == observed.Owner.ExternalId, ct);
        if (account is null)
        {
            account = GitHubAccount.Create(observed.Owner.ExternalId, observed.Owner.Login, observed.Owner.Type);
            db.GitHubAccounts.Add(account);
        }
        else if (account.Login != observed.Owner.Login)
        {
            account.Rename(observed.Owner.Login);
        }

        // Identity is the immutable external ID; a renamed repository keeps its internal ID and associations.
        var repository = await db.Repositories.FirstOrDefaultAsync(r => r.Provider == ProviderKind.GitHub && r.ExternalId == observed.ExternalId, ct);
        if (repository is null)
        {
            repository = Repository.Discover(account.Id, observed.ExternalId, observed.FullName, observed.Visibility, observed.DefaultBranch,
                observed.Archived, plan.ProviderMode, plan.ObservedAt);
            db.Repositories.Add(repository);
            return (repository, false);
        }

        repository.ApplyObservation(account.Id, observed.FullName, observed.Visibility, observed.DefaultBranch, observed.Archived, plan.ObservedAt);
        return (repository, true);
    }

    private async Task<InstallationRepository> UpsertAccessAsync(Guid installationId, Guid repositoryId, bool archived, DateTimeOffset at, CancellationToken ct)
    {
        var access = await db.InstallationRepositories.FirstOrDefaultAsync(x => x.InstallationId == installationId && x.RepositoryId == repositoryId, ct);
        if (access is null)
        {
            access = InstallationRepository.Seen(installationId, repositoryId, archived, at);
            db.InstallationRepositories.Add(access);
        }
        else
        {
            access.MarkSeen(archived, at);
        }

        return access;
    }

    private async Task ApplyRefsAsync(Guid repositoryId, IReadOnlyList<ObservedRef> refs, CollectionState state, DateTimeOffset at, CancellationToken ct)
    {
        if (state.IsNotModified)
        {
            return; // 304: cached observations stay exactly as they are
        }

        var existing = await db.RepositoryRefs.Where(r => r.RepositoryId == repositoryId).ToListAsync(ct);
        foreach (var observed in refs)
        {
            var row = existing.FirstOrDefault(r => r.RefName == observed.Name);
            if (row is null)
            {
                db.RepositoryRefs.Add(RepositoryRef.Observe(repositoryId, observed.Name, observed.CommitSha, observed.TreeSha, at));
            }
            else
            {
                row.Update(observed.CommitSha, observed.TreeSha, at);
            }
        }

        // Obsolete branches are removed only after a complete, authoritative retrieval of the whole branch list.
        if (state.IsAuthoritative)
        {
            db.RepositoryRefs.RemoveRange(existing.Where(r => refs.All(o => o.Name != r.RefName)));
        }
    }

    private async Task ApplyPullRequestsAsync(Guid repositoryId, IReadOnlyList<ObservedPullRequest> pulls, CollectionState state, DateTimeOffset at, CancellationToken ct)
    {
        if (state.IsNotModified)
        {
            return;
        }

        // Pull-request observations are only ever added or updated; a partial page never removes earlier ones.
        var existing = await db.PullRequestObservations.Where(p => p.RepositoryId == repositoryId).ToListAsync(ct);
        foreach (var observed in pulls)
        {
            var row = existing.FirstOrDefault(p => p.Number == observed.Number);
            if (row is null)
            {
                db.PullRequestObservations.Add(PullRequestObservation.Observe(repositoryId, observed.Number, observed.Title, observed.State, observed.HeadSha, observed.BaseRef, at));
            }
            else
            {
                row.Update(observed.Number, observed.Title, observed.State, observed.HeadSha, observed.BaseRef, at);
            }
        }
    }

    private async Task ApplyPipelinesAsync(Guid repositoryId, IReadOnlyList<ObservedPipeline> pipelines, CollectionState state, DateTimeOffset at, CancellationToken ct)
    {
        if (state.IsNotModified)
        {
            return;
        }

        // CI observations are only ever added or updated; a partial page never removes earlier ones.
        var existing = await db.PipelineObservations.Where(p => p.RepositoryId == repositoryId).ToListAsync(ct);
        foreach (var observed in pipelines)
        {
            var row = existing.FirstOrDefault(p => p.ExternalRunId == observed.RunId && p.Attempt == observed.Attempt);
            if (row is null)
            {
                db.PipelineObservations.Add(PipelineObservation.Observe(repositoryId, observed.RunId, observed.Attempt, observed.Name, observed.HeadSha, observed.Status, observed.Conclusion, at));
            }
            else
            {
                row.Update(observed.Name, observed.HeadSha, observed.Status, observed.Conclusion, at);
            }
        }
    }
}
