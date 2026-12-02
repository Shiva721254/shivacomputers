using System.Text;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure.Workspaces;

public sealed record DeliveryCommit(string Sha, bool AlreadyPushed);

/// <summary>
/// P04-F04 git side of a delivery. In a throw-away clone of the local mirror it applies the verified candidate patch to
/// the baseline commit, checks that the staged change is exactly the candidate (same paths, same new blobs), writes a
/// deterministic commit (fixed author, committer and date) and pushes it to a target ref that must not exist yet
/// (<c>--force-with-lease=ref:</c>). If the target already holds this exact commit the push is skipped (idempotent).
/// </summary>
public sealed class DeliveryGit(WorkspaceOptions options)
{
    public const string AuthorName = "Shiva DevOps Manager";
    public const string AuthorEmail = "sdm@shivacomputers.nl";

    public sealed record Request(Guid RepositoryId, Guid CandidateId, string BaselineCommit, string Patch, IReadOnlyList<FileChange> Files, string TargetRef,
        DateTimeOffset CommitTime, string RemoteUrl, string? Token, string Message);

    public async Task<DeliveryCommit> CommitAndPushAsync(Request q, CancellationToken ct)
    {
        var mirror = Path.Combine(options.MirrorRoot, $"{q.RepositoryId:N}.git");
        if (!Directory.Exists(mirror))
        {
            throw new WorkspaceException("baseline_unavailable", "No local mirror for this repository.");
        }

        var root = Path.Combine(options.ScratchRoot, $"delivery-{q.CandidateId:N}");
        var home = root + ".home";
        Delete(root);
        Directory.CreateDirectory(home);
        try
        {
            var env = Env(q.Token, q.CommitTime);
            await GitAsync(options.ScratchRoot, home, env, ct, "clone", "--quiet", "--no-checkout", "--no-hardlinks", mirror, root);
            await GitAsync(root, home, env, ct, "-c", "advice.detachedHead=false", "checkout", "--quiet", "--detach", q.BaselineCommit);
            var sha = await BuildCommitAsync(root, home, env, q, ct);
            return await PushAsync(root, home, env, sha, q.TargetRef, q.RemoteUrl, ct);
        }
        finally
        {
            Delete(root);
            Delete(home);
        }
    }

    private async Task<string> BuildCommitAsync(string root, string home, Dictionary<string, string> env, Request q, CancellationToken ct)
    {
        var files = q.Files;
        var patchFile = Path.Combine(home, "candidate.patch");
        await File.WriteAllTextAsync(patchFile, q.Patch, ct);
        await GitAsync(root, home, env, ct, "apply", "--index", "--whitespace=nowarn", patchFile);
        var staged = (await GitAsync(root, home, env, ct, "-c", "core.quotepath=false", "diff", "--cached", "--name-only", "--no-renames"))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToList();
        if (!staged.SequenceEqual(files.Select(f => f.Path).Order(StringComparer.Ordinal)))
        {
            throw new WorkspaceException("candidate_mismatch", "The staged change differs from the verified candidate.");
        }

        foreach (var f in files.Where(f => f.Kind != ChangeKind.Delete))
        {
            var blob = (await GitAsync(root, home, env, ct, "rev-parse", $":{f.Path}")).Trim();
            if (blob != f.NewBlob)
            {
                throw new WorkspaceException("candidate_mismatch", $"File content differs from the verified candidate: {f.Path}");
            }
        }

        var tree = (await GitAsync(root, home, env, ct, "write-tree")).Trim();
        return (await GitAsync(root, home, env, ct, "commit-tree", tree, "-p", q.BaselineCommit, "-m", q.Message)).Trim();
    }

    private async Task<DeliveryCommit> PushAsync(string root, string home, Dictionary<string, string> env, string sha, string targetRef, string remoteUrl, CancellationToken ct)
    {
        var existing = (await GitAsync(root, home, env, ct, "ls-remote", remoteUrl, $"refs/heads/{targetRef}")).Trim();
        if (existing.Length > 0)
        {
            return existing.StartsWith(sha, StringComparison.Ordinal)
                ? new DeliveryCommit(sha, true)
                : throw new WorkspaceException("target_ref_exists", "The target branch already exists with other content; SDM never overwrites it.");
        }

        await GitAsync(root, home, env, ct, "push", "--quiet", "--no-verify", $"--force-with-lease=refs/heads/{targetRef}:", remoteUrl, $"{sha}:refs/heads/{targetRef}");
        var pushed = (await GitAsync(root, home, env, ct, "ls-remote", remoteUrl, $"refs/heads/{targetRef}")).Trim();
        return pushed.StartsWith(sha, StringComparison.Ordinal)
            ? new DeliveryCommit(sha, false)
            : throw new WorkspaceException("push_unverified", "The pushed branch does not point at the delivered commit.");
    }

    private static Dictionary<string, string> Env(string? token, DateTimeOffset when)
    {
        var date = when.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture) + " +0000";
        var env = new Dictionary<string, string>
        {
            ["GIT_AUTHOR_NAME"] = AuthorName, ["GIT_AUTHOR_EMAIL"] = AuthorEmail, ["GIT_AUTHOR_DATE"] = date,
            ["GIT_COMMITTER_NAME"] = AuthorName, ["GIT_COMMITTER_EMAIL"] = AuthorEmail, ["GIT_COMMITTER_DATE"] = date,
        };
        if (token is not null)
        {
            env["GIT_CONFIG_COUNT"] = "1";
            env["GIT_CONFIG_KEY_0"] = "http.https://github.com/.extraheader";
            env["GIT_CONFIG_VALUE_0"] = "AUTHORIZATION: basic " + Convert.ToBase64String(Encoding.ASCII.GetBytes($"x-access-token:{token}"));
        }

        return env;
    }

    private async Task<string> GitAsync(string dir, string home, Dictionary<string, string> env, CancellationToken ct, params string[] args)
    {
        var r = await SandboxProcess.RunAsync([options.GitPath, .. args], dir, home, options.CommandTimeout, options.MaxOutputChars, ct, env);
        return r.ExitCode == 0 && !r.TimedOut ? r.Output : throw new WorkspaceException("git_failed", $"git {args[0]} failed during delivery.");
    }

    private static void Delete(string dir)
    {
        if (!Directory.Exists(dir))
        {
            return;
        }

        foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            f.Attributes = FileAttributes.Normal;
        }

        Directory.Delete(dir, true);
    }
}
