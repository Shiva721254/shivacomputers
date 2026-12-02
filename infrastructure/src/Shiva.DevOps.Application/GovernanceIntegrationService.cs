using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

public sealed record IntegrationInput(string? CandidateDigest, IntegrationOutcome Outcome, string? Reason);

public sealed record IntegrationDto(Guid Id, Guid CandidateId, Guid ExecutionId, string CandidateDigest, string Outcome, Guid DecidedBy, string? Reason,
    string BundleSha256, string BundleFileName, DateTimeOffset DecidedAt);

public sealed record DeliveryDto(Guid Id, string State, string TargetRef, string BaseRef, string? CommitSha, long? PullRequestNumber, string? PullRequestUrl,
    int Attempts, string? LastError, DateTimeOffset NextAttemptAt, DateTimeOffset UpdatedAt);

public sealed record BundleDto(string FileName, string Sha256, string Patch);

/// <summary>
/// SDM-P03-F07 owner integration decision: Owner with MFA and a recent session, no emergency stop, an independent
/// Accept bound to the digest. The result is a downloadable patch bundle with its SHA-256; nothing is pushed anywhere.
/// </summary>
public sealed partial class GovernanceApprovalService
{
    public Task<GovResult<IntegrationDto>> DecideIntegrationAsync(GovCaller c, Guid projectId, Guid executionId, Mutation mutation, IntegrationInput r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.candidate.integration";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<IntegrationDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            if (!GovernanceAccess.IsRecentSession(c, s.Now))
            {
                return GovKernel.Fail<IntegrationDto>(s, c, 403, "reauthentication_required", "Sign in again (with MFA) within the last 10 minutes to decide.", evt, projectId);
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt,
                op => DecideAsync(s, c, projectId, executionId, r, evt, op),
                async (id, status) => GovKernel.Replayed(await DecisionById(s, projectId, id), status), e => e.Id);
        }, ct);

    private static async Task<GovResult<IntegrationDto>> DecideAsync(IGovernanceSession s, GovCaller c, Guid projectId, Guid executionId, IntegrationInput r, string evt, Guid op)
    {
        var global = await s.LockControlAsync(GovernanceControl.GlobalKey);
        var project = await s.LockControlAsync(GovernanceControl.ProjectKey(projectId));
        if (r.Outcome == IntegrationOutcome.Integrate && (global?.IsStopped != false || project?.IsStopped == true))
        {
            return GovResult<IntegrationDto>.Fail(409, "emergency_stop", "Integration is blocked while an emergency stop is active.");
        }

        var candidate = await s.FirstAsync(s.Query<ExecutionCandidate>().Where(x => x.ExecutionId == executionId && x.ProjectId == projectId));
        if (candidate is null)
        {
            return GovResult<IntegrationDto>.Fail(404, "not_found", "No candidate.");
        }

        if (await s.AnyAsync(s.Query<IntegrationDecision>().Where(x => x.CandidateId == candidate.Id)))
        {
            return GovResult<IntegrationDto>.Fail(409, "already_decided", "This candidate already has a decision.");
        }

        var reviews = await s.ListAsync(s.Query<CandidateReview>().Where(x => x.CandidateId == candidate.Id));
        var decision = IntegrationDecision.Decide(candidate, reviews, c.UserId, r.CandidateDigest, r.Outcome, r.Reason, s.Now);
        s.Add(decision);
        if (decision.Outcome == IntegrationOutcome.Integrate)
        {
            // P04-F04: queue delivery (push to the approved target ref + PR into the baseline ref). It only proceeds while
            // GitHub:WriteMode=Enabled and no emergency stop is active; merging stays with the owner.
            var execution = await s.FirstAsync(s.Query<ExecutionRequest>().Where(x => x.Id == executionId));
            var bindings = await s.ListAsync(s.Query<TaskRepository>().Where(b => b.TaskId == execution!.TaskId));
            s.Add(Delivery.Plan(candidate, execution!, bindings.Single(b => b.BindingKey == execution!.BindingKey).RefName, s.Now));
        }

        s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"candidate {candidate.Id} {decision.Outcome} ({candidate.Digest[..12]})", s.Now, op));
        await s.FlushAsync();
        return GovResult<IntegrationDto>.Created(ToDto(decision, candidate), $"/api/v1/projects/{projectId}/executions/{executionId}/candidate/integration");
    }

    public Task<GovResult<IntegrationDto>> GetIntegrationAsync(GovCaller c, Guid projectId, Guid executionId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<IntegrationDto>(s, c, level, GovNeed.Detail, "governance.candidate.integration.read", projectId) is { } denied)
            {
                return denied;
            }

            var row = await s.FirstAsync(s.Query<IntegrationDecision>().Where(x => x.ExecutionId == executionId && x.ProjectId == projectId));
            return await DecisionById(s, projectId, row?.Id);
        }, ct);

    /// <summary>The patch bundle, only after an Integrate decision. Owner only: it is the artifact that leaves SDM.</summary>
    public Task<GovResult<BundleDto>> GetBundleAsync(GovCaller c, Guid projectId, Guid executionId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<BundleDto>(s, c, level, GovNeed.Owner, "governance.candidate.bundle", projectId) is { } denied)
            {
                return denied;
            }

            var decision = await s.FirstAsync(s.Query<IntegrationDecision>().Where(x => x.ExecutionId == executionId && x.ProjectId == projectId
                && x.Outcome == IntegrationOutcome.Integrate));
            var candidate = decision is null ? null : await s.FirstAsync(s.Query<ExecutionCandidate>().Where(x => x.Id == decision.CandidateId));
            return candidate is null
                ? GovResult<BundleDto>.Fail(404, "not_found", "No integrated candidate.")
                : GovResult<BundleDto>.Ok(new BundleDto(BundleName(candidate), candidate.PatchSha256, candidate.Patch));
        }, ct);

    /// <summary>P04-F05: delivery status of an integrated candidate (404 when none was queued).</summary>
    public Task<GovResult<DeliveryDto>> GetDeliveryAsync(GovCaller c, Guid projectId, Guid executionId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<DeliveryDto>(s, c, level, GovNeed.Detail, "governance.delivery.read", projectId) is { } denied)
            {
                return denied;
            }

            var d = await s.FirstAsync(s.Query<Delivery>().Where(x => x.ExecutionId == executionId && x.ProjectId == projectId));
            return d is null ? GovResult<DeliveryDto>.Fail(404, "not_found", "No delivery.") : GovResult<DeliveryDto>.Ok(new DeliveryDto(d.Id, d.State.ToString(),
                d.TargetRef, d.BaseRef, d.CommitSha, d.PullRequestNumber, d.PullRequestUrl, d.Attempts, d.LastError, d.NextAttemptAt, d.UpdatedAt));
        }, ct);

    private static async Task<GovResult<IntegrationDto>> DecisionById(IGovernanceSession s, Guid projectId, Guid? id)
    {
        var row = id is null ? null : await s.FirstAsync(s.Query<IntegrationDecision>().Where(x => x.Id == id && x.ProjectId == projectId));
        var candidate = row is null ? null : await s.FirstAsync(s.Query<ExecutionCandidate>().Where(x => x.Id == row.CandidateId));
        return row is null || candidate is null ? GovResult<IntegrationDto>.Fail(404, "not_found", "No decision.") : GovResult<IntegrationDto>.Ok(ToDto(row, candidate));
    }

    private static string BundleName(ExecutionCandidate c) => $"sdm-{c.ExecutionId:N}-{c.Digest[..12]}.patch";

    private static IntegrationDto ToDto(IntegrationDecision d, ExecutionCandidate c) =>
        new(d.Id, d.CandidateId, d.ExecutionId, d.CandidateDigest, d.Outcome.ToString(), d.DecidedBy, d.Reason, d.BundleSha256, BundleName(c), d.DecidedAt);
}
