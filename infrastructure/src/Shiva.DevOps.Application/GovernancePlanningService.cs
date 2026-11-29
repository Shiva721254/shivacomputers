using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

/// <summary>Shared governance mechanics: access, denial audit, If-Match, idempotency, quotas and typed cursors.</summary>
public static class GovKernel
{
    public const int MutationsPerHour = 100;
    private static readonly HashSet<string> QuotaExemptSuffixes = new(StringComparer.Ordinal) { "/stop", "/revoke" };

    public static async Task<(GovAccess Level, Project? Project)> AccessAsync(IGovernanceSession s, GovCaller c, Guid projectId)
    {
        var project = await s.FirstAsync(s.Query<Project>().Where(p => p.Id == projectId));
        ProjectRole? role = null;
        if (project is not null && c.Actor.UserId is { } userId)
        {
            var membership = await s.FirstAsync(s.Query<ProjectMembership>().Where(m => m.ProjectId == projectId && m.UserId == userId));
            role = membership?.Role;
        }

        return (GovernanceAccess.Resolve(c, project is not null, role), project);
    }

    public static AuditEvent Audit(GovCaller c, string eventType, AuditOutcome outcome, Guid? projectId, string? detail, DateTimeOffset now, Guid? operationId = null) =>
        AuditEvent.Record(c.Actor.Name, eventType, outcome, c.Actor.CorrelationId, now, projectId: projectId, detail: detail, operationId: operationId);

    /// <summary>A refusal with a durable denial/conflict audit record (written after rollback in a clean transaction).</summary>
    public static GovResult<T> Fail<T>(IGovernanceSession s, GovCaller c, int status, string code, string detail, string eventType, Guid? projectId) =>
        GovResult<T>.Fail(status, code, detail, status == 422 ? null
            : Audit(c, eventType, status is 409 or 412 ? AuditOutcome.Failed : AuditOutcome.Denied, projectId, $"{status} {code}", s.Now));

    public static GovResult<T>? Require<T>(IGovernanceSession s, GovCaller c, GovAccess level, GovNeed need, string eventType, Guid projectId)
    {
        if (GovernanceAccess.Check(level, need) is not { } denied)
        {
            return null;
        }

        var detail = denied.Code switch
        {
            "not_found" => "Not found.",
            "mfa_required" => "Complete multi-factor authentication for this session.",
            _ => "Your role does not allow this operation.",
        };
        return Fail<T>(s, c, denied.Status, denied.Code, detail, eventType, denied.Status == 404 ? null : projectId);
    }

    /// <summary>Strict If-Match: missing 428, malformed 422, stale 412 (with conflict audit).</summary>
    public static GovResult<T>? CheckIfMatch<T>(IGovernanceSession s, GovCaller c, Mutation m, long current, string eventType, Guid projectId)
    {
        if (!m.HasIfMatch)
        {
            return GovResult<T>.Fail(428, "precondition_required", "Send If-Match with the current version.",
                Audit(c, eventType, AuditOutcome.Denied, projectId, "428 precondition_required", s.Now));
        }

        if (m.IfMatchVersion is not { } expected)
        {
            return GovResult<T>.Fail(422, "validation_failed", "If-Match must be a quoted positive version.");
        }

        return expected == current ? null : Fail<T>(s, c, 412, "stale_version", "The resource changed; reload and review.", eventType, projectId);
    }

    public static bool IsValidKey(string key) =>
        Guid.TryParseExact(key, "D", out _) || (key.Length is >= 16 and <= 64 && key.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '-'));

    /// <summary>
    /// Idempotent mutation. The key is scoped to actor + canonical route; the same typed request replays the original
    /// resource identity (re-read under current authorization); a different request with the same key is 409.
    /// Quotas count persisted rows inside the transaction. Stop and revoke are exempt from the ordinary quota.
    /// </summary>
    public static async Task<GovResult<T>> MutateAsync<T>(IGovernanceSession s, GovCaller c, Mutation m, Guid? projectId, string eventType,
        Func<Guid, Task<GovResult<T>>> perform, Func<Guid?, int, Task<GovResult<T>>> replay, Func<T, Guid?> resourceId)
    {
        if (string.IsNullOrEmpty(m.IdempotencyKey))
        {
            return GovResult<T>.Fail(428, "idempotency_key_required", "Send an Idempotency-Key header.",
                Audit(c, eventType, AuditOutcome.Denied, projectId, "428 idempotency_key_required", s.Now));
        }

        if (!IsValidKey(m.IdempotencyKey))
        {
            return GovResult<T>.Fail(422, "validation_failed", "Idempotency-Key must be a UUID or 16–64 letters, digits or hyphens.");
        }

        var actor = c.UserId;
        var existing = await s.FirstAsync(s.Query<GovernanceIdempotency>()
            .Where(x => x.ActorId == actor && x.RouteKey == m.RouteKey && x.IdempotencyKey == m.IdempotencyKey));
        if (existing is not null)
        {
            if (!string.Equals(existing.RequestDigest, m.RequestDigest, StringComparison.Ordinal))
            {
                return GovResult<T>.Fail(409, "idempotency_conflict", "This Idempotency-Key was used for a different request.",
                    Audit(c, eventType, AuditOutcome.Failed, projectId, "409 idempotency_conflict", s.Now));
            }

            return await replay(existing.ResourceId, existing.ResponseStatus);
        }

        var exempt = QuotaExemptSuffixes.Any(x => m.RouteKey.EndsWith(x, StringComparison.Ordinal));
        if (!exempt)
        {
            var since = s.Now.AddHours(-1);
            var recent = await s.CountAsync(s.Query<GovernanceIdempotency>().Where(x => x.ActorId == actor && x.CreatedAt >= since));
            if (recent >= MutationsPerHour)
            {
                return GovResult<T>.Fail(429, "rate_limited", $"At most {MutationsPerHour} governance changes per hour.",
                    Audit(c, eventType, AuditOutcome.Denied, projectId, "429 rate_limited", s.Now));
            }
        }

        var operationId = Guid.CreateVersion7();
        var result = await perform(operationId);
        if (result.IsSuccess)
        {
            s.Add(GovernanceIdempotency.Create(actor, projectId, m.RouteKey, m.IdempotencyKey, m.RequestDigest, result.Status,
                result.Value is { } v ? resourceId(v) : null, operationId, s.Now));
        }

        return result;
    }

    public static GovResult<T> Replayed<T>(GovResult<T> current, int originalStatus) =>
        current.IsSuccess ? current with { Status = originalStatus == 201 ? 201 : current.Status } : current;

    // ------------------------------------------------------------------ cursors

    private sealed record CursorBody(int V, string R, Guid P, string F, Guid A, string C);

    /// <summary>Opaque typed cursor bound to route, project and filter. It is a position, never an authority.</summary>
    public static string MakeCursor(string route, Guid projectId, string filter, Guid lastId)
    {
        var body = new CursorBody(1, route, projectId, filter, lastId, Check(route, projectId, filter, lastId));
        return Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(body)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static Guid? ReadCursor(string? cursor, string route, Guid projectId, string filter)
    {
        if (string.IsNullOrEmpty(cursor))
        {
            return null;
        }

        try
        {
            var padded = cursor.Replace('-', '+').Replace('_', '/');
            padded += new string('=', (4 - (padded.Length % 4)) % 4);
            var body = JsonSerializer.Deserialize<CursorBody>(Convert.FromBase64String(padded));
            if (body is null || body.V != 1 || body.R != route || body.P != projectId || body.F != filter || body.C != Check(body.R, body.P, body.F, body.A))
            {
                throw new DomainValidationException("cursor", "Invalid cursor for this list.");
            }

            return body.A;
        }
        catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException)
        {
            throw new DomainValidationException("cursor", "Invalid cursor for this list.");
        }
    }

    private static string Check(string route, Guid projectId, string filter, Guid lastId) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{route}|{projectId:D}|{filter}|{lastId:D}")))[..24];

    public static int Limit(int? limit) => Math.Clamp(limit ?? 50, 1, PageRequest.MaxLimit);

    public static Page<TOut> ToPage<TIn, TOut>(IReadOnlyList<TIn> rows, int limit, Func<TIn, Guid> id, Func<TIn, TOut> map, string route, Guid projectId, string filter) =>
        new(rows.Take(limit).Select(map).ToList(), rows.Count > limit ? MakeCursor(route, projectId, filter, id(rows[limit - 1])) : null);
}

/// <summary>Milestones, requirement revisions, tasks, dependencies, bindings and progress (P02-F01–F08, F23).</summary>
public sealed class GovernancePlanningService(IGovernanceStore store, StaleThreshold staleThreshold)
{
    // ------------------------------------------------------------------ milestones

    public Task<GovResult<Page<MilestoneSummary>>> ListMilestonesAsync(GovCaller c, Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<Page<MilestoneSummary>>(s, c, level, GovNeed.Read, "governance.milestone.list", projectId) is { } denied)
            {
                return denied;
            }

            var take = GovKernel.Limit(limit);
            var q = s.Query<Milestone>().Where(m => m.ProjectId == projectId);
            if (GovKernel.ReadCursor(cursor, "milestones", projectId, string.Empty) is { } after)
            {
                q = q.Where(m => m.Id.CompareTo(after) > 0);
            }

            var rows = await s.ListAsync(q.OrderBy(m => m.Id).Take(take + 1));
            return GovResult<Page<MilestoneSummary>>.Ok(GovKernel.ToPage(rows, take, m => m.Id,
                m => new MilestoneSummary(m.Id, m.Code, m.Title, m.State.ToString(), V.S(m.Version), m.UpdatedAt), "milestones", projectId, string.Empty));
        }, ct);

    public Task<GovResult<MilestoneDto>> GetMilestoneAsync(GovCaller c, Guid projectId, Guid milestoneId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<MilestoneDto>(s, c, level, GovNeed.Read, "governance.milestone.read", projectId) is { } denied)
            {
                return denied;
            }

            var m = await s.FirstAsync(s.Query<Milestone>().Where(x => x.Id == milestoneId && x.ProjectId == projectId));
            return m is null ? GovResult<MilestoneDto>.Fail(404, "not_found", "Not found.") : GovResult<MilestoneDto>.Ok(ToDto(m), m.Version);
        }, ct);

    public Task<GovResult<MilestoneDto>> CreateMilestoneAsync(GovCaller c, Guid projectId, Mutation mutation, CreateMilestoneRequest r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.milestone.create";
            var (level, project) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<MilestoneDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                var milestone = Milestone.Create(projectId, r.Code, r.Title, r.Description, s.Now);
                if (await s.AnyAsync(s.Query<Milestone>().Where(m => m.ProjectId == projectId && m.Code == milestone.Code)))
                {
                    return GovKernel.Fail<MilestoneDto>(s, c, 409, "duplicate_code", "A milestone with this code exists.", evt, projectId);
                }

                s.Add(milestone);
                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"milestone {milestone.Code}", s.Now, op));
                return GovResult<MilestoneDto>.Created(ToDto(milestone), $"/api/v1/projects/{projectId}/milestones/{milestone.Id}", milestone.Version);
            }, async (id, status) => GovKernel.Replayed(await ReloadMilestone(s, projectId, id), status), m => m.Id);
        }, ct);

    public Task<GovResult<MilestoneDto>> UpdateMilestoneAsync(GovCaller c, Guid projectId, Guid milestoneId, Mutation mutation, UpdateMilestoneRequest r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.milestone.update";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<MilestoneDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                await s.LockProjectAsync(projectId);
                var milestone = await s.FirstAsync(s.Tracked<Milestone>().Where(m => m.Id == milestoneId && m.ProjectId == projectId));
                if (milestone is null)
                {
                    return GovResult<MilestoneDto>.Fail(404, "not_found", "Not found.");
                }

                if (GovKernel.CheckIfMatch<MilestoneDto>(s, c, mutation, milestone.Version, evt, projectId) is { } pre)
                {
                    return pre;
                }

                var tasks = await s.ListAsync(s.Query<DevelopmentTask>().Where(t => t.MilestoneId == milestoneId));
                milestone.Update(r.Title, r.Description, r.State, tasks, s.Now);
                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"milestone {milestone.Code} -> {milestone.State} v{milestone.Version}", s.Now, op));
                return GovResult<MilestoneDto>.Ok(ToDto(milestone), milestone.Version);
            }, async (id, status) => GovKernel.Replayed(await ReloadMilestone(s, projectId, id), status), m => m.Id);
        }, ct);

    private static async Task<GovResult<MilestoneDto>> ReloadMilestone(IGovernanceSession s, Guid projectId, Guid? id)
    {
        var m = await s.FirstAsync(s.Query<Milestone>().Where(x => x.Id == id && x.ProjectId == projectId));
        return m is null ? GovResult<MilestoneDto>.Fail(404, "not_found", "Not found.") : GovResult<MilestoneDto>.Ok(ToDto(m), m.Version);
    }

    private static MilestoneDto ToDto(Milestone m) =>
        new(m.Id, m.ProjectId, m.Code, m.Title, m.Description, m.State.ToString(), V.S(m.Version), m.CreatedAt, m.UpdatedAt);

    // ------------------------------------------------------------------ requirements

    public Task<GovResult<Page<RequirementSummary>>> ListRequirementsAsync(GovCaller c, Guid projectId, Guid milestoneId, string? cursor, int? limit, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<Page<RequirementSummary>>(s, c, level, GovNeed.Read, "governance.requirement.list", projectId) is { } denied)
            {
                return denied;
            }

            if (!await s.AnyAsync(s.Query<Milestone>().Where(m => m.Id == milestoneId && m.ProjectId == projectId)))
            {
                return GovResult<Page<RequirementSummary>>.Fail(404, "not_found", "Not found.");
            }

            var take = GovKernel.Limit(limit);
            var filter = milestoneId.ToString("D");
            var q = s.Query<Requirement>().Where(x => x.ProjectId == projectId && x.MilestoneId == milestoneId);
            if (GovKernel.ReadCursor(cursor, "requirements", projectId, filter) is { } after)
            {
                q = q.Where(x => x.Id.CompareTo(after) > 0);
            }

            var rows = await s.ListAsync(q.OrderBy(x => x.Id).Take(take + 1));
            var ids = rows.Select(x => x.Id).ToList();
            var revisions = await s.ListAsync(s.Query<RequirementRevision>().Where(x => ids.Contains(x.RequirementId)));
            var latest = revisions.GroupBy(x => x.RequirementId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.Revision).First());
            return GovResult<Page<RequirementSummary>>.Ok(GovKernel.ToPage(rows, take, x => x.Id,
                x => new RequirementSummary(x.Id, x.Code, x.MilestoneId, latest[x.Id].Revision, latest[x.Id].Id, latest[x.Id].Title, x.CreatedAt),
                "requirements", projectId, filter));
        }, ct);

    public Task<GovResult<RequirementRevisionDto>> CreateRequirementAsync(GovCaller c, Guid projectId, Guid milestoneId, Mutation mutation, CreateRequirementRequest r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.requirement.create";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<RequirementRevisionDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                var milestone = await s.FirstAsync(s.Query<Milestone>().Where(m => m.Id == milestoneId && m.ProjectId == projectId));
                if (milestone is null)
                {
                    return GovResult<RequirementRevisionDto>.Fail(404, "not_found", "Not found.");
                }

                if (!milestone.AcceptsTasks)
                {
                    return GovKernel.Fail<RequirementRevisionDto>(s, c, 409, "milestone_terminal", "Closed or cancelled milestones cannot gain requirements.", evt, projectId);
                }

                var requirement = Requirement.Create(projectId, milestoneId, r.Code, s.Now);
                if (await s.AnyAsync(s.Query<Requirement>().Where(x => x.ProjectId == projectId && x.Code == requirement.Code)))
                {
                    return GovKernel.Fail<RequirementRevisionDto>(s, c, 409, "duplicate_code", "A requirement with this code exists.", evt, projectId);
                }

                var revision = RequirementRevision.Create(projectId, requirement.Id, 1, r.Title, r.Body, Criteria(r.AcceptanceCriteria), c.UserId, s.Now);
                s.Add(requirement);
                s.Add(revision);
                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"requirement {requirement.Code} r1 {revision.ContentDigest[..12]}", s.Now, op));
                return GovResult<RequirementRevisionDto>.Created(ToDto(revision, requirement.Code, true),
                    $"/api/v1/projects/{projectId}/requirements/{requirement.Id}/revisions/{revision.Id}");
            }, async (id, status) => GovKernel.Replayed(await ReloadRevisionByRequirement(s, projectId, id), status), x => x.RequirementId);
        }, ct);

    public Task<GovResult<RequirementRevisionDto>> CreateRevisionAsync(GovCaller c, Guid projectId, Guid requirementId, Mutation mutation, CreateRevisionRequest r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.requirement.revise";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<RequirementRevisionDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                await s.LockProjectAsync(projectId);
                var requirement = await s.FirstAsync(s.Query<Requirement>().Where(x => x.Id == requirementId && x.ProjectId == projectId));
                if (requirement is null)
                {
                    return GovResult<RequirementRevisionDto>.Fail(404, "not_found", "Not found.");
                }

                var latest = await s.FirstAsync(s.Query<RequirementRevision>().Where(x => x.RequirementId == requirementId).OrderByDescending(x => x.Revision));
                if (latest is null || latest.Revision != r.ExpectedLatestRevision)
                {
                    return GovKernel.Fail<RequirementRevisionDto>(s, c, 409, "stale_revision", "The requirement has a newer revision; reload and review.", evt, projectId);
                }

                var revision = RequirementRevision.Create(projectId, requirementId, latest.Revision + 1, r.Title, r.Body, Criteria(r.AcceptanceCriteria), c.UserId, s.Now);
                s.Add(revision);
                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"requirement {requirement.Code} r{revision.Revision} {revision.ContentDigest[..12]}", s.Now, op));
                return GovResult<RequirementRevisionDto>.Created(ToDto(revision, requirement.Code, true),
                    $"/api/v1/projects/{projectId}/requirements/{requirementId}/revisions/{revision.Id}");
            }, async (id, status) => GovKernel.Replayed(await ReloadRevision(s, projectId, id), status), x => x.Id);
        }, ct);

    public Task<GovResult<Page<RequirementRevisionDto>>> ListRevisionsAsync(GovCaller c, Guid projectId, Guid requirementId, string? cursor, int? limit, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<Page<RequirementRevisionDto>>(s, c, level, GovNeed.Read, "governance.requirement.read", projectId) is { } denied)
            {
                return denied;
            }

            var requirement = await s.FirstAsync(s.Query<Requirement>().Where(x => x.Id == requirementId && x.ProjectId == projectId));
            if (requirement is null)
            {
                return GovResult<Page<RequirementRevisionDto>>.Fail(404, "not_found", "Not found.");
            }

            var take = GovKernel.Limit(limit);
            var filter = requirementId.ToString("D");
            var q = s.Query<RequirementRevision>().Where(x => x.RequirementId == requirementId);
            if (GovKernel.ReadCursor(cursor, "revisions", projectId, filter) is { } after)
            {
                q = q.Where(x => x.Id.CompareTo(after) > 0);
            }

            var rows = await s.ListAsync(q.OrderBy(x => x.Id).Take(take + 1));
            var latest = await s.FirstAsync(s.Query<RequirementRevision>().Where(x => x.RequirementId == requirementId).OrderByDescending(x => x.Revision));
            return GovResult<Page<RequirementRevisionDto>>.Ok(GovKernel.ToPage(rows, take, x => x.Id, x => ToDto(x, requirement.Code, x.Id == latest?.Id),
                "revisions", projectId, filter));
        }, ct);

    public Task<GovResult<RequirementRevisionDto>> GetRevisionAsync(GovCaller c, Guid projectId, Guid requirementId, Guid revisionId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<RequirementRevisionDto>(s, c, level, GovNeed.Read, "governance.requirement.read", projectId) is { } denied)
            {
                return denied;
            }

            var result = await ReloadRevision(s, projectId, revisionId);
            return result.IsSuccess && result.Value!.RequirementId != requirementId ? GovResult<RequirementRevisionDto>.Fail(404, "not_found", "Not found.") : result;
        }, ct);

    private static async Task<GovResult<RequirementRevisionDto>> ReloadRevision(IGovernanceSession s, Guid projectId, Guid? revisionId)
    {
        var revision = await s.FirstAsync(s.Query<RequirementRevision>().Where(x => x.Id == revisionId && x.ProjectId == projectId));
        if (revision is null)
        {
            return GovResult<RequirementRevisionDto>.Fail(404, "not_found", "Not found.");
        }

        var requirement = await s.FirstAsync(s.Query<Requirement>().Where(x => x.Id == revision.RequirementId));
        var latest = await s.FirstAsync(s.Query<RequirementRevision>().Where(x => x.RequirementId == revision.RequirementId).OrderByDescending(x => x.Revision));
        return GovResult<RequirementRevisionDto>.Ok(ToDto(revision, requirement!.Code, latest?.Id == revision.Id));
    }

    private static async Task<GovResult<RequirementRevisionDto>> ReloadRevisionByRequirement(IGovernanceSession s, Guid projectId, Guid? requirementId)
    {
        var first = await s.FirstAsync(s.Query<RequirementRevision>().Where(x => x.RequirementId == requirementId && x.ProjectId == projectId && x.Revision == 1));
        return await ReloadRevision(s, projectId, first?.Id);
    }

    private static IReadOnlyList<AcceptanceCriterion> Criteria(IReadOnlyList<CriterionInput>? input) =>
        (input ?? []).Select(x => new AcceptanceCriterion(x.Code, x.Text)).ToList();

    public static RequirementRevisionDto ToDto(RequirementRevision r, string code, bool latest)
    {
        using var doc = JsonDocument.Parse(r.AcceptanceCriteria);
        var criteria = doc.RootElement.EnumerateArray()
            .Select(e => new CriterionDto(e.GetProperty("index").GetInt32(), e.GetProperty("code").GetString()!, e.GetProperty("text").GetString()!)).ToList();
        return new RequirementRevisionDto(r.Id, r.RequirementId, code, r.Revision, r.Title, r.Body, criteria, r.ContentDigest, r.AuthorId, r.CreatedAt, latest);
    }

    // ------------------------------------------------------------------ tasks

    public Task<GovResult<Page<TaskSummary>>> ListTasksAsync(GovCaller c, Guid projectId, Guid? milestoneId, string? state, string? cursor, int? limit, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<Page<TaskSummary>>(s, c, level, GovNeed.Read, "governance.task.list", projectId) is { } denied)
            {
                return denied;
            }

            DevelopmentTaskState? stateFilter = null;
            if (state is not null)
            {
                if (!Enum.TryParse<DevelopmentTaskState>(state, ignoreCase: false, out var parsed) || !Enum.IsDefined(parsed) || state.Any(char.IsDigit))
                {
                    throw new DomainValidationException("state", "Unknown task state.");
                }

                stateFilter = parsed;
            }

            var take = GovKernel.Limit(limit);
            var filter = $"{milestoneId:D}|{stateFilter}";
            var q = s.Query<DevelopmentTask>().Where(t => t.ProjectId == projectId);
            if (milestoneId is { } mid)
            {
                q = q.Where(t => t.MilestoneId == mid);
            }

            if (stateFilter is { } st)
            {
                q = q.Where(t => t.State == st);
            }

            if (GovKernel.ReadCursor(cursor, "tasks", projectId, filter) is { } after)
            {
                q = q.Where(t => t.Id.CompareTo(after) > 0);
            }

            var rows = await s.ListAsync(q.OrderBy(t => t.Id).Take(take + 1));
            return GovResult<Page<TaskSummary>>.Ok(GovKernel.ToPage(rows, take, t => t.Id,
                t => new TaskSummary(t.Id, t.Code, t.Title, t.MilestoneId, t.TaskType.ToString(), t.State.ToString(), V.S(t.Version), t.Blocker is not null, t.UpdatedAt),
                "tasks", projectId, filter));
        }, ct);

    public Task<GovResult<TaskDto>> GetTaskAsync(GovCaller c, Guid projectId, Guid taskId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<TaskDto>(s, c, level, GovNeed.Read, "governance.task.read", projectId) is { } denied)
            {
                return denied;
            }

            return await LoadTaskDto(s, projectId, taskId, level >= GovAccess.Auditor, level == GovAccess.Owner);
        }, ct);

    public Task<GovResult<TaskDto>> CreateTaskAsync(GovCaller c, Guid projectId, Mutation mutation, CreateTaskRequest r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.task.create";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<TaskDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                await s.LockProjectAsync(projectId);
                var milestone = await s.FirstAsync(s.Query<Milestone>().Where(m => m.Id == r.MilestoneId && m.ProjectId == projectId));
                if (milestone is null)
                {
                    return GovKernel.Fail<TaskDto>(s, c, 422, "validation_failed", "milestoneId: Unknown milestone in this project.", evt, projectId);
                }

                if (!milestone.AcceptsTasks)
                {
                    return GovKernel.Fail<TaskDto>(s, c, 409, "milestone_terminal", "Closed or cancelled milestones cannot gain tasks.", evt, projectId);
                }

                if (await s.CountAsync(s.Query<DevelopmentTask>().Where(t => t.ProjectId == projectId)) >= DevelopmentTask.MaxTasksPerProject)
                {
                    return GovKernel.Fail<TaskDto>(s, c, 409, "limit_reached", $"At most {DevelopmentTask.MaxTasksPerProject} tasks per project.", evt, projectId);
                }

                var task = DevelopmentTask.Create(projectId, milestone.Id, r.Code, r.Title, r.Objective, r.TaskType, s.Now);
                if (await s.AnyAsync(s.Query<DevelopmentTask>().Where(t => t.ProjectId == projectId && t.Code == task.Code)))
                {
                    return GovKernel.Fail<TaskDto>(s, c, 409, "duplicate_code", "A task with this code exists.", evt, projectId);
                }

                s.Add(task);
                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"task {task.Code} {task.TaskType}", s.Now, op));
                return GovResult<TaskDto>.Created(ToDto(task, [], [], null), $"/api/v1/projects/{projectId}/tasks/{task.Id}", task.Version);
            }, async (id, status) => GovKernel.Replayed(await LoadTaskDto(s, projectId, id ?? Guid.Empty, true, true), status), t => t.Id);
        }, ct);

    public Task<GovResult<TaskDto>> UpdateTaskAsync(GovCaller c, Guid projectId, Guid taskId, Mutation mutation, UpdateTaskRequest r, CancellationToken ct) =>
        TaskWrite(c, projectId, taskId, mutation, "governance.task.update", async (s, task, op) =>
        {
            var prerequisites = await PrerequisiteTasks(s, task.Id);
            var complete = prerequisites.All(p => p.State == DevelopmentTaskState.PlanningComplete);
            var milestone = await s.FirstAsync(s.Query<Milestone>().Where(m => m.Id == task.MilestoneId));
            if (r.State == DevelopmentTaskState.Ready && milestone is { AcceptsTasks: false })
            {
                throw new GovernanceRuleException("milestone_terminal", "Tasks in closed or cancelled milestones cannot become Ready.");
            }

            task.Update(r.Title, r.Objective, r.State, r.Blocker, r.CompletionReference, complete, c.UserId, s.Now);
            return $"task {task.Code} -> {task.State} v{task.Version}";
        }, ct);

    public Task<GovResult<TaskDto>> AddDependencyAsync(GovCaller c, Guid projectId, Guid taskId, Mutation mutation, DependencyRequest r, CancellationToken ct) =>
        TaskWrite(c, projectId, taskId, mutation, "governance.task.dependency.add", async (s, task, op) =>
        {
            task.EnsureEditableDefinition();
            var prerequisite = await s.FirstAsync(s.Query<DevelopmentTask>().Where(t => t.Id == r.PrerequisiteId && t.ProjectId == projectId));
            if (prerequisite is null)
            {
                throw new DomainValidationException("prerequisiteId", "Unknown task in this project.");
            }

            // Whole-graph check under the project lock taken by TaskWrite: concurrent opposite edges serialize here.
            var edges = await s.ListAsync(s.Query<TaskDependency>().Where(d => d.ProjectId == projectId));
            if (edges.Any(e => e.TaskId == task.Id && e.PrerequisiteId == prerequisite.Id))
            {
                throw new GovernanceRuleException("duplicate_dependency", "This dependency already exists.");
            }

            if (edges.Count(e => e.TaskId == task.Id) >= DevelopmentTask.MaxDependencies)
            {
                throw new GovernanceRuleException("limit_reached", $"At most {DevelopmentTask.MaxDependencies} dependencies per task.");
            }

            if (DependencyGraph.WouldCycle(edges.Select(e => (e.TaskId, e.PrerequisiteId)), task.Id, prerequisite.Id))
            {
                throw new GovernanceRuleException("dependency_cycle", "This dependency would create a cycle.");
            }

            s.Add(TaskDependency.Create(projectId, task.Id, prerequisite.Id, s.Now));
            task.Touch(s.Now);
            return $"task {task.Code} depends on {prerequisite.Code} v{task.Version}";
        }, ct);

    public Task<GovResult<TaskDto>> RemoveDependencyAsync(GovCaller c, Guid projectId, Guid taskId, Mutation mutation, DependencyRequest r, CancellationToken ct) =>
        TaskWrite(c, projectId, taskId, mutation, "governance.task.dependency.remove", async (s, task, op) =>
        {
            task.EnsureEditableDefinition();
            var edge = await s.FirstAsync(s.Tracked<TaskDependency>().Where(d => d.TaskId == task.Id && d.PrerequisiteId == r.PrerequisiteId));
            if (edge is null)
            {
                throw new GovernanceRuleException("dependency_missing", "No such dependency.");
            }

            s.Remove(edge);
            task.Touch(s.Now);
            return $"task {task.Code} dependency removed v{task.Version}";
        }, ct);

    public Task<GovResult<TaskDto>> ReplaceRequirementLinksAsync(GovCaller c, Guid projectId, Guid taskId, Mutation mutation, TaskRequirementsRequest r, CancellationToken ct) =>
        TaskWrite(c, projectId, taskId, mutation, "governance.task.requirements", async (s, task, op) =>
        {
            task.EnsureEditableDefinition();
            var ids = r.RequirementRevisionIds ?? [];
            if (ids.Count > 100 || ids.Distinct().Count() != ids.Count)
            {
                throw new DomainValidationException("requirementRevisionIds", "At most 100 distinct revisions.");
            }

            var revisions = await s.ListAsync(s.Query<RequirementRevision>().Where(x => ids.Contains(x.Id) && x.ProjectId == projectId));
            if (revisions.Count != ids.Count)
            {
                throw new DomainValidationException("requirementRevisionIds", "Unknown revision in this project.");
            }

            if (revisions.Select(x => x.RequirementId).Distinct().Count() != revisions.Count)
            {
                throw new DomainValidationException("requirementRevisionIds", "Link one revision per requirement.");
            }

            foreach (var revision in revisions)
            {
                var latest = await s.FirstAsync(s.Query<RequirementRevision>().Where(x => x.RequirementId == revision.RequirementId).OrderByDescending(x => x.Revision));
                if (latest!.Id != revision.Id)
                {
                    throw new GovernanceRuleException("requirement_stale", "Link the latest revision of each requirement.");
                }
            }

            foreach (var link in await s.ListAsync(s.Tracked<TaskRequirementLink>().Where(x => x.TaskId == task.Id)))
            {
                s.Remove(link);
            }

            foreach (var id in ids)
            {
                s.Add(TaskRequirementLink.Create(projectId, task.Id, id, s.Now));
            }

            task.Touch(s.Now);
            return $"task {task.Code} linked {ids.Count} revisions v{task.Version}";
        }, ct);

    /// <summary>
    /// Replaces the owner-declared baseline bindings while Draft. Identity, account, external ID and observation are
    /// derived server-side from the trusted local catalog; the inventory remains an untrusted declaration.
    /// </summary>
    public Task<GovResult<TaskDto>> ReplaceBindingsAsync(GovCaller c, Guid projectId, Guid taskId, Mutation mutation, RepositoryBindingsRequest r, CancellationToken ct) =>
        TaskWrite(c, projectId, taskId, mutation, "governance.task.bindings", async (s, task, op) =>
        {
            task.EnsureEditableDefinition();
            var inputs = r.Bindings ?? [];
            if (inputs.Count > 10)
            {
                throw new DomainValidationException("bindings", "At most 10 bindings per task.");
            }

            var created = new List<TaskRepository>();
            for (var i = 0; i < inputs.Count; i++)
            {
                var b = inputs[i];
                var refName = RefNames.Validate(b.BaselineRef ?? string.Empty);
                var commit = GitHashes.Validate(b.CommitSha ?? string.Empty, $"bindings[{i}].commitSha");
                var tree = GitHashes.Validate(b.TreeSha ?? string.Empty, $"bindings[{i}].treeSha");
                var catalog = await CatalogIdentity.LoadAsync(s, projectId, b.RepositoryId, b.InstallationId, refName);
                if (catalog.Problem is { } problem)
                {
                    throw new GovernanceRuleException(problem.Code, problem.Detail);
                }

                var observedRef = catalog.Ref!;
                if (observedRef.TreeSha is null || !CatalogIdentity.IsFresh(observedRef.ObservedAt, s.Now, staleThreshold.Value))
                {
                    throw new GovernanceRuleException("baseline_unverified", "The baseline ref has no fresh observation with a tree; synchronize first.");
                }

                if (observedRef.CommitSha != commit || observedRef.TreeSha != tree)
                {
                    throw new GovernanceRuleException("baseline_drift", "The declared commit/tree does not match the current observation.");
                }

                created.Add(TaskRepository.Create(projectId, task.Id, b.RepositoryId, b.InstallationId, catalog.Repository!.AccountId, catalog.Repository.Provider.ToString(),
                    catalog.Repository.ExternalId, catalog.Repository.ProviderMode, refName, commit, tree, observedRef.ObservedAt,
                    (b.Inventory ?? []).Select(x => new InventoryEntry(x.Path, x.Blob, x.Mode)).ToList(), s.Now));
            }

            if (created.Select(x => x.BindingKey).Distinct(StringComparer.Ordinal).Count() != created.Count)
            {
                throw new DomainValidationException("bindings", "Each repository/ref may be bound once.");
            }

            foreach (var old in await s.ListAsync(s.Tracked<TaskRepository>().Where(x => x.TaskId == task.Id)))
            {
                s.Remove(old);
            }

            foreach (var binding in created)
            {
                s.Add(binding);
            }

            task.Touch(s.Now);
            return $"task {task.Code} bound {created.Count} repositories v{task.Version}";
        }, ct);

    /// <summary>Common task mutation: Owner MFA, idempotency, project lock, If-Match, audit.</summary>
    private Task<GovResult<TaskDto>> TaskWrite(GovCaller c, Guid projectId, Guid taskId, Mutation mutation, string evt,
        Func<IGovernanceSession, DevelopmentTask, Guid, Task<string>> change, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<TaskDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt, async op =>
            {
                await s.LockProjectAsync(projectId);
                await s.LockTasksAsync([taskId]);
                var task = await s.FirstAsync(s.Tracked<DevelopmentTask>().Where(t => t.Id == taskId && t.ProjectId == projectId));
                if (task is null)
                {
                    return GovResult<TaskDto>.Fail(404, "not_found", "Not found.");
                }

                if (GovKernel.CheckIfMatch<TaskDto>(s, c, mutation, task.Version, evt, projectId) is { } pre)
                {
                    return pre;
                }

                var detail = await change(s, task, op);
                s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, detail, s.Now, op));
                await s.FlushAsync();
                await s.CheckpointAsync(evt + ".before-commit");
                return await LoadTaskDto(s, projectId, task.Id, true, true, task);
            }, async (id, status) => GovKernel.Replayed(await LoadTaskDto(s, projectId, id ?? Guid.Empty, true, true), status), t => t.Id);
        }, ct);

    private static async Task<List<DevelopmentTask>> PrerequisiteTasks(IGovernanceSession s, Guid taskId)
    {
        var ids = await s.ListAsync(s.Query<TaskDependency>().Where(d => d.TaskId == taskId).Select(d => d.PrerequisiteId));
        return await s.ListAsync(s.Query<DevelopmentTask>().Where(t => ids.Contains(t.Id)));
    }

    private static async Task<GovResult<TaskDto>> LoadTaskDto(IGovernanceSession s, Guid projectId, Guid taskId, bool includeBindings, bool includeInventory, DevelopmentTask? tracked = null)
    {
        var task = tracked ?? await s.FirstAsync(s.Query<DevelopmentTask>().Where(t => t.Id == taskId && t.ProjectId == projectId));
        if (task is null)
        {
            return GovResult<TaskDto>.Fail(404, "not_found", "Not found.");
        }

        var deps = await s.ListAsync(s.Query<TaskDependency>().Where(d => d.TaskId == task.Id).Select(d => d.PrerequisiteId));
        var links = await s.ListAsync(s.Query<TaskRequirementLink>().Where(l => l.TaskId == task.Id).Select(l => l.RequirementRevisionId));
        List<BindingDto>? bindings = null;
        if (includeBindings)
        {
            bindings = (await s.ListAsync(s.Query<TaskRepository>().Where(b => b.TaskId == task.Id))).Select(b => ToDto(b, includeInventory)).ToList();
        }

        return GovResult<TaskDto>.Ok(ToDto(task, deps, links, bindings), task.Version);
    }

    public static BindingDto ToDto(TaskRepository b, bool includeInventory) =>
        new(b.Id, b.BindingKey, b.RepositoryId, b.InstallationId, b.AccountId, b.Provider, V.S(b.ExternalRepositoryId), b.ProviderMode.ToString(), b.RefName,
            b.CommitSha, b.TreeSha, b.ObservedAt, Inventory.Parse(b.BaselineInventory).Count, b.InventoryDigest,
            includeInventory ? Inventory.Parse(b.BaselineInventory).Select(e => new InventoryInput(e.Path, e.Blob, e.Mode)).ToList() : null);

    private static TaskDto ToDto(DevelopmentTask t, IReadOnlyList<Guid> deps, IReadOnlyList<Guid> links, IReadOnlyList<BindingDto>? bindings) =>
        new(t.Id, t.ProjectId, t.MilestoneId, t.Code, t.Title, t.Objective, t.TaskType.ToString(), t.State.ToString(), t.Blocker, t.CompletionReference,
            t.CompletedBy, t.CompletedAt, V.S(t.Version), deps.Order().ToList(), links.Order().ToList(), bindings, t.CreatedAt, t.UpdatedAt);

    // ------------------------------------------------------------------ progress

    public Task<GovResult<ProgressDto>> ProgressAsync(GovCaller c, Guid projectId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<ProgressDto>(s, c, level, GovNeed.Read, "governance.progress.read", projectId) is { } denied)
            {
                return denied;
            }

            var milestones = await s.ListAsync(s.Query<Milestone>().Where(m => m.ProjectId == projectId).Select(m => m.State));
            var tasks = await s.ListAsync(s.Query<DevelopmentTask>().Where(t => t.ProjectId == projectId).Select(t => new { t.TaskType, t.State }));
            var proposals = await s.ListAsync(s.Query<ApprovalProposal>().Where(p => p.ProjectId == projectId).Select(p => new { p.Id, p.ExpiresAt }));
            var decided = (await s.ListAsync(s.Query<ProposalDecision>().Where(d => d.ProjectId == projectId).Select(d => d.ProposalId))).ToHashSet();
            var statuses = await GovernanceApprovalService.GrantStatusesAsync(s, projectId, staleThreshold.Value);
            var openRisks = await s.CountAsync(s.Query<RiskRecord>().Where(r => r.ProjectId == projectId && (r.State == RiskState.Open || r.State == RiskState.Mitigating)));
            var global = await s.FirstAsync(s.Query<GovernanceControl>().Where(x => x.ScopeKey == GovernanceControl.GlobalKey));
            var projectKey = GovernanceControl.ProjectKey(projectId);
            var control = await s.FirstAsync(s.Query<GovernanceControl>().Where(x => x.ScopeKey == projectKey));
            var nonCancelled = tasks.Where(t => t.State != DevelopmentTaskState.Cancelled).ToList();
            var redacted = level == GovAccess.Observer;
            return GovResult<ProgressDto>.Ok(new ProgressDto(
                projectId,
                new MilestoneCounts(milestones.Count, milestones.Count(x => x == MilestoneState.Draft), milestones.Count(x => x == MilestoneState.Active),
                    milestones.Count(x => x == MilestoneState.Closed), milestones.Count(x => x == MilestoneState.Cancelled)),
                new TaskCounts(tasks.Count,
                    nonCancelled.Count(t => t.TaskType == DevelopmentTaskType.Planning),
                    tasks.Count(t => t.State == DevelopmentTaskState.PlanningComplete),
                    nonCancelled.Count(t => t.TaskType == DevelopmentTaskType.Execution),
                    0,
                    tasks.Count(t => t.State == DevelopmentTaskState.Blocked),
                    tasks.Count(t => t.State == DevelopmentTaskState.Cancelled),
                    tasks.Count(t => t.State == DevelopmentTaskState.Ready),
                    tasks.Count(t => t.State == DevelopmentTaskState.Draft)),
                redacted ? null : proposals.Count(p => !decided.Contains(p.Id) && p.ExpiresAt > s.Now),
                statuses.Count(x => x.Value.Status == "Active"),
                redacted ? null : statuses.Count(x => x.Value.Status == "Invalidated"),
                openRisks,
                control?.IsStopped ?? false,
                global?.IsStopped ?? true,
                "unavailable — execution work cannot be accepted in Phase 2",
                s.Now,
                ProviderMode.Synthetic.ToString(),
                redacted));
        }, ct);
}

/// <summary>Trusted local catalog identity for a repository binding (association, installation, access and ref).</summary>
public sealed record CatalogIdentity(Repository? Repository, ProjectRepository? Association, GitHubInstallation? Installation, InstallationRepository? Access,
    RepositoryRef? Ref, (string Code, string Detail)? Problem)
{
    public static async Task<CatalogIdentity> LoadAsync(IGovernanceSession s, Guid projectId, Guid repositoryId, Guid installationId, string refName)
    {
        var association = await s.FirstAsync(s.Query<ProjectRepository>().Where(x => x.ProjectId == projectId && x.RepositoryId == repositoryId));
        var repository = association is null ? null : await s.FirstAsync(s.Query<Repository>().Where(x => x.Id == repositoryId));
        if (association is null || repository is null)
        {
            return new(null, null, null, null, null, ("repository_not_associated", "The repository is not associated with this project."));
        }

        var installation = await s.FirstAsync(s.Query<GitHubInstallation>().Where(x => x.Id == installationId));
        var access = await s.FirstAsync(s.Query<InstallationRepository>().Where(x => x.InstallationId == installationId && x.RepositoryId == repositoryId));
        var observed = await s.FirstAsync(s.Query<RepositoryRef>().Where(x => x.RepositoryId == repositoryId && x.RefName == refName));
        (string, string)? problem = null;
        if (installation is null || access is null || installation.AccountId != repository.AccountId)
        {
            problem = ("repository_access_lost", "The installation does not give access to this repository.");
        }
        else if (installation.Status != InstallationStatus.Active || repository.Archived || access.AccessState is not (AccessState.Accessible or AccessState.Stale))
        {
            problem = ("repository_access_lost", "The repository is not currently accessible through this installation.");
        }
        else if (repository.ProviderMode != ProviderMode.Synthetic || installation.ProviderMode != ProviderMode.Synthetic)
        {
            problem = ("provider_mode", "Only synthetic repositories can be bound in Phase 2.");
        }
        else if (observed is null)
        {
            problem = ("baseline_unverified", "The baseline ref has not been observed.");
        }

        return new(repository, association, installation, access, observed, problem);
    }

    /// <summary>Fresh = observed within the configured stale threshold and not more than 30 s in the future.</summary>
    public static bool IsFresh(DateTimeOffset observedAt, DateTimeOffset now, TimeSpan threshold) =>
        observedAt <= now.AddSeconds(30) && now - observedAt <= threshold;
}
