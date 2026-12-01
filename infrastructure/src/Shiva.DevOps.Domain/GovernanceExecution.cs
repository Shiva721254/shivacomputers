namespace Shiva.DevOps.Domain;

/// <summary>Lifecycle of one contained execution (SDM-P03-F01). Terminal states never change again.</summary>
public enum ExecutionState
{
    Admitted = 0,
    Running = 1,
    CandidateReady = 2,
    Failed = 3,
    Cancelled = 4,
}

/// <summary>
/// An admitted request to execute one task under one Active grant. It is created only after a full policy evaluation
/// of the exact operation returned "allowed" inside the same serializable transaction, and it records that evaluation.
/// Admission is not execution: the runner (F02) claims Admitted requests; stop, revocation and drift cancel them.
/// </summary>
public sealed class ExecutionRequest
{
    /// <summary>Operations that may be executed in Phase 3. Publish and integrate stay non-executable.</summary>
    public static readonly IReadOnlySet<GovernanceOperation> Executable = new HashSet<GovernanceOperation> { GovernanceOperation.LocalImplement, GovernanceOperation.LocalVerify };

    private ExecutionRequest()
    {
        BindingKey = TargetRef = EvaluationReasons = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid GrantId { get; private set; }
    public Guid TaskId { get; private set; }
    public GovernanceOperation Operation { get; private set; }
    public string BindingKey { get; private set; }
    public string TargetRef { get; private set; }
    public ExecutionState State { get; private set; }
    public Guid RequestedBy { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    public Guid EvaluationId { get; private set; }
    public string EvaluationReasons { get; private set; }
    public long GlobalEpoch { get; private set; }
    public long ProjectEpoch { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }
    public string? FinishReason { get; private set; }
    public long Version { get; private set; }

    public bool IsActive => State is ExecutionState.Admitted or ExecutionState.Running;

    public static ExecutionRequest Admit(Guid projectId, ExecutionGrant grant, Guid taskId, GovernanceOperation operation, string bindingKey,
        string targetRef, Guid requestedBy, DateTimeOffset now, Guid evaluationId, IEnumerable<string> reasons, long globalEpoch, long projectEpoch)
    {
        if (!Executable.Contains(operation))
        {
            throw new GovernanceRuleException("operation_not_executable", $"{operation} cannot be executed in Phase 3.");
        }

        if (grant.ProjectId != projectId || now >= grant.ExpiresAt)
        {
            throw new GovernanceRuleException("grant_not_active", "The grant is not active for this project.");
        }

        return new ExecutionRequest
        {
            Id = Guid.CreateVersion7(),
            ProjectId = projectId,
            GrantId = grant.Id,
            TaskId = taskId,
            Operation = operation,
            BindingKey = bindingKey,
            TargetRef = targetRef,
            State = ExecutionState.Admitted,
            RequestedBy = requestedBy,
            RequestedAt = now,
            EvaluationId = evaluationId,
            EvaluationReasons = string.Join(',', reasons),
            GlobalEpoch = globalEpoch,
            ProjectEpoch = projectEpoch,
            Version = 1,
        };
    }

    /// <summary>Owner cancellation or an automatic stop (emergency stop, revocation, drift). Idempotent on terminal states.</summary>
    public bool Cancel(DateTimeOffset now, string reason)
    {
        if (!IsActive)
        {
            return false;
        }

        Finish(ExecutionState.Cancelled, now, reason);
        return true;
    }

    private void Finish(ExecutionState state, DateTimeOffset now, string reason)
    {
        State = state;
        FinishedAt = now;
        FinishReason = reason.Length > 500 ? reason[..500] : reason;
        Version++;
    }
}
