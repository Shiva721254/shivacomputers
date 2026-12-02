namespace Shiva.DevOps.Application;

/// <summary>A short-lived installation token, scoped to one repository with contents:write and pull_requests:write only.</summary>
public sealed record GitHubWriteToken(string Token, long RepositoryId, DateTimeOffset ExpiresAt);

/// <summary>
/// SDM-P04-F01. Issues write tokens for SDM delivery (F04). Off by default (<c>GitHub:WriteMode=Off</c>): every call
/// then fails with <c>github_write_disabled</c>. Tokens are never stored, logged or returned by any API.
/// </summary>
public interface IGitHubWriteTokens
{
    bool Enabled { get; }

    Task<GitHubWriteToken> TokenForAsync(long installationId, long repositoryId, CancellationToken ct);
}

public sealed class GitHubWriteException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
