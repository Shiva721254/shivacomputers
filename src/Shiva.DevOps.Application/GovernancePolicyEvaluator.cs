using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

// ---------------------------------------------------------------- immutable proposal document (schema 1)

// Schema 1 stays the stored schema (database check document_schema = 1). R01 adds explicitly discriminated, optional
// snapshot members: a document whose Snapshot is "complete-1" carries the full approved content; legacy documents
// (Snapshot null) parse unchanged, keep their exact bytes and digests, and are reported as incomplete.

public sealed record DocCriterion(int Index, string Code, string Text);

public sealed record DocRevision(Guid Id, Guid RequirementId, int Revision, string ContentDigest,
    string? RequirementCode = null, string? Title = null, string? Body = null, IReadOnlyList<DocCriterion>? Criteria = null);

public sealed record DocPrerequisite(Guid Id, string TaskType, string? Code = null, string? State = null, long? Version = null);

public sealed record DocTask(Guid Id, string Code, long Version, string TaskType, string State, Guid MilestoneId, string MilestoneState,
    IReadOnlyList<DocRevision> RequirementRevisions, IReadOnlyList<DocPrerequisite> Prerequisites,
    string? Title = null, string? Objective = null, string? MilestoneCode = null);

public sealed record DocInventoryEntry(string Path, string Blob, string Mode);

public sealed record DocBinding(string BindingKey, Guid RepositoryId, Guid InstallationId, Guid AccountId, string Provider, string ExternalRepositoryId,
    string ProviderMode, string RefName, string CommitSha, string TreeSha, DateTimeOffset ObservedAt, DateTimeOffset AssociatedAt, string DefaultBranch,
    string InventoryDigest, IReadOnlyList<Guid> TaskIds,
    IReadOnlyList<Guid>? BindingIds = null, IReadOnlyList<DocInventoryEntry>? Inventory = null);

public sealed record DocScope(string BindingKey, string Path, string ChangeKind, string? ExpectedBlob, string? ExpectedMode, string? AllowedMode);

public sealed record DocOperationPlan(string Operation, string? BindingKey, string? TargetRef, IReadOnlyList<string> GateCodes);

public sealed record DocGate(string Code, string Operation, string Kind, string Description);

public sealed record DocAssignment(string ScopeKey, long Sequence, Guid? PolicyId, string? ProfileDigest);

public sealed record DocPolicy(IReadOnlyList<DocAssignment> Assignments, string BuiltInDigest);

public sealed record DocControls(long GlobalEpoch, long ProjectEpoch);

/// <summary>Effective (intersected) policy captured for the project (BindingKey null) or one binding.</summary>
public sealed record DocEffectivePolicy(string? BindingKey, IReadOnlyList<string> AllowedOperations, IReadOnlyList<IReadOnlyList<string>> RefPrefixSets,
    IReadOnlyList<string> ProtectedPaths, int MaxGrantHours, int MaxScopeEntries, bool RequireIndependentReview);

/// <summary>The complete immutable programme proposal. Its canonical bytes are stored verbatim and hashed.</summary>
public sealed record ProposalDocument(int SchemaVersion, string Kind, Guid ProposalId, Guid ProjectId, string ProjectCode, string ProjectStatus, long ProjectVersion,
    string Code, Guid SubmittedBy, DateTimeOffset SubmittedAt, DateTimeOffset ExpiresAt, int DurationHours, IReadOnlyList<DocTask> Tasks, string DependencyGraphDigest,
    IReadOnlyList<DocBinding> Bindings, IReadOnlyList<DocScope> Scope, IReadOnlyList<DocOperationPlan> OperationPlans, IReadOnlyList<DocGate> Gates,
    DocPolicy Policy, DocControls Controls, IReadOnlyList<string> ProhibitedActions, bool ExecutionAllowed, string ProviderMode, string InventoryAssurance,
    string? Snapshot = null, IReadOnlyList<DocEffectivePolicy>? EffectivePolicies = null, IReadOnlyList<string>? VerificationRequirements = null,
    string? Canonicalization = null)
{
    public const string CompleteSnapshot = "complete-1";

    private static bool InventoryMatches(DocBinding b)
    {
        if (b.Inventory is null || b.BindingIds is null || b.BindingIds.Count == 0)
        {
            return false;
        }

        try
        {
            var entries = Domain.Inventory.Validate(b.Inventory.Select(e => new InventoryEntry(e.Path, e.Blob, e.Mode)).ToList());
            return Canonical.Digest("inventory", Domain.Inventory.CanonicalText(entries)) == b.InventoryDigest;
        }
        catch (DomainValidationException)
        {
            return false;   // malformed snapshot inventory: reported as incomplete, never a generic validation error
        }
    }

    /// <summary>Why this document cannot back a complete assignment (empty when complete).</summary>
    public IReadOnlyList<string> IncompleteReasons()
    {
        var r = new List<string>();
        if (Snapshot != CompleteSnapshot)
        {
            r.Add("LEGACY_SNAPSHOT: captured before complete content snapshots; submit a new proposal.");
            return r;
        }

        if (Tasks.Any(t => t.Title is null || t.Objective is null || t.MilestoneCode is null))
        {
            r.Add("TASK_CONTENT_MISSING");
        }

        if (Tasks.SelectMany(t => t.RequirementRevisions).Any(x => x.Title is null || x.Body is null || x.Criteria is null || x.Criteria.Count == 0
                || x.Criteria.Any(c => c is null || c.Code is null || c.Text is null) || x.RequirementCode is null))
        {
            r.Add("REQUIREMENT_CONTENT_MISSING");
        }

        if (Tasks.SelectMany(t => t.Prerequisites).Any(x => x.Code is null || x.State is null || x.Version is null))
        {
            r.Add("PREREQUISITE_CONTENT_MISSING");
        }

        if (Bindings.Any(b => !InventoryMatches(b)))
        {
            r.Add("BINDING_INVENTORY_MISSING_OR_MISMATCHED");
        }

        if (EffectivePolicies is null || VerificationRequirements is null)
        {
            r.Add("POLICY_OR_VERIFICATION_MISSING");
        }

        if (!string.Equals(Canonicalization, Canonical.Canon2Name, StringComparison.Ordinal))
        {
            r.Add("LEGACY_CANONICALIZATION: produced under SDM-CANON-1 (no effective NFC); submit a new proposal.");   // R02
        }

        return r;
    }
}

public static class ProposalDocuments
{
    public static readonly IReadOnlyList<string> Verification =
    [
        "Re-verify the exact baseline commit and tree before any separately authorized work.",
        "Every change must stay inside the declared scope; protected paths and refs are never targets.",
        "Independent gates require evidence produced outside this system; this record does not satisfy them.",
        "The repository inventory is an owner declaration and has not been independently verified.",
    ];

    public static readonly IReadOnlyList<string> Prohibitions =
    [
        "No execution: this record authorizes nothing outside Shiva DevOps Manager.",
        "No force push, ref deletion, history rewrite or tag change.",
        "No change to main, master, production, release, their descendants or the repository default branch.",
        "No workflow, secret, credential, DNS, deployment or production operation.",
        "No change outside the exact declared path scope; no rename, mode-only change or undeclared deletion.",
        "No paid AI usage, live GitHub provider or external dispatch.",
    ];

    private static readonly JsonSerializerOptions Options = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
        o.Converters.Add(new CanonicalTimeConverter());
        o.MakeReadOnly(populateMissingResolver: true);
        return o;
    }

    /// <summary>Typed document → canonical text under the rules it declares (new documents declare SDM-CANON-2).</summary>
    public static string ToCanonicalText(ProposalDocument doc)
    {
        var rules = Canonical.RulesFor(doc.Canonicalization) ?? throw new DomainValidationException("canonicalization", "Unknown canonicalization rules.");
        using var parsed = JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(doc, Options));
        return Canonical.SerializeText(parsed.RootElement.Clone(), rules);
    }

    /// <summary>
    /// R02 version-aware integrity: the stored text must be exactly canonical under the rules it declares
    /// (absent marker = SDM-CANON-1 as executed, i.e. verbatim strings). Unknown rules, unparsable or non-canonical
    /// text fail closed. Throws <see cref="CanonicalizationUnavailableException"/> if SDM-CANON-2 cannot be verified.
    /// </summary>
    public static bool CanonicalIntact(string storedText)
    {
        ProposalDocument doc;
        try
        {
            doc = Parse(storedText);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or DomainValidationException or FormatException or ArgumentException)
        {
            return false;   // R02-SEC-1: any unparsable document is an integrity failure, never a generic error
        }

        return Canonical.RulesFor(doc.Canonicalization) is { } rules && Canonical.IsCanonical(storedText, rules);
    }

    public static ProposalDocument Parse(string canonicalText) =>
        JsonSerializer.Deserialize<ProposalDocument>(canonicalText, Options) ?? throw new JsonException("Empty proposal document.");

    private sealed class CanonicalTimeConverter : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            DateTimeOffset.ParseExact(reader.GetString()!, Canonical.TimestampFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) => writer.WriteStringValue(Canonical.Stamp(value));
    }
}

/// <summary>Active policy assignments for the project and bound repositories, and their effective intersection.</summary>
public static class PolicySnapshot
{
    public static async Task<(IReadOnlyList<DocAssignment> Assignments, Dictionary<string, PolicyProfile?> Profiles)> LoadAsync(IGovernanceSession s, Guid projectId, IEnumerable<Guid> repositoryIds)
    {
        var scopes = new List<string> { PolicyAssignment.ProjectScope };
        scopes.AddRange(repositoryIds.Distinct().Select(PolicyAssignment.RepositoryScope));
        var rows = await s.ListAsync(s.Query<PolicyAssignment>().Where(a => a.ProjectId == projectId && scopes.Contains(a.ScopeKey)));
        var policyIds = rows.Select(r => r.PolicyId).Distinct().ToList();
        var policies = (await s.ListAsync(s.Query<GovernancePolicy>().Where(p => policyIds.Contains(p.Id)))).ToDictionary(p => p.Id);
        var assignments = new List<DocAssignment>();
        var profiles = new Dictionary<string, PolicyProfile?>(StringComparer.Ordinal);
        foreach (var scope in scopes.Distinct().Order(StringComparer.Ordinal))
        {
            var active = rows.Where(r => r.ScopeKey == scope).OrderByDescending(r => r.Sequence).FirstOrDefault();
            if (active is null)
            {
                assignments.Add(new DocAssignment(scope, 0, null, null));
                profiles[scope] = null;
                continue;
            }

            var policy = policies[active.PolicyId];
            if (Canonical.Digest("policy", policy.Profile) != policy.ProfileDigest)
            {
                throw new GovernanceRuleException("policy_integrity", "A policy profile failed its integrity check; failing closed.");
            }

            assignments.Add(new DocAssignment(scope, active.Sequence, policy.Id, policy.ProfileDigest));
            profiles[scope] = policy.ParsedProfile;
        }

        return (assignments, profiles);
    }

    public static EffectivePolicy ForBinding(Dictionary<string, PolicyProfile?> profiles, Guid? repositoryId) =>
        EffectivePolicy.From(profiles.GetValueOrDefault(PolicyAssignment.ProjectScope),
            repositoryId is { } r ? profiles.GetValueOrDefault(PolicyAssignment.RepositoryScope(r)) : null);

    public static string BuiltInDigest => Canonical.Digest("policy", PolicyProfile.BuiltIn.CanonicalText());
}

/// <summary>Findings of the standing (non-request) checks of a proposal/grant against current trusted local state.</summary>
public sealed class Standing
{
    public List<string> Reasons { get; } = [];
    public List<DiagnosticDto> Diagnostics { get; } = [];
    public string? MaterialDrift { get; set; }

    public void Add(string reason, string diagnostic, string? bindingKey = null, string? path = null)
    {
        if (!Reasons.Contains(reason))
        {
            Reasons.Add(reason);
        }

        if (Diagnostics.Count < 50)
        {
            Diagnostics.Add(new DiagnosticDto(diagnostic, bindingKey, path));
        }
    }

    public IReadOnlyList<string> Ordered => DecisionCodes.Order.Where(Reasons.Contains).ToList();
}

/// <summary>
/// Deterministic, side-effect-free policy evaluation (except the caller-persisted audit and material-drift record).
/// The output is a preview: executionAllowed is always false, nothing consumes it, there is no authorization cache.
/// </summary>
public static class GovernancePolicyEvaluator
{
    /// <summary>Compares a proposal snapshot with current controls, project, tasks, requirements, graph, policy and catalog.</summary>
    public static async Task<Standing> CheckStandingAsync(IGovernanceSession s, ProposalDocument doc, long expectedGlobalEpoch, long expectedProjectEpoch, TimeSpan staleThreshold)
    {
        var st = new Standing();
        var now = s.Now;

        // Emergency stop and control epochs. A missing global control fails closed.
        var global = await s.FirstAsync(s.Query<GovernanceControl>().Where(x => x.ScopeKey == GovernanceControl.GlobalKey));
        var projectKey = GovernanceControl.ProjectKey(doc.ProjectId);
        var projectControl = await s.FirstAsync(s.Query<GovernanceControl>().Where(x => x.ScopeKey == projectKey));
        if (global is null)
        {
            st.Add(DecisionCodes.EmergencyStop, "GLOBAL_CONTROL_MISSING");
        }
        else if (global.IsStopped)
        {
            st.Add(DecisionCodes.EmergencyStop, "GLOBAL_STOP");
        }

        if (projectControl?.IsStopped == true)
        {
            st.Add(DecisionCodes.EmergencyStop, "PROJECT_STOP");
        }

        if (global is not null && global.Epoch != expectedGlobalEpoch)
        {
            st.Add(DecisionCodes.ControlEpochDrift, "GLOBAL_EPOCH_CHANGED");
        }

        if ((projectControl?.Epoch ?? 1) != expectedProjectEpoch)
        {
            st.Add(DecisionCodes.ControlEpochDrift, "PROJECT_EPOCH_CHANGED");
        }

        // Project.
        var project = await s.FirstAsync(s.Query<Project>().Where(p => p.Id == doc.ProjectId));
        if (project is null || project.Status != ProjectStatus.Active)
        {
            st.Add(DecisionCodes.ProjectInactive, "PROJECT_NOT_ACTIVE");
        }
        else if (project.Version != doc.ProjectVersion)
        {
            st.Add(DecisionCodes.ProjectInactive, "PROJECT_CHANGED");
        }

        // Tasks, milestones, requirement revisions and the dependency graph.
        var taskIds = doc.Tasks.Select(t => t.Id).ToList();
        var tasks = (await s.ListAsync(s.Query<DevelopmentTask>().Where(t => taskIds.Contains(t.Id)))).ToDictionary(t => t.Id);
        var milestoneIds = doc.Tasks.Select(t => t.MilestoneId).Distinct().ToList();
        var milestones = (await s.ListAsync(s.Query<Milestone>().Where(m => milestoneIds.Contains(m.Id)))).ToDictionary(m => m.Id);
        foreach (var t in doc.Tasks)
        {
            if (!tasks.TryGetValue(t.Id, out var current) || current.ProjectId != doc.ProjectId || current.Version != t.Version)
            {
                st.Add(DecisionCodes.TaskOrRequirementDrift, "TASK_CHANGED");
            }

            if (!milestones.TryGetValue(t.MilestoneId, out var milestone) || milestone.State != MilestoneState.Active)
            {
                st.Add(DecisionCodes.ProjectInactive, "MILESTONE_INACTIVE");
            }

            foreach (var rev in t.RequirementRevisions)
            {
                var latest = await s.FirstAsync(s.Query<RequirementRevision>().Where(x => x.RequirementId == rev.RequirementId).OrderByDescending(x => x.Revision));
                if (latest is null || latest.Id != rev.Id || latest.ContentDigest != rev.ContentDigest)
                {
                    st.Add(DecisionCodes.TaskOrRequirementDrift, "REQUIREMENT_REVISED");
                }
            }
        }

        var edges = await s.ListAsync(s.Query<TaskDependency>().Where(d => taskIds.Contains(d.TaskId)));
        if (DependencyGraph.Digest(edges.Select(e => (e.TaskId, e.PrerequisiteId))) != doc.DependencyGraphDigest)
        {
            st.Add(DecisionCodes.TaskOrRequirementDrift, "DEPENDENCIES_CHANGED");
        }

        // Policy assignments (any new sequence invalidates, even a broader one).
        var (assignments, _) = await PolicySnapshot.LoadAsync(s, doc.ProjectId, doc.Bindings.Select(b => b.RepositoryId));
        if (Canonical.SerializeText(assignments.Select(a => (object?)Canonical.Obj(("policyId", a.PolicyId), ("profileDigest", a.ProfileDigest), ("scopeKey", a.ScopeKey), ("sequence", a.Sequence))).ToList())
            != Canonical.SerializeText(doc.Policy.Assignments.Select(a => (object?)Canonical.Obj(("policyId", a.PolicyId), ("profileDigest", a.ProfileDigest), ("scopeKey", a.ScopeKey), ("sequence", a.Sequence))).ToList()))
        {
            st.Add(DecisionCodes.PolicyDrift, "POLICY_ASSIGNMENT_CHANGED");
        }

        // Repository identity and baseline, per binding.
        foreach (var b in doc.Bindings)
        {
            var catalog = await CatalogIdentity.LoadAsync(s, doc.ProjectId, b.RepositoryId, b.InstallationId, b.RefName);
            if (catalog.Association is null)
            {
                st.Add(DecisionCodes.RepositoryAccessLost, "ASSOCIATION_REMOVED", b.BindingKey);
                st.MaterialDrift ??= "association removed";
                continue;
            }

            if (catalog.Association.AssociatedAt != b.AssociatedAt)
            {
                st.Add(DecisionCodes.RepositoryAccessLost, "REASSOCIATED", b.BindingKey);
                st.MaterialDrift ??= "repository re-associated";
            }

            if (catalog.Repository!.AccountId != b.AccountId || V.S(catalog.Repository.ExternalId) != b.ExternalRepositoryId)
            {
                st.Add(DecisionCodes.RepositoryAccessLost, "ACCOUNT_OR_IDENTITY_CHANGED", b.BindingKey);
                st.MaterialDrift ??= "repository transferred";
            }

            if (catalog.Problem is { Code: "repository_access_lost" or "provider_mode" })
            {
                st.Add(DecisionCodes.RepositoryAccessLost, "ACCESS_UNAVAILABLE", b.BindingKey);
                continue;
            }

            if (catalog.Repository.DefaultBranch != b.DefaultBranch)
            {
                st.Add(DecisionCodes.RepositoryAccessLost, "DEFAULT_BRANCH_CHANGED", b.BindingKey);
            }

            var bound = await s.FirstAsync(s.Query<TaskRepository>().Where(x => b.TaskIds.Contains(x.TaskId) && x.RepositoryId == b.RepositoryId && x.RefName == b.RefName));
            if (bound is null || bound.InventoryDigest != b.InventoryDigest || bound.CommitSha != b.CommitSha || bound.TreeSha != b.TreeSha)
            {
                st.Add(DecisionCodes.TaskOrRequirementDrift, "BINDING_CHANGED", b.BindingKey);
            }

            var observed = catalog.Ref;
            if (observed is null || observed.TreeSha is null || catalog.Access!.AccessState == AccessState.Stale || !CatalogIdentity.IsFresh(observed.ObservedAt, now, staleThreshold))
            {
                st.Add(DecisionCodes.BaselineUnverified, "BASELINE_NOT_FRESH", b.BindingKey);
            }
            else if (observed.CommitSha != b.CommitSha || observed.TreeSha != b.TreeSha)
            {
                st.Add(DecisionCodes.BaselineDrift, "BASELINE_CHANGED", b.BindingKey);
                st.MaterialDrift ??= "observed baseline changed";
            }
        }

        return st;
    }

    /// <summary>Recomputes digests and compares child projections with the canonical snapshot. Any mismatch denies.</summary>
    public static async Task<bool> VerifyIntegrityAsync(IGovernanceSession s, ExecutionGrant grant, ApprovalProposal proposal, ProposalDocument doc)
    {
        var decision = await s.FirstAsync(s.Query<ProposalDecision>().Where(d => d.ProposalId == proposal.Id));
        if (Canonical.Digest("proposal", proposal.CanonicalDocument) != proposal.ProposalDigest || !ProposalDocuments.CanonicalIntact(proposal.CanonicalDocument)
            || proposal.ProposalDigest != grant.ProposalDigest
            || grant.ComputeDigest() != grant.GrantDigest || decision is null || decision.Id != grant.DecisionId || decision.Decision != ProposalDecisionKind.Approved
            || decision.ProposalDigest != proposal.ProposalDigest || decision.DecidedBy != grant.ApprovedBy || decision.DecidedAt != grant.ApprovedAt
            || proposal.ExpiresAt != grant.ExpiresAt || doc.ProposalId != proposal.Id || doc.ProjectId != grant.ProjectId)
        {
            return false;
        }

        var scope = await s.ListAsync(s.Query<GrantScopeEntry>().Where(x => x.GrantId == grant.Id));
        var ops = await s.ListAsync(s.Query<GrantOperationEntry>().Where(x => x.GrantId == grant.Id));
        var gates = await s.ListAsync(s.Query<GrantGate>().Where(x => x.GrantId == grant.Id));
        var tasks = await s.ListAsync(s.Query<ProposalTask>().Where(x => x.ProposalId == proposal.Id));
        static string Key(params string?[] parts) => string.Join("\u0001", parts);
        return SetEqual(scope.Select(x => Key(x.BindingKey, x.Path, x.ChangeKind.ToString(), x.ExpectedBlob, x.ExpectedMode, x.AllowedMode)),
                   doc.Scope.Select(x => Key(x.BindingKey, x.Path, x.ChangeKind, x.ExpectedBlob, x.ExpectedMode, x.AllowedMode)))
            && SetEqual(ops.Select(x => x.Operation.ToString()), doc.OperationPlans.Select(p => p.Operation).Distinct())
            && SetEqual(gates.Select(x => Key(x.GateCode, x.Operation.ToString(), x.GateKind.ToString(), x.Description)),
                   doc.Gates.Select(x => Key(x.Code, x.Operation, x.Kind, x.Description)))
            && SetEqual(tasks.Select(x => Key(x.TaskId.ToString("D"), V.S(x.TaskVersion))), doc.Tasks.Select(x => Key(x.Id.ToString("D"), V.S(x.Version))));
    }

    private static bool SetEqual(IEnumerable<string> a, IEnumerable<string> b)
    {
        var left = a.ToList();
        var right = b.ToList();
        return left.Count == right.Count && left.Count == left.Distinct(StringComparer.Ordinal).Count()
            && new HashSet<string>(left, StringComparer.Ordinal).SetEquals(right);
    }

    /// <summary>Request-specific checks: operation plan, protected refs, declared candidate scope and gates.</summary>
    public static async Task<(Standing Findings, string Assurance)> CheckRequestAsync(IGovernanceSession s, ProposalDocument doc, EvaluateRequest r, Standing st)
    {
        var assurance = "NotApplicable";
        var task = doc.Tasks.FirstOrDefault(t => t.Id == r.TaskId);
        if (task is null)
        {
            st.Add(DecisionCodes.OperationNotGranted, "TASK_NOT_IN_GRANT");
            return (st, assurance);
        }

        var plan = doc.OperationPlans.FirstOrDefault(p => p.Operation == r.Operation.ToString() && p.BindingKey == r.BindingKey && p.TargetRef == r.TargetRef);
        var binding = r.BindingKey is null ? null : doc.Bindings.FirstOrDefault(b => b.BindingKey == r.BindingKey);
        if (r.TargetRef is not null && binding is not null && GovernanceRefs.IsProtected(r.TargetRef, binding.DefaultBranch))
        {
            st.Add(DecisionCodes.ProtectedBranch, "PROTECTED_TARGET", r.BindingKey);
        }

        if (plan is null)
        {
            st.Add(DecisionCodes.OperationNotGranted,
                doc.OperationPlans.Any(p => p.Operation == r.Operation.ToString()) ? "BINDING_OR_TARGET_NOT_GRANTED" : "OPERATION_NOT_IN_GRANT", r.BindingKey);
            return (st, assurance);
        }

        if (r.Operation != GovernanceOperation.PlanAssignment && (binding is null || !binding.TaskIds.Contains(task.Id)))
        {
            st.Add(DecisionCodes.OperationNotGranted, "BINDING_NOT_FOR_TASK", r.BindingKey);
            return (st, assurance);
        }

        if (r.Operation == GovernanceOperation.PlanAssignment && task.TaskType != DevelopmentTaskType.Planning.ToString()
            && r.CandidateInventory is not null)
        {
            st.Add(DecisionCodes.ScopeViolation, "PLAN_ASSIGNMENT_HAS_NO_SCOPE");
        }

        // Prerequisite gate (intrinsic, computed from the current graph; execution prerequisites never satisfied in Phase 2).
        var prereqIds = await s.ListAsync(s.Query<TaskDependency>().Where(d => d.TaskId == task.Id).Select(d => d.PrerequisiteId));
        var prereqs = await s.ListAsync(s.Query<DevelopmentTask>().Where(t => prereqIds.Contains(t.Id)));
        foreach (var p in prereqs.OrderBy(p => p.Code, StringComparer.Ordinal))
        {
            if (p.TaskType == DevelopmentTaskType.Execution || p.State != DevelopmentTaskState.PlanningComplete)
            {
                st.Add(DecisionCodes.GateUnverified, "PREREQUISITE_INCOMPLETE:" + p.Code);
            }
        }

        // Declared candidate scope (untrusted declaration; never independently verified here).
        if (binding is not null)
        {
            var needsCandidate = r.Operation is GovernanceOperation.LocalVerify or GovernanceOperation.FeaturePublish or GovernanceOperation.DevelopIntegrate;
            if (r.CandidateInventory is null)
            {
                if (needsCandidate)
                {
                    st.Add(DecisionCodes.GateUnverified, "CANDIDATE_REQUIRED", binding.BindingKey);
                }
            }
            else
            {
                assurance = "Declared";
                if (r.CandidateCommitSha is not null)
                {
                    GitHashes.Validate(r.CandidateCommitSha, "candidateCommitSha");
                }

                if (r.CandidateTreeSha is not null)
                {
                    GitHashes.Validate(r.CandidateTreeSha, "candidateTreeSha");
                }

                if (needsCandidate && (r.CandidateCommitSha is null || r.CandidateTreeSha is null))
                {
                    st.Add(DecisionCodes.GateUnverified, "CANDIDATE_IDENTITY_REQUIRED", binding.BindingKey);
                }

                var candidate = Inventory.Validate(r.CandidateInventory.Select(x => new InventoryEntry(x.Path, x.Blob, x.Mode)).ToList(), "candidateInventory");
                var bound = await s.FirstAsync(s.Query<TaskRepository>().Where(x => x.TaskId == task.Id && x.RepositoryId == binding.RepositoryId && x.RefName == binding.RefName));
                if (bound is null || bound.InventoryDigest != binding.InventoryDigest)
                {
                    st.Add(DecisionCodes.TaskOrRequirementDrift, "BINDING_CHANGED", binding.BindingKey);
                }
                else
                {
                    var (_, profiles) = await PolicySnapshot.LoadAsync(s, doc.ProjectId, [binding.RepositoryId]);
                    var policy = PolicySnapshot.ForBinding(profiles, binding.RepositoryId);
                    var changes = ScopeDiff.Compare(Inventory.Parse(bound.BaselineInventory), candidate,
                        doc.Scope.Where(x => x.BindingKey == binding.BindingKey).ToList(), policy, st, binding.BindingKey);
                    if (changes == 0 && r.Operation is GovernanceOperation.FeaturePublish or GovernanceOperation.DevelopIntegrate)
                    {
                        st.Add(DecisionCodes.GateUnverified, "NO_CHANGES", binding.BindingKey);
                    }
                }
            }
        }

        // Independent-evidence gates are never satisfied in Phase 2 and have no PASS input.
        foreach (var gate in doc.Gates.Where(g => g.Operation == r.Operation.ToString() && g.Kind == GateKind.IndependentEvidence.ToString()).OrderBy(g => g.Code, StringComparer.Ordinal))
        {
            st.Add(DecisionCodes.GateUnverified, "GATE:" + gate.Code);
        }

        return (st, assurance);
    }

    /// <summary>Deny wins over block; PreviewAllowed only when nothing applies. Never an execution permission.</summary>
    public static string Decide(Standing st) =>
        st.Reasons.Count == 0 ? "PreviewAllowed" : st.Reasons.Any(r => !DecisionCodes.IsBlocking(r)) ? "Denied" : "Blocked";
}

/// <summary>Full declared before/after comparison derived server-side; a caller-supplied diff is never trusted.</summary>
public static class ScopeDiff
{
    /// <summary>Returns the number of changed paths and records violations and unused scope in <paramref name="st"/>.</summary>
    public static int Compare(IReadOnlyList<InventoryEntry> before, IReadOnlyList<InventoryEntry> after, IReadOnlyList<DocScope> rules, EffectivePolicy policy, Standing st, string bindingKey)
    {
        var b = before.ToDictionary(e => e.Path, StringComparer.Ordinal);
        var a = after.ToDictionary(e => e.Path, StringComparer.Ordinal);
        var ruleByPath = rules.ToDictionary(x => x.Path, StringComparer.Ordinal);
        var used = new HashSet<string>(StringComparer.Ordinal);
        var changes = 0;
        foreach (var path in b.Keys.Union(a.Keys).Order(StringComparer.Ordinal))
        {
            b.TryGetValue(path, out var was);
            a.TryGetValue(path, out var now);
            if (was is not null && now is not null && was.Blob == now.Blob && was.Mode == now.Mode)
            {
                continue;
            }

            changes++;
            ruleByPath.TryGetValue(path, out var rule);
            if (policy.IsProtectedPath(path))
            {
                st.Add(DecisionCodes.ScopeViolation, "PROTECTED_PATH", bindingKey, path);
                continue;
            }

            if (was is null)
            {
                if (rule is null || rule.ChangeKind != nameof(ChangeKind.Create))
                {
                    st.Add(DecisionCodes.ScopeViolation, "UNAUTHORIZED_CREATE", bindingKey, path);
                }
                else if (rule.AllowedMode != now!.Mode)
                {
                    st.Add(DecisionCodes.ScopeViolation, "MODE_MISMATCH", bindingKey, path);
                }
                else
                {
                    used.Add(path);
                }
            }
            else if (now is null)
            {
                if (rule is null || rule.ChangeKind != nameof(ChangeKind.Delete) || rule.ExpectedBlob != was.Blob || rule.ExpectedMode != was.Mode)
                {
                    st.Add(DecisionCodes.ScopeViolation, "UNAUTHORIZED_DELETE", bindingKey, path);
                }
                else
                {
                    used.Add(path);
                }
            }
            else if (was.Mode != now.Mode)
            {
                st.Add(DecisionCodes.ScopeViolation, "MODE_CHANGE", bindingKey, path);
            }
            else if (rule is null || rule.ChangeKind != nameof(ChangeKind.Modify) || rule.ExpectedBlob != was.Blob || rule.ExpectedMode != was.Mode)
            {
                st.Add(DecisionCodes.ScopeViolation, "UNAUTHORIZED_MODIFY", bindingKey, path);
            }
            else
            {
                used.Add(path);
            }
        }

        foreach (var rule in rules.Where(r => !used.Contains(r.Path)).OrderBy(r => r.Path, StringComparer.Ordinal))
        {
            if (st.Diagnostics.Count < 50)
            {
                st.Diagnostics.Add(new DiagnosticDto("SCOPE_UNUSED", bindingKey, rule.Path));
            }
        }

        return changes;
    }
}
