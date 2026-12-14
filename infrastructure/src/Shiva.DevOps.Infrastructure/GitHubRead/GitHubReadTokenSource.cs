using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Shiva.DevOps.Infrastructure.GitHubWrite;

namespace Shiva.DevOps.Infrastructure.GitHubRead;

/// <summary>
/// SDM-P05-F01. Exchanges a JWT of the read-only GitHub App for an installation token <b>down-scoped</b> to the
/// allowlisted repositories with read permissions only. A response granting anything else (any write, any other
/// permission, or all repositories) is discarded. On any failure no token is returned, so the observer's request goes out
/// unauthenticated and GitHub answers 401/404: the sync reports an error and nothing is stored as authoritative.
/// Same transport rules as the observer: fixed origin, no redirects, bounded body. Cached until five minutes before expiry.
/// </summary>
public sealed class GitHubReadTokenSource : IDisposable
{
    public const int MaxBodyBytes = 64 * 1024;
    private static readonly Uri Origin = new("https://api.github.com/");
    private static readonly TimeSpan RenewBefore = TimeSpan.FromMinutes(5);

    /// <summary>The only permissions SDM ever asks the reader App for.</summary>
    public static readonly IReadOnlyDictionary<string, string> Requested = new Dictionary<string, string>
    {
        ["actions"] = "read", ["contents"] = "read", ["metadata"] = "read", ["pull_requests"] = "read",
    };

    private readonly GitHubReadOptions options;
    private readonly HttpClient http;
    private readonly TimeProvider time;
    private readonly SemaphoreSlim gate = new(1, 1);
    private (string Token, DateTimeOffset ExpiresAt)? cached;

    public GitHubReadTokenSource(GitHubReadOptions options, TimeProvider time)
        : this(options, GitHubObserver.CreateProductionHandler(), time)
    {
    }

    public GitHubReadTokenSource(GitHubReadOptions options, HttpMessageHandler transport, TimeProvider time)
    {
        GitHubObserver.EnsureNoAutomaticRedirects(transport);
        this.options = options;
        this.time = time;
        http = new HttpClient(transport, disposeHandler: true) { BaseAddress = Origin, Timeout = TimeSpan.FromSeconds(30) };
    }

    /// <summary>A read-only token for the configured installation, or null when none could be obtained safely.</summary>
    public async ValueTask<string?> TokenAsync(CancellationToken ct)
    {
        if (!options.Enabled)
        {
            return null;
        }

        await gate.WaitAsync(ct);
        try
        {
            return await CachedOrNewAsync(ct);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<string?> CachedOrNewAsync(CancellationToken ct)
    {
        if (cached is { } c && c.ExpiresAt - time.GetUtcNow() > RenewBefore)
        {
            return c.Token;
        }

        cached = await RequestAsync(ct);
        return cached?.Token;
    }

    private async Task<(string, DateTimeOffset)?> RequestAsync(CancellationToken ct)
    {
        using var request = TokenRequest();
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var body = response.StatusCode == HttpStatusCode.Created ? await ReadBoundedAsync(response, ct) : null;
            return body is null ? null : Parse(body, options.AllowedRepositoryIds);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return null;
        }
    }

    private HttpRequestMessage TokenRequest()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/app/installations/{options.InstallationId}/access_tokens");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", GitHubAppJwt.Create(options.AppId, options.PrivateKeyPath, time));
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.UserAgent.ParseAdd("Shiva-DevOps-Manager");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        var body = new { repository_ids = options.AllowedRepositoryIds.Order().ToArray(), permissions = Requested };
        request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        return request;
    }

    /// <summary>Accepts the token only when every granted permission is one we asked for, at read level, for selected repos.</summary>
    internal static (string, DateTimeOffset)? Parse(byte[] body, IReadOnlySet<long> allowed)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            var token = root.GetProperty("token").GetString();
            var expires = root.GetProperty("expires_at").GetDateTimeOffset();
            return string.IsNullOrEmpty(token) || !IsNarrow(root, allowed) ? null : (token, expires);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    private static bool IsNarrow(JsonElement root, IReadOnlySet<long> allowed)
    {
        if (!root.TryGetProperty("permissions", out var p) || !root.TryGetProperty("repository_selection", out var sel) || sel.GetString() != "selected")
        {
            return false;
        }

        var granted = p.EnumerateObject().ToList();
        var narrow = granted.Count > 0 && granted.All(g => Requested.TryGetValue(g.Name, out var level) && g.Value.GetString() == level);
        return narrow && ReposWithinAllowlist(root, allowed);
    }

    /// <summary>When GitHub lists the repositories of the token, each one must be on the allowlist.</summary>
    private static bool ReposWithinAllowlist(JsonElement root, IReadOnlySet<long> allowed) =>
        !root.TryGetProperty("repositories", out var repos)
        || repos.EnumerateArray().All(r => allowed.Contains(r.GetProperty("id").GetInt64()));

    private static async Task<byte[]?> ReadBoundedAsync(HttpResponseMessage response, CancellationToken ct)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > MaxBodyBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    public void Dispose()
    {
        http.Dispose();
        gate.Dispose();
    }
}
