using Microsoft.EntityFrameworkCore;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure;

/// <summary>
/// P03-F02. Short serializable transactions; the execution row is locked FOR UPDATE (claims skip rows other runners
/// hold). Before a claim and at every heartbeat the store checks the emergency-stop controls, their epochs and the
/// grant, and cancels the execution when any of them no longer allows it.
/// </summary>
public sealed class ExecutionRunStore(SdmDbContext db, TimeProvider time) : IExecutionRunStore
{
    private const string Actor = "system:runner";

    public async Task<ExecutionLease?> ClaimNextAsync(string workerId, TimeSpan lease, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var now = GovText.Micro(time.GetUtcNow());
        var request = await db.Set<ExecutionRequest>().FromSqlInterpolated($"""
            SELECT * FROM sdm.execution_requests
            WHERE state = 'Admitted' OR (state = 'Running' AND lease_expires_at <= {now})
            ORDER BY requested_at, id LIMIT 1 FOR UPDATE SKIP LOCKED
            """).SingleOrDefaultAsync(ct);
        if (request is null)
        {
            return null;
        }

        ExecutionLease? result = null;
        if (await StopReasonAsync(request, now, ct) is { } reason)
        {
            request.Cancel(now, reason);
            Audit(request, "governance.execution.cancel", AuditOutcome.Succeeded, $"execution {request.Id} cancelled before start: {reason}", now);
        }
        else
        {
            var fence = request.Claim(workerId, now, lease);
            Audit(request, "governance.execution.claim", AuditOutcome.Succeeded, $"execution {request.Id} claimed by {workerId} fence {fence}", now);
            result = await ToLeaseAsync(request, workerId, ct);
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return result;
    }

    public async Task<bool> RenewAsync(ExecutionLease lease, TimeSpan duration, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var now = GovText.Micro(time.GetUtcNow());
        var request = await LockAsync(lease.ExecutionId, ct);
        if (request is null || !request.HoldsLease(lease.Fence, now))
        {
            return false;
        }

        if (await StopReasonAsync(request, now, ct) is { } reason)
        {
            request.Cancel(now, reason);
            Audit(request, "governance.execution.cancel", AuditOutcome.Succeeded, $"execution {request.Id} cancelled while running: {reason}", now);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return false;
        }

        request.Renew(lease.Fence, now, duration);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    public async Task<bool> CompleteAsync(ExecutionLease lease, AgentResult result, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var now = GovText.Micro(time.GetUtcNow());
        var request = await LockAsync(lease.ExecutionId, ct);
        if (request is null || !request.HoldsLease(lease.Fence, now))
        {
            return false;
        }

        result = await VerifyCandidateAsync(request, lease, result, now, ct);
        request.Complete(lease.Fence, now, result.CandidateReady, result.Summary);

        Audit(request, "governance.execution.finish", result.CandidateReady ? AuditOutcome.Succeeded : AuditOutcome.Failed,
            $"execution {request.Id} {request.State} (fence {lease.Fence})", now);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return true;
    }

    /// <summary>
    /// F05: a ready result counts only with a capture whose every file is inside the grant scope (re-read from the
    /// database, not trusted from the worker) and whose patch fits; it is then stored as the immutable candidate.
    /// For LocalVerify the workspace must be unchanged and no candidate is stored.
    /// </summary>
    private async Task<AgentResult> VerifyCandidateAsync(ExecutionRequest r, ExecutionLease lease, AgentResult result, DateTimeOffset now, CancellationToken ct)
    {
        if (!result.CandidateReady)
        {
            return result;
        }

        if (result.Candidate is not { } capture)
        {
            return new AgentResult(false, "Candidate rejected: nothing captured");
        }

        if (r.Operation == GovernanceOperation.LocalVerify)
        {
            return capture.Files.Count == 0 ? result : new AgentResult(false, "Candidate rejected: verification changed files");
        }

        if (CandidateScope.Violation(capture.Files, await ScopeAsync(r, ct)) is { } violation)
        {
            return new AgentResult(false, $"Candidate rejected: {violation}");
        }

        try
        {
            db.Add(ExecutionCandidate.Create(r, lease.Fence, lease.Baseline.CommitSha, lease.Baseline.TreeSha, capture.Patch, capture.Files, capture.Checks, capture.Tests, now));
            return result;
        }
        catch (GovernanceRuleException ex)
        {
            return new AgentResult(false, $"Candidate rejected: {ex.Code}");
        }
    }

    private Task<ExecutionRequest?> LockAsync(Guid id, CancellationToken ct) =>
        db.Set<ExecutionRequest>().FromSqlInterpolated($"SELECT * FROM sdm.execution_requests WHERE id = {id} FOR UPDATE").SingleOrDefaultAsync(ct);

    /// <summary>Why the execution may no longer run, or null. Stop and epoch changes, revocation and expiry all count.</summary>
    private async Task<string?> StopReasonAsync(ExecutionRequest r, DateTimeOffset now, CancellationToken ct)
    {
        var global = await db.Set<GovernanceControl>().AsNoTracking().SingleOrDefaultAsync(c => c.ScopeKey == GovernanceControl.GlobalKey, ct);
        var project = await db.Set<GovernanceControl>().AsNoTracking().SingleOrDefaultAsync(c => c.ScopeKey == GovernanceControl.ProjectKey(r.ProjectId), ct);
        if (global is null || global.IsStopped || project?.IsStopped == true)
        {
            return "Emergency stop";
        }

        if (global.Epoch != r.GlobalEpoch || (project?.Epoch ?? r.ProjectEpoch) != r.ProjectEpoch)
        {
            return "Governance epoch changed";
        }

        if (await db.Set<GrantRevocation>().AsNoTracking().AnyAsync(x => x.GrantId == r.GrantId, ct))
        {
            return "Grant revoked or invalidated";
        }

        var grant = await db.Set<ExecutionGrant>().AsNoTracking().SingleAsync(g => g.Id == r.GrantId, ct);
        return now >= grant.ExpiresAt ? "Grant expired" : null;
    }

    private void Audit(ExecutionRequest r, string type, AuditOutcome outcome, string detail, DateTimeOffset now) =>
        db.Add(AuditEvent.Record(Actor, type, outcome, r.Id.ToString("N")[..32], now, projectId: r.ProjectId, detail: detail));

    private async Task<ExecutionLease> ToLeaseAsync(ExecutionRequest r, string workerId, CancellationToken ct)
    {
        var bindings = await db.Set<TaskRepository>().AsNoTracking().Where(b => b.TaskId == r.TaskId).ToListAsync(ct);
        var b = bindings.Single(x => x.BindingKey == r.BindingKey);
        return new(r.Id, r.ProjectId, r.GrantId, r.TaskId, r.Operation, r.BindingKey, r.TargetRef, r.FencingVersion, workerId,
            new ExecutionBaseline(b.RepositoryId, b.CommitSha, b.TreeSha), await ScopeAsync(r, ct));
    }

    private async Task<IReadOnlyList<ScopeRule>> ScopeAsync(ExecutionRequest r, CancellationToken ct)
    {
        var entries = await db.Set<GrantScopeEntry>().AsNoTracking().Where(e => e.GrantId == r.GrantId && e.BindingKey == r.BindingKey).ToListAsync(ct);
        return entries.Select(e => new ScopeRule(e.BindingKey, e.Path, e.ChangeKind, e.ExpectedBlob, e.ExpectedMode, e.AllowedMode)).ToList();
    }
}

/// <summary>Default agent in Phase 3 until F04: refuses to do anything, so no execution can succeed by accident.</summary>
public sealed class NoExecutionAgent : IExecutionAgent
{
    public Task<AgentResult> RunAsync(ExecutionLease lease, CancellationToken ct) =>
        Task.FromResult(new AgentResult(false, "No execution agent is enabled (Agent:Mode=None)."));
}
