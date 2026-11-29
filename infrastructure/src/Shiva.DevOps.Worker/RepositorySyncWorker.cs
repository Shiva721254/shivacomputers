using System.Security.Cryptography;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;

namespace Shiva.DevOps.Worker;

public sealed class SyncWorkerOptions
{
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMinutes(5);
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromSeconds(60);
    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromSeconds(15);
    public string WorkerId { get; set; } = Truncate($"{Environment.MachineName}:{Guid.NewGuid():N}", 100);

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}

/// <summary>
/// Trusted, single-concurrency synchronization worker. Claims one leased job at a time, renews the lease every
/// heartbeat, observes the provider without holding a transaction, then applies one fenced, atomic plan.
/// A worker that lost its lease (pause, crash, network) cannot write: the store rejects its fencing version.
/// </summary>
public sealed partial class RepositorySyncWorker(IServiceScopeFactory scopes, SyncWakeup wakeup, SyncWorkerOptions options, TimeProvider time, ILogger<RepositorySyncWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        LogStarted(logger, options.WorkerId);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                while (await RunOnceAsync(stoppingToken))
                {
                    // drain due jobs one at a time
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailure(logger, ex.GetType().Name); // sanitized category only
            }

            try
            {
                await wakeup.WaitAsync(options.PollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    /// <summary>Processes at most one job. Returns true when a job was claimed.</summary>
    public async Task<bool> RunOnceAsync(CancellationToken ct)
    {
        LeaseToken? lease;
        await using (var scope = scopes.CreateAsyncScope())
        {
            lease = await scope.ServiceProvider.GetRequiredService<ISyncJobStore>().ClaimNextAsync(options.WorkerId, options.LeaseDuration, time.GetUtcNow(), ct);
        }

        if (lease is null)
        {
            return false;
        }

        // The heartbeat renews the lease; if renewal fails the lease is lost and provider work is cancelled at once.
        using var leaseLost = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var heartbeatCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var heartbeat = HeartbeatAsync(lease, leaseLost, heartbeatCts.Token);
        SyncPlan? plan = null;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var sync = scope.ServiceProvider.GetRequiredService<RepositorySyncService>();
            plan = await sync.ObserveAsync(lease, RandomNumberGenerator.GetInt32(0, 1000) / 1000d, leaseLost.Token);
        }
        catch (OperationCanceledException) when (leaseLost.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            plan = null; // lease lost during observation: stop provider processing, never write
        }
        finally
        {
            await heartbeatCts.CancelAsync();
            await heartbeat;
        }

        if (plan is null || leaseLost.IsCancellationRequested)
        {
            await AuditLeaseLostAsync(lease, ct);
            return true;
        }

        await ApplyAsync(lease, plan, ct);
        return true;
    }

    private async Task AuditLeaseLostAsync(LeaseToken lease, CancellationToken ct)
    {
        LogStale(logger, lease.JobId, lease.FencingVersion);
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IAuditStore>().AppendAsync(AuditEvent.Record("system:sync-worker", "sync.lease.lost", AuditOutcome.Denied,
            lease.JobId.ToString("N")[..16], time.GetUtcNow(), detail: $"fencing {lease.FencingVersion}; provider processing cancelled; nothing written", operationId: lease.JobId), ct);
    }

    /// <summary>Applies a plan; a rejected (stale) write is audited and discarded.</summary>
    public async Task<bool> ApplyAsync(LeaseToken lease, SyncPlan plan, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var applied = await scope.ServiceProvider.GetRequiredService<ISyncJobStore>().ApplyAsync(lease, plan, time.GetUtcNow(), ct);
        if (!applied)
        {
            LogStale(logger, lease.JobId, lease.FencingVersion);
            await scope.ServiceProvider.GetRequiredService<IAuditStore>().AppendAsync(AuditEvent.Record("system:sync-worker", "sync.stale_write_rejected", AuditOutcome.Denied,
                lease.JobId.ToString("N")[..16], time.GetUtcNow(), detail: $"fencing {lease.FencingVersion} no longer current", operationId: lease.JobId), ct);
        }

        return applied;
    }

    /// <summary>Renews the lease every heartbeat. When renewal fails, signals <paramref name="leaseLost"/> and stops.</summary>
    public async Task HeartbeatAsync(LeaseToken lease, CancellationTokenSource leaseLost, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(options.HeartbeatInterval, time, ct);
                await using var scope = scopes.CreateAsyncScope();
                if (!await scope.ServiceProvider.GetRequiredService<ISyncJobStore>().RenewLeaseAsync(lease, options.LeaseDuration, time.GetUtcNow(), ct))
                {
                    await leaseLost.CancelAsync();
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // normal stop
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Sync worker {WorkerId} started")]
    private static partial void LogStarted(ILogger logger, string workerId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Sync iteration failed: {Category}")]
    private static partial void LogFailure(ILogger logger, string category);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Lease lost for job {JobId} (fencing {Fencing}); result discarded")]
    private static partial void LogStale(ILogger logger, Guid jobId, long fencing);
}
