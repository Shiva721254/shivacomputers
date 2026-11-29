using System.Text.Json;

namespace Shiva.DevOps.Domain;

/// <summary>Closed set of operations. Anything else (force push, delete ref, deploy, secrets…) does not exist.</summary>
public enum GovernanceOperation
{
    PlanAssignment = 0,
    LocalImplement = 1,
    LocalVerify = 2,
    FeaturePublish = 3,
    DevelopIntegrate = 4,
}

public enum GateKind
{
    Intrinsic = 0,
    IndependentEvidence = 1,
}

/// <summary>Typed restrictive policy profile. No scripts, regexes or expressions; deny always wins.</summary>
public sealed record PolicyProfile(
    IReadOnlyList<GovernanceOperation> AllowedOperations,
    IReadOnlyList<string> AllowedRefPrefixes,
    IReadOnlyList<string> ProtectedPaths,
    int MaxGrantHours,
    int MaxScopeEntries,
    bool RequireIndependentReview)
{
    public const int HardMaxGrantHours = 168;
    public const int DefaultGrantHours = 24;
    public const int HardMaxScopeEntries = 500;

    /// <summary>The built-in default: local-only operations, feature/remediation refs, 24h default, hard caps.</summary>
    public static readonly PolicyProfile BuiltIn = new(
        [GovernanceOperation.PlanAssignment, GovernanceOperation.LocalImplement, GovernanceOperation.LocalVerify],
        ["feature/", "remediation/"],
        [],
        HardMaxGrantHours,
        HardMaxScopeEntries,
        false);

    /// <summary>Validates and normalizes (sorted, distinct) so the canonical form and digest are stable.</summary>
    public static PolicyProfile Validate(PolicyProfile? profile)
    {
        if (profile is null)
        {
            throw new DomainValidationException("profile", "Required.");
        }

        if (profile.AllowedOperations is null || profile.AllowedOperations.Count > 5 || profile.AllowedOperations.Any(o => !Enum.IsDefined(o)))
        {
            throw new DomainValidationException("profile.allowedOperations", "Unknown operation.");
        }

        if (profile.AllowedRefPrefixes is null || profile.AllowedRefPrefixes.Count is < 1 or > 20)
        {
            throw new DomainValidationException("profile.allowedRefPrefixes", "Provide 1–20 prefixes.");
        }

        foreach (var prefix in profile.AllowedRefPrefixes)
        {
            // Boundaries: a prefix is a whole number of segments ending with '/', inside feature/ or remediation/.
            if (prefix is null || !prefix.EndsWith('/') || !GovernanceRefs.IsWorkRef(prefix + "x"))
            {
                throw new DomainValidationException("profile.allowedRefPrefixes", "Prefixes must be feature/… or remediation/… segments ending with '/'.");
            }
        }

        if (profile.ProtectedPaths is null || profile.ProtectedPaths.Count > 200)
        {
            throw new DomainValidationException("profile.protectedPaths", "At most 200 exact paths.");
        }

        var paths = profile.ProtectedPaths.Select((p, i) => ScopePaths.Validate(p, $"profile.protectedPaths[{i}]")).ToList();
        ScopePaths.EnsureNoCollisions(paths, "profile.protectedPaths");
        if (profile.MaxGrantHours is < 1 or > HardMaxGrantHours)
        {
            throw new DomainValidationException("profile.maxGrantHours", $"1–{HardMaxGrantHours} hours.");
        }

        if (profile.MaxScopeEntries is < 1 or > HardMaxScopeEntries)
        {
            throw new DomainValidationException("profile.maxScopeEntries", $"1–{HardMaxScopeEntries} entries.");
        }

        return new PolicyProfile(
            profile.AllowedOperations.Distinct().Order().ToList(),
            profile.AllowedRefPrefixes.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(),
            paths.Order(StringComparer.Ordinal).ToList(),
            profile.MaxGrantHours,
            profile.MaxScopeEntries,
            profile.RequireIndependentReview);
    }

    public string CanonicalText() => Canonical.SerializeText(Canonical.Obj(
        ("allowedOperations", AllowedOperations.Select(o => (object?)o.ToString()).ToList()),
        ("allowedRefPrefixes", AllowedRefPrefixes.Select(p => (object?)p).ToList()),
        ("maxGrantHours", MaxGrantHours),
        ("maxScopeEntries", MaxScopeEntries),
        ("protectedPaths", ProtectedPaths.Select(p => (object?)p).ToList()),
        ("requireIndependentReview", RequireIndependentReview)));

    public static PolicyProfile Parse(string canonicalText)
    {
        using var doc = JsonDocument.Parse(canonicalText);
        var r = doc.RootElement;
        return new PolicyProfile(
            r.GetProperty("allowedOperations").EnumerateArray().Select(e => Enum.Parse<GovernanceOperation>(e.GetString()!)).ToList(),
            r.GetProperty("allowedRefPrefixes").EnumerateArray().Select(e => e.GetString()!).ToList(),
            r.GetProperty("protectedPaths").EnumerateArray().Select(e => e.GetString()!).ToList(),
            r.GetProperty("maxGrantHours").GetInt32(),
            r.GetProperty("maxScopeEntries").GetInt32(),
            r.GetProperty("requireIndependentReview").GetBoolean());
    }
}

/// <summary>Effective policy: deny-wins intersection of the hard limits, the project profile and a repository profile.</summary>
public sealed record EffectivePolicy(
    IReadOnlySet<GovernanceOperation> Operations,
    IReadOnlyList<IReadOnlyList<string>> RefPrefixSets,
    IReadOnlySet<string> ProtectedPaths,
    int MaxGrantHours,
    int MaxScopeEntries,
    bool RequireIndependentReview)
{
    /// <summary>Policy absence means the built-in default; an assigned profile can only narrow the hard limits.</summary>
    public static EffectivePolicy From(PolicyProfile? project, PolicyProfile? repository)
    {
        var profiles = new[] { project ?? PolicyProfile.BuiltIn, repository }.Where(p => p is not null).Cast<PolicyProfile>().ToList();
        var ops = new HashSet<GovernanceOperation>(Enum.GetValues<GovernanceOperation>());
        foreach (var p in profiles)
        {
            ops.IntersectWith(p.AllowedOperations);
        }

        var prefixSets = new List<IReadOnlyList<string>> { PolicyProfile.BuiltIn.AllowedRefPrefixes };
        prefixSets.AddRange(profiles.Select(p => p.AllowedRefPrefixes));
        return new EffectivePolicy(
            ops,
            prefixSets,
            new HashSet<string>(profiles.SelectMany(p => p.ProtectedPaths), StringComparer.Ordinal),
            profiles.Select(p => p.MaxGrantHours).Append(PolicyProfile.HardMaxGrantHours).Min(),
            profiles.Select(p => p.MaxScopeEntries).Append(PolicyProfile.HardMaxScopeEntries).Min(),
            profiles.Any(p => p.RequireIndependentReview));
    }

    /// <summary>A target ref is allowed only when every profile in the intersection admits it.</summary>
    public bool AllowsRef(string refName) =>
        GovernanceRefs.IsWorkRef(refName) && RefPrefixSets.All(set => set.Any(prefix => refName.StartsWith(prefix, StringComparison.Ordinal)));

    public bool IsProtectedPath(string path) => ScopePaths.IsHardProtected(path) || ProtectedPaths.Contains(path);
}

/// <summary>Server-defined mandatory gates. Caller gate labels can add, never remove; no gate has a PASS input.</summary>
public static class GovernanceGates
{
    public const string Identity = "IDENTITY";
    public const string Baseline = "BASELINE";
    public const string Scope = "SCOPE";
    public const string Prerequisites = "PREREQUISITES";
    public const string VerifiedCandidate = "VERIFIED_CANDIDATE";
    public const string IndependentReview = "INDEPENDENT_REVIEW";
    public const string ExactCi = "EXACT_CI";

    public static readonly IReadOnlySet<string> Reserved = new HashSet<string>(StringComparer.Ordinal)
        { Identity, Baseline, Scope, Prerequisites, VerifiedCandidate, IndependentReview, ExactCi };

    public static IReadOnlyList<GateDefinition> Mandatory(GovernanceOperation op, bool requireIndependentReview)
    {
        var gates = new List<GateDefinition> { new(Prerequisites, op, GateKind.Intrinsic, "All prerequisite tasks satisfied (planning complete; execution prerequisites need future verified acceptance).") };
        if (op != GovernanceOperation.PlanAssignment)
        {
            gates.Add(new(Identity, op, GateKind.Intrinsic, "Exact repository, installation, account, association and provider mode."));
            gates.Add(new(Baseline, op, GateKind.Intrinsic, "Fresh observed baseline ref with matching commit and tree."));
            gates.Add(new(Scope, op, GateKind.Intrinsic, "Declared changes stay inside the exact approved path scope."));
        }

        if (op is GovernanceOperation.FeaturePublish or GovernanceOperation.DevelopIntegrate)
        {
            gates.Add(new(VerifiedCandidate, op, GateKind.IndependentEvidence, "Independently verified implementation candidate (unavailable in Phase 2)."));
            gates.Add(new(IndependentReview, op, GateKind.IndependentEvidence, "Independent review acceptance (unavailable in Phase 2)."));
            gates.Add(new(ExactCi, op, GateKind.IndependentEvidence, "Exact CI result for the candidate (unavailable in Phase 2)."));
        }
        else if (op == GovernanceOperation.LocalVerify && requireIndependentReview)
        {
            gates.Add(new(IndependentReview, op, GateKind.IndependentEvidence, "Independent review required by policy (unavailable in Phase 2)."));
        }

        return gates;
    }
}

/// <summary>Deterministic decision reason codes, in evaluation order.</summary>
public static class DecisionCodes
{
    public const string EmergencyStop = "EMERGENCY_STOP";
    public const string GrantRevoked = "GRANT_REVOKED";
    public const string GrantExpired = "GRANT_EXPIRED";
    public const string GrantDigestMismatch = "GRANT_DIGEST_MISMATCH";
    public const string ProjectInactive = "PROJECT_INACTIVE";
    public const string TaskOrRequirementDrift = "TASK_OR_REQUIREMENT_DRIFT";
    public const string PolicyDrift = "POLICY_DRIFT";
    public const string ControlEpochDrift = "CONTROL_EPOCH_DRIFT";
    public const string RepositoryAccessLost = "REPOSITORY_ACCESS_LOST";
    public const string BaselineUnverified = "BASELINE_UNVERIFIED";
    public const string BaselineDrift = "BASELINE_DRIFT";
    public const string OperationNotGranted = "OPERATION_NOT_GRANTED";
    public const string ProtectedBranch = "PROTECTED_BRANCH";
    public const string ScopeViolation = "SCOPE_VIOLATION";
    public const string GateUnverified = "GATE_UNVERIFIED";

    public static readonly IReadOnlyList<string> Order =
    [
        EmergencyStop, GrantRevoked, GrantExpired, GrantDigestMismatch, ProjectInactive, TaskOrRequirementDrift, PolicyDrift,
        ControlEpochDrift, RepositoryAccessLost, BaselineUnverified, BaselineDrift, OperationNotGranted, ProtectedBranch,
        ScopeViolation, GateUnverified,
    ];

    /// <summary>Stale or missing evidence and unmet prerequisites block; everything else denies.</summary>
    public static bool IsBlocking(string code) => code is BaselineUnverified or GateUnverified;
}

/// <summary>Immutable policy revision.</summary>
public sealed class GovernancePolicy
{
    private GovernancePolicy()
    {
        Code = Profile = ProfileDigest = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public string Code { get; private set; }
    public int Revision { get; private set; }
    public string Profile { get; private set; }
    public string ProfileDigest { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public PolicyProfile ParsedProfile => PolicyProfile.Parse(Profile);

    public static GovernancePolicy Create(Guid projectId, string code, int revision, PolicyProfile profile, Guid by, DateTimeOffset now)
    {
        var text = PolicyProfile.Validate(profile).CanonicalText();
        return new GovernancePolicy
        {
            Id = Guid.CreateVersion7(),
            ProjectId = projectId,
            Code = GovText.Code("code", code),
            Revision = revision >= 1 ? revision : throw new DomainValidationException("revision", "Must be positive."),
            Profile = text,
            ProfileDigest = Canonical.Digest("policy", text),
            CreatedBy = by,
            CreatedAt = GovText.Micro(now),
        };
    }
}

/// <summary>Append-only assignment; the highest sequence per scope ("project" or "repo:&lt;uuid&gt;") is active.</summary>
public sealed class PolicyAssignment
{
    public const string ProjectScope = "project";

    private PolicyAssignment()
    {
        ScopeKey = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid? RepositoryId { get; private set; }
    public string ScopeKey { get; private set; }
    public long Sequence { get; private set; }
    public Guid PolicyId { get; private set; }
    public Guid AssignedBy { get; private set; }
    public DateTimeOffset AssignedAt { get; private set; }

    public static string RepositoryScope(Guid repositoryId) => "repo:" + repositoryId.ToString("D");

    public static PolicyAssignment Create(Guid projectId, Guid? repositoryId, long sequence, Guid policyId, Guid by, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        ProjectId = projectId,
        RepositoryId = repositoryId,
        ScopeKey = repositoryId is { } r ? RepositoryScope(r) : ProjectScope,
        Sequence = sequence >= 1 ? sequence : throw new DomainValidationException("sequence", "Must be positive."),
        PolicyId = policyId,
        AssignedBy = by,
        AssignedAt = GovText.Micro(now),
    };
}
