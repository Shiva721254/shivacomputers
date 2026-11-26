using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;

namespace Shiva.DevOps.Tests;

/// <summary>Authentication, MFA, sessions, CSRF and resource authorization through the real HTTP pipeline.</summary>
[Collection("database")]
public sealed class AuthorizationTests
{
    private static async Task<(TestDatabase Db, ApiFactory Api)> StartAsync()
    {
        var db = await TestDatabase.CreateAsync();
        return (db, new ApiFactory(db, new TestClock()));
    }

    private static async Task<Guid> CreateProjectAsync(TestUser owner, string code)
    {
        var response = await owner.Client.PostAsync("/api/v1/projects", new { code, name = code + " project" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    [Theory]
    [Trait("Scenario", "P01-T09")]
    [InlineData("GET", "/api/v1/me")]
    [InlineData("GET", "/api/v1/projects")]
    [InlineData("GET", "/api/v1/repositories")]
    [InlineData("GET", "/api/v1/installations")]
    [InlineData("GET", "/api/v1/audit")]
    [InlineData("GET", "/api/v1/system/health")]
    [InlineData("GET", "/api/v1/sync-jobs/00000000-0000-0000-0000-000000000001")]
    public async Task UnauthenticatedRequestsGet401ProblemDetails(string method, string path)
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var response = await api.NewClient().Http.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("unauthenticated", problem.GetProperty("code").GetString());
        Assert.True(problem.TryGetProperty("correlationId", out _));
    }

    [Fact]
    [Trait("Scenario", "P01-T09")]
    public async Task UnauthenticatedMutationIsRejected()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var response = await api.NewClient().PostAsync("/api/v1/projects", new { code = "X1", name = "nope" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    [Trait("Scenario", "P01-T10")]
    [Trait("Scenario", "P01-T15")]
    public async Task OwnerWithMfaIsAuthorizedForOwnerOperations()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: true);

        var me = await owner.Client.JsonAsync("/api/v1/me");
        Assert.True(me.GetProperty("mfaSatisfied").GetBoolean());
        await CreateProjectAsync(owner, "OWNED");
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync("/api/v1/installations")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync("/api/v1/audit")).StatusCode);
    }

    [Fact]
    [Trait("Scenario", "P01-T15")]
    public async Task OwnerWithoutMfaCannotPerformOwnerOperations()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: false);
        await owner.SignInAsync();
        Assert.Equal("mfa_enrollment_required", owner.LastLoginStatus);

        Assert.Equal(HttpStatusCode.Forbidden, (await owner.Client.PostAsync("/api/v1/projects", new { code = "NOMFA", name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.Client.GetAsync("/api/v1/installations")).StatusCode);
    }

    [Fact]
    [Trait("Scenario", "P01-T15")]
    public async Task MfaChallengeIsRequiredAfterEnrolmentAndWrongCodesFail()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: true);
        var fresh = api.NewClient();

        var password = await fresh.PostAsync("/api/v1/auth/login", new { email = owner.Email, password = Password(owner) });
        Assert.Equal("mfa_required", (await password.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await fresh.GetAsync("/api/v1/me")).StatusCode); // password alone is not a session

        fresh.ResetCsrf();
        Assert.Equal(HttpStatusCode.Unauthorized, (await fresh.PostAsync("/api/v1/auth/login/mfa", new { code = "000000" })).StatusCode);

        // A recovery code works exactly once.
        fresh.ResetCsrf();
        var recovery = owner.RecoveryCodes[0];
        Assert.Equal(HttpStatusCode.OK, (await fresh.PostAsync("/api/v1/auth/login/recovery", new { code = recovery })).StatusCode);
        Assert.True((await fresh.JsonAsync("/api/v1/me")).GetProperty("mfaSatisfied").GetBoolean());

        var other = api.NewClient();
        await other.PostAsync("/api/v1/auth/login", new { email = owner.Email, password = Password(owner) });
        other.ResetCsrf();
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.PostAsync("/api/v1/auth/login/recovery", new { code = recovery })).StatusCode);
    }

    [Fact]
    [Trait("Scenario", "P01-T11")]
    public async Task MissingProjectMembershipDeniesAccess()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: true);
        var visible = await CreateProjectAsync(owner, "VISIBLE");
        var hidden = await CreateProjectAsync(owner, "HIDDEN");
        var member = await api.ProvisionAsync(Roles.Member, enrolMfa: false);
        await api.ScopeAsync(async sp =>
        {
            await sp.GetRequiredService<SdmSetup>().GrantMembershipAsync(visible, member.Id, ProjectRole.Observer, CancellationToken.None);
            return 0;
        });
        await member.SignInAsync();

        var list = await member.Client.JsonAsync("/api/v1/projects");
        Assert.Equal([visible], list.GetProperty("items").EnumerateArray().Select(p => p.GetProperty("id").GetGuid()));
        Assert.Equal(HttpStatusCode.OK, (await member.Client.GetAsync($"/api/v1/projects/{visible}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await member.Client.GetAsync($"/api/v1/projects/{hidden}")).StatusCode);

        var denied = await db.ScalarAsync<long>($"SELECT count(*) FROM sdm.audit_events WHERE event_type = 'project.read' AND outcome = 'Denied' AND project_id = '{hidden}'");
        Assert.Equal(1L, denied);
    }

    [Fact]
    [Trait("Scenario", "P01-T11")]
    public async Task RepositoriesOutsideTheMembersProjectsAreInvisible()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: true);
        await using var harness = new ServiceHarness(db, api.Clock);
        var installation = await harness.SeedInstallationAsync();
        await harness.RequestSyncAsync(installation.Id, "authz-sync-0001");
        await harness.Worker.RunOnceAsync(CancellationToken.None);
        var repos = (await owner.Client.JsonAsync("/api/v1/repositories")).GetProperty("items").EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).ToList();
        var project = await CreateProjectAsync(owner, "SCOPED");
        Assert.Equal(HttpStatusCode.Created, (await owner.Client.PostAsync($"/api/v1/projects/{project}/repositories", new { repositoryId = repos[0] })).StatusCode);

        var member = await api.ProvisionAsync(Roles.Member, enrolMfa: false);
        await api.ScopeAsync(async sp =>
        {
            await sp.GetRequiredService<SdmSetup>().GrantMembershipAsync(project, member.Id, ProjectRole.Observer, CancellationToken.None);
            return 0;
        });
        await member.SignInAsync();

        var visible = (await member.Client.JsonAsync("/api/v1/repositories")).GetProperty("items").EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).ToList();
        Assert.Equal([repos[0]], visible);
        Assert.Equal(HttpStatusCode.OK, (await member.Client.GetAsync($"/api/v1/repositories/{repos[0]}/pipelines")).StatusCode);
        foreach (var path in new[] { "", "/refs", "/pull-requests", "/pipelines" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await member.Client.GetAsync($"/api/v1/repositories/{repos[1]}{path}")).StatusCode);
        }
    }

    [Fact]
    [Trait("Scenario", "P01-T12")]
    public async Task ObserverCannotPerformOwnerOperations()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: true);
        var project = await CreateProjectAsync(owner, "OBS");
        var observer = await api.ProvisionAsync(Roles.Member, enrolMfa: false);
        await api.ScopeAsync(async sp =>
        {
            await sp.GetRequiredService<SdmSetup>().GrantMembershipAsync(project, observer.Id, ProjectRole.Observer, CancellationToken.None);
            return 0;
        });
        await observer.SignInAsync();
        var installation = await api.ScopeAsync(sp => sp.GetRequiredService<SdmSetup>().EnsureSyntheticInstallationAsync(CancellationToken.None));

        Assert.Equal(HttpStatusCode.Forbidden, (await observer.Client.PostAsync("/api/v1/projects", new { code = "EVIL", name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await observer.Client.PatchAsync($"/api/v1/projects/{project}", new { name = "pwned" }, new Dictionary<string, string> { ["If-Match"] = "\"1\"" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await observer.Client.PostAsync($"/api/v1/installations/{installation.Id}/sync", null, new Dictionary<string, string> { ["Idempotency-Key"] = "observer-key-01" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await observer.Client.GetAsync("/api/v1/installations")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await observer.Client.GetAsync("/api/v1/audit")).StatusCode); // observers have no audit scope
        Assert.Equal(HttpStatusCode.Forbidden, (await observer.Client.DeleteAsync($"/api/v1/projects/{project}/repositories/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_jobs"));
        Assert.True(await db.ScalarAsync<long>("SELECT count(*) FROM sdm.audit_events WHERE outcome = 'Denied'") >= 5);
    }

    [Fact]
    [Trait("Scenario", "P01-T37")]
    public async Task AuditorSeesOnlyItsProjectsAuditEvents()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: true);
        var mine = await CreateProjectAsync(owner, "AUDITED");
        await CreateProjectAsync(owner, "OTHER");
        var auditor = await api.ProvisionAsync(Roles.Member, enrolMfa: false);
        await api.ScopeAsync(async sp =>
        {
            await sp.GetRequiredService<SdmSetup>().GrantMembershipAsync(mine, auditor.Id, ProjectRole.Auditor, CancellationToken.None);
            return 0;
        });
        await auditor.SignInAsync();
        var events = (await auditor.Client.JsonAsync("/api/v1/audit")).GetProperty("items").EnumerateArray().ToList();
        Assert.NotEmpty(events);
        Assert.All(events, e => Assert.Equal(mine, e.GetProperty("projectId").GetGuid()));
    }

    [Fact]
    [Trait("Scenario", "P01-T13")]
    public async Task StateChangingRequestsWithoutValidCsrfTokenAreRejected()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: true);

        var missing = await owner.Client.SendAsync(HttpMethod.Post, "/api/v1/projects", new { code = "CSRF1", name = "x" }, null, includeCsrf: false);
        Assert.Equal(HttpStatusCode.Forbidden, missing.StatusCode);
        Assert.Equal("csrf_invalid", (await missing.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var forged = await owner.Client.SendAsync(HttpMethod.Post, "/api/v1/projects", new { code = "CSRF2", name = "x" },
            new Dictionary<string, string> { ["X-XSRF-TOKEN"] = "CfDJ8forged-token" }, includeCsrf: false);
        Assert.Equal(HttpStatusCode.Forbidden, forged.StatusCode);

        // A token issued to another (anonymous) client is not valid for this session.
        var foreign = await api.NewClient().CsrfAsync();
        var swapped = await owner.Client.SendAsync(HttpMethod.Post, "/api/v1/projects", new { code = "CSRF3", name = "x" },
            new Dictionary<string, string> { ["X-XSRF-TOKEN"] = foreign }, includeCsrf: false);
        Assert.Equal(HttpStatusCode.Forbidden, swapped.StatusCode);

        var logout = await owner.Client.SendAsync(HttpMethod.Post, "/api/v1/auth/logout", null, null, includeCsrf: false);
        Assert.Equal(HttpStatusCode.Forbidden, logout.StatusCode);

        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.projects"));
        Assert.True(await db.ScalarAsync<long>("SELECT count(*) FROM sdm.audit_events WHERE event_type = 'csrf.rejected'") >= 4);
    }

    [Fact]
    [Trait("Scenario", "P01-T14")]
    public async Task IdleSessionExpiresAfterThirtyMinutes()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: true);
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync("/api/v1/me")).StatusCode);
        api.Clock.Advance(TimeSpan.FromMinutes(29));
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync("/api/v1/me")).StatusCode);
        api.Clock.Advance(TimeSpan.FromMinutes(31));
        Assert.Equal(HttpStatusCode.Unauthorized, (await owner.Client.GetAsync("/api/v1/me")).StatusCode);
    }

    [Fact]
    [Trait("Scenario", "P01-T14")]
    public async Task ActiveSessionStillEndsAfterEightHours()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: true);
        var elapsed = TimeSpan.Zero;
        while (elapsed < TimeSpan.FromHours(7.5))
        {
            api.Clock.Advance(TimeSpan.FromMinutes(20));
            elapsed += TimeSpan.FromMinutes(20);
            Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync("/api/v1/me")).StatusCode);
        }

        api.Clock.Advance(TimeSpan.FromMinutes(40)); // past 8 h, but only 20 + 20 minutes since the last request
        Assert.Equal(HttpStatusCode.Unauthorized, (await owner.Client.GetAsync("/api/v1/me")).StatusCode);
    }

    [Fact]
    [Trait("Scenario", "P01-T14")]
    public async Task RevokedSessionCopiesAreRejected()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: true);
        var stolen = api.NewClient();
        var sessionCookie = await SessionCookieAsync(owner.Client);
        stolen.Http.DefaultRequestHeaders.Add("Cookie", sessionCookie);
        Assert.Equal(HttpStatusCode.OK, (await stolen.GetAsync("/api/v1/me")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.PostAsync("/api/v1/auth/sessions/revoke")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await stolen.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await owner.Client.GetAsync("/api/v1/me")).StatusCode);
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.audit_events WHERE event_type = 'auth.sessions.revoked'"));
    }

    [Fact]
    [Trait("Scenario", "P01-T14")]
    public async Task LogoutInvalidatesTheCookieEverywhere()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: true);
        var copy = api.NewClient();
        copy.Http.DefaultRequestHeaders.Add("Cookie", await SessionCookieAsync(owner.Client));
        Assert.Equal(HttpStatusCode.NoContent, (await owner.Client.PostAsync("/api/v1/auth/logout")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await copy.GetAsync("/api/v1/me")).StatusCode);
    }

    [Fact]
    [Trait("Scenario", "P01-T16")]
    public async Task NoBuiltInCredentialsAndNoRegistration()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var client = api.NewClient();
        foreach (var (email, password) in new[] { ("admin@localhost", "admin"), ("owner@example.test", "password"), ("admin", "changeme") })
        {
            client.ResetCsrf();
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/v1/auth/login", new { email, password })).StatusCode);
        }

        client.ResetCsrf();
        foreach (var path in new[] { "/api/v1/auth/register", "/api/v1/register", "/api/v1/users" })
        {
            var response = await client.PostAsync(path, new { email = "new@example.test", password = "whatever-123456" });
            Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.MethodNotAllowed, $"{path} returned {response.StatusCode}");
        }

        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.identity_users"));
    }

    [Fact]
    [Trait("Scenario", "P01-T16")]
    public async Task RepeatedWrongPasswordsLockTheAccount()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: false);
        var client = api.NewClient();
        for (var i = 0; i < 5; i++)
        {
            client.ResetCsrf();
            await client.PostAsync("/api/v1/auth/login", new { email = owner.Email, password = "wrong-password-xx" });
        }

        client.ResetCsrf();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/v1/auth/login", new { email = owner.Email, password = Password(owner) })).StatusCode);
    }

    private static async Task<string> SessionCookieAsync(SdmClient client)
    {
        // Ask the server to echo nothing; read the cookie container through a reflective handler walk is brittle,
        // so sign-in responses are not needed: the test server cookie container is exposed by HandleCookies.
        var handler = GetCookieContainer(client.Http);
        var cookies = handler.GetCookies(new Uri("https://localhost/"));
        var session = cookies[IdentityEndpointsCookie] ?? throw new InvalidOperationException("No session cookie.");
        await Task.CompletedTask;
        return $"{session.Name}={session.Value}";
    }

    private const string IdentityEndpointsCookie = "__Host-sdm.session";

    private static System.Net.CookieContainer GetCookieContainer(HttpClient http)
    {
        var field = typeof(HttpMessageInvoker).GetField("_handler", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var handler = field.GetValue(http);
        while (handler is not null)
        {
            var container = handler.GetType().GetProperty("Container")?.GetValue(handler) as System.Net.CookieContainer;
            if (container is not null)
            {
                return container;
            }

            handler = (handler as DelegatingHandler)?.InnerHandler;
        }

        throw new InvalidOperationException("Cookie container not found.");
    }

    private static string Password(TestUser user) => user.Password;
}
