using Shiva.DevOps.Infrastructure;

namespace Shiva.DevOps.Worker;

/// <summary>Worker composition root: synchronization worker and outbox dispatcher. No HTTP endpoints.</summary>
public static class Program
{
    public static async Task Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);
        Configure(builder.Services, builder.Configuration);
        builder.Services.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromSeconds(20)); // graceful stop
        await builder.Build().RunAsync();
    }

    public static void Configure(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSdmInfrastructure(configuration);
        services.AddSingleton<SyncWakeup>();
        services.AddSingleton(new SyncWorkerOptions
        {
            PollInterval = TimeSpan.FromSeconds(configuration.GetValue("Sync:PollSeconds", 300)),
            LeaseDuration = TimeSpan.FromSeconds(configuration.GetValue("Sync:LeaseSeconds", 60)),
            HeartbeatInterval = TimeSpan.FromSeconds(configuration.GetValue("Sync:HeartbeatSeconds", 15)),
        });
        services.AddSingleton<RepositorySyncWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<RepositorySyncWorker>());
        services.AddSingleton(new ExecutionRunnerOptions
        {
            PollInterval = TimeSpan.FromSeconds(configuration.GetValue("Execution:PollSeconds", 10)),
            LeaseDuration = TimeSpan.FromSeconds(configuration.GetValue("Execution:LeaseSeconds", 60)),
            HeartbeatInterval = TimeSpan.FromSeconds(configuration.GetValue("Execution:HeartbeatSeconds", 15)),
        });
        services.AddSingleton<ExecutionRunner>();
        services.AddHostedService(sp => sp.GetRequiredService<ExecutionRunner>());
        services.AddSingleton(new MirrorSyncOptions { Interval = TimeSpan.FromMinutes(Math.Max(1, configuration.GetValue("Mirror:IntervalMinutes", 15))) });
        services.AddSingleton<MirrorSyncWorker>();
        services.AddHostedService(sp => sp.GetRequiredService<MirrorSyncWorker>());
        services.AddHostedService<DeliveryWorker>();
        services.AddSingleton<WorkerHeartbeat>();
        services.AddHostedService(sp => sp.GetRequiredService<WorkerHeartbeat>());
        services.AddSingleton<OutboxDispatcher>();
        services.AddHostedService(sp => sp.GetRequiredService<OutboxDispatcher>());
    }
}
