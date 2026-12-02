using System.Net;
using System.Text.Json;

namespace Shiva.DevOps.Tests;

/// <summary>SDM-P03-F01 execution requests through the real HTTP pipeline and PostgreSQL.</summary>
public sealed class GovernanceExecutionTests
{
    private static object Body(Guid taskId, string key, string operation = "LocalImplement", string target = "feature/gov-1") =>
        new { taskId, operation, bindingKey = key, targetRef = target };

    [Fact]
    [Trait("Scenario", "P03-T01")]
    public async Task AllowedRequestIsAdmittedOnceAndAudited()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, key, grantId) = await f.GrantAsync();
        var path = $"{f.P}/grants/{grantId}/executions";
        var first = await f.Ok(await f.Send(HttpMethod.Post, path, Body(taskId, key)), HttpStatusCode.Created);
        Assert.Equal("Admitted", first.GetProperty("state").GetString());
        Assert.Equal(1L, await f.Count("execution_requests", "state = 'Admitted'"));
        Assert.Equal(1L, await f.Count("audit_events", "event_type = 'governance.execution.request' AND outcome = 'Succeeded'"));

        // One active execution per task.
        var second = await f.Send(HttpMethod.Post, path, Body(taskId, key));
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("execution_active", await GovFlow.Code(second));

        var read = await f.Ok(await f.Client.GetAsync($"{f.P}/executions/{first.GetProperty("id").GetGuid()}"));
        Assert.Equal(first.GetProperty("id").GetGuid(), read.GetProperty("id").GetGuid());
        Assert.Equal(1, (await f.Ok(await f.Client.GetAsync($"{f.P}/executions"))).GetProperty("items").GetArrayLength());
    }

    [Fact]
    [Trait("Scenario", "P03-T02")]
    public async Task DeniedEvaluationAdmitsNothing()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, key, grantId) = await f.GrantAsync();
        var path = $"{f.P}/grants/{grantId}/executions";

        var protectedRef = await f.Send(HttpMethod.Post, path, Body(taskId, key, target: "main"));
        Assert.Equal(HttpStatusCode.Conflict, protectedRef.StatusCode);
        Assert.Equal("execution_denied", await GovFlow.Code(protectedRef));

        var publish = await f.Send(HttpMethod.Post, path, Body(taskId, key, operation: "FeaturePublish"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, publish.StatusCode);
        Assert.Equal("operation_not_executable", await GovFlow.Code(publish));
        Assert.Equal(0L, await f.Count("execution_requests"));
    }

    [Fact]
    [Trait("Scenario", "P03-T03")]
    public async Task StaleSessionMustReauthenticate()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, key, grantId) = await f.GrantAsync();
        f.Api.Clock.Advance(TimeSpan.FromMinutes(11));
        await f.Db.ExecAsync($"UPDATE sdm.repository_refs SET observed_at = '{f.Api.Clock.GetUtcNow():O}'");
        var stale = await f.Send(HttpMethod.Post, $"{f.P}/grants/{grantId}/executions", Body(taskId, key));
        Assert.Equal(HttpStatusCode.Forbidden, stale.StatusCode);
        Assert.Equal("reauthentication_required", await GovFlow.Code(stale));
        Assert.Equal(0L, await f.Count("execution_requests"));
    }

    [Fact]
    [Trait("Scenario", "P03-T04")]
    public async Task EmergencyStopCancelsActiveExecutionsAndBlocksNewOnes()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, key, grantId) = await f.GrantAsync();
        var path = $"{f.P}/grants/{grantId}/executions";
        var admitted = await f.Ok(await f.Send(HttpMethod.Post, path, Body(taskId, key)), HttpStatusCode.Created);

        var control = await f.Ok(await f.Client.GetAsync($"{f.P}/governance-control"));
        await f.Post($"{f.P}/governance-control/stop", new { reason = "Incident" }, $"\"{control.GetProperty("version").GetString()}\"");

        var read = await f.Ok(await f.Client.GetAsync($"{f.P}/executions/{admitted.GetProperty("id").GetGuid()}"));
        Assert.Equal("Cancelled", read.GetProperty("state").GetString());
        Assert.StartsWith("Emergency stop", read.GetProperty("finishReason").GetString());

        var blocked = await f.Send(HttpMethod.Post, path, Body(taskId, key));
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal("execution_denied", await GovFlow.Code(blocked));
    }

    [Fact]
    [Trait("Scenario", "P03-T05")]
    public async Task RevocationAndOwnerCancelEndActiveExecutions()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, key, grantId) = await f.GrantAsync();
        var path = $"{f.P}/grants/{grantId}/executions";
        var first = await f.Ok(await f.Send(HttpMethod.Post, path, Body(taskId, key)), HttpStatusCode.Created);
        var id = first.GetProperty("id").GetGuid();

        var cancelled = await f.Post($"{f.P}/executions/{id}/cancel", new { reason = "Not needed" });
        Assert.Equal("Cancelled", cancelled.GetProperty("state").GetString());
        Assert.Equal("Owner: Not needed", cancelled.GetProperty("finishReason").GetString());

        // A new execution can be admitted now, and revoking the grant cancels it.
        var second = await f.Ok(await f.Send(HttpMethod.Post, path, Body(taskId, key)), HttpStatusCode.Created);
        await f.Post($"{f.P}/grants/{grantId}/revoke", new { reason = "Stop all" });
        var read = await f.Ok(await f.Client.GetAsync($"{f.P}/executions/{second.GetProperty("id").GetGuid()}"));
        Assert.Equal("Cancelled", read.GetProperty("state").GetString());
        Assert.Equal(0L, await f.Count("execution_requests", "state IN ('Admitted', 'Running')"));
    }

    [Fact]
    [Trait("Scenario", "P03-T06")]
    public async Task RuntimeRoleCannotDeleteExecutionHistory()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, key, grantId) = await f.GrantAsync();
        await f.Ok(await f.Send(HttpMethod.Post, $"{f.P}/grants/{grantId}/executions", Body(taskId, key)), HttpStatusCode.Created);
        await Assert.ThrowsAsync<Npgsql.PostgresException>(() => f.Db.ExecAsync("DELETE FROM sdm.execution_requests", f.Db.AppConnection));
        Assert.Equal(1L, await f.Count("execution_requests"));
    }
}
