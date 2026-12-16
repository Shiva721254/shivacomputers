using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;
using Shiva.DevOps.Infrastructure.GitHubRead;

namespace Shiva.DevOps.Tests;

/// <summary>
/// SDM-P05-F01 read-only GitHub: synthetic by default, a separate read-only App, a token that is never broader than
/// read, and an observer that serves only the configured installation and allowlisted repositories. Fake GitHub only.
/// </summary>
public sealed class GitHubReadTests : IDisposable
{
    private const long AppId = 5151;
    private const long Installation = 880011;
    private const long Repo = 1476934331;
    private const string ReadGrant = """{"actions":"read","contents":"read","metadata":"read","pull_requests":"read"}""";
    private readonly RSA key = RSA.Create(2048);
    private readonly string keyFile = Path.GetTempFileName();

    public GitHubReadTests() => File.WriteAllText(keyFile, key.ExportPkcs8PrivateKeyPem());

    public void Dispose()
    {
        key.Dispose();
        File.Delete(keyFile);
    }

    private sealed class FakeGitHub(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler, IControlledHttpFixture
    {
        public List<(HttpRequestMessage Request, string Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls.Add((request, request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(ct)));
            return answer(request);
        }
    }

    private static HttpResponseMessage Token(string permissions = ReadGrant, string selection = "selected", string extra = "") =>
        new(HttpStatusCode.Created)
        {
            Content = new StringContent($$"""{"token":"ghs_read","expires_at":"2026-12-14T12:00:00Z","permissions":{{permissions}},"repository_selection":"{{selection}}"{{extra}}}"""),
        };

    private GitHubReadOptions Options() => new()
    {
        Enabled = true, AppId = AppId, InstallationId = Installation, PrivateKeyPath = keyFile, AllowedRepositoryIds = new HashSet<long> { Repo },
    };

    private static TestClock Clock()
    {
        var clock = new TestClock();
        clock.Advance(DateTimeOffset.Parse("2026-12-14T11:00:00Z", System.Globalization.CultureInfo.InvariantCulture) - clock.GetUtcNow());
        return clock;
    }

    private Dictionary<string, string?> GitHubSettings() => new()
    {
        ["Observer:Mode"] = "GitHub", ["GitHub:Read:AppId"] = AppId.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["GitHub:Read:InstallationId"] = Installation.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["GitHub:Read:PrivateKeyPath"] = keyFile, ["GitHub:Read:AllowedRepositoryIds:0"] = Repo.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    private static IServiceCollection Services(Dictionary<string, string?> values) =>
        new ServiceCollection().AddSdmInfrastructure(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Sdm"] = "Host=localhost" }.Concat(values)).Build());

    [Fact]
    [Trait("Scenario", "P05-T01")]
    public void SyntheticByDefaultAndIncompleteGitHubSettingsStopStartup()
    {
        Assert.IsType<SyntheticGitHubObserver>(Services([]).BuildServiceProvider().GetRequiredService<IGitHubObserver>());
        Assert.Throws<InvalidOperationException>(() => Services(new() { ["Observer:Mode"] = "Live" }));
        Assert.Throws<InvalidOperationException>(() => Services(new() { ["Observer:Mode"] = "github" }));   // exact value only
        foreach (var missing in new[] { "GitHub:Read:AppId", "GitHub:Read:InstallationId", "GitHub:Read:AllowedRepositoryIds:0" })
        {
            var settings = GitHubSettings();
            settings.Remove(missing);
            Assert.Throws<InvalidOperationException>(() => Services(settings));
        }

        var noKey = GitHubSettings();
        noKey["GitHub:Read:PrivateKeyPath"] = "/no/such/key.pem";
        Assert.Throws<InvalidOperationException>(() => Services(noKey));

        using var provider = Services(GitHubSettings()).BuildServiceProvider();
        var observer = provider.GetRequiredService<IGitHubObserver>();
        Assert.IsType<AllowlistedGitHubObserver>(observer);
        Assert.Equal(ProviderMode.GitHub, observer.Mode);
        Assert.False(provider.GetRequiredService<IGitHubWriteTokens>().Enabled);   // reading never switches writes on
    }

    [Fact]
    [Trait("Scenario", "P05-T02")]
    public async Task TokenAsksOnlyForReadOnTheAllowlistIsSignedByTheReaderAppAndCached()
    {
        var github = new FakeGitHub(_ => Token());
        using var source = new GitHubReadTokenSource(Options(), github, Clock());

        Assert.Equal("ghs_read", await source.TokenAsync(CancellationToken.None));
        var (request, body) = Assert.Single(github.Calls);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal($"https://api.github.com/app/installations/{Installation}/access_tokens", request.RequestUri!.ToString());
        using (var sent = JsonDocument.Parse(body))
        {
            Assert.Equal(Repo, Assert.Single(sent.RootElement.GetProperty("repository_ids").EnumerateArray()).GetInt64());
            Assert.Equal(ReadGrant, sent.RootElement.GetProperty("permissions").GetRawText());
        }

        var jwt = request.Headers.Authorization!.Parameter!.Split('.');
        Assert.True(key.VerifyData(Encoding.ASCII.GetBytes($"{jwt[0]}.{jwt[1]}"), FromB64(jwt[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        using var claims = JsonDocument.Parse(FromB64(jwt[1]));
        Assert.Equal(AppId.ToString(System.Globalization.CultureInfo.InvariantCulture), claims.RootElement.GetProperty("iss").GetString());

        await source.TokenAsync(CancellationToken.None);
        Assert.Single(github.Calls);   // cached until 5 minutes before expiry
    }

    [Theory]
    [Trait("Scenario", "P05-T03")]
    [InlineData("""{"contents":"write","metadata":"read"}""", "selected", "")]
    [InlineData("""{"contents":"read","metadata":"read","issues":"read"}""", "selected", "")]
    [InlineData("""{"contents":"read","pull_requests":"write"}""", "selected", "")]
    [InlineData("""{}""", "selected", "")]
    [InlineData(ReadGrant, "all", "")]
    [InlineData(ReadGrant, "selected", ""","repositories":[{"id":42}]""")]
    public async Task AnythingBroaderThanReadOnTheAllowlistGivesNoToken(string permissions, string selection, string extra)
    {
        using var source = new GitHubReadTokenSource(Options(), new FakeGitHub(_ => Token(permissions, selection, extra)), Clock());
        Assert.Null(await source.TokenAsync(CancellationToken.None));
    }

    [Fact]
    [Trait("Scenario", "P05-T03")]
    public async Task RefusalsRedirectsOversizedBodiesAndRedirectingTransportsGiveNoToken()
    {
        using var refused = new GitHubReadTokenSource(Options(), new FakeGitHub(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)), Clock());
        Assert.Null(await refused.TokenAsync(CancellationToken.None));
        using var moved = new GitHubReadTokenSource(Options(), new FakeGitHub(_ => new HttpResponseMessage(HttpStatusCode.Found)), Clock());
        Assert.Null(await moved.TokenAsync(CancellationToken.None));
        var huge = new string('x', GitHubReadTokenSource.MaxBodyBytes + 1);
        using var oversized = new GitHubReadTokenSource(Options(), new FakeGitHub(_ => Token(extra: $$""","pad":"{{huge}}" """)), Clock());
        Assert.Null(await oversized.TokenAsync(CancellationToken.None));
        Assert.Throws<ArgumentException>(() => new GitHubReadTokenSource(Options(), new HttpClientHandler { AllowAutoRedirect = true }, Clock()));
    }

    [Fact]
    [Trait("Scenario", "P05-T04")]
    public async Task OnlyTheConfiguredInstallationAndAllowlistedRepositoriesReachGitHub()
    {
        var github = new FakeGitHub(r => r.Method == HttpMethod.Post ? Token() : Json(Inventory(Repo, 42)));
        using var tokens = new GitHubReadTokenSource(Options(), github, Clock());
        var observer = new AllowlistedGitHubObserver(GitHubObserver.ForControlledTransport(github, tokens.TokenAsync, Clock()), Options(), Clock());

        var synthetic = await observer.GetRepositoriesAsync(new InstallationReference(SyntheticProviderState.InstallationExternalId, ProviderMode.Synthetic), CancellationToken.None);
        var other = await observer.GetRepositoriesAsync(new InstallationReference(Installation + 1, ProviderMode.GitHub), CancellationToken.None);
        var unlisted = await observer.GetRefsAsync(new InstallationReference(Installation, ProviderMode.GitHub), new RepositoryReference(42, "someone/else"), CancellationToken.None);
        Assert.All(new[] { synthetic.Error, other.Error, unlisted.Error }, e => Assert.Equal(ObserverError.PermissionDenied, e));
        Assert.Empty(github.Calls);   // refused locally, before any token or request

        var inventory = await observer.GetRepositoriesAsync(new InstallationReference(Installation, ProviderMode.GitHub), CancellationToken.None);
        Assert.Equal(ProviderMode.GitHub, inventory.Mode);
        Assert.Equal(Repo, Assert.Single(inventory.Items).ExternalId);   // repository 42 dropped
        var get = github.Calls.Single(c => c.Request.Method == HttpMethod.Get).Request;
        Assert.Equal("https://api.github.com/installation/repositories?per_page=100", get.RequestUri!.ToString());
        Assert.Equal("ghs_read", get.Headers.Authorization!.Parameter);
        Assert.DoesNotContain(github.Calls, c => c.Request.Method != HttpMethod.Get && !c.Request.RequestUri!.AbsolutePath.EndsWith("/access_tokens", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Scenario", "P05-T05")]
    public async Task WithoutATokenTheSyncSeesAnErrorNotAnEmptyInventory()
    {
        var github = new FakeGitHub(r => r.Method == HttpMethod.Post ? new HttpResponseMessage(HttpStatusCode.Unauthorized) : new HttpResponseMessage(HttpStatusCode.Unauthorized));
        using var tokens = new GitHubReadTokenSource(Options(), github, Clock());
        var observer = new AllowlistedGitHubObserver(GitHubObserver.ForControlledTransport(github, tokens.TokenAsync, Clock()), Options(), Clock());

        var result = await observer.GetRepositoriesAsync(new InstallationReference(Installation, ProviderMode.GitHub), CancellationToken.None);
        Assert.Equal(ObservationStatus.Failed, result.Status);
        Assert.Equal(ObserverError.Unauthorized, result.Error);
        Assert.Null(github.Calls.Single(c => c.Request.Method == HttpMethod.Get).Request.Headers.Authorization);
    }

    [Fact]
    [Trait("Scenario", "P05-T06")]
    public async Task OperatorRegistersOnlyTheConfiguredRealInstallationOnce()
    {
        await using var f = await GovFlow.StartAsync();
        var owner = new ObservedAccount(144823142, "Shiva721254", GitHubAccountType.User);
        Task<string> Register(GitHubReadOptions options, long id) =>
            f.Api.ScopeAsync(sp => sp.GetRequiredService<SdmSetup>().RegisterGitHubInstallationAsync(options, id, owner, CancellationToken.None));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Register(new GitHubReadOptions(), Installation));   // synthetic mode
        await Assert.ThrowsAsync<InvalidOperationException>(() => Register(Options(), Installation + 1));          // not the configured one
        Assert.Contains("registered for Shiva721254", await Register(Options(), Installation));
        Assert.Contains("already registered", await Register(Options(), Installation));

        Assert.Equal(1L, await f.Count("github_installations", $"installation_id = {Installation} AND provider_mode = 'GitHub' AND app_registration_ref = 'github-read-app-{AppId}'"));
        Assert.Equal(1L, await f.Count("github_accounts", "external_id = 144823142 AND login = 'Shiva721254'"));
        Assert.Equal(1L, await f.Count("audit_events", "event_type = 'installation.github.registered'"));
    }

    [Theory]
    [Trait("Scenario", "P05-T07")]
    [InlineData("migrate")]
    [InlineData("seed-synthetic")]
    [InlineData("provision-user")]
    [InlineData("grant-membership")]
    [InlineData("register-installation")]
    public void EveryOperatorCommandIsRecognisedInsteadOfStartingTheWebServer(string verb) =>
        Assert.True(Shiva.DevOps.Api.Program.IsCommand(verb));

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static string Inventory(params long[] ids) =>
        $$"""{"total_count":{{ids.Length}},"repositories":[{{string.Join(",", ids.Select(Repository))}}]}""";

    private static string Repository(long id) =>
        $$$"""{"id":{{{id}}},"full_name":"Shiva721254/repo{{{id}}}","private":true,"visibility":"private","default_branch":"main","archived":false,"owner":{"id":144823142,"login":"Shiva721254","type":"User"}}""";

    private static byte[] FromB64(string s) => Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/').PadRight(s.Length + ((4 - (s.Length % 4)) % 4), '='));
}
