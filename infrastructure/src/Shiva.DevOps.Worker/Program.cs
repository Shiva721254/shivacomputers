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
        services.AddSingleton<OutboxDispatcher>();
        services.AddHostedService(sp => sp.GetRequiredService<OutboxDispatcher>());
    }
}
