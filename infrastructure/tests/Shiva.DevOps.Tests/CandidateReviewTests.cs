using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Tests;

/// <summary>SDM-P03-F06 independent review bound to the candidate digest.</summary>
public sealed class CandidateReviewTests
{
    /// <summary>Runs one execution to CandidateReady through the store and returns its id and candidate digest.</summary>
    internal static async Task<(Guid Id, string Digest)> CandidateAsync(GovFlow f)
    {
        var (taskId, key, grantId) = await f.GrantAsync();
        var body = new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "feature/gov-1" };
        var id = (await f.Ok(await f.Send(HttpMethod.Post, $"{f.P}/grants/{grantId}/executions", body), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        await using var h = new ServiceHarness(f.Db, f.Api.Clock);
        var capture = new CandidateCapture("diff --git a/src/new.cs b/src/new.cs\n",
            [new FileChange("src/new.cs", ChangeKind.Create, null, new string('c', 40), null, "100644", new string('d', 64))], []);
        await h.WithScopeAsync(async sp =>
        {
            var runs = sp.GetRequiredService<IExecutionRunStore>();
            var lease = await runs.ClaimNextAsync("runner:t", TimeSpan.FromMinutes(1), CancellationToken.None);
            return await runs.CompleteAsync(lease!, new AgentResult(true, "ok", capture), CancellationToken.None);
        });
        var candidate = await f.Ok(await f.Client.GetAsync($"{f.P}/executions/{id}/candidate"));
        return (id, candidate.GetProperty("digest").GetString()!);
    }

    internal static object Review(string digest, string verdict = "Accept", string? notes = null) => new { candidateDigest = digest, verdict, notes };

    [Fact]
    [Trait("Scenario", "P03-T22")]
    public async Task OnlyAnIndependentReviewerCanRecordADigestBoundVerdict()
    {
        await using var f = await GovFlow.StartAsync();
        var (id, digest) = await CandidateAsync(f);
        var path = $"{f.P}/executions/{id}/candidate/reviews";

        var self = await f.Send(HttpMethod.Post, path, Review(digest));   // the owner started this execution
        Assert.Equal(HttpStatusCode.Conflict, self.StatusCode);
        Assert.Equal("reviewer_not_independent", await GovFlow.Code(self));

        var auditor = await f.MemberAsync(ProjectRole.Auditor);
        var stale = await f.Send(HttpMethod.Post, path, Review(new string('0', 64)), via: auditor.Client);
        Assert.Equal("digest_mismatch", await GovFlow.Code(stale));

        var accepted = await f.Ok(await f.Send(HttpMethod.Post, path, Review(digest), via: auditor.Client), HttpStatusCode.Created);
        Assert.Equal("Accept", accepted.GetProperty("verdict").GetString());
        Assert.Equal(digest, accepted.GetProperty("candidateDigest").GetString());
        Assert.Equal(auditor.Id, accepted.GetProperty("reviewerId").GetGuid());

        var again = await f.Send(HttpMethod.Post, path, Review(digest), via: auditor.Client);
        Assert.Equal("already_reviewed", await GovFlow.Code(again));
        Assert.Equal(1, (await f.Ok(await f.Client.GetAsync(path))).GetArrayLength());
        Assert.Equal(1L, await f.Count("audit_events", "event_type = 'governance.candidate.review' AND outcome = 'Succeeded'"));
        Assert.False(await f.Db.ScalarAsync<bool>("SELECT has_table_privilege('sdm_app', 'sdm.candidate_reviews', 'UPDATE')"));
    }

    [Fact]
    [Trait("Scenario", "P03-T23")]
    public async Task ChangesRequestedNeedsNotesAndObserversCannotReview()
    {
        await using var f = await GovFlow.StartAsync();
        var (id, digest) = await CandidateAsync(f);
        var path = $"{f.P}/executions/{id}/candidate/reviews";

        var auditor = await f.MemberAsync(ProjectRole.Auditor);
        var bare = await f.Send(HttpMethod.Post, path, Review(digest, "ChangesRequested"), via: auditor.Client);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, bare.StatusCode);
        var changes = await f.Ok(await f.Send(HttpMethod.Post, path, Review(digest, "ChangesRequested", "Rename the class."), via: auditor.Client), HttpStatusCode.Created);
        Assert.Equal("Rename the class.", changes.GetProperty("notes").GetString());

        var observer = await f.MemberAsync(ProjectRole.Observer);
        var denied = await f.Send(HttpMethod.Post, path, Review(digest), via: observer.Client);
        Assert.False(denied.IsSuccessStatusCode);
        Assert.Equal(1L, await f.Count("candidate_reviews"));
    }
}
