namespace Shiva.DevOps.Domain;

public enum IntegrationOutcome
{
    Integrate = 0,
    Reject = 1,
}

/// <summary>
/// SDM-P03-F07 owner decision on one candidate (owner decision A, 2 Dec 2026: integration always requires an independent
/// Accept). Integrate needs at least one Accept on the exact digest and no outstanding ChangesRequested; Reject needs a
/// reason. One decision per candidate, immutable. Integration produces a patch bundle to download; SDM never pushes.
/// </summary>
public sealed class IntegrationDecision
{
    private IntegrationDecision()
    {
        CandidateDigest = BundleSha256 = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid CandidateId { get; private set; }
    public Guid ExecutionId { get; private set; }
    public string CandidateDigest { get; private set; }
    public IntegrationOutcome Outcome { get; private set; }
    public Guid DecidedBy { get; private set; }
    public string? Reason { get; private set; }
    public string BundleSha256 { get; private set; }
    public DateTimeOffset DecidedAt { get; private set; }

    public static IntegrationDecision Decide(ExecutionCandidate candidate, IReadOnlyList<CandidateReview> reviews, Guid ownerId, string? seenDigest,
        IntegrationOutcome outcome, string? reason, DateTimeOffset now)
    {
        if (!string.Equals(seenDigest, candidate.Digest, StringComparison.Ordinal))
        {
            throw new GovernanceRuleException("digest_mismatch", "The decision must name the exact candidate digest.");
        }

        if (outcome == IntegrationOutcome.Integrate && ReviewBlocker(candidate, reviews) is { } blocker)
        {
            throw new GovernanceRuleException(blocker, blocker == "review_required"
                ? "An independent reviewer must accept this candidate first."
                : "A reviewer requested changes; this candidate cannot be integrated.");
        }

        if (outcome == IntegrationOutcome.Reject && string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainValidationException("reason", "Give a reason for rejecting.");
        }

        return new IntegrationDecision
        {
            Id = Guid.CreateVersion7(),
            ProjectId = candidate.ProjectId,
            CandidateId = candidate.Id,
            ExecutionId = candidate.ExecutionId,
            CandidateDigest = candidate.Digest,
            Outcome = outcome,
            DecidedBy = ownerId,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : GovText.Required("reason", reason, 2000, multiline: true),
            BundleSha256 = candidate.PatchSha256,
            DecidedAt = GovText.Micro(now),
        };
    }

    private static string? ReviewBlocker(ExecutionCandidate candidate, IReadOnlyList<CandidateReview> reviews)
    {
        var bound = reviews.Where(r => r.CandidateId == candidate.Id && r.CandidateDigest == candidate.Digest).ToList();
        if (bound.Any(r => r.Verdict == ReviewVerdict.ChangesRequested))
        {
            return "changes_requested";
        }

        return bound.Any(r => r.Verdict == ReviewVerdict.Accept) ? null : "review_required";
    }
}
