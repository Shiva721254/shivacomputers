using ShivaRescue.Adapters.Linux;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Modules;
using ShivaRescue.Application.Security;
using ShivaRescue.Application.Workflows;
using ShivaRescue.Infrastructure.Commands;
using ShivaRescue.Infrastructure.Configuration;
using ShivaRescue.Infrastructure.Hosting;
using ShivaRescue.Infrastructure.Platform;
using ShivaRescue.Infrastructure.Workflows;

namespace ShivaRescue.Hosting;

/// <summary>Forwards audit events to a log chosen once the job is known.</summary>
public sealed class ForwardingAuditLog : IAuditLog
{
    public IAuditLog Target { get; set; } = NullAuditLog.Instance;

    public void Record(AuditEvent auditEvent) => Target.Record(auditEvent);
}

/// <summary>What a host (CLI or technician app) may choose when it builds the composition root.</summary>
/// <param name="ConfigDir">Configuration folder; null = next to the executable or the image's folder.</param>
/// <param name="Root">System root for sysfs/procfs reads. Only changed for testing against recorded data.</param>
public sealed record HostOptions(string? ConfigDir = null, string Root = "/");

/// <summary>
/// Composition root: the only place that knows concrete types. It detects the host and selects the
/// adapter set (Factory pattern); everything else depends on contracts (Dependency Inversion).
/// Shared by the CLI and the technician app, so both run through the same executor, permission
/// service and device admission.
/// </summary>
public sealed class RescueHost
{
    private RescueHost(ConfigurationService configuration, HostEnvironment host, ExecutionScope scope, ForwardingAuditLog audit, PlatformServices platform, WorkflowEngine engine)
    {
        Configuration = configuration;
        Host = host;
        Scope = scope;
        Audit = audit;
        Platform = platform;
        Engine = engine;
    }

    public ConfigurationService Configuration { get; }

    public HostEnvironment Host { get; }

    public ExecutionScope Scope { get; }

    public ForwardingAuditLog Audit { get; }

    public PlatformServices Platform { get; }

    public WorkflowEngine Engine { get; }

    public bool DevelopmentKey { get; private init; }

    public bool HasAdapters => Host.Platform is HostPlatform.Linux or HostPlatform.LinuxRescue;

    public string AdapterSet => HasAdapters ? "Linux adapters" : "No adapters for this host (Unsupported)";

    /// <summary>True when customer disks are only admitted if the kernel reports them read-only.</summary>
    public bool EnforcesReadOnlyDisks => Host.Platform == HostPlatform.LinuxRescue;

    /// <exception cref="UnauthorizedAccessException">The serial-hash key is readable by root only.</exception>
    public static RescueHost Build(HostOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var configuration = ConfigurationService.Locate(options.ConfigDir);
        var environment = new EnvironmentService();
        var host = environment.Detect();
        var (hasher, developmentKey) = ConfigurationService.CreateHasher();
        var scope = new ExecutionScope();
        var audit = new ForwardingAuditLog();
        var system = new SystemRoot(options.Root);
        var executor = new ProcessCommandExecutor(configuration.LoadToolManifest(), new PermissionService(scope), audit, CreateAdmission(host, system), EnvironmentService.ManifestPlatform(host.Platform), configuration.ToolsRoot);
        var platform = host.Platform is HostPlatform.Linux or HostPlatform.LinuxRescue
            ? LinuxPlatform.Create(environment, system, executor, hasher)
            : UnsupportedPlatform.Create(environment, host.Description);
        var engine = new WorkflowEngine(ActionSet.CreateRegistry(), audit);
        return new RescueHost(configuration, host, scope, audit, platform, engine) { DevelopmentKey = developmentKey };
    }

    /// <summary>A workflow by id from the configuration folder, or a workflow file given by path.</summary>
    public LoadedWorkflow FindWorkflow(string reference)
    {
        if (reference.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && File.Exists(reference))
        {
            return WorkflowJsonLoader.LoadFile(reference);
        }

        return Configuration.LoadWorkflows().FirstOrDefault(w => w.Definition?.WorkflowId == reference)
            ?? new LoadedWorkflow(reference, null, [$"No workflow '{reference}' in {Configuration.WorkflowsDirectory}."]);
    }

    /// <summary>The rescue live system enforces read-only customer disks; a development Linux host only observes.</summary>
    private static IDeviceAdmission CreateAdmission(HostEnvironment host, SystemRoot system) => host.Platform switch
    {
        HostPlatform.LinuxRescue => new LinuxDeviceAdmission(system, enforceReadOnly: true),
        HostPlatform.Linux => new LinuxDeviceAdmission(system, enforceReadOnly: false),
        _ => new NoDeviceAdmission(host.Description),
    };
}
