using System.Reflection;
using Shiva.DevOps.Application;

namespace Shiva.DevOps.Worker;

/// <summary>Records every 30 s that the worker is alive, so the System page can show it. Failures are logged and retried.</summary>
public sealed class WorkerHeartbeat(IServiceScopeFactory scopes, TimeProvider time, ILogger<WorkerHeartbeat> log) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    private static readonly string Version =
        typeof(WorkerHeartbeat).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.1.0";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, time);
        do
        {
            await BeatAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task BeatAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ISystemStatusStore>().RecordWorkerHeartbeatAsync(Version, time.GetUtcNow(), ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log.LogWarning("Worker heartbeat could not be stored: {Reason}", e.GetType().Name);
        }
    }
}
