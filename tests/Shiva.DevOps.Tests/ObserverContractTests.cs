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
    [InlineData("https://api.github.com/installation/repositories?per_page=100", true)]
    [InlineData("https://api.github.com/repositories/1/branches?per_page=100", true)]
    [InlineData("https://api.github.com/repositories/1/branches", false)]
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

    // ---- SDM-P01-R01 / F03: exact endpoint shapes, pagination scope, redirects and body limits ----------------

    private static string BranchesJson(params string[] names) =>
        "[" + string.Join(",", names.Select((n, i) => $$$"""{"name":"{{{n}}}","commit":{"sha":"{{{new string((char)('a' + i), 40)}}}"}}""")) + "]";

    [Theory]
    [Trait("Scenario", "R01-T11")]
    [InlineData("https://api.github.com/repositories/999/branches?per_page=100&page=2")]          // other repository
    [InlineData("https://api.github.com/repositories/101/pulls?state=all&per_page=100&page=2")]   // other operation
    [InlineData("https://api.github.com/installation/repositories?per_page=100&page=2")]          // other operation
    [InlineData("https://api.github.com/repositories/101/branches?per_page=100&page=3")]          // skips a page
    [InlineData("https://api.github.com/repositories/101/branches?per_page=100&page=1")]          // goes backwards
    [InlineData("https://api.github.com/repositories/101/branches?per_page=50&page=2")]           // changes page size
    [InlineData("https://api.github.com/repositories/101/branches?per_page=100&page=2&sha=main")] // adds a parameter
    public async Task PaginationCannotSwitchRepositoryOrOperation(string next)
    {
        var (observer, handler) = Create(_ => FixtureHandler.Json(BranchesJson("main"), link: $"<{next}>; rel=\"next\""));
        var result = await observer.GetRefsAsync(Installation, Repo, CancellationToken.None);
        Assert.Equal(ObserverError.InvalidResponse, result.Error);
        Assert.Empty(result.Items);
        Assert.Single(handler.Requests);   // the hostile link is never requested
    }

    [Fact]
    [Trait("Scenario", "R01-T11")]
    public async Task InventoryPaginationMustAdvanceTheSameOperation()
    {
        var (observer, handler) = Create(_ => FixtureHandler.Json($$"""{"total_count":2,"repositories":[{{RepoJson(101, "acme/one")}}]}""",
            link: "<https://api.github.com/repositories/101/branches?per_page=100&page=2>; rel=\"next\""));
        var result = await observer.GetRepositoriesAsync(Installation, CancellationToken.None);
        Assert.NotEqual(ObservationStatus.Complete, result.Status);
        Assert.Single(handler.Requests);
        Assert.True(GitHubObserver.IsValidNext(new GitHubRequestScope(GitHubOperation.Branches, 101, 1),
            new Uri("https://api.github.com/repositories/101/branches?per_page=100&page=2"), out _));
    }

    [Theory]
    [Trait("Scenario", "R01-T12")]
    [InlineData("http://api.github.com/installation/repositories?per_page=100")]
    [InlineData("https://api.github.com:8443/installation/repositories?per_page=100")]
    [InlineData("https://API.GITHUB.COM/installation/repositories?per_page=100")]
    [InlineData("https://api.github.com.evil.test/installation/repositories?per_page=100")]
    [InlineData("https://user:pass@api.github.com/installation/repositories?per_page=100")]
    [InlineData("https://api.github.com/installation/repositories?per_page=100#x")]
    [InlineData("https://api.github.com/repositories/101/../../user")]
    [InlineData("https://api.github.com/repositories/101/%2e%2e/branches?per_page=100")]
    [InlineData("https://api.github.com/repositories/101%2Fbranches?per_page=100")]
    [InlineData("https://api.github.com/repositories//branches?per_page=100")]
    [InlineData("https://api.github.com/repositories/0/branches?per_page=100")]
    [InlineData("https://api.github.com/repositories/0101/branches?per_page=100")]
    [InlineData("https://api.github.com/repositories/-1/branches?per_page=100")]
    [InlineData("https://api.github.com/repositories/99999999999999999999/branches?per_page=100")]
    [InlineData("https://api.github.com/repositories/acme/branches?per_page=100")]
    [InlineData("https://api.github.com/repositories/101/branches/main")]
    [InlineData("https://api.github.com/repositories/101/contents/README.md")]
    [InlineData("https://api.github.com/repositories/101/git/refs?per_page=100")]
    [InlineData("https://api.github.com/repositories/101/branches")]
    [InlineData("https://api.github.com/repositories/101/branches?per_page=100&per_page=100")]
    [InlineData("https://api.github.com/repositories/101/pulls?state=open&per_page=100")]
    [InlineData("https://api.github.com/repositories/101?per_page=100")]
    [InlineData("https://api.github.com/repositories/101/branches?per_page=100&page=51")]
    [InlineData("https://api.github.com/user/installations")]
    [InlineData("https://api.github.com/graphql")]
    public void UnsafeEndpointAndDestinationVariantsAreRejected(string url) =>
        Assert.False(GitHubObserver.IsAllowed(new Uri(url)), url);

    [Theory]
    [Trait("Scenario", "R01-T12")]
    [InlineData("https://api.github.com/installation/repositories?per_page=100")]
    [InlineData("https://api.github.com/installation/repositories?per_page=100&page=2")]
    [InlineData("https://api.github.com/repositories/101")]
    [InlineData("https://api.github.com/repositories/101/branches?per_page=100")]
    [InlineData("https://api.github.com/repositories/101/pulls?state=all&per_page=100")]
    [InlineData("https://api.github.com/repositories/101/actions/runs?per_page=100&page=50")]
    public void ExactApprovedShapesAreAccepted(string url) => Assert.True(GitHubObserver.IsAllowed(new Uri(url)), url);

    [Theory]
    [Trait("Scenario", "R01-T13")]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    public async Task RedirectResponsesAreNeverFollowed(HttpStatusCode status)
    {
        var (observer, handler) = Create(_ =>
        {
            var r = new HttpResponseMessage(status);
            r.Headers.Location = new Uri("https://evil.test/steal");
            return r;
        });
        var result = await observer.GetRefsAsync(Installation, Repo, CancellationToken.None);
        Assert.Equal(ObserverError.InvalidResponse, result.Error);
        Assert.Single(handler.Requests);
        Assert.DoesNotContain(handler.Requests, r => r.Uri.Host != "api.github.com");
    }

    [Fact]
    [Trait("Scenario", "R01-T13")]
    public async Task AResponseFromAFollowedRedirectIsRejected()
    {
        // Simulates a misconfigured handler that silently followed a redirect to another destination.
        var (observer, _) = Create(_ =>
        {
            var r = FixtureHandler.Json(BranchesJson("main"));
            r.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://evil.test/repositories/101/branches?per_page=100");
            return r;
        });
        var result = await observer.GetRefsAsync(Installation, Repo, CancellationToken.None);
        Assert.Equal(ObserverError.InvalidResponse, result.Error);
        Assert.Empty(result.Items);
    }

    [Fact]
    [Trait("Scenario", "R01-T14")]
    public async Task OversizedBodyWithoutContentLengthIsRejected()
    {
        var (observer, _) = Create(_ =>
        {
            var content = new StreamContent(new UnboundedJsonStream(GitHubObserver.MaxBodyBytes + 1024));
            Assert.Null(content.Headers.ContentLength);   // no Content-Length: the limit must be enforced while reading
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        });
        var result = await observer.GetRefsAsync(Installation, Repo, CancellationToken.None);
        Assert.Equal(ObserverError.InvalidResponse, result.Error);
        Assert.Empty(result.Items);
    }

    [Fact]
    [Trait("Scenario", "R01-T14")]
    public async Task DeclaredOversizedBodyIsRejectedAndNormalBodyAccepted()
    {
        var (big, _) = Create(_ =>
        {
            var r = FixtureHandler.Json("[]");
            r.Content.Headers.ContentLength = GitHubObserver.MaxBodyBytes + 1;
            return r;
        });
        Assert.Equal(ObserverError.InvalidResponse, (await big.GetRefsAsync(Installation, Repo, CancellationToken.None)).Error);
        var (ok, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(BranchesJson("main", "develop")))),
        });
        var accepted = await ok.GetRefsAsync(Installation, Repo, CancellationToken.None);
        Assert.Equal(ObservationStatus.Complete, accepted.Status);
        Assert.Equal(2, accepted.Items.Count);
    }

    [Fact]
    [Trait("Scenario", "R01-T09")]
    public async Task NotModifiedIsReportedWithoutPretendingToBeComplete()
    {
        var (observer, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.NotModified));
        var refs = await observer.GetRefsAsync(Installation, Repo, CancellationToken.None);
        Assert.Equal(ObserverError.NotModified, refs.Error);
        Assert.Equal(ObservationStatus.Stale, refs.Status);
        Assert.Empty(refs.Items);
        Assert.False(CollectionState.Of(refs).IsAuthoritative);
        var inventory = await observer.GetRepositoriesAsync(Installation, CancellationToken.None);
        Assert.Equal(ObserverError.NotModified, inventory.Error);
        Assert.NotEqual(ObservationStatus.Complete, inventory.Status);
    }

    [Fact]
    [Trait("Scenario", "R01-T14")]
    public async Task CancellationIsHonoured()
    {
        using var cts = new CancellationTokenSource();
        var (observer, _) = Create(_ =>
        {
            cts.Cancel();
            return FixtureHandler.Json(BranchesJson("main"));
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => observer.GetRefsAsync(Installation, Repo, cts.Token));
    }
}

/// <summary>Non-seekable stream of arbitrary length with no Content-Length: a JSON array opener followed by spaces.</summary>
internal sealed class UnboundedJsonStream(long length) : Stream
{
    private long position;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => position; set => throw new NotSupportedException(); }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = (int)Math.Min(count, length - position);
        for (var i = 0; i < n; i++)
        {
            buffer[offset + i] = position + i == 0 ? (byte)'[' : (byte)' ';
        }

        position += n;
        return n;
    }

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
