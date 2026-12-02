using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Application;
using Shiva.DevOps.Infrastructure;
using Shiva.DevOps.Infrastructure.Workspaces;

namespace Shiva.DevOps.Tests;

/// <summary>SDM-P04-F02 mirror sync: fetch-only bare mirrors, branches only, token only in the environment.</summary>
public sealed class MirrorSyncTests : IDisposable
{
    private readonly string temp = Directory.CreateTempSubdirectory("sdm-mirror-test").FullName;

    public void Dispose()
    {
        foreach (var f in new DirectoryInfo(temp).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            f.Attributes = FileAttributes.Normal;
        }

        Directory.Delete(temp, true);
    }

    private static string Git(string dir, params string[] args)
    {
        var si = new ProcessStartInfo("git") { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "-c", "user.name=t", "-c", "user.email=t@t", "-c", "init.defaultBranch=main" }.Concat(args))
        {
            si.ArgumentList.Add(a);
        }

        using var p = Process.Start(si)!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        Assert.Equal(0, p.ExitCode);
        return output.Trim();
    }

    private string Remote()
    {
        var src = Directory.CreateDirectory(Path.Combine(temp, "remote")).FullName;
        Git(src, "init", "-q");
        File.WriteAllText(Path.Combine(src, "a.txt"), "1");
        Git(src, "add", ".");
        Git(src, "commit", "-qm", "one");
        Git(src, "tag", "v1");
        Git(src, "branch", "feature/old");
        return src;
    }

    private WorkspaceOptions Options(string? gitPath = null) =>
        new() { MirrorRoot = Path.Combine(temp, "mirrors"), ScratchRoot = Path.Combine(temp, "ws"), GitPath = gitPath ?? "git", CommandTimeout = TimeSpan.FromSeconds(30) };

    [Fact]
    [Trait("Scenario", "P04-T06")]
    public async Task MirrorIsCreatedFetchOnlyAndKeptCurrent()
    {
        var remote = Remote();
        var id = Guid.CreateVersion7();
        var mirror = new GitMirror(Options());

        var first = await mirror.SyncAsync(new MirrorTarget(id, remote, null), CancellationToken.None);
        Assert.True(first.Created);
        Assert.Equal(2, first.BranchCount);
        var bare = Path.Combine(temp, "mirrors", $"{id:N}.git");
        Assert.Equal(string.Empty, Git(bare, "tag"));   // no tags copied
        Assert.Equal("no-push://disabled", Git(bare, "remote", "get-url", "--push", "origin"));

        File.WriteAllText(Path.Combine(remote, "a.txt"), "2");
        Git(remote, "commit", "-qam", "two");
        Git(remote, "branch", "-D", "feature/old");
        var second = await mirror.SyncAsync(new MirrorTarget(id, remote, null), CancellationToken.None);
        Assert.False(second.Created);
        Assert.Equal(1, second.BranchCount);   // pruned
        Assert.Equal(Git(remote, "rev-parse", "main"), Git(bare, "rev-parse", "main"));
    }

    [Fact]
    [Trait("Scenario", "P04-T07")]
    public async Task TokenTravelsOnlyInTheEnvironment()
    {
        var remote = Remote();
        var log = Path.Combine(temp, "git.log");
        var wrapper = Path.Combine(temp, "git-wrapper.sh");
        File.WriteAllText(wrapper, $"#!/bin/sh\necho \"ARGS $*\" >> {log}\nenv | grep '^GIT_CONFIG_VALUE_0=' >> {log}\nexec git \"$@\"\n");
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Uses a POSIX shell wrapper.");
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.SetUnixFileMode(wrapper, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        await new GitMirror(Options(wrapper)).SyncAsync(new MirrorTarget(Guid.CreateVersion7(), remote, "ghs_secret"), CancellationToken.None);
        var lines = File.ReadAllLines(log);
        Assert.DoesNotContain(lines.Where(l => l.StartsWith("ARGS", StringComparison.Ordinal)), l => l.Contains("ghs_secret", StringComparison.Ordinal));
        var basic = Convert.ToBase64String(Encoding.ASCII.GetBytes("x-access-token:ghs_secret"));
        Assert.Contains(lines, l => l == $"GIT_CONFIG_VALUE_0=AUTHORIZATION: basic {basic}");
    }

    private sealed class EnabledTokens : IGitHubWriteTokens
    {
        public bool Enabled => true;

        public Task<GitHubWriteToken> TokenForAsync(long installationId, long repositoryId, CancellationToken ct) => throw new InvalidOperationException("not reached");
    }

    [Fact]
    [Trait("Scenario", "P04-T08")]
    public async Task DisabledAccessAndSyntheticRepositoriesAreRefusedBeforeAnyNetworkCall()
    {
        await using var f = await GovFlow.StartAsync();
        var repositoryId = await f.Db.ScalarAsync<Guid>("SELECT id FROM sdm.repositories LIMIT 1");
        await using var h = new ServiceHarness(f.Db, f.Api.Clock);
        var disabled = await h.WithScopeAsync(sp => Assert.ThrowsAsync<MirrorSyncException>(() => sp.GetRequiredService<IMirrorSync>().SyncAsync(repositoryId, CancellationToken.None)));
        Assert.Equal("github_write_disabled", disabled.Code);

        var synthetic = await h.WithScopeAsync(sp =>
        {
            var service = new MirrorSyncService(sp.GetRequiredService<SdmDbContext>(), new EnabledTokens(), new GitMirror(Options()), new MirrorRemote());
            return Assert.ThrowsAsync<MirrorSyncException>(() => service.SyncAsync(repositoryId, CancellationToken.None));
        });
        Assert.Equal("synthetic_repository", synthetic.Code);
        Assert.Empty(await h.WithScopeAsync(sp => sp.GetRequiredService<IMirrorSync>().BoundRepositoriesAsync(CancellationToken.None)));
        Assert.False(Directory.Exists(Path.Combine(temp, "mirrors")));
    }
}
