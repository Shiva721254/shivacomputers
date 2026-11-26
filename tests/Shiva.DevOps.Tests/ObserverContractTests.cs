using System.Net;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;

namespace Shiva.DevOps.Tests;

/// <summary>The real GitHub adapter, exercised only against controlled HTTP fixtures (no network).</summary>
public sealed class ObserverContractTests
{
    private static readonly InstallationReference Installation = new(1, ProviderMode.GitHub);
    private static readonly RepositoryReference Repo = new(101, "acme/one");

    private static (GitHubObserver Observer, FixtureHandler Handler) Create(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        var handler = new FixtureHandler(respond);
        var http = new HttpClient(handler) { BaseAddress = GitHubObserver.Origin };
        return (new GitHubObserver(http, _ => ValueTask.FromResult<string?>(null), TimeProvider.System), handler);
    }

    private static string RepoJson(long id, string name, bool archived = false) =>
        $$"""{"id":{{id}},"full_name":"{{name}}","owner":{"id":500,"login":"acme","type":"Organization"},"private":true,"visibility":"private","default_branch":"main","archived":{{archived.ToString().ToLowerInvariant()}}}""";

    [Fact]
    [Trait("Scenario", "P01-T21")]
    public async Task CompleteInventoryAcrossPages()
    {
        var (observer, handler) = Create(r => r.RequestUri!.Query.Contains("page=2", StringComparison.Ordinal)
            ? FixtureHandler.Json($$"""{"total_count":2,"repositories":[{{RepoJson(102, "acme/two")}}]}""")
            : FixtureHandler.Json($$"""{"total_count":2,"repositories":[{{RepoJson(101, "acme/one")}}]}""", link: "<https://api.github.com/installation/repositories?per_page=100&page=2>; rel=\"next\""));

        var result = await observer.GetRepositoriesAsync(Installation, CancellationToken.None);

        Assert.Equal(ObservationStatus.Complete, result.Status);
        Assert.Equal([101L, 102L], result.Items.Select(i => i.ExternalId));
        Assert.Equal(ProviderMode.GitHub, result.Mode);
        Assert.All(handler.Requests, r => Assert.Equal(HttpMethod.Get, r.Method));
    }

    [Fact]
    [Trait("Scenario", "P01-T25")]
    public async Task IncompletePaginationIsReportedAsPartial()
    {
        var (observer, _) = Create(r => r.RequestUri!.Query.Contains("page=2", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.BadGateway)
            : FixtureHandler.Json($$"""{"total_count":2,"repositories":[{{RepoJson(101, "acme/one")}}]}""", link: "<https://api.github.com/installation/repositories?per_page=100&page=2>; rel=\"next\""));

        var result = await observer.GetRepositoriesAsync(Installation, CancellationToken.None);
        Assert.Equal(ObservationStatus.Partial, result.Status);
        Assert.Single(result.Items);
    }

    [Fact]
    [Trait("Scenario", "P01-T25")]
    public async Task TotalCountMismatchIsPartialNotComplete()
    {
        var (observer, _) = Create(_ => FixtureHandler.Json($$"""{"total_count":3,"repositories":[{{RepoJson(101, "acme/one")}}]}"""));
        Assert.Equal(ObservationStatus.Partial, (await observer.GetRepositoriesAsync(Installation, CancellationToken.None)).Status);
    }

    [Theory]
    [Trait("Scenario", "P01-T17")]
    [InlineData("<https://evil.example/installation/repositories?page=2>; rel=\"next\"")]
    [InlineData("<http://api.github.com/installation/repositories?page=2>; rel=\"next\"")]
    [InlineData("<https://api.github.com/admin/users?page=2>; rel=\"next\"")]
    [InlineData("<https://user:pass@api.github.com/installation/repositories?page=2>; rel=\"next\"")]
    [InlineData("<https://api.github.com:8443/installation/repositories?page=2>; rel=\"next\"")]
    public async Task UnsafePaginationDestinationsAreRejected(string link)
    {
        var (observer, handler) = Create(_ => FixtureHandler.Json($$"""{"total_count":5,"repositories":[{{RepoJson(101, "acme/one")}}]}""", link: link));
        var result = await observer.GetRepositoriesAsync(Installation, CancellationToken.None);
        Assert.NotEqual(ObservationStatus.Complete, result.Status);
        Assert.Single(handler.Requests); // the unsafe link is never followed
        Assert.All(handler.Requests, r => Assert.Equal("api.github.com", r.Uri.Host));
    }

    [Theory]
    [Trait("Scenario", "P01-T17")]
    [InlineData("https://api.github.com/installation/repositories", true)]
    [InlineData("https://api.github.com/repositories/1/branches", true)]
    [InlineData("https://api.github.com/repos/acme/x/git/refs", false)]
    [InlineData("https://api.github.com/repositories/../admin", false)]
    [InlineData("https://169.254.169.254/latest/meta-data", false)]
    [InlineData("https://localhost/installation/repositories", false)]
    public void AllowlistIsExplicit(string url, bool allowed) => Assert.Equal(allowed, GitHubObserver.IsAllowed(new Uri(url)));

    [Fact]
    [Trait("Scenario", "P01-T17")]
    public void ObserverRefusesAnyOtherOrigin()
    {
        var http = new HttpClient(new FixtureHandler(_ => new HttpResponseMessage())) { BaseAddress = new Uri("https://evil.example/") };
        Assert.Throws<ArgumentException>(() => new GitHubObserver(http, _ => ValueTask.FromResult<string?>(null), TimeProvider.System));
    }

    [Fact]
    [Trait("Scenario", "P01-T26")]
    public async Task ForbiddenWithoutRateLimitIsPermissionDenied()
    {
        var (observer, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));
        var result = await observer.GetRepositoriesAsync(Installation, CancellationToken.None);
        Assert.Equal(ObserverError.PermissionDenied, result.Error);
        Assert.Equal(ObservationStatus.Inaccessible, result.Status);
    }

    [Theory]
    [Trait("Scenario", "P01-T27")]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task RateLimitsCarryRetryAfter(HttpStatusCode status)
    {
        var (observer, _) = Create(_ =>
        {
            var response = new HttpResponseMessage(status);
            response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(42));
            response.Headers.Add("x-ratelimit-remaining", "0");
            return response;
        });
        var result = await observer.GetRepositoriesAsync(Installation, CancellationToken.None);
        Assert.Equal(ObserverError.RateLimited, result.Error);
        Assert.Equal(TimeSpan.FromSeconds(42), result.RetryAfter);
    }

    [Theory]
    [Trait("Scenario", "P01-T28")]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task ServerErrorsAreProviderUnavailable(HttpStatusCode status)
    {
        var (observer, _) = Create(_ => new HttpResponseMessage(status));
        Assert.Equal(ObserverError.ProviderUnavailable, (await observer.GetRepositoriesAsync(Installation, CancellationToken.None)).Error);
    }

    [Fact]
    [Trait("Scenario", "P01-T28")]
    public async Task NetworkFailureIsProviderUnavailable()
    {
        var (observer, _) = Create(_ => throw new HttpRequestException("connection refused"));
        Assert.Equal(ObserverError.ProviderUnavailable, (await observer.GetRepositoriesAsync(Installation, CancellationToken.None)).Error);
    }

    [Theory]
    [InlineData("""{"total_count":1}""")]
    [InlineData("""{"total_count":1,"repositories":[{"id":"x"}]}""")]
    [InlineData("""{"total_count":1,"repositories":[{"id":-3,"full_name":"a/b","owner":{"id":1,"login":"a","type":"User"},"private":true,"default_branch":"main","archived":false}]}""")]
    [InlineData("not json")]
    public async Task InvalidSchemaIsRejected(string body)
    {
        var (observer, _) = Create(_ => FixtureHandler.Json(body));
        var result = await observer.GetRepositoriesAsync(Installation, CancellationToken.None);
        Assert.Equal(ObserverError.InvalidResponse, result.Error);
        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task NotModifiedIsReportedWithoutData()
    {
        var (observer, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.NotModified));
        Assert.Equal(ObserverError.NotModified, (await observer.GetRefsAsync(Installation, Repo, CancellationToken.None)).Error);
    }

    [Fact]
    [Trait("Scenario", "P01-T32")]
    public async Task FailedWorkflowRunIsParsedAsFailure()
    {
        var sha = new string('c', 40);
        var (observer, _) = Create(_ => FixtureHandler.Json($$"""{"workflow_runs":[{"id":9001,"run_attempt":2,"name":"Tests","head_sha":"{{sha}}","status":"completed","conclusion":"failure"}]}"""));
        var run = Assert.Single((await observer.GetPipelinesAsync(Installation, Repo, CancellationToken.None)).Items);
        Assert.Equal(PipelineConclusion.Failure, run.Conclusion);
        Assert.Equal(2, run.Attempt);
    }

    [Fact]
    [Trait("Scenario", "P01-T23")]
    public async Task RenamedRepositoryKeepsItsNumericId()
    {
        var (observer, _) = Create(_ => FixtureHandler.Json($$"""{"total_count":1,"repositories":[{{RepoJson(101, "acme/renamed")}}]}"""));
        var repo = Assert.Single((await observer.GetRepositoriesAsync(Installation, CancellationToken.None)).Items);
        Assert.Equal(101, repo.ExternalId);
        Assert.Equal("acme/renamed", repo.FullName);
    }

    [Fact]
    [Trait("Scenario", "P01-T18")]
    public async Task EveryAdapterCallIsAGet()
    {
        var sha = new string('a', 40);
        var (observer, handler) = Create(r => r.RequestUri!.AbsolutePath switch
        {
            var p when p.EndsWith("/branches", StringComparison.Ordinal) => FixtureHandler.Json($$$"""[{"name":"main","commit":{"sha":"{{{sha}}}"}}]"""),
            var p when p.EndsWith("/pulls", StringComparison.Ordinal) => FixtureHandler.Json($$$"""[{"number":1,"title":"t","state":"open","head":{"sha":"{{{sha}}}"},"base":{"ref":"main"}}]"""),
            var p when p.EndsWith("/runs", StringComparison.Ordinal) => FixtureHandler.Json("""{"workflow_runs":[]}"""),
            "/repositories/101" => FixtureHandler.Json(RepoJson(101, "acme/one")),
            _ => FixtureHandler.Json($$"""{"total_count":1,"repositories":[{{RepoJson(101, "acme/one")}}]}"""),
        });
        await observer.GetRepositoriesAsync(Installation, CancellationToken.None);
        await observer.GetRepositoryAsync(Installation, Repo, CancellationToken.None);
        await observer.GetRefsAsync(Installation, Repo, CancellationToken.None);
        await observer.GetPullRequestsAsync(Installation, Repo, CancellationToken.None);
        await observer.GetPipelinesAsync(Installation, Repo, CancellationToken.None);
        Assert.Equal(5, handler.Requests.Count);
        Assert.All(handler.Requests, r => Assert.Equal(HttpMethod.Get, r.Method));
    }
}
