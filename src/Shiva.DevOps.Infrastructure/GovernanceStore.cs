using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure;

/// <summary>
/// Serializable unit of work for governance. Each attempt runs in one transaction; serialization failures, deadlocks
/// and unique races before commit are retried (bounded); an exception during COMMIT is reported as an unknown outcome
/// (503) and never retried. Failure audits are written after rollback in a separate, clean transaction.
/// </summary>
public sealed class GovernanceStore(SdmDbContext db, TimeProvider time, IGovernanceFaults faults, ILogger<GovernanceStore> logger) : IGovernanceStore
{
    public const int MaxAttempts = 4;

    public Task<GovResult<T>> WriteAsync<T>(Func<IGovernanceSession, Task<GovResult<T>>> work, CancellationToken ct) =>
        RunAsync(work, IsolationLevel.Serializable, write: true, ct);

    public Task<GovResult<T>> PreviewAsync<T>(Func<IGovernanceSession, Task<GovResult<T>>> work, CancellationToken ct) =>
        RunAsync(work, IsolationLevel.ReadCommitted, write: true, ct);

    public Task<GovResult<T>> ReadAsync<T>(Func<IGovernanceSession, Task<GovResult<T>>> work, CancellationToken ct) =>
        RunAsync(work, IsolationLevel.RepeatableRead, write: false, ct);

    private async Task<GovResult<T>> RunAsync<T>(Func<IGovernanceSession, Task<GovResult<T>>> work, IsolationLevel isolation, bool write, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            db.ChangeTracker.Clear();
            var session = new Session(db, time, faults, ct);
            GovResult<T> result;
            await using (var tx = await db.Database.BeginTransactionAsync(isolation, ct))
            {
                try
                {
                    result = await work(session);
                    if (result.IsSuccess && write)
                    {
                        await db.SaveChangesAsync(ct);
                        await session.CheckpointAsync("store.before-commit");
                    }
                    else
                    {
                        await tx.RollbackAsync(ct);
                        goto finished;
                    }
                }
                catch (Exception ex) when (IsRetryable(ex) && attempt < MaxAttempts)
                {
                    await SafeRollback(tx);
                    if (logger.IsEnabled(LogLevel.Information))
                    {
                        logger.LogInformation("Governance transaction retry {Attempt} after {State}", attempt, SqlState(ex));
                    }
                    await Task.Delay(TimeSpan.FromMilliseconds(15 * attempt * attempt), ct);
                    continue;
                }
                catch (Exception ex) when (Map<T>(ex) is { } mapped)
                {
                    await SafeRollback(tx);
                    result = mapped;
                    goto finished;
                }

                try
                {
                    await tx.CommitAsync(ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    logger.LogError(ex, "Governance commit outcome unknown");
                    db.ChangeTracker.Clear();
                    return GovResult<T>.Fail(503, "commit_outcome_unknown",
                        "The change may or may not have been saved. Reload before retrying with the same Idempotency-Key.");
                }

                return result;
            }

        finished:
            if (result.FailureAudit is { } audit)
            {
                await WriteFailureAuditAsync(audit, ct);
            }

            return result;
        }
    }

    private async Task WriteFailureAuditAsync(AuditEvent audit, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            db.AuditEvents.Add(audit);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (Exception ex) when (ex is DbUpdateException or NpgsqlException)
        {
            logger.LogError(ex, "Failure audit could not be written");
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    private static async Task SafeRollback(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction tx)
    {
        try
        {
            await tx.RollbackAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            // connection already broken: the server rolls back
        }
    }

    private static string? SqlState(Exception ex) => Find<PostgresException>(ex)?.SqlState;

    private static bool IsRetryable(Exception ex) => SqlState(ex) is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.UniqueViolation;

    private static TEx? Find<TEx>(Exception? ex)
        where TEx : Exception
    {
        for (; ex is not null; ex = ex.InnerException)
        {
            if (ex is TEx t)
            {
                return t;
            }
        }

        return null;
    }

    private static GovResult<T>? Map<T>(Exception ex) => ex switch
    {
        DomainValidationException v => GovResult<T>.Fail(422, "validation_failed", $"{v.Field}: {v.Message}"),
        GovernanceRuleException r => GovResult<T>.Fail(409, r.Code, r.Message),
        StaleVersionException => GovResult<T>.Fail(412, "precondition_failed", "The resource changed; reload and retry."),
        DbUpdateConcurrencyException => GovResult<T>.Fail(412, "precondition_failed", "The resource changed; reload and retry."),
        _ when SqlState(ex) is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected =>
            GovResult<T>.Fail(503, "contention", "The change conflicted with concurrent changes; retry with the same Idempotency-Key."),
        _ when SqlState(ex) is PostgresErrorCodes.LockNotAvailable =>
            GovResult<T>.Fail(503, "quota_busy", "Too many concurrent previews for this user; retry shortly."),
        _ when SqlState(ex) is PostgresErrorCodes.UniqueViolation => GovResult<T>.Fail(409, "conflict", "A conflicting record exists."),
        _ when SqlState(ex) is PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.CheckViolation =>
            GovResult<T>.Fail(409, "integrity_violation", "The change violates a governance integrity rule."),
        _ when Find<PostgresException>(ex) is { SqlState: PostgresErrorCodes.InsufficientPrivilege, MessageText: var m } && m.EndsWith("is append-only", StringComparison.Ordinal) =>
            GovResult<T>.Fail(409, "immutable_record", "Governance records are append-only."),
        _ => null,
    };

    /// <summary>Advisory-lock namespace for per-user preview quotas (two-key form; distinct from the hashed single-key locks).</summary>
    public const int PreviewQuotaLockNamespace = 0x5344_5051; // "SDPQ"

    private sealed class Session(SdmDbContext db, TimeProvider time, IGovernanceFaults faults, CancellationToken ct) : IGovernanceSession
    {
        public DateTimeOffset Now { get; private set; } = GovText.Micro(time.GetUtcNow());

        public DateTimeOffset ResampleNow() => Now = GovText.Micro(time.GetUtcNow());

        public async Task LockPreviewQuotaAsync(Guid userId)
        {
            // Key: the first 32 bits of SHA-256 over the canonical user id; collisions only serialize two users, never merge counts.
            var key = BitConverter.ToInt32(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(userId.ToString("D"))), 0);
            // Bounded wait: a waiter that cannot get the lock within 5 s gets 503 quota_busy (SQLSTATE 55P03), never a hang.
            await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '5s'", ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({PreviewQuotaLockNamespace}, {key})", ct);
        }

        public CancellationToken Cancellation => ct;

        public IQueryable<T> Query<T>() where T : class => db.Set<T>().AsNoTracking();

        public IQueryable<T> Tracked<T>() where T : class => db.Set<T>();

        public Task<List<T>> ListAsync<T>(IQueryable<T> query) => query.ToListAsync(ct);

        public Task<T?> FirstAsync<T>(IQueryable<T> query) => query.FirstOrDefaultAsync(ct);

        public Task<int> CountAsync<T>(IQueryable<T> query) => query.CountAsync(ct);

        public Task<bool> AnyAsync<T>(IQueryable<T> query) => query.AnyAsync(ct);

        public void Add<T>(T entity) where T : class => db.Set<T>().Add(entity);

        public void Remove<T>(T entity) where T : class => db.Set<T>().Remove(entity);

        public Task FlushAsync() => db.SaveChangesAsync(ct);

        public async Task LockProjectAsync(Guid projectId) =>
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM sdm.projects WHERE id = {projectId} FOR UPDATE", ct);

        public Task<GovernanceControl?> LockControlAsync(string scopeKey) =>
            db.Set<GovernanceControl>().FromSqlInterpolated($"SELECT * FROM sdm.governance_controls WHERE scope_key = {scopeKey} FOR UPDATE").FirstOrDefaultAsync(ct);

        public async Task LockTasksAsync(IEnumerable<Guid> taskIds)
        {
            var ids = taskIds.Distinct().Order().ToArray();
            if (ids.Length > 0)
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM sdm.development_tasks WHERE id = ANY({ids}) ORDER BY id FOR UPDATE", ct);
            }
        }

        // Proposals and grants are append-only (the runtime role has no UPDATE privilege, which SELECT ... FOR UPDATE
        // requires), so they serialize on transaction-scoped advisory locks keyed by kind and id instead.
        public Task LockProposalAsync(Guid proposalId) => AdvisoryAsync("proposal:" + proposalId.ToString("D"));

        public Task LockGrantAsync(Guid grantId) => AdvisoryAsync("grant:" + grantId.ToString("D"));

        private async Task AdvisoryAsync(string key) =>
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);

        public async Task<string?> UserRoleAsync(Guid userId)
        {
            if (!await db.Users.AnyAsync(u => u.Id == userId, ct))
            {
                return null;
            }

            var roles = await (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id where ur.UserId == userId select r.Name).ToListAsync(ct);
            return roles.Contains(Roles.Owner) ? Roles.Owner : roles.Contains(Roles.SyncService) ? Roles.SyncService : Roles.Member;
        }

        public Task CheckpointAsync(string name) => faults.CheckpointAsync(name, ct);
    }
}
