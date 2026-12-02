using Shiva.DevOps.Application;

namespace Shiva.DevOps.Worker;

public sealed class ExecutionRunnerOptions
{
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(10);
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromSeconds(60);
    public TimeSpan HeartbeatInterval { get; set; } = TimeSpan.FromSeconds(15);
    public string WorkerId { get; set; } = Truncate($"runner:{Environment.MachineName}:{Guid.NewGuid():N}", 100);

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}

/// <summary>
/// SDM-P03-F02 runner. Takes one admitted execution at a time, keeps its lease alive with a heartbeat that also
/// re-checks stop, epochs and the grant, and cancels the agent the moment the heartbeat fails. Only the current
/// fence holder can record an outcome; a late result from a stale runner is discarded.
/// </summary>
public sealed partial class ExecutionRunner(IServiceScopeFactory scopes, IExecutionAgent agent, ExecutionRunnerOptions options, TimeProvider time,
    ILogger<ExecutionRunner> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                while (await RunOnceAsync(stoppingToken))
                {
                    // drain claimable executions one at a time
                }

                await Task.Delay(options.PollInterval, time, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                LogFailure(logger, ex.GetType().Name);   // sanitized category only
                await Task.Delay(options.PollInterval, time, stoppingToken);
            }
        }
    }

    /// <summary>Handles at most one execution. Returns true when one was claimed or cancelled before start.</summary>
    public async Task<bool> RunOnceAsync(CancellationToken ct)
    {
        ExecutionLease? lease;
        await using (var scope = scopes.CreateAsyncScope())
        {
            lease = await scope.ServiceProvider.GetRequiredService<IExecutionRunStore>().ClaimNextAsync(options.WorkerId, options.LeaseDuration, ct);
        }

        if (lease is null)
        {
            return false;
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var heartbeatCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var heartbeat = HeartbeatAsync(lease, stop, heartbeatCts.Token);
        AgentResult? result = null;
        try
        {
            result = await agent.RunAsync(lease, stop.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            LogStopped(logger, lease.ExecutionId, lease.Fence);   // stop, revocation or lost lease: nothing is recorded
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            result = new AgentResult(false, "Agent error: " + ex.GetType().Name);
        }
        finally
        {
            await heartbeatCts.CancelAsync();
            await heartbeat;
        }

        if (result is not null && !stop.IsCancellationRequested)
        {
            await using var scope = scopes.CreateAsyncScope();
            if (!await scope.ServiceProvider.GetRequiredService<IExecutionRunStore>().CompleteAsync(lease, result, ct))
            {
                LogStale(logger, lease.ExecutionId, lease.Fence);
            }
        }

        return true;
    }

    private async Task HeartbeatAsync(ExecutionLease lease, CancellationTokenSource stop, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(options.HeartbeatInterval, time, ct);
                await using var scope = scopes.CreateAsyncScope();
                if (!await scope.ServiceProvider.GetRequiredService<IExecutionRunStore>().RenewAsync(lease, options.LeaseDuration, ct))
                {
                    await stop.CancelAsync();
                    return;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // normal end of the execution
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Execution runner failure: {Category}")]
    private static partial void LogFailure(ILogger logger, string category);

    [LoggerMessage(Level = LogLevel.Information, Message = "Execution {ExecutionId} stopped (fence {Fence}); nothing recorded")]
    private static partial void LogStopped(ILogger logger, Guid executionId, long fence);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Execution {ExecutionId} outcome refused (fence {Fence} stale)")]
    private static partial void LogStale(ILogger logger, Guid executionId, long fence);
}
