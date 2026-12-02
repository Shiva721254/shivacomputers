using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

public sealed record ReviewInput(string? CandidateDigest, ReviewVerdict Verdict, string? Notes);

public sealed record ReviewDto(Guid Id, Guid CandidateId, Guid ExecutionId, string CandidateDigest, Guid ReviewerId, string Verdict, string? Notes,
    DateTimeOffset CreatedAt);

/// <summary>
/// SDM-P03-F06 independent review. Any project member with detailed access (Auditor, or an Owner other than the one who
/// started the execution) may record one immutable verdict per candidate, bound to the candidate digest they saw.
/// </summary>
public sealed partial class GovernanceApprovalService
{
    public Task<GovResult<ReviewDto>> SubmitReviewAsync(GovCaller c, Guid projectId, Guid executionId, Mutation mutation, ReviewInput r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.candidate.review";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<ReviewDto>(s, c, level, GovNeed.Detail, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt,
                op => ReviewAsync(s, c, projectId, executionId, r, evt, op),
                async (id, status) => GovKernel.Replayed(await ReviewById(s, projectId, id), status), e => e.Id);
        }, ct);

    private static async Task<GovResult<ReviewDto>> ReviewAsync(IGovernanceSession s, GovCaller c, Guid projectId, Guid executionId, ReviewInput r, string evt, Guid op)
    {
        var execution = await s.FirstAsync(s.Query<ExecutionRequest>().Where(x => x.Id == executionId && x.ProjectId == projectId));
        var candidate = await s.FirstAsync(s.Query<ExecutionCandidate>().Where(x => x.ExecutionId == executionId && x.ProjectId == projectId));
        if (execution is null || candidate is null)
        {
            return GovResult<ReviewDto>.Fail(404, "not_found", "No candidate.");
        }

        if (await s.FirstAsync(s.Query<CandidateReview>().Where(x => x.CandidateId == candidate.Id && x.ReviewerId == c.UserId)) is not null)
        {
            return GovResult<ReviewDto>.Fail(409, "already_reviewed", "You already reviewed this candidate.");
        }

        var review = CandidateReview.Submit(candidate, execution, c.UserId, r.CandidateDigest, r.Verdict, r.Notes, s.Now);
        s.Add(review);
        s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"candidate {candidate.Id} {review.Verdict} ({candidate.Digest[..12]})", s.Now, op));
        await s.FlushAsync();
        return GovResult<ReviewDto>.Created(ToDto(review), $"/api/v1/projects/{projectId}/executions/{executionId}/candidate/reviews/{review.Id}");
    }

    public Task<GovResult<IReadOnlyList<ReviewDto>>> ListReviewsAsync(GovCaller c, Guid projectId, Guid executionId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<IReadOnlyList<ReviewDto>>(s, c, level, GovNeed.Detail, "governance.candidate.reviews", projectId) is { } denied)
            {
                return denied;
            }

            var rows = await s.ListAsync(s.Query<CandidateReview>().Where(x => x.ExecutionId == executionId && x.ProjectId == projectId).OrderBy(x => x.CreatedAt));
            return GovResult<IReadOnlyList<ReviewDto>>.Ok(rows.Select(ToDto).ToList());
        }, ct);

    private static async Task<GovResult<ReviewDto>> ReviewById(IGovernanceSession s, Guid projectId, Guid? id)
    {
        var row = id is null ? null : await s.FirstAsync(s.Query<CandidateReview>().Where(x => x.Id == id && x.ProjectId == projectId));
        return row is null ? GovResult<ReviewDto>.Fail(404, "not_found", "Not found.") : GovResult<ReviewDto>.Ok(ToDto(row));
    }

    private static ReviewDto ToDto(CandidateReview x) =>
        new(x.Id, x.CandidateId, x.ExecutionId, x.CandidateDigest, x.ReviewerId, x.Verdict.ToString(), x.Notes, x.CreatedAt);
}
