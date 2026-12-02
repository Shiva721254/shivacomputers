using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

public sealed record ExecutionRequestInput(Guid TaskId, GovernanceOperation Operation, string? BindingKey, string? TargetRef);

public sealed record CancelExecutionRequest(string? Reason);

public sealed record ExecutionDto(Guid Id, Guid GrantId, Guid TaskId, string Operation, string BindingKey, string TargetRef, string State,
    DateTimeOffset RequestedAt, Guid EvaluationId, IReadOnlyList<string> EvaluationReasons, DateTimeOffset? FinishedAt, string? FinishReason, long Version);

public sealed record CandidateDto(Guid Id, Guid ExecutionId, Guid TaskId, long Fence, string BaselineCommit, string BaselineTree,
    string PatchSha256, string Digest, string Document, string Patch, DateTimeOffset CreatedAt);

/// <summary>
/// SDM-P03-F01 execution requests. Admission re-runs the complete policy evaluation of the exact operation inside one
/// serializable transaction, with a current Owner MFA session that is recent; only an "allowed" decision admits. An
/// emergency stop or revocation committed first makes admission fail; one committed after it is handled by the runner.
/// </summary>
public sealed partial class GovernanceApprovalService
{
    private const string AllowedDecision = "PreviewAllowed";

    public Task<GovResult<ExecutionDto>> RequestExecutionAsync(GovCaller c, Guid projectId, Guid grantId, Mutation mutation, ExecutionRequestInput r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.execution.request";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<ExecutionDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            if (!GovernanceAccess.IsRecentSession(c, s.Now))
            {
                return GovKernel.Fail<ExecutionDto>(s, c, 403, "reauthentication_required", "Sign in again (with MFA) within the last 10 minutes to start an execution.", evt, projectId);
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt,
                op => AdmitAsync(s, c, projectId, grantId, r, evt, op),
                async (id, status) => GovKernel.Replayed(await ExecutionById(s, projectId, id), status), e => e.Id);
        }, ct);

    private async Task<GovResult<ExecutionDto>> AdmitAsync(IGovernanceSession s, GovCaller c, Guid projectId, Guid grantId, ExecutionRequestInput r, string evt, Guid op)
    {
        if (!ExecutionRequest.Executable.Contains(r.Operation))
        {
            return GovResult<ExecutionDto>.Fail(422, "operation_not_executable", "operation: Only LocalImplement and LocalVerify can be executed.");
        }

        // Lock order of the store: control → project → grant → tasks.
        var global = await s.LockControlAsync(GovernanceControl.GlobalKey);
        var project = await s.LockControlAsync(GovernanceControl.ProjectKey(projectId));
        await s.LockGrantAsync(grantId);
        var grant = await s.FirstAsync(s.Query<ExecutionGrant>().Where(g => g.Id == grantId && g.ProjectId == projectId));
        if (grant is null)
        {
            return GovResult<ExecutionDto>.Fail(404, "not_found", "Not found.");
        }

        await s.LockTasksAsync([r.TaskId]);
        if (await s.AnyAsync(s.Query<ExecutionRequest>().Where(x => x.TaskId == r.TaskId && x.ProjectId == projectId
                && (x.State == ExecutionState.Admitted || x.State == ExecutionState.Running))))
        {
            return GovResult<ExecutionDto>.Fail(409, "execution_active", "This task already has an active execution.");
        }

        var (decision, st, _) = await EvaluateGrantAsync(s, c, projectId, grant, new EvaluateRequest(r.TaskId, r.Operation, r.BindingKey, r.TargetRef, null, null, null));
        var evaluationId = Guid.CreateVersion7();
        if (decision != AllowedDecision)
        {
            var reasons = string.Join(',', st.Ordered.Take(5));
            return GovResult<ExecutionDto>.Fail(409, "execution_denied", $"The policy evaluation did not allow this execution ({decision}: {reasons}).",
                GovKernel.Audit(c, evt, AuditOutcome.Denied, projectId, $"grant {grant.GrantDigest[..12]} {r.Operation} {decision} {reasons}", s.Now, op));
        }

        var request = ExecutionRequest.Admit(projectId, grant, r.TaskId, r.Operation, r.BindingKey ?? string.Empty, r.TargetRef ?? string.Empty,
            c.UserId, s.Now, evaluationId, st.Ordered, global?.Epoch ?? grant.GlobalEpoch, project?.Epoch ?? grant.ProjectEpoch);
        s.Add(request);
        s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"execution {request.Id} admitted under grant {grant.GrantDigest[..12]} {r.Operation}", s.Now, op));
        await s.FlushAsync();
        await s.CheckpointAsync("execution.before-commit");
        return GovResult<ExecutionDto>.Created(ToDto(request), $"/api/v1/projects/{projectId}/executions/{request.Id}", request.Version);
    }

    public Task<GovResult<ExecutionDto>> CancelExecutionAsync(GovCaller c, Guid projectId, Guid executionId, Mutation mutation, CancelExecutionRequest r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.execution.cancel";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<ExecutionDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                var request = await s.FirstAsync(s.Tracked<ExecutionRequest>().Where(x => x.Id == executionId && x.ProjectId == projectId));
                if (request is null)
                {
                    return GovResult<ExecutionDto>.Fail(404, "not_found", "Not found.");
                }

                var reason = GovText.Required("reason", r.Reason, 500);
                if (request.Cancel(s.Now, "Owner: " + reason))
                {
                    s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"execution {request.Id} cancelled", s.Now, op));
                    await s.FlushAsync();
                }

                return GovResult<ExecutionDto>.Ok(ToDto(request), request.Version);
            }, async (id, status) => GovKernel.Replayed(await ExecutionById(s, projectId, id), status), e => e.Id);
        }, ct);

    public Task<GovResult<ExecutionDto>> GetExecutionAsync(GovCaller c, Guid projectId, Guid executionId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<ExecutionDto>(s, c, level, GovNeed.Detail, "governance.execution.read", projectId) is { } denied)
            {
                return denied;
            }

            return await ExecutionById(s, projectId, executionId);
        }, ct);

    public Task<GovResult<Page<ExecutionDto>>> ListExecutionsAsync(GovCaller c, Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<Page<ExecutionDto>>(s, c, level, GovNeed.Detail, "governance.execution.list", projectId) is { } denied)
            {
                return denied;
            }

            var take = GovKernel.Limit(limit);
            var q = s.Query<ExecutionRequest>().Where(x => x.ProjectId == projectId);
            if (GovKernel.ReadCursor(cursor, "executions", projectId, string.Empty) is { } after)
            {
                q = q.Where(x => x.Id.CompareTo(after) > 0);
            }

            var rows = await s.ListAsync(q.OrderBy(x => x.Id).Take(take + 1));
            return GovResult<Page<ExecutionDto>>.Ok(GovKernel.ToPage(rows, take, x => x.Id, ToDto, "executions", projectId, string.Empty));
        }, ct);

    /// <summary>P03-F01: an emergency stop (project, or global when projectId is null) cancels every active execution in scope.</summary>
    private static async Task CancelActiveExecutionsAsync(IGovernanceSession s, GovCaller c, Guid? projectId, string reason, Guid op)
    {
        var q = s.Tracked<ExecutionRequest>().Where(x => x.State == ExecutionState.Admitted || x.State == ExecutionState.Running);
        if (projectId is { } p)
        {
            q = q.Where(x => x.ProjectId == p);
        }

        foreach (var request in await s.ListAsync(q.OrderBy(x => x.Id)))
        {
            request.Cancel(s.Now, reason);
            s.Add(GovKernel.Audit(c, "governance.execution.cancel", AuditOutcome.Succeeded, request.ProjectId, $"execution {request.Id} cancelled: {reason}", s.Now, op));
        }
    }

    private static async Task CancelGrantExecutionsAsync(IGovernanceSession s, GovCaller c, Guid grantId, string reason, Guid op)
    {
        var active = await s.ListAsync(s.Tracked<ExecutionRequest>()
            .Where(x => x.GrantId == grantId && (x.State == ExecutionState.Admitted || x.State == ExecutionState.Running)).OrderBy(x => x.Id));
        foreach (var request in active)
        {
            request.Cancel(s.Now, reason);
            s.Add(GovKernel.Audit(c, "governance.execution.cancel", AuditOutcome.Succeeded, request.ProjectId, $"execution {request.Id} cancelled: {reason}", s.Now, op));
        }
    }

    /// <summary>F05: the verified candidate of an execution (document, digest and patch), or 404 while there is none.</summary>
    public Task<GovResult<CandidateDto>> GetCandidateAsync(GovCaller c, Guid projectId, Guid executionId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<CandidateDto>(s, c, level, GovNeed.Detail, "governance.candidate.read", projectId) is { } denied)
            {
                return denied;
            }

            var row = await s.FirstAsync(s.Query<ExecutionCandidate>().Where(x => x.ExecutionId == executionId && x.ProjectId == projectId));
            return row is null ? GovResult<CandidateDto>.Fail(404, "not_found", "No candidate.") : GovResult<CandidateDto>.Ok(
                new CandidateDto(row.Id, row.ExecutionId, row.TaskId, row.Fence, row.BaselineCommit, row.BaselineTree, row.PatchSha256, row.Digest,
                    row.Document, row.Patch, row.CreatedAt));
        }, ct);

    private static async Task<GovResult<ExecutionDto>> ExecutionById(IGovernanceSession s, Guid projectId, Guid? id)
    {
        var row = id is null ? null : await s.FirstAsync(s.Query<ExecutionRequest>().Where(x => x.Id == id && x.ProjectId == projectId));
        return row is null ? GovResult<ExecutionDto>.Fail(404, "not_found", "Not found.") : GovResult<ExecutionDto>.Ok(ToDto(row), row.Version);
    }

    private static ExecutionDto ToDto(ExecutionRequest x) => new(x.Id, x.GrantId, x.TaskId, x.Operation.ToString(), x.BindingKey, x.TargetRef,
        x.State.ToString(), x.RequestedAt, x.EvaluationId, x.EvaluationReasons.Length == 0 ? [] : x.EvaluationReasons.Split(','), x.FinishedAt, x.FinishReason, x.Version);
}
