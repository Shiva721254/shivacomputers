using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Application;
using Shiva.DevOps.Infrastructure;
using Shiva.DevOps.Infrastructure.GitHubWrite;

namespace Shiva.DevOps.Tests;

/// <summary>SDM-P04-F01 write-capable GitHub App credentials: off by default, down-scoped, never broader than asked.</summary>
public sealed class GitHubWriteTokenTests : IDisposable
{
    private const long AppId = 4242;
    private const long Repo = 777;
    private readonly RSA key = RSA.Create(2048);
    private readonly string keyFile = Path.GetTempFileName();

    public GitHubWriteTokenTests() => File.WriteAllText(keyFile, key.ExportPkcs8PrivateKeyPem());

    public void Dispose()
    {
        key.Dispose();
        File.Delete(keyFile);
    }

    private sealed class FakeGitHub(Func<HttpRequestMessage, string, HttpResponseMessage> answer) : HttpMessageHandler, IControlledHttpFixture
    {
        public List<(HttpRequestMessage Request, string Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(ct);
            Calls.Add((request, body));
            return answer(request, body);
        }
    }

    private static HttpResponseMessage Token(string permissionsJson = """{"contents":"write","pull_requests":"write"}""", string selection = "selected") =>
        new(HttpStatusCode.Created)
        {
            Content = new StringContent($$"""{"token":"ghs_test","expires_at":"2026-12-02T12:00:00Z","permissions":{{permissionsJson}},"repository_selection":"{{selection}}"}"""),
        };

    private GitHubWriteOptions Options() => new() { Enabled = true, AppId = AppId, PrivateKeyPath = keyFile, AllowedRepositoryIds = new HashSet<long> { Repo } };

    private static TestClock Clock()
    {
        var clock = new TestClock();
        clock.Advance(DateTimeOffset.Parse("2026-12-02T11:00:00Z", System.Globalization.CultureInfo.InvariantCulture) - clock.GetUtcNow());
        return clock;
    }

    private static IConfiguration Config(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Sdm"] = "Host=localhost" }.Concat(values)).Build();

    [Fact]
    [Trait("Scenario", "P04-T03")]
    public async Task WritesAreOffByDefaultAndBadSettingsStopStartup()
    {
        var services = new ServiceCollection().AddSdmInfrastructure(Config([])).BuildServiceProvider();
        var tokens = services.GetRequiredService<IGitHubWriteTokens>();
        Assert.False(tokens.Enabled);
        Assert.Equal("github_write_disabled", (await Assert.ThrowsAsync<GitHubWriteException>(() => tokens.TokenForAsync(1, Repo, CancellationToken.None))).Code);

        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddSdmInfrastructure(Config(new() { ["GitHub:WriteMode"] = "On" })));
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddSdmInfrastructure(Config(new()
        {
            ["GitHub:WriteMode"] = "Enabled", ["GitHub:Write:AppId"] = "1", ["GitHub:Write:PrivateKeyPath"] = "/no/such/key.pem", ["GitHub:Write:AllowedRepositoryIds:0"] = "5",
        })));
    }

    [Fact]
    [Trait("Scenario", "P04-T04")]
    public async Task TokenIsDownScopedSignedByTheAppAndCached()
    {
        var github = new FakeGitHub((_, _) => Token());
        using var source = new GitHubAppTokenSource(Options(), github, Clock());

        var token = await source.TokenForAsync(99, Repo, CancellationToken.None);
        Assert.Equal("ghs_test", token.Token);
        var (request, body) = Assert.Single(github.Calls);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.github.com/app/installations/99/access_tokens", request.RequestUri!.ToString());
        using (var sent = JsonDocument.Parse(body))
        {
            Assert.Equal(Repo, Assert.Single(sent.RootElement.GetProperty("repository_ids").EnumerateArray()).GetInt64());
            Assert.Equal("""{"contents":"write","pull_requests":"write"}""", sent.RootElement.GetProperty("permissions").GetRawText());
        }

        var jwt = request.Headers.Authorization!.Parameter!.Split('.');
        Assert.True(key.VerifyData(Encoding.ASCII.GetBytes($"{jwt[0]}.{jwt[1]}"), FromB64(jwt[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        using var claims = JsonDocument.Parse(FromB64(jwt[1]));
        Assert.Equal(AppId.ToString(System.Globalization.CultureInfo.InvariantCulture), claims.RootElement.GetProperty("iss").GetString());
        Assert.True(claims.RootElement.GetProperty("exp").GetInt64() - claims.RootElement.GetProperty("iat").GetInt64() <= 600);

        await source.TokenForAsync(99, Repo, CancellationToken.None);
        Assert.Single(github.Calls);   // cached until 5 minutes before expiry
    }

    [Fact]
    [Trait("Scenario", "P04-T05")]
    public async Task UnlistedRepositoriesBroaderTokensAndRedirectsAreRefused()
    {
        var github = new FakeGitHub((_, _) => Token());
        using var source = new GitHubAppTokenSource(Options(), github, Clock());
        Assert.Equal("repository_not_allowed", (await Assert.ThrowsAsync<GitHubWriteException>(() => source.TokenForAsync(99, 123, CancellationToken.None))).Code);
        Assert.Empty(github.Calls);   // refused before any network call

        using var admin = new GitHubAppTokenSource(Options(), new FakeGitHub((_, _) => Token("""{"contents":"write","pull_requests":"write","administration":"write"}""")), Clock());
        Assert.Equal("token_too_broad", (await Assert.ThrowsAsync<GitHubWriteException>(() => admin.TokenForAsync(99, Repo, CancellationToken.None))).Code);
        using var all = new GitHubAppTokenSource(Options(), new FakeGitHub((_, _) => Token(selection: "all")), Clock());
        Assert.Equal("token_too_broad", (await Assert.ThrowsAsync<GitHubWriteException>(() => all.TokenForAsync(99, Repo, CancellationToken.None))).Code);

        using var moved = new GitHubAppTokenSource(Options(), new FakeGitHub((_, _) => new HttpResponseMessage(HttpStatusCode.Found)), Clock());
        Assert.Equal("token_refused", (await Assert.ThrowsAsync<GitHubWriteException>(() => moved.TokenForAsync(99, Repo, CancellationToken.None))).Code);
        Assert.Throws<ArgumentException>(() => new GitHubAppTokenSource(Options(), new HttpClientHandler { AllowAutoRedirect = true }, Clock()));
    }

    private static byte[] FromB64(string s) => Convert.FromBase64String(s.Replace('-', '+').Replace('_', '/').PadRight(s.Length + ((4 - (s.Length % 4)) % 4), '='));
}
