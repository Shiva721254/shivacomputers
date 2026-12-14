using ShivaRescue.Adapters.Linux;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Modules;
using ShivaRescue.Application.Security;
using ShivaRescue.Application.Workflows;
using ShivaRescue.Infrastructure.Commands;
using ShivaRescue.Infrastructure.Configuration;
using ShivaRescue.Infrastructure.Hosting;
using ShivaRescue.Infrastructure.Platform;

namespace ShivaRescue.CLI;

/// <summary>Forwards audit events to a log chosen once the job is known.</summary>
internal sealed class ForwardingAuditLog : IAuditLog
{
    public IAuditLog Target { get; set; } = NullAuditLog.Instance;

    public void Record(AuditEvent auditEvent) => Target.Record(auditEvent);
}

/// <summary>
/// Composition root: the only place that knows concrete types. It detects the host and selects the
/// adapter set (Factory pattern); everything else depends on contracts (Dependency Inversion).
/// </summary>
internal sealed class Composition
{
    private Composition(
        ConfigurationService configuration,
        HostEnvironment host,
        ExecutionScope scope,
        ForwardingAuditLog audit,
        PlatformServices platform,
        WorkflowEngine engine,
        bool developmentKey)
    {
        Configuration = configuration;
        Host = host;
        Scope = scope;
        Audit = audit;
        Platform = platform;
        Engine = engine;
        DevelopmentKey = developmentKey;
    }

    public ConfigurationService Configuration { get; }

    public HostEnvironment Host { get; }

    public ExecutionScope Scope { get; }

    public ForwardingAuditLog Audit { get; }

    public PlatformServices Platform { get; }

    public WorkflowEngine Engine { get; }

    public bool DevelopmentKey { get; }

    public string AdapterSet => Host.Platform is HostPlatform.Linux or HostPlatform.LinuxRescue ? "Linux adapters" : "No adapters for this host (Unsupported)";

    public static Composition Build(CliOptions options)
    {
        var configuration = ConfigurationService.Locate(options.ConfigDir);
        var manifest = configuration.LoadToolManifest();
        var environment = new EnvironmentService();
        var host = environment.Detect();
        var (hasher, developmentKey) = ConfigurationService.CreateHasher();

        var scope = new ExecutionScope();
        var audit = new ForwardingAuditLog();
        var permissions = new PermissionService(scope);
        var system = new SystemRoot(options.Root);
        var executor = new ProcessCommandExecutor(manifest, permissions, audit, CreateAdmission(host, system), EnvironmentService.ManifestPlatform(host.Platform), configuration.ToolsRoot);

        var platform = host.Platform switch
        {
            HostPlatform.Linux or HostPlatform.LinuxRescue => LinuxPlatform.Create(environment, system, executor, hasher),
            _ => UnsupportedPlatform.Create(environment, host.Description),
        };

        var engine = new WorkflowEngine(ActionSet.CreateRegistry(), audit);
        return new Composition(configuration, host, scope, audit, platform, engine, developmentKey);
    }

    /// <summary>The rescue live system enforces read-only customer disks; a development Linux host only observes.</summary>
    private static IDeviceAdmission CreateAdmission(HostEnvironment host, SystemRoot system) => host.Platform switch
    {
        HostPlatform.LinuxRescue => new LinuxDeviceAdmission(system, enforceReadOnly: true),
        HostPlatform.Linux => new LinuxDeviceAdmission(system, enforceReadOnly: false),
        _ => new NoDeviceAdmission(host.Description),
    };
}
