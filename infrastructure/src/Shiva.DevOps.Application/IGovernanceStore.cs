using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

/// <summary>
/// Transactional unit of work for governance. Implementations run each write in one serializable PostgreSQL
/// transaction with deterministic row locks, commit only successful results, retry bounded serialization failures
/// before commit, never retry after an unknown commit outcome, and persist denial audits in a separate clean
/// transaction after rollback. Nothing is visible to callers before commit.
/// </summary>
public interface IGovernanceStore
{
    Task<GovResult<T>> WriteAsync<T>(Func<IGovernanceSession, Task<GovResult<T>>> work, CancellationToken ct);

    /// <summary>
    /// Preview unit of work: READ COMMITTED, commits only its own audit/drift rows. Previews never block or abort an
    /// emergency stop or revocation (no serializable read dependencies); each statement sees the latest committed state.
    /// </summary>
    Task<GovResult<T>> PreviewAsync<T>(Func<IGovernanceSession, Task<GovResult<T>>> work, CancellationToken ct);

    Task<GovResult<T>> ReadAsync<T>(Func<IGovernanceSession, Task<GovResult<T>>> work, CancellationToken ct);
}

/// <summary>EF-free view of the current transaction for application services.</summary>
public interface IGovernanceSession
{
    /// <summary>Server UTC time, truncated to database precision.</summary>
    DateTimeOffset Now { get; }

    CancellationToken Cancellation { get; }

    /// <summary>Untracked query for reads and validation.</summary>
    IQueryable<T> Query<T>() where T : class;

    /// <summary>Tracked query for rows that this transaction updates.</summary>
    IQueryable<T> Tracked<T>() where T : class;

    Task<List<T>> ListAsync<T>(IQueryable<T> query);

    Task<T?> FirstAsync<T>(IQueryable<T> query);

    Task<int> CountAsync<T>(IQueryable<T> query);

    Task<bool> AnyAsync<T>(IQueryable<T> query);

    void Add<T>(T entity) where T : class;

    void Remove<T>(T entity) where T : class;

    /// <summary>Writes pending changes inside the open transaction (still uncommitted, still rolled back on failure).</summary>
    Task FlushAsync();

    /// <summary>Locks the project row (graph edits, proposals and approvals serialize on it).</summary>
    Task LockProjectAsync(Guid projectId);

    /// <summary>Locks and returns the tracked control row, or null when it does not exist.</summary>
    Task<GovernanceControl?> LockControlAsync(string scopeKey);

    /// <summary>Locks task rows in ascending id order.</summary>
    Task LockTasksAsync(IEnumerable<Guid> taskIds);

    Task LockProposalAsync(Guid proposalId);

    Task LockGrantAsync(Guid grantId);

    /// <summary>
    /// Per-user preview quota lock (transaction-scoped advisory lock in a dedicated namespace, keyed by the immutable user id).
    /// Waits are bounded by the request cancellation and the database command timeout.
    /// </summary>
    Task LockPreviewQuotaAsync(Guid userId);

    /// <summary>Re-samples the authoritative server UTC clock (after waiting for a lock); updates <see cref="Now"/>.</summary>
    DateTimeOffset ResampleNow();

    /// <summary>The user's global role (Owner, Member, SyncService) or null when no such user exists.</summary>
    Task<string?> UserRoleAsync(Guid userId);

    /// <summary>Failure-injection checkpoint (no-op in production; used by isolated tests).</summary>
    Task CheckpointAsync(string name);
}

/// <summary>Named failure-injection checkpoints. The production implementation does nothing.</summary>
public interface IGovernanceFaults
{
    Task CheckpointAsync(string name, CancellationToken ct);
}

public sealed class NoGovernanceFaults : IGovernanceFaults
{
    public Task CheckpointAsync(string name, CancellationToken ct) => Task.CompletedTask;
}
