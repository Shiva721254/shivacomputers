using System.Net;
using System.Security.Cryptography;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Tests;

/// <summary>SDM-P03-F07 owner integration decision (owner decision A: an independent Accept is always required).</summary>
public sealed class IntegrationDecisionTests
{
    private static object Decision(string digest, string outcome = "Integrate", string? reason = null) => new { candidateDigest = digest, outcome, reason };

    private static async Task ReviewAsync(GovFlow f, Guid id, string digest, string verdict = "Accept", string? notes = null)
    {
        var auditor = await f.MemberAsync(ProjectRole.Auditor);
        await f.Ok(await f.Send(HttpMethod.Post, $"{f.P}/executions/{id}/candidate/reviews", CandidateReviewTests.Review(digest, verdict, notes), via: auditor.Client),
            HttpStatusCode.Created);
    }

    [Fact]
    [Trait("Scenario", "P03-T24")]
    public async Task IntegrationNeedsAnIndependentAcceptAndYieldsAChecksummedBundle()
    {
        await using var f = await GovFlow.StartAsync();
        var (id, digest) = await CandidateReviewTests.CandidateAsync(f);
        var path = $"{f.P}/executions/{id}/candidate/integration";

        var early = await f.Send(HttpMethod.Post, path, Decision(digest));
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        Assert.Equal("review_required", await GovFlow.Code(early));
        Assert.Equal(HttpStatusCode.NotFound, (await f.Client.GetAsync($"{f.P}/executions/{id}/candidate/bundle")).StatusCode);

        await ReviewAsync(f, id, digest);
        Assert.Equal("digest_mismatch", await GovFlow.Code(await f.Send(HttpMethod.Post, path, Decision(new string('0', 64)))));
        var decided = await f.Ok(await f.Send(HttpMethod.Post, path, Decision(digest)), HttpStatusCode.Created);
        Assert.Equal("Integrate", decided.GetProperty("outcome").GetString());

        var bundle = await f.Client.GetAsync($"{f.P}/executions/{id}/candidate/bundle");
        Assert.Equal(HttpStatusCode.OK, bundle.StatusCode);
        var bytes = await bundle.Content.ReadAsByteArrayAsync();
        var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
        Assert.Equal(sha, bundle.Headers.GetValues("X-Content-SHA256").Single());
        Assert.Equal(sha, decided.GetProperty("bundleSha256").GetString());
        Assert.StartsWith("diff --git", System.Text.Encoding.UTF8.GetString(bytes));

        Assert.Equal("already_decided", await GovFlow.Code(await f.Send(HttpMethod.Post, path, Decision(digest, "Reject", "Changed my mind"))));
        var auditor = await f.MemberAsync(ProjectRole.Auditor);
        Assert.False((await auditor.Client.GetAsync($"{f.P}/executions/{id}/candidate/bundle")).IsSuccessStatusCode);   // owner-only artifact
        Assert.False(await f.Db.ScalarAsync<bool>("SELECT has_table_privilege('sdm_app', 'sdm.integration_decisions', 'UPDATE')"));
    }

    [Fact]
    [Trait("Scenario", "P03-T25")]
    public async Task ChangesRequestedBlocksIntegrationAndRejectNeedsAReason()
    {
        await using var f = await GovFlow.StartAsync();
        var (id, digest) = await CandidateReviewTests.CandidateAsync(f);
        var path = $"{f.P}/executions/{id}/candidate/integration";
        await ReviewAsync(f, id, digest);
        await ReviewAsync(f, id, digest, "ChangesRequested", "Missing tests.");

        Assert.Equal("changes_requested", await GovFlow.Code(await f.Send(HttpMethod.Post, path, Decision(digest))));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await f.Send(HttpMethod.Post, path, Decision(digest, "Reject"))).StatusCode);
        var rejected = await f.Ok(await f.Send(HttpMethod.Post, path, Decision(digest, "Reject", "Missing tests.")), HttpStatusCode.Created);
        Assert.Equal("Reject", rejected.GetProperty("outcome").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await f.Client.GetAsync($"{f.P}/executions/{id}/candidate/bundle")).StatusCode);
    }

    [Fact]
    [Trait("Scenario", "P03-T26")]
    public async Task EmergencyStopAndStaleSessionBlockIntegration()
    {
        await using var f = await GovFlow.StartAsync();
        var (id, digest) = await CandidateReviewTests.CandidateAsync(f);
        var path = $"{f.P}/executions/{id}/candidate/integration";
        await ReviewAsync(f, id, digest);

        var control = await f.Ok(await f.Client.GetAsync($"{f.P}/governance-control"));
        await f.Post($"{f.P}/governance-control/stop", new { reason = "Incident" }, $"\"{control.GetProperty("version").GetString()}\"");
        Assert.Equal("emergency_stop", await GovFlow.Code(await f.Send(HttpMethod.Post, path, Decision(digest))));

        f.Api.Clock.Advance(TimeSpan.FromMinutes(11));
        var stale = await f.Send(HttpMethod.Post, path, Decision(digest, "Reject", "late"));
        Assert.Equal(HttpStatusCode.Forbidden, stale.StatusCode);
        Assert.Equal(0L, await f.Count("integration_decisions"));
    }
}
