using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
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

    // ---- SDM-P01-R01 / F01: MFA enrolment hardening -------------------------------------------------------------

    private static async Task<int> CountKeysAsync(ApiFactory api, Guid userId) => await api.ScopeAsync(async sp =>
    {
        var users = sp.GetRequiredService<UserManager<AppUser>>();
        var user = await users.FindByIdAsync(userId.ToString());
        return string.IsNullOrEmpty(await users.GetAuthenticatorKeyAsync(user!)) ? 0 : 1;
    });

    [Fact]
    [Trait("Scenario", "R01-T01")]
    public async Task MfaSetupCannotMutateStateThroughGet()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: false);
        await owner.SignInAsync();
        var get = await owner.Client.GetAsync("/api/v1/auth/mfa/setup");
        Assert.True(get.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotFound, $"GET returned {(int)get.StatusCode}");
        Assert.Equal(0, await CountKeysAsync(api, owner.Id));
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.GetAsync("/api/v1/me")).StatusCode);   // session untouched
    }

    [Fact]
    [Trait("Scenario", "R01-T02")]
    public async Task MfaSetupPostWithoutValidCsrfIsRejected()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: false);
        await owner.SignInAsync();
        var missing = await owner.Client.SendAsync(HttpMethod.Post, "/api/v1/auth/mfa/setup", null, null, includeCsrf: false);
        var forged = await owner.Client.SendAsync(HttpMethod.Post, "/api/v1/auth/mfa/setup", null, new Dictionary<string, string> { ["X-XSRF-TOKEN"] = "forged" }, includeCsrf: false);
        Assert.Equal(HttpStatusCode.Forbidden, missing.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forged.StatusCode);
        Assert.Equal(0, await CountKeysAsync(api, owner.Id));
    }

    [Fact]
    [Trait("Scenario", "R01-T03")]
    public async Task EnrolledUserCannotRepeatInitialEnrolmentOrRegenerateRecoveryCodes()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: true);
        var keyBefore = owner.AuthenticatorKey;
        var setup = await owner.Client.PostAsync("/api/v1/auth/mfa/setup");
        Assert.Equal(HttpStatusCode.Conflict, setup.StatusCode);
        var enable = await owner.Client.PostAsync("/api/v1/auth/mfa/enable", new { code = Totp.Code(keyBefore!, api.Clock.GetUtcNow()) });
        Assert.Equal(HttpStatusCode.Conflict, enable.StatusCode);
        Assert.DoesNotContain("recoveryCodes", await enable.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        var (key, remaining) = await api.ScopeAsync(async sp =>
        {
            var users = sp.GetRequiredService<UserManager<AppUser>>();
            var user = await users.FindByIdAsync(owner.Id.ToString());
            return (await users.GetAuthenticatorKeyAsync(user!), await users.CountRecoveryCodesAsync(user!));
        });
        Assert.Equal(keyBefore, key);
        Assert.Equal(10, remaining);
        // The originally issued recovery codes are still the valid ones.
        var fresh = api.NewClient();
        var password = await fresh.PostAsync("/api/v1/auth/login", new { email = owner.Email, password = owner.Password });
        Assert.Equal(HttpStatusCode.OK, password.StatusCode);
        fresh.ResetCsrf();
        Assert.Equal(HttpStatusCode.OK, (await fresh.PostAsync("/api/v1/auth/login/recovery", new { code = owner.RecoveryCodes[0] })).StatusCode);
    }

    [Theory]
    [Trait("Scenario", "R01-T04")]
    [InlineData("1234567")]
    [InlineData("12345678")]
    [InlineData("12345")]
    [InlineData("12a456")]
    [InlineData("１２３４５６")]
    [InlineData("")]
    public async Task MalformedEnrolmentCodesAreRejectedWithoutTruncation(string suffixOrCode)
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: false);
        await owner.SignInAsync();
        var setup = await owner.Client.PostAsync("/api/v1/auth/mfa/setup");
        var key = (await setup.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sharedKey").GetString()!;
        var valid = Totp.Code(key, api.Clock.GetUtcNow());
        // A valid code followed by extra digits must not be accepted by truncating to six digits.
        var candidate = suffixOrCode.Length > 6 && suffixOrCode.All(char.IsAsciiDigit) ? valid + suffixOrCode[6..] : suffixOrCode;
        var response = await owner.Client.PostAsync("/api/v1/auth/mfa/enable", new { code = candidate });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.False((await owner.Client.JsonAsync("/api/v1/me")).GetProperty("mfaEnabled").GetBoolean());
        Assert.Null(Shiva.DevOps.Api.IdentityEndpoints.StrictCode(valid + "9"));
        Assert.Equal(valid, Shiva.DevOps.Api.IdentityEndpoints.StrictCode(valid[..3] + " " + valid[3..]));
    }

    [Fact]
    [Trait("Scenario", "R01-T05")]
    public async Task MfaEnrolmentIsRateLimited()
    {
        var db = await TestDatabase.CreateAsync();
        await using var dbLease = db;
        using var api = new ApiFactory(db, new TestClock(), new Dictionary<string, string> { ["Security:MfaAttemptsPerMinute"] = "3" });
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: false);
        await owner.SignInAsync();
        Assert.Equal(HttpStatusCode.OK, (await owner.Client.PostAsync("/api/v1/auth/mfa/setup")).StatusCode);
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
        {
            statuses.Add((await owner.Client.PostAsync("/api/v1/auth/mfa/enable", new { code = "000000" })).StatusCode);
        }

        Assert.Equal([HttpStatusCode.UnprocessableEntity, HttpStatusCode.UnprocessableEntity, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests], statuses);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await owner.Client.PostAsync("/api/v1/auth/mfa/setup")).StatusCode);
        // Another user is not affected by this user's limit.
        var other = await api.ProvisionAsync(Roles.Owner, enrolMfa: false);
        await other.SignInAsync();
        Assert.Equal(HttpStatusCode.OK, (await other.Client.PostAsync("/api/v1/auth/mfa/setup")).StatusCode);
    }

    // ---- SDM-P01-R02 / IR03-F01: atomic MFA enrolment (real PostgreSQL transaction) ------------------------

    private sealed record IdentityRow(bool TwoFactorEnabled, string SecurityStamp, long RecoveryCodeTokens, string? AuthenticatorKey);

    /// <summary>Reads the committed account state through an independent connection (not the API's context).</summary>
    private static async Task<IdentityRow> CommittedStateAsync(TestDatabase db, Guid userId) => new(
        await db.ScalarAsync<bool>($"SELECT two_factor_enabled FROM sdm.identity_users WHERE id = '{userId}'"),
        await db.ScalarAsync<string>($"SELECT security_stamp FROM sdm.identity_users WHERE id = '{userId}'"),
        await db.ScalarAsync<long>($"SELECT count(*) FROM sdm.identity_user_tokens WHERE user_id = '{userId}' AND name = 'RecoveryCodes' AND value <> ''"),
        await db.ScalarAsync<string?>($"SELECT value FROM sdm.identity_user_tokens WHERE user_id = '{userId}' AND name = 'AuthenticatorKey'"));

    private static async Task<(TestDatabase Db, ApiFactory Api, EnrolmentFaultPlan Plan)> StartWithFaultsAsync()
    {
        var plan = new EnrolmentFaultPlan();
        var db = await TestDatabase.CreateAsync();
        var api = new ApiFactory(db, new TestClock(), services: s =>
        {
            s.AddSingleton(plan);
            s.RemoveAll<IUserStore<AppUser>>();
            s.AddScoped<IUserStore<AppUser>, StagedFaultUserStore>();
        });
        return (db, api, plan);
    }

    /// <summary>
    /// Runs one enrolment with a fault at the given persistence stage and asserts that nothing was committed, nothing
    /// was disclosed, no MFA authority was issued, and that the account can still enrol afterwards.
    /// </summary>
    private static async Task AssertFaultRollsBackEverythingAsync(int stage, EnrolmentFault fault)
    {
        var (db, api, plan) = await StartWithFaultsAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: false);
        await owner.SignInAsync();
        var setup = await owner.Client.PostAsync("/api/v1/auth/mfa/setup");
        Assert.Equal(HttpStatusCode.OK, setup.StatusCode);
        var key = (await setup.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sharedKey").GetString()!;
        var issuedBefore = (await owner.Client.JsonAsync("/api/v1/me")).GetProperty("sessionIssuedAt").GetDateTimeOffset();
        var before = await CommittedStateAsync(db, owner.Id);

        plan.Arm(stage, fault);
        var enable = await owner.Client.PostAsync("/api/v1/auth/mfa/enable", new { code = Totp.Code(key, api.Clock.GetUtcNow()) });

        Assert.True(plan.Triggered, $"fault at stage {stage} was not reached");
        Assert.Equal(HttpStatusCode.Conflict, enable.StatusCode);
        Assert.DoesNotContain("recoveryCodes", await enable.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        var after = await CommittedStateAsync(db, owner.Id);
        Assert.False(after.TwoFactorEnabled);                       // stage-1 write rolled back
        Assert.Equal(0L, after.RecoveryCodeTokens);                 // stage-2 write rolled back
        Assert.Equal(before.SecurityStamp, after.SecurityStamp);    // stamp unchanged: current session stays valid
        Assert.Equal(before.AuthenticatorKey, after.AuthenticatorKey); // pending key kept: enrolment can be retried
        var me = await owner.Client.JsonAsync("/api/v1/me");
        Assert.False(me.GetProperty("mfaEnabled").GetBoolean());
        Assert.False(me.GetProperty("mfaSatisfied").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await owner.Client.PostAsync("/api/v1/projects", new { code = "NOPE", name = "Must fail" })).StatusCode);
        Assert.Equal(1L, await db.ScalarAsync<long>($"SELECT count(*) FROM sdm.audit_events WHERE event_type = 'auth.mfa.enable' AND outcome = 'Failed'"));

        // Recoverability: the same account enrols successfully once the fault is gone, keeping the session issue time.
        plan.Disarm();
        var retry = await owner.Client.PostAsync("/api/v1/auth/mfa/enable", new { code = Totp.Code(key, api.Clock.GetUtcNow()) });
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        var final = await CommittedStateAsync(db, owner.Id);
        Assert.True(final.TwoFactorEnabled);
        Assert.Equal(1L, final.RecoveryCodeTokens);
        Assert.NotEqual(before.SecurityStamp, final.SecurityStamp);
        var meAfter = await owner.Client.JsonAsync("/api/v1/me");
        Assert.True(meAfter.GetProperty("mfaSatisfied").GetBoolean());
        Assert.Equal(issuedBefore, meAfter.GetProperty("sessionIssuedAt").GetDateTimeOffset());
    }

    [Fact]
    [Trait("Scenario", "R01-T06")]
    public Task FailureDuringEnablementPersistenceRollsBackEverything() => AssertFaultRollsBackEverythingAsync(1, EnrolmentFault.FailedResult);

    [Fact]
    [Trait("Scenario", "R02-T01")]
    public Task FailureDuringRecoveryCodePersistenceRollsBackEverything() => AssertFaultRollsBackEverythingAsync(2, EnrolmentFault.FailedResult);

    [Fact]
    [Trait("Scenario", "R02-T02")]
    public Task FailureDuringSecurityStampPersistenceRollsBackEverything() => AssertFaultRollsBackEverythingAsync(3, EnrolmentFault.FailedResult);

    [Theory]
    [Trait("Scenario", "R02-T03")]
    [InlineData(2, EnrolmentFault.Exception)]
    [InlineData(3, EnrolmentFault.Exception)]
    [InlineData(2, EnrolmentFault.Cancellation)]
    [InlineData(3, EnrolmentFault.Cancellation)]
    public Task ExceptionOrCancellationAfterEarlierWritesLeavesNoPartialState(int stage, EnrolmentFault fault) => AssertFaultRollsBackEverythingAsync(stage, fault);

    [Fact]
    [Trait("Scenario", "R02-T05")]
    public async Task AuthorityAndRecoveryCodesAreIssuedOnlyAfterCommit()
    {
        var (db, api, plan) = await StartWithFaultsAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: false);
        await owner.SignInAsync();
        var setup = await owner.Client.PostAsync("/api/v1/auth/mfa/setup");
        var key = (await setup.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sharedKey").GetString()!;

        // Last stage fails after codes were generated in memory: no codes, no MFA cookie.
        plan.Arm(3, EnrolmentFault.FailedResult);
        var failed = await owner.Client.PostAsync("/api/v1/auth/mfa/enable", new { code = Totp.Code(key, api.Clock.GetUtcNow()) });
        Assert.Equal(HttpStatusCode.Conflict, failed.StatusCode);
        Assert.DoesNotContain("recoveryCodes", await failed.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        // Any cookie set by the failed response (sliding renewal) is applied by the client; it must not carry MFA authority.
        Assert.False((await owner.Client.JsonAsync("/api/v1/me")).GetProperty("mfaSatisfied").GetBoolean());
        Assert.False((await CommittedStateAsync(db, owner.Id)).TwoFactorEnabled);

        // Success: when the response arrives, an independent connection already sees the committed state, and the
        // disclosed codes are exactly the committed ones (one redeems).
        plan.Disarm();
        var ok = await owner.Client.PostAsync("/api/v1/auth/mfa/enable", new { code = Totp.Code(key, api.Clock.GetUtcNow()) });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var committed = await CommittedStateAsync(db, owner.Id);
        Assert.True(committed.TwoFactorEnabled);
        Assert.Equal(1L, committed.RecoveryCodeTokens);
        var codes = (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCodes").EnumerateArray().Select(e => e.GetString()!).ToList();
        Assert.Equal(10, codes.Count);
        Assert.True((await owner.Client.JsonAsync("/api/v1/me")).GetProperty("mfaSatisfied").GetBoolean());
        var fresh = api.NewClient();
        await fresh.PostAsync("/api/v1/auth/login", new { email = owner.Email, password = owner.Password });
        fresh.ResetCsrf();
        Assert.Equal(HttpStatusCode.OK, (await fresh.PostAsync("/api/v1/auth/login/recovery", new { code = codes[4] })).StatusCode);
    }

    [Fact]
    [Trait("Scenario", "R01-T07")]
    [Trait("Scenario", "R02-T04")]
    public async Task ConcurrentEnrolmentProducesOneConsistentState()
    {
        var (db, api) = await StartAsync();
        await using var dbLease = db;
        using var apiLease = api;
        var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: false);
        await owner.SignInAsync();
        var setups = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => owner.Client.PostAsync("/api/v1/auth/mfa/setup")));
        var keys = new HashSet<string>();
        foreach (var r in setups.Where(r => r.IsSuccessStatusCode))
        {
            keys.Add((await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sharedKey").GetString()!);
        }

        Assert.All(setups, r => Assert.True(r.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict));
        var storedKey = await api.ScopeAsync(async sp =>
        {
            var users = sp.GetRequiredService<UserManager<AppUser>>();
            return (await users.GetAuthenticatorKeyAsync((await users.FindByIdAsync(owner.Id.ToString()))!))!;
        });
        Assert.All(keys, k => Assert.Equal(storedKey, k));   // every successful setup returned the single persisted key

        // Parallel responses race to overwrite one browser cookie; a stale-stamp cookie simply signs out (fail closed).
        // Start a fresh session, then race the enrolment confirmations themselves.
        owner.Client = api.NewClient();
        await owner.SignInAsync();
        var code = Totp.Code(storedKey, api.Clock.GetUtcNow());
        var enables = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => owner.Client.PostAsync("/api/v1/auth/mfa/enable", new { code })));
        var succeeded = enables.Where(r => r.StatusCode == HttpStatusCode.OK).ToList();
        Assert.True(succeeded.Count == 1, "statuses: " + string.Join(",", enables.Select(r => (int)r.StatusCode)));
        Assert.All(enables.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        var issued = (await succeeded[0].Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCodes").EnumerateArray().Select(e => e.GetString()!).ToList();
        var (enabled, count, keyAfter) = await api.ScopeAsync(async sp =>
        {
            var users = sp.GetRequiredService<UserManager<AppUser>>();
            var user = (await users.FindByIdAsync(owner.Id.ToString()))!;
            return (user.TwoFactorEnabled, await users.CountRecoveryCodesAsync(user), await users.GetAuthenticatorKeyAsync(user));
        });
        Assert.True(enabled);
        Assert.Equal(10, count);
        Assert.Equal(storedKey, keyAfter);
        var committed = await CommittedStateAsync(db, owner.Id);   // independent connection: exactly one committed enrolment
        Assert.True(committed.TwoFactorEnabled);
        Assert.Equal(1L, committed.RecoveryCodeTokens);
        Assert.Equal(1L, await db.ScalarAsync<long>($"SELECT count(*) FROM sdm.audit_events WHERE event_type = 'auth.mfa.enabled'"));
        var fresh = api.NewClient();
        await fresh.PostAsync("/api/v1/auth/login", new { email = owner.Email, password = owner.Password });
        fresh.ResetCsrf();
        Assert.Equal(HttpStatusCode.OK, (await fresh.PostAsync("/api/v1/auth/login/recovery", new { code = issued[^1] })).StatusCode);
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

public enum EnrolmentFault
{
    FailedResult = 0,
    Exception = 1,
    Cancellation = 2,
}

/// <summary>Which enrolment persistence stage fails, and how. Shared by the API host for one test.</summary>
public sealed class EnrolmentFaultPlan
{
    public int Stage { get; private set; }
    public EnrolmentFault Fault { get; private set; }
    public bool Triggered { get; set; }

    public void Arm(int stage, EnrolmentFault fault) => (Stage, Fault, Triggered) = (stage, fault, false);

    public void Disarm() => Stage = 0;
}

/// <summary>
/// Real EF Identity store with failure injection at the enrolment persistence stages. Once MFA is being enabled,
/// UpdateAsync is called for (1) enablement, (2) recovery-code replacement and (3) security-stamp rotation. Earlier
/// stages really persist (inside the endpoint's transaction); the armed stage fails, throws or is cancelled.
/// </summary>
internal sealed class StagedFaultUserStore(SdmDbContext context, EnrolmentFaultPlan plan, IdentityErrorDescriber? describer = null)
    : UserStore<AppUser, AppRole, SdmDbContext, Guid>(context, describer)
{
    private int stage;

    public override Task<IdentityResult> UpdateAsync(AppUser user, CancellationToken cancellationToken = default)
    {
        if (!user.TwoFactorEnabled || plan.Stage == 0)
        {
            return base.UpdateAsync(user, cancellationToken);
        }

        if (++stage != plan.Stage)
        {
            return base.UpdateAsync(user, cancellationToken);
        }

        plan.Triggered = true;
        return plan.Fault switch
        {
            EnrolmentFault.Exception => throw new InvalidOperationException("Simulated persistence exception."),
            EnrolmentFault.Cancellation => throw new OperationCanceledException("Simulated cancellation before commit."),
            _ => Task.FromResult(IdentityResult.Failed(new IdentityError { Code = "simulated", Description = "Simulated persistence failure." })),
        };
    }
}
