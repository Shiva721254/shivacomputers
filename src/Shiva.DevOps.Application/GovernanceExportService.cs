using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

/// <summary>
/// Architecture decisions, risks, handoff checkpoints and planning exports (P02-F20–F24). Exports are documents for
/// manual, separately authorized use: they always carry executionAllowed=false and the planning banner.
/// </summary>
public sealed class GovernanceExportService(IGovernanceStore store, StaleThreshold staleThreshold)
{
    public const string PlanningBanner = "PLANNING EXPORT — NOT AN EXECUTION AUTHORIZATION";
    public const string StaleBanner = "STALE/HISTORICAL — DO NOT EXECUTE";
    public const int ExportSchema = 1;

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

            var found = await HandoffById(s, projectId, handoffId);
            if (found.Value is not { } handoff)
            {
                return GovResult<HandoffExportDto>.Fail(404, "not_found", "Not found.");
            }

            var now = GovText.Micro(s.Now);
            var digest = Canonical.Digest("handoff-export", Canonical.SerializeText(Canonical.Obj(
                ("banner", PlanningBanner), ("exportedAt", now), ("handoffSnapshotDigest", handoff.SnapshotDigest), ("projectId", projectId), ("schemaVersion", ExportSchema))));
            s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"handoff {handoff.SnapshotDigest[..12]} export {digest[..12]}", s.Now));
            return GovResult<HandoffExportDto>.Ok(new HandoffExportDto(PlanningBanner, ExportSchema, projectId, project!.Code, handoff, digest, now, ExecutionAllowed: false));
        }, ct);

    // ================================================================== assignment export

    /// <summary>
    /// Planning export built from the immutable grant snapshot. Non-active grants export only with the stale banner
    /// and a status that says so; nothing in it authorizes execution.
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
            var (status, reasons) = await GovernanceApprovalService.StatusAsync(s, grant, proposal, staleThreshold.Value);
            var banner = status == "Active" ? PlanningBanner : StaleBanner + " · " + PlanningBanner;

            var taskIds = doc.Tasks.Select(t => t.Id).ToList();
            var tasks = (await s.ListAsync(s.Query<DevelopmentTask>().Where(t => taskIds.Contains(t.Id)))).ToDictionary(t => t.Id);
            var milestoneIds = doc.Tasks.Select(t => t.MilestoneId).Distinct().ToList();
            var milestones = (await s.ListAsync(s.Query<Milestone>().Where(m => milestoneIds.Contains(m.Id)))).ToDictionary(m => m.Id);
            var revIds = doc.Tasks.SelectMany(t => t.RequirementRevisions.Select(r => r.Id)).Distinct().ToList();
            var revisions = (await s.ListAsync(s.Query<RequirementRevision>().Where(r => revIds.Contains(r.Id)))).ToDictionary(r => r.Id);
            var reqIds = revisions.Values.Select(r => r.RequirementId).Distinct().ToList();
            var requirements = (await s.ListAsync(s.Query<Requirement>().Where(r => reqIds.Contains(r.Id)))).ToDictionary(r => r.Id);
            var prereqIds = doc.Tasks.SelectMany(t => t.Prerequisites.Select(p => p.Id)).Distinct().ToList();
            var prereqs = (await s.ListAsync(s.Query<DevelopmentTask>().Where(t => prereqIds.Contains(t.Id)))).ToDictionary(t => t.Id);
            var bindings = await s.ListAsync(s.Query<TaskRepository>().Where(b => taskIds.Contains(b.TaskId)));

            var exportTasks = doc.Tasks.Select(dt =>
            {
                var t = tasks[dt.Id];
                return new ExportTask(t.Id, t.Code, t.Title, t.Objective, dt.TaskType, dt.State, V.S(dt.Version), dt.MilestoneId, milestones[dt.MilestoneId].Code,
                    dt.Prerequisites.Select(p => new ExportDependency(p.Id, prereqs[p.Id].Code, prereqs[p.Id].State.ToString())).ToList(),
                    dt.RequirementRevisions.Select(r =>
                    {
                        var rev = revisions[r.Id];
                        var dto = GovernancePlanningService.ToDto(rev, requirements[rev.RequirementId].Code, true);
                        return new ExportRequirement(rev.RequirementId, dto.RequirementCode, rev.Id, rev.Revision, rev.Title, rev.Body, dto.AcceptanceCriteria, rev.ContentDigest);
                    }).ToList(),
                    bindings.Where(b => b.TaskId == t.Id).Select(b => GovernancePlanningService.ToDto(b, includeInventory: false)).ToList());
            }).ToList();

            var unmet = reasons.Concat(doc.Gates.Where(g => g.Kind == nameof(GateKind.IndependentEvidence)).Select(g => $"GATE_UNVERIFIED:{g.Code}"))
                .Distinct(StringComparer.Ordinal).ToList();
            var (assignments, _) = await PolicySnapshot.LoadAsync(s, projectId, doc.Bindings.Select(b => b.RepositoryId));
            var activePolicyDigest = assignments.FirstOrDefault(a => a.ScopeKey == PolicyAssignment.ProjectScope)?.ProfileDigest ?? PolicySnapshot.BuiltInDigest;
            var adrs = (await s.ListAsync(s.Query<ArchitectureDecision>().Where(a => a.ProjectId == projectId).Select(a => new { a.Id, a.SupersedesId })));
            var supersededIds = adrs.Where(a => a.SupersedesId != null).Select(a => a.SupersedesId!.Value).ToHashSet();
            var relevant = adrs.Where(a => !supersededIds.Contains(a.Id)).Select(a => a.Id).Order().Take(50).ToList();
            var checkpoint = await s.FirstAsync(s.Query<HandoffCheckpoint>().Where(h => h.ProjectId == projectId && h.GrantId == grantId).OrderByDescending(h => h.Id));
            var now = GovText.Micro(s.Now);

            var plans = doc.OperationPlans.Select(p => new OperationPlanDto(p.Operation, p.BindingKey, p.TargetRef, p.GateCodes)).ToList();
            var scope = doc.Scope.Select(x => new ScopeEntryDto(x.BindingKey, x.Path, x.ChangeKind, x.ExpectedBlob, x.ExpectedMode, x.AllowedMode)).ToList();
            var gates = doc.Gates.Select(x => new GateDto(x.Code, x.Operation, x.Kind, x.Description,
                x.Kind == nameof(GateKind.IndependentEvidence) ? "Unverified (unavailable in Phase 2)" : "Evaluated at preview")).ToList();
            var verification = new List<string>
            {
                "Re-verify the exact baseline commit and tree before any separately authorized work.",
                "Every change must stay inside the declared scope; protected paths and refs are never targets.",
                "Independent gates require evidence produced outside this system; this export does not satisfy them.",
            };

            var digest = Canonical.Digest("assignment-export", Canonical.SerializeText(Canonical.Obj(
                ("banner", banner), ("exportedAt", now), ("grantDigest", grant.GrantDigest), ("proposalDigest", grant.ProposalDigest), ("schemaVersion", ExportSchema),
                ("status", status), ("unmetBlockers", unmet.Select(x => (object?)x).ToList()))));
            s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"grant {grant.GrantDigest[..12]} {status} export {digest[..12]}", s.Now));
            return GovResult<AssignmentExportDto>.Ok(new AssignmentExportDto(banner, status, ExportSchema, projectId, project!.Code, grant.Id, grant.GrantDigest,
                proposal.Id, proposal.ProposalCode, proposal.ProposalDigest, grant.ApprovedAt, grant.ExpiresAt, exportTasks, plans, scope, gates, unmet,
                activePolicyDigest, doc.ProhibitedActions, verification, relevant, checkpoint?.NextAction, ExecutionAllowed: false, doc.InventoryAssurance, digest, now));
        }, ct);
}
