using Microsoft.EntityFrameworkCore;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Shiva.DevOps.Tests;

/// <summary>Durable synchronization against real PostgreSQL with the synthetic provider.</summary>
[Collection("database")]
public sealed class RepositorySyncTests
{
    private static async Task<SyncJob> RunAsync(ServiceHarness h, Guid installationId, string key)
    {
        var accepted = await h.RequestSyncAsync(installationId, key);
        Assert.Equal(ResultStatus.Accepted, accepted.Status);
        Assert.True(await h.Worker.RunOnceAsync(CancellationToken.None));
        return (await h.GetJobAsync(accepted.Value!.JobId))!;
    }

    [Fact]
    [Trait("Scenario", "P01-T21")]
    public async Task SyntheticInventoryProducesCorrectObservations()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();

        var job = await RunAsync(h, installation.Id, "first-sync-0001");

        Assert.Equal(SyncJobState.Succeeded, job.State);
        Assert.Equal(4L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.repositories"));
        Assert.Equal(4L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.repositories WHERE provider_mode = 'Synthetic'"));
        Assert.Equal(3L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'Accessible'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'Archived'"));
        Assert.Equal(8L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.repository_refs"));
        Assert.Equal(8L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.pull_request_observations"));
        Assert.Equal(12L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.pipeline_observations"));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_runs WHERE disposition = 'Complete' AND complete_inventory"));
        Assert.Equal(4L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_inventory_entries"));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.outbox_messages WHERE event_type = 'sync.requested'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.audit_events WHERE event_type = 'sync.run.finished'"));
        Assert.Null((await h.GetJobAsync(job.Id))!.LeaseOwner); // lease released
    }

    [Fact]
    [Trait("Scenario", "P01-T32")]
    public async Task FailedCiRunIsStoredAccurately()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();
        await RunAsync(h, installation.Id, "ci-sync-000001");
        Assert.Equal(4L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.pipeline_observations WHERE status = 'Completed' AND conclusion = 'Failure'"));
        Assert.Equal(4L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.pipeline_observations WHERE status = 'InProgress' AND conclusion = 'None'"));
    }

    [Fact]
    [Trait("Scenario", "P01-T22")]
    public async Task DuplicateRequestReturnsTheSameJobAndDifferentParametersConflict()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();

        var first = await h.RequestSyncAsync(installation.Id, "dup-key-000001");
        var second = await h.RequestSyncAsync(installation.Id, "dup-key-000001");
        Assert.Equal(first.Value!.JobId, second.Value!.JobId);
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_jobs"));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.outbox_messages"));

        // Concurrent duplicates also collapse to one job.
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => h.RequestSyncAsync(installation.Id, "race-key-000001")));
        Assert.Single(concurrent.Select(c => c.Value!.JobId).Distinct());
        Assert.Equal(2L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_jobs"));

        // Same key, different authorized parameters (stored fingerprint differs) => conflict.
        await db.ExecAsync("UPDATE sdm.sync_jobs SET request_fingerprint = 'different' WHERE idempotency_key = 'dup-key-000001'");
        var conflict = await h.RequestSyncAsync(installation.Id, "dup-key-000001");
        Assert.Equal(ResultStatus.Conflict, conflict.Status);
    }

    [Fact]
    [Trait("Scenario", "P01-T23")]
    public async Task RenamedRepositoryKeepsItsIdentityAndAssociations()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();
        await RunAsync(h, installation.Id, "rename-a-000001");
        var before = await db.ScalarAsync<Guid>("SELECT id FROM sdm.repositories WHERE external_id = 990100001");
        var project = Project.Create("WEB", "Website", DateTimeOffset.UtcNow);
        await h.DbAsync(async ctx =>
        {
            ctx.Projects.Add(project);
            ctx.ProjectRepositories.Add(ProjectRepository.Associate(project.Id, before, DateTimeOffset.UtcNow));
            await ctx.SaveChangesAsync();
            return 0;
        });

        h.Provider.Replace(h.Provider.Repositories.Select(r => r.ExternalId == 990_100_001 ? r with { FullName = $"{SyntheticProviderState.AccountLogin}/renamed-website" } : r));
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await RunAsync(h, installation.Id, "rename-b-000001");

        Assert.Equal(before, await db.ScalarAsync<Guid>("SELECT id FROM sdm.repositories WHERE external_id = 990100001"));
        Assert.Equal($"{SyntheticProviderState.AccountLogin}/renamed-website", await db.ScalarAsync<string>("SELECT name FROM sdm.repositories WHERE external_id = 990100001"));
        Assert.Equal(1L, await db.ScalarAsync<long>($"SELECT count(*) FROM sdm.project_repositories WHERE repository_id = '{before}'"));
        Assert.Equal(4L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.repositories"));
    }

    [Fact]
    [Trait("Scenario", "P01-T24")]
    public async Task CompleteInventoryMarksRemovedRepositoryAsAccessLostWithoutDeleting()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();
        await RunAsync(h, installation.Id, "lost-a-0000001");
        var repoId = await db.ScalarAsync<Guid>("SELECT id FROM sdm.repositories WHERE external_id = 990100002");
        var project = Project.Create("API", "API", DateTimeOffset.UtcNow);
        await h.DbAsync(async ctx =>
        {
            ctx.Projects.Add(project);
            ctx.ProjectRepositories.Add(ProjectRepository.Associate(project.Id, repoId, DateTimeOffset.UtcNow));
            await ctx.SaveChangesAsync();
            return 0;
        });

        h.Provider.Replace(h.Provider.Repositories.Where(r => r.ExternalId != 990_100_002));
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        var job = await RunAsync(h, installation.Id, "lost-b-0000001");

        Assert.Equal(SyncJobState.Succeeded, job.State);
        Assert.Equal("AccessLost", await db.ScalarAsync<string>($"SELECT access_state FROM sdm.installation_repositories WHERE repository_id = '{repoId}'"));
        Assert.Equal(1L, await db.ScalarAsync<long>($"SELECT count(*) FROM sdm.repositories WHERE id = '{repoId}'"));
        Assert.Equal(1L, await db.ScalarAsync<long>($"SELECT count(*) FROM sdm.project_repositories WHERE repository_id = '{repoId}'"));
        Assert.True(await db.ScalarAsync<long>($"SELECT count(*) FROM sdm.pull_request_observations WHERE repository_id = '{repoId}'") > 0);
    }

    [Fact]
    [Trait("Scenario", "P01-T25")]
    public async Task IncompleteInventoryNeverRemovesAccess()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();
        await RunAsync(h, installation.Id, "inc-a-00000001");

        h.Provider.Fault = SyntheticFault.IncompleteInventory; // last repository missing from a partial listing
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        var job = await RunAsync(h, installation.Id, "inc-b-00000001");

        Assert.Equal(SyncJobState.Partial, job.State);
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'AccessLost'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_runs WHERE disposition = 'Partial' AND NOT complete_inventory"));
    }

    [Fact]
    [Trait("Scenario", "P01-T26")]
    public async Task PermissionErrorBlocksSafelyAndRestrictsTheInstallation()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();
        await RunAsync(h, installation.Id, "perm-a-0000001");

        h.Provider.Fault = SyntheticFault.PermissionDenied;
        var job = await RunAsync(h, installation.Id, "perm-b-0000001");

        Assert.Equal(SyncJobState.Blocked, job.State);
        Assert.Equal("permission_denied", job.LastErrorCode);
        Assert.Equal("Restricted", await db.ScalarAsync<string>($"SELECT status FROM sdm.github_installations WHERE id = '{installation.Id}'"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'AccessLost'"));
        Assert.Equal(4L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.repositories"));
        Assert.False(await h.Worker.RunOnceAsync(CancellationToken.None)); // blocked jobs are not retried automatically
    }

    [Fact]
    [Trait("Scenario", "P01-T27")]
    public async Task RateLimitUsesBoundedBackoffThenStops()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();
        h.Provider.Fault = SyntheticFault.RateLimited;
        h.Provider.RetryAfter = TimeSpan.FromSeconds(90);

        var job = await RunAsync(h, installation.Id, "rate-000000001");
        Assert.Equal(SyncJobState.Retrying, job.State);
        Assert.Equal(1, job.Attempts);
        var wait = job.NextAttemptAt - h.Clock.GetUtcNow();
        Assert.InRange(wait, TimeSpan.FromSeconds(89), TimeSpan.FromMinutes(15)); // respects Retry-After

        Assert.False(await h.Worker.RunOnceAsync(CancellationToken.None)); // not due yet

        h.Clock.Advance(TimeSpan.FromMinutes(16));
        Assert.True(await h.Worker.RunOnceAsync(CancellationToken.None));
        h.Clock.Advance(TimeSpan.FromMinutes(16));
        Assert.True(await h.Worker.RunOnceAsync(CancellationToken.None));
        var final = (await h.GetJobAsync(job.Id))!;
        Assert.Equal(SyncJobState.Failed, final.State);
        Assert.Equal(SyncJob.MaxAttempts, final.Attempts);

        h.Clock.Advance(TimeSpan.FromHours(1));
        Assert.False(await h.Worker.RunOnceAsync(CancellationToken.None)); // bounded: no further attempts
    }

    [Fact]
    [Trait("Scenario", "P01-T28")]
    public async Task OutageKeepsLastKnownDataAndMarksItStale()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();
        await RunAsync(h, installation.Id, "out-a-00000001");

        h.Provider.Fault = SyntheticFault.Outage;
        var job = await RunAsync(h, installation.Id, "out-b-00000001");

        Assert.Equal(SyncJobState.Retrying, job.State);
        Assert.Equal("provider_unavailable", job.LastErrorCode);
        Assert.Equal(4L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'Stale'"));
        Assert.Equal(4L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.repositories"));
        Assert.Equal(8L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.repository_refs"));

        // The catalog shows the stale flag.
        var repos = await h.WithScopeAsync(sp => sp.GetRequiredService<ProjectCatalogService>()
            .ListRepositoriesAsync(new Actor(Guid.NewGuid(), true, true, "t"), PageRequest.Create(null, 100), CancellationToken.None));
        Assert.All(repos.Items, r => Assert.True(r.Observation.IsStale));

        // Recovery after the outage clears the stale state.
        h.Provider.Fault = SyntheticFault.None;
        h.Clock.Advance(TimeSpan.FromMinutes(16));
        Assert.True(await h.Worker.RunOnceAsync(CancellationToken.None));
        Assert.Equal(SyncJobState.Succeeded, (await h.GetJobAsync(job.Id))!.State);
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'Stale'"));
    }

    [Fact]
    public async Task InvalidProviderResponseFailsWithoutChangingData()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();
        await RunAsync(h, installation.Id, "inv-a-00000001");
        h.Provider.Fault = SyntheticFault.InvalidSchema;
        var job = await RunAsync(h, installation.Id, "inv-b-00000001");
        Assert.Equal(SyncJobState.Failed, job.State);
        Assert.Equal(3L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'Accessible'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.audit_events WHERE event_type = 'sync.run.finished' AND outcome = 'Failed'"));
    }

    [Fact]
    [Trait("Scenario", "P01-T31")]
    public async Task ConflictingJobsForOneInstallationAreSerialized()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();
        var a = await h.RequestSyncAsync(installation.Id, "conflict-a-0001");
        var b = await h.RequestSyncAsync(installation.Id, "conflict-b-0001");
        Assert.NotEqual(a.Value!.JobId, b.Value!.JobId);

        var now = h.Clock.GetUtcNow();
        var claims = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => h.WithScopeAsync(sp =>
            sp.GetRequiredService<ISyncJobStore>().ClaimNextAsync($"worker-{i}", TimeSpan.FromSeconds(60), now, CancellationToken.None))));

        Assert.Single(claims, c => c is not null); // only one job of the installation runs at a time
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_jobs WHERE state = 'Running'"));
    }

    // ---- SDM-P01-R01 / F02: partial child observations never erase valid history ------------------------------

    private static (ServiceHarness Harness, ScriptedObserver Observer) Scripted(TestDatabase db)
    {
        ScriptedObserver? observer = null;
        var h = new ServiceHarness(db, configure: s =>
        {
            s.AddSingleton<IGitHubObserver>(sp => observer ??= new ScriptedObserver(ActivatorUtilities.CreateInstance<SyntheticGitHubObserver>(sp)));
        });
        var resolved = (ScriptedObserver)h.Services.GetRequiredService<IGitHubObserver>();
        return (h, resolved);
    }

    private static Task<long> CountAsync(TestDatabase db, string table) => db.ScalarAsync<long>($"SELECT count(*) FROM sdm.{table}");

    [Fact]
    [Trait("Scenario", "R01-T08")]
    public async Task PartialBranchInventoryPreservesExistingObservations()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (h, observer) = Scripted(db);
        await using var lease = h;
        var installation = await h.SeedInstallationAsync();

        Assert.Equal(SyncJobState.Succeeded, (await RunAsync(h, installation.Id, "f02-complete-01")).State);
        Assert.Equal(8L, await CountAsync(db, "repository_refs"));
        var before = await db.ScalarAsync<string>("SELECT string_agg(ref_name || '=' || commit_sha, ',' ORDER BY repository_id, ref_name) FROM sdm.repository_refs");

        // Second run: every branch list is only partially retrieved (first page of several).
        observer.Refs = ScriptedObserver.FirstOnlyPartial;
        var partial = await RunAsync(h, installation.Id, "f02-partial-01");

        Assert.Equal(SyncJobState.Partial, partial.State);
        Assert.Equal("incomplete_child_observation", partial.LastErrorCode);
        Assert.Equal(8L, await CountAsync(db, "repository_refs"));                                    // nothing removed
        Assert.Equal(before, await db.ScalarAsync<string>("SELECT string_agg(ref_name || '=' || commit_sha, ',' ORDER BY repository_id, ref_name) FROM sdm.repository_refs"));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_runs WHERE disposition = 'Partial' AND complete_inventory"));
        Assert.Equal(4L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'Stale'")); // partial data flagged
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'AccessLost'")); // access semantics intact

        // Control: a complete, authoritative branch list does remove obsolete branches and clears the stale flag.
        observer.Refs = r => r with { Items = r.Items.Take(1).ToList() };
        Assert.Equal(SyncJobState.Succeeded, (await RunAsync(h, installation.Id, "f02-authoritative")).State);
        Assert.Equal(4L, await CountAsync(db, "repository_refs"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'Stale'"));
    }

    private const string RefsSnapshotSql = "SELECT coalesce(string_agg(ref_name || '=' || commit_sha, ',' ORDER BY repository_id, ref_name), '') FROM sdm.repository_refs";

    private static ObserverResult<T> NotModified<T>(ObserverResult<T> r) => ObserverResult<T>.NotModified(r.Mode, r.ObservedAt);

    [Fact]
    [Trait("Scenario", "R01-T09")]
    [Trait("Scenario", "R02-T07")]
    public async Task UnsolicitedNotModifiedAfterCompleteHistoryPreservesButIsNotAuthoritative()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (h, observer) = Scripted(db);
        await using var lease = h;
        var installation = await h.SeedInstallationAsync();
        Assert.Equal(SyncJobState.Succeeded, (await RunAsync(h, installation.Id, "r02-304-seed-01")).State);   // complete history
        var before = await db.ScalarAsync<string>(RefsSnapshotSql);

        observer.Refs = NotModified;
        var job = await RunAsync(h, installation.Id, "r02-304-after01");

        Assert.Equal(SyncJobState.Partial, job.State);                              // never complete from a 304
        Assert.Equal("child_not_modified_unverified", job.LastErrorCode);
        Assert.Equal(before, await db.ScalarAsync<string>(RefsSnapshotSql));         // history preserved, nothing removed
        Assert.Equal(4L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'Stale'"));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_runs WHERE disposition = 'Partial' AND error_code = 'child_not_modified_unverified'"));
        // Freshness indicator: the preserved branch rows keep their earlier observation time.
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.repository_refs WHERE observed_at > (SELECT min(finished_at) FROM sdm.sync_runs)"));

        // A later complete, authoritative branch list removes obsolete branches and clears the stale flag.
        observer.Refs = r => r with { Items = r.Items.Take(1).ToList() };
        Assert.Equal(SyncJobState.Succeeded, (await RunAsync(h, installation.Id, "r02-304-author1")).State);
        Assert.Equal(4L, await CountAsync(db, "repository_refs"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'Stale'"));
    }

    [Fact]
    [Trait("Scenario", "R02-T06")]
    public async Task NotModifiedAfterPartialBranchHistoryDoesNotInferCompleteness()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (h, observer) = Scripted(db);
        await using var lease = h;
        var installation = await h.SeedInstallationAsync();
        observer.Refs = ScriptedObserver.FirstOnlyPartial;                            // history is only partial
        Assert.Equal(SyncJobState.Partial, (await RunAsync(h, installation.Id, "r02-part-seed01")).State);
        var before = await db.ScalarAsync<string>(RefsSnapshotSql);
        Assert.Equal(4L, await CountAsync(db, "repository_refs"));

        observer.Refs = NotModified;
        var job = await RunAsync(h, installation.Id, "r02-part-304-01");
        Assert.Equal(SyncJobState.Partial, job.State);
        Assert.Equal(before, await db.ScalarAsync<string>(RefsSnapshotSql));
        Assert.Equal(4L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'Stale'"));
    }

    [Theory]
    [Trait("Scenario", "R02-T06")]
    [InlineData("pipelines")]
    [InlineData("pulls")]
    public async Task KnownRepositoryWithIncompleteChildHistoryReceivingNotModifiedStaysIncomplete(string collection)
    {
        await using var db = await TestDatabase.CreateAsync();
        var (h, observer) = Scripted(db);
        await using var lease = h;
        var installation = await h.SeedInstallationAsync();
        // Repository metadata and branches are complete; the CI (or PR) collection is only partially observed.
        if (collection == "pipelines")
        {
            observer.Pipelines = ScriptedObserver.FirstOnlyPartial;
        }
        else
        {
            observer.PullRequests = ScriptedObserver.FirstOnlyPartial;
        }

        Assert.Equal(SyncJobState.Partial, (await RunAsync(h, installation.Id, "r02-child-seed1")).State);
        var pipelines = await CountAsync(db, "pipeline_observations");
        var pulls = await CountAsync(db, "pull_request_observations");

        // The known repository now answers 304 for that collection: completeness must not be inferred.
        if (collection == "pipelines")
        {
            observer.Pipelines = NotModified;
        }
        else
        {
            observer.PullRequests = NotModified;
        }

        var job = await RunAsync(h, installation.Id, "r02-child-304-1");
        Assert.Equal(SyncJobState.Partial, job.State);
        Assert.Equal("child_not_modified_unverified", job.LastErrorCode);
        Assert.Equal(pipelines, await CountAsync(db, "pipeline_observations"));
        Assert.Equal(pulls, await CountAsync(db, "pull_request_observations"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_runs WHERE disposition = 'Complete'"));
        Assert.Equal(4L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'Stale'"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'AccessLost'"));
    }

    [Fact]
    [Trait("Scenario", "R01-T09")]
    public async Task NotModifiedOnFirstObservationFabricatesNothing()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (h, observer) = Scripted(db);
        await using var lease = h;
        var installation = await h.SeedInstallationAsync();

        observer.Refs = NotModified;
        var job = await RunAsync(h, installation.Id, "r02-304-first01");

        Assert.Equal(SyncJobState.Partial, job.State);
        Assert.Equal("child_not_modified_unverified", job.LastErrorCode);
        Assert.Equal(0L, await CountAsync(db, "repository_refs"));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_runs WHERE disposition = 'Partial'"));
    }

    [Fact]
    [Trait("Scenario", "R02-T07")]
    public async Task FailedChildResponsePreservesObservationsAndAccessSemantics()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (h, observer) = Scripted(db);
        await using var lease = h;
        var installation = await h.SeedInstallationAsync();
        await RunAsync(h, installation.Id, "r02-fail-seed01");
        var before = await db.ScalarAsync<string>(RefsSnapshotSql);

        observer.Refs = r => ObserverResult<ObservedRef>.Fail(ObserverError.ProviderUnavailable, r.Mode, r.ObservedAt);
        var job = await RunAsync(h, installation.Id, "r02-fail-run-01");

        Assert.Equal(SyncJobState.Retrying, job.State);
        Assert.Equal(before, await db.ScalarAsync<string>(RefsSnapshotSql));
        Assert.Equal(8L, await CountAsync(db, "pull_request_observations"));
        Assert.Equal(12L, await CountAsync(db, "pipeline_observations"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.installation_repositories WHERE access_state = 'AccessLost'"));
    }

    [Theory]
    [Trait("Scenario", "R01-T10")]
    [InlineData("pulls")]
    [InlineData("pipelines")]
    public async Task PartialPullRequestOrCiObservationIsNotReportedComplete(string collection)
    {
        await using var db = await TestDatabase.CreateAsync();
        var (h, observer) = Scripted(db);
        await using var lease = h;
        var installation = await h.SeedInstallationAsync();
        await RunAsync(h, installation.Id, "f02-child-seed1");
        Assert.Equal(8L, await CountAsync(db, "pull_request_observations"));
        Assert.Equal(12L, await CountAsync(db, "pipeline_observations"));

        if (collection == "pulls")
        {
            observer.PullRequests = ScriptedObserver.FirstOnlyPartial;
        }
        else
        {
            observer.Pipelines = ScriptedObserver.FirstOnlyPartial;
        }

        var job = await RunAsync(h, installation.Id, "f02-child-part1");
        Assert.Equal(SyncJobState.Partial, job.State);
        Assert.Equal("incomplete_child_observation", job.LastErrorCode);
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_runs WHERE disposition = 'Complete' AND started_at > (SELECT min(started_at) FROM sdm.sync_runs)"));
        Assert.Equal(8L, await CountAsync(db, "pull_request_observations"));   // earlier observations intact
        Assert.Equal(12L, await CountAsync(db, "pipeline_observations"));
        Assert.Equal(4L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.pipeline_observations WHERE status = 'Completed' AND conclusion = 'Failure'"));
    }
}
