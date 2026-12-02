using System.Net;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Tests;

/// <summary>SDM-P04-F03 prepared patch upload: owner with a recent MFA session, unified diffs only, append-only.</summary>
public sealed class PreparedPatchTests
{
    private const string Diff = "diff --git a/src/new.cs b/src/new.cs\nnew file mode 100644\n--- /dev/null\n+++ b/src/new.cs\n@@ -0,0 +1 @@\n+// new\n";

    [Fact]
    [Trait("Scenario", "P04-T09")]
    public async Task OwnerUploadsAndTheNewestPatchIsServed()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, _, _) = await f.GrantAsync();
        var path = $"{f.P}/tasks/{taskId}/prepared-patch";

        Assert.Equal(HttpStatusCode.NotFound, (await f.Client.GetAsync(path)).StatusCode);
        await f.Ok(await f.Send(HttpMethod.Post, path, new { patch = Diff }), HttpStatusCode.Created);
        var second = await f.Ok(await f.Send(HttpMethod.Post, path, new { patch = Diff + "+// more\n" }), HttpStatusCode.Created);

        var latest = await f.Ok(await f.Client.GetAsync(path));
        Assert.Equal(second.GetProperty("sha256").GetString(), latest.GetProperty("sha256").GetString());
        Assert.Equal(2L, await f.Count("prepared_patches"));   // both uploads stay on record
        Assert.Equal(2L, await f.Count("audit_events", "event_type = 'governance.task.patch' AND outcome = 'Succeeded'"));
        Assert.False(await f.Db.ScalarAsync<bool>("SELECT has_table_privilege('sdm_app', 'sdm.prepared_patches', 'UPDATE')"));
    }

    [Fact]
    [Trait("Scenario", "P04-T10")]
    public async Task OnlyRecentOwnersMayUploadAndOnlyUnifiedDiffs()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, _, _) = await f.GrantAsync();
        var path = $"{f.P}/tasks/{taskId}/prepared-patch";

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await f.Send(HttpMethod.Post, path, new { patch = "#!/bin/sh\nrm -rf /\n" })).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await f.Send(HttpMethod.Post, path, new { patch = "diff --git " + new string('x', 1_048_577) })).StatusCode);   // the 1 MiB body limit applies first

        var auditor = await f.MemberAsync(ProjectRole.Auditor);
        Assert.False((await f.Send(HttpMethod.Post, path, new { patch = Diff }, via: auditor.Client)).IsSuccessStatusCode);

        f.Api.Clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(HttpStatusCode.Forbidden, (await f.Send(HttpMethod.Post, path, new { patch = Diff })).StatusCode);
        Assert.Equal(0L, await f.Count("prepared_patches"));
    }
}
