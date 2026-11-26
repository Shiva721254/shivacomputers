using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

/// <summary>Authenticated caller as established by the server (never by the request body).</summary>
public sealed record GovCaller(Actor Actor, DateTimeOffset? SessionIssuedAt, bool IsSyncService)
{
    public Guid UserId => Actor.UserId ?? Guid.Empty;
}

/// <summary>Mutation envelope: canonical route key, idempotency key, typed request digest and If-Match state.</summary>
public sealed record Mutation(string RouteKey, string? IdempotencyKey, string RequestDigest, string? IfMatchRaw)
{
    public bool HasIfMatch => !string.IsNullOrWhiteSpace(IfMatchRaw);

    public long? IfMatchVersion
    {
        get
        {
            if (!HasIfMatch)
            {
                return null;
            }

            var t = IfMatchRaw!.Trim();
            if (!t.StartsWith('"') || !t.EndsWith('"') || t.Length < 3)
            {
                return null;
            }

            return long.TryParse(t[1..^1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var v) && v >= 1 ? v : null;
        }
    }
}

/// <summary>Governance results carry an exact HTTP status, a stable code and an optional denial audit record.</summary>
public sealed record GovResult<T>(int Status, T? Value, string? Code = null, string? Detail = null)
{
    public string? ETag { get; init; }
    public string? Location { get; init; }
    public AuditEvent? FailureAudit { get; init; }
    public bool Retryable { get; init; }

    public bool IsSuccess => Status < 400;

    public static GovResult<T> Ok(T value, long? version = null) => new(200, value) { ETag = version is { } v ? Tag(v) : null };

    public static GovResult<T> Created(T value, string location, long? version = null) =>
        new(201, value) { Location = location, ETag = version is { } v ? Tag(v) : null };

    public static GovResult<T> Fail(int status, string code, string detail, AuditEvent? audit = null) =>
        new(status, default, code, detail) { FailureAudit = audit, Retryable = status is 429 or 503 };

    public GovResult<TOther> As<TOther>() =>
        new(Status, default, Code, Detail) { FailureAudit = FailureAudit, Retryable = Retryable };

    public static string Tag(long version) => "\"" + version.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"";
}

/// <summary>Strict request parsing: camelCase only, unknown and duplicate properties rejected, enums as names, depth 16.</summary>
public static class GovernanceJson
{
    public const int MaxBodyBytes = 1_048_576;

    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false,
            MaxDepth = 16,
            NumberHandling = JsonNumberHandling.Strict,
            RespectNullableAnnotations = true,
            RespectRequiredConstructorParameters = false, // optional members may be omitted; required values are validated by the domain
            ReadCommentHandling = JsonCommentHandling.Disallow,
            AllowTrailingCommas = false,
            Encoder = JavaScriptEncoder.Default,
        };
        o.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        o.MakeReadOnly(populateMissingResolver: true);
        return o;
    }
}

public static class V
{
    public static string S(long value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

// ---------------------------------------------------------------- planning

public sealed record CreateMilestoneRequest(string Code, string Title, string? Description);

public sealed record UpdateMilestoneRequest(string? Title, string? Description, MilestoneState? State);

public sealed record MilestoneSummary(Guid Id, string Code, string Title, string State, string Version, DateTimeOffset UpdatedAt);

public sealed record MilestoneDto(Guid Id, Guid ProjectId, string Code, string Title, string Description, string State, string Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record CriterionInput(string Code, string Text);

public sealed record CreateRequirementRequest(string Code, string Title, string Body, IReadOnlyList<CriterionInput> AcceptanceCriteria);

public sealed record CreateRevisionRequest(int ExpectedLatestRevision, string Title, string Body, IReadOnlyList<CriterionInput> AcceptanceCriteria);

public sealed record RequirementSummary(Guid Id, string Code, Guid MilestoneId, int LatestRevision, Guid LatestRevisionId, string Title, DateTimeOffset CreatedAt);

public sealed record CriterionDto(int Index, string Code, string Text);

public sealed record RequirementRevisionDto(Guid Id, Guid RequirementId, string RequirementCode, int Revision, string Title, string Body,
    IReadOnlyList<CriterionDto> AcceptanceCriteria, string ContentDigest, Guid AuthorId, DateTimeOffset CreatedAt, bool IsLatest);

public sealed record CreateTaskRequest(Guid MilestoneId, string Code, string Title, string Objective, DevelopmentTaskType TaskType);

public sealed record UpdateTaskRequest(string? Title, string? Objective, DevelopmentTaskState? State, string? Blocker, string? CompletionReference);

public sealed record DependencyRequest(Guid PrerequisiteId);

public sealed record TaskRequirementsRequest(IReadOnlyList<Guid> RequirementRevisionIds);

public sealed record InventoryInput(string Path, string Blob, string Mode);

public sealed record BindingInput(Guid RepositoryId, Guid InstallationId, string BaselineRef, string CommitSha, string TreeSha, IReadOnlyList<InventoryInput> Inventory);

public sealed record RepositoryBindingsRequest(IReadOnlyList<BindingInput> Bindings);

public sealed record TaskSummary(Guid Id, string Code, string Title, Guid MilestoneId, string TaskType, string State, string Version, bool HasBlocker, DateTimeOffset UpdatedAt);

public sealed record BindingDto(Guid Id, string BindingKey, Guid RepositoryId, Guid InstallationId, Guid AccountId, string Provider, string ExternalRepositoryId,
    string ProviderMode, string RefName, string CommitSha, string TreeSha, DateTimeOffset ObservedAt, int InventoryCount, string InventoryDigest,
    IReadOnlyList<InventoryInput>? Inventory);

public sealed record TaskDto(Guid Id, Guid ProjectId, Guid MilestoneId, string Code, string Title, string Objective, string TaskType, string State, string? Blocker,
    string? CompletionReference, Guid? CompletedBy, DateTimeOffset? CompletedAt, string Version, IReadOnlyList<Guid> DependencyIds,
    IReadOnlyList<Guid> RequirementRevisionIds, IReadOnlyList<BindingDto>? RepositoryBindings, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record MilestoneCounts(int Total, int Draft, int Active, int Closed, int Cancelled);

public sealed record TaskCounts(int Total, int PlanningTotal, int PlanningComplete, int ExecutionTotal, int ExecutionAccepted, int Blocked, int Cancelled, int Ready, int Draft);

/// <summary>Counts from persisted records only. Execution acceptance is unavailable in Phase 2 (never a measured 0%).</summary>
public sealed record ProgressDto(Guid ProjectId, MilestoneCounts Milestones, TaskCounts Tasks, int? PendingProposals, int ActiveGrantCount, int? StaleGrantCount,
    int OpenRisks, bool ProjectStopped, bool GlobalStopped, string ExecutionAcceptance, DateTimeOffset AsOf, string ProviderMode, bool Redacted);

// ---------------------------------------------------------------- authority

public sealed record ScopeInput(string BindingKey, string Path, ChangeKind ChangeKind, string? AllowedMode);

public sealed record OperationPlanInput(GovernanceOperation Operation, string? BindingKey, string? TargetRef, IReadOnlyList<string>? GateCodes);

public sealed record ExtraGateInput(string Code, GovernanceOperation Operation, string Description);

public sealed record ProposalRequest(string Code, IReadOnlyList<Guid> TaskIds, int DurationHours, IReadOnlyList<ScopeInput> Scope,
    IReadOnlyList<OperationPlanInput> OperationPlans, IReadOnlyList<ExtraGateInput> ExtraGates);

public sealed record ApproveRequest(string ProposalDigest, bool Acknowledged);

public sealed record ReasonedDecisionRequest(string ProposalDigest, string Reason);

public sealed record RevokeRequest(string Reason);

public sealed record ProposalSummary(Guid Id, string Code, string ProposalDigest, string State, int TaskCount, Guid SubmittedBy, DateTimeOffset SubmittedAt, DateTimeOffset ExpiresAt, Guid? GrantId);

public sealed record ProposalDetail(Guid Id, Guid ProjectId, string Code, int SchemaVersion, string ProposalDigest, string CanonicalDocument, string State,
    IReadOnlyList<ProposalTaskDto> Tasks, Guid SubmittedBy, DateTimeOffset SubmittedAt, DateTimeOffset ExpiresAt, DecisionDto? Decision, Guid? GrantId,
    IReadOnlyList<string> DriftWarnings, IReadOnlyList<string> Limitations);

public sealed record ProposalTaskDto(Guid TaskId, string Version);

public sealed record DecisionDto(Guid Id, Guid ProposalId, string ProposalDigest, string Decision, Guid DecidedBy, DateTimeOffset DecidedAt, string Reason, Guid OperationId);

public sealed record GrantSummary(Guid Id, Guid ProposalId, string ProposalCode, string Status, IReadOnlyList<string> StatusReasons, DateTimeOffset ApprovedAt, DateTimeOffset ExpiresAt);

public sealed record ScopeEntryDto(string BindingKey, string Path, string ChangeKind, string? ExpectedBlob, string? ExpectedMode, string? AllowedMode);

public sealed record GateDto(string Code, string Operation, string Kind, string Description, string Status);

public sealed record OperationPlanDto(string Operation, string? BindingKey, string? TargetRef, IReadOnlyList<string> GateCodes);

public sealed record RevocationDto(string Kind, Guid? RevokedBy, DateTimeOffset RevokedAt, string Reason, Guid OperationId);

public sealed record GrantDetail(Guid Id, Guid ProjectId, Guid ProposalId, string ProposalCode, string ProposalDigest, string CanonicalDocument, string GrantDigest,
    Guid DecisionId, Guid ApprovedBy, DateTimeOffset ApprovedAt, DateTimeOffset ExpiresAt, string GlobalEpoch, string ProjectEpoch, string Status,
    IReadOnlyList<string> StatusReasons, IReadOnlyList<string> Operations, IReadOnlyList<OperationPlanDto> OperationPlans, IReadOnlyList<ScopeEntryDto> Scope,
    IReadOnlyList<GateDto> Gates, RevocationDto? Revocation, bool ExecutionAllowed, string ProviderMode);

public sealed record EvaluateRequest(Guid TaskId, GovernanceOperation Operation, string? BindingKey, string? TargetRef, string? CandidateCommitSha,
    string? CandidateTreeSha, IReadOnlyList<InventoryInput>? CandidateInventory);

public sealed record DiagnosticDto(string Code, string? BindingKey, string? Path);

/// <summary>A preview. Never a capability: executionAllowed is always false and nothing consumes it.</summary>
public sealed record EvaluationDto(Guid EvaluationId, Guid GrantId, string ProposalDigest, string Decision, IReadOnlyList<string> ReasonCodes,
    IReadOnlyList<DiagnosticDto> Diagnostics, DateTimeOffset EvaluatedAt, string ProviderMode, string InventoryAssurance, bool ExecutionAllowed);

public sealed record PolicyProfileInput(IReadOnlyList<GovernanceOperation> AllowedOperations, IReadOnlyList<string> AllowedRefPrefixes,
    IReadOnlyList<string> ProtectedPaths, int MaxGrantHours, int MaxScopeEntries, bool RequireIndependentReview);

public sealed record PolicyRequest(string Code, int ExpectedLatestRevision, PolicyProfileInput Profile);

public sealed record PolicyRevisionDto(Guid Id, string Code, int Revision, PolicyProfileInput Profile, string ProfileDigest, Guid CreatedBy, DateTimeOffset CreatedAt);

public sealed record PolicyAssignmentRequest(Guid? RepositoryId, Guid PolicyId, long ExpectedSequence);

public sealed record PolicyAssignmentDto(Guid Id, string ScopeKey, Guid? RepositoryId, string Sequence, Guid PolicyId, string PolicyCode, int PolicyRevision,
    bool Active, Guid AssignedBy, DateTimeOffset AssignedAt);

public sealed record ControlStopRequest(string Reason);

public sealed record ControlResumeRequest(string Reason, bool Acknowledged);

public sealed record ControlDto(string ScopeKey, bool IsStopped, string Epoch, string Version, string Reason, DateTimeOffset? ChangedAt, bool GlobalIsStopped);

// ---------------------------------------------------------------- knowledge and export

public sealed record CreateArchitectureDecisionRequest(string Code, string Title, string Context, string Decision, string Consequences, Guid? SupersedesId);

public sealed record ArchitectureDecisionDto(Guid Id, string Code, int Revision, string Title, string Context, string Decision, string Consequences,
    Guid? SupersedesId, Guid AuthorId, DateTimeOffset CreatedAt, bool IsLatest);

public sealed record CreateRiskRequest(string Code, Guid? TaskId, string Title, string Description, int Likelihood, int Impact, string Treatment, Guid OwnerId, DateTimeOffset? DueAt);

public sealed record UpdateRiskRequest(string? Title, string? Description, int? Likelihood, int? Impact, string? Treatment, Guid? OwnerId, DateTimeOffset? DueAt,
    RiskState? State, string? DispositionReason);

public sealed record RiskDto(Guid Id, string Code, Guid? TaskId, string Title, string Description, int Likelihood, int Impact, int Score, string Treatment,
    Guid OwnerId, DateTimeOffset? DueAt, string State, string? DispositionReason, string Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record EvidenceReferenceInput(string Label, string Reference, string? Digest);

public sealed record CreateHandoffRequest(Guid? TaskId, Guid? GrantId, string Summary, string NextAction, IReadOnlyList<EvidenceReferenceInput> EvidenceReferences);

public sealed record HandoffSummary(Guid Id, Guid? TaskId, Guid? GrantId, string SnapshotDigest, Guid AuthorId, DateTimeOffset CreatedAt);

public sealed record HandoffDto(Guid Id, Guid ProjectId, Guid? TaskId, Guid? GrantId, string Summary, string NextAction,
    IReadOnlyList<EvidenceReferenceInput> EvidenceReferences, bool EvidenceVerified, string SnapshotDigest, Guid AuthorId, DateTimeOffset CreatedAt, string Provenance);

// ---------------------------------------------------------------- exports (R01: complete snapshot, full-payload digest, byte cap)
// Every timestamp in an export is an SDM-CANON-1 UTC string (yyyy-MM-ddTHH:mm:ss.fffffffZ). Every member is always present
// (explicit null). exportDigest = SDM-CANON-1 SHA-256 (kind "assignment-export" / "handoff-export") over the complete returned
// JSON object with the exportDigest member removed. It is an integrity check, not a signature and not an authorization.

public sealed record ExportProvenance(string ApprovedContentSource, string CurrentContextSource, string InventoryAssurance, string DigestScope);

public sealed record ExportCriterion(int Index, string Code, string Text);

public sealed record ExportRequirement(Guid RevisionId, Guid RequirementId, string RequirementCode, int Revision, string Title, string Body,
    IReadOnlyList<ExportCriterion> AcceptanceCriteria, string ContentDigest);

public sealed record ExportPrerequisite(Guid TaskId, string Code, string TaskType, string StateAtApproval, string? VersionAtApproval);

public sealed record ExportMilestone(Guid Id, string Code, string StateAtApproval);

public sealed record ExportTask(Guid Id, string Code, string Version, string TaskType, string StateAtApproval, string Title, string Objective,
    ExportMilestone Milestone, IReadOnlyList<ExportRequirement> Requirements, IReadOnlyList<ExportPrerequisite> Prerequisites);

public sealed record ExportInventoryEntry(string Path, string Blob, string Mode, string Disposition);

public sealed record ExportBinding(string BindingKey, IReadOnlyList<Guid> BindingIds, IReadOnlyList<Guid> TaskIds, Guid RepositoryId, Guid InstallationId,
    Guid AccountId, string Provider, string ExternalRepositoryId, string ProviderMode, string RefName, string CommitSha, string TreeSha, string ObservedAt,
    string AssociatedAt, string DefaultBranch, string InventoryDigest, string InventoryAssurance, int InventoryCount, IReadOnlyList<ExportInventoryEntry> Inventory,
    IReadOnlyList<string> ProtectedPaths);

public sealed record ExportPolicy(string? BindingKey, IReadOnlyList<string> AllowedOperations, IReadOnlyList<IReadOnlyList<string>> RefPrefixSets,
    IReadOnlyList<string> ProtectedPaths, int MaxGrantHours, int MaxScopeEntries, bool RequireIndependentReview);

/// <summary>Content exactly as approved: read only from the immutable proposal snapshot and grant record.</summary>
public sealed record ApprovedAssignment(Guid ProjectId, string ProjectCode, Guid ProposalId, string ProposalCode, string ProposalDigest, int DocumentSchema,
    string Snapshot, Guid GrantId, string GrantDigest, Guid ApprovedBy, string SubmittedAt, string ApprovedAt, string ExpiresAt, IReadOnlyList<ExportTask> Tasks,
    string DependencyGraphDigest, IReadOnlyList<ExportBinding> Bindings, IReadOnlyList<ScopeEntryDto> Scope, IReadOnlyList<OperationPlanDto> HypotheticalOperations,
    IReadOnlyList<GateDto> Gates, IReadOnlyList<ExportPolicy> EffectivePolicies, IReadOnlyList<string> Prohibitions, IReadOnlyList<string> VerificationRequirements,
    bool ExecutionAllowed);

public sealed record CurrentTaskState(Guid TaskId, string Code, string State, string Version, bool ChangedSinceApproval);

public sealed record CurrentDecision(Guid Id, string Code, int Revision, string Title, string CreatedAt);

public sealed record CurrentCheckpoint(Guid Id, string SnapshotDigest, string NextAction, string CreatedAt);

/// <summary>Live state at export time. Not approved content; may change.</summary>
public sealed record CurrentContext(string Label, string ReadAt, string GrantStatus, IReadOnlyList<string> StatusReasons, IReadOnlyList<string> UnmetBlockers,
    string DecisionsScope,
    IReadOnlyList<CurrentTaskState> Tasks, IReadOnlyList<CurrentTaskState> Prerequisites, string ActivePolicyDigest, IReadOnlyList<CurrentDecision> RelevantDecisions,
    IReadOnlyList<CurrentCheckpoint> Checkpoints, string? NextCheckpoint);

/// <summary>Planning export for manual, separately authorized use. Never an execution authorization.</summary>
public sealed record AssignmentExportDto(string Banner, string Status, int SchemaVersion, string DigestAlgorithm, ExportProvenance Provenance,
    ApprovedAssignment Approved, CurrentContext Current, string ExportedAt, bool ExecutionAllowed, string? ExportDigest);

public sealed record HandoffSnapshot(Guid Id, Guid ProjectId, Guid? TaskId, Guid? GrantId, string Summary, string NextAction,
    IReadOnlyList<EvidenceReferenceInput> EvidenceReferences, bool EvidenceVerified, string SnapshotDigest, Guid AuthorId, string CreatedAt, string Provenance);

public sealed record HandoffCurrentContext(string Label, string ReadAt, string ProjectStatus, string? GrantStatus, string? TaskState);

public sealed record HandoffExportDto(string Banner, int SchemaVersion, string DigestAlgorithm, Guid ProjectId, string ProjectCode, ExportProvenance Provenance,
    HandoffSnapshot Handoff, HandoffCurrentContext Current, string ExportedAt, bool ExecutionAllowed, string? ExportDigest);

/// <summary>Byte bound for export response bodies (final UTF-8 JSON including the digest).</summary>
public sealed record GovernanceExportLimits(int MaxBodyBytes = GovernanceJson.MaxBodyBytes);
