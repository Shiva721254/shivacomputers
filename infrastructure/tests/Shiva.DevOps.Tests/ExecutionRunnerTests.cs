using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shiva.DevOps.Application;
using Shiva.DevOps.Worker;

namespace Shiva.DevOps.Tests;

/// <summary>SDM-P03-F02 runner: claim, heartbeat, fencing and stop-wins semantics against real PostgreSQL.</summary>
public sealed class ExecutionRunnerTests
{
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(60);

    // In-scope capture for the GovFlow grant (src/new.cs may be created with mode 100644).
    private static readonly CandidateCapture Capture = new("diff --git a/src/new.cs b/src/new.cs\n",
        [new Shiva.DevOps.Domain.FileChange("src/new.cs", Shiva.DevOps.Domain.ChangeKind.Create, null, new string('c', 40), null, "100644", new string('d', 64))], []);

    private sealed class FakeAgent(Func<ExecutionLease, CancellationToken, Task<AgentResult>> run) : IExecutionAgent
    {
        public Task<AgentResult> RunAsync(ExecutionLease lease, CancellationToken ct) => run(lease, ct);
    }

    private static async Task<Guid> AdmitAsync(GovFlow f)
    {
        var (taskId, key, grantId) = await f.GrantAsync();
        var body = new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "feature/gov-1" };
        var admitted = await f.Ok(await f.Send(HttpMethod.Post, $"{f.P}/grants/{grantId}/executions", body), HttpStatusCode.Created);
        return admitted.GetProperty("id").GetGuid();
    }

    private static ExecutionRunner Runner(ServiceHarness h, IExecutionAgent agent, TimeSpan? heartbeat = null) =>
        new(h.Services.GetRequiredService<IServiceScopeFactory>(), agent,
            new ExecutionRunnerOptions { LeaseDuration = Lease, HeartbeatInterval = heartbeat ?? TimeSpan.FromMilliseconds(50), WorkerId = "runner:test" },
            h.Clock, NullLogger<ExecutionRunner>.Instance);

    private static Task<string> State(GovFlow f, Guid id) => f.Db.ScalarAsync<string>($"SELECT state FROM sdm.execution_requests WHERE id = '{id}'");

    private static IExecutionRunStore Store(IServiceProvider sp) => sp.GetRequiredService<IExecutionRunStore>();

    [Fact]
    [Trait("Scenario", "P03-T07")]
    public async Task ClaimedExecutionReachesCandidateReady()
    {
        await using var f = await GovFlow.StartAsync();
        var id = await AdmitAsync(f);
        await using var h = new ServiceHarness(f.Db, f.Api.Clock);
        var agent = new FakeAgent((lease, _) => Task.FromResult(new AgentResult(true, $"done {lease.Fence}", Capture)));

        Assert.True(await Runner(h, agent).RunOnceAsync(CancellationToken.None));
        Assert.Equal("CandidateReady", await State(f, id));
        Assert.Equal(1L, await f.Count("execution_requests", "fencing_version = 1 AND lease_owner IS NULL"));
        Assert.False(await Runner(h, agent).RunOnceAsync(CancellationToken.None));   // nothing left
    }

    [Fact]
    [Trait("Scenario", "P03-T08")]
    public async Task DefaultAgentFailsSafely()
    {
        await using var f = await GovFlow.StartAsync();
        var id = await AdmitAsync(f);
        await using var h = new ServiceHarness(f.Db, f.Api.Clock);

        Assert.True(await Runner(h, h.Services.GetRequiredService<IExecutionAgent>()).RunOnceAsync(CancellationToken.None));
        Assert.Equal("Failed", await State(f, id));
        Assert.Contains("Agent:Mode=None", await f.Db.ScalarAsync<string>($"SELECT finish_reason FROM sdm.execution_requests WHERE id = '{id}'"));
    }

    [Fact]
    [Trait("Scenario", "P03-T09")]
    public async Task EmergencyStopDuringRunCancelsTheAgentAndRecordsNothing()
    {
        await using var f = await GovFlow.StartAsync();
        var id = await AdmitAsync(f);
        await using var h = new ServiceHarness(f.Db, f.Api.Clock);
        var started = new TaskCompletionSource();
        var agent = new FakeAgent(async (_, ct) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return new AgentResult(true, "never");
        });

        var run = Runner(h, agent).RunOnceAsync(CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var control = await f.Ok(await f.Client.GetAsync($"{f.P}/governance-control"));
        await f.Post($"{f.P}/governance-control/stop", new { reason = "Incident" }, $"\"{control.GetProperty("version").GetString()}\"");

        Assert.True(await run.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal("Cancelled", await State(f, id));
    }

    [Fact]
    [Trait("Scenario", "P03-T10")]
    public async Task ExpiredLeaseIsReclaimedAndTheStaleRunnerIsFenced()
    {
        await using var f = await GovFlow.StartAsync();
        var id = await AdmitAsync(f);
        await using var h = new ServiceHarness(f.Db, f.Api.Clock);

        var stale = await h.WithScopeAsync(sp => Store(sp).ClaimNextAsync("runner:a", Lease, CancellationToken.None));
        Assert.NotNull(stale);
        Assert.Null(await h.WithScopeAsync(sp => Store(sp).ClaimNextAsync("runner:b", Lease, CancellationToken.None)));   // still leased

        f.Api.Clock.Advance(Lease + TimeSpan.FromSeconds(1));
        var fresh = await h.WithScopeAsync(sp => Store(sp).ClaimNextAsync("runner:b", Lease, CancellationToken.None));
        Assert.NotNull(fresh);
        Assert.Equal(stale!.Fence + 1, fresh!.Fence);

        Assert.False(await h.WithScopeAsync(sp => Store(sp).RenewAsync(stale, Lease, CancellationToken.None)));
        Assert.False(await h.WithScopeAsync(sp => Store(sp).CompleteAsync(stale, new AgentResult(true, "late", Capture), CancellationToken.None)));
        Assert.Equal("Running", await State(f, id));
        Assert.True(await h.WithScopeAsync(sp => Store(sp).CompleteAsync(fresh, new AgentResult(true, "ok", Capture), CancellationToken.None)));
        Assert.Equal("CandidateReady", await State(f, id));
    }
}
