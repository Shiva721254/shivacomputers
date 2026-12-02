using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Shiva.DevOps.Application;

namespace Shiva.DevOps.Infrastructure.GitHubWrite;

public sealed record PullRequestRef(long Number, string Url);

/// <summary>
/// P04-F04 pull-request client. Exactly two calls on the fixed origin https://api.github.com: list open PRs for a head
/// ref, and create a PR. No merge, review, label or any other endpoint exists here. Same transport rules as the
/// observer (no redirects, bounded body).
/// </summary>
public sealed class GitHubPullRequests : IDisposable
{
    public const int MaxBodyBytes = 256 * 1024;
    private readonly HttpClient http;

    public GitHubPullRequests() : this(GitHubObserver.CreateProductionHandler())
    {
    }

    public GitHubPullRequests(HttpMessageHandler transport)
    {
        GitHubObserver.EnsureNoAutomaticRedirects(transport);
        http = new HttpClient(transport, disposeHandler: true) { BaseAddress = new Uri("https://api.github.com/"), Timeout = TimeSpan.FromSeconds(30) };
    }

    public async Task<PullRequestRef?> FindOpenAsync(string token, string fullName, string head, CancellationToken ct)
    {
        var owner = fullName.Split('/')[0];
        using var request = Request(HttpMethod.Get, $"/repos/{fullName}/pulls?state=open&head={Uri.EscapeDataString($"{owner}:{head}")}", token);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new GitHubWriteException("pr_lookup_failed", $"GitHub refused the pull request lookup ({(int)response.StatusCode}).");
        }

        using var doc = JsonDocument.Parse(await ReadAsync(response, ct));
        var first = doc.RootElement.EnumerateArray().FirstOrDefault();
        return first.ValueKind == JsonValueKind.Object ? ToRef(first) : null;
    }

    public async Task<PullRequestRef> CreateAsync(string token, string fullName, string head, string baseRef, string title, string body, CancellationToken ct)
    {
        using var request = Request(HttpMethod.Post, $"/repos/{fullName}/pulls", token);
        request.Content = new StringContent(JsonSerializer.Serialize(new { title, head, @base = baseRef, body, maintainer_can_modify = false }), Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode != HttpStatusCode.Created)
        {
            throw new GitHubWriteException("pr_create_failed", $"GitHub refused to open the pull request ({(int)response.StatusCode}).");
        }

        using var doc = JsonDocument.Parse(await ReadAsync(response, ct));
        return ToRef(doc.RootElement);
    }

    private static PullRequestRef ToRef(JsonElement e)
    {
        var url = e.GetProperty("html_url").GetString() ?? string.Empty;
        if (!url.StartsWith("https://github.com/", StringComparison.Ordinal))
        {
            throw new GitHubWriteException("pr_unexpected", "Unexpected pull request URL.");
        }

        return new PullRequestRef(e.GetProperty("number").GetInt64(), url);
    }

    private static HttpRequestMessage Request(HttpMethod method, string path, string token)
    {
        var r = new HttpRequestMessage(method, path);
        r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        r.Headers.Accept.ParseAdd("application/vnd.github+json");
        r.Headers.UserAgent.ParseAdd("Shiva-DevOps-Manager");
        r.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        return r;
    }

    private static async Task<byte[]> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes)
            {
                throw new GitHubWriteException("response_too_large", "GitHub response exceeded the size limit.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    public void Dispose() => http.Dispose();
}
