using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Application;

namespace Shiva.DevOps.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers persistence and the observer. Fails closed: a missing connection string, an unknown observer mode or an
    /// incomplete read-only GitHub configuration stops startup (P05-F01).
    /// </summary>
    public static IServiceCollection AddSdmInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Sdm");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Sdm is required (runtime database role). Startup stopped.");
        }

        var readOptions = GitHubRead.GitHubReadOptions.From(configuration);
        services.AddDbContext<SdmDbContext>(o => o.UseNpgsql(connectionString, npgsql =>
        {
            npgsql.MigrationsHistoryTable("__ef_migrations_history", SdmDbContext.Schema);
            npgsql.CommandTimeout(30);
        }));

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new StaleThreshold(TimeSpan.FromMinutes(configuration.GetValue("Sync:StaleAfterMinutes", 30))));
        services.AddSingleton<SyntheticProviderState>();
        AddObserver(services, readOptions);
        services.AddScoped<IProjectStore, ProjectStore>();
        services.AddScoped<ISystemStatusStore, SystemStatusStore>();
        services.AddSingleton(new HostInspectorOptions { BackupDirectory = configuration["Health:BackupDirectory"] });
        services.AddSingleton<IHostInspector, HostInspector>();
        services.AddScoped<ISyncJobStore, SyncJobStore>();
        services.AddScoped<IAuditStore, AuditStore>();
        services.AddScoped<AccessEvaluator>();
        services.AddScoped<ProjectCatalogService>();
        services.AddScoped<RepositorySyncService>();
        services.AddScoped<SdmSetup>();

        // Phase 2 governance: local planning and approval records only; nothing here executes or dispatches.
        services.AddSingleton<IGovernanceFaults, NoGovernanceFaults>();
        services.AddScoped<IGovernanceStore, GovernanceStore>();
        services.AddScoped<GovernancePlanningService>();
        services.AddScoped<GovernanceApprovalService>();
        services.AddScoped<GovernanceExportService>();
        services.AddScoped<IExecutionRunStore, ExecutionRunStore>();
        services.AddSingleton(Workspaces.WorkspaceOptions.From(configuration));
        services.AddSingleton<IWorkspaceFactory, Workspaces.GitWorkspaceFactory>();
        AddExecutionAgent(services, configuration);
        AddGitHubWrite(services, configuration);
        services.AddSingleton<IPreparedPatches, PreparedPatches>();
        services.AddSingleton<Workspaces.GitMirror>();
        services.AddSingleton(new Workspaces.MirrorRemote());
        services.AddScoped<IMirrorSync, Workspaces.MirrorSyncService>();
        services.AddSingleton<Workspaces.DeliveryGit>();
        services.AddSingleton<GitHubWrite.GitHubPullRequests>();
        services.AddScoped<DeliveryService>();
        return services;
    }

    /// <summary>Identity core with UUID keys, framework password hashing and strict lockout.</summary>
    public static IdentityBuilder AddSdmIdentityStores(this IdentityBuilder builder) =>
        builder.AddRoles<AppRole>().AddEntityFrameworkStores<SdmDbContext>().AddDefaultTokenProviders();

    public static void ConfigureSdmIdentity(IdentityOptions o)
    {
        o.Password.RequiredLength = 14;
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireLowercase = false;
        o.Password.RequireDigit = false;
        o.Password.RequiredUniqueChars = 6;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.Lockout.AllowedForNewUsers = true;
        o.User.RequireUniqueEmail = true;
        o.SignIn.RequireConfirmedEmail = false;
    }

    /// <summary>Applies migrations with the separate migration (schema owner) role.</summary>
    public static async Task MigrateAsync(string migrationConnectionString, CancellationToken ct)
    {
        var options = new DbContextOptionsBuilder<SdmDbContext>()
            .UseNpgsql(migrationConnectionString, n => n.MigrationsHistoryTable("__ef_migrations_history", SdmDbContext.Schema))
            .Options;
        await using var db = new SdmDbContext(options);
        await db.Database.MigrateAsync(ct);
    }

    /// <summary>Phase 3 allows only "None" (default, always fails safely) or "Scripted". Anything else stops startup.</summary>
    private static void AddExecutionAgent(IServiceCollection services, IConfiguration configuration)
    {
        switch (configuration["Agent:Mode"] ?? "None")
        {
            case "None":
                services.AddSingleton<IExecutionAgent, NoExecutionAgent>();
                break;
            case "Scripted":
                services.AddSingleton(Workspaces.ScriptedAgentOptions.From(configuration));
                services.AddSingleton<IExecutionAgent, Workspaces.ScriptedExecutionAgent>();
                break;
            default:
                throw new InvalidOperationException("Agent:Mode must be None or Scripted in Phase 3. Startup stopped.");
        }
    }

    /// <summary>
    /// P05-F01: the synthetic observer (default) or the real read-only GitHub observer behind the allowlist. The real one
    /// never writes: <see cref="IGitHubObserver"/> has no mutation methods and its token carries read permissions only.
    /// </summary>
    private static void AddObserver(IServiceCollection services, GitHubRead.GitHubReadOptions options)
    {
        services.AddSingleton(options);
        if (!options.Enabled)
        {
            services.AddSingleton<IGitHubObserver, SyntheticGitHubObserver>();
            return;
        }

        services.AddSingleton(sp => new GitHubRead.GitHubReadTokenSource(options, sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IGitHubObserver>(sp =>
        {
            var time = sp.GetRequiredService<TimeProvider>();
            var real = GitHubObserver.CreateProduction(sp.GetRequiredService<GitHubRead.GitHubReadTokenSource>().TokenAsync, time);
            return new GitHubRead.AllowlistedGitHubObserver(real, options, time);
        });
    }

    /// <summary>P04-F01: GitHub writes are off unless GitHub:WriteMode=Enabled with complete, valid settings.</summary>
    private static void AddGitHubWrite(IServiceCollection services, IConfiguration configuration)
    {
        var options = GitHubWrite.GitHubWriteOptions.From(configuration);
        services.AddSingleton(options);
        if (options.Enabled)
        {
            services.AddSingleton<IGitHubWriteTokens>(sp => new GitHubWrite.GitHubAppTokenSource(options, sp.GetRequiredService<TimeProvider>()));
        }
        else
        {
            services.AddSingleton<IGitHubWriteTokens, GitHubWrite.DisabledGitHubWriteTokens>();
        }
    }
}
