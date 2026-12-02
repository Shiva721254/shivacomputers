using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Shiva.DevOps.Application;

namespace Shiva.DevOps.Infrastructure.GitHubWrite;

/// <summary>Used when <c>GitHub:WriteMode=Off</c>: SDM cannot write to GitHub at all.</summary>
public sealed class DisabledGitHubWriteTokens : IGitHubWriteTokens
{
    public bool Enabled => false;

    public Task<GitHubWriteToken> TokenForAsync(long installationId, long repositoryId, CancellationToken ct) =>
        throw new GitHubWriteException("github_write_disabled", "GitHub writes are switched off (GitHub:WriteMode=Off).");
}

/// <summary>
/// SDM-P04-F01. Signs a GitHub App JWT (RS256, ≤ 9 minutes) with the private key read from disk and exchanges it for
/// an installation token <b>down-scoped</b> to one allowlisted repository with only contents:write and
/// pull_requests:write. A response granting anything broader is refused. Same transport rules as the observer: fixed
/// origin, no redirects, bounded body. Tokens are cached in memory until five minutes before expiry.
/// </summary>
public sealed class GitHubAppTokenSource : IGitHubWriteTokens, IDisposable
{
    public const int MaxBodyBytes = 64 * 1024;
    private static readonly Uri Origin = new("https://api.github.com/");
    private static readonly Dictionary<string, string> Requested = new() { ["contents"] = "write", ["pull_requests"] = "write" };

    private readonly GitHubWriteOptions options;
    private readonly HttpClient http;
    private readonly TimeProvider time;
    private readonly ConcurrentDictionary<long, GitHubWriteToken> cache = new();

    public GitHubAppTokenSource(GitHubWriteOptions options, TimeProvider time)
        : this(options, GitHubObserver.CreateProductionHandler(), time)
    {
    }

    public GitHubAppTokenSource(GitHubWriteOptions options, HttpMessageHandler transport, TimeProvider time)
    {
        GitHubObserver.EnsureNoAutomaticRedirects(transport);
        this.options = options;
        this.time = time;
        http = new HttpClient(transport, disposeHandler: true) { BaseAddress = Origin, Timeout = TimeSpan.FromSeconds(30) };
    }

    public bool Enabled => options.Enabled;

    public async Task<GitHubWriteToken> TokenForAsync(long installationId, long repositoryId, CancellationToken ct)
    {
        if (!options.Enabled)
        {
            throw new GitHubWriteException("github_write_disabled", "GitHub writes are switched off (GitHub:WriteMode=Off).");
        }

        if (!options.AllowedRepositoryIds.Contains(repositoryId) || installationId <= 0)
        {
            throw new GitHubWriteException("repository_not_allowed", "This repository is not on the GitHub write allowlist.");
        }

        if (cache.TryGetValue(repositoryId, out var cached) && cached.ExpiresAt - time.GetUtcNow() > TimeSpan.FromMinutes(5))
        {
            return cached;
        }

        var token = await RequestAsync(installationId, repositoryId, ct);
        cache[repositoryId] = token;
        return token;
    }

    private async Task<GitHubWriteToken> RequestAsync(long installationId, long repositoryId, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/app/installations/{installationId}/access_tokens");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AppJwt());
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.UserAgent.ParseAdd("Shiva-DevOps-Manager");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        request.Content = new StringContent(JsonSerializer.Serialize(new { repository_ids = new[] { repositoryId }, permissions = Requested }), Encoding.UTF8, "application/json");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        if (response.StatusCode != HttpStatusCode.Created)
        {
            throw new GitHubWriteException("token_refused", $"GitHub refused the installation token ({(int)response.StatusCode}).");
        }

        return Parse(await ReadBoundedAsync(response, ct), repositoryId);
    }

    private static GitHubWriteToken Parse(byte[] body, long repositoryId)
    {
        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        var token = root.GetProperty("token").GetString();
        var expires = root.GetProperty("expires_at").GetDateTimeOffset();
        var granted = root.TryGetProperty("permissions", out var p) ? p.EnumerateObject().ToDictionary(x => x.Name, x => x.Value.GetString()) : null;
        if (string.IsNullOrEmpty(token) || granted is null || granted.Any(g => !Requested.TryGetValue(g.Key, out var level) || level != g.Value)
            || root.TryGetProperty("repository_selection", out var sel) && sel.GetString() != "selected")
        {
            throw new GitHubWriteException("token_too_broad", "The installation token is broader than requested; it was discarded.");
        }

        return new GitHubWriteToken(token, repositoryId, expires);
    }

    private static async Task<byte[]> ReadBoundedAsync(HttpResponseMessage response, CancellationToken ct)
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

    /// <summary>RS256 JWT: issued 60 s in the past against clock drift, expires after 9 minutes (GitHub allows 10).</summary>
    internal string AppJwt()
    {
        var now = time.GetUtcNow().ToUnixTimeSeconds();
        var header = B64(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" }));
        var payload = B64(JsonSerializer.SerializeToUtf8Bytes(new { iat = now - 60, exp = now + 540, iss = options.AppId.ToString(System.Globalization.CultureInfo.InvariantCulture) }));
        using var rsa = RSA.Create();
        rsa.ImportFromPem(File.ReadAllText(options.PrivateKeyPath));
        var signature = rsa.SignData(Encoding.ASCII.GetBytes($"{header}.{payload}"), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return $"{header}.{payload}.{B64(signature)}";
    }

    private static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public void Dispose() => http.Dispose();
}
