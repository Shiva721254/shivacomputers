using Microsoft.Extensions.Configuration;

namespace Shiva.DevOps.Infrastructure.GitHubRead;

/// <summary>
/// SDM-P05-F01 configuration. <c>Observer:Mode</c> is <c>Synthetic</c> (default) or <c>GitHub</c>; anything else stops
/// startup. In GitHub mode the read-only GitHub App's id, its one installation id, an existing private key file and an
/// explicit allowlist of numeric repository ids are required. This App is separate from the write App (P04-F01).
/// </summary>
public sealed class GitHubReadOptions
{
    public const string SyntheticMode = "Synthetic";
    public const string GitHubMode = "GitHub";

    public bool Enabled { get; init; }
    public long AppId { get; init; }
    public long InstallationId { get; init; }
    public string PrivateKeyPath { get; init; } = string.Empty;
    public IReadOnlySet<long> AllowedRepositoryIds { get; init; } = new HashSet<long>();

    public static GitHubReadOptions From(IConfiguration c)
    {
        var mode = c["Observer:Mode"] ?? SyntheticMode;
        if (mode == SyntheticMode)
        {
            return new GitHubReadOptions();
        }

        if (mode != GitHubMode)
        {
            throw new InvalidOperationException("Observer:Mode must be Synthetic or GitHub. Startup stopped.");
        }

        return FromGitHubSettings(c);
    }

    private static GitHubReadOptions FromGitHubSettings(IConfiguration c)
    {
        var appId = c.GetValue<long>("GitHub:Read:AppId");
        var installationId = c.GetValue<long>("GitHub:Read:InstallationId");
        var keyPath = c["GitHub:Read:PrivateKeyPath"] ?? string.Empty;
        var repos = c.GetSection("GitHub:Read:AllowedRepositoryIds").Get<long[]>() ?? [];
        if (appId <= 0 || installationId <= 0 || !File.Exists(keyPath) || repos.Length == 0 || repos.Any(r => r <= 0))
        {
            throw new InvalidOperationException(
                "Observer:Mode=GitHub needs GitHub:Read:AppId, GitHub:Read:InstallationId, an existing GitHub:Read:PrivateKeyPath and GitHub:Read:AllowedRepositoryIds. Startup stopped.");
        }

        return new GitHubReadOptions
        {
            Enabled = true, AppId = appId, InstallationId = installationId, PrivateKeyPath = keyPath, AllowedRepositoryIds = repos.ToHashSet(),
        };
    }
}
