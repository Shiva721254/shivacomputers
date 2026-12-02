namespace Shiva.DevOps.Domain;

public enum ReviewVerdict
{
    Accept = 0,
    ChangesRequested = 1,
}

/// <summary>
/// SDM-P03-F06 independent review of one candidate. The reviewer is never the person who started the execution
/// (the runner is a system actor and cannot review), and the verdict is bound to the exact candidate digest the
/// reviewer saw. Reviews are immutable; a reviewer gives at most one verdict per candidate.
/// </summary>
public sealed class CandidateReview
{
    public const int MaxNotes = 4000;

    private CandidateReview()
    {
        CandidateDigest = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid CandidateId { get; private set; }
    public Guid ExecutionId { get; private set; }
    public string CandidateDigest { get; private set; }
    public Guid ReviewerId { get; private set; }
    public ReviewVerdict Verdict { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static CandidateReview Submit(ExecutionCandidate candidate, ExecutionRequest execution, Guid reviewerId, string? seenDigest,
        ReviewVerdict verdict, string? notes, DateTimeOffset now)
    {
        if (!string.Equals(seenDigest, candidate.Digest, StringComparison.Ordinal))
        {
            throw new GovernanceRuleException("digest_mismatch", "The review must name the exact candidate digest.");
        }

        if (reviewerId == Guid.Empty || reviewerId == execution.RequestedBy)
        {
            throw new GovernanceRuleException("reviewer_not_independent", "The person who started the execution cannot review its candidate.");
        }

        if (verdict == ReviewVerdict.ChangesRequested && string.IsNullOrWhiteSpace(notes))
        {
            throw new DomainValidationException("notes", "Explain which changes are requested.");
        }

        return new CandidateReview
        {
            Id = Guid.CreateVersion7(),
            ProjectId = candidate.ProjectId,
            CandidateId = candidate.Id,
            ExecutionId = candidate.ExecutionId,
            CandidateDigest = candidate.Digest,
            ReviewerId = reviewerId,
            Verdict = verdict,
            Notes = string.IsNullOrWhiteSpace(notes) ? null : GovText.Required("notes", notes, MaxNotes, multiline: true),
            CreatedAt = GovText.Micro(now),
        };
    }
}
