using System.Text.Json;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

/// <summary>
/// Architecture decisions, risks, handoff checkpoints and planning exports (P02-F20–F24). Exports are documents for
/// manual, separately authorized use: they always carry executionAllowed=false and the planning banner.
/// </summary>
public sealed class GovernanceExportService(IGovernanceStore store, StaleThreshold staleThreshold, GovernanceExportLimits? limits = null)
{
    public const string PlanningBanner = "PLANNING EXPORT — NOT AN EXECUTION AUTHORIZATION";
    public const string StaleBanner = "STALE/HISTORICAL — DO NOT EXECUTE";
    public const int ExportSchema = 2;
    public const string DigestAlgorithm = "SDM-CANON-2 (NFC) SHA-256 over the complete returned JSON object without exportDigest (integrity only; not a signature or authorization)";
    public const string DecisionsScope = "All current (non-superseded) architecture decisions of this project; project-wide, not grant-specific";
    public const string CurrentLabel = "CURRENT CONTEXT — live state at export time, not part of the approval";

    private readonly int maxBodyBytes = (limits ?? new GovernanceExportLimits()).MaxBodyBytes;

    // ================================================================== architecture decisions

    public Task<GovResult<Page<ArchitectureDecisionDto>>> ListDecisionsAsync(GovCaller c, Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<Page<ArchitectureDecisionDto>>(s, c, level, GovNeed.Read, "governance.adr.list", projectId) is { } denied)
            {
                return denied;
            }

            var take = GovKernel.Limit(limit);
            var q = s.Query<ArchitectureDecision>().Where(a => a.ProjectId == projectId);
            if (GovKernel.ReadCursor(cursor, "decisions", projectId, string.Empty) is { } after)
            {
                q = q.Where(a => a.Id.CompareTo(after) > 0);
            }

            var rows = await s.ListAsync(q.OrderBy(a => a.Id).Take(take + 1));
            var superseded = (await s.ListAsync(s.Query<ArchitectureDecision>().Where(a => a.ProjectId == projectId && a.SupersedesId != null).Select(a => a.SupersedesId!.Value))).ToHashSet();
            return GovResult<Page<ArchitectureDecisionDto>>.Ok(GovKernel.ToPage(rows, take, a => a.Id, a => ToDto(a, !superseded.Contains(a.Id)), "decisions", projectId, string.Empty));
        }, ct);

    public Task<GovResult<ArchitectureDecisionDto>> CreateDecisionAsync(GovCaller c, Guid projectId, Mutation mutation, CreateArchitectureDecisionRequest r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.adr.create";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<ArchitectureDecisionDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                await s.LockProjectAsync(projectId);
                var code = GovText.Code("code", r.Code);
                var latest = await s.FirstAsync(s.Query<ArchitectureDecision>().Where(a => a.ProjectId == projectId && a.Code == code).OrderByDescending(a => a.Revision));
                var adr = ArchitectureDecision.Create(projectId, code, latest, r.SupersedesId, r.Title, r.Context, r.Decision, r.Consequences, c.UserId, s.Now);
                s.Add(adr);
                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"adr {code} r{adr.Revision}", s.Now, op));
                return GovResult<ArchitectureDecisionDto>.Created(ToDto(adr, true), $"/api/v1/projects/{projectId}/decisions/{adr.Id}");
            }, async (id, status) =>
            {
                var a = await s.FirstAsync(s.Query<ArchitectureDecision>().Where(x => x.Id == id && x.ProjectId == projectId));
                if (a is null)
                {
                    return GovResult<ArchitectureDecisionDto>.Fail(404, "not_found", "Not found.");
                }

                var latest = !await s.AnyAsync(s.Query<ArchitectureDecision>().Where(x => x.SupersedesId == a.Id));
                return GovKernel.Replayed(GovResult<ArchitectureDecisionDto>.Ok(ToDto(a, latest)), status);
            }, a => a.Id);
        }, ct);

    public Task<GovResult<ArchitectureDecisionDto>> GetDecisionAsync(GovCaller c, Guid projectId, Guid decisionId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<ArchitectureDecisionDto>(s, c, level, GovNeed.Read, "governance.adr.read", projectId) is { } denied)
            {
                return denied;
            }

            var a = await s.FirstAsync(s.Query<ArchitectureDecision>().Where(x => x.Id == decisionId && x.ProjectId == projectId));
            if (a is null)
            {
                return GovResult<ArchitectureDecisionDto>.Fail(404, "not_found", "Not found.");
            }

            var latest = !await s.AnyAsync(s.Query<ArchitectureDecision>().Where(x => x.SupersedesId == a.Id));
            return GovResult<ArchitectureDecisionDto>.Ok(ToDto(a, latest));
        }, ct);

    private static ArchitectureDecisionDto ToDto(ArchitectureDecision a, bool latest) =>
        new(a.Id, a.Code, a.Revision, a.Title, a.Context, a.Decision, a.Consequences, a.SupersedesId, a.AuthorId, a.CreatedAt, latest);

    // ================================================================== risks

    public Task<GovResult<Page<RiskDto>>> ListRisksAsync(GovCaller c, Guid projectId, string? state, string? cursor, int? limit, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<Page<RiskDto>>(s, c, level, GovNeed.Read, "governance.risk.list", projectId) is { } denied)
            {
                return denied;
            }

            RiskState? filter = null;
            if (state is not null)
            {
                if (!Enum.TryParse<RiskState>(state, ignoreCase: false, out var parsed) || !Enum.IsDefined(parsed) || state != parsed.ToString())
                {
                    return GovResult<Page<RiskDto>>.Fail(422, "validation_failed", "state: Unknown risk state.");
                }

                filter = parsed;
            }

            var take = GovKernel.Limit(limit);
            var q = s.Query<RiskRecord>().Where(x => x.ProjectId == projectId);
            if (filter is { } f)
            {
                q = q.Where(x => x.State == f);
            }

            if (GovKernel.ReadCursor(cursor, "risks", projectId, state ?? string.Empty) is { } after)
            {
                q = q.Where(x => x.Id.CompareTo(after) > 0);
            }

            var rows = await s.ListAsync(q.OrderBy(x => x.Id).Take(take + 1));
            return GovResult<Page<RiskDto>>.Ok(GovKernel.ToPage(rows, take, x => x.Id, ToDto, "risks", projectId, state ?? string.Empty));
        }, ct);

    public Task<GovResult<RiskDto>> CreateRiskAsync(GovCaller c, Guid projectId, Mutation mutation, CreateRiskRequest r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.risk.create";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<RiskDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                await s.LockProjectAsync(projectId);
                var code = GovText.Code("code", r.Code);
                if (await s.AnyAsync(s.Query<RiskRecord>().Where(x => x.ProjectId == projectId && x.Code == code)))
                {
                    return GovKernel.Fail<RiskDto>(s, c, 409, "duplicate_code", "A risk with this code exists.", evt, projectId);
                }

                if (r.TaskId is { } tid && !await s.AnyAsync(s.Query<DevelopmentTask>().Where(t => t.Id == tid && t.ProjectId == projectId)))
                {
                    return GovResult<RiskDto>.Fail(422, "validation_failed", "taskId: Unknown task in this project.");
                }

                if (await s.UserRoleAsync(r.OwnerId) is null)
                {
                    return GovResult<RiskDto>.Fail(422, "validation_failed", "ownerId: Unknown user.");
                }

                var risk = RiskRecord.Create(projectId, r.TaskId, code, r.Title, r.Description, r.Likelihood, r.Impact, r.Treatment, r.OwnerId, r.DueAt, s.Now);
                s.Add(risk);
                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"risk {code} score {risk.Score}", s.Now, op));
                return GovResult<RiskDto>.Created(ToDto(risk), $"/api/v1/projects/{projectId}/risks/{risk.Id}", risk.Version);
            }, async (id, status) => GovKernel.Replayed(await RiskById(s, projectId, id), status), x => x.Id);
        }, ct);

    public Task<GovResult<RiskDto>> UpdateRiskAsync(GovCaller c, Guid projectId, Guid riskId, Mutation mutation, UpdateRiskRequest r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.risk.update";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<RiskDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                await s.LockProjectAsync(projectId);
                var risk = await s.FirstAsync(s.Tracked<RiskRecord>().Where(x => x.Id == riskId && x.ProjectId == projectId));
                if (risk is null)
                {
                    return GovResult<RiskDto>.Fail(404, "not_found", "Not found.");
                }

                if (GovKernel.CheckIfMatch<RiskDto>(s, c, mutation, risk.Version, evt, projectId) is { } pre)
                {
                    return pre;
                }

                if (r.OwnerId is { } owner && await s.UserRoleAsync(owner) is null)
                {
                    return GovResult<RiskDto>.Fail(422, "validation_failed", "ownerId: Unknown user.");
                }

                risk.Update(r.Title, r.Description, r.Likelihood, r.Impact, r.Treatment, r.OwnerId, r.DueAt, r.State, r.DispositionReason, s.Now);
                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"risk {risk.Code} {risk.State} v{risk.Version}", s.Now, op));
                await s.FlushAsync();
                return GovResult<RiskDto>.Ok(ToDto(risk), risk.Version);
            }, async (id, status) => GovKernel.Replayed(await RiskById(s, projectId, id), status), x => x.Id);
        }, ct);

    public Task<GovResult<RiskDto>> GetRiskAsync(GovCaller c, Guid projectId, Guid riskId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<RiskDto>(s, c, level, GovNeed.Read, "governance.risk.read", projectId) is { } denied)
            {
                return denied;
            }

            return await RiskById(s, projectId, riskId);
        }, ct);

    private static async Task<GovResult<RiskDto>> RiskById(IGovernanceSession s, Guid projectId, Guid? id)
    {
        var x = await s.FirstAsync(s.Query<RiskRecord>().Where(r => r.Id == id && r.ProjectId == projectId));
        return x is null ? GovResult<RiskDto>.Fail(404, "not_found", "Not found.") : GovResult<RiskDto>.Ok(ToDto(x), x.Version);
    }

    private static RiskDto ToDto(RiskRecord x) =>
        new(x.Id, x.Code, x.TaskId, x.Title, x.Description, x.Likelihood, x.Impact, x.Score, x.Treatment, x.OwnerId, x.DueAt, x.State.ToString(),
            x.DispositionReason, V.S(x.Version), x.CreatedAt, x.UpdatedAt);

    // ================================================================== handoffs

    public Task<GovResult<Page<HandoffSummary>>> ListHandoffsAsync(GovCaller c, Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<Page<HandoffSummary>>(s, c, level, GovNeed.Read, "governance.handoff.list", projectId) is { } denied)
            {
                return denied;
            }

            var take = GovKernel.Limit(limit);
            var q = s.Query<HandoffCheckpoint>().Where(h => h.ProjectId == projectId);
            if (GovKernel.ReadCursor(cursor, "handoffs", projectId, string.Empty) is { } after)
            {
                q = q.Where(h => h.Id.CompareTo(after) > 0);
            }

            var rows = await s.ListAsync(q.OrderBy(h => h.Id).Take(take + 1));
            return GovResult<Page<HandoffSummary>>.Ok(GovKernel.ToPage(rows, take, h => h.Id,
                h => new HandoffSummary(h.Id, h.TaskId, h.GrantId, h.SnapshotDigest, h.AuthorId, h.CreatedAt), "handoffs", projectId, string.Empty));
        }, ct);

    public Task<GovResult<HandoffDto>> GetHandoffAsync(GovCaller c, Guid projectId, Guid handoffId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<HandoffDto>(s, c, level, GovNeed.Detail, "governance.handoff.read", projectId) is { } denied)
            {
                return denied;
            }

            return await HandoffById(s, projectId, handoffId);
        }, ct);

    public Task<GovResult<HandoffDto>> CreateHandoffAsync(GovCaller c, Guid projectId, Mutation mutation, CreateHandoffRequest r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.handoff.create";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<HandoffDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                if (r.TaskId is { } tid && !await s.AnyAsync(s.Query<DevelopmentTask>().Where(t => t.Id == tid && t.ProjectId == projectId)))
                {
                    return GovResult<HandoffDto>.Fail(422, "validation_failed", "taskId: Unknown task in this project.");
                }

                if (r.GrantId is { } gid && !await s.AnyAsync(s.Query<ExecutionGrant>().Where(g => g.Id == gid && g.ProjectId == projectId)))
                {
                    return GovResult<HandoffDto>.Fail(422, "validation_failed", "grantId: Unknown grant in this project.");
                }

                var refs = (r.EvidenceReferences ?? throw new DomainValidationException("evidenceReferences", "Required (may be empty)."))
                    .Select(x => new EvidenceReference(x?.Label!, x?.Reference!, x?.Digest)).ToList();
                var h = HandoffCheckpoint.Create(projectId, r.TaskId, r.GrantId, r.Summary, r.NextAction, refs, c.UserId, s.Now);
                if (!string.Equals(RecomputeHandoffDigest(h), h.SnapshotDigest, StringComparison.Ordinal))
                {
                    // R02: never persist a checkpoint whose seal could not be re-verified from its stored fields.
                    throw new InvalidOperationException("Checkpoint canonicalization mismatch; refusing to persist.");
                }

                s.Add(h);
                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"handoff {h.SnapshotDigest[..12]} refs {refs.Count}", s.Now, op));
                return GovResult<HandoffDto>.Created(ToDto(h), $"/api/v1/projects/{projectId}/handoffs/{h.Id}");
            }, async (id, status) => GovKernel.Replayed(await HandoffById(s, projectId, id), status), h => h.Id);
        }, ct);

    private static async Task<GovResult<HandoffDto>> HandoffById(IGovernanceSession s, Guid projectId, Guid? id)
    {
        var h = await s.FirstAsync(s.Query<HandoffCheckpoint>().Where(x => x.Id == id && x.ProjectId == projectId));
        return h is null ? GovResult<HandoffDto>.Fail(404, "not_found", "Not found.") : GovResult<HandoffDto>.Ok(ToDto(h));
    }

    private static HandoffDto ToDto(HandoffCheckpoint h)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(h.EvidenceReferences);
        var refs = doc.RootElement.EnumerateArray().Select(e => new EvidenceReferenceInput(e.GetProperty("label").GetString()!, e.GetProperty("reference").GetString()!,
            e.GetProperty("digest").ValueKind == System.Text.Json.JsonValueKind.Null ? null : e.GetProperty("digest").GetString())).ToList();
        return new HandoffDto(h.Id, h.ProjectId, h.TaskId, h.GrantId, h.Summary, h.NextAction, refs, false, h.SnapshotDigest, h.AuthorId, h.CreatedAt,
            "Owner-entered metadata; evidence references are not fetched or verified.");
    }

    public Task<GovResult<HandoffExportDto>> ExportHandoffAsync(GovCaller c, Guid projectId, Guid handoffId, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.handoff.export";
            var (level, project) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<HandoffExportDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            var h = await s.FirstAsync(s.Query<HandoffCheckpoint>().Where(x => x.Id == handoffId && x.ProjectId == projectId));
            if (h is null)
            {
                return GovResult<HandoffExportDto>.Fail(404, "not_found", "Not found.");
            }

            if (RecomputeHandoffDigest(h) != h.SnapshotDigest)
            {
                return GovKernel.Fail<HandoffExportDto>(s, c, 409, "integrity_mismatch", "The checkpoint snapshot does not match its digest; export refused.", evt, projectId);
            }

            string? grantStatus = null;
            if (h.GrantId is { } gid && await s.FirstAsync(s.Query<ExecutionGrant>().Where(g => g.Id == gid)) is { } grant)
            {
                var proposal = (await s.FirstAsync(s.Query<ApprovalProposal>().Where(p => p.Id == grant.ProposalId)))!;
                grantStatus = (await GovernanceApprovalService.StatusAsync(s, grant, proposal, staleThreshold.Value)).Status;
            }

            var taskState = h.TaskId is { } tid ? (await s.FirstAsync(s.Query<DevelopmentTask>().Where(t => t.Id == tid)))?.State.ToString() : null;
            var dto = ToDto(h);
            var now = GovText.Stamp(s.Now);
            var handoffBanner = grantStatus is not null && grantStatus != "Active" ? StaleBanner + " · " + PlanningBanner : PlanningBanner;
            var export = new HandoffExportDto(handoffBanner, ExportSchema, DigestAlgorithm, projectId, project!.Code,
                new ExportProvenance("Immutable handoff checkpoint " + h.SnapshotDigest, "Project, task and grant state read at " + now,
                    "Evidence references are owner-entered metadata; never fetched or verified", "Every member except exportDigest"),
                new HandoffSnapshot(dto.Id, dto.ProjectId, dto.TaskId, dto.GrantId, dto.Summary, dto.NextAction, dto.EvidenceReferences, false, dto.SnapshotDigest,
                    dto.AuthorId, GovText.Stamp(dto.CreatedAt), dto.Provenance),
                new HandoffCurrentContext(CurrentLabel, now, project.Status.ToString(), grantStatus, taskState),
                now, ExecutionAllowed: false, ExportDigest: null);
            var (sealedExport, bytes) = Seal(export, "handoff-export", (e, d) => e with { ExportDigest = d });
            if (bytes > maxBodyBytes)
            {
                return GovResult<HandoffExportDto>.Fail(422, "export_too_large", $"The export would be {bytes} bytes; the limit is {maxBodyBytes}. Nothing was exported.",
                    GovKernel.Audit(c, evt, AuditOutcome.Denied, projectId, $"422 export_too_large {bytes}B > {maxBodyBytes}B", s.Now));
            }

            s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"handoff {h.SnapshotDigest[..12]} export {sealedExport.ExportDigest![..12]} {bytes}B", s.Now));
            return GovResult<HandoffExportDto>.Ok(sealedExport);
        }, ct);

    /// <summary>
    /// Recomputes the checkpoint snapshot digest from stored fields under SDM-CANON-1 as executed (verbatim strings),
    /// which is how every pre-R02 checkpoint was sealed. Since R02 all checkpoint text is NFC at ingress, so for new
    /// checkpoints this is byte-identical to the SDM-CANON-2 bytes they were sealed with; a mismatch fails closed.
    /// </summary>
    public static string RecomputeHandoffDigest(HandoffCheckpoint h) => Canonical.Digest("handoff", Canonical.SerializeText(Canonical.Obj(
        ("authorId", h.AuthorId), ("createdAt", h.CreatedAt), ("evidenceReferences", Canonical.Raw(h.EvidenceReferences)), ("evidenceVerified", false),
        ("grantId", h.GrantId), ("id", h.Id), ("nextAction", h.NextAction), ("projectId", h.ProjectId), ("summary", h.Summary), ("taskId", h.TaskId)), CanonicalRules.Canon1AsExecuted));

    /// <summary>
    /// Serializes with the response contract, computes the full-payload digest (every member except exportDigest),
    /// and returns the sealed object with the byte length of the exact final response body.
    /// </summary>
    public static (T Sealed, int Bytes) Seal<T>(T unsealed, string kind, Func<T, string, T> withDigest)
    {
        var digest = PayloadDigest(JsonSerializer.SerializeToUtf8Bytes(unsealed, GovernanceJson.Options), kind);
        var sealedValue = withDigest(unsealed, digest);
        return (sealedValue, JsonSerializer.SerializeToUtf8Bytes(sealedValue, GovernanceJson.Options).Length);
    }

    /// <summary>Independent recomputation from a response body: drop exportDigest, canonicalize, hash.</summary>
    public static string PayloadDigest(byte[] json, string kind)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 64, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new DomainValidationException("export", "Export must be a JSON object.");
        }

        var members = doc.RootElement.EnumerateObject().Where(p => p.Name != "exportDigest").Select(p => (p.Name, (object?)p.Value.Clone())).ToArray();
        return Canonical.Digest(kind, Canonical.SerializeText(Canonical.Obj(members)));
    }

    // ================================================================== assignment export

    /// <summary>
    /// Planning export. Approved content comes only from the immutable complete snapshot; live state is returned
    /// separately as labelled current context. Legacy or inconsistent snapshots fail closed.
    /// </summary>
    public Task<GovResult<AssignmentExportDto>> ExportAssignmentAsync(GovCaller c, Guid projectId, Guid grantId, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.assignment.export";
            var (level, project) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<AssignmentExportDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            var grant = await s.FirstAsync(s.Query<ExecutionGrant>().Where(g => g.Id == grantId && g.ProjectId == projectId));
            if (grant is null)
            {
                return GovResult<AssignmentExportDto>.Fail(404, "not_found", "Not found.");
            }

            var proposal = (await s.FirstAsync(s.Query<ApprovalProposal>().Where(p => p.Id == grant.ProposalId)))!;
            var doc = ProposalDocuments.Parse(proposal.CanonicalDocument);
            if (!await GovernancePolicyEvaluator.VerifyIntegrityAsync(s, grant, proposal, doc))
            {
                return GovKernel.Fail<AssignmentExportDto>(s, c, 409, "integrity_mismatch", "The grant does not match its immutable proposal; export refused.", evt, projectId);
            }

            if (doc.IncompleteReasons() is { Count: > 0 } missing)
            {
                return GovKernel.Fail<AssignmentExportDto>(s, c, 409, "snapshot_incomplete",
                    "This grant was approved from a snapshot without complete content (" + string.Join("; ", missing) + "). No assignment can be reconstructed; submit and approve a new proposal.", evt, projectId);
            }

            var (status, reasons) = await GovernanceApprovalService.StatusAsync(s, grant, proposal, staleThreshold.Value);
            var banner = status == "Active" ? PlanningBanner : StaleBanner + " · " + PlanningBanner;
            var scopeByBinding = doc.Scope.ToLookup(x => x.BindingKey, StringComparer.Ordinal);
            var policyByBinding = (doc.EffectivePolicies ?? []).ToDictionary(p => p.BindingKey ?? string.Empty, StringComparer.Ordinal);

            var tasks = doc.Tasks.Select(t => new ExportTask(t.Id, t.Code, V.S(t.Version), t.TaskType, t.State, t.Title!, t.Objective!,
                new ExportMilestone(t.MilestoneId, t.MilestoneCode!, t.MilestoneState),
                t.RequirementRevisions.Select(r => new ExportRequirement(r.Id, r.RequirementId, r.RequirementCode!, r.Revision, r.Title!, r.Body!,
                    r.Criteria!.Select(x => new ExportCriterion(x.Index, x.Code, x.Text)).ToList(), r.ContentDigest)).ToList(),
                t.Prerequisites.Select(p => new ExportPrerequisite(p.Id, p.Code!, p.TaskType, p.State!, p.Version is { } v ? V.S(v) : null)).ToList())).ToList();

            var bindings = doc.Bindings.Select(b =>
            {
                var rules = scopeByBinding[b.BindingKey].ToDictionary(x => x.Path, StringComparer.Ordinal);
                var policy = policyByBinding.GetValueOrDefault(b.BindingKey);
                var policyPaths = new HashSet<string>(policy?.ProtectedPaths ?? [], StringComparer.Ordinal);
                var inventory = b.Inventory!.Select(e => new ExportInventoryEntry(e.Path, e.Blob, e.Mode,
                    rules.TryGetValue(e.Path, out var rule) ? "InScope:" + rule.ChangeKind
                    : ScopePaths.IsHardProtected(e.Path) ? "Protected:HardProtected"
                    : policyPaths.Contains(e.Path) ? "Protected:Policy"
                    : "Protected:OutsideScope")).ToList();
                var protectedPaths = inventory.Where(e => e.Disposition.StartsWith("Protected:", StringComparison.Ordinal)).Select(e => e.Path)
                    .Concat(policyPaths).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
                return new ExportBinding(b.BindingKey, b.BindingIds!, b.TaskIds, b.RepositoryId, b.InstallationId, b.AccountId, b.Provider, b.ExternalRepositoryId,
                    b.ProviderMode, b.RefName, b.CommitSha, b.TreeSha, GovText.Stamp(b.ObservedAt), GovText.Stamp(b.AssociatedAt), b.DefaultBranch, b.InventoryDigest,
                    "Declared by the owner; not independently verified", inventory.Count, inventory, protectedPaths);
            }).ToList();

            var approved = new ApprovedAssignment(doc.ProjectId, doc.ProjectCode, proposal.Id, proposal.ProposalCode, proposal.ProposalDigest, proposal.DocumentSchema,
                doc.Snapshot!, grant.Id, grant.GrantDigest, grant.ApprovedBy, GovText.Stamp(doc.SubmittedAt), GovText.Stamp(grant.ApprovedAt), GovText.Stamp(grant.ExpiresAt),
                tasks, doc.DependencyGraphDigest, bindings,
                doc.Scope.Select(x => new ScopeEntryDto(x.BindingKey, x.Path, x.ChangeKind, x.ExpectedBlob, x.ExpectedMode, x.AllowedMode)).ToList(),
                doc.OperationPlans.Select(p => new OperationPlanDto(p.Operation, p.BindingKey, p.TargetRef, p.GateCodes)).ToList(),
                doc.Gates.Select(x => new GateDto(x.Code, x.Operation, x.Kind, x.Description,
                    x.Kind == nameof(GateKind.IndependentEvidence) ? "Unverified (unavailable in Phase 2)" : "Evaluated at preview")).ToList(),
                doc.EffectivePolicies!.Select(p => new ExportPolicy(p.BindingKey, p.AllowedOperations, p.RefPrefixSets, p.ProtectedPaths, p.MaxGrantHours,
                    p.MaxScopeEntries, p.RequireIndependentReview)).ToList(),
                doc.ProhibitedActions, doc.VerificationRequirements!, ExecutionAllowed: false);

            // Current context: explicitly separate and labelled.
            var taskIds = doc.Tasks.Select(t => t.Id).ToList();
            var prereqIds = doc.Tasks.SelectMany(t => t.Prerequisites.Select(p => p.Id)).Distinct().ToList();
            var currentTasks = (await s.ListAsync(s.Query<DevelopmentTask>().Where(t => taskIds.Contains(t.Id) || prereqIds.Contains(t.Id)))).ToDictionary(t => t.Id);
            CurrentTaskState Current(Guid id, string code, long? approvedVersion) => currentTasks.TryGetValue(id, out var t)
                ? new CurrentTaskState(id, t.Code, t.State.ToString(), V.S(t.Version), approvedVersion is { } v && v != t.Version)
                : new CurrentTaskState(id, code, "Missing", "0", true);
            var unmet = reasons.Concat(doc.Gates.Where(g => g.Kind == nameof(GateKind.IndependentEvidence)).Select(g => $"GATE_UNVERIFIED:{g.Code}"))
                .Distinct(StringComparer.Ordinal).ToList();
            var (assignments, _) = await PolicySnapshot.LoadAsync(s, projectId, doc.Bindings.Select(b => b.RepositoryId));
            var adrs = await s.ListAsync(s.Query<ArchitectureDecision>().Where(a => a.ProjectId == projectId));
            var superseded = adrs.Where(a => a.SupersedesId != null).Select(a => a.SupersedesId!.Value).ToHashSet();
            var decisions = adrs.Where(a => !superseded.Contains(a.Id)).OrderBy(a => a.Code, StringComparer.Ordinal)
                .Select(a => new CurrentDecision(a.Id, a.Code, a.Revision, a.Title, GovText.Stamp(a.CreatedAt))).ToList();
            var checkpoints = (await s.ListAsync(s.Query<HandoffCheckpoint>().Where(h => h.ProjectId == projectId && h.GrantId == grantId)))
                .OrderBy(h => h.CreatedAt).ThenBy(h => h.Id).Select(h => new CurrentCheckpoint(h.Id, h.SnapshotDigest, h.NextAction, GovText.Stamp(h.CreatedAt))).ToList();
            var now = GovText.Stamp(s.Now);
            var current = new CurrentContext(CurrentLabel, now, status, reasons, unmet, DecisionsScope,
                doc.Tasks.Select(t => Current(t.Id, t.Code, t.Version)).ToList(),
                doc.Tasks.SelectMany(t => t.Prerequisites).DistinctBy(p => p.Id).OrderBy(p => p.Id.ToString("D"), StringComparer.Ordinal).Select(p => Current(p.Id, p.Code!, p.Version)).ToList(),
                assignments.FirstOrDefault(a => a.ScopeKey == PolicyAssignment.ProjectScope)?.ProfileDigest ?? PolicySnapshot.BuiltInDigest,
                decisions, checkpoints, checkpoints.LastOrDefault()?.NextAction);

            var export = new AssignmentExportDto(banner, status, ExportSchema, DigestAlgorithm,
                new ExportProvenance("Immutable proposal snapshot " + proposal.ProposalDigest + " and grant " + grant.GrantDigest,
                    "Live records read at " + now, "Declared by the owner; not independently verified", "Every member except exportDigest"),
                approved, current, now, ExecutionAllowed: false, ExportDigest: null);
            var (sealedExport, bytes) = Seal(export, "assignment-export", (e, d) => e with { ExportDigest = d });
            if (bytes > maxBodyBytes)
            {
                return GovResult<AssignmentExportDto>.Fail(422, "export_too_large", $"The export would be {bytes} bytes; the limit is {maxBodyBytes}. Nothing was exported.",
                    GovKernel.Audit(c, evt, AuditOutcome.Denied, projectId, $"422 export_too_large {bytes}B > {maxBodyBytes}B", s.Now));
            }

            s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"grant {grant.GrantDigest[..12]} {status} export {sealedExport.ExportDigest![..12]} {bytes}B", s.Now));
            return GovResult<AssignmentExportDto>.Ok(sealedExport);
        }, ct);
}
