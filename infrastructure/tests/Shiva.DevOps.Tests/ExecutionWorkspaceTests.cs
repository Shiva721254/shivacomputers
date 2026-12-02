using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure.Workspaces;

namespace Shiva.DevOps.Tests;

/// <summary>SDM-P03-F03 isolated workspace: exact baseline, no origin, allowlisted commands, hard limits, cleanup.</summary>
public sealed class ExecutionWorkspaceTests : IDisposable
{
    private readonly string temp = Directory.CreateTempSubdirectory("sdm-ws-test").FullName;
    private readonly Guid repositoryId = Guid.CreateVersion7();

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

    /// <summary>Creates a mirror with two commits and returns the baseline of the first one.</summary>
    private ExecutionBaseline Mirror()
    {
        var src = Directory.CreateDirectory(Path.Combine(temp, "src")).FullName;
        Git(src, "init", "-q");
        File.WriteAllText(Path.Combine(src, "app.cs"), "// v1\n");
        Git(src, "add", ".");
        Git(src, "commit", "-qm", "v1");
        var baseline = new ExecutionBaseline(repositoryId, Git(src, "rev-parse", "HEAD"), Git(src, "rev-parse", "HEAD^{tree}"));
        File.WriteAllText(Path.Combine(src, "app.cs"), "// v2\n");
        Git(src, "commit", "-qam", "v2");
        Git(temp, "clone", "-q", "--bare", src, Path.Combine(temp, "mirrors", $"{repositoryId:N}.git"));
        return baseline;
    }

    private WorkspaceOptions Options(Action<WorkspaceOptions>? change = null)
    {
        var o = new WorkspaceOptions { MirrorRoot = Path.Combine(temp, "mirrors"), ScratchRoot = Path.Combine(temp, "ws"), CommandTimeout = TimeSpan.FromSeconds(20) };
        change?.Invoke(o);
        return o;
    }

    private static ExecutionLease Lease(ExecutionBaseline b) =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), GovernanceOperation.LocalImplement,
            "k", "feature/x", 1, "runner:test", b);

    [Fact]
    [Trait("Scenario", "P03-T11")]
    public async Task WorkspaceIsTheExactDeclaredBaselineWithoutOriginAndIsDeleted()
    {
        var baseline = Mirror();
        string root;
        await using (var ws = await new GitWorkspaceFactory(Options()).CreateAsync(Lease(baseline), CancellationToken.None))
        {
            root = ws.Root;
            Assert.Equal("// v1\n", File.ReadAllText(Path.Combine(root, "app.cs")));   // declared commit, not the newer tip
            Assert.Equal(baseline.CommitSha, Git(root, "rev-parse", "HEAD"));
            Assert.Equal(string.Empty, Git(root, "remote"));
        }

        Assert.False(Directory.Exists(root));
        Assert.False(Directory.Exists(root + ".home"));
    }

    [Fact]
    [Trait("Scenario", "P03-T12")]
    public async Task MismatchedOrMissingBaselineIsRefusedAndLeavesNothing()
    {
        var baseline = Mirror();
        var factory = new GitWorkspaceFactory(Options());
        var wrongTree = baseline with { TreeSha = new string('a', 40) };
        Assert.Equal("baseline_mismatch", (await Assert.ThrowsAsync<WorkspaceException>(() => factory.CreateAsync(Lease(wrongTree), CancellationToken.None))).Code);
        var unknownRepo = baseline with { RepositoryId = Guid.CreateVersion7() };
        Assert.Equal("baseline_unavailable", (await Assert.ThrowsAsync<WorkspaceException>(() => factory.CreateAsync(Lease(unknownRepo), CancellationToken.None))).Code);
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(temp, "ws")));
    }

    [Fact]
    [Trait("Scenario", "P03-T13")]
    public async Task CommandsRunWithAScrubbedEnvironmentAndAHardTimeout()
    {
        var baseline = Mirror();
        Environment.SetEnvironmentVariable("SDM_TEST_SECRET", "do-not-leak");
        var options = Options(o =>
        {
            o.CommandTimeout = TimeSpan.FromSeconds(2);
            o.Commands[WorkspaceCommand.Build] = ["sh", "-c", "env"];
            o.Commands[WorkspaceCommand.Test] = ["sleep", "30"];
        });
        await using var ws = await new GitWorkspaceFactory(options).CreateAsync(Lease(baseline), CancellationToken.None);

        var env = await ws.RunAsync(WorkspaceCommand.Build, CancellationToken.None);
        Assert.True(env.Succeeded);
        Assert.DoesNotContain("do-not-leak", env.Output);
        Assert.Contains($"HOME={ws.Root}.home", env.Output);

        var clock = Stopwatch.StartNew();
        var slow = await ws.RunAsync(WorkspaceCommand.Test, CancellationToken.None);
        Assert.True(slow.TimedOut);
        Assert.False(slow.Succeeded);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15));

        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ws.RunAsync(WorkspaceCommand.Test, stop.Token));   // stop beats the command
    }

    [Fact]
    [Trait("Scenario", "P03-T14")]
    public async Task DiskLimitFailsTheCommand()
    {
        var baseline = Mirror();
        var options = Options(o =>
        {
            o.MaxDiskBytes = 1_000_000;
            o.Commands[WorkspaceCommand.Restore] = ["sh", "-c", "head -c 2000000 /dev/zero > big.bin"];
        });
        await using var ws = await new GitWorkspaceFactory(options).CreateAsync(Lease(baseline), CancellationToken.None);
        var result = await ws.RunAsync(WorkspaceCommand.Restore, CancellationToken.None);
        Assert.True(result.DiskLimitExceeded);
        Assert.False(result.Succeeded);
    }

    [Fact]
    [Trait("Scenario", "P03-T15")]
    public async Task ClaimCarriesTheDeclaredBaseline()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, key, grantId) = await f.GrantAsync();
        var body = new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "feature/gov-1" };
        await f.Ok(await f.Send(HttpMethod.Post, $"{f.P}/grants/{grantId}/executions", body), HttpStatusCode.Created);
        await using var h = new ServiceHarness(f.Db, f.Api.Clock);

        var lease = await h.WithScopeAsync(sp => sp.GetRequiredService<IExecutionRunStore>().ClaimNextAsync("runner:t", TimeSpan.FromMinutes(1), CancellationToken.None));
        Assert.NotNull(lease);
        Assert.Equal(await f.Db.ScalarAsync<string>($"SELECT commit_sha FROM sdm.task_repositories WHERE task_id = '{taskId}'"), lease!.Baseline.CommitSha);
        Assert.Equal(await f.Db.ScalarAsync<string>($"SELECT tree_sha FROM sdm.task_repositories WHERE task_id = '{taskId}'"), lease.Baseline.TreeSha);
    }
}
