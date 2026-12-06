using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Application;
using Shiva.DevOps.Infrastructure;
using Shiva.DevOps.Worker;

namespace Shiva.DevOps.Tests;

/// <summary>System page: worker heartbeat, backlog, backups and disk, and the states derived from them.</summary>
public sealed class SystemStatusRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(null, "NotSeen")]
    [InlineData(60, "Running")]
    [InlineData(120, "Running")]
    [InlineData(121, "Stale")]
    public void WorkerStateFollowsTheLastHeartbeat(int? secondsAgo, string expected) =>
        Assert.Equal(expected, SystemStatusRules.WorkerState(secondsAgo is { } s ? Now.AddSeconds(-s) : null, Now));

    [Fact]
    public void BackupStateFollowsTheNewestFile()
    {
        Assert.Equal("NotConfigured", SystemStatusRules.Backup(null, Now).State);
        Assert.Equal("None", SystemStatusRules.Backup(new BackupFiles(0, null, null), Now).State);
        Assert.Equal("Recent", SystemStatusRules.Backup(new BackupFiles(3, Now.AddHours(-25), 1000), Now).State);
        Assert.Equal("Old", SystemStatusRules.Backup(new BackupFiles(3, Now.AddHours(-27), 1000), Now).State);
    }

    [Fact]
    public void DiskIsLowBelowTenPercent()
    {
        Assert.Null(SystemStatusRules.Disk(null));
        Assert.Equal("Low", SystemStatusRules.Disk(new DiskSpace(9, 100))!.State);
        var ok = SystemStatusRules.Disk(new DiskSpace(10, 100))!;
        Assert.Equal(("Ok", 10), (ok.State, ok.FreePercent));
    }

    [Fact]
    public void OverallStatusNeedsEverySignal()
    {
        var recent = new BackupStatusDto("Recent", Now, 1, 1);
        var disk = new DiskStatusDto(50, 100, 50, "Ok");
        Assert.Equal("Healthy", SystemStatusRules.Overall(true, "Running", recent, disk, 0));
        Assert.Equal("Healthy", SystemStatusRules.Overall(true, "Running", new BackupStatusDto("NotConfigured", null, null, 0), null, 0));
        Assert.Equal("Degraded", SystemStatusRules.Overall(true, "Stale", recent, disk, 0));
        Assert.Equal("Degraded", SystemStatusRules.Overall(true, "Running", new BackupStatusDto("Old", Now, 1, 1), disk, 0));
        Assert.Equal("Degraded", SystemStatusRules.Overall(true, "Running", recent, disk with { State = "Low" }, 0));
        Assert.Equal("Degraded", SystemStatusRules.Overall(true, "Running", recent, disk, 1));
        Assert.Equal("Unavailable", SystemStatusRules.Overall(false, "Running", recent, disk, 0));
    }

    [Fact]
    public void HostInspectorReadsOnlyBackupDumps()
    {
        var dir = Directory.CreateTempSubdirectory("sdm-health-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "sdm-20261206T030000Z.dump"), "x");
            File.WriteAllText(Path.Combine(dir, "sdm-20261207T030000Z.dump"), "xyz");
            File.SetLastWriteTimeUtc(Path.Combine(dir, "sdm-20261206T030000Z.dump"), new DateTime(2026, 12, 6, 3, 0, 0, DateTimeKind.Utc));
            File.SetLastWriteTimeUtc(Path.Combine(dir, "sdm-20261207T030000Z.dump"), new DateTime(2026, 12, 7, 3, 0, 0, DateTimeKind.Utc));
            File.WriteAllText(Path.Combine(dir, "notes.txt"), "ignored");
            var inspector = new HostInspector(new HostInspectorOptions { BackupDirectory = dir });
            var files = inspector.ReadBackups()!;
            Assert.Equal((2, 3L), (files.Count, files.LatestBytes!.Value));
            Assert.Equal(new DateTimeOffset(2026, 12, 7, 3, 0, 0, TimeSpan.Zero), files.LatestAt);
            Assert.True(inspector.ReadDisk()!.TotalBytes > 0);
            Assert.Null(new HostInspector(new HostInspectorOptions()).ReadBackups());
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}

[Collection("database")]
public sealed class SystemStatusTests
{
    [Fact]
    public async Task WorkerHeartbeatIsStoredAndUpdated()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var worker = new ServiceHarness(db);
        Assert.Null((await worker.WithScopeAsync(sp => sp.GetRequiredService<ISystemStatusStore>().ReadActivityAsync(CancellationToken.None))).WorkerSeenAt);

        var heartbeat = worker.Services.GetRequiredService<WorkerHeartbeat>();
        await heartbeat.BeatAsync(CancellationToken.None);
        var first = await worker.WithScopeAsync(sp => sp.GetRequiredService<ISystemStatusStore>().ReadActivityAsync(CancellationToken.None));
        worker.Clock.Advance(TimeSpan.FromSeconds(30));
        await heartbeat.BeatAsync(CancellationToken.None);
        var second = await worker.WithScopeAsync(sp => sp.GetRequiredService<ISystemStatusStore>().ReadActivityAsync(CancellationToken.None));

        Assert.NotNull(first.WorkerSeenAt);
        Assert.Equal(TimeSpan.FromSeconds(30), second.WorkerSeenAt!.Value - first.WorkerSeenAt!.Value);
        Assert.False(string.IsNullOrEmpty(second.WorkerVersion));
    }

    [Fact]
    public async Task EveryWorkerServiceStartsEvenWithAShortMachineName()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var worker = new ServiceHarness(db);
        var hosted = worker.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().ToList(); // DeliveryWorker used to throw here
        Assert.Contains(hosted, h => h is WorkerHeartbeat);
        Assert.Contains(hosted, h => h is DeliveryWorker);
    }

    [Fact]
    public async Task StatusPageReportsEverySignalWithoutSecrets()
    {
        var dir = Directory.CreateTempSubdirectory("sdm-health-api-").FullName;
        File.WriteAllText(Path.Combine(dir, "sdm-20261207T030000Z.dump"), "dump");
        try
        {
            await using var db = await TestDatabase.CreateAsync();
            var clock = new TestClock();
            using var api = new ApiFactory(db, clock, new Dictionary<string, string> { ["Health:BackupDirectory"] = dir });
            var owner = await api.ProvisionAsync(Roles.Owner, enrolMfa: true);

            var before = await owner.Client.JsonAsync("/api/v1/system/status");
            Assert.Equal(("Degraded", "NotSeen", "Available"), (before.GetProperty("status").GetString(), before.GetProperty("worker").GetString(), before.GetProperty("database").GetString()));
            Assert.Equal(1, before.GetProperty("backup").GetProperty("count").GetInt32());
            Assert.True(before.GetProperty("disk").GetProperty("totalBytes").GetInt64() > 0);

            await using (var worker = new ServiceHarness(db, clock))
            {
                await worker.Services.GetRequiredService<WorkerHeartbeat>().BeatAsync(CancellationToken.None);
            }

            var after = await owner.Client.JsonAsync("/api/v1/system/status");
            Assert.Equal("Running", after.GetProperty("worker").GetString());
            var text = after.GetRawText();
            Assert.DoesNotContain(dir, text, StringComparison.Ordinal);
            Assert.DoesNotContain("Password", text, StringComparison.OrdinalIgnoreCase);

            var anonymous = await api.NewClient().GetAsync("/api/v1/system/status");
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
