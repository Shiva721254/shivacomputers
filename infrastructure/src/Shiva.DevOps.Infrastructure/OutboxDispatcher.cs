using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure;

/// <summary>In-process wake-up signal so a new job is picked up without waiting for the next poll.</summary>
public sealed class SyncWakeup
{
    private readonly SemaphoreSlim signal = new(0, 1);

    public void Signal()
    {
        if (signal.CurrentCount == 0)
        {
            signal.Release();
        }
    }

    public Task WaitAsync(TimeSpan timeout, CancellationToken ct) => signal.WaitAsync(timeout, ct);
}

/// <summary>
/// Dispatches transactional outbox messages. "sync.requested" wakes the sync worker; the job itself is already durable,
/// so a lost message only delays processing until the next poll.
/// </summary>
public sealed partial class OutboxDispatcher(IServiceScopeFactory scopes, SyncWakeup wakeup, TimeProvider time, ILogger<OutboxDispatcher> logger) : BackgroundService
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await DispatchOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogDispatchFailed(logger, ex.GetType().Name);
            }

            await Task.Delay(PollInterval, time, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    public async Task<int> DispatchOnceAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SdmDbContext>();
        var now = time.GetUtcNow();
        var batch = await db.OutboxMessages.Where(m => m.State == OutboxState.Pending && m.RetryAt <= now).OrderBy(m => m.Id).Take(20).ToListAsync(ct);
        foreach (var message in batch)
        {
            if (message.EventType == "sync.requested")
            {
                wakeup.Signal();
                message.MarkDispatched();
            }
            else
            {
                message.MarkRetry(now.AddMinutes(1)); // unknown event types are never executed
            }
        }

        await db.SaveChangesAsync(ct);
        return batch.Count;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox dispatch failed: {Category}")]
    private static partial void LogDispatchFailed(ILogger logger, string category);
}
