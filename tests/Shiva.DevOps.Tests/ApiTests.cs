using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Application;
using Shiva.DevOps.Infrastructure;

namespace Shiva.DevOps.Tests;

/// <summary>The 18 API routes, response contracts and Problem Details codes through the real pipeline.</summary>
[Collection("database")]
public sealed class ApiTests
{
    private sealed class Context : IAsyncDisposable
    {
        public required TestDatabase Db { get; init; }
        public required ApiFactory Api { get; init; }
        public required TestUser Owner { get; init; }
        public required ServiceHarness Worker { get; init; }
        public required Guid InstallationId { get; init; }

        public async ValueTask DisposeAsync()
        {
            await Worker.DisposeAsync();
            Api.Dispose();
            await Db.DisposeAsync();
        }
    }

    private static async Task<Context> StartAsync(bool synced = true)
    {
        var db = await TestDatabase.CreateAsync();
        var clock = new TestClock();
        var api = new ApiFactory(db, clock);
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: true);
        var worker = new ServiceHarness(db, clock);
        var installation = await worker.SeedInstallationAsync();
        var ctx = new Context { Db = db, Api = api, Owner = owner, Worker = worker, InstallationId = installation.Id };
        if (synced)
        {
            var accepted = await owner.Client.PostAsync($"/api/v1/installations/{installation.Id}/sync", null, new Dictionary<string, string> { ["Idempotency-Key"] = "api-initial-sync-1" });
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
            Assert.True(await worker.Worker.RunOnceAsync(CancellationToken.None));
        }

        return ctx;
    }

    [Fact]
    [Trait("Scenario", "P01-T10")]
    public async Task AllEighteenRoutesRespondForTheOwner()
    {
        await using var c = await StartAsync();
        var client = c.Owner.Client;

        var me = await client.JsonAsync("/api/v1/me");                                                         // 1
        Assert.Contains("Owner", me.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        var created = await client.PostAsync("/api/v1/projects", new { code = "ROUTES", name = "Routes" });     // 2
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("\"1\"", created.Headers.ETag!.Tag);
        var projectId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Single((await client.JsonAsync("/api/v1/projects")).GetProperty("items").EnumerateArray());    // 3
        Assert.Equal("ROUTES", (await client.JsonAsync($"/api/v1/projects/{projectId}")).GetProperty("code").GetString()); // 4
        var patch = await client.PatchAsync($"/api/v1/projects/{projectId}", new { name = "Routes 2" }, new Dictionary<string, string> { ["If-Match"] = "\"1\"" }); // 5
        Assert.Equal(HttpStatusCode.OK, patch.StatusCode);
        var repos = await client.JsonAsync("/api/v1/repositories");                                            // 6
        var repo = repos.GetProperty("items")[0];
        var repoId = repo.GetProperty("id").GetGuid();
        Assert.Equal(JsonValueKind.String, repo.GetProperty("externalId").ValueKind);                          // bigint-safe for JavaScript
        Assert.Equal("Synthetic", repo.GetProperty("observation").GetProperty("providerMode").GetString());
        Assert.Equal(repoId, (await client.JsonAsync($"/api/v1/repositories/{repoId}")).GetProperty("id").GetGuid()); // 7
        Assert.Equal(2, (await client.JsonAsync($"/api/v1/repositories/{repoId}/refs")).GetArrayLength());     // 8
        Assert.Equal(2, (await client.JsonAsync($"/api/v1/repositories/{repoId}/pull-requests")).GetArrayLength()); // 9
        Assert.Equal(3, (await client.JsonAsync($"/api/v1/repositories/{repoId}/pipelines")).GetArrayLength()); // 10
        var installations = await client.JsonAsync("/api/v1/installations");                                   // 11
        Assert.Equal("Succeeded", installations[0].GetProperty("lastJob").GetProperty("state").GetString());
        var sync = await client.PostAsync($"/api/v1/installations/{c.InstallationId}/sync", null, new Dictionary<string, string> { ["Idempotency-Key"] = "api-second-sync-1" }); // 12
        Assert.Equal(HttpStatusCode.Accepted, sync.StatusCode);
        var accepted = await sync.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Synthetic", accepted.GetProperty("providerMode").GetString());
        Assert.Equal(accepted.GetProperty("statusUrl").GetString(), sync.Headers.Location!.OriginalString);
        Assert.Equal("Queued", (await client.JsonAsync(accepted.GetProperty("statusUrl").GetString()!)).GetProperty("state").GetString()); // 13
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsync($"/api/v1/projects/{projectId}/repositories", new { repositoryId = repoId })).StatusCode); // 14
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/projects/{projectId}/repositories/{repoId}")).StatusCode); // 15
        Assert.NotEmpty((await client.JsonAsync("/api/v1/audit")).GetProperty("items").EnumerateArray());   // 16
        Assert.Equal("Healthy", (await client.JsonAsync("/api/v1/system/health")).GetProperty("status").GetString()); // 17
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout")).StatusCode);  // 18
    }

    [Fact]
    public async Task ProjectUpdateNeedsCurrentVersion()
    {
        await using var c = await StartAsync(synced: false);
        var client = c.Owner.Client;
        var id = (await (await client.PostAsync("/api/v1/projects", new { code = "VERS", name = "Versioned" })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var noVersion = await client.PatchAsync($"/api/v1/projects/{id}", new { name = "x" });
        Assert.Equal(HttpStatusCode.PreconditionFailed, noVersion.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PatchAsync($"/api/v1/projects/{id}", new { name = "Second" }, new Dictionary<string, string> { ["If-Match"] = "\"1\"" })).StatusCode);
        var stale = await client.PatchAsync($"/api/v1/projects/{id}", new { name = "Third" }, new Dictionary<string, string> { ["If-Match"] = "\"1\"" });
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Equal("stale_version", (await stale.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task ValidationConflictAndNotFoundUseProblemDetails()
    {
        await using var c = await StartAsync(synced: false);
        var client = c.Owner.Client;

        var invalid = await client.PostAsync("/api/v1/projects", new { code = "1bad code", name = "x" });
        Assert.Equal((HttpStatusCode)422, invalid.StatusCode);
        var problem = await invalid.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("validation_failed", problem.GetProperty("code").GetString());
        Assert.False(problem.GetProperty("retryable").GetBoolean());

        Assert.Equal(HttpStatusCode.Created, (await client.PostAsync("/api/v1/projects", new { code = "DUP", name = "First" })).StatusCode);
        var duplicate = await client.PostAsync("/api/v1/projects", new { code = "dup", name = "Second" });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/projects/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/unknown-route")).StatusCode);
        var noKey = await client.PostAsync($"/api/v1/installations/{c.InstallationId}/sync");
        Assert.Equal((HttpStatusCode)422, noKey.StatusCode);
        Assert.Equal("idempotency_key_required", (await noKey.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    [Fact]
    [Trait("Scenario", "P01-T22")]
    public async Task SameIdempotencyKeyReturnsTheSameJob()
    {
        await using var c = await StartAsync(synced: false);
        var headers = new Dictionary<string, string> { ["Idempotency-Key"] = "same-api-key-001" };
        var a = await (await c.Owner.Client.PostAsync($"/api/v1/installations/{c.InstallationId}/sync", null, headers)).Content.ReadFromJsonAsync<JsonElement>();
        var b = await (await c.Owner.Client.PostAsync($"/api/v1/installations/{c.InstallationId}/sync", null, headers)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(a.GetProperty("jobId").GetGuid(), b.GetProperty("jobId").GetGuid());
        Assert.Equal(1L, await c.Db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_jobs"));
    }

    [Fact]
    public async Task DissociationRemovesOnlyTheInternalLink()
    {
        await using var c = await StartAsync();
        var client = c.Owner.Client;
        var projectId = (await (await client.PostAsync("/api/v1/projects", new { code = "LINK", name = "Link" })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var repoId = (await client.JsonAsync("/api/v1/repositories")).GetProperty("items")[0].GetProperty("id").GetGuid();
        await client.PostAsync($"/api/v1/projects/{projectId}/repositories", new { repositoryId = repoId });
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/v1/projects/{projectId}/repositories", new { repositoryId = repoId })).StatusCode);
        await client.DeleteAsync($"/api/v1/projects/{projectId}/repositories/{repoId}");

        Assert.Equal(1L, await c.Db.ScalarAsync<long>($"SELECT count(*) FROM sdm.repositories WHERE id = '{repoId}'"));
        Assert.True(await c.Db.ScalarAsync<long>($"SELECT count(*) FROM sdm.pipeline_observations WHERE repository_id = '{repoId}'") > 0);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/v1/projects/{projectId}/repositories/{repoId}")).StatusCode);
    }

    [Fact]
    public async Task PaginationIsCappedAtOneHundredAndUsesCursors()
    {
        await using var c = await StartAsync();
        var client = c.Owner.Client;
        var page1 = await client.JsonAsync("/api/v1/repositories?limit=2");
        Assert.Equal(2, page1.GetProperty("items").GetArrayLength());
        var cursor = page1.GetProperty("nextCursor").GetString();
        var page2 = await client.JsonAsync($"/api/v1/repositories?limit=2&cursor={cursor}");
        Assert.Equal(2, page2.GetProperty("items").GetArrayLength());
        Assert.Empty(page1.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid())
            .Intersect(page2.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid())));
        Assert.Equal(4, (await client.JsonAsync("/api/v1/repositories?limit=1000")).GetProperty("items").GetArrayLength());
        Assert.Equal((HttpStatusCode)422, (await client.GetAsync("/api/v1/repositories?cursor=%25%25bad")).StatusCode);
    }

    [Fact]
    [Trait("Scenario", "P01-T36")]
    public async Task ProviderModeIsAlwaysReported()
    {
        await using var c = await StartAsync();
        var client = c.Owner.Client;
        Assert.Equal("Synthetic", (await client.JsonAsync("/api/v1/system/health")).GetProperty("providerMode").GetString());
        Assert.All((await client.JsonAsync("/api/v1/repositories")).GetProperty("items").EnumerateArray(),
            r => Assert.Equal("Synthetic", r.GetProperty("observation").GetProperty("providerMode").GetString()));
        Assert.All((await client.JsonAsync("/api/v1/installations")).EnumerateArray(), i => Assert.Equal("Synthetic", i.GetProperty("providerMode").GetString()));
    }

    [Fact]
    [Trait("Scenario", "P01-T37")]
    public async Task RequiredEventsAreAuditedWithoutSecrets()
    {
        await using var c = await StartAsync();
        var client = c.Owner.Client;
        await client.PostAsync("/api/v1/projects", new { code = "AUD", name = "Audit" });
        var bad = c.Api.NewClient();
        await bad.PostAsync("/api/v1/auth/login", new { email = c.Owner.Email, password = "wrong-password-x" });

        var types = await c.Db.ScalarAsync<string>("SELECT string_agg(DISTINCT event_type || ':' || outcome, ',') FROM sdm.audit_events");
        foreach (var expected in new[]
        {
            "user.provisioned:Succeeded", "auth.login:Succeeded", "auth.mfa.enabled:Succeeded", "auth.login:Denied",
            "sync.requested:Succeeded", "sync.lease.acquired:Succeeded", "sync.run.finished:Succeeded", "project.created:Succeeded",
            "installation.synthetic.created:Succeeded",
        })
        {
            Assert.Contains(expected, types, StringComparison.Ordinal);
        }

        var everything = await c.Db.ScalarAsync<string>("SELECT string_agg(coalesce(detail, '') || actor || correlation_id, ' ') FROM sdm.audit_events");
        Assert.DoesNotContain(c.Owner.Password, everything, StringComparison.Ordinal);
        Assert.DoesNotContain(c.Owner.AuthenticatorKey!, everything, StringComparison.Ordinal);
        Assert.All(c.Owner.RecoveryCodes, code => Assert.DoesNotContain(code, everything, StringComparison.Ordinal));
        Assert.DoesNotContain("__Host-sdm", everything, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SecurityHeadersAndCookieFlagsAreSet()
    {
        await using var c = await StartAsync(synced: false);
        var response = await c.Owner.Client.GetAsync("/api/v1/me");
        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.True(response.Headers.Contains("X-Correlation-Id"));

        var fresh = c.Api.NewClient();
        var login = await fresh.PostAsync("/api/v1/auth/login", new { email = c.Owner.Email, password = c.Owner.Password });
        var setCookie = string.Join("\n", login.Headers.GetValues("Set-Cookie"));
        Assert.Contains("__Host-sdm.2fa", setCookie, StringComparison.Ordinal);
        Assert.Contains("secure", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", setCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", setCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UnsafeCorrelationIdsAreReplaced()
    {
        await using var c = await StartAsync(synced: false);
        var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Add("X-Correlation-Id", "<script>alert(1)</script>");
        var response = await c.Owner.Client.Http.SendAsync(request);
        Assert.DoesNotContain("<script>", response.Headers.GetValues("X-Correlation-Id").Single(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OutboxMessagesAreDispatchedOnce()
    {
        await using var c = await StartAsync(synced: false);
        await c.Owner.Client.PostAsync($"/api/v1/installations/{c.InstallationId}/sync", null, new Dictionary<string, string> { ["Idempotency-Key"] = "outbox-key-0001" });
        var dispatcher = c.Worker.Services.GetRequiredService<OutboxDispatcher>();
        Assert.Equal(1, await dispatcher.DispatchOnceAsync(CancellationToken.None));
        Assert.Equal(0, await dispatcher.DispatchOnceAsync(CancellationToken.None));
        Assert.Equal(1L, await c.Db.ScalarAsync<long>("SELECT count(*) FROM sdm.outbox_messages WHERE state = 'Dispatched'"));
    }
}
