using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;
using Shiva.DevOps.Infrastructure.GitHubWrite;
using Shiva.DevOps.Infrastructure.Workspaces;

namespace Shiva.DevOps.Tests;

/// <summary>SDM-P04-F04 delivery: deterministic commit, never overwrite, exact candidate, held by stop/WriteMode, PR client.</summary>
public sealed class DeliveryTests : IDisposable
{
    private readonly string temp = Directory.CreateTempSubdirectory("sdm-delivery-test").FullName;
    private readonly Guid repositoryId = Guid.CreateVersion7();
    private static readonly DateTimeOffset When = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
    private const string Patch = "diff --git a/app.cs b/app.cs\n--- a/app.cs\n+++ b/app.cs\n@@ -1 +1 @@\n-// v1\n+// delivered\n";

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

    /// <summary>Remote bare repository + local mirror; returns (remote path, baseline commit, new blob of the delivered file).</summary>
    private (string Remote, string Baseline, string NewBlob) Setup()
    {
        var work = Directory.CreateDirectory(Path.Combine(temp, "work")).FullName;
        Git(work, "init", "-q");
        File.WriteAllText(Path.Combine(work, "app.cs"), "// v1\n");
        Git(work, "add", ".");
        Git(work, "commit", "-qm", "v1");
        var baseline = Git(work, "rev-parse", "HEAD");
        var remote = Path.Combine(temp, "remote.git");
        Git(temp, "clone", "-q", "--bare", work, remote);
        Git(temp, "clone", "-q", "--bare", remote, Path.Combine(temp, "mirrors", $"{repositoryId:N}.git"));
        File.WriteAllText(Path.Combine(temp, "blob.txt"), "// delivered\n");
        return (remote, baseline, Git(temp, "hash-object", "blob.txt"));
    }

    private DeliveryGit.Request Request(string remote, string baseline, string newBlob, string target = "feature/sdm-1") =>
        new(repositoryId, Guid.CreateVersion7(), baseline, Patch,
            [new FileChange("app.cs", ChangeKind.Modify, null, newBlob, "100644", "100644", null)], target, When, remote, null, "SDM T-1: test");

    private DeliveryGit Git() => new(new WorkspaceOptions { MirrorRoot = Path.Combine(temp, "mirrors"), ScratchRoot = Path.Combine(temp, "ws"), CommandTimeout = TimeSpan.FromSeconds(30) });

    [Fact]
    [Trait("Scenario", "P04-T12")]
    public async Task PushesADeterministicCommitWithExactlyTheCandidateAndIsIdempotent()
    {
        var (remote, baseline, blob) = Setup();
        var first = await Git().CommitAndPushAsync(Request(remote, baseline, blob), CancellationToken.None);
        Assert.False(first.AlreadyPushed);
        Assert.Equal(first.Sha, Git(remote, "rev-parse", "refs/heads/feature/sdm-1"));
        Assert.Equal(blob, Git(remote, "rev-parse", "feature/sdm-1:app.cs"));
        Assert.Equal(baseline, Git(remote, "rev-parse", "feature/sdm-1^"));
        Assert.Equal($"{DeliveryGit.AuthorName} <{DeliveryGit.AuthorEmail}>", Git(remote, "log", "-1", "--format=%an <%ae>", "feature/sdm-1"));

        var again = await Git().CommitAndPushAsync(Request(remote, baseline, blob), CancellationToken.None);
        Assert.True(again.AlreadyPushed);   // same commit sha: a retry cannot duplicate anything
        Assert.Equal(first.Sha, again.Sha);
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(temp, "ws")));
    }

    [Fact]
    [Trait("Scenario", "P04-T13")]
    public async Task NeverOverwritesAnExistingBranchAndRefusesAMismatchedCandidate()
    {
        var (remote, baseline, blob) = Setup();
        Git(remote, "branch", "feature/taken", baseline);
        var taken = await Assert.ThrowsAsync<WorkspaceException>(() => Git().CommitAndPushAsync(Request(remote, baseline, blob, "feature/taken"), CancellationToken.None));
        Assert.Equal("target_ref_exists", taken.Code);
        Assert.Equal(baseline, Git(remote, "rev-parse", "feature/taken"));   // untouched

        var tampered = await Assert.ThrowsAsync<WorkspaceException>(() => Git().CommitAndPushAsync(Request(remote, baseline, new string('e', 40)), CancellationToken.None));
        Assert.Equal("candidate_mismatch", tampered.Code);
        Assert.Equal(string.Empty, Git(remote, "branch", "--list", "feature/sdm-1"));
    }

    [Fact]
    [Trait("Scenario", "P04-T14")]
    public async Task IntegrateQueuesADeliveryThatWaitsWhileWritesAreOff()
    {
        await using var f = await GovFlow.StartAsync();
        var (id, digest) = await CandidateReviewTests.CandidateAsync(f);
        var auditor = await f.MemberAsync(ProjectRole.Auditor);
        await f.Ok(await f.Send(HttpMethod.Post, $"{f.P}/executions/{id}/candidate/reviews", CandidateReviewTests.Review(digest), via: auditor.Client), HttpStatusCode.Created);
        await f.Ok(await f.Send(HttpMethod.Post, $"{f.P}/executions/{id}/candidate/integration", new { candidateDigest = digest, outcome = "Integrate" }), HttpStatusCode.Created);

        var queued = await f.Ok(await f.Client.GetAsync($"{f.P}/executions/{id}/candidate/delivery"));
        Assert.Equal("Pending", queued.GetProperty("state").GetString());
        Assert.Equal("feature/gov-1", queued.GetProperty("targetRef").GetString());

        await using var h = new ServiceHarness(f.Db, f.Api.Clock);
        Assert.True(await h.WithScopeAsync(sp => sp.GetRequiredService<DeliveryService>().RunOnceAsync("delivery:t", CancellationToken.None)));
        var held = await f.Ok(await f.Client.GetAsync($"{f.P}/executions/{id}/candidate/delivery"));
        Assert.Equal("Pending", held.GetProperty("state").GetString());
        Assert.Equal(0, held.GetProperty("attempts").GetInt32());   // holding consumes no attempt
        Assert.Contains("GitHub writes are off", held.GetProperty("lastError").GetString());
        Assert.False(await h.WithScopeAsync(sp => sp.GetRequiredService<DeliveryService>().RunOnceAsync("delivery:t", CancellationToken.None)));   // not due yet
    }

    private sealed class FakeGitHub(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler, IControlledHttpFixture
    {
        public List<HttpRequestMessage> Calls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls.Add(request);
            return Task.FromResult(answer(request));
        }
    }

    private static HttpResponseMessage Json(HttpStatusCode code, string body) => new(code) { Content = new StringContent(body) };

    [Fact]
    [Trait("Scenario", "P04-T15")]
    public async Task PullRequestClientReusesOpenPrsAndOnlyAcceptsGitHubUrls()
    {
        var existing = new FakeGitHub(_ => Json(HttpStatusCode.OK, """[{"number":7,"html_url":"https://github.com/o/r/pull/7"}]"""));
        using (var pulls = new GitHubPullRequests(existing))
        {
            Assert.Equal(7, (await pulls.FindOpenAsync("t", "o/r", "feature/x", CancellationToken.None))!.Number);
            Assert.Equal("https://api.github.com/repos/o/r/pulls?state=open&head=o%3Afeature%2Fx", existing.Calls[0].RequestUri!.ToString());
        }

        var create = new FakeGitHub(r => Json(HttpStatusCode.Created, """{"number":8,"html_url":"https://github.com/o/r/pull/8"}"""));
        using (var pulls = new GitHubPullRequests(create))
        {
            var pr = await pulls.CreateAsync("t", "o/r", "feature/x", "main", "SDM", "body", CancellationToken.None);
            Assert.Equal(8, pr.Number);
            Assert.Equal(HttpMethod.Post, create.Calls[0].Method);
        }

        using (var evil = new GitHubPullRequests(new FakeGitHub(_ => Json(HttpStatusCode.Created, """{"number":9,"html_url":"https://evil.example/pull/9"}"""))))
        {
            Assert.Equal("pr_unexpected", (await Assert.ThrowsAsync<GitHubWriteException>(() => evil.CreateAsync("t", "o/r", "h", "main", "x", "y", CancellationToken.None))).Code);
        }

        Assert.Throws<ArgumentException>(() => new GitHubPullRequests(new HttpClientHandler { AllowAutoRedirect = true }));
    }
}
