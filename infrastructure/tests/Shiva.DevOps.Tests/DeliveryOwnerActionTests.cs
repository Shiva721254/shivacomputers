using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;

namespace Shiva.DevOps.Tests;

/// <summary>ACCEPTANCE-P04 finding 4: owner retry of a failed delivery and owner cancel of an undelivered one.</summary>
public sealed class DeliveryOwnerActionTests
{
    /// <summary>Integrates a reviewed candidate, which queues a Pending delivery; returns the execution id.</summary>
    private static async Task<Guid> QueuedDeliveryAsync(GovFlow f)
    {
        var (id, digest) = await CandidateReviewTests.CandidateAsync(f);
        var auditor = await f.MemberAsync(ProjectRole.Auditor);
        await f.Ok(await f.Send(HttpMethod.Post, $"{f.P}/executions/{id}/candidate/reviews", CandidateReviewTests.Review(digest), via: auditor.Client), HttpStatusCode.Created);
        await f.Ok(await f.Send(HttpMethod.Post, $"{f.P}/executions/{id}/candidate/integration", new { candidateDigest = digest, outcome = "Integrate" }), HttpStatusCode.Created);
        return id;
    }

    private static Task SetAsync(GovFlow f, string assignments) => f.Db.ExecAsync($"UPDATE sdm.deliveries SET {assignments}");

    private static Task FailAsync(GovFlow f) => SetAsync(f, "state = 'Failed', attempts = 5, last_error = 'installation_missing: test'");

    private static string Path(GovFlow f, Guid id, string action) => $"{f.P}/executions/{id}/candidate/delivery/{action}";

    private static async Task<JsonElement> DeliveryAsync(GovFlow f, Guid id) => await f.Ok(await f.Client.GetAsync($"{f.P}/executions/{id}/candidate/delivery"));

    [Fact]
    [Trait("Scenario", "P05-T01")]
    public async Task OwnerRetriesAFailedDeliveryWithAFreshAttemptBudget()
    {
        await using var f = await GovFlow.StartAsync();
        var id = await QueuedDeliveryAsync(f);
        Assert.Equal("delivery_not_failed", await GovFlow.Code(await f.Send(HttpMethod.Post, Path(f, id, "retry"), new { })));
        await FailAsync(f);

        var retried = await f.Post(Path(f, id, "retry"), new { });
        Assert.Equal("Pending", retried.GetProperty("state").GetString());
        Assert.Equal(0, retried.GetProperty("attempts").GetInt32());
        Assert.Equal(JsonValueKind.Null, retried.GetProperty("lastError").ValueKind);
        Assert.Equal(1L, await f.Count("audit_events", "event_type = 'governance.delivery.retry' AND outcome = 'Succeeded'"));

        await using var h = new ServiceHarness(f.Db, f.Api.Clock);
        Assert.True(await h.WithScopeAsync(sp => sp.GetRequiredService<DeliveryService>().RunOnceAsync("delivery:t", CancellationToken.None)));   // due again
    }

    [Fact]
    [Trait("Scenario", "P05-T02")]
    public async Task RetryResumesAtThePullRequestStepWhenTheCommitIsAlreadyPushed()
    {
        await using var f = await GovFlow.StartAsync();
        var id = await QueuedDeliveryAsync(f);
        await SetAsync(f, $"commit_sha = '{new string('a', 40)}'");
        await FailAsync(f);

        var retried = await f.Post(Path(f, id, "retry"), new { });
        Assert.Equal("Pushed", retried.GetProperty("state").GetString());
        Assert.Equal(new string('a', 40), retried.GetProperty("commitSha").GetString());
    }

    [Fact]
    [Trait("Scenario", "P05-T03")]
    public async Task OwnerCancelsAnUndeliveredDeliveryAndTheWorkerNeverPicksItUp()
    {
        await using var f = await GovFlow.StartAsync();
        var id = await QueuedDeliveryAsync(f);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await f.Send(HttpMethod.Post, Path(f, id, "cancel"), new { reason = "" })).StatusCode);

        var cancelled = await f.Post(Path(f, id, "cancel"), new { reason = "Wrong target branch" });
        Assert.Equal("Cancelled", cancelled.GetProperty("state").GetString());
        Assert.Contains("Wrong target branch", cancelled.GetProperty("lastError").GetString());
        Assert.Equal("delivery_finished", await GovFlow.Code(await f.Send(HttpMethod.Post, Path(f, id, "cancel"), new { reason = "again" })));
        Assert.Equal("delivery_not_failed", await GovFlow.Code(await f.Send(HttpMethod.Post, Path(f, id, "retry"), new { })));
        Assert.Equal(1L, await f.Count("audit_events", "event_type = 'governance.delivery.cancel' AND outcome = 'Succeeded'"));

        await using var h = new ServiceHarness(f.Db, f.Api.Clock);
        Assert.False(await h.WithScopeAsync(sp => sp.GetRequiredService<DeliveryService>().RunOnceAsync("delivery:t", CancellationToken.None)));
        Assert.Equal("Cancelled", (await DeliveryAsync(f, id)).GetProperty("state").GetString());
    }

    [Fact]
    [Trait("Scenario", "P05-T04")]
    public async Task OnlyARecentOwnerMayActAndNeverWhileAWorkerHoldsTheLease()
    {
        await using var f = await GovFlow.StartAsync();
        var id = await QueuedDeliveryAsync(f);
        await FailAsync(f);

        var auditor = await f.MemberAsync(ProjectRole.Auditor);
        Assert.False((await f.Send(HttpMethod.Post, Path(f, id, "retry"), new { }, via: auditor.Client)).IsSuccessStatusCode);
        var leaseEnd = f.Api.Clock.GetUtcNow().AddMinutes(5).ToString("O", CultureInfo.InvariantCulture);
        await SetAsync(f, $"lease_owner = 'delivery:x', lease_expires_at = '{leaseEnd}'");
        Assert.Equal("delivery_busy", await GovFlow.Code(await f.Send(HttpMethod.Post, Path(f, id, "cancel"), new { reason = "x" })));

        f.Api.Clock.Advance(TimeSpan.FromMinutes(11));   // lease expired, but the owner session is no longer recent
        Assert.Equal(HttpStatusCode.Forbidden, (await f.Send(HttpMethod.Post, Path(f, id, "retry"), new { })).StatusCode);
        Assert.Equal("Failed", (await DeliveryAsync(f, id)).GetProperty("state").GetString());
        Assert.Equal(0L, await f.Count("audit_events", "event_type LIKE 'governance.delivery.%' AND outcome = 'Succeeded'"));
    }

    [Fact]
    [Trait("Scenario", "P05-T05")]
    public async Task EmergencyStopBlocksRetryButNeverCancel()
    {
        await using var f = await GovFlow.StartAsync();
        var id = await QueuedDeliveryAsync(f);
        await FailAsync(f);
        var control = await f.Ok(await f.Client.GetAsync($"{f.P}/governance-control"));
        await f.Post($"{f.P}/governance-control/stop", new { reason = "Incident" }, $"\"{control.GetProperty("version").GetString()}\"");

        Assert.Equal("emergency_stop", await GovFlow.Code(await f.Send(HttpMethod.Post, Path(f, id, "retry"), new { })));
        Assert.Equal("Cancelled", (await f.Post(Path(f, id, "cancel"), new { reason = "Stop it" })).GetProperty("state").GetString());
    }

    [Fact]
    [Trait("Scenario", "P05-T06")]
    public void DomainRefusesInvalidTransitions()
    {
        var d = (Delivery)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Delivery));
        Assert.Throws<InvalidOperationException>(() => d.Retry(DateTimeOffset.UnixEpoch));   // Pending, not Failed
        d.Cancel(DateTimeOffset.UnixEpoch, "x");
        Assert.Equal(DeliveryState.Cancelled, d.State);
        Assert.False(d.CanCancel);
        Assert.Throws<InvalidOperationException>(() => d.Cancel(DateTimeOffset.UnixEpoch, "again"));
    }
}
