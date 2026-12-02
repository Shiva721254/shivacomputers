using System.Text;
using Microsoft.EntityFrameworkCore;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure.Workspaces;

/// <summary>Where a mirror comes from. <paramref name="Token"/> is passed to git only through its environment.</summary>
public sealed record MirrorTarget(Guid RepositoryId, string RemoteUrl, string? Token);

/// <summary>
/// Creates (<c>clone --mirror</c>) or refreshes (<c>fetch --prune</c>, branches only) the bare mirror
/// <c>{MirrorRoot}/{repositoryId:N}.git</c>. Fetch-only: the mirror's push URL is disabled, pull-request refs and tags
/// are not copied, and the token is sent as an HTTP header via GIT_CONFIG_* environment variables.
/// </summary>
public sealed class GitMirror(WorkspaceOptions options)
{
    public async Task<MirrorResult> SyncAsync(MirrorTarget target, CancellationToken ct)
    {
        Directory.CreateDirectory(options.MirrorRoot);
        var mirror = Path.Combine(options.MirrorRoot, $"{target.RepositoryId:N}.git");
        var home = Path.Combine(options.ScratchRoot, $"mirror-{target.RepositoryId:N}.home");
        Directory.CreateDirectory(home);
        var env = Environment(target.Token);
        var created = !Directory.Exists(mirror);
        if (created)
        {
            await GitAsync(options.MirrorRoot, home, env, ct, "clone", "--quiet", "--bare", "--no-tags", target.RemoteUrl, mirror);
            await GitAsync(mirror, home, env, ct, "remote", "set-url", "--push", "origin", "no-push://disabled");
        }

        await GitAsync(mirror, home, env, ct, "fetch", "--quiet", "--prune", "--no-tags", "origin", "+refs/heads/*:refs/heads/*");
        var heads = await GitAsync(mirror, home, env, ct, "for-each-ref", "--format=%(refname)", "refs/heads");
        return new MirrorResult(target.RepositoryId, created, heads.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    private static Dictionary<string, string> Environment(string? token)
    {
        if (token is null)
        {
            return [];
        }

        var basic = Convert.ToBase64String(Encoding.ASCII.GetBytes($"x-access-token:{token}"));
        return new()
        {
            ["GIT_CONFIG_COUNT"] = "1",
            ["GIT_CONFIG_KEY_0"] = "http.https://github.com/.extraheader",
            ["GIT_CONFIG_VALUE_0"] = $"AUTHORIZATION: basic {basic}",
        };
    }

    private async Task<string> GitAsync(string dir, string home, Dictionary<string, string> env, CancellationToken ct, params string[] args)
    {
        var r = await SandboxProcess.RunAsync([options.GitPath, .. args], dir, home, options.CommandTimeout, options.MaxOutputChars, ct, env);
        return r.ExitCode == 0 && !r.TimedOut ? r.Output : throw new MirrorSyncException("git_failed", $"git {args[0]} failed while syncing the mirror.");
    }
}

/// <summary>
/// Resolves a repository to its GitHub remote and a read-capable installation token, then syncs its mirror. Synthetic
/// repositories and disabled GitHub access are refused before any network call.
/// </summary>
public sealed class MirrorSyncService(SdmDbContext db, IGitHubWriteTokens tokens, GitMirror mirror, MirrorRemote remote) : IMirrorSync
{
    public async Task<MirrorResult> SyncAsync(Guid repositoryId, CancellationToken ct)
    {
        if (!tokens.Enabled)
        {
            throw new MirrorSyncException("github_write_disabled", "Mirror sync needs GitHub access (GitHub:WriteMode=Enabled).");
        }

        var repo = await db.Set<Repository>().AsNoTracking().SingleOrDefaultAsync(r => r.Id == repositoryId, ct)
            ?? throw new MirrorSyncException("not_found", "Unknown repository.");
        if (repo.ProviderMode != ProviderMode.GitHub)
        {
            throw new MirrorSyncException("synthetic_repository", "Synthetic repositories have no GitHub remote.");
        }

        var installation = await db.Set<GitHubInstallation>().AsNoTracking()
            .SingleOrDefaultAsync(i => i.AccountId == repo.AccountId && i.Status == InstallationStatus.Active && i.ProviderMode == ProviderMode.GitHub, ct)
            ?? throw new MirrorSyncException("installation_missing", "No active GitHub installation for this repository.");
        var token = await tokens.TokenForAsync(installation.InstallationId, repo.ExternalId, ct);
        return await mirror.SyncAsync(new MirrorTarget(repo.Id, remote.UrlFor(repo.Name), token.Token), ct);
    }

    public async Task<IReadOnlyList<Guid>> BoundRepositoriesAsync(CancellationToken ct)
    {
        var bound = db.Set<TaskRepository>().Select(b => b.RepositoryId).Distinct();
        return await db.Set<Repository>().Where(r => r.ProviderMode == ProviderMode.GitHub && bound.Contains(r.Id)).Select(r => r.Id).ToListAsync(ct);
    }
}

/// <summary>Remote URL for a repository; fixed to https://github.com/ outside tests.</summary>
public sealed class MirrorRemote(string baseUrl = "https://github.com/")
{
    public string UrlFor(string ownerAndName) => $"{baseUrl}{Repository.ValidateName(ownerAndName)}.git";
}
