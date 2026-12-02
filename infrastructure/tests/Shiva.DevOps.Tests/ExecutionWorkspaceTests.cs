using Microsoft.Extensions.Configuration;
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
            "k", "feature/x", 1, "runner:test", b, []);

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

    private const string Patch = "diff --git a/app.cs b/app.cs\n--- a/app.cs\n+++ b/app.cs\n@@ -1 +1 @@\n-// v1\n+// patched\n";

    private (ScriptedExecutionAgent Agent, ExecutionLease Lease) Scripted(ExecutionBaseline baseline, string? patch, string testScript,
        GovernanceOperation operation = GovernanceOperation.LocalImplement)
    {
        var lease = Lease(baseline) with { Operation = operation };
        var scripts = Directory.CreateDirectory(Path.Combine(temp, "scripts")).FullName;
        if (patch is not null)
        {
            File.WriteAllText(Path.Combine(scripts, $"{lease.TaskId:N}.patch"), patch);
        }

        var options = Options(o =>
        {
            o.Commands[WorkspaceCommand.Restore] = ["true"];
            o.Commands[WorkspaceCommand.Build] = ["true"];
            o.Commands[WorkspaceCommand.Test] = ["sh", "-c", testScript];
        });
        return (new ScriptedExecutionAgent(new GitWorkspaceFactory(options), new ScriptedAgentOptions { ScriptRoot = scripts }), lease);
    }

    [Fact]
    [Trait("Scenario", "P03-T16")]
    public async Task ScriptedAgentAppliesThePreparedPatchAndPassesTheChecks()
    {
        var (agent, lease) = Scripted(Mirror(), Patch, "grep -q patched app.cs");
        var result = await agent.RunAsync(lease, CancellationToken.None);
        Assert.True(result.CandidateReady, result.Summary);
        Assert.Equal("patch applied (1 files); restore ok; build ok; test ok", result.Summary);
        var file = Assert.Single(result.Candidate!.Files);   // F05 capture taken before the workspace was deleted
        Assert.Equal(("app.cs", ChangeKind.Modify, "100644", "100644"), (file.Path, file.Kind, file.OldMode, file.NewMode));
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("// patched\n"u8.ToArray())), file.Sha256);
        Assert.Contains("+// patched", result.Candidate.Patch);
        Assert.Equal(3, result.Candidate.Checks.Count);
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(temp, "ws")));   // workspace removed afterwards
    }

    [Fact]
    [Trait("Scenario", "P03-T17")]
    public async Task ScriptedAgentFailsSafelyWithoutAValidPatchOrWithFailingTests()
    {
        var baseline = Mirror();
        var (noPatch, l1) = Scripted(baseline, null, "true");
        Assert.Equal("No prepared patch for this task.", (await noPatch.RunAsync(l1, CancellationToken.None)).Summary);

        var (badPatch, l2) = Scripted(baseline, Patch.Replace("// v1", "// other"), "true");
        var rejected = await badPatch.RunAsync(l2, CancellationToken.None);
        Assert.False(rejected.CandidateReady);
        Assert.Equal("Workspace refused: patch_rejected", rejected.Summary);

        var (failing, l3) = Scripted(baseline, Patch, "exit 3");
        var failed = await failing.RunAsync(l3, CancellationToken.None);
        Assert.False(failed.CandidateReady);
        Assert.EndsWith("test exit 3", failed.Summary);

        var (verify, l4) = Scripted(baseline, null, "grep -q v1 app.cs", GovernanceOperation.LocalVerify);   // verify needs no patch
        Assert.True((await verify.RunAsync(l4, CancellationToken.None)).CandidateReady);
    }

    [Fact]
    [Trait("Scenario", "P03-T18")]
    public void UnknownAgentModeStopsStartup()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Sdm"] = "Host=localhost", ["Agent:Mode"] = "OpenAI",
        }).Build();
        var ex = Assert.Throws<InvalidOperationException>(() => { Shiva.DevOps.Infrastructure.DependencyInjection.AddSdmInfrastructure(new ServiceCollection(), config); });
        Assert.Contains("Agent:Mode", ex.Message);
    }

    private static string Trx(int total, int passed, int failed, string? failingName = null) =>
        "<?xml version=\"1.0\"?><TestRun xmlns=\"http://microsoft.com/schemas/VisualStudio/TeamTest/2010\"><Results>"
        + (failingName is null ? "" : $"<UnitTestResult testName=\"{failingName}\" outcome=\"Failed\" />")
        + $"</Results><ResultSummary><Counters total=\"{total}\" executed=\"{total}\" passed=\"{passed}\" failed=\"{failed}\" /></ResultSummary></TestRun>";

    private static string WriteTrx(string xml, int exit) =>
        $"mkdir -p TestResults && printf '%s' '{xml}' > TestResults/run.trx && grep -q patched app.cs && exit {exit}";

    [Fact]
    [Trait("Scenario", "P04-T01")]
    public async Task TestReportIsParsedIntoTheCandidateAndNeverCaptured()
    {
        var (agent, lease) = Scripted(Mirror(), Patch, WriteTrx(Trx(3, 3, 0), 0));
        var result = await agent.RunAsync(lease, CancellationToken.None);
        Assert.True(result.CandidateReady, result.Summary);
        Assert.Equal(new[] { "app.cs" }, result.Candidate!.Files.Select(f => f.Path));   // the TRX file is not part of the change
        var tests = result.Candidate.Tests!;
        Assert.Equal((3, 3, 0, 0), (tests.Total, tests.Passed, tests.Failed, tests.Skipped));
    }

    [Fact]
    [Trait("Scenario", "P04-T02")]
    public async Task FailingTestsAreNamedAndHostileReportsAreIgnored()
    {
        var baseline = Mirror();
        var (failing, l1) = Scripted(baseline, Patch, WriteTrx(Trx(2, 1, 1, "Billing.RoundsVat"), 1));
        var failed = await failing.RunAsync(l1, CancellationToken.None);
        Assert.False(failed.CandidateReady);
        Assert.EndsWith("failing: Billing.RoundsVat", failed.Summary);

        var dtd = "<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY e SYSTEM \"file:///etc/passwd\">]><TestRun>&e;</TestRun>";
        var (hostile, l2) = Scripted(baseline, Patch, WriteTrx(dtd, 0));
        var ok = await hostile.RunAsync(l2, CancellationToken.None);
        Assert.True(ok.CandidateReady, ok.Summary);
        Assert.Null(ok.Candidate!.Tests);   // DTDs are refused; the report is ignored, not trusted
    }

    private sealed class UploadedPatches(string patch) : IPreparedPatches
    {
        public Task<(string Patch, string Sha256)?> LatestAsync(Guid taskId, CancellationToken ct) =>
            Task.FromResult<(string Patch, string Sha256)?>((patch, "x"));
    }

    [Fact]
    [Trait("Scenario", "P04-T11")]
    public async Task UploadedPatchTakesPrecedenceOverTheFileDrop()
    {
        var baseline = Mirror();
        var (fileAgent, lease) = Scripted(baseline, Patch.Replace("// v1", "// other"), "grep -q uploaded app.cs");   // the file would not apply
        var options = Options(o =>
        {
            o.Commands[WorkspaceCommand.Restore] = ["true"];
            o.Commands[WorkspaceCommand.Build] = ["true"];
            o.Commands[WorkspaceCommand.Test] = ["sh", "-c", "grep -q uploaded app.cs"];
        });
        var agent = new ScriptedExecutionAgent(new GitWorkspaceFactory(options), new ScriptedAgentOptions { ScriptRoot = Path.Combine(temp, "scripts") },
            new UploadedPatches(Patch.Replace("+// patched", "+// uploaded")));
        var result = await agent.RunAsync(lease, CancellationToken.None);
        Assert.True(result.CandidateReady, result.Summary);
        Assert.False((await fileAgent.RunAsync(lease, CancellationToken.None)).CandidateReady);
    }
}
