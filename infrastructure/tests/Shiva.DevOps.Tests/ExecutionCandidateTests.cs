using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Tests;

/// <summary>SDM-P03-F05 verified candidate: scope check, server-side re-verification, immutable digest-bound record.</summary>
public sealed class ExecutionCandidateTests
{
    private const string Blob = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string NewBlob = "cccccccccccccccccccccccccccccccccccccccc";
    private const string Sha = "dddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd";

    private static readonly ScopeRule[] Rules =
    [
        new("k", "src/app.cs", ChangeKind.Modify, Blob, "100644", "100644"),
        new("k", "src/new.cs", ChangeKind.Create, null, null, "100644"),
    ];

    private static FileChange Modify(string path = "src/app.cs", string? oldBlob = Blob, string newBlob = NewBlob, string mode = "100644") =>
        new(path, ChangeKind.Modify, oldBlob, newBlob, "100644", mode, Sha);

    private static FileChange Create(string mode = "100644") => new("src/new.cs", ChangeKind.Create, null, NewBlob, null, mode, Sha);

    [Fact]
    [Trait("Scenario", "P03-T19")]
    public void ScopeAcceptsOnlyExactlyDeclaredChanges()
    {
        Assert.Null(CandidateScope.Violation([Modify(), Create()], Rules));
        Assert.Equal("no_changes", CandidateScope.Violation([], Rules));
        Assert.Equal("outside_scope: src/other.cs", CandidateScope.Violation([Modify("src/other.cs")], Rules));
        Assert.Equal("change_kind: src/app.cs", CandidateScope.Violation([new FileChange("src/app.cs", ChangeKind.Delete, Blob, null, "100644", null, null)], Rules));
        Assert.Equal("baseline_drift: src/app.cs", CandidateScope.Violation([Modify(oldBlob: NewBlob)], Rules));
        Assert.Equal("mode: src/app.cs", CandidateScope.Violation([Modify(mode: "100755")], Rules));
        Assert.Equal("mode: src/new.cs", CandidateScope.Violation([Create("120000")], Rules));
        Assert.Equal("mode_only: src/app.cs", CandidateScope.Violation([Modify(newBlob: Blob)], Rules));
    }

    private static async Task<(Guid Id, ExecutionLease Lease)> ClaimAsync(GovFlow f, ServiceHarness h, Guid taskId, string key, Guid grantId)
    {
        var body = new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "feature/gov-1" };
        var admitted = await f.Ok(await f.Send(HttpMethod.Post, $"{f.P}/grants/{grantId}/executions", body), HttpStatusCode.Created);
        var lease = await h.WithScopeAsync(sp => sp.GetRequiredService<IExecutionRunStore>().ClaimNextAsync("runner:t", TimeSpan.FromMinutes(1), CancellationToken.None));
        return (admitted.GetProperty("id").GetGuid(), lease!);
    }

    private static Task<bool> CompleteAsync(ServiceHarness h, ExecutionLease lease, AgentResult result) =>
        h.WithScopeAsync(sp => sp.GetRequiredService<IExecutionRunStore>().CompleteAsync(lease, result, CancellationToken.None));

    [Fact]
    [Trait("Scenario", "P03-T20")]
    public async Task InScopeCaptureBecomesAnImmutableDigestBoundCandidate()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, key, grantId) = await f.GrantAsync();
        await using var h = new ServiceHarness(f.Db, f.Api.Clock);
        var (id, lease) = await ClaimAsync(f, h, taskId, key, grantId);
        Assert.Equal(2, lease.Scope.Count);   // the claim carries the grant scope for this binding

        var capture = new CandidateCapture("diff --git a/src/new.cs b/src/new.cs\n", [Create()], [new CheckResult("Test", 0, false)]);
        Assert.True(await CompleteAsync(h, lease, new AgentResult(true, "ok", capture)));

        var candidate = await f.Ok(await f.Client.GetAsync($"{f.P}/executions/{id}/candidate"));
        Assert.Matches("^[0-9a-f]{64}$", candidate.GetProperty("digest").GetString());
        Assert.Contains("\"path\":\"src/new.cs\"", candidate.GetProperty("document").GetString());
        Assert.Equal(1L, await f.Count("execution_requests", $"id = '{id}' AND state = 'CandidateReady'"));
        Assert.False(await f.Db.ScalarAsync<bool>("SELECT has_table_privilege('sdm_app', 'sdm.execution_candidates', 'UPDATE')"));
        Assert.False(await f.Db.ScalarAsync<bool>("SELECT has_table_privilege('sdm_app', 'sdm.execution_candidates', 'DELETE')"));
    }

    [Fact]
    [Trait("Scenario", "P03-T21")]
    public async Task OutOfScopeOrMissingCaptureFailsWithoutACandidate()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, key, grantId) = await f.GrantAsync();
        await using var h = new ServiceHarness(f.Db, f.Api.Clock);

        var (first, l1) = await ClaimAsync(f, h, taskId, key, grantId);
        var sneaky = new CandidateCapture("diff", [Create(), Modify(".github/workflows/x.yml", oldBlob: null)], []);
        Assert.True(await CompleteAsync(h, l1, new AgentResult(true, "ok", sneaky)));   // the worker's claim is not trusted
        Assert.Equal("Candidate rejected: outside_scope: .github/workflows/x.yml",
            await f.Db.ScalarAsync<string>($"SELECT finish_reason FROM sdm.execution_requests WHERE id = '{first}'"));

        var (second, l2) = await ClaimAsync(f, h, taskId, key, grantId);
        Assert.True(await CompleteAsync(h, l2, new AgentResult(true, "ok")));
        Assert.Equal("Failed", await f.Db.ScalarAsync<string>($"SELECT state FROM sdm.execution_requests WHERE id = '{second}'"));
        Assert.Equal(0L, await f.Count("execution_candidates"));
        Assert.Equal(HttpStatusCode.NotFound, (await f.Client.GetAsync($"{f.P}/executions/{second}/candidate")).StatusCode);
    }
}
