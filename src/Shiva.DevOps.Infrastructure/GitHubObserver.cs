using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure;

/// <summary>
/// Narrow, read-only GitHub REST adapter. Disabled in Phase 1: it is never registered by dependency injection and is
/// exercised only against controlled HTTP fixtures. Only GET requests to an allowlisted set of paths on the fixed
/// origin https://api.github.com are possible; pagination links to any other host or path are refused.
/// </summary>
public sealed class GitHubObserver : IGitHubObserver
{
    public static readonly Uri Origin = new("https://api.github.com/");
    private const int MaxPages = 50;

    private static readonly string[] AllowedPathPrefixes =
    [
        "/installation/repositories",
        "/repositories/",
    ];

    private readonly HttpClient http;
    private readonly Func<CancellationToken, ValueTask<string?>> tokenSource;
    private readonly TimeProvider time;

    public GitHubObserver(HttpClient http, Func<CancellationToken, ValueTask<string?>> tokenSource, TimeProvider time)
    {
        if (http.BaseAddress is not null && http.BaseAddress != Origin)
        {
            throw new ArgumentException("The GitHub observer only talks to https://api.github.com.", nameof(http));
        }

        this.http = http;
        this.tokenSource = tokenSource;
        this.time = time;
        this.http.Timeout = TimeSpan.FromSeconds(30);
    }

    public ProviderMode Mode => ProviderMode.GitHub;

    public async Task<ObserverResult<ObservedRepository>> GetRepositoriesAsync(InstallationReference installation, CancellationToken cancellationToken)
    {
        var items = new List<ObservedRepository>();
        var url = new Uri(Origin, "/installation/repositories?per_page=100");
        long? total = null;
        for (var page = 0; page < MaxPages && url is not null; page++)
        {
            var response = await GetAsync(url, cancellationToken);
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

            url = response.Next;
        }

        var complete = url is null && total == items.Count;
        return new ObserverResult<ObservedRepository>(complete ? ObservationStatus.Complete : ObservationStatus.Partial, items, ObserverError.None, Mode, time.GetUtcNow());
    }

    public async Task<ObserverResult<ObservedRepository>> GetRepositoryAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken) =>
        await GetListAsync<ObservedRepository>(new Uri(Origin, $"/repositories/{Id(repository)}"), e => [ParseRepository(e)], cancellationToken, single: true);

    public Task<ObserverResult<ObservedRef>> GetRefsAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken) =>
        GetListAsync(new Uri(Origin, $"/repositories/{Id(repository)}/branches?per_page=100"),
            e => e.EnumerateArray().Select(b => new ObservedRef(RefNames.Validate(b.GetProperty("name").GetString()!),
                GitHashes.Validate(b.GetProperty("commit").GetProperty("sha").GetString()!, "sha"), null)).ToList(), cancellationToken);

    public Task<ObserverResult<ObservedPullRequest>> GetPullRequestsAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken) =>
        GetListAsync(new Uri(Origin, $"/repositories/{Id(repository)}/pulls?state=all&per_page=100"),
            e => e.EnumerateArray().Select(p => new ObservedPullRequest(
                p.GetProperty("number").GetInt32(),
                p.GetProperty("title").GetString() ?? string.Empty,
                p.GetProperty("state").GetString() == "open" ? PullRequestState.Open
                    : p.TryGetProperty("merged_at", out var merged) && merged.ValueKind == JsonValueKind.String ? PullRequestState.Merged : PullRequestState.Closed,
                GitHashes.Validate(p.GetProperty("head").GetProperty("sha").GetString()!, "sha"),
                RefNames.Validate(p.GetProperty("base").GetProperty("ref").GetString()!))).ToList(), cancellationToken);

    public Task<ObserverResult<ObservedPipeline>> GetPipelinesAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken) =>
        GetListAsync(new Uri(Origin, $"/repositories/{Id(repository)}/actions/runs?per_page=100"),
            e => e.GetProperty("workflow_runs").EnumerateArray().Select(r => new ObservedPipeline(
                r.GetProperty("id").GetInt64(),
                r.GetProperty("run_attempt").GetInt32(),
                r.GetProperty("name").GetString() ?? "workflow",
                GitHashes.Validate(r.GetProperty("head_sha").GetString()!, "sha"),
                ParseStatus(r.GetProperty("status").GetString()),
                ParseConclusion(r.TryGetProperty("conclusion", out var c) ? c.GetString() : null))).ToList(), cancellationToken);

    /// <summary>Validates that a URL may be requested: fixed origin, allowlisted path, no credentials or fragments.</summary>
    public static bool IsAllowed(Uri url) =>
        url.IsAbsoluteUri
        && url.Scheme == Uri.UriSchemeHttps
        && string.Equals(url.Host, Origin.Host, StringComparison.OrdinalIgnoreCase)
        && url.IsDefaultPort
        && string.IsNullOrEmpty(url.UserInfo)
        && string.IsNullOrEmpty(url.Fragment)
        && !url.AbsolutePath.Contains("..", StringComparison.Ordinal)
        && AllowedPathPrefixes.Any(p => url.AbsolutePath.StartsWith(p, StringComparison.Ordinal));

    private async Task<ObserverResult<T>> GetListAsync<T>(Uri url, Func<JsonElement, IReadOnlyList<T>> parse, CancellationToken ct, bool single = false)
    {
        var response = await GetAsync(url, ct);
        if (response.Error != ObserverError.None)
        {
            return ObserverResult<T>.Fail(response.Error, Mode, time.GetUtcNow(), response.RetryAfter);
        }

        try
        {
            var items = parse(response.Json!.RootElement);

            // Lists are capped at one page in Phase 1; more pages means the observation is partial, never complete.
            var status = response.Next is null || single ? ObservationStatus.Complete : ObservationStatus.Partial;
            return new ObserverResult<T>(status, items, ObserverError.None, Mode, time.GetUtcNow());
        }
        catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or FormatException or DomainValidationException)
        {
            return ObserverResult<T>.Fail(ObserverError.InvalidResponse, Mode, time.GetUtcNow());
        }
        finally
        {
            response.Json?.Dispose();
        }
    }

    private sealed record RawResponse(ObserverError Error, JsonDocument? Json, Uri? Next, TimeSpan? RetryAfter);

    private async Task<RawResponse> GetAsync(Uri url, CancellationToken ct)
    {
        if (!IsAllowed(url))
        {
            return new RawResponse(ObserverError.InvalidResponse, null, null, null);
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
                    return new RawResponse(ObserverError.InvalidResponse, null, null, null);
            }

            if (response.Content.Headers.ContentLength > 5_000_000)
            {
                return new RawResponse(ObserverError.InvalidResponse, null, null, null);
            }

            try
            {
                await using var stream = await response.Content.ReadAsStreamAsync(ct);
                var json = await JsonDocument.ParseAsync(stream, new JsonDocumentOptions { MaxDepth = 32 }, ct);
                var next = ParseNext(response);
                if (next is not null && !IsAllowed(next))
                {
                    json.Dispose();
                    return new RawResponse(ObserverError.InvalidResponse, null, null, null); // unsafe pagination link
                }

                return new RawResponse(ObserverError.None, json, next, null);
            }
            catch (JsonException)
            {
                return new RawResponse(ObserverError.InvalidResponse, null, null, null);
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
