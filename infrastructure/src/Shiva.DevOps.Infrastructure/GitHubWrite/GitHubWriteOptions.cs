using Microsoft.Extensions.Configuration;

namespace Shiva.DevOps.Infrastructure.GitHubWrite;

/// <summary>
/// P04-F01 configuration. <c>GitHub:WriteMode</c> is <c>Off</c> (default) or <c>Enabled</c>; anything else stops
/// startup. When enabled, the write-capable GitHub App's id, the path to its private key file (outside the database
/// and the repository) and an explicit allowlist of numeric repository ids are required.
/// </summary>
public sealed class GitHubWriteOptions
{
    public bool Enabled { get; init; }
    public long AppId { get; init; }
    public string PrivateKeyPath { get; init; } = string.Empty;
    public IReadOnlySet<long> AllowedRepositoryIds { get; init; } = new HashSet<long>();

    public static GitHubWriteOptions From(IConfiguration c)
    {
        var mode = c["GitHub:WriteMode"] ?? "Off";
        if (mode == "Off")
        {
            return new GitHubWriteOptions();
        }

        if (mode != "Enabled")
        {
            throw new InvalidOperationException("GitHub:WriteMode must be Off or Enabled. Startup stopped.");
        }

        var appId = c.GetValue<long>("GitHub:Write:AppId");
        var keyPath = c["GitHub:Write:PrivateKeyPath"] ?? string.Empty;
        var repos = c.GetSection("GitHub:Write:AllowedRepositoryIds").Get<long[]>() ?? [];
        if (appId <= 0 || !File.Exists(keyPath) || repos.Length == 0 || repos.Any(r => r <= 0))
        {
            throw new InvalidOperationException(
                "GitHub:WriteMode=Enabled needs GitHub:Write:AppId, an existing GitHub:Write:PrivateKeyPath and GitHub:Write:AllowedRepositoryIds. Startup stopped.");
        }

        return new GitHubWriteOptions { Enabled = true, AppId = appId, PrivateKeyPath = keyPath, AllowedRepositoryIds = repos.ToHashSet() };
    }
}
