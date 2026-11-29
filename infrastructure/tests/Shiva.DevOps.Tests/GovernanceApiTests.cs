using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;

namespace Shiva.DevOps.Tests;

/// <summary>
/// End-to-end governance flow through the real HTTP pipeline (cookies, CSRF, MFA, Problem Details) and real PostgreSQL.
/// </summary>
public sealed class GovFlow : IAsyncDisposable
{
    private int keys;

    public required TestDatabase Db { get; init; }
    public required ApiFactory Api { get; init; }
    public required TestUser Owner { get; init; }
    public required ServiceHarness Worker { get; init; }
    public required Guid InstallationId { get; init; }
    public required Guid ProjectId { get; init; }
    public required Guid RepositoryId { get; init; }
    public required string MainCommit { get; init; }
    public required string MainTree { get; init; }

    public SdmClient Client => Owner.Client;

    public string P => $"/api/v1/projects/{ProjectId}";

    public static async Task<GovFlow> StartAsync(string projectCode = "GOV", Action<IServiceCollection>? services = null)
    {
        var db = await TestDatabase.CreateAsync();
        var clock = new TestClock();
        var api = new ApiFactory(db, clock, services: services);
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: true);
        var worker = new ServiceHarness(db, clock);
        var installation = await worker.SeedInstallationAsync();
        var accepted = await owner.Client.PostAsync($"/api/v1/installations/{installation.Id}/sync", null, new Dictionary<string, string> { ["Idempotency-Key"] = "gov-initial-sync-1" });
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        Assert.True(await worker.Worker.RunOnceAsync(CancellationToken.None));
        var created = await owner.Client.PostAsync("/api/v1/projects", new { code = projectCode, name = "Governance" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var projectId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var repo = (await owner.Client.JsonAsync("/api/v1/repositories")).GetProperty("items")[0];
        var repoId = repo.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await owner.Client.PostAsync($"/api/v1/projects/{projectId}/repositories", new { repositoryId = repoId })).StatusCode);
        var main = (await owner.Client.JsonAsync($"/api/v1/repositories/{repoId}/refs")).EnumerateArray().First(r => r.GetProperty("name").GetString() == "main");
        return new GovFlow
        {
            Db = db, Api = api, Owner = owner, Worker = worker, InstallationId = installation.Id, ProjectId = projectId, RepositoryId = repoId,
            MainCommit = main.GetProperty("commitSha").GetString()!, MainTree = main.GetProperty("treeSha").GetString()!,
        };
    }

    public string NextKey() => $"gov-key-{Interlocked.Increment(ref keys):D4}-{Guid.NewGuid():N}"[..40];

    public Task<HttpResponseMessage> Send(HttpMethod method, string path, object body, string? ifMatch = null, string? key = null, SdmClient? via = null)
    {
        var headers = new Dictionary<string, string> { ["Idempotency-Key"] = key ?? NextKey() };
        if (ifMatch is not null)
        {
            headers["If-Match"] = ifMatch;
        }

        return (via ?? Client).SendAsync(method, path, body, headers);
    }

    public async Task<JsonElement> Ok(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"Expected {expected}, got {(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    public static async Task<string> Code(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString()!;

    public async Task<JsonElement> Post(string path, object body, string? ifMatch = null, HttpStatusCode expected = HttpStatusCode.OK) =>
        await Ok(await Send(HttpMethod.Post, path, body, ifMatch), expected);

    public async Task<JsonElement> Patch(string path, object body, string ifMatch, HttpStatusCode expected = HttpStatusCode.OK) =>
        await Ok(await Send(HttpMethod.Patch, path, body, ifMatch), expected);

    public async Task<(Guid Id, string Version)> MilestoneAsync(string code = "M1", bool activate = true)
    {
        var m = await Post($"{P}/milestones", new { code, title = "Milestone " + code, description = "Synthetic milestone." }, expected: HttpStatusCode.Created);
        var id = m.GetProperty("id").GetGuid();
        var version = m.GetProperty("version").GetString()!;
        if (activate)
        {
            m = await Patch($"{P}/milestones/{id}", new { state = "Active" }, $"\"{version}\"");
            version = m.GetProperty("version").GetString()!;
        }

        return (id, version);
    }

    public async Task<Guid> RequirementAsync(Guid milestoneId, string code = "REQ-1")
    {
        var r = await Post($"{P}/milestones/{milestoneId}/requirements",
            new { code, title = "Requirement " + code, body = "The system shall record governance decisions.", acceptanceCriteria = new[] { new { code = "AC-1", text = "Decision persisted." } } },
            expected: HttpStatusCode.Created);
        return r.GetProperty("id").GetGuid();
    }

    public static object[] Inventory() =>
    [
        new { path = "README.md", blob = new string('a', 40), mode = "100644" },
        new { path = "src/app.cs", blob = new string('b', 40), mode = "100644" },
        new { path = "scripts/run.sh", blob = new string('c', 40), mode = "100755" },
    ];

    /// <summary>Execution task bound to the synced main baseline, linked to a requirement revision, moved to Ready.</summary>
    public async Task<(Guid TaskId, string BindingKey)> ReadyExecutionTaskAsync(Guid milestoneId, Guid revisionId, string code = "T-1")
    {
        var t = await Post($"{P}/tasks", new { milestoneId, code, title = "Task " + code, objective = "Implement the governance change.", taskType = "Execution" }, expected: HttpStatusCode.Created);
        var id = t.GetProperty("id").GetGuid();
        var v = t.GetProperty("version").GetString()!;
        t = await Post($"{P}/tasks/{id}/requirements", new { requirementRevisionIds = new[] { revisionId } }, $"\"{v}\"");
        v = t.GetProperty("version").GetString()!;
        t = await Post($"{P}/tasks/{id}/repository-bindings", new
        {
            bindings = new[] { new { repositoryId = RepositoryId, installationId = InstallationId, baselineRef = "main", commitSha = MainCommit, treeSha = MainTree, inventory = Inventory() } },
        }, $"\"{v}\"");
        v = t.GetProperty("version").GetString()!;
        var key = t.GetProperty("repositoryBindings")[0].GetProperty("bindingKey").GetString()!;
        t = await Patch($"{P}/tasks/{id}", new { state = "Ready" }, $"\"{v}\"");
        Assert.Equal("Ready", t.GetProperty("state").GetString());
        return (id, key);
    }

    public object ProposalBody(string code, Guid taskId, string bindingKey, int hours = 24) => new
    {
        code,
        taskIds = new[] { taskId },
        durationHours = hours,
        scope = new object[]
        {
            new { bindingKey, path = "src/app.cs", changeKind = "Modify", allowedMode = (string?)null },
            new { bindingKey, path = "src/new.cs", changeKind = "Create", allowedMode = "100644" },
        },
        operationPlans = new object[]
        {
            new { operation = "LocalImplement", bindingKey, targetRef = "feature/gov-1", gateCodes = Array.Empty<string>() },
            new { operation = "LocalVerify", bindingKey, targetRef = "feature/gov-1", gateCodes = Array.Empty<string>() },
        },
        extraGates = Array.Empty<object>(),
    };

    public async Task<(Guid TaskId, string BindingKey, Guid ProposalId, string Digest)> ProposalAsync(string code = "PROP-1")
    {
        var (m, _) = await MilestoneAsync(code == "PROP-1" ? "M1" : "M-" + code);
        var revision = await RequirementAsync(m, code == "PROP-1" ? "REQ-1" : "R-" + code);
        var (taskId, key) = await ReadyExecutionTaskAsync(m, revision, code == "PROP-1" ? "T-1" : "T-" + code);
        var p = await Post($"{P}/proposals", ProposalBody(code, taskId, key), expected: HttpStatusCode.Created);
        return (taskId, key, p.GetProperty("id").GetGuid(), p.GetProperty("proposalDigest").GetString()!);
    }

    public async Task<(Guid TaskId, string BindingKey, Guid GrantId)> GrantAsync(string code = "PROP-1")
    {
        var (taskId, key, proposalId, digest) = await ProposalAsync(code);
        var g = await Post($"{P}/proposals/{proposalId}/approve", new { proposalDigest = digest, acknowledged = true });
        Assert.Equal("Active", g.GetProperty("status").GetString());
        return (taskId, key, g.GetProperty("id").GetGuid());
    }

    public Task<JsonElement> Evaluate(Guid grantId, object body) => Post($"{P}/grants/{grantId}/evaluate", body);

    public async Task<TestUser> MemberAsync(ProjectRole role)
    {
        var user = await Api.ProvisionAsync(Roles.Member, enrolMfa: false);
        await Api.ScopeAsync(async sp =>
        {
            await sp.GetRequiredService<SdmSetup>().GrantMembershipAsync(ProjectId, user.Id, role, CancellationToken.None);
            return 0;
        });
        await user.SignInAsync();
        return user;
    }

    public Task<long> Count(string table, string where = "true") => Db.ScalarAsync<long>($"SELECT count(*) FROM sdm.{table} WHERE {where}");

    /// <summary>Second, independent session for the same owner (shares the owner's ephemeral recovery codes).</summary>
    public async Task<SdmClient> SecondOwnerSessionAsync()
    {
        var clone = new TestUser(Owner.Id, Owner.Email, Owner.Password, Api.NewClient(), Api);
        typeof(TestUser).GetProperty(nameof(TestUser.RecoveryCodes))!.SetValue(clone, Owner.RecoveryCodes.Skip(5).ToList());
        typeof(TestUser).GetProperty(nameof(TestUser.RecoveryCodes))!.SetValue(Owner, Owner.RecoveryCodes.Take(5).ToList());
        Assert.True((await clone.ReauthenticateAsync()).IsSuccessStatusCode);
        return clone.Client;
    }

    public async ValueTask DisposeAsync()
    {
        await Worker.DisposeAsync();
        Api.Dispose();
        await Db.DisposeAsync();
    }
}

[Collection("database")]
public sealed class GovernanceApiTests
{
    [Fact]
    [Trait("Scenario", "P02-T01")]
    public async Task EndToEndPlanningApprovalPreviewAndRevocation()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, key, grantId) = await f.GrantAsync();

        var grant = await f.Ok(await f.Client.GetAsync($"{f.P}/grants/{grantId}"));
        Assert.False(grant.GetProperty("executionAllowed").GetBoolean());
        Assert.Equal(2, grant.GetProperty("scope").GetArrayLength());

        var preview = await f.Evaluate(grantId, new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "feature/gov-1" });
        Assert.False(preview.GetProperty("executionAllowed").GetBoolean());
        Assert.Equal("PreviewAllowed", preview.GetProperty("decision").GetString());

        var main = await f.Evaluate(grantId, new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "main" });
        Assert.Equal("Denied", main.GetProperty("decision").GetString());

        var export = await f.Ok(await f.Client.GetAsync($"{f.P}/grants/{grantId}/assignment"));
        Assert.Equal("PLANNING EXPORT — NOT AN EXECUTION AUTHORIZATION", export.GetProperty("banner").GetString());
        Assert.False(export.GetProperty("executionAllowed").GetBoolean());

        var revoked = await f.Post($"{f.P}/grants/{grantId}/revoke", new { reason = "No longer needed." });
        Assert.Equal("Revoked", revoked.GetProperty("status").GetString());
        var after = await f.Evaluate(grantId, new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "feature/gov-1" });
        Assert.Equal("Denied", after.GetProperty("decision").GetString());
        Assert.Contains("GRANT_REVOKED", after.GetProperty("reasonCodes").EnumerateArray().Select(x => x.GetString()));

        var stale = await f.Ok(await f.Client.GetAsync($"{f.P}/grants/{grantId}/assignment"));
        Assert.StartsWith("STALE/HISTORICAL — DO NOT EXECUTE", stale.GetProperty("banner").GetString());
    }

    [Fact]
    [Trait("Scenario", "P02-T01")]
    public async Task MilestoneLifecycleThroughTheApi()
    {
        await using var f = await GovFlow.StartAsync();
        var (id, version) = await f.MilestoneAsync(activate: false);
        Assert.Equal("Draft", (await f.Ok(await f.Client.GetAsync($"{f.P}/milestones/{id}"))).GetProperty("state").GetString());
        Assert.Equal("invalid_transition", await GovFlow.Code(await f.Send(HttpMethod.Patch, $"{f.P}/milestones/{id}", new { state = "Closed" }, $"\"{version}\"")));
        var active = await f.Patch($"{f.P}/milestones/{id}", new { state = "Active" }, $"\"{version}\"");
        var t = await f.Post($"{f.P}/tasks", new { milestoneId = id, code = "PLAN-1", title = "Plan", objective = "Write the plan.", taskType = "Planning" }, expected: HttpStatusCode.Created);
        var tid = t.GetProperty("id").GetGuid();
        t = await f.Patch($"{f.P}/tasks/{tid}", new { state = "Ready" }, $"\"{t.GetProperty("version").GetString()}\"");
        Assert.Equal("milestone_not_complete", await GovFlow.Code(await f.Send(HttpMethod.Patch, $"{f.P}/milestones/{id}", new { state = "Closed" }, $"\"{active.GetProperty("version").GetString()}\"")));
        await f.Patch($"{f.P}/tasks/{tid}", new { state = "PlanningComplete", completionReference = "docs/plan.md" }, $"\"{t.GetProperty("version").GetString()}\"");
        var closed = await f.Patch($"{f.P}/milestones/{id}", new { state = "Closed" }, $"\"{active.GetProperty("version").GetString()}\"");
        Assert.Equal("Closed", closed.GetProperty("state").GetString());
        using var fresh = f.Api.NewClient().Http;   // reload through a new session
        await f.Owner.SignInAsync();
        Assert.Equal("Closed", (await f.Ok(await f.Client.GetAsync($"{f.P}/milestones/{id}"))).GetProperty("state").GetString());
        Assert.Single((await f.Ok(await f.Client.GetAsync($"{f.P}/milestones"))).GetProperty("items").EnumerateArray());
    }

    [Fact]
    [Trait("Scenario", "P02-T02")]
    public async Task RequirementRevisionsAreImmutable()
    {
        await using var f = await GovFlow.StartAsync();
        var (m, _) = await f.MilestoneAsync();
        var r1 = await f.Post($"{f.P}/milestones/{m}/requirements", new { code = "REQ-1", title = "T", body = "First body", acceptanceCriteria = new[] { new { code = "AC-1", text = "One" } } }, expected: HttpStatusCode.Created);
        var reqId = r1.GetProperty("requirementId").GetGuid();
        var r2 = await f.Post($"{f.P}/requirements/{reqId}/revisions", new { expectedLatestRevision = 1, title = "T", body = "Second body", acceptanceCriteria = new[] { new { code = "AC-1", text = "One" }, new { code = "AC-2", text = "Two" } } }, expected: HttpStatusCode.Created);
        Assert.Equal(2, r2.GetProperty("revision").GetInt32());
        Assert.Equal(reqId, r2.GetProperty("requirementId").GetGuid());
        Assert.NotEqual(r1.GetProperty("contentDigest").GetString(), r2.GetProperty("contentDigest").GetString());
        Assert.Equal("stale_revision", await GovFlow.Code(await f.Send(HttpMethod.Post, $"{f.P}/requirements/{reqId}/revisions", new { expectedLatestRevision = 1, title = "T", body = "Lost update", acceptanceCriteria = new[] { new { code = "AC-1", text = "x" } } })));
        var old = await f.Ok(await f.Client.GetAsync($"{f.P}/requirements/{reqId}/revisions/{r1.GetProperty("id").GetGuid()}"));
        Assert.Equal("First body", old.GetProperty("body").GetString());
        Assert.False(old.GetProperty("isLatest").GetBoolean());
        Assert.Equal(2, (await f.Ok(await f.Client.GetAsync($"{f.P}/requirements/{reqId}/revisions"))).GetProperty("items").GetArrayLength());
    }

    [Fact]
    [Trait("Scenario", "P02-T03")]
    [Trait("Scenario", "P02-T05")]
    public async Task TaskRegistrationAndExactBaselineBinding()
    {
        await using var f = await GovFlow.StartAsync();
        var (m, _) = await f.MilestoneAsync();
        var rev = await f.RequirementAsync(m);
        var t = await f.Post($"{f.P}/tasks", new { milestoneId = m, code = "T-1", title = "Task", objective = "Objective", taskType = "Execution" }, expected: HttpStatusCode.Created);
        var id = t.GetProperty("id").GetGuid();
        Assert.Equal("Draft", t.GetProperty("state").GetString());
        Assert.Equal("1", t.GetProperty("version").GetString());
        t = await f.Post($"{f.P}/tasks/{id}/requirements", new { requirementRevisionIds = new[] { rev } }, "\"1\"");
        Assert.Equal(rev, t.GetProperty("requirementRevisionIds")[0].GetGuid());

        object Binding(string refName, string commit, string tree) => new { bindings = new[] { new { repositoryId = f.RepositoryId, installationId = f.InstallationId, baselineRef = refName, commitSha = commit, treeSha = tree, inventory = GovFlow.Inventory() } } };
        Assert.Equal(HttpStatusCode.Conflict, (await f.Send(HttpMethod.Post, $"{f.P}/tasks/{id}/repository-bindings", Binding("main", f.MainCommit, new string('0', 40)), "\"2\"")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await f.Send(HttpMethod.Post, $"{f.P}/tasks/{id}/repository-bindings", Binding("main", new string('0', 40), f.MainTree), "\"2\"")).StatusCode);
        Assert.Equal("baseline_unverified", await GovFlow.Code(await f.Send(HttpMethod.Post, $"{f.P}/tasks/{id}/repository-bindings", Binding("feature/synthetic-change", f.MainCommit, f.MainTree), "\"2\"")));
        t = await f.Post($"{f.P}/tasks/{id}/repository-bindings", Binding("main", f.MainCommit, f.MainTree), "\"2\"");
        var b = t.GetProperty("repositoryBindings")[0];
        Assert.Equal(f.RepositoryId, b.GetProperty("repositoryId").GetGuid());
        Assert.Equal(f.InstallationId, b.GetProperty("installationId").GetGuid());
        Assert.Equal(f.MainTree, b.GetProperty("treeSha").GetString());
        Assert.Equal("Synthetic", b.GetProperty("providerMode").GetString());
        Assert.Equal(JsonValueKind.String, b.GetProperty("externalRepositoryId").ValueKind);
        t = await f.Patch($"{f.P}/tasks/{id}", new { state = "Ready" }, "\"3\"");
        Assert.Equal("Ready", t.GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await f.Send(HttpMethod.Post, $"{f.P}/tasks/{id}/requirements", new { requirementRevisionIds = Array.Empty<Guid>() }, "\"4\"")).StatusCode);   // definition frozen once Ready
    }

    [Fact]
    [Trait("Scenario", "P02-T06")]
    public async Task UnassociatedRepositoryCannotBeBound()
    {
        await using var f = await GovFlow.StartAsync();
        var repos = (await f.Ok(await f.Client.GetAsync("/api/v1/repositories"))).GetProperty("items").EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).ToList();
        var foreign = repos.First(r => r != f.RepositoryId);
        var other = await f.Post("/api/v1/projects", new { code = "OTHER", name = "Other" }, expected: HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.Created, (await f.Client.PostAsync($"/api/v1/projects/{other.GetProperty("id").GetGuid()}/repositories", new { repositoryId = foreign })).StatusCode);
        var refs = (await f.Ok(await f.Client.GetAsync($"/api/v1/repositories/{foreign}/refs"))).EnumerateArray().First(r => r.GetProperty("name").GetString() == "main");
        var (m, _) = await f.MilestoneAsync();
        var t = await f.Post($"{f.P}/tasks", new { milestoneId = m, code = "T-1", title = "Task", objective = "Objective", taskType = "Execution" }, expected: HttpStatusCode.Created);
        var r = await f.Send(HttpMethod.Post, $"{f.P}/tasks/{t.GetProperty("id").GetGuid()}/repository-bindings", new
        {
            bindings = new[] { new { repositoryId = foreign, installationId = f.InstallationId, baselineRef = "main", commitSha = refs.GetProperty("commitSha").GetString(), treeSha = refs.GetProperty("treeSha").GetString(), inventory = GovFlow.Inventory() } },
        }, "\"1\"");
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        var text = await r.Content.ReadAsStringAsync();
        Assert.DoesNotContain(refs.GetProperty("commitSha").GetString()!, text, StringComparison.Ordinal);
        Assert.DoesNotContain("OTHER", text, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scenario", "P02-T12")]
    [Trait("Scenario", "P02-T23")]
    public async Task ApprovalCommitsDecisionGrantProjectionsAndAuditAtomically()
    {
        await using var f = await GovFlow.StartAsync();
        var (_, _, proposalId, digest) = await f.ProposalAsync();
        var g = await f.Post($"{f.P}/proposals/{proposalId}/approve", new { proposalDigest = digest, acknowledged = true });
        var grantId = g.GetProperty("id").GetGuid();
        Assert.Equal(digest, g.GetProperty("proposalDigest").GetString());
        Assert.Equal(1, await f.Count("proposal_decisions", $"proposal_id = '{proposalId}'"));
        Assert.Equal(1, await f.Count("execution_grants", $"proposal_id = '{proposalId}'"));
        Assert.Equal(2, await f.Count("grant_scope_entries", $"grant_id = '{grantId}'"));
        Assert.Equal(2, await f.Count("grant_operations", $"grant_id = '{grantId}'"));
        Assert.True(await f.Count("grant_gates", $"grant_id = '{grantId}'") >= 2);
        Assert.Equal(1, await f.Count("audit_events", $"event_type = 'governance.proposal.approve' AND outcome = 'Succeeded' AND project_id = '{f.ProjectId}' AND actor = 'user:{f.Owner.Id}'"));
        Assert.Equal("Approved", (await f.Ok(await f.Client.GetAsync($"{f.P}/proposals/{proposalId}"))).GetProperty("state").GetString());
        Assert.Equal("proposal_decided", await GovFlow.Code(await f.Send(HttpMethod.Post, $"{f.P}/proposals/{proposalId}/approve", new { proposalDigest = digest, acknowledged = true })));
        Assert.Equal(1, await f.Count("audit_events", "event_type = 'governance.proposal.approve' AND outcome <> 'Succeeded'"));

        // Audit details carry no inventory blobs, cookies or keys.
        var details = await f.Db.ScalarAsync<string>("SELECT coalesce(string_agg(coalesce(detail, ''), ' | '), '') FROM sdm.audit_events WHERE event_type LIKE 'governance.%'");
        Assert.DoesNotContain(new string('b', 40), details, StringComparison.Ordinal);
        Assert.DoesNotContain("password", details, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    [Trait("Scenario", "P02-T23")]
    public async Task AuditUnavailablePreventsSuccess()
    {
        await using var f = await GovFlow.StartAsync();
        var (_, _, proposalId, digest) = await f.ProposalAsync();
        await f.Db.ExecAsync("REVOKE INSERT ON sdm.audit_events FROM sdm_app", f.Db.MigratorConnection);
        try
        {
            var r = await f.Send(HttpMethod.Post, $"{f.P}/proposals/{proposalId}/approve", new { proposalDigest = digest, acknowledged = true });
            Assert.False(r.IsSuccessStatusCode);
            Assert.Equal(0, await f.Count("execution_grants"));
            Assert.Equal(0, await f.Count("proposal_decisions"));
            Assert.Equal(0, await f.Count("governance_idempotency", "route_key LIKE '%/approve'"));
        }
        finally
        {
            await f.Db.ExecAsync("GRANT INSERT ON sdm.audit_events TO sdm_app", f.Db.MigratorConnection);
        }
    }

    [Fact]
    [Trait("Scenario", "P02-T13")]
    [Trait("Scenario", "P02-T15")]
    public async Task OnlyRecentMfaOwnersCanApprove()
    {
        await using var f = await GovFlow.StartAsync();
        var (_, _, proposalId, digest) = await f.ProposalAsync();
        var path = $"{f.P}/proposals/{proposalId}/approve";
        var body = new { proposalDigest = digest, acknowledged = true };

        var anonymous = f.Api.NewClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.Send(HttpMethod.Post, path, body, via: anonymous)).StatusCode is var a && a == HttpStatusCode.BadRequest ? HttpStatusCode.Unauthorized : a);

        var noMfa = await f.Api.ProvisionAsync(Roles.Owner, enrolMfa: false);
        await noMfa.SignInAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await f.Send(HttpMethod.Post, path, body, via: noMfa.Client)).StatusCode);

        var auditor = await f.MemberAsync(ProjectRole.Auditor);
        Assert.Equal(HttpStatusCode.Forbidden, (await f.Send(HttpMethod.Post, path, body, via: auditor.Client)).StatusCode);

        var sync = await f.Api.ProvisionAsync(Roles.SyncService, enrolMfa: false);
        var syncLogin = await sync.SignInAsync();
        if (syncLogin.IsSuccessStatusCode)
        {
            Assert.False((await f.Send(HttpMethod.Post, path, body, via: sync.Client)).IsSuccessStatusCode);
        }

        // Body cannot carry identity or role claims.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await f.Send(HttpMethod.Post, path, new { proposalDigest = digest, acknowledged = true, actor = "user:owner", role = "Owner" })).StatusCode);

        // Stale session: older than ten minutes.
        f.Api.Clock.Advance(TimeSpan.FromMinutes(11));
        var stale = await f.Send(HttpMethod.Post, path, body);
        Assert.Equal(HttpStatusCode.Forbidden, stale.StatusCode);
        Assert.Equal("reauthentication_required", await GovFlow.Code(stale));
        Assert.Equal(0, await f.Count("execution_grants"));

        var login = await f.Owner.ReauthenticateAsync();
        Assert.True(login.IsSuccessStatusCode, f.Owner.LastLoginStatus + " " + await login.Content.ReadAsStringAsync());
        await f.Ok(await f.Send(HttpMethod.Post, path, body));
    }

    [Fact]
    [Trait("Scenario", "P02-T14")]
    public async Task StaleOrAlteredProposalsAreDenied()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, _, proposalId, digest) = await f.ProposalAsync();
        var path = $"{f.P}/proposals/{proposalId}/approve";
        Assert.Equal("digest_mismatch", await GovFlow.Code(await f.Send(HttpMethod.Post, path, new { proposalDigest = new string('0', 64), acknowledged = true })));
        Assert.Equal("validation_failed", await GovFlow.Code(await f.Send(HttpMethod.Post, path, new { proposalDigest = digest, acknowledged = false })));

        // Changing the task after submission (Ready → Blocked → Ready increments the version).
        var t = await f.Ok(await f.Client.GetAsync($"{f.P}/tasks/{taskId}"));
        t = await f.Patch($"{f.P}/tasks/{taskId}", new { state = "Blocked", blocker = "Waiting" }, $"\"{t.GetProperty("version").GetString()}\"");
        await f.Patch($"{f.P}/tasks/{taskId}", new { state = "Ready" }, $"\"{t.GetProperty("version").GetString()}\"");
        var stale = await f.Send(HttpMethod.Post, path, new { proposalDigest = digest, acknowledged = true });
        Assert.Equal("proposal_stale", await GovFlow.Code(stale));
        Assert.Equal(0, await f.Count("execution_grants"));
    }

    [Fact]
    [Trait("Scenario", "P02-T16")]
    public async Task ExpiryBoundariesUseServerTime()
    {
        await using var f = await GovFlow.StartAsync();
        var (m, _) = await f.MilestoneAsync();
        var rev = await f.RequirementAsync(m);
        var (taskId, key) = await f.ReadyExecutionTaskAsync(m, rev);
        foreach (var hours in new[] { 0, -1, 169, int.MaxValue })
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await f.Send(HttpMethod.Post, $"{f.P}/proposals", f.ProposalBody("EXP" + Math.Abs(hours % 1000), taskId, key, hours))).StatusCode);
        }

        var p = await f.Post($"{f.P}/proposals", f.ProposalBody("EXP", taskId, key, hours: 1), expected: HttpStatusCode.Created);
        var g = await f.Post($"{f.P}/proposals/{p.GetProperty("id").GetGuid()}/approve", new { proposalDigest = p.GetProperty("proposalDigest").GetString(), acknowledged = true });
        var grantId = g.GetProperty("id").GetGuid();
        var expires = g.GetProperty("expiresAt").GetDateTimeOffset();
        f.Api.Clock.Advance(expires - f.Api.Clock.GetUtcNow() - TimeSpan.FromSeconds(1));
        await f.Db.ExecAsync($"UPDATE sdm.repository_refs SET observed_at = '{f.Api.Clock.GetUtcNow():O}'");
        await f.Owner.ReauthenticateAsync();
        Assert.Equal("PreviewAllowed", (await f.Evaluate(grantId, new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "feature/gov-1" })).GetProperty("decision").GetString());
        f.Api.Clock.Advance(TimeSpan.FromSeconds(1));                                   // exactly at expiry
        var at = await f.Evaluate(grantId, new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "feature/gov-1" });
        Assert.Contains("GRANT_EXPIRED", at.GetProperty("reasonCodes").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal("Expired", (await f.Ok(await f.Client.GetAsync($"{f.P}/grants/{grantId}"))).GetProperty("status").GetString());

        var p2 = await f.Post($"{f.P}/proposals", f.ProposalBody("EXP2", taskId, key, hours: 1), expected: HttpStatusCode.Created);
        f.Api.Clock.Advance(TimeSpan.FromHours(1));
        await f.Owner.ReauthenticateAsync();
        Assert.Equal("proposal_expired", await GovFlow.Code(await f.Send(HttpMethod.Post, $"{f.P}/proposals/{p2.GetProperty("id").GetGuid()}/approve", new { proposalDigest = p2.GetProperty("proposalDigest").GetString(), acknowledged = true })));
        Assert.Equal("Expired", (await f.Ok(await f.Client.GetAsync($"{f.P}/proposals/{p2.GetProperty("id").GetGuid()}"))).GetProperty("state").GetString());
    }

    [Fact]
    [Trait("Scenario", "P02-T17")]
    public async Task RevocationIsIdempotentAndPermanent()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, key, grantId) = await f.GrantAsync();
        var r1 = await f.Post($"{f.P}/grants/{grantId}/revoke", new { reason = "Stop" });
        var r2 = await f.Post($"{f.P}/grants/{grantId}/revoke", new { reason = "Again" });
        Assert.Equal(r1.GetProperty("revocation").GetProperty("revokedAt").GetString(), r2.GetProperty("revocation").GetProperty("revokedAt").GetString());
        Assert.Equal(1, await f.Count("grant_revocations", $"grant_id = '{grantId}'"));
        Assert.Equal(1, await f.Count("execution_grants", $"id = '{grantId}'"));
        var c = await f.Ok(await f.Client.GetAsync($"{f.P}/governance-control"));
        var s = await f.Post($"{f.P}/governance-control/stop", new { reason = "x" }, $"\"{c.GetProperty("version").GetString()}\"");
        await f.Post($"{f.P}/governance-control/resume", new { reason = "y", acknowledged = true }, $"\"{s.GetProperty("version").GetString()}\"");
        Assert.Equal("Revoked", (await f.Ok(await f.Client.GetAsync($"{f.P}/grants/{grantId}"))).GetProperty("status").GetString());
        Assert.Equal("Denied", (await f.Evaluate(grantId, new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "feature/gov-1" })).GetProperty("decision").GetString());
    }

    [Fact]
    [Trait("Scenario", "P02-T25")]
    public async Task AssignmentExportIsCompleteAndScoped()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, _, grantId) = await f.GrantAsync();
        var r = await f.Client.GetAsync($"{f.P}/grants/{grantId}/assignment");
        Assert.True(r.Headers.CacheControl?.NoStore);
        var e = await f.Ok(r);
        var approved = e.GetProperty("approved");
        Assert.Equal(grantId, approved.GetProperty("grantId").GetGuid());
        Assert.Equal("Active", e.GetProperty("status").GetString());
        Assert.Matches("^[0-9a-f]{64}$", e.GetProperty("exportDigest").GetString()!);
        var task = approved.GetProperty("tasks")[0];
        Assert.Equal(taskId, task.GetProperty("id").GetGuid());
        Assert.Equal("AC-1", task.GetProperty("requirements")[0].GetProperty("acceptanceCriteria")[0].GetProperty("code").GetString());
        Assert.Equal(f.MainTree, approved.GetProperty("bindings")[0].GetProperty("treeSha").GetString());
        Assert.Equal(2, approved.GetProperty("scope").GetArrayLength());
        Assert.NotEmpty(approved.GetProperty("prohibitions").EnumerateArray());
        Assert.StartsWith("CURRENT CONTEXT", e.GetProperty("current").GetProperty("label").GetString());
        Assert.False(e.GetProperty("executionAllowed").GetBoolean());
        var text = e.GetRawText();
        Assert.DoesNotContain("password", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(f.Owner.Email, text, StringComparison.OrdinalIgnoreCase);
        Assert.True(await f.Count("audit_events", "event_type = 'governance.assignment.export'") == 1);
    }

    [Fact]
    [Trait("Scenario", "P02-T26")]
    public async Task ArchitectureDecisionChain()
    {
        await using var f = await GovFlow.StartAsync();
        var d1 = await f.Post($"{f.P}/decisions", new { code = "ADR-1", title = "Use PostgreSQL", context = "c", decision = "d", consequences = "q", supersedesId = (Guid?)null }, expected: HttpStatusCode.Created);
        Assert.Equal("stale_revision", await GovFlow.Code(await f.Send(HttpMethod.Post, $"{f.P}/decisions", new { code = "ADR-1", title = "x", context = "c", decision = "d", consequences = "q", supersedesId = (Guid?)null })));
        var d2 = await f.Post($"{f.P}/decisions", new { code = "ADR-1", title = "Use PostgreSQL 16", context = "c", decision = "d2", consequences = "q", supersedesId = d1.GetProperty("id").GetGuid() }, expected: HttpStatusCode.Created);
        Assert.Equal(2, d2.GetProperty("revision").GetInt32());
        Assert.Equal("stale_revision", await GovFlow.Code(await f.Send(HttpMethod.Post, $"{f.P}/decisions", new { code = "ADR-1", title = "fork", context = "c", decision = "d", consequences = "q", supersedesId = d1.GetProperty("id").GetGuid() })));
        var old = await f.Ok(await f.Client.GetAsync($"{f.P}/decisions/{d1.GetProperty("id").GetGuid()}"));
        Assert.Equal("Use PostgreSQL", old.GetProperty("title").GetString());
        Assert.False(old.GetProperty("isLatest").GetBoolean());
        var other = await f.Post("/api/v1/projects", new { code = "OTHER", name = "Other" }, expected: HttpStatusCode.Created);
        var cross = await f.Send(HttpMethod.Post, $"/api/v1/projects/{other.GetProperty("id").GetGuid()}/decisions", new { code = "ADR-1", title = "x", context = "c", decision = "d", consequences = "q", supersedesId = d2.GetProperty("id").GetGuid() });
        Assert.Equal(HttpStatusCode.Conflict, cross.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "P02-T27")]
    public async Task ProgressCountsPersistedPlanningOnly()
    {
        await using var f = await GovFlow.StartAsync();
        var (m, _) = await f.MilestoneAsync();
        var rev = await f.RequirementAsync(m);
        await f.ReadyExecutionTaskAsync(m, rev);
        var p = await f.Post($"{f.P}/tasks", new { milestoneId = m, code = "PLAN-1", title = "Plan", objective = "o", taskType = "Planning" }, expected: HttpStatusCode.Created);
        p = await f.Patch($"{f.P}/tasks/{p.GetProperty("id").GetGuid()}", new { state = "Ready" }, "\"1\"");
        await f.Patch($"{f.P}/tasks/{p.GetProperty("id").GetGuid()}", new { state = "PlanningComplete", completionReference = "docs/plan.md" }, "\"2\"");
        var c = await f.Post($"{f.P}/tasks", new { milestoneId = m, code = "PLAN-2", title = "Cancelled", objective = "o", taskType = "Planning" }, expected: HttpStatusCode.Created);
        await f.Patch($"{f.P}/tasks/{c.GetProperty("id").GetGuid()}", new { state = "Cancelled" }, "\"1\"");
        var progress = await f.Ok(await f.Client.GetAsync($"{f.P}/progress"));
        var tasks = progress.GetProperty("tasks");
        Assert.Equal(1, tasks.GetProperty("planningComplete").GetInt32());
        Assert.Equal(1, tasks.GetProperty("planningTotal").GetInt32());     // cancelled excluded from the denominator
        Assert.Equal(1, tasks.GetProperty("executionTotal").GetInt32());
        Assert.Equal(0, tasks.GetProperty("executionAccepted").GetInt32());
        Assert.Equal(1, tasks.GetProperty("cancelled").GetInt32());
        Assert.StartsWith("unavailable", progress.GetProperty("executionAcceptance").GetString());
        Assert.Equal("Synthetic", progress.GetProperty("providerMode").GetString());
    }

    [Fact]
    [Trait("Scenario", "P02-T37")]
    public async Task IdempotentReplayAndConflict()
    {
        await using var f = await GovFlow.StartAsync();
        var key = f.NextKey();
        var body = new { code = "M1", title = "Milestone", description = "d" };
        var a = await f.Ok(await f.Send(HttpMethod.Post, $"{f.P}/milestones", body, key: key), HttpStatusCode.Created);
        var b = await f.Ok(await f.Send(HttpMethod.Post, $"{f.P}/milestones", body, key: key), HttpStatusCode.Created);
        Assert.Equal(a.GetProperty("id").GetGuid(), b.GetProperty("id").GetGuid());
        Assert.Equal(1, await f.Count("milestones"));
        var conflict = await f.Send(HttpMethod.Post, $"{f.P}/milestones", new { code = "M2", title = "Other", description = "d" }, key: key);
        Assert.Equal("idempotency_conflict", await GovFlow.Code(conflict));
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await f.Client.PostAsync($"{f.P}/milestones", body)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await f.Send(HttpMethod.Post, $"{f.P}/milestones", body, key: "bad key!")).StatusCode);

        // Another owner using the same key gets an independent (non-replayed) result.
        var other = await f.Api.ProvisionAsync(Roles.Owner, enrolMfa: true);
        var c = await f.Send(HttpMethod.Post, $"{f.P}/milestones", body, key: key, via: other.Client);
        Assert.Equal("duplicate_code", await GovFlow.Code(c));
    }

    [Fact]
    [Trait("Scenario", "P02-T43")]
    public async Task PayloadLimitsAndPreviewRateLimit()
    {
        await using var f = await GovFlow.StartAsync();
        var big = new StringContent("{\"code\":\"M1\",\"title\":\"" + new string('x', GovernanceJson.MaxBodyBytes) + "\"}", Encoding.UTF8, "application/json");
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{f.P}/milestones") { Content = big };
        req.Headers.Add("X-XSRF-TOKEN", await f.Client.CsrfAsync());
        req.Headers.Add("Idempotency-Key", f.NextKey());
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await f.Client.Http.SendAsync(req)).StatusCode);

        async Task<HttpStatusCode> Raw(string json, string type = "application/json")
        {
            using var r = new HttpRequestMessage(HttpMethod.Post, $"{f.P}/milestones") { Content = new StringContent(json, Encoding.UTF8, type) };
            r.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(type);
            r.Headers.Add("X-XSRF-TOKEN", await f.Client.CsrfAsync());
            r.Headers.Add("Idempotency-Key", f.NextKey());
            return (await f.Client.Http.SendAsync(r)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.UnprocessableEntity, await Raw("{\"code\":\"M1\",\"code\":\"M2\",\"title\":\"t\"}"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await Raw("{\"code\":\"M1\",\"title\":\"t\",\"extra\":1}"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await Raw("{\"code\":\"M1\",\"title\":\"t\""));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, await Raw(string.Concat(Enumerable.Repeat("[", 40)) + string.Concat(Enumerable.Repeat("]", 40))));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, await Raw("code=M1", "application/x-www-form-urlencoded"));

        var (taskId, key, grantId) = await f.GrantAsync();
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < GovernanceApprovalService.PreviewsPerMinute + 1; i++)
        {
            statuses.Add((await f.Send(HttpMethod.Post, $"{f.P}/grants/{grantId}/evaluate", new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "feature/gov-1" })).StatusCode);
        }

        Assert.Equal(GovernanceApprovalService.PreviewsPerMinute, statuses.Count(s => s == HttpStatusCode.OK));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[^1]);
    }

    [Fact]
    [Trait("Scenario", "P02-T44")]
    public async Task StrictOptimisticConcurrency()
    {
        await using var f = await GovFlow.StartAsync();
        var (id, version) = await f.MilestoneAsync(activate: false);
        var path = $"{f.P}/milestones/{id}";
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await f.Send(HttpMethod.Patch, path, new { title = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await f.Send(HttpMethod.Patch, path, new { title = "x" }, "W/1")).StatusCode);
        await f.Patch(path, new { title = "First" }, $"\"{version}\"");
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await f.Send(HttpMethod.Patch, path, new { title = "Lost update" }, $"\"{version}\"")).StatusCode);
        Assert.Equal("First", (await f.Ok(await f.Client.GetAsync(path))).GetProperty("title").GetString());
        Assert.True(await f.Count("audit_events", "event_type = 'governance.milestone.update' AND outcome <> 'Succeeded'") >= 1);
    }

    [Fact]
    [Trait("Scenario", "P02-T45")]
    [Trait("Scenario", "P02-T46")]
    public async Task ScopedReadsAndRoleIsolation()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, _, grantId) = await f.GrantAsync();
        var h = await f.Post($"{f.P}/handoffs", new { taskId, grantId, summary = "s", nextAction = "n", evidenceReferences = Array.Empty<object>() }, expected: HttpStatusCode.Created);
        var observer = await f.MemberAsync(ProjectRole.Observer);
        var o = observer.Client;
        Assert.Equal(HttpStatusCode.OK, (await o.GetAsync($"{f.P}/milestones")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await o.GetAsync($"{f.P}/tasks")).StatusCode);
        var task = await f.Ok(await o.GetAsync($"{f.P}/tasks/{taskId}"));
        Assert.Equal(JsonValueKind.Null, task.GetProperty("repositoryBindings").ValueKind);
        var progress = await f.Ok(await o.GetAsync($"{f.P}/progress"));
        Assert.True(progress.GetProperty("redacted").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await o.GetAsync($"{f.P}/proposals")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await o.GetAsync($"{f.P}/grants/{grantId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await o.GetAsync($"{f.P}/grants/{grantId}/assignment")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await o.GetAsync($"{f.P}/handoffs/{h.GetProperty("id").GetGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await f.Send(HttpMethod.Post, $"{f.P}/milestones", new { code = "OBS", title = "x" }, via: o)).StatusCode);

        var auditor = await f.MemberAsync(ProjectRole.Auditor);
        Assert.Equal(HttpStatusCode.OK, (await auditor.Client.GetAsync($"{f.P}/grants/{grantId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await auditor.Client.GetAsync($"{f.P}/handoffs/{h.GetProperty("id").GetGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await auditor.Client.GetAsync($"{f.P}/grants/{grantId}/assignment")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await f.Send(HttpMethod.Post, $"{f.P}/grants/{grantId}/evaluate", new { taskId, operation = "LocalImplement" }, via: auditor.Client)).StatusCode);

        // Foreign and missing projects look identical (404), and cursors cannot be replayed into another scope.
        var other = await f.Post("/api/v1/projects", new { code = "OTHER", name = "Other" }, expected: HttpStatusCode.Created);
        var otherP = $"/api/v1/projects/{other.GetProperty("id").GetGuid()}";
        Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"{otherP}/milestones")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await o.GetAsync($"/api/v1/projects/{Guid.NewGuid()}/milestones")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await f.Client.GetAsync($"{otherP}/grants/{grantId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await f.Client.GetAsync($"{otherP}/tasks/{taskId}")).StatusCode);
        await f.MilestoneAsync("M2");
        var page = await f.Ok(await f.Client.GetAsync($"{f.P}/milestones?limit=1"));
        var cursor = page.GetProperty("nextCursor").GetString();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await f.Client.GetAsync($"{otherP}/milestones?cursor={Uri.EscapeDataString(cursor!)}")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await f.Client.GetAsync($"{f.P}/tasks?state=ready")).StatusCode);
    }

    [Fact]
    [Trait("Scenario", "P02-T47")]
    public async Task RiskLifecycleThroughTheApi()
    {
        await using var f = await GovFlow.StartAsync();
        var r = await f.Post($"{f.P}/risks", new { code = "R-1", taskId = (Guid?)null, title = "Drift", description = "d", likelihood = 3, impact = 4, treatment = "t", ownerId = f.Owner.Id, dueAt = (DateTimeOffset?)null }, expected: HttpStatusCode.Created);
        Assert.Equal(12, r.GetProperty("score").GetInt32());
        Assert.Equal("Open", r.GetProperty("state").GetString());
        var id = r.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await f.Send(HttpMethod.Patch, $"{f.P}/risks/{id}", new { state = "Accepted" }, "\"1\"")).StatusCode);
        var a = await f.Patch($"{f.P}/risks/{id}", new { state = "Accepted", dispositionReason = "Synthetic only." }, "\"1\"");
        Assert.Equal("2", a.GetProperty("version").GetString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await f.Send(HttpMethod.Post, $"{f.P}/risks", new { code = "R-2", title = "x", description = "d", likelihood = 1, impact = 1, treatment = "t", ownerId = Guid.NewGuid() })).StatusCode);
        var (taskId, key, grantId) = await f.GrantAsync();
        Assert.Equal("PreviewAllowed", (await f.Evaluate(grantId, new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "feature/gov-1" })).GetProperty("decision").GetString());
        Assert.Equal("Denied", (await f.Evaluate(grantId, new { taskId, operation = "FeaturePublish", bindingKey = key, targetRef = "feature/gov-1" })).GetProperty("decision").GetString());
    }

    [Fact]
    [Trait("Scenario", "P02-T48")]
    [Trait("Scenario", "P02-T49")]
    public async Task HandoffCheckpointsAndInertHostileText()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, _, grantId) = await f.GrantAsync();
        var hostile = "<img src=x onerror=alert(1)> =cmd|' /C calc'!A0 `curl evil` ```";
        var h = await f.Post($"{f.P}/handoffs", new { taskId, grantId, summary = hostile, nextAction = "Review", evidenceReferences = new[] { new { label = "CI", reference = "https://example.test/run/1", digest = (string?)null } } }, expected: HttpStatusCode.Created);
        Assert.False(h.GetProperty("evidenceVerified").GetBoolean());
        Assert.Equal(hostile, h.GetProperty("summary").GetString());
        var raw = await (await f.Client.GetAsync($"{f.P}/handoffs/{h.GetProperty("id").GetGuid()}")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("<img", raw, StringComparison.Ordinal);          // JSON-escaped on the wire
        var export = await f.Ok(await f.Client.GetAsync($"{f.P}/handoffs/{h.GetProperty("id").GetGuid()}/export"));
        Assert.Equal("PLANNING EXPORT — NOT AN EXECUTION AUTHORIZATION", export.GetProperty("banner").GetString());
        Assert.False(export.GetProperty("executionAllowed").GetBoolean());
        Assert.Equal(h.GetProperty("snapshotDigest").GetString(), export.GetProperty("handoff").GetProperty("snapshotDigest").GetString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await f.Send(HttpMethod.Post, $"{f.P}/handoffs", new { summary = "s", nextAction = "n", evidenceReferences = new[] { new { label = "x", reference = "file:///etc/shadow", digest = (string?)null } } })).StatusCode);
        var other = await f.Post("/api/v1/projects", new { code = "OTHER", name = "Other" }, expected: HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await f.Send(HttpMethod.Post, $"/api/v1/projects/{other.GetProperty("id").GetGuid()}/handoffs", new { grantId, summary = "s", nextAction = "n", evidenceReferences = Array.Empty<object>() })).StatusCode);
    }

    // ================================================================== SDM-P02-R01 (F02, F03, F04 exports)

    /// <summary>Independent recomputation (does not call the service): SDM-CANON-1 over the response minus exportDigest.</summary>
    public static string IndependentDigest(string json, string kind)
    {
        using var doc = JsonDocument.Parse(json);
        var sb = new StringBuilder();
        void Write(JsonElement e)
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.Object:
                    sb.Append('{');
                    var first = true;
                    foreach (var p in e.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                    {
                        if (!first)
                        {
                            sb.Append(',');
                        }

                        first = false;
                        sb.Append(JsonSerializer.Serialize(p.Name, Relaxed)).Append(':');
                        Write(p.Value);
                    }

                    sb.Append('}');
                    break;
                case JsonValueKind.Array:
                    sb.Append('[');
                    var i = 0;
                    foreach (var x in e.EnumerateArray())
                    {
                        if (i++ > 0)
                        {
                            sb.Append(',');
                        }

                        Write(x);
                    }

                    sb.Append(']');
                    break;
                case JsonValueKind.String:
                    // SDM-CANON-2: string values NFC (property names verbatim), relaxed escaping.
                    sb.Append(JsonSerializer.Serialize(e.GetString()!.Normalize(NormalizationForm.FormC), Relaxed));
                    break;
                case JsonValueKind.Number:
                    sb.Append(e.GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture));
                    break;
                case JsonValueKind.True:
                    sb.Append("true");
                    break;
                case JsonValueKind.False:
                    sb.Append("false");
                    break;
                default:
                    sb.Append("null");
                    break;
            }
        }

        sb.Append('{');
        var firstTop = true;
        foreach (var p in doc.RootElement.EnumerateObject().Where(p => p.Name != "exportDigest").OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            if (!firstTop)
            {
                sb.Append(',');
            }

            firstTop = false;
            sb.Append(JsonSerializer.Serialize(p.Name, Relaxed)).Append(':');
            Write(p.Value);
        }

        sb.Append('}');
        var bytes = Encoding.UTF8.GetBytes($"SDM:{kind}:v1\n" + sb);
        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
    }

    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static async Task<(JsonElement Json, string Raw, int Bytes)> ExportAsync(GovFlow f, string path)
    {
        var r = await f.Client.GetAsync(path);
        var bytes = await r.Content.ReadAsByteArrayAsync();
        var raw = Encoding.UTF8.GetString(bytes);
        Assert.True(r.StatusCode == HttpStatusCode.OK, raw);
        return (JsonDocument.Parse(raw).RootElement.Clone(), raw, bytes.Length);
    }

    [Fact]
    [Trait("Scenario", "P02-R01-T03")]
    [Trait("Scenario", "P02-R01-T04")]
    [Trait("Scenario", "P02-R01-T05")]
    [Trait("Scenario", "P02-R01-T06")]
    public async Task ApprovedAssignmentIsImmutableAgainstLaterEdits()
    {
        await using var f = await GovFlow.StartAsync();
        var (m, _) = await f.MilestoneAsync();
        var r1 = await f.Post($"{f.P}/milestones/{m}/requirements", new { code = "REQ-1", title = "Approved title", body = "Approved body", acceptanceCriteria = new[] { new { code = "AC-1", text = "Approved criterion" } } }, expected: HttpStatusCode.Created);
        var plan = await f.Post($"{f.P}/tasks", new { milestoneId = m, code = "PLAN-1", title = "Prerequisite", objective = "o", taskType = "Planning" }, expected: HttpStatusCode.Created);
        var (taskId, key) = await f.ReadyExecutionTaskAsync(m, r1.GetProperty("id").GetGuid(), "T-1");
        // Add the planning prerequisite (Ready → Draft → edge → Ready), complete it, then propose.
        var t = await f.Ok(await f.Client.GetAsync($"{f.P}/tasks/{taskId}"));
        t = await f.Patch($"{f.P}/tasks/{taskId}", new { state = "Draft" }, $"\"{t.GetProperty("version").GetString()}\"");
        t = await f.Post($"{f.P}/tasks/{taskId}/dependencies", new { prerequisiteId = plan.GetProperty("id").GetGuid() }, $"\"{t.GetProperty("version").GetString()}\"");
        await f.Patch($"{f.P}/tasks/{taskId}", new { state = "Ready" }, $"\"{t.GetProperty("version").GetString()}\"");
        var pv = await f.Patch($"{f.P}/tasks/{plan.GetProperty("id").GetGuid()}", new { state = "Ready" }, "\"1\"");
        await f.Patch($"{f.P}/tasks/{plan.GetProperty("id").GetGuid()}", new { state = "PlanningComplete", completionReference = "docs/plan.md" }, $"\"{pv.GetProperty("version").GetString()}\"");
        var p = await f.Post($"{f.P}/proposals", f.ProposalBody("IMM", taskId, key), expected: HttpStatusCode.Created);
        var g = await f.Post($"{f.P}/proposals/{p.GetProperty("id").GetGuid()}/approve", new { proposalDigest = p.GetProperty("proposalDigest").GetString(), acknowledged = true });
        var gid = g.GetProperty("id").GetGuid();
        var (before, _, _) = await ExportAsync(f, $"{f.P}/grants/{gid}/assignment");
        var approvedBefore = before.GetProperty("approved").GetRawText();

        // Complete approved content before any edit.
        var approvedTask = before.GetProperty("approved").GetProperty("tasks")[0];
        Assert.Equal("Task T-1", approvedTask.GetProperty("title").GetString());
        Assert.Equal("Implement the governance change.", approvedTask.GetProperty("objective").GetString());
        var approvedReq = approvedTask.GetProperty("requirements")[0];
        Assert.Equal(1, approvedReq.GetProperty("revision").GetInt32());
        Assert.Equal("Approved body", approvedReq.GetProperty("body").GetString());
        var crit = approvedReq.GetProperty("acceptanceCriteria")[0];
        Assert.Equal("AC-1", crit.GetProperty("code").GetString());
        Assert.Equal("Approved criterion", crit.GetProperty("text").GetString());

        // Complete inventory with dispositions; protection derived from the immutable scope.
        var binding = before.GetProperty("approved").GetProperty("bindings")[0];
        Assert.Equal(3, binding.GetProperty("inventoryCount").GetInt32());
        var approvedRepo = binding.GetProperty("repositoryId").GetGuid();
        var approvedCommit = binding.GetProperty("commitSha").GetString();
        var approvedTree = binding.GetProperty("treeSha").GetString();
        Assert.Equal(new[] { "README.md", "scripts/run.sh", "src/app.cs" }, binding.GetProperty("inventory").EnumerateArray().Select(x => x.GetProperty("path").GetString()).ToArray());
        Assert.All(binding.GetProperty("inventory").EnumerateArray(), x => { Assert.Matches("^[0-9a-f]{40}$", x.GetProperty("blob").GetString()!); Assert.Matches("^1007[0-9]{2}$|^100644$", x.GetProperty("mode").GetString()!); });
        Assert.Equal(new[] { "README.md", "scripts/run.sh" }, binding.GetProperty("protectedPaths").EnumerateArray().Select(x => x.GetString()).ToArray());
        var inv = binding.GetProperty("inventory").EnumerateArray().ToDictionary(x => x.GetProperty("path").GetString()!, x => x);
        Assert.Equal("InScope:Modify", inv["src/app.cs"].GetProperty("disposition").GetString());
        Assert.Equal("Protected:OutsideScope", inv["README.md"].GetProperty("disposition").GetString());
        Assert.Equal(new string('c', 40), inv["scripts/run.sh"].GetProperty("blob").GetString());
        Assert.Equal("100755", inv["scripts/run.sh"].GetProperty("mode").GetString());
        Assert.Contains("README.md", binding.GetProperty("protectedPaths").EnumerateArray().Select(x => x.GetString()));
        Assert.Contains("not independently verified", binding.GetProperty("inventoryAssurance").GetString());
        var prereq = before.GetProperty("approved").GetProperty("tasks")[0].GetProperty("prerequisites")[0];
        Assert.Equal("PLAN-1", prereq.GetProperty("code").GetString());
        Assert.Equal("PlanningComplete", prereq.GetProperty("stateAtApproval").GetString());

        // Mutate everything mutable after approval.
        t = await f.Ok(await f.Client.GetAsync($"{f.P}/tasks/{taskId}"));
        t = await f.Patch($"{f.P}/tasks/{taskId}", new { state = "Draft" }, $"\"{t.GetProperty("version").GetString()}\"");
        t = await f.Patch($"{f.P}/tasks/{taskId}", new { title = "EDITED title", objective = "EDITED objective" }, $"\"{t.GetProperty("version").GetString()}\"");
        // Rebind to a different accessible repository (different repository id, ref, commit and tree) with another inventory.
        var otherRepo = (await f.Ok(await f.Client.GetAsync("/api/v1/repositories"))).GetProperty("items").EnumerateArray()
            .First(r => r.GetProperty("accessState").GetString() == "Accessible" && r.GetProperty("id").GetGuid() != f.RepositoryId);
        var otherId = otherRepo.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await f.Client.PostAsync($"{f.P}/repositories", new { repositoryId = otherId })).StatusCode);
        var otherRef = (await f.Ok(await f.Client.GetAsync($"/api/v1/repositories/{otherId}/refs"))).EnumerateArray().First(x => x.GetProperty("treeSha").ValueKind == JsonValueKind.String);
        var rebound = await f.Post($"{f.P}/tasks/{taskId}/repository-bindings", new
        {
            bindings = new[] { new { repositoryId = otherId, installationId = f.InstallationId, baselineRef = otherRef.GetProperty("name").GetString(), commitSha = otherRef.GetProperty("commitSha").GetString(), treeSha = otherRef.GetProperty("treeSha").GetString(),
                inventory = new object[] { new { path = "other.txt", blob = new string('e', 40), mode = "100644" } } } },
        }, $"\"{t.GetProperty("version").GetString()}\"");
        Assert.Equal(otherId, rebound.GetProperty("repositoryBindings")[0].GetProperty("repositoryId").GetGuid());   // the rebinding took effect
        Assert.NotEqual(approvedCommit, otherRef.GetProperty("commitSha").GetString());
        // A completed planning prerequisite is terminal (cannot change); current context reads its live row separately.
        await f.Post($"{f.P}/requirements/{r1.GetProperty("requirementId").GetGuid()}/revisions", new { expectedLatestRevision = 1, title = "EDITED", body = "EDITED body", acceptanceCriteria = new[] { new { code = "AC-9", text = "x" } } }, expected: HttpStatusCode.Created);

        var (after, raw, _) = await ExportAsync(f, $"{f.P}/grants/{gid}/assignment");
        Assert.Equal(approvedBefore, after.GetProperty("approved").GetRawText());       // byte-identical approved section
        Assert.DoesNotContain("EDITED", after.GetProperty("approved").GetRawText(), StringComparison.Ordinal);
        Assert.Equal("Approved title", after.GetProperty("approved").GetProperty("tasks")[0].GetProperty("requirements")[0].GetProperty("title").GetString());
        Assert.StartsWith("STALE/HISTORICAL", after.GetProperty("banner").GetString());
        var afterBinding = after.GetProperty("approved").GetProperty("bindings")[0];
        Assert.Equal(approvedRepo, afterBinding.GetProperty("repositoryId").GetGuid());
        Assert.Equal(approvedCommit, afterBinding.GetProperty("commitSha").GetString());
        Assert.Equal(approvedTree, afterBinding.GetProperty("treeSha").GetString());
        Assert.Equal("main", afterBinding.GetProperty("refName").GetString());
        Assert.DoesNotContain("other.txt", after.GetProperty("approved").GetRawText(), StringComparison.Ordinal);
        var afterPrereq = after.GetProperty("approved").GetProperty("tasks")[0].GetProperty("prerequisites")[0];
        Assert.Equal("PlanningComplete", afterPrereq.GetProperty("stateAtApproval").GetString());
        Assert.Equal("3", afterPrereq.GetProperty("versionAtApproval").GetString());
        var current = after.GetProperty("current");
        Assert.Equal("PLAN-1", current.GetProperty("prerequisites")[0].GetProperty("code").GetString());
        Assert.Equal("PlanningComplete", current.GetProperty("prerequisites")[0].GetProperty("state").GetString());
        Assert.False(current.GetProperty("prerequisites")[0].GetProperty("changedSinceApproval").GetBoolean());
        Assert.Equal(1, after.GetProperty("approved").GetProperty("tasks")[0].GetProperty("requirements")[0].GetProperty("revision").GetInt32());
        Assert.True(current.GetProperty("tasks")[0].GetProperty("changedSinceApproval").GetBoolean());
        Assert.Equal("Draft", current.GetProperty("tasks")[0].GetProperty("state").GetString());
        Assert.Equal(IndependentDigest(raw, "assignment-export"), after.GetProperty("exportDigest").GetString());
    }

    [Fact]
    [Trait("Scenario", "P02-R01-T09")]
    [Trait("Scenario", "P02-R01-T10")]
    [Trait("Scenario", "P02-R01-T14")]
    public async Task ExportDigestsCoverTheCompletePayload()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, _, gid) = await f.GrantAsync();
        var h = await f.Post($"{f.P}/handoffs", new { taskId, grantId = gid, summary = "Résumé — naïve ✓ 漢字 😀", nextAction = "n", evidenceReferences = new[] { new { label = "L", reference = "https://example.test/x", digest = (string?)null } } }, expected: HttpStatusCode.Created);
        foreach (var (path, kind) in new[] { ($"{f.P}/grants/{gid}/assignment", "assignment-export"), ($"{f.P}/handoffs/{h.GetProperty("id").GetGuid()}/export", "handoff-export") })
        {
            var (json, raw, _) = await ExportAsync(f, path);
            var digest = json.GetProperty("exportDigest").GetString()!;
            Assert.Equal(digest, IndependentDigest(raw, kind));
            Assert.False(json.GetProperty("executionAllowed").GetBoolean());
            Assert.Contains("not a signature", json.GetProperty("digestAlgorithm").GetString(), StringComparison.Ordinal);

            // Every field class changes the digest: top-level scalars, banner, timestamp, nested approved/current/handoff text, arrays, nulls, booleans.
            var node = System.Text.Json.Nodes.JsonNode.Parse(raw)!.AsObject();
            var mutations = new List<Action<System.Text.Json.Nodes.JsonObject>>
            {
                o => o["banner"] = "x", o => o["exportedAt"] = "2000-01-01T00:00:00.0000000Z", o => o["schemaVersion"] = 3, o => o["executionAllowed"] = true,
                o => o["provenance"]!["inventoryAssurance"] = "Verified", o => o["current"]!["label"] = "y", o => o.Remove("current"),
                o => o["digestAlgorithm"] = "none",
            };
            if (kind == "assignment-export")
            {
                mutations.Add(o => o["approved"]!["tasks"]![0]!["title"] = "changed");
                mutations.Add(o => o["approved"]!["bindings"]![0]!["inventory"]!.AsArray().RemoveAt(0));
                mutations.Add(o => o["approved"]!["scope"]![0]!["allowedMode"] = "100755");
                mutations.Add(o => o["current"]!["nextCheckpoint"] = "now");
                mutations.Add(o => o["approved"]!["prohibitions"]!.AsArray().Add("extra"));
            }
            else
            {
                mutations.Add(o => o["handoff"]!["summary"] = "Resume");
                mutations.Add(o => o["handoff"]!["evidenceReferences"]![0]!["digest"] = new string('a', 64));
                mutations.Add(o => o["current"]!["grantStatus"] = null);
                mutations.Add(o => o["projectCode"] = "OTHER");
            }

            foreach (var mutate in mutations)
            {
                var copy = System.Text.Json.Nodes.JsonNode.Parse(raw)!.AsObject();
                mutate(copy);
                Assert.NotEqual(digest, IndependentDigest(copy.ToJsonString(), kind));
            }

            // The digest itself is excluded: changing only exportDigest keeps the recomputed value.
            node["exportDigest"] = "0";
            Assert.Equal(digest, IndependentDigest(node.ToJsonString(), kind));
            Assert.DoesNotContain(f.Owner.Email, raw, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(f.Owner.Password, raw, StringComparison.Ordinal);
            Assert.DoesNotContain("password", raw, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("token", raw, StringComparison.OrdinalIgnoreCase);
            Assert.All(f.Owner.RecoveryCodes, code => Assert.DoesNotContain(code, raw, StringComparison.Ordinal));
        }

        // Server-side differential: changing only current metadata (revocation) changes the server digest, which still recomputes.
        var (a1, raw1, _) = await ExportAsync(f, $"{f.P}/grants/{gid}/assignment");
        await f.Post($"{f.P}/handoffs", new { taskId, grantId = gid, summary = "second", nextAction = "differs", evidenceReferences = Array.Empty<object>() }, expected: HttpStatusCode.Created);
        var (a2, raw2, _) = await ExportAsync(f, $"{f.P}/grants/{gid}/assignment");
        Assert.NotEqual(a1.GetProperty("exportDigest").GetString(), a2.GetProperty("exportDigest").GetString());
        Assert.Equal(a1.GetProperty("approved").GetRawText(), a2.GetProperty("approved").GetRawText());
        Assert.Equal(a2.GetProperty("exportDigest").GetString(), IndependentDigest(raw2, "assignment-export"));
        Assert.Equal(a1.GetProperty("exportDigest").GetString(), IndependentDigest(raw1, "assignment-export"));

        // Scope: other project's path, observer, auditor and anonymous cannot export.
        var observer = await f.MemberAsync(ProjectRole.Observer);
        Assert.Equal(HttpStatusCode.Forbidden, (await observer.Client.GetAsync($"{f.P}/grants/{gid}/assignment")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await observer.Client.GetAsync($"{f.P}/handoffs/{h.GetProperty("id").GetGuid()}/export")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await f.Api.NewClient().GetAsync($"{f.P}/grants/{gid}/assignment")).StatusCode);
        var other = await f.Post("/api/v1/projects", new { code = "OTHER", name = "Other" }, expected: HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.NotFound, (await f.Client.GetAsync($"/api/v1/projects/{other.GetProperty("id").GetGuid()}/grants/{gid}/assignment")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await f.Client.GetAsync($"/api/v1/projects/{other.GetProperty("id").GetGuid()}/handoffs/{h.GetProperty("id").GetGuid()}/export")).StatusCode);
        var auditor = await f.MemberAsync(ProjectRole.Auditor);
        Assert.Equal(HttpStatusCode.Forbidden, (await auditor.Client.GetAsync($"{f.P}/grants/{gid}/assignment")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await auditor.Client.GetAsync($"{f.P}/handoffs/{h.GetProperty("id").GetGuid()}/export")).StatusCode);
        await f.Post($"{f.P}/grants/{gid}/revoke", new { reason = "r" });
        var (stale, _, _) = await ExportAsync(f, $"{f.P}/grants/{gid}/assignment");
        Assert.StartsWith("STALE/HISTORICAL — DO NOT EXECUTE", stale.GetProperty("banner").GetString());
        Assert.False(stale.GetProperty("approved").GetProperty("executionAllowed").GetBoolean());
        var (staleHandoff, _, _) = await ExportAsync(f, $"{f.P}/handoffs/{h.GetProperty("id").GetGuid()}/export");
        Assert.StartsWith("STALE/HISTORICAL — DO NOT EXECUTE", staleHandoff.GetProperty("banner").GetString());   // SEC-1
        Assert.Equal("Revoked", staleHandoff.GetProperty("current").GetProperty("grantStatus").GetString());
    }

    public sealed class LimitHolder
    {
        public int Max { get; set; } = GovernanceJson.MaxBodyBytes;
    }

    [Fact]
    [Trait("Scenario", "P02-R01-T12")]
    [Trait("Scenario", "P02-R01-T13")]
    public async Task ExportByteCapAppliesToTheFinalBody()
    {
        var holder = new LimitHolder();
        await using var f = await GovFlow.StartAsync(services: s => s.AddScoped(_ => new GovernanceExportLimits(holder.Max)));
        var (taskId, _, gid) = await f.GrantAsync();
        var summary = string.Concat(Enumerable.Repeat("€😀漢", 3000));                 // multibyte and surrogate pairs
        var h = await f.Post($"{f.P}/handoffs", new { taskId, grantId = gid, summary, nextAction = "Next ✓", evidenceReferences = Array.Empty<object>() }, expected: HttpStatusCode.Created);
        foreach (var path in new[] { $"{f.P}/grants/{gid}/assignment", $"{f.P}/handoffs/{h.GetProperty("id").GetGuid()}/export" })
        {
            var (_, rawText, size) = await ExportAsync(f, path);
            if (path.EndsWith("/export", StringComparison.Ordinal))
            {
                Assert.Equal(summary, JsonDocument.Parse(rawText).RootElement.GetProperty("handoff").GetProperty("summary").GetString());
                // The cap is measured on the final UTF-8 body; non-ASCII input is \u-escaped, so every escape costs 6 bytes per char of input.
                Assert.Equal(System.Text.Encoding.UTF8.GetByteCount(rawText), size);
                Assert.Contains("\\u", rawText, StringComparison.Ordinal);
            }
            var successAudits = await f.Count("audit_events", "event_type IN ('governance.assignment.export', 'governance.handoff.export') AND outcome = 'Succeeded'");
            holder.Max = size;                                                         // exactly at the limit: allowed
            var (_, _, again) = await ExportAsync(f, path);
            Assert.Equal(size, again);
            holder.Max = size - 1;                                                     // one byte over: rejected, nothing returned
            var r = await f.Client.GetAsync(path);
            var body = await r.Content.ReadAsStringAsync();
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
            Assert.Equal("export_too_large", (JsonDocument.Parse(body).RootElement.GetProperty("code").GetString()));
            Assert.DoesNotContain("exportDigest", body, StringComparison.Ordinal);
            Assert.True(body.Length < 1024, body.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));   // no partial payload
            Assert.DoesNotContain("summary", body, StringComparison.Ordinal);
            Assert.Equal(successAudits + 1, await f.Count("audit_events", "event_type IN ('governance.assignment.export', 'governance.handoff.export') AND outcome = 'Succeeded'"));
            Assert.True(await f.Count("audit_events", "detail LIKE '422 export_too_large%' AND outcome = 'Denied'") >= 1);
            holder.Max = GovernanceJson.MaxBodyBytes;
        }

        Assert.Equal(1048576, new GovernanceExportLimits().MaxBodyBytes);
    }
}
