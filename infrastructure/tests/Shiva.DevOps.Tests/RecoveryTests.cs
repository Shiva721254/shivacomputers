using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;
using Shiva.DevOps.Worker;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Shiva.DevOps.Tests;

/// <summary>Durable recovery, lease fencing and isolated backup/restore against real PostgreSQL.</summary>
[Collection("database")]
public sealed class RecoveryTests
{
    private static Task<LeaseToken?> ClaimAsync(ServiceHarness h, string worker) =>
        h.WithScopeAsync(sp => sp.GetRequiredService<ISyncJobStore>().ClaimNextAsync(worker, TimeSpan.FromSeconds(60), h.Clock.GetUtcNow(), CancellationToken.None));

    private static Task<SyncPlan> ObserveAsync(ServiceHarness h, LeaseToken lease) =>
        h.WithScopeAsync(sp => sp.GetRequiredService<RepositorySyncService>().ObserveAsync(lease, 0.5, CancellationToken.None));

    [Fact]
    [Trait("Scenario", "P01-T29")]
    public async Task JobSurvivesProcessRestartAndCrashedLeaseIsRecovered()
    {
        await using var db = await TestDatabase.CreateAsync();
        var clock = new TestClock();
        Guid jobId;
        await using (var first = new ServiceHarness(db, clock))
        {
            var installation = await first.SeedInstallationAsync();
            jobId = (await first.RequestSyncAsync(installation.Id, "restart-000001")).Value!.JobId;

            // Worker claims the job and then "crashes" before applying anything.
            var lease = await ClaimAsync(first, "worker-crashed");
            Assert.NotNull(lease);
        } // process gone; only the database remains

        clock.Advance(TimeSpan.FromSeconds(61)); // lease expired
        await using var second = new ServiceHarness(db, clock);
        Assert.True(await second.Worker.RunOnceAsync(CancellationToken.None));

        var job = (await second.GetJobAsync(jobId))!;
        Assert.Equal(SyncJobState.Succeeded, job.State);
        Assert.Equal(2, job.Attempts);
        Assert.Equal(2, job.FencingVersion);
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_runs")); // applied exactly once
        Assert.Equal(2L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.audit_events WHERE event_type = 'sync.lease.acquired'"));
    }

    [Fact]
    [Trait("Scenario", "P01-T29")]
    public async Task QueuedJobIsProcessedAfterRestart()
    {
        await using var db = await TestDatabase.CreateAsync();
        Guid jobId;
        await using (var first = new ServiceHarness(db))
        {
            var installation = await first.SeedInstallationAsync();
            jobId = (await first.RequestSyncAsync(installation.Id, "queued-0000001")).Value!.JobId;
        }

        await using var second = new ServiceHarness(db);
        Assert.True(await second.Worker.RunOnceAsync(CancellationToken.None));
        Assert.Equal(SyncJobState.Succeeded, (await second.GetJobAsync(jobId))!.State);
    }

    [Fact]
    [Trait("Scenario", "P01-T30")]
    public async Task ExpiredWorkerCannotOverwriteTheNewLeaseHolder()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();
        var jobId = (await h.RequestSyncAsync(installation.Id, "fence-00000001")).Value!.JobId;

        var stale = (await ClaimAsync(h, "worker-a"))!;
        var stalePlan = await ObserveAsync(h, stale);

        h.Clock.Advance(TimeSpan.FromSeconds(61));
        var current = (await ClaimAsync(h, "worker-b"))!;
        Assert.Equal(stale.FencingVersion + 1, current.FencingVersion);

        // Worker A wakes up and tries to renew and to write: both are rejected.
        Assert.False(await h.WithScopeAsync(sp => sp.GetRequiredService<ISyncJobStore>().RenewLeaseAsync(stale, TimeSpan.FromSeconds(60), h.Clock.GetUtcNow(), CancellationToken.None)));
        Assert.False(await h.Worker.ApplyAsync(stale, stalePlan, CancellationToken.None));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_runs"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.repositories"));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.audit_events WHERE event_type = 'sync.stale_write_rejected'"));

        // Worker B completes normally.
        Assert.True(await h.Worker.ApplyAsync(current, await ObserveAsync(h, current), CancellationToken.None));
        Assert.Equal(SyncJobState.Succeeded, (await h.GetJobAsync(jobId))!.State);
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_runs"));
    }

    [Fact]
    [Trait("Scenario", "P01-T30")]
    public async Task ExpiredLeaseIsRejectedEvenBeforeAnotherWorkerClaims()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();
        await h.RequestSyncAsync(installation.Id, "fence-00000002");
        var lease = (await ClaimAsync(h, "worker-slow"))!;
        var plan = await ObserveAsync(h, lease);
        h.Clock.Advance(TimeSpan.FromSeconds(61));
        Assert.False(await h.Worker.ApplyAsync(lease, plan, CancellationToken.None));
    }

    [Fact]
    [Trait("Scenario", "P01-T29")]
    public async Task HeartbeatRenewsALiveLease()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();
        await h.RequestSyncAsync(installation.Id, "heartbeat-0001");
        var lease = (await ClaimAsync(h, "worker-live"))!;
        for (var i = 0; i < 6; i++)
        {
            h.Clock.Advance(TimeSpan.FromSeconds(15));
            Assert.True(await h.WithScopeAsync(sp => sp.GetRequiredService<ISyncJobStore>().RenewLeaseAsync(lease, TimeSpan.FromSeconds(60), h.Clock.GetUtcNow(), CancellationToken.None)));
        }

        Assert.Null(await ClaimAsync(h, "worker-other")); // 90 s later the lease is still held
        Assert.True(await h.Worker.ApplyAsync(lease, await ObserveAsync(h, lease), CancellationToken.None));
    }

    [Fact]
    [Trait("Scenario", "P01-T38")]
    public async Task IsolatedBackupAndRestoreRecoversDataJobsAndAudit()
    {
        await using var source = await TestDatabase.CreateAsync();
        await using (var h = new ServiceHarness(source))
        {
            var installation = await h.SeedInstallationAsync();
            await h.RequestSyncAsync(installation.Id, "backup-a-00001");
            Assert.True(await h.Worker.RunOnceAsync(CancellationToken.None));
            h.Provider.Fault = Infrastructure.SyntheticFault.RateLimited;
            await h.RequestSyncAsync(installation.Id, "backup-b-00001");
            Assert.True(await h.Worker.RunOnceAsync(CancellationToken.None)); // leaves a Retrying job in durable state
        }

        var counts = await Counts(source.AppConnection);
        var dump = Path.Combine(Path.GetTempPath(), $"sdm-backup-{Guid.NewGuid():N}.dump");
        try
        {
            // Read-only backup role produces the dump.
            await Run("pg_dump", $"-h {TestEnvironment.Host} -p {TestEnvironment.Port} -U sdm_backup -d {source.Name} -n sdm -Fc -f {dump}", TestEnvironment.BackupPassword);
            Assert.True(new FileInfo(dump).Length > 0);

            await using var target = await TestDatabase.CreateEmptyForRestoreAsync();
            await using (var admin = new NpgsqlConnection(TestEnvironment.Connection(target.Name, TestEnvironment.Superuser, TestEnvironment.SuperuserPassword)))
            {
                await admin.OpenAsync();
                await using var drop = new NpgsqlCommand("DROP SCHEMA sdm", admin);
                await drop.ExecuteNonQueryAsync();
            }

            await Run("pg_restore", $"-h {TestEnvironment.Host} -p {TestEnvironment.Port} -U sdm_migrator -d {target.Name} --no-owner --no-privileges --exit-on-error {dump}", TestEnvironment.MigratorPassword);
            await target.ExecAsync("GRANT USAGE ON SCHEMA sdm TO sdm_app; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA sdm TO sdm_app; GRANT USAGE, SELECT ON ALL SEQUENCES IN SCHEMA sdm TO sdm_app; REVOKE UPDATE, DELETE, TRUNCATE ON sdm.audit_events FROM sdm_app;", target.MigratorConnection);

            Assert.Equal(counts, await Counts(target.AppConnection));
            Assert.Equal(1L, await target.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_jobs WHERE state = 'Retrying'"));

            // Restored audit history is still append-only, and the restored job is not silently re-run as already done.
            await Assert.ThrowsAsync<PostgresException>(() => target.ExecAsync("DELETE FROM sdm.audit_events", target.MigratorConnection));
            await using var restored = new ServiceHarness(target);
            restored.Clock.Advance(TimeSpan.FromMinutes(20));
            Assert.True(await restored.Worker.RunOnceAsync(CancellationToken.None));
            Assert.Equal(1L, await target.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_jobs WHERE state = 'Succeeded' AND idempotency_key = 'backup-b-00001'"));
        }
        finally
        {
            File.Delete(dump);
        }
    }

    private static async Task<string> Counts(string connection)
    {
        await using var conn = new NpgsqlConnection(connection);
        await conn.OpenAsync();
        var parts = new List<string>();
        foreach (var table in new[] { "projects", "repositories", "installation_repositories", "repository_refs", "pull_request_observations", "pipeline_observations", "sync_jobs", "sync_runs", "sync_inventory_entries", "audit_events", "outbox_messages", "github_installations" })
        {
            await using var cmd = new NpgsqlCommand($"SELECT count(*) FROM sdm.{table}", conn);
            parts.Add($"{table}={await cmd.ExecuteScalarAsync()}");
        }

        await using var jobs = new NpgsqlCommand("SELECT string_agg(idempotency_key || ':' || state || ':' || attempts || ':' || fencing_version, ',' ORDER BY idempotency_key) FROM sdm.sync_jobs", conn);
        parts.Add("jobs=" + await jobs.ExecuteScalarAsync());
        return string.Join(";", parts);
    }

    private static async Task Run(string tool, string arguments, string password)
    {
        var bin = Environment.GetEnvironmentVariable("SDM_PG_BIN");
        var info = new ProcessStartInfo(string.IsNullOrEmpty(bin) ? tool : Path.Combine(bin, tool), arguments)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        info.Environment["PGPASSWORD"] = password;
        using var process = Process.Start(info)!;
        var error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, $"{tool} exited {process.ExitCode}: {error}");
    }

    // ---- SDM-P01-R01 / F04: attempt budget also bounds crash recovery ----------------------------------------

    [Fact]
    [Trait("Scenario", "R01-T15")]
    public async Task RepeatedExpiredLeasesCannotExceedMaximumAttempts()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();
        var jobId = (await h.RequestSyncAsync(installation.Id, "exhaust-000001")).Value!.JobId;

        // Three workers in a row claim the job and crash before applying (lease expires each time).
        for (var attempt = 1; attempt <= SyncJob.MaxAttempts; attempt++)
        {
            var lease = await ClaimAsync(h, $"crashing-worker-{attempt}");
            Assert.NotNull(lease);
            Assert.Equal(attempt, lease.Attempt);
            h.Clock.Advance(TimeSpan.FromSeconds(61));
        }

        // A fourth claim must not lease the job again.
        Assert.Null(await ClaimAsync(h, "crashing-worker-4"));
        var job = (await h.GetJobAsync(jobId))!;
        Assert.Equal(SyncJob.MaxAttempts, job.Attempts);
        Assert.Equal(SyncJobState.Failed, job.State);
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_jobs WHERE attempts > 3"));
        Assert.Equal(3L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.audit_events WHERE event_type = 'sync.lease.acquired'"));

        // Stays terminal on later polls.
        h.Clock.Advance(TimeSpan.FromHours(1));
        Assert.False(await h.Worker.RunOnceAsync(CancellationToken.None));
        Assert.Equal(SyncJob.MaxAttempts, (await h.GetJobAsync(jobId))!.Attempts);
    }

    [Fact]
    [Trait("Scenario", "R01-T16")]
    public async Task ExhaustedJobEntersAuditableTerminalStateAndDoesNotBlockOthers()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var h = new ServiceHarness(db);
        var installation = await h.SeedInstallationAsync();
        var exhaustedId = (await h.RequestSyncAsync(installation.Id, "exhaust-000002")).Value!.JobId;
        LeaseToken? last = null;
        for (var attempt = 1; attempt <= SyncJob.MaxAttempts; attempt++)
        {
            last = await ClaimAsync(h, $"crashing-worker-{attempt}");
            h.Clock.Advance(TimeSpan.FromSeconds(61));
        }

        // While the exhausted job still holds an expired Running lease, a new job for the same installation is queued.
        var nextId = (await h.RequestSyncAsync(installation.Id, "after-exhaust1")).Value!.JobId;
        Assert.True(await h.Worker.RunOnceAsync(CancellationToken.None));   // the eligible job is processed

        var exhausted = (await h.GetJobAsync(exhaustedId))!;
        Assert.Equal(SyncJobState.Failed, exhausted.State);
        Assert.Equal(SyncJob.AttemptsExhaustedCode, exhausted.LastErrorCode);
        Assert.Null(exhausted.LeaseOwner);                 // lease released
        Assert.Null(exhausted.LeaseUntil);
        Assert.Equal(last!.FencingVersion, exhausted.FencingVersion); // fencing kept
        Assert.Equal(1L, await db.ScalarAsync<long>(
            $"SELECT count(*) FROM sdm.audit_events WHERE event_type = 'sync.job.exhausted' AND outcome = 'Failed' AND operation_id = '{exhaustedId}'"));
        Assert.Equal(SyncJobState.Succeeded, (await h.GetJobAsync(nextId))!.State);

        // The last crashed worker cannot persist anything for the exhausted job.
        var stalePlan = await ObserveAsync(h, last);
        Assert.False(await h.Worker.ApplyAsync(last, stalePlan, CancellationToken.None));
        Assert.Equal(SyncJobState.Failed, (await h.GetJobAsync(exhaustedId))!.State);
    }

    [Fact]
    [Trait("Scenario", "R01-T17")]
    public async Task LeaseLossCancelsProviderProcessingAndPreventsWrites()
    {
        await using var db = await TestDatabase.CreateAsync();
        var observer = (ScriptedObserver?)null;
        var cancelledInProvider = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var h = new ServiceHarness(db, configure: s =>
        {
            s.RemoveAll<SyncWorkerOptions>();
            s.AddSingleton(new SyncWorkerOptions { WorkerId = "worker-slow", LeaseDuration = TimeSpan.FromSeconds(60), HeartbeatInterval = TimeSpan.FromMilliseconds(200) });
            s.AddSingleton<IGitHubObserver>(sp => observer ??= new ScriptedObserver(ActivatorUtilities.CreateInstance<SyntheticGitHubObserver>(sp)));
        });
        var installation = await h.SeedInstallationAsync();
        var jobId = (await h.RequestSyncAsync(installation.Id, "leaselost-0001")).Value!.JobId;
        var scripted = (ScriptedObserver)h.Services.GetRequiredService<IGitHubObserver>();
        LeaseToken? thief = null;
        scripted.BeforeRefs = async ct =>
        {
            if (thief is not null)
            {
                return;
            }

            // While worker-slow is inside a provider call, its lease expires and another worker takes the job.
            h.Clock.Advance(TimeSpan.FromSeconds(61));
            thief = await ClaimAsync(h, "worker-thief");
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30), ct);   // a slow provider call
            }
            catch (OperationCanceledException)
            {
                cancelledInProvider.TrySetResult(true);
                throw;
            }
        };

        var started = System.Diagnostics.Stopwatch.StartNew();
        Assert.True(await h.Worker.RunOnceAsync(CancellationToken.None));
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(15), $"provider work was not cancelled promptly ({started.Elapsed})");
        Assert.True(await cancelledInProvider.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.NotNull(thief);

        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.sync_runs"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.repositories"));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.audit_events WHERE event_type = 'sync.lease.lost'"));
        var job = (await h.GetJobAsync(jobId))!;
        Assert.Equal(SyncJobState.Running, job.State);          // still owned by the new lease holder
        Assert.Equal("worker-thief", job.LeaseOwner);
        Assert.Equal(thief!.FencingVersion, job.FencingVersion);
    }
}
