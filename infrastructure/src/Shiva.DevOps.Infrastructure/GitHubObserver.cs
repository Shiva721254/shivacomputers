using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure;

/// <summary>
/// Marker for in-process HTTP test doubles that answer requests without network I/O and never issue requests of
/// their own. Only such fixtures, or a socket/client handler with redirects disabled, may back the GitHub observer.
/// </summary>
public interface IControlledHttpFixture;

/// <summary>The exact Phase 1 GET operations the adapter may perform.</summary>
public enum GitHubOperation
{
    InstallationRepositories = 0,
    Repository = 1,
    Branches = 2,
    PullRequests = 3,
    WorkflowRuns = 4,
}

/// <summary>A validated request: one approved operation, one repository (where applicable) and a page number.</summary>
public sealed record GitHubRequestScope(GitHubOperation Operation, long? RepositoryId, int Page);

/// <summary>
/// Narrow, read-only GitHub REST adapter. Disabled in Phase 1: it is never registered by dependency injection and is
/// exercised only against controlled HTTP fixtures. Only GET requests matching an exact approved endpoint shape on the
/// fixed origin https://api.github.com are possible. Pagination links must keep the same operation, repository and
/// fixed query, and may only advance the page. The adapter owns its transport, which cannot follow redirects; 3xx
/// responses are rejected; response bodies are size-capped.
/// </summary>
public sealed partial class GitHubObserver : IGitHubObserver
{
    public static readonly Uri Origin = new("https://api.github.com/");
    public const int MaxPages = 50;
    public const int MaxBodyBytes = 5_000_000;
    private const string PerPage = "100";

    private readonly HttpClient http;
    private readonly Func<CancellationToken, ValueTask<string?>> tokenSource;
    private readonly TimeProvider time;

    private GitHubObserver(HttpMessageHandler transport, Func<CancellationToken, ValueTask<string?>> tokenSource, TimeProvider time)
    {
        EnsureNoAutomaticRedirects(transport);
        this.http = new HttpClient(transport, disposeHandler: true) { BaseAddress = Origin, Timeout = TimeSpan.FromSeconds(30) };
        this.tokenSource = tokenSource;
        this.time = time;
    }

    /// <summary>True for every constructed instance: construction fails unless the transport cannot follow redirects.</summary>
    public bool AutomaticRedirectsDisabled => true;

    /// <summary>
    /// The only production construction path. The adapter owns its transport: a <see cref="SocketsHttpHandler"/> with
    /// automatic redirects disabled, no cookies and no decompression (so the body limit applies to wire bytes).
    /// Still disabled in Phase 1: nothing in application startup calls this.
    /// </summary>
    public static GitHubObserver CreateProduction(Func<CancellationToken, ValueTask<string?>> tokenSource, TimeProvider time) =>
        new(CreateProductionHandler(), tokenSource, time);

    /// <summary>The production transport configuration (exposed so it can be inspected and tested).</summary>
    public static SocketsHttpHandler CreateProductionHandler() => new()
    {
        AllowAutoRedirect = false,
        MaxAutomaticRedirections = 1,          // irrelevant while redirects are off; never a chain
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.None,
        ConnectTimeout = TimeSpan.FromSeconds(10),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        MaxResponseHeadersLength = 64,         // KiB
        MaxConnectionsPerServer = 4,
    };

    /// <summary>
    /// Controlled transport for verification only (fixtures and isolated loopback servers). The same transport contract
    /// is enforced: a redirect-capable transport is refused before any request can be made.
    /// </summary>
    public static GitHubObserver ForControlledTransport(HttpMessageHandler transport, Func<CancellationToken, ValueTask<string?>> tokenSource, TimeProvider time) =>
        new(transport, tokenSource, time);

    /// <summary>
    /// Enforces the no-redirect transport contract. Accepted: <see cref="SocketsHttpHandler"/> or
    /// <see cref="HttpClientHandler"/> with <c>AllowAutoRedirect == false</c>, or a handler that declares itself an
    /// <see cref="IControlledHttpFixture"/> (an in-process test double that answers without network I/O).
    /// Refused: any delegating handler chain (it could re-issue requests) and every other handler type.
    /// </summary>
    public static void EnsureNoAutomaticRedirects(HttpMessageHandler transport)
    {
        ArgumentNullException.ThrowIfNull(transport);
        var allowed = transport switch
        {
            DelegatingHandler => false,
            SocketsHttpHandler sockets => !sockets.AllowAutoRedirect,
            HttpClientHandler client => !client.AllowAutoRedirect,
            IControlledHttpFixture => true,
            _ => false,
        };
        if (!allowed)
        {
            throw new ArgumentException("The GitHub observer requires a transport that cannot follow redirects (AllowAutoRedirect = false).", nameof(transport));
        }
    }

    public ProviderMode Mode => ProviderMode.GitHub;

    public async Task<ObserverResult<ObservedRepository>> GetRepositoriesAsync(InstallationReference installation, CancellationToken cancellationToken)
    {
        var items = new List<ObservedRepository>();
        Uri? url = new(Origin, "/installation/repositories?per_page=100");
        var scope = new GitHubRequestScope(GitHubOperation.InstallationRepositories, null, 1);
        long? total = null;
        for (var page = 0; page < MaxPages && url is not null; page++)
        {
            var response = await GetAsync(url, scope, cancellationToken);
            if (response.Error == ObserverError.NotModified)
            {
                return ObserverResult<ObservedRepository>.NotModified(Mode, time.GetUtcNow());
            }

            if (response.Error != ObserverError.None)
            {
                // A failure after some pages is not an authoritative inventory: report partial when anything was read.
                return items.Count > 0 && response.Error is not ObserverError.RateLimited
                    ? new ObserverResult<ObservedRepository>(ObservationStatus.Partial, items, ObserverError.None, Mode, time.GetUtcNow())
                    : ObserverResult<ObservedRepository>.Fail(response.Error, Mode, time.GetUtcNow(), response.RetryAfter);
            }

            try
            {
                total ??= response.Json!.RootElement.GetProperty("total_count").GetInt64();
                foreach (var element in response.Json!.RootElement.GetProperty("repositories").EnumerateArray())
                {
                    items.Add(ParseRepository(element));
                }
            }
            catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException or DomainValidationException)
            {
                return ObserverResult<ObservedRepository>.Fail(ObserverError.InvalidResponse, Mode, time.GetUtcNow());
            }
            finally
            {
                response.Json?.Dispose();
            }

            (url, scope) = (response.Next, response.NextScope ?? scope);
        }

        var complete = url is null && total == items.Count;
        return new ObserverResult<ObservedRepository>(complete ? ObservationStatus.Complete : ObservationStatus.Partial, items, ObserverError.None, Mode, time.GetUtcNow());
    }

    public async Task<ObserverResult<ObservedRepository>> GetRepositoryAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken) =>
        await GetListAsync<ObservedRepository>(new Uri(Origin, $"/repositories/{Id(repository)}"), Scope(GitHubOperation.Repository, repository), e => [ParseRepository(e)], cancellationToken, single: true);

    public Task<ObserverResult<ObservedRef>> GetRefsAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken) =>
        GetListAsync(new Uri(Origin, $"/repositories/{Id(repository)}/branches?per_page=100"), Scope(GitHubOperation.Branches, repository),
            e => e.EnumerateArray().Select(b => new ObservedRef(RefNames.Validate(b.GetProperty("name").GetString()!),
                GitHashes.Validate(b.GetProperty("commit").GetProperty("sha").GetString()!, "sha"), null)).ToList(), cancellationToken);

    public Task<ObserverResult<ObservedPullRequest>> GetPullRequestsAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken) =>
        GetListAsync(new Uri(Origin, $"/repositories/{Id(repository)}/pulls?state=all&per_page=100"), Scope(GitHubOperation.PullRequests, repository),
            e => e.EnumerateArray().Select(p => new ObservedPullRequest(
                p.GetProperty("number").GetInt32(),
                p.GetProperty("title").GetString() ?? string.Empty,
                p.GetProperty("state").GetString() == "open" ? PullRequestState.Open
                    : p.TryGetProperty("merged_at", out var merged) && merged.ValueKind == JsonValueKind.String ? PullRequestState.Merged : PullRequestState.Closed,
                GitHashes.Validate(p.GetProperty("head").GetProperty("sha").GetString()!, "sha"),
                RefNames.Validate(p.GetProperty("base").GetProperty("ref").GetString()!))).ToList(), cancellationToken);

    public Task<ObserverResult<ObservedPipeline>> GetPipelinesAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken) =>
        GetListAsync(new Uri(Origin, $"/repositories/{Id(repository)}/actions/runs?per_page=100"), Scope(GitHubOperation.WorkflowRuns, repository),
            e => e.GetProperty("workflow_runs").EnumerateArray().Select(r => new ObservedPipeline(
                r.GetProperty("id").GetInt64(),
                r.GetProperty("run_attempt").GetInt32(),
                r.GetProperty("name").GetString() ?? "workflow",
                GitHashes.Validate(r.GetProperty("head_sha").GetString()!, "sha"),
                ParseStatus(r.GetProperty("status").GetString()),
                ParseConclusion(r.TryGetProperty("conclusion", out var c) ? c.GetString() : null))).ToList(), cancellationToken);

    /// <summary>True when the URL matches one exact approved Phase 1 endpoint shape.</summary>
    public static bool IsAllowed(Uri url) => TryParseScope(url, out _);

    /// <summary>
    /// Parses a URL into an approved request scope. Rejects: other schemes, hosts, ports, user info, fragments,
    /// percent-encoding, backslashes, dot segments, empty segments, unknown paths, malformed repository IDs and any
    /// query parameter that is not exactly the one the operation permits.
    /// </summary>
    public static bool TryParseScope(Uri url, out GitHubRequestScope scope)
    {
        scope = null!;
        if (!url.IsAbsoluteUri || url.Scheme != Uri.UriSchemeHttps || !string.Equals(url.Host, Origin.Host, StringComparison.Ordinal)
            || !url.IsDefaultPort || !string.IsNullOrEmpty(url.UserInfo) || !string.IsNullOrEmpty(url.Fragment))
        {
            return false;
        }

        var raw = url.OriginalString;
        if (raw.IndexOfAny(['%', '\\', '@', '#', ' ']) >= 0 || !raw.StartsWith("https://api.github.com/", StringComparison.Ordinal))
        {
            return false;
        }

        var path = url.AbsolutePath;
        var match = PathShape().Match(path);
        if (!match.Success || !string.Equals(raw.Split('?')[0], "https://api.github.com" + path, StringComparison.Ordinal))
        {
            return false;
        }

        long? repositoryId = null;
        if (match.Groups["id"].Success)
        {
            if (!long.TryParse(match.Groups["id"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
            {
                return false;
            }

            repositoryId = id;
        }

        var operation = match.Groups["inst"].Success ? GitHubOperation.InstallationRepositories
            : match.Groups["tail"].Value switch
            {
                "" => GitHubOperation.Repository,
                "/branches" => GitHubOperation.Branches,
                "/pulls" => GitHubOperation.PullRequests,
                "/actions/runs" => GitHubOperation.WorkflowRuns,
                _ => (GitHubOperation)(-1),
            };
        if (!Enum.IsDefined(operation))
        {
            return false;
        }

        // Query: exact keys per operation; per_page fixed at 100; state fixed at "all"; page 2..MaxPages.
        var query = url.Query.TrimStart('?');
        var pairs = query.Length == 0 ? [] : query.Split('&');
        var seen = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in pairs)
        {
            var kv = pair.Split('=');
            if (kv.Length != 2 || kv[0].Length == 0 || !seen.TryAdd(kv[0], kv[1]))
            {
                return false;
            }
        }

        string[] allowed = operation switch
        {
            GitHubOperation.Repository => [],
            GitHubOperation.PullRequests => ["per_page", "state", "page"],
            _ => ["per_page", "page"],
        };
        if (seen.Keys.Any(k => !allowed.Contains(k))
            || (operation != GitHubOperation.Repository && (!seen.TryGetValue("per_page", out var perPage) || perPage != PerPage))
            || (operation == GitHubOperation.PullRequests && (!seen.TryGetValue("state", out var state) || state != "all")))
        {
            return false;
        }

        var page = 1;
        if (seen.TryGetValue("page", out var pageText)
            && (!int.TryParse(pageText, NumberStyles.None, CultureInfo.InvariantCulture, out page) || page < 2 || page > MaxPages || pageText.StartsWith('0')))
        {
            return false;
        }

        scope = new GitHubRequestScope(operation, repositoryId, page);
        return true;
    }

    /// <summary>A pagination link may only advance the page of the very same operation and repository.</summary>
    public static bool IsValidNext(GitHubRequestScope current, Uri next, out GitHubRequestScope nextScope) =>
        TryParseScope(next, out nextScope)
        && nextScope.Operation == current.Operation
        && nextScope.RepositoryId == current.RepositoryId
        && nextScope.Operation != GitHubOperation.Repository
        && nextScope.Page == current.Page + 1;

    [GeneratedRegex(@"^(?:(?<inst>/installation/repositories)|/repositories/(?<id>[1-9][0-9]{0,18})(?<tail>|/branches|/pulls|/actions/runs))$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex PathShape();

    private static GitHubRequestScope Scope(GitHubOperation operation, RepositoryReference repository) =>
        new(operation, ExternalIds.Validate(repository.ExternalId, "externalId"), 1);

    private async Task<ObserverResult<T>> GetListAsync<T>(Uri url, GitHubRequestScope scope, Func<JsonElement, IReadOnlyList<T>> parse, CancellationToken ct, bool single = false)
    {
        var items = new List<T>();
        Uri? nextUrl = url;
        var limit = single ? 1 : MaxPages;
        for (var page = 0; page < limit && nextUrl is not null; page++)
        {
            var step = await FetchPageAsync(nextUrl, scope, parse, items, ct);
            if (step.EarlyResult is not null)
            {
                return step.EarlyResult;
            }

            (nextUrl, scope) = (step.NextUrl, step.NextScope);
        }

        var status = single || nextUrl is null ? ObservationStatus.Complete : ObservationStatus.Partial;
        return new ObserverResult<T>(status, items, ObserverError.None, Mode, time.GetUtcNow());
    }

    private async Task<(ObserverResult<T>? EarlyResult, Uri? NextUrl, GitHubRequestScope NextScope)> FetchPageAsync<T>(
        Uri url, GitHubRequestScope scope, Func<JsonElement, IReadOnlyList<T>> parse, List<T> items, CancellationToken ct)
    {
        var response = await GetAsync(url, scope, ct);
        var errorResult = MapPageError(response, items);
        if (errorResult is not null)
        {
            return (errorResult, null, scope);
        }

        if (!TryAppendPage(response, parse, items))
        {
            return (ObserverResult<T>.Fail(ObserverError.InvalidResponse, Mode, time.GetUtcNow()), null, scope);
        }

        return (null, response.Next, response.NextScope ?? scope);
    }

    private ObserverResult<T>? MapPageError<T>(RawResponse response, List<T> items)
    {
        if (response.Error == ObserverError.None)
        {
            return null;
        }

        if (response.Error == ObserverError.NotModified)
        {
            // No local body cache exists in the adapter: report "not modified" without items so the caller keeps its
            // persisted observations and never treats an empty list as authoritative.
            return ObserverResult<T>.NotModified(Mode, time.GetUtcNow());
        }

        return items.Count > 0 && response.Error is not ObserverError.RateLimited
            ? new ObserverResult<T>(ObservationStatus.Partial, items, ObserverError.None, Mode, time.GetUtcNow())
            : ObserverResult<T>.Fail(response.Error, Mode, time.GetUtcNow(), response.RetryAfter);
    }

    private static bool TryAppendPage<T>(RawResponse response, Func<JsonElement, IReadOnlyList<T>> parse, List<T> items)
    {
        try
        {
            items.AddRange(parse(response.Json!.RootElement));
            return true;
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException or DomainValidationException)
        {
            return false;
        }
        finally
        {
            response.Json?.Dispose();
        }
    }

    private sealed record RawResponse(ObserverError Error, JsonDocument? Json, Uri? Next, TimeSpan? RetryAfter, GitHubRequestScope? NextScope = null);

    private static readonly RawResponse Invalid = new(ObserverError.InvalidResponse, null, null, null);

    private async Task<RawResponse> GetAsync(Uri url, GitHubRequestScope expected, CancellationToken ct)
    {
        if (!TryParseScope(url, out var scope) || scope != expected)
        {
            return Invalid;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("shiva-devops-manager", "0.1"));
        var token = await tokenSource(ct);
        if (!string.IsNullOrEmpty(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new RawResponse(ObserverError.ProviderUnavailable, null, null, null);
        }

        using (response)
        {
            // Defense in depth: the transport cannot follow redirects (see EnsureNoAutomaticRedirects); should a final URI
            // ever differ from the validated one, the response is still rejected.
            if (response.RequestMessage?.RequestUri is { } final && final != url)
            {
                return Invalid;
            }

            var retryAfter = ParseRetryAfter(response);
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK:
                    break;
                case HttpStatusCode.NotModified:
                    return new RawResponse(ObserverError.NotModified, null, null, null);
                case HttpStatusCode.Unauthorized:
                    return new RawResponse(ObserverError.Unauthorized, null, null, null);
                case HttpStatusCode.Forbidden:
                    var limited = retryAfter is not null
                        || (response.Headers.TryGetValues("x-ratelimit-remaining", out var remaining) && remaining.FirstOrDefault() == "0");
                    return new RawResponse(limited ? ObserverError.RateLimited : ObserverError.PermissionDenied, null, null, retryAfter);
                case HttpStatusCode.NotFound:
                    return new RawResponse(ObserverError.NotFound, null, null, null);
                case HttpStatusCode.TooManyRequests:
                    return new RawResponse(ObserverError.RateLimited, null, null, retryAfter ?? TimeSpan.FromSeconds(60));
                case >= HttpStatusCode.InternalServerError:
                    return new RawResponse(ObserverError.ProviderUnavailable, null, null, retryAfter);
                default:
                    return Invalid; // includes every 3xx redirect: destinations are never followed
            }

            if (response.Content.Headers.ContentLength > MaxBodyBytes)
            {
                return Invalid;
            }

            try
            {
                // Enforce the body limit on the bytes actually received, also when Content-Length is absent or wrong.
                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                using var buffer = new MemoryStream();
                var chunk = new byte[81920];
                int read;
                while ((read = await stream.ReadAsync(chunk, ct)) > 0)
                {
                    if (buffer.Length + read > MaxBodyBytes)
                    {
                        return Invalid;
                    }

                    buffer.Write(chunk, 0, read);
                }

                buffer.Position = 0;
                var next = ParseNext(response);
                GitHubRequestScope? nextScope = null;
                if (next is not null && !IsValidNext(scope, next, out nextScope))
                {
                    return Invalid; // pagination may not change host, operation, repository or skip pages
                }

                var json = await JsonDocument.ParseAsync(buffer, new JsonDocumentOptions { MaxDepth = 32 }, ct);
                return new RawResponse(ObserverError.None, json, next, null, nextScope);
            }
            catch (JsonException)
            {
                return Invalid;
            }
        }
    }

    private TimeSpan? ParseRetryAfter(HttpResponseMessage response)
    {
        if (response.Headers.RetryAfter?.Delta is { } delta)
        {
            return delta;
        }

        if (response.Headers.TryGetValues("x-ratelimit-reset", out var reset) && long.TryParse(reset.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var epoch)
            && response.Headers.TryGetValues("x-ratelimit-remaining", out var remaining) && remaining.FirstOrDefault() == "0")
        {
            var wait = DateTimeOffset.FromUnixTimeSeconds(epoch) - time.GetUtcNow();
            return wait > TimeSpan.Zero ? wait : TimeSpan.FromSeconds(1);
        }

        return null;
    }

    private static Uri? ParseNext(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Link", out var values))
        {
            return null;
        }

        foreach (var part in string.Join(",", values).Split(','))
        {
            var segments = part.Split(';');
            if (segments.Length >= 2 && segments.Skip(1).Any(s => s.Trim() == "rel=\"next\""))
            {
                var raw = segments[0].Trim().TrimStart('<').TrimEnd('>');
                return Uri.TryCreate(raw, UriKind.Absolute, out var uri) ? uri : new Uri("https://invalid.invalid/");
            }
        }

        return null;
    }

    private static ObservedRepository ParseRepository(JsonElement e)
    {
        var owner = e.GetProperty("owner");
        var visibility = e.TryGetProperty("visibility", out var v) ? v.GetString() : null;
        return new ObservedRepository(
            ExternalIds.Validate(e.GetProperty("id").GetInt64(), "id"),
            new ObservedAccount(ExternalIds.Validate(owner.GetProperty("id").GetInt64(), "owner.id"), GitHubAccount.ValidateLogin(owner.GetProperty("login").GetString()!),
                owner.GetProperty("type").GetString() == "Organization" ? GitHubAccountType.Organization : GitHubAccountType.User),
            Repository.ValidateName(e.GetProperty("full_name").GetString()!),
            visibility switch
            {
                "public" => RepositoryVisibility.Public,
                "internal" => RepositoryVisibility.Internal,
                "private" => RepositoryVisibility.Private,
                _ => e.GetProperty("private").GetBoolean() ? RepositoryVisibility.Private : RepositoryVisibility.Public,
            },
            RefNames.Validate(e.GetProperty("default_branch").GetString()!),
            e.GetProperty("archived").GetBoolean());
    }

    private static PipelineStatus ParseStatus(string? value) => value switch
    {
        "completed" => PipelineStatus.Completed,
        "in_progress" => PipelineStatus.InProgress,
        _ => PipelineStatus.Queued,
    };

    private static PipelineConclusion ParseConclusion(string? value) => value switch
    {
        null => PipelineConclusion.None,
        "success" => PipelineConclusion.Success,
        "failure" => PipelineConclusion.Failure,
        "cancelled" => PipelineConclusion.Cancelled,
        "skipped" => PipelineConclusion.Skipped,
        "timed_out" => PipelineConclusion.TimedOut,
        "action_required" => PipelineConclusion.ActionRequired,
        _ => PipelineConclusion.Neutral,
    };

    private static string Id(RepositoryReference repository) =>
        ExternalIds.Validate(repository.ExternalId, "externalId").ToString(CultureInfo.InvariantCulture);
}
