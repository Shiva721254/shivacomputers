using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shiva.DevOps.Infrastructure;

namespace Shiva.DevOps.Worker;

/// <summary>SDM-P04-F04: drains due deliveries every 30 seconds. Deliveries wait while GitHub writes are off or a stop is active.</summary>
public sealed partial class DeliveryWorker(IServiceScopeFactory scopes, ILogger<DeliveryWorker> logger) : BackgroundService
{
    private readonly string workerId = Truncate($"delivery:{Environment.MachineName}:{Guid.NewGuid():N}", 48);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<DeliveryService>();
                for (var i = 0; i < 20 && await service.RunOnceAsync(workerId, stoppingToken); i++)
                {
                    // one at a time; bounded per tick
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailure(logger, ex.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Delivery worker failure: {Category}")]
    private static partial void LogFailure(ILogger logger, string category);

    /// <summary>Worker ids are at most 48 characters; short machine names must not crash the constructor.</summary>
    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
