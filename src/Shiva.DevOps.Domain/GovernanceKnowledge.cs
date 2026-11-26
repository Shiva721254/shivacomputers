namespace Shiva.DevOps.Domain;

/// <summary>Immutable architecture decision revision. Revisions of one code form a supersession chain.</summary>
public sealed class ArchitectureDecision
{
    private ArchitectureDecision()
    {
        Code = Title = Context = Decision = Consequences = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public string Code { get; private set; }
    public int Revision { get; private set; }
    public string Title { get; private set; }
    public string Context { get; private set; }
    public string Decision { get; private set; }
    public string Consequences { get; private set; }
    public Guid? SupersedesId { get; private set; }
    public Guid AuthorId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>The next revision must supersede exactly the latest revision of the same code; a new code starts at 1.</summary>
    public static ArchitectureDecision Create(Guid projectId, string code, ArchitectureDecision? latest, Guid? supersedesId,
        string title, string context, string decision, string consequences, Guid authorId, DateTimeOffset now)
    {
        var clean = GovText.Code("code", code);
        if (latest is null && supersedesId is not null)
        {
            throw new GovernanceRuleException("invalid_supersession", "A first revision cannot supersede another decision.");
        }

        if (latest is not null && supersedesId != latest.Id)
        {
            throw new GovernanceRuleException("stale_revision", "A new revision must supersede the latest revision of the same decision code.");
        }

        return new ArchitectureDecision
        {
            Id = Guid.CreateVersion7(),
            ProjectId = projectId,
            Code = clean,
            Revision = (latest?.Revision ?? 0) + 1,
            Title = GovText.Required("title", title, 160),
            Context = GovText.Required("context", context, 8000, multiline: true),
            Decision = GovText.Required("decision", decision, 8000, multiline: true),
            Consequences = GovText.Required("consequences", consequences, 8000, multiline: true),
            SupersedesId = latest?.Id,
            AuthorId = authorId,
            CreatedAt = GovText.Micro(now),
        };
    }
}

public enum RiskState
{
    Open = 0,
    Mitigating = 1,
    Accepted = 2,
    Closed = 3,
}

/// <summary>Versioned risk or blocker. Accepting a risk is an administrative disposition, never an execution permission.</summary>
public sealed class RiskRecord
{
    private RiskRecord()
    {
        Code = Title = Description = Treatment = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid? TaskId { get; private set; }
    public string Code { get; private set; }
    public string Title { get; private set; }
    public string Description { get; private set; }
    public int Likelihood { get; private set; }
    public int Impact { get; private set; }
    public string Treatment { get; private set; }
    public Guid OwnerId { get; private set; }
    public DateTimeOffset? DueAt { get; private set; }
    public RiskState State { get; private set; }
    public string? DispositionReason { get; private set; }
    public long Version { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public int Score => Likelihood * Impact;

    public static RiskRecord Create(Guid projectId, Guid? taskId, string code, string title, string description, int likelihood, int impact,
        string treatment, Guid ownerId, DateTimeOffset? dueAt, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        ProjectId = projectId,
        TaskId = taskId,
        Code = GovText.Code("code", code),
        Title = GovText.Required("title", title, 160),
        Description = GovText.Required("description", description, 4000, multiline: true),
        Likelihood = Scale("likelihood", likelihood),
        Impact = Scale("impact", impact),
        Treatment = GovText.Required("treatment", treatment, 4000, multiline: true),
        OwnerId = ownerId,
        DueAt = dueAt is { } d ? GovText.Micro(d) : null,
        State = RiskState.Open,
        Version = 1,
        CreatedAt = GovText.Micro(now),
        UpdatedAt = GovText.Micro(now),
    };

    public void Update(string? title, string? description, int? likelihood, int? impact, string? treatment, Guid? ownerId, DateTimeOffset? dueAt,
        RiskState? state, string? reason, DateTimeOffset now)
    {
        if (title is null && description is null && likelihood is null && impact is null && treatment is null && ownerId is null && dueAt is null && state is null && reason is null)
        {
            throw new DomainValidationException("body", "Nothing to change.");
        }

        Title = title is null ? Title : GovText.Required("title", title, 160);
        Description = description is null ? Description : GovText.Required("description", description, 4000, multiline: true);
        Likelihood = likelihood is null ? Likelihood : Scale("likelihood", likelihood.Value);
        Impact = impact is null ? Impact : Scale("impact", impact.Value);
        Treatment = treatment is null ? Treatment : GovText.Required("treatment", treatment, 4000, multiline: true);
        OwnerId = ownerId ?? OwnerId;
        DueAt = dueAt is { } d ? GovText.Micro(d) : DueAt;
        var cleanReason = GovText.Optional("dispositionReason", reason, 1000, multiline: true);
        if (state is { } next && !Enum.IsDefined(next))
        {
            throw new DomainValidationException("state", "Unknown risk state.");
        }

        if (state is { } target && target != State)
        {
            // Accepting or closing needs a reason; so does reopening a disposed risk.
            var needsReason = target is RiskState.Accepted or RiskState.Closed || (State is RiskState.Accepted or RiskState.Closed);
            if (needsReason && cleanReason is null)
            {
                throw new DomainValidationException("dispositionReason", "A reason is required to accept, close or reopen a risk.");
            }

            State = target;
            DispositionReason = cleanReason ?? DispositionReason;
        }
        else if (cleanReason is not null)
        {
            DispositionReason = cleanReason;
        }

        if (State is RiskState.Accepted or RiskState.Closed && DispositionReason is null)
        {
            throw new DomainValidationException("dispositionReason", "Accepted or closed risks need a reason.");
        }

        Version++;
        UpdatedAt = GovText.Micro(now);
    }

    private static int Scale(string field, int value) =>
        value is >= 1 and <= 5 ? value : throw new DomainValidationException(field, "Use 1–5.");
}

/// <summary>Evidence reference: metadata only. Never fetched, never treated as verified evidence.</summary>
public sealed record EvidenceReference(string Label, string Reference, string? Digest);

/// <summary>Immutable handoff checkpoint with a digest over its canonical snapshot. Holds no credential.</summary>
public sealed class HandoffCheckpoint
{
    public const int MaxReferences = 20;

    private HandoffCheckpoint()
    {
        Summary = NextAction = EvidenceReferences = SnapshotDigest = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid? TaskId { get; private set; }
    public Guid? GrantId { get; private set; }
    public string Summary { get; private set; }
    public string NextAction { get; private set; }
    public string EvidenceReferences { get; private set; }
    public string SnapshotDigest { get; private set; }
    public Guid AuthorId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static HandoffCheckpoint Create(Guid projectId, Guid? taskId, Guid? grantId, string summary, string nextAction,
        IReadOnlyList<EvidenceReference>? references, Guid authorId, DateTimeOffset now)
    {
        var refs = ValidateReferences(references);
        var id = Guid.CreateVersion7();
        var created = GovText.Micro(now);
        var cleanSummary = GovText.Required("summary", summary, 12000, multiline: true);
        var cleanNext = GovText.Required("nextAction", nextAction, 4000, multiline: true);
        var refsJson = Canonical.SerializeText(refs.Select(r => (object?)Canonical.Obj(("digest", r.Digest), ("label", r.Label), ("reference", r.Reference))).ToList());
        var snapshot = Canonical.SerializeText(Canonical.Obj(
            ("authorId", authorId), ("createdAt", created), ("evidenceReferences", Canonical.Raw(refsJson)), ("evidenceVerified", false),
            ("grantId", grantId), ("id", id), ("nextAction", cleanNext), ("projectId", projectId), ("summary", cleanSummary), ("taskId", taskId)));
        return new HandoffCheckpoint
        {
            Id = id,
            ProjectId = projectId,
            TaskId = taskId,
            GrantId = grantId,
            Summary = cleanSummary,
            NextAction = cleanNext,
            EvidenceReferences = refsJson,
            SnapshotDigest = Canonical.Digest("handoff", snapshot),
            AuthorId = authorId,
            CreatedAt = created,
        };
    }

    public static IReadOnlyList<EvidenceReference> ValidateReferences(IReadOnlyList<EvidenceReference>? references)
    {
        if (references is null || references.Count > MaxReferences)
        {
            throw new DomainValidationException("evidenceReferences", $"At most {MaxReferences} references.");
        }

        return references.Select((r, i) =>
        {
            var label = GovText.Required($"evidenceReferences[{i}].label", r?.Label, 120);
            var reference = GovText.Required($"evidenceReferences[{i}].reference", r?.Reference, 300);
            if (reference.StartsWith(@"\\", StringComparison.Ordinal) || reference.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                throw new DomainValidationException($"evidenceReferences[{i}].reference", "UNC and file references are not allowed.");
            }

            var digest = r?.Digest is null ? null : (r.Digest.Length == 64 && r.Digest.All(char.IsAsciiHexDigitLower)
                ? r.Digest
                : throw new DomainValidationException($"evidenceReferences[{i}].digest", "Lowercase SHA-256 hex."));
            return new EvidenceReference(label, reference, digest);
        }).ToList();
    }
}
