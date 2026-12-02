using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

/// <summary>What a runner holds while it executes one request. The fence must accompany every later write.</summary>
public sealed record ExecutionLease(Guid ExecutionId, Guid ProjectId, Guid GrantId, Guid TaskId, GovernanceOperation Operation,
    string BindingKey, string TargetRef, long Fence, string WorkerId, ExecutionBaseline Baseline, IReadOnlyList<ScopeRule> Scope);

/// <summary>The declared baseline the task was bound to (P02 task repository). The workspace (F03) must match it exactly.</summary>
public sealed record ExecutionBaseline(Guid RepositoryId, string CommitSha, string TreeSha);

public sealed record AgentResult(bool CandidateReady, string Summary, CandidateCapture? Candidate = null);

/// <summary>What the agent observed in the workspace (F05). The store re-verifies the scope before recording it.</summary>
public sealed record CandidateCapture(string Patch, IReadOnlyList<FileChange> Files, IReadOnlyList<CheckResult> Checks, TestSummary? Tests = null);

/// <summary>
/// P03-F04 port. The agent works only inside the isolated workspace (F03) and must stop promptly when the token is
/// cancelled (lease lost, emergency stop, revocation). Phase 3 registers no real AI agent.
/// </summary>
public interface IExecutionAgent
{
    Task<AgentResult> RunAsync(ExecutionLease lease, CancellationToken ct);
}

/// <summary>
/// P03-F02 runner persistence. Every method runs in its own short transaction and re-checks the governance controls,
/// the grant and the fence under a row lock, so a stop, revocation or stale worker always wins.
/// </summary>
public interface IExecutionRunStore
{
    /// <summary>Claims the oldest claimable execution, or cancels it (and returns null) when it may no longer run.</summary>
    Task<ExecutionLease?> ClaimNextAsync(string workerId, TimeSpan lease, CancellationToken ct);

    /// <summary>False when the lease was lost or the execution was stopped: the runner must abandon the work.</summary>
    Task<bool> RenewAsync(ExecutionLease lease, TimeSpan duration, CancellationToken ct);

    /// <summary>False when the outcome was refused (stale fence, expired lease, already finished).</summary>
    Task<bool> CompleteAsync(ExecutionLease lease, AgentResult result, CancellationToken ct);
}
