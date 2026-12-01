using System.Text;
using System.Text.RegularExpressions;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

/// <summary>
/// Programme proposals, human approval, immutable grants, revocation, previews, policies and emergency stop
/// (P02-F09–F19). Everything is a local synthetic governance record; nothing here can execute or dispatch.
/// </summary>
public sealed partial class GovernanceApprovalService(IGovernanceStore store, StaleThreshold staleThreshold)
{
    public const int MaxTasks = 20;
    public const int MaxBindings = 10;
    public const int MaxExtraGates = 20;
    public const int MaxProposalsPerProject = 1000;
    public const int PreviewsPerMinute = 30;
    /// <summary>Detail prefix of an admitted (quota-counted) evaluation audit.</summary>
    public const string AdmittedMarker = "admitted ";

    public const string QuotaRejectedEvent = "governance.grant.evaluate.quota_rejected";

    public const string EvaluateNotFoundEvent = "governance.grant.evaluate.not_found";

    // ================================================================== proposals

    public Task<GovResult<ProposalDetail>> SubmitAsync(GovCaller c, Guid projectId, Mutation mutation, ProposalRequest r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.proposal.submit";
            var (level, project) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<ProposalDetail>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                await s.LockProjectAsync(projectId);
                var code = GovText.Code("code", r.Code);
                if (await s.AnyAsync(s.Query<ApprovalProposal>().Where(p => p.ProjectId == projectId && p.ProposalCode == code)))
                {
                    return GovKernel.Fail<ProposalDetail>(s, c, 409, "duplicate_code", "A proposal with this code exists.", evt, projectId);
                }

                if (await s.CountAsync(s.Query<ApprovalProposal>().Where(p => p.ProjectId == projectId)) >= MaxProposalsPerProject)
                {
                    return GovKernel.Fail<ProposalDetail>(s, c, 409, "limit_reached", $"At most {MaxProposalsPerProject} proposals per project.", evt, projectId);
                }

                var build = await BuildDocumentAsync(s, c, project!, code, r);
                if (build.Problem is { } problem)
                {
                    return GovKernel.Fail<ProposalDetail>(s, c, problem.Status, problem.Code, problem.Detail, evt, projectId);
                }

                var doc = build.Document!;
                if (doc.IncompleteReasons() is { Count: > 0 } missing)
                {
                    return GovKernel.Fail<ProposalDetail>(s, c, 409, "snapshot_incomplete", "The content snapshot could not be captured completely: " + string.Join("; ", missing), evt, projectId);
                }

                var text = ProposalDocuments.ToCanonicalText(doc);
                if (!ProposalDocuments.CanonicalIntact(text))
                {
                    throw new InvalidOperationException("Proposal canonicalization is not idempotent; refusing to persist.");   // R02 self-check
                }
                var proposal = ApprovalProposal.Create(doc.ProposalId, projectId, code, text, c.UserId, doc.SubmittedAt, doc.ExpiresAt);
                s.Add(proposal);
                foreach (var t in doc.Tasks)
                {
                    s.Add(ProposalTask.Create(projectId, proposal.Id, t.Id, t.Version));
                }

                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"proposal {code} {proposal.ProposalDigest[..12]} tasks {doc.Tasks.Count}", s.Now, op));
                await s.FlushAsync();
                return GovResult<ProposalDetail>.Created(await DetailAsync(s, proposal), $"/api/v1/projects/{projectId}/proposals/{proposal.Id}");
            }, async (id, status) => GovKernel.Replayed(await ProposalById(s, projectId, id), status), p => p.Id);
        }, ct);

    private sealed record BuildResult(ProposalDocument? Document, (int Status, string Code, string Detail)? Problem);

    private static BuildResult Problem(int status, string code, string detail) => new(null, (status, code, detail));

    /// <summary>Re-reads every input under the transaction and captures the immutable snapshot. Nothing is broadened.</summary>
    private async Task<BuildResult> BuildDocumentAsync(IGovernanceSession s, GovCaller c, Project project, string code, ProposalRequest r)
    {
        var now = s.Now;
        if (project.Status != ProjectStatus.Active)
        {
            return Problem(409, "project_inactive", "Only active projects can receive proposals.");
        }

        var taskIds = r.TaskIds ?? [];
        if (taskIds.Count is < 1 or > MaxTasks || taskIds.Distinct().Count() != taskIds.Count)
        {
            return Problem(422, "validation_failed", $"taskIds: Provide 1–{MaxTasks} distinct tasks.");
        }

        if ((r.Scope ?? []).Count > PolicyProfile.HardMaxScopeEntries || (r.ExtraGates ?? []).Count > MaxExtraGates || (r.OperationPlans ?? []).Count is < 1 or > 50)
        {
            return Problem(422, "validation_failed", "Too many scope entries, gates or operation plans (or no operation plan).");
        }

        await s.LockTasksAsync(taskIds);
        var tasks = await s.ListAsync(s.Query<DevelopmentTask>().Where(t => taskIds.Contains(t.Id) && t.ProjectId == project.Id));
        if (tasks.Count != taskIds.Count)
        {
            return Problem(422, "validation_failed", "taskIds: Unknown task in this project.");
        }

        var milestoneIds = tasks.Select(t => t.MilestoneId).Distinct().ToList();
        var milestones = (await s.ListAsync(s.Query<Milestone>().Where(m => milestoneIds.Contains(m.Id)))).ToDictionary(m => m.Id);
        foreach (var t in tasks)
        {
            if (t.State != DevelopmentTaskState.Ready)
            {
                return Problem(409, "task_not_ready", $"Task {t.Code} must be Ready.");
            }

            if (milestones[t.MilestoneId].State != MilestoneState.Active)
            {
                return Problem(409, "milestone_inactive", $"Task {t.Code} belongs to a milestone that is not Active.");
            }
        }

        // Dependencies: planning prerequisites outside the programme must already be complete; everything else
        // becomes a PREREQUISITES gate evaluated at preview time (never falsely passed).
        var edges = await s.ListAsync(s.Query<TaskDependency>().Where(d => taskIds.Contains(d.TaskId)));
        var prereqIds = edges.Select(e => e.PrerequisiteId).Distinct().ToList();
        var prereqs = (await s.ListAsync(s.Query<DevelopmentTask>().Where(t => prereqIds.Contains(t.Id)))).ToDictionary(t => t.Id);
        foreach (var p in prereqs.Values.Where(p => !taskIds.Contains(p.Id) && p.TaskType == DevelopmentTaskType.Planning && p.State != DevelopmentTaskState.PlanningComplete))
        {
            return Problem(409, "prerequisites_incomplete", $"Planning prerequisite {p.Code} is not complete.");
        }

        // Requirement revisions: every link must be the latest revision.
        var links = await s.ListAsync(s.Query<TaskRequirementLink>().Where(l => taskIds.Contains(l.TaskId)));
        var revisionIds = links.Select(l => l.RequirementRevisionId).Distinct().ToList();
        var revisions = (await s.ListAsync(s.Query<RequirementRevision>().Where(x => revisionIds.Contains(x.Id)))).ToDictionary(x => x.Id);
        foreach (var rev in revisions.Values)
        {
            var latest = await s.FirstAsync(s.Query<RequirementRevision>().Where(x => x.RequirementId == rev.RequirementId).OrderByDescending(x => x.Revision));
            if (latest!.Id != rev.Id)
            {
                return Problem(409, "requirement_stale", "A linked requirement has a newer revision; update the task first.");
            }
        }

        // Repository bindings: identical baselines may be shared by tasks; conflicting ones are rejected.
        var taskBindings = await s.ListAsync(s.Query<TaskRepository>().Where(b => taskIds.Contains(b.TaskId)));
        foreach (var t in tasks.Where(t => t.TaskType == DevelopmentTaskType.Execution && taskBindings.All(b => b.TaskId != t.Id)))
        {
            return Problem(409, "execution_task_unbound", $"Execution task {t.Code} needs a repository binding.");
        }

        var bindingGroups = taskBindings.GroupBy(b => b.BindingKey, StringComparer.Ordinal).ToList();
        if (bindingGroups.Count > MaxBindings)
        {
            return Problem(422, "validation_failed", $"At most {MaxBindings} repository bindings per proposal.");
        }

        List<DocBinding> docBindings = [];
        var baselines = new Dictionary<string, Dictionary<string, InventoryEntry>>(StringComparer.Ordinal);
        foreach (var group in bindingGroups)
        {
            var first = group.First();
            if (group.Any(b => b.CommitSha != first.CommitSha || b.TreeSha != first.TreeSha || b.InventoryDigest != first.InventoryDigest || b.InstallationId != first.InstallationId))
            {
                return Problem(409, "binding_conflict", "Tasks bind the same repository/ref with different baselines.");
            }

            var catalog = await CatalogIdentity.LoadAsync(s, project.Id, first.RepositoryId, first.InstallationId, first.RefName);
            if (catalog.Problem is { } cp)
            {
                return Problem(409, cp.Code, cp.Detail);
            }

            if (catalog.Repository!.AccountId != first.AccountId)
            {
                return Problem(409, "repository_access_lost", "The repository account changed since the binding was declared.");
            }

            var observed = catalog.Ref!;
            if (observed.TreeSha is null || !CatalogIdentity.IsFresh(observed.ObservedAt, now, staleThreshold.Value) || catalog.Access!.AccessState == AccessState.Stale)
            {
                return Problem(409, "baseline_unverified", "The bound baseline has no fresh complete observation; synchronize first.");
            }

            if (observed.CommitSha != first.CommitSha || observed.TreeSha != first.TreeSha)
            {
                return Problem(409, "baseline_drift", "The observed baseline differs from the declared binding.");
            }

            baselines[group.Key] = Inventory.Parse(first.BaselineInventory).ToDictionary(e => e.Path, StringComparer.Ordinal);
            docBindings.Add(new DocBinding(group.Key, first.RepositoryId, first.InstallationId, first.AccountId, first.Provider, V.S(first.ExternalRepositoryId),
                first.ProviderMode.ToString(), first.RefName, first.CommitSha, first.TreeSha, observed.ObservedAt, catalog.Association!.AssociatedAt,
                catalog.Repository.DefaultBranch, first.InventoryDigest, group.Select(b => b.TaskId).Distinct().OrderBy(x => x.ToString("D"), StringComparer.Ordinal).ToList()));
        }

        // Policy and controls.
        GovernanceControl? global;
        try
        {
            global = await s.FirstAsync(s.Query<GovernanceControl>().Where(x => x.ScopeKey == GovernanceControl.GlobalKey));
        }
        catch (InvalidOperationException)
        {
            global = null;
        }

        if (global is null)
        {
            return Problem(503, "governance_unavailable", "Governance control state is unavailable; failing closed.");
        }

        var projectKey = GovernanceControl.ProjectKey(project.Id);
        var projectControl = await s.FirstAsync(s.Query<GovernanceControl>().Where(x => x.ScopeKey == projectKey));
        if (global.IsStopped || projectControl?.IsStopped == true)
        {
            return Problem(409, "emergency_stop", "Governance is stopped; no proposals are accepted.");
        }

        var (assignments, profiles) = await PolicySnapshot.LoadAsync(s, project.Id, docBindings.Select(b => b.RepositoryId));
        var projectPolicy = PolicySnapshot.ForBinding(profiles, null);
        if (r.DurationHours < 1 || r.DurationHours > projectPolicy.MaxGrantHours
            || docBindings.Any(b => r.DurationHours > PolicySnapshot.ForBinding(profiles, b.RepositoryId).MaxGrantHours))
        {
            return Problem(422, "validation_failed", $"durationHours: 1–{projectPolicy.MaxGrantHours} hours under the active policy.");
        }

        // Exact scope rules against the declared baseline inventories.
        var scope = new List<DocScope>();
        foreach (var (entry, i) in (r.Scope ?? []).Select((e, i) => (e, i)))
        {
            if (entry is null || !baselines.TryGetValue(entry.BindingKey ?? string.Empty, out var baseline))
            {
                return Problem(422, "validation_failed", $"scope[{i}].bindingKey: Not a binding of this programme.");
            }

            var path = ScopePaths.Validate(entry.Path, $"scope[{i}].path");
            var repoId = docBindings.First(b => b.BindingKey == entry.BindingKey).RepositoryId;
            var policy = PolicySnapshot.ForBinding(profiles, repoId);
            if (policy.IsProtectedPath(path))
            {
                return Problem(409, "protected_path", $"scope[{i}]: {path} is protected and cannot be a change target.");
            }

            if (!Enum.IsDefined(entry.ChangeKind))
            {
                return Problem(422, "validation_failed", $"scope[{i}].changeKind: Unknown.");
            }

            baseline.TryGetValue(path, out var existing);
            DocScope rule;
            switch (entry.ChangeKind)
            {
                case ChangeKind.Create when existing is not null:
                    return Problem(409, "scope_invalid", $"scope[{i}]: {path} exists; it cannot be created.");
                case ChangeKind.Create when entry.AllowedMode is null || !Inventory.Modes.Contains(entry.AllowedMode):
                    return Problem(422, "validation_failed", $"scope[{i}].allowedMode: Declare 100644 or 100755.");
                case ChangeKind.Create:
                    rule = new DocScope(entry.BindingKey!, path, nameof(ChangeKind.Create), null, null, entry.AllowedMode);
                    break;
                case ChangeKind.Modify when existing is null:
                    return Problem(409, "scope_invalid", $"scope[{i}]: {path} does not exist in the baseline.");
                case ChangeKind.Modify when entry.AllowedMode is not null && entry.AllowedMode != existing.Mode:
                    return Problem(409, "scope_invalid", $"scope[{i}]: mode changes are not allowed.");
                case ChangeKind.Modify:
                    rule = new DocScope(entry.BindingKey!, path, nameof(ChangeKind.Modify), existing.Blob, existing.Mode, existing.Mode);
                    break;
                case ChangeKind.Delete when existing is null:
                    return Problem(409, "scope_invalid", $"scope[{i}]: {path} does not exist in the baseline.");
                case ChangeKind.Delete when entry.AllowedMode is not null:
                    return Problem(422, "validation_failed", $"scope[{i}].allowedMode: Not allowed for deletion.");
                default:
                    rule = new DocScope(entry.BindingKey!, path, nameof(ChangeKind.Delete), existing!.Blob, existing.Mode, null);
                    break;
            }

            scope.Add(rule);
        }

        foreach (var group in scope.GroupBy(x => x.BindingKey, StringComparer.Ordinal))
        {
            try
            {
                ScopePaths.EnsureNoCollisions(group.Select(x => x.Path), "scope");
            }
            catch (DomainValidationException)
            {
                return Problem(409, "scope_conflict", "Duplicate or colliding scope paths for one binding.");
            }

            var limit = PolicySnapshot.ForBinding(profiles, docBindings.First(b => b.BindingKey == group.Key).RepositoryId).MaxScopeEntries;
            if (group.Count() > limit)
            {
                return Problem(422, "validation_failed", $"scope: At most {limit} entries for this binding under the active policy.");
            }
        }

        // Gates: server mandatory gates per planned operation, plus caller extra gates (always independent evidence).
        var extra = new List<DocGate>();
        foreach (var (g, i) in (r.ExtraGates ?? []).Select((g, i) => (g, i)))
        {
            if (g is null || !GateCode().IsMatch(g.Code ?? string.Empty) || GovernanceGates.Reserved.Contains(g.Code!) || !Enum.IsDefined(g.Operation))
            {
                return Problem(422, "validation_failed", $"extraGates[{i}]: Use an unreserved code like SECURITY_REVIEW and a known operation.");
            }

            extra.Add(new DocGate(g.Code!, g.Operation.ToString(), nameof(GateKind.IndependentEvidence), GovText.Required($"extraGates[{i}].description", g.Description, 1000)));
        }

        if (extra.GroupBy(x => (x.Code, x.Operation)).Any(x => x.Count() > 1))
        {
            return Problem(409, "gate_conflict", "Duplicate extra gate codes for one operation.");
        }

        // Operation plans: explicit binding/target per operation; no cross product, no protected targets.
        var plans = new List<DocOperationPlan>();
        foreach (var (p, i) in (r.OperationPlans ?? []).Select((p, i) => (p, i)))
        {
            if (p is null || !Enum.IsDefined(p.Operation))
            {
                return Problem(422, "validation_failed", $"operationPlans[{i}].operation: Unknown operation.");
            }

            var binding = p.BindingKey is null ? null : docBindings.FirstOrDefault(b => b.BindingKey == p.BindingKey);
            var policy = PolicySnapshot.ForBinding(profiles, binding?.RepositoryId);
            if (!policy.Operations.Contains(p.Operation))
            {
                return Problem(409, "operation_not_allowed", $"operationPlans[{i}]: {p.Operation} is not allowed by the active policy.");
            }

            if (p.Operation == GovernanceOperation.PlanAssignment)
            {
                if (p.BindingKey is not null || p.TargetRef is not null)
                {
                    return Problem(422, "validation_failed", $"operationPlans[{i}]: PlanAssignment has no binding or target.");
                }
            }
            else
            {
                if (binding is null)
                {
                    return Problem(422, "validation_failed", $"operationPlans[{i}].bindingKey: Required and must be a binding of this programme.");
                }

                var target = p.TargetRef ?? string.Empty;
                if (GovernanceRefs.IsProtected(target, binding.DefaultBranch))
                {
                    return Problem(409, "protected_branch", $"operationPlans[{i}]: {target} is protected.");
                }

                var targetOk = p.Operation == GovernanceOperation.DevelopIntegrate ? target == "develop" : policy.AllowsRef(target);
                if (!targetOk)
                {
                    return Problem(409, "target_not_allowed", $"operationPlans[{i}].targetRef: Not an allowed target for {p.Operation}.");
                }
            }

            var codes = (p.GateCodes ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            var known = GovernanceGates.Mandatory(p.Operation, policy.RequireIndependentReview).Select(g => g.Code).Concat(extra.Where(x => x.Operation == p.Operation.ToString()).Select(x => x.Code));
            if (codes.Any(x => !known.Contains(x)))
            {
                return Problem(422, "validation_failed", $"operationPlans[{i}].gateCodes: Refer only to defined gates.");
            }

            plans.Add(new DocOperationPlan(p.Operation.ToString(), p.BindingKey, p.TargetRef, codes));
        }

        if (plans.GroupBy(x => (x.Operation, x.BindingKey, x.TargetRef)).Any(x => x.Count() > 1))
        {
            return Problem(409, "plan_conflict", "Duplicate operation plan.");
        }

        foreach (var t in tasks.Where(t => t.TaskType == DevelopmentTaskType.Execution))
        {
            var keys = docBindings.Where(b => b.TaskIds.Contains(t.Id)).Select(b => b.BindingKey).ToHashSet(StringComparer.Ordinal);
            if (!plans.Any(p => p.BindingKey is not null && keys.Contains(p.BindingKey)))
            {
                return Problem(409, "execution_task_without_plan", $"Execution task {t.Code} needs a repository operation plan.");
            }
        }

        if (scope.Any(x => !plans.Any(p => p.BindingKey == x.BindingKey && p.Operation != nameof(GovernanceOperation.PlanAssignment))))
        {
            return Problem(409, "scope_without_operation", "Every scoped binding needs a repository operation plan.");
        }

        foreach (var g in extra.Where(g => !plans.Any(p => p.Operation == g.Operation)))
        {
            return Problem(409, "gate_without_operation", $"Gate {g.Code} refers to an operation that is not planned.");
        }

        var gates = new List<DocGate>();
        foreach (var op in plans.Select(p => Enum.Parse<GovernanceOperation>(p.Operation)).Distinct())
        {
            var requireReview = plans.Where(p => p.Operation == op.ToString())
                .Any(p => PolicySnapshot.ForBinding(profiles, docBindings.FirstOrDefault(b => b.BindingKey == p.BindingKey)?.RepositoryId).RequireIndependentReview);
            gates.AddRange(GovernanceGates.Mandatory(op, requireReview).Select(g => new DocGate(g.Code, g.Operation.ToString(), g.Kind.ToString(), g.Description)));
        }

        gates.AddRange(extra);

        var proposalId = Guid.CreateVersion7();
        var requirementIds = revisions.Values.Select(x => x.RequirementId).Distinct().ToList();
        var requirementCodes = (await s.ListAsync(s.Query<Requirement>().Where(x => requirementIds.Contains(x.Id)))).ToDictionary(x => x.Id, x => x.Code);
        var docTasks = tasks.OrderBy(t => t.Id.ToString("D"), StringComparer.Ordinal).Select(t => new DocTask(t.Id, t.Code, t.Version, t.TaskType.ToString(), t.State.ToString(),
            t.MilestoneId, milestones[t.MilestoneId].State.ToString(),
            links.Where(l => l.TaskId == t.Id).Select(l => revisions[l.RequirementRevisionId])
                .OrderBy(x => x.Id.ToString("D"), StringComparer.Ordinal).Select(x =>
                {
                    var dto = GovernancePlanningService.ToDto(x, requirementCodes[x.RequirementId], true);
                    return new DocRevision(x.Id, x.RequirementId, x.Revision, x.ContentDigest, dto.RequirementCode, x.Title, x.Body,
                        dto.AcceptanceCriteria.Select(c => new DocCriterion(c.Index, c.Code, c.Text)).ToList());
                }).ToList(),
            edges.Where(e => e.TaskId == t.Id).Select(e => prereqs[e.PrerequisiteId])
                .OrderBy(x => x.Id.ToString("D"), StringComparer.Ordinal).Select(x => new DocPrerequisite(x.Id, x.TaskType.ToString(), x.Code, x.State.ToString(), x.Version)).ToList(),
            t.Title, t.Objective, milestones[t.MilestoneId].Code)).ToList();

        // Complete declared inventory and binding identities from the exact rows that passed the checks above.
        docBindings = docBindings.Select(b =>
        {
            var group = bindingGroups.First(g => g.Key == b.BindingKey);
            return b with
            {
                BindingIds = group.Select(x => x.Id).OrderBy(x => x.ToString("D"), StringComparer.Ordinal).ToList(),
                Inventory = baselines[b.BindingKey].Values.OrderBy(e => e.Path, StringComparer.Ordinal).Select(e => new DocInventoryEntry(e.Path, e.Blob, e.Mode)).ToList(),
            };
        }).ToList();

        static DocEffectivePolicy Effective(string? key, EffectivePolicy e) => new(key,
            e.Operations.Select(o => o.ToString()).Order(StringComparer.Ordinal).ToList(), e.RefPrefixSets.Select(x => (IReadOnlyList<string>)x.ToList()).ToList(),
            e.ProtectedPaths.Order(StringComparer.Ordinal).ToList(), e.MaxGrantHours, e.MaxScopeEntries, e.RequireIndependentReview);
        var effective = new List<DocEffectivePolicy> { Effective(null, projectPolicy) };
        effective.AddRange(docBindings.OrderBy(b => b.BindingKey, StringComparer.Ordinal).Select(b => Effective(b.BindingKey, PolicySnapshot.ForBinding(profiles, b.RepositoryId))));

        return new BuildResult(new ProposalDocument(
            ApprovalProposal.SchemaVersion, "programme-proposal", proposalId, project.Id, project.Code, project.Status.ToString(), project.Version, code,
            c.UserId, now, now.AddHours(r.DurationHours), r.DurationHours, docTasks,
            DependencyGraph.Digest(edges.Select(e => (e.TaskId, e.PrerequisiteId))),
            docBindings.OrderBy(b => b.BindingKey, StringComparer.Ordinal).ToList(),
            scope.OrderBy(x => x.BindingKey, StringComparer.Ordinal).ThenBy(x => x.Path, StringComparer.Ordinal).ToList(),
            plans.OrderBy(p => p.Operation, StringComparer.Ordinal).ThenBy(p => p.BindingKey ?? string.Empty, StringComparer.Ordinal).ThenBy(p => p.TargetRef ?? string.Empty, StringComparer.Ordinal).ToList(),
            gates.OrderBy(g => g.Operation, StringComparer.Ordinal).ThenBy(g => g.Code, StringComparer.Ordinal).ToList(),
            new DocPolicy(assignments, PolicySnapshot.BuiltInDigest),
            new DocControls(global.Epoch, projectControl?.Epoch ?? 1),
            ProposalDocuments.Prohibitions, false, nameof(ProviderMode.Synthetic), "Declared",
            ProposalDocument.CompleteSnapshot, effective, ProposalDocuments.Verification, Canonical.Canon2Name), null);
    }

    [GeneratedRegex("^[A-Z][A-Z0-9_]{1,63}$")]
    private static partial Regex GateCode();

    public Task<GovResult<Page<ProposalSummary>>> ListProposalsAsync(GovCaller c, Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<Page<ProposalSummary>>(s, c, level, GovNeed.Detail, "governance.proposal.list", projectId) is { } denied)
            {
                return denied;
            }

            var take = GovKernel.Limit(limit);
            var q = s.Query<ApprovalProposal>().Where(p => p.ProjectId == projectId);
            if (GovKernel.ReadCursor(cursor, "proposals", projectId, string.Empty) is { } after)
            {
                q = q.Where(p => p.Id.CompareTo(after) > 0);
            }

            var rows = await s.ListAsync(q.OrderBy(p => p.Id).Take(take + 1));
            var ids = rows.Select(p => p.Id).ToList();
            var decisions = (await s.ListAsync(s.Query<ProposalDecision>().Where(d => ids.Contains(d.ProposalId)))).ToDictionary(d => d.ProposalId);
            var grants = (await s.ListAsync(s.Query<ExecutionGrant>().Where(g => ids.Contains(g.ProposalId)))).ToDictionary(g => g.ProposalId, g => g.Id);
            var counts = (await s.ListAsync(s.Query<ProposalTask>().Where(t => ids.Contains(t.ProposalId)).Select(t => t.ProposalId)))
                .GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
            return GovResult<Page<ProposalSummary>>.Ok(GovKernel.ToPage(rows, take, p => p.Id,
                p => new ProposalSummary(p.Id, p.ProposalCode, p.ProposalDigest, State(p, decisions.GetValueOrDefault(p.Id), s.Now), counts.GetValueOrDefault(p.Id),
                    p.SubmittedBy, p.SubmittedAt, p.ExpiresAt, grants.TryGetValue(p.Id, out var g) ? g : null), "proposals", projectId, string.Empty));
        }, ct);

    public Task<GovResult<ProposalDetail>> GetProposalAsync(GovCaller c, Guid projectId, Guid proposalId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<ProposalDetail>(s, c, level, GovNeed.Detail, "governance.proposal.read", projectId) is { } denied)
            {
                return denied;
            }

            return await ProposalById(s, projectId, proposalId);
        }, ct);

    private async Task<GovResult<ProposalDetail>> ProposalById(IGovernanceSession s, Guid projectId, Guid? proposalId)
    {
        var p = await s.FirstAsync(s.Query<ApprovalProposal>().Where(x => x.Id == proposalId && x.ProjectId == projectId));
        return p is null ? GovResult<ProposalDetail>.Fail(404, "not_found", "Not found.") : GovResult<ProposalDetail>.Ok(await DetailAsync(s, p));
    }

    private async Task<ProposalDetail> DetailAsync(IGovernanceSession s, ApprovalProposal p)
    {
        var decision = await s.FirstAsync(s.Query<ProposalDecision>().Where(d => d.ProposalId == p.Id));
        var grant = await s.FirstAsync(s.Query<ExecutionGrant>().Where(g => g.ProposalId == p.Id));
        var tasks = await s.ListAsync(s.Query<ProposalTask>().Where(t => t.ProposalId == p.Id));
        var state = State(p, decision, s.Now);
        var warnings = new List<string>();
        if (state == "Pending")
        {
            var doc = ProposalDocuments.Parse(p.CanonicalDocument);
            var standing = await GovernancePolicyEvaluator.CheckStandingAsync(s, doc, doc.Controls.GlobalEpoch, doc.Controls.ProjectEpoch, staleThreshold.Value);
            warnings.AddRange(standing.Ordered);
            if (doc.IncompleteReasons().Count > 0)
            {
                warnings.Add("SNAPSHOT_INCOMPLETE");
            }
        }

        return new ProposalDetail(p.Id, p.ProjectId, p.ProposalCode, p.DocumentSchema, p.ProposalDigest, p.CanonicalDocument, state,
            tasks.OrderBy(t => t.TaskId.ToString("D"), StringComparer.Ordinal).Select(t => new ProposalTaskDto(t.TaskId, V.S(t.TaskVersion))).ToList(),
            p.SubmittedBy, p.SubmittedAt, p.ExpiresAt, decision is null ? null : ToDto(decision), grant?.Id, warnings,
            ["Planning record only: approval grants no execution, dispatch or external permission.",
             "Repository inventories are owner declarations, not independently verified source evidence.",
             "Unobserved remote changes, or a baseline that changed and reverted between observations, cannot be detected in this synthetic phase."]);
    }

    private static string State(ApprovalProposal p, ProposalDecision? d, DateTimeOffset now) =>
        d is not null ? d.Decision.ToString() : now >= p.ExpiresAt ? "Expired" : "Pending";

    private static DecisionDto ToDto(ProposalDecision d) =>
        new(d.Id, d.ProposalId, d.ProposalDigest, d.Decision.ToString(), d.DecidedBy, d.DecidedAt, d.Reason, d.OperationId);

    // ================================================================== decisions

    /// <summary>
    /// Human Owner approval of the exact displayed digest. Locks global control → project control/project → proposal →
    /// tasks (ascending), re-validates everything, then inserts one decision, one grant, projections, audit and the
    /// idempotency record in one transaction. No authorization response exists before commit.
    /// </summary>
    public Task<GovResult<GrantDetail>> ApproveAsync(GovCaller c, Guid projectId, Guid proposalId, Mutation mutation, ApproveRequest r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.proposal.approve";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<GrantDetail>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            if (!GovernanceAccess.IsRecentSession(c, s.Now))
            {
                return GovKernel.Fail<GrantDetail>(s, c, 403, "reauthentication_required", "Sign out and sign in again (with MFA) within the last 10 minutes to approve.", evt, projectId);
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                if (!r.Acknowledged)
                {
                    return GovResult<GrantDetail>.Fail(422, "validation_failed", "acknowledged: Explicit acknowledgement is required.");
                }

                var global = await s.LockControlAsync(GovernanceControl.GlobalKey);
                await s.LockProjectAsync(projectId);
                var projectControl = await s.LockControlAsync(GovernanceControl.ProjectKey(projectId));
                await s.LockProposalAsync(proposalId);
                var proposal = await s.FirstAsync(s.Query<ApprovalProposal>().Where(p => p.Id == proposalId && p.ProjectId == projectId));
                if (proposal is null)
                {
                    return GovResult<GrantDetail>.Fail(404, "not_found", "Not found.");
                }

                var doc = ProposalDocuments.Parse(proposal.CanonicalDocument);
                await s.LockTasksAsync(doc.Tasks.Select(t => t.Id));
                if (global is null)
                {
                    return GovResult<GrantDetail>.Fail(503, "governance_unavailable", "Governance control state is unavailable; failing closed.");
                }

                if (await s.AnyAsync(s.Query<ProposalDecision>().Where(d => d.ProposalId == proposalId)))
                {
                    return GovKernel.Fail<GrantDetail>(s, c, 409, "proposal_decided", "This proposal already has a terminal decision.", evt, projectId);
                }

                if (s.Now >= proposal.ExpiresAt)
                {
                    return GovKernel.Fail<GrantDetail>(s, c, 409, "proposal_expired", "This proposal has expired; submit a new one.", evt, projectId);
                }

                if (!string.Equals(r.ProposalDigest, proposal.ProposalDigest, StringComparison.Ordinal)
                    || Canonical.Digest("proposal", proposal.CanonicalDocument) != proposal.ProposalDigest
                    || !ProposalDocuments.CanonicalIntact(proposal.CanonicalDocument))
                {
                    return GovKernel.Fail<GrantDetail>(s, c, 409, "digest_mismatch", "The approved digest does not match the immutable proposal.", evt, projectId);
                }

                if (doc.IncompleteReasons() is { Count: > 0 } missing)
                {
                    return GovKernel.Fail<GrantDetail>(s, c, 409, "snapshot_incomplete",
                        "This proposal predates complete content snapshots (" + string.Join("; ", missing) + "); it cannot be approved. Submit a new proposal.", evt, projectId);
                }

                var standing = await GovernancePolicyEvaluator.CheckStandingAsync(s, doc, doc.Controls.GlobalEpoch, doc.Controls.ProjectEpoch, staleThreshold.Value);
                if (standing.Reasons.Count > 0)
                {
                    return GovKernel.Fail<GrantDetail>(s, c, 409, "proposal_stale", "The proposal no longer matches current state: " + string.Join(", ", standing.Ordered), evt, projectId);
                }

                var decision = ProposalDecision.Create(projectId, proposalId, proposal.ProposalDigest, ProposalDecisionKind.Approved, c.UserId, s.Now, "Approved by owner after review.", op);
                var grant = ExecutionGrant.Create(projectId, proposal, decision, global.Epoch, projectControl?.Epoch ?? 1);
                s.Add(decision);
                s.Add(grant);
                await s.CheckpointAsync("approve.after-grant");
                foreach (var x in doc.Scope)
                {
                    s.Add(GrantScopeEntry.Create(projectId, grant.Id, new ScopeRule(x.BindingKey, x.Path, Enum.Parse<ChangeKind>(x.ChangeKind), x.ExpectedBlob, x.ExpectedMode, x.AllowedMode)));
                }

                foreach (var o in doc.OperationPlans.Select(p => Enum.Parse<GovernanceOperation>(p.Operation)).Distinct())
                {
                    s.Add(GrantOperationEntry.Create(projectId, grant.Id, o));
                }

                foreach (var g in doc.Gates)
                {
                    s.Add(GrantGate.Create(projectId, grant.Id, new GateDefinition(g.Code, Enum.Parse<GovernanceOperation>(g.Operation), Enum.Parse<GateKind>(g.Kind), g.Description)));
                }

                await s.CheckpointAsync("approve.before-audit");
                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"proposal {proposal.ProposalCode} {proposal.ProposalDigest[..12]} grant {grant.GrantDigest[..12]}", s.Now, op));
                await s.FlushAsync();
                await s.CheckpointAsync("approve.before-commit");
                return GovResult<GrantDetail>.Ok(await GrantDetailAsync(s, grant));
            }, async (id, status) => GovKernel.Replayed(await GrantById(s, projectId, id), status), g => g.Id);
        }, ct);

    public Task<GovResult<DecisionDto>> RejectAsync(GovCaller c, Guid projectId, Guid proposalId, Mutation mutation, ReasonedDecisionRequest r, CancellationToken ct) =>
        Decide(c, projectId, proposalId, mutation, r, ProposalDecisionKind.Rejected, ct);

    public Task<GovResult<DecisionDto>> WithdrawAsync(GovCaller c, Guid projectId, Guid proposalId, Mutation mutation, ReasonedDecisionRequest r, CancellationToken ct) =>
        Decide(c, projectId, proposalId, mutation, r, ProposalDecisionKind.Withdrawn, ct);

    private Task<GovResult<DecisionDto>> Decide(GovCaller c, Guid projectId, Guid proposalId, Mutation mutation, ReasonedDecisionRequest r, ProposalDecisionKind kind, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            var evt = "governance.proposal." + kind.ToString().ToLowerInvariant();
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<DecisionDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                await s.LockProjectAsync(projectId);
                await s.LockProposalAsync(proposalId);
                var proposal = await s.FirstAsync(s.Query<ApprovalProposal>().Where(p => p.Id == proposalId && p.ProjectId == projectId));
                if (proposal is null)
                {
                    return GovResult<DecisionDto>.Fail(404, "not_found", "Not found.");
                }

                if (kind == ProposalDecisionKind.Withdrawn && proposal.SubmittedBy != c.UserId)
                {
                    return GovKernel.Fail<DecisionDto>(s, c, 403, "forbidden", "Only the submitting owner can withdraw a proposal.", evt, projectId);
                }

                if (await s.AnyAsync(s.Query<ProposalDecision>().Where(d => d.ProposalId == proposalId)))
                {
                    return GovKernel.Fail<DecisionDto>(s, c, 409, "proposal_decided", "This proposal already has a terminal decision.", evt, projectId);
                }

                if (s.Now >= proposal.ExpiresAt)
                {
                    return GovKernel.Fail<DecisionDto>(s, c, 409, "proposal_expired", "This proposal has expired.", evt, projectId);
                }

                if (!string.Equals(r.ProposalDigest, proposal.ProposalDigest, StringComparison.Ordinal))
                {
                    return GovKernel.Fail<DecisionDto>(s, c, 409, "digest_mismatch", "The digest does not match the immutable proposal.", evt, projectId);
                }

                var decision = ProposalDecision.Create(projectId, proposalId, proposal.ProposalDigest, kind, c.UserId, s.Now, r.Reason, op);
                s.Add(decision);
                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"proposal {proposal.ProposalCode} {kind}", s.Now, op));
                return GovResult<DecisionDto>.Ok(ToDto(decision));
            }, async (id, status) =>
            {
                var d = await s.FirstAsync(s.Query<ProposalDecision>().Where(x => x.Id == id && x.ProjectId == projectId));
                return d is null ? GovResult<DecisionDto>.Fail(404, "not_found", "Not found.") : GovKernel.Replayed(GovResult<DecisionDto>.Ok(ToDto(d)), status);
            }, d => d.Id);
        }, ct);

    // ================================================================== grants

    public Task<GovResult<Page<GrantSummary>>> ListGrantsAsync(GovCaller c, Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<Page<GrantSummary>>(s, c, level, GovNeed.Detail, "governance.grant.list", projectId) is { } denied)
            {
                return denied;
            }

            var take = GovKernel.Limit(limit);
            var q = s.Query<ExecutionGrant>().Where(g => g.ProjectId == projectId);
            if (GovKernel.ReadCursor(cursor, "grants", projectId, string.Empty) is { } after)
            {
                q = q.Where(g => g.Id.CompareTo(after) > 0);
            }

            var rows = await s.ListAsync(q.OrderBy(g => g.Id).Take(take + 1));
            var summaries = new List<GrantSummary>();
            foreach (var g in rows.Take(take))
            {
                var proposal = await s.FirstAsync(s.Query<ApprovalProposal>().Where(p => p.Id == g.ProposalId));
                var (status, reasons) = await StatusAsync(s, g, proposal!, staleThreshold.Value);
                summaries.Add(new GrantSummary(g.Id, g.ProposalId, proposal!.ProposalCode, status, reasons, g.ApprovedAt, g.ExpiresAt));
            }

            return GovResult<Page<GrantSummary>>.Ok(new Page<GrantSummary>(summaries, rows.Count > take ? GovKernel.MakeCursor("grants", projectId, string.Empty, rows[take - 1].Id) : null));
        }, ct);

    public Task<GovResult<GrantDetail>> GetGrantAsync(GovCaller c, Guid projectId, Guid grantId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<GrantDetail>(s, c, level, GovNeed.Detail, "governance.grant.read", projectId) is { } denied)
            {
                return denied;
            }

            return await GrantById(s, projectId, grantId);
        }, ct);

    private async Task<GovResult<GrantDetail>> GrantById(IGovernanceSession s, Guid projectId, Guid? grantId)
    {
        var g = await s.FirstAsync(s.Query<ExecutionGrant>().Where(x => x.Id == grantId && x.ProjectId == projectId));
        return g is null ? GovResult<GrantDetail>.Fail(404, "not_found", "Not found.") : GovResult<GrantDetail>.Ok(await GrantDetailAsync(s, g));
    }

    private async Task<GrantDetail> GrantDetailAsync(IGovernanceSession s, ExecutionGrant g)
    {
        var proposal = (await s.FirstAsync(s.Query<ApprovalProposal>().Where(p => p.Id == g.ProposalId)))!;
        var doc = ProposalDocuments.Parse(proposal.CanonicalDocument);
        var (status, reasons) = await StatusAsync(s, g, proposal, staleThreshold.Value);
        var revocation = await s.FirstAsync(s.Query<GrantRevocation>().Where(x => x.GrantId == g.Id));
        return new GrantDetail(g.Id, g.ProjectId, g.ProposalId, proposal.ProposalCode, g.ProposalDigest, proposal.CanonicalDocument, g.GrantDigest, g.DecisionId,
            g.ApprovedBy, g.ApprovedAt, g.ExpiresAt, V.S(g.GlobalEpoch), V.S(g.ProjectEpoch), status, reasons,
            doc.OperationPlans.Select(p => p.Operation).Distinct().Order(StringComparer.Ordinal).ToList(),
            doc.OperationPlans.Select(p => new OperationPlanDto(p.Operation, p.BindingKey, p.TargetRef, p.GateCodes)).ToList(),
            doc.Scope.Select(x => new ScopeEntryDto(x.BindingKey, x.Path, x.ChangeKind, x.ExpectedBlob, x.ExpectedMode, x.AllowedMode)).ToList(),
            doc.Gates.Select(x => new GateDto(x.Code, x.Operation, x.Kind, x.Description,
                x.Kind == nameof(GateKind.IndependentEvidence) ? "Unverified (unavailable in Phase 2)" : "Evaluated at preview")).ToList(),
            revocation is null ? null : new RevocationDto(revocation.Kind.ToString(), revocation.RevokedBy, revocation.RevokedAt, revocation.Reason, revocation.OperationId),
            false, nameof(ProviderMode.Synthetic));
    }

    /// <summary>Derived grant status: Revoked, Invalidated (recorded or standing drift), Expired or Active. Never stored.</summary>
    public static async Task<(string Status, IReadOnlyList<string> Reasons)> StatusAsync(IGovernanceSession s, ExecutionGrant g, ApprovalProposal proposal, TimeSpan threshold)
    {
        var revocation = await s.FirstAsync(s.Query<GrantRevocation>().Where(x => x.GrantId == g.Id));
        if (revocation is not null)
        {
            return revocation.Kind == RevocationKind.OwnerRevoked ? ("Revoked", [DecisionCodes.GrantRevoked]) : ("Invalidated", ["MATERIAL_DRIFT"]);
        }

        if (s.Now >= g.ExpiresAt)
        {
            return ("Expired", [DecisionCodes.GrantExpired]);
        }

        var doc = ProposalDocuments.Parse(proposal.CanonicalDocument);
        if (!await GovernancePolicyEvaluator.VerifyIntegrityAsync(s, g, proposal, doc))
        {
            return ("Invalidated", [DecisionCodes.GrantDigestMismatch]);
        }

        var standing = await GovernancePolicyEvaluator.CheckStandingAsync(s, doc, g.GlobalEpoch, g.ProjectEpoch, threshold);
        var ordered = standing.Ordered;
        return ordered.Any(r => !DecisionCodes.IsBlocking(r) && r != DecisionCodes.EmergencyStop) ? ("Invalidated", ordered) : ("Active", ordered);
    }

    public static async Task<Dictionary<Guid, (string Status, IReadOnlyList<string> Reasons)>> GrantStatusesAsync(IGovernanceSession s, Guid projectId, TimeSpan threshold)
    {
        var grants = await s.ListAsync(s.Query<ExecutionGrant>().Where(g => g.ProjectId == projectId));
        var result = new Dictionary<Guid, (string, IReadOnlyList<string>)>();
        foreach (var g in grants)
        {
            var proposal = await s.FirstAsync(s.Query<ApprovalProposal>().Where(p => p.Id == g.ProposalId));
            result[g.Id] = await StatusAsync(s, g, proposal!, threshold);
        }

        return result;
    }

    /// <summary>Immediate, idempotent, append-only revocation with current Owner MFA. Never blocked by an emergency stop.</summary>
    public Task<GovResult<GrantDetail>> RevokeAsync(GovCaller c, Guid projectId, Guid grantId, Mutation mutation, RevokeRequest r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.grant.revoke";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<GrantDetail>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                await s.LockGrantAsync(grantId);
                var grant = await s.FirstAsync(s.Query<ExecutionGrant>().Where(g => g.Id == grantId && g.ProjectId == projectId));
                if (grant is null)
                {
                    return GovResult<GrantDetail>.Fail(404, "not_found", "Not found.");
                }

                var reason = GovText.Required("reason", r.Reason, 1000);
                if (!await s.AnyAsync(s.Query<GrantRevocation>().Where(x => x.GrantId == grantId)))
                {
                    s.Add(GrantRevocation.Create(projectId, grantId, RevocationKind.OwnerRevoked, c.UserId, s.Now, reason, op));
                    s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"grant {grant.GrantDigest[..12]} revoked", s.Now, op));
                    await CancelGrantExecutionsAsync(s, c, grantId, $"Grant {grant.GrantDigest[..12]} revoked", op);
                    await s.FlushAsync();
                }

                return GovResult<GrantDetail>.Ok(await GrantDetailAsync(s, grant));
            }, async (id, status) => GovKernel.Replayed(await GrantById(s, projectId, id), status), g => g.Id);
        }, ct);

    /// <summary>
    /// Fresh preview on every call (no idempotent replay, no cache). Persists the evaluation audit and, when trusted
    /// local state proves material drift, one irreversible MaterialDrift record. Returns 200 even when Denied/Blocked.
    /// </summary>
    public Task<GovResult<EvaluationDto>> EvaluateAsync(GovCaller c, Guid projectId, Guid grantId, EvaluateRequest r, CancellationToken ct) =>
        store.PreviewAsync(async s =>
        {
            const string evt = "governance.grant.evaluate";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<EvaluationDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            // Request shape and grant existence are checked before the quota: such requests are never admitted or counted
            // (documented); an unknown grant is audited as a denial so probing leaves a record.
            if (!Enum.IsDefined(r.Operation))
            {
                return GovResult<EvaluationDto>.Fail(422, "validation_failed", "operation: Unknown operation.");
            }

            var grant = await s.FirstAsync(s.Query<ExecutionGrant>().Where(g => g.Id == grantId && g.ProjectId == projectId));
            if (grant is null)
            {
                return GovKernel.Fail<EvaluationDto>(s, c, 404, "not_found", "Not found.", EvaluateNotFoundEvent, projectId);
            }

            // Preview quota (R01-F04): serialize on a per-user advisory lock keyed by the immutable authenticated user id (own
            // namespace, never shared with project/control/grant locks), sample the clock after waiting, then count admitted
            // evaluations of this user across all projects and sessions in the rolling minute. Quota rejections are audited
            // under a separate event type and never extend the window. The lock is released when this transaction ends.
            await s.LockPreviewQuotaAsync(c.UserId);
            await s.CheckpointAsync("evaluate.after-quota-lock");
            s.ResampleNow();
            var actor = c.Actor.Name;
            var since = s.Now.AddMinutes(-1);
            if (await s.CountAsync(s.Query<AuditEvent>().Where(a => a.Actor == actor && a.EventType == evt && a.CreatedAt > since
                    && a.Detail != null && a.Detail.StartsWith(AdmittedMarker))) >= PreviewsPerMinute)
            {
                return GovKernel.Fail<EvaluationDto>(s, c, 429, "rate_limited", $"At most {PreviewsPerMinute} previews per minute.", QuotaRejectedEvent, projectId);
            }

            var (decision, st, assurance) = await EvaluateGrantAsync(s, c, projectId, grant, r);
            var evaluationId = Guid.CreateVersion7();
            var reasons = st.Ordered;
            s.Add(GovKernel.Audit(c, evt, decision == "PreviewAllowed" ? AuditOutcome.Succeeded : AuditOutcome.Denied, projectId,
                $"{AdmittedMarker}grant {grant.GrantDigest[..12]} {r.Operation} {decision} {string.Join(',', reasons.Take(3))}", s.Now, evaluationId));
            await s.CheckpointAsync("evaluate.before-commit");
            return GovResult<EvaluationDto>.Ok(new EvaluationDto(evaluationId, grantId, grant.ProposalDigest, decision, reasons, st.Diagnostics.Take(50).ToList(),
                s.Now, nameof(ProviderMode.Synthetic), assurance, ExecutionAllowed: false));
        }, ct);

    /// <summary>
    /// The full policy evaluation of one exact request under one grant (shared by previews and P03 admission). Records
    /// observed material drift once. The caller decides what the decision means: previews never authorize anything.
    /// </summary>
    private async Task<(string Decision, Standing Findings, string Assurance)> EvaluateGrantAsync(IGovernanceSession s, GovCaller c, Guid projectId,
        ExecutionGrant grant, EvaluateRequest r)
    {
        var grantId = grant.Id;
        var proposal = (await s.FirstAsync(s.Query<ApprovalProposal>().Where(p => p.Id == grant.ProposalId)))!;
        var doc = ProposalDocuments.Parse(proposal.CanonicalDocument);
        var st = new Standing();
        var revocation = await s.FirstAsync(s.Query<GrantRevocation>().Where(x => x.GrantId == grantId));
        if (revocation?.Kind == RevocationKind.OwnerRevoked)
        {
            st.Add(DecisionCodes.GrantRevoked, "OWNER_REVOKED");
        }
        else if (revocation?.Kind == RevocationKind.MaterialDrift)
        {
            st.Add(DecisionCodes.BaselineDrift, "MATERIAL_DRIFT_RECORDED");
        }

        if (s.Now >= grant.ExpiresAt)
        {
            st.Add(DecisionCodes.GrantExpired, "EXPIRED");
        }

        if (!await GovernancePolicyEvaluator.VerifyIntegrityAsync(s, grant, proposal, doc))
        {
            st.Add(DecisionCodes.GrantDigestMismatch, "PROJECTION_OR_DIGEST_MISMATCH");
        }
        else
        {
            var standing = await GovernancePolicyEvaluator.CheckStandingAsync(s, doc, grant.GlobalEpoch, grant.ProjectEpoch, staleThreshold.Value);
            foreach (var d in standing.Diagnostics)
            {
                st.Add(standing.Reasons.First(code => DiagnosticBelongs(code, d.Code)), d.Code, d.BindingKey, d.Path);
            }

            foreach (var code in standing.Reasons.Where(x => !st.Reasons.Contains(x)))
            {
                st.Reasons.Add(code);
            }

            if (standing.MaterialDrift is { } drift && revocation is null)
            {
                s.Add(GrantRevocation.Create(projectId, grantId, RevocationKind.MaterialDrift, null, s.Now, "Material drift observed: " + drift, Guid.CreateVersion7()));
                s.Add(AuditEvent.Record("system:governance", "governance.grant.material_drift", AuditOutcome.Failed, c.Actor.CorrelationId, s.Now,
                    projectId: projectId, detail: $"grant {grant.GrantDigest[..12]} invalidated: {drift}"));
            }
        }

        var (_, assurance) = await GovernancePolicyEvaluator.CheckRequestAsync(s, doc, r, st);
        return (GovernancePolicyEvaluator.Decide(st), st, assurance);
    }

    private static bool DiagnosticBelongs(string reason, string diagnostic) => (reason, diagnostic) switch
    {
        (DecisionCodes.EmergencyStop, "GLOBAL_STOP" or "PROJECT_STOP" or "GLOBAL_CONTROL_MISSING") => true,
        (DecisionCodes.ControlEpochDrift, "GLOBAL_EPOCH_CHANGED" or "PROJECT_EPOCH_CHANGED") => true,
        (DecisionCodes.ProjectInactive, "PROJECT_NOT_ACTIVE" or "PROJECT_CHANGED" or "MILESTONE_INACTIVE") => true,
        (DecisionCodes.TaskOrRequirementDrift, "TASK_CHANGED" or "REQUIREMENT_REVISED" or "DEPENDENCIES_CHANGED" or "BINDING_CHANGED") => true,
        (DecisionCodes.PolicyDrift, "POLICY_ASSIGNMENT_CHANGED") => true,
        (DecisionCodes.RepositoryAccessLost, "ASSOCIATION_REMOVED" or "REASSOCIATED" or "ACCOUNT_OR_IDENTITY_CHANGED" or "ACCESS_UNAVAILABLE" or "DEFAULT_BRANCH_CHANGED") => true,
        (DecisionCodes.BaselineUnverified, "BASELINE_NOT_FRESH") => true,
        (DecisionCodes.BaselineDrift, "BASELINE_CHANGED") => true,
        _ => false,
    };

    // ================================================================== policies

    public Task<GovResult<Page<PolicyRevisionDto>>> ListPoliciesAsync(GovCaller c, Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<Page<PolicyRevisionDto>>(s, c, level, GovNeed.Detail, "governance.policy.list", projectId) is { } denied)
            {
                return denied;
            }

            var take = GovKernel.Limit(limit);
            var q = s.Query<GovernancePolicy>().Where(p => p.ProjectId == projectId);
            if (GovKernel.ReadCursor(cursor, "policies", projectId, string.Empty) is { } after)
            {
                q = q.Where(p => p.Id.CompareTo(after) > 0);
            }

            var rows = await s.ListAsync(q.OrderBy(p => p.Id).Take(take + 1));
            return GovResult<Page<PolicyRevisionDto>>.Ok(GovKernel.ToPage(rows, take, p => p.Id, ToDto, "policies", projectId, string.Empty));
        }, ct);

    public Task<GovResult<PolicyRevisionDto>> CreatePolicyAsync(GovCaller c, Guid projectId, Mutation mutation, PolicyRequest r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.policy.create";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<PolicyRevisionDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                await s.LockProjectAsync(projectId);
                var code = GovText.Code("code", r.Code);
                var latest = await s.FirstAsync(s.Query<GovernancePolicy>().Where(p => p.ProjectId == projectId && p.Code == code).OrderByDescending(p => p.Revision));
                if ((latest?.Revision ?? 0) != r.ExpectedLatestRevision)
                {
                    return GovKernel.Fail<PolicyRevisionDto>(s, c, 409, "stale_revision", "The policy has a different latest revision; reload.", evt, projectId);
                }

                var profile = r.Profile ?? throw new DomainValidationException("profile", "Required.");
                var policy = GovernancePolicy.Create(projectId, code, r.ExpectedLatestRevision + 1,
                    new PolicyProfile(profile.AllowedOperations, profile.AllowedRefPrefixes, profile.ProtectedPaths, profile.MaxGrantHours, profile.MaxScopeEntries, profile.RequireIndependentReview),
                    c.UserId, s.Now);
                s.Add(policy);
                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"policy {code} r{policy.Revision} {policy.ProfileDigest[..12]}", s.Now, op));
                return GovResult<PolicyRevisionDto>.Created(ToDto(policy), $"/api/v1/projects/{projectId}/policies");
            }, async (id, status) =>
            {
                var p = await s.FirstAsync(s.Query<GovernancePolicy>().Where(x => x.Id == id && x.ProjectId == projectId));
                return p is null ? GovResult<PolicyRevisionDto>.Fail(404, "not_found", "Not found.") : GovKernel.Replayed(GovResult<PolicyRevisionDto>.Ok(ToDto(p)), status);
            }, p => p.Id);
        }, ct);

    private static PolicyRevisionDto ToDto(GovernancePolicy p)
    {
        var profile = p.ParsedProfile;
        return new PolicyRevisionDto(p.Id, p.Code, p.Revision, new PolicyProfileInput(profile.AllowedOperations, profile.AllowedRefPrefixes, profile.ProtectedPaths,
            profile.MaxGrantHours, profile.MaxScopeEntries, profile.RequireIndependentReview), p.ProfileDigest, p.CreatedBy, p.CreatedAt);
    }

    public Task<GovResult<Page<PolicyAssignmentDto>>> ListAssignmentsAsync(GovCaller c, Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<Page<PolicyAssignmentDto>>(s, c, level, GovNeed.Detail, "governance.policy.assignments", projectId) is { } denied)
            {
                return denied;
            }

            var take = GovKernel.Limit(limit);
            var q = s.Query<PolicyAssignment>().Where(a => a.ProjectId == projectId);
            if (GovKernel.ReadCursor(cursor, "policy-assignments", projectId, string.Empty) is { } after)
            {
                q = q.Where(a => a.Id.CompareTo(after) > 0);
            }

            var rows = await s.ListAsync(q.OrderBy(a => a.Id).Take(take + 1));
            var all = await s.ListAsync(s.Query<PolicyAssignment>().Where(a => a.ProjectId == projectId));
            var active = all.GroupBy(a => a.ScopeKey).Select(g => g.OrderByDescending(a => a.Sequence).First().Id).ToHashSet();
            var policyIds = rows.Select(a => a.PolicyId).Distinct().ToList();
            var policies = (await s.ListAsync(s.Query<GovernancePolicy>().Where(p => policyIds.Contains(p.Id)))).ToDictionary(p => p.Id);
            return GovResult<Page<PolicyAssignmentDto>>.Ok(GovKernel.ToPage(rows, take, a => a.Id,
                a => new PolicyAssignmentDto(a.Id, a.ScopeKey, a.RepositoryId, V.S(a.Sequence), a.PolicyId, policies[a.PolicyId].Code, policies[a.PolicyId].Revision,
                    active.Contains(a.Id), a.AssignedBy, a.AssignedAt), "policy-assignments", projectId, string.Empty));
        }, ct);

    public Task<GovResult<PolicyAssignmentDto>> AssignPolicyAsync(GovCaller c, Guid projectId, Mutation mutation, PolicyAssignmentRequest r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.policy.assign";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<PolicyAssignmentDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                await s.LockProjectAsync(projectId);
                var policy = await s.FirstAsync(s.Query<GovernancePolicy>().Where(p => p.Id == r.PolicyId && p.ProjectId == projectId));
                if (policy is null)
                {
                    return GovResult<PolicyAssignmentDto>.Fail(422, "validation_failed", "policyId: Unknown policy in this project.");
                }

                if (r.RepositoryId is { } repoId && !await s.AnyAsync(s.Query<ProjectRepository>().Where(x => x.ProjectId == projectId && x.RepositoryId == repoId)))
                {
                    return GovResult<PolicyAssignmentDto>.Fail(422, "validation_failed", "repositoryId: Not associated with this project.");
                }

                var scopeKey = r.RepositoryId is { } rid ? PolicyAssignment.RepositoryScope(rid) : PolicyAssignment.ProjectScope;
                var current = await s.FirstAsync(s.Query<PolicyAssignment>().Where(a => a.ProjectId == projectId && a.ScopeKey == scopeKey).OrderByDescending(a => a.Sequence));
                if ((current?.Sequence ?? 0) != r.ExpectedSequence)
                {
                    return GovKernel.Fail<PolicyAssignmentDto>(s, c, 409, "stale_sequence", "The assignment changed; reload.", evt, projectId);
                }

                var assignment = PolicyAssignment.Create(projectId, r.RepositoryId, r.ExpectedSequence + 1, policy.Id, c.UserId, s.Now);
                s.Add(assignment);
                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"{scopeKey} seq {assignment.Sequence} policy {policy.Code} r{policy.Revision}", s.Now, op));
                return GovResult<PolicyAssignmentDto>.Created(new PolicyAssignmentDto(assignment.Id, assignment.ScopeKey, assignment.RepositoryId, V.S(assignment.Sequence),
                    policy.Id, policy.Code, policy.Revision, true, assignment.AssignedBy, assignment.AssignedAt), $"/api/v1/projects/{projectId}/policy-assignments");
            }, async (id, status) =>
            {
                var a = await s.FirstAsync(s.Query<PolicyAssignment>().Where(x => x.Id == id && x.ProjectId == projectId));
                if (a is null)
                {
                    return GovResult<PolicyAssignmentDto>.Fail(404, "not_found", "Not found.");
                }

                var p = (await s.FirstAsync(s.Query<GovernancePolicy>().Where(x => x.Id == a.PolicyId)))!;
                var latest = await s.FirstAsync(s.Query<PolicyAssignment>().Where(x => x.ProjectId == projectId && x.ScopeKey == a.ScopeKey).OrderByDescending(x => x.Sequence));
                return GovKernel.Replayed(GovResult<PolicyAssignmentDto>.Ok(new PolicyAssignmentDto(a.Id, a.ScopeKey, a.RepositoryId, V.S(a.Sequence), p.Id, p.Code, p.Revision,
                    latest?.Id == a.Id, a.AssignedBy, a.AssignedAt)), status);
            }, a => a.Id);
        }, ct);

    // ================================================================== emergency stop

    public Task<GovResult<ControlDto>> GetControlAsync(GovCaller c, Guid? projectId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var evt = "governance.control.read";
            if (projectId is { } pid)
            {
                var (level, _) = await GovKernel.AccessAsync(s, c, pid);
                if (GovKernel.Require<ControlDto>(s, c, level, GovNeed.Detail, evt, pid) is { } denied)
                {
                    return denied;
                }
            }
            else if (!AccessEvaluator.IsOwnerOperationAllowed(c.Actor) || c.IsSyncService)
            {
                return GovKernel.Fail<ControlDto>(s, c, 403, c.Actor.IsOwner ? "mfa_required" : "forbidden", "Owner with MFA only.", evt, null);
            }

            return await ControlResult(s, projectId);
        }, ct);

    private static async Task<GovResult<ControlDto>> ControlResult(IGovernanceSession s, Guid? projectId)
    {
        var global = await s.FirstAsync(s.Query<GovernanceControl>().Where(x => x.ScopeKey == GovernanceControl.GlobalKey));
        if (global is null)
        {
            return GovResult<ControlDto>.Fail(503, "governance_unavailable", "Governance control state is unavailable; failing closed.");
        }

        if (projectId is not { } pid)
        {
            return GovResult<ControlDto>.Ok(ToDto(global, global.IsStopped), global.Version);
        }

        var key = GovernanceControl.ProjectKey(pid);
        var row = await s.FirstAsync(s.Query<GovernanceControl>().Where(x => x.ScopeKey == key));
        return row is null
            ? GovResult<ControlDto>.Ok(new ControlDto(key, false, "1", "1", "initial", null, global.IsStopped), 1)
            : GovResult<ControlDto>.Ok(ToDto(row, global.IsStopped), row.Version);
    }

    private static ControlDto ToDto(GovernanceControl x, bool globalStopped) =>
        new(x.ScopeKey, x.IsStopped, V.S(x.Epoch), V.S(x.Version), x.Reason, x.ChangedAt, globalStopped);

    /// <summary>STOP: current Owner MFA (no recent-session requirement) so it can never be delayed. RESUME: recent session.</summary>
    public Task<GovResult<ControlDto>> SetControlAsync(GovCaller c, Guid? projectId, Mutation mutation, bool stop, string reason, bool acknowledged, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            var evt = "governance.control." + (stop ? "stop" : "resume");
            if (projectId is { } pid)
            {
                var (level, _) = await GovKernel.AccessAsync(s, c, pid);
                if (GovKernel.Require<ControlDto>(s, c, level, GovNeed.Owner, evt, pid) is { } denied)
                {
                    return denied;
                }
            }
            else if (!AccessEvaluator.IsOwnerOperationAllowed(c.Actor) || c.IsSyncService)
            {
                return GovKernel.Fail<ControlDto>(s, c, 403, c.Actor.IsOwner ? "mfa_required" : "forbidden", "Owner with MFA only.", evt, null);
            }

            if (!stop && !GovernanceAccess.IsRecentSession(c, s.Now))
            {
                return GovKernel.Fail<ControlDto>(s, c, 403, "reauthentication_required", "Sign in again (with MFA) within the last 10 minutes to resume.", evt, projectId);
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                if (!stop && !acknowledged)
                {
                    return GovResult<ControlDto>.Fail(422, "validation_failed", "acknowledged: Explicit acknowledgement is required to resume.");
                }

                var clean = GovText.Required("reason", reason, 1000);
                var global = await s.LockControlAsync(GovernanceControl.GlobalKey);
                if (global is null)
                {
                    return GovResult<ControlDto>.Fail(503, "governance_unavailable", "Governance control state is unavailable; failing closed.");
                }

                GovernanceControl target;
                if (projectId is { } p)
                {
                    await s.LockProjectAsync(p);
                    var row = await s.LockControlAsync(GovernanceControl.ProjectKey(p));
                    if (row is null)
                    {
                        row = GovernanceControl.NewProject(p, s.Now);
                        s.Add(row);
                    }

                    target = row;
                }
                else
                {
                    target = global;
                }

                if (GovKernel.CheckIfMatch<ControlDto>(s, c, mutation, target.Version, evt, projectId ?? Guid.Empty) is { } pre)
                {
                    return pre;
                }

                if (stop && target.IsStopped)
                {
                    return GovResult<ControlDto>.Ok(ToDto(target, global.IsStopped), target.Version);   // already stopped: idempotent
                }

                if (!stop && !target.IsStopped)
                {
                    return GovKernel.Fail<ControlDto>(s, c, 409, "not_stopped", "Governance is not stopped.", evt, projectId);
                }

                target.Set(stop, clean, c.UserId, s.Now);
                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"{target.ScopeKey} stopped={target.IsStopped} epoch {target.Epoch}", s.Now, op));
                if (stop)
                {
                    await CancelActiveExecutionsAsync(s, c, projectId, $"Emergency stop ({target.ScopeKey}, epoch {target.Epoch})", op);
                }
                return GovResult<ControlDto>.Ok(ToDto(target, projectId is null ? target.IsStopped : global.IsStopped), target.Version);
            }, async (_, status) => GovKernel.Replayed(await ControlResult(s, projectId), status), _ => null);
        }, ct);

    public static string Describe(IEnumerable<string> reasons)
    {
        var sb = new StringBuilder();
        foreach (var r in reasons)
        {
            sb.Append(r).Append(' ');
        }

        return sb.ToString().Trim();
    }
}
