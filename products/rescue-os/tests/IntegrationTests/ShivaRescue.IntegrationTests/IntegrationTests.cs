using System.Text.Json;
using ShivaRescue.Adapters.Linux;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Modules;
using ShivaRescue.Application.Reporting;
using ShivaRescue.Application.Security;
using ShivaRescue.Application.Workflows;
using ShivaRescue.Domain;
using ShivaRescue.Infrastructure.Audit;
using ShivaRescue.Infrastructure.Commands;
using ShivaRescue.Infrastructure.Hosting;
using ShivaRescue.Infrastructure.Platform;
using ShivaRescue.Infrastructure.Workflows;

namespace ShivaRescue.IntegrationTests;

internal static class Repo
{
    /// <summary>The repository root, found by walking up to the solution file.</summary>
    public static string Root { get; } = Find();

    public static string Path(params string[] parts) => System.IO.Path.Combine([Root, .. parts]);

    private static string Find()
    {
        if (Environment.GetEnvironmentVariable("SHIVA_REPO_ROOT") is { Length: > 0 } fromEnvironment)
        {
            return fromEnvironment;
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(System.IO.Path.Combine(dir.FullName, "ShivaRescueOS.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Repository root (ShivaRescueOS.slnx) not found.");
    }

    public static RepairJob JobWithConsent()
    {
        var now = DateTimeOffset.UtcNow;
        var job = new RepairJob(JobNumber.Create(2026, 9001), "TEST", now);
        job.RecordConsent(new ConsentRecord(ConsentScope.Diagnose, "test", "integration test", now.AddMinutes(-1), now.AddHours(1)));
        job.Advance(now);
        return job;
    }
}

/// <summary>The configuration files in the repository are the ones that ship; they must always load and validate.</summary>
public class RepositoryConfigurationTests
{
    [Fact]
    public void The_shipped_tool_manifest_loads()
    {
        var manifest = ToolManifest.Load(Repo.Path("configuration", "tool-manifest.json"));
        Assert.NotNull(manifest.Find("lsblk"));
        Assert.NotNull(manifest.Find("smartctl"));
        Assert.All(manifest.Tools, t => Assert.Equal(SafetyClass.Read, t.SafetyClass));
    }

    [Fact]
    public void Every_shipped_workflow_parses()
    {
        var workflows = WorkflowJsonLoader.LoadDirectory(Repo.Path("workflows"));
        Assert.True(workflows.Count >= 4);
        Assert.All(workflows, w => Assert.Empty(w.Errors));
    }

    [Theory]
    [InlineData("full-diagnostics")]
    [InlineData("storage-health")]
    public void Release_workflows_are_valid_against_this_build(string id)
    {
        var workflow = WorkflowJsonLoader.LoadDirectory(Repo.Path("workflows")).Single(w => w.Definition?.WorkflowId == id).Definition!;
        Assert.Empty(WorkflowValidator.Validate(workflow, ActionSet.CreateRegistry()).Errors);
    }

    [Theory]
    [InlineData("windows-startup-repair")]
    [InlineData("safe-imaging")]
    public void Future_workflows_fail_only_because_their_actions_are_not_built_yet(string id)
    {
        var workflow = WorkflowJsonLoader.LoadDirectory(Repo.Path("workflows")).Single(w => w.Definition?.WorkflowId == id).Definition!;
        var errors = WorkflowValidator.Validate(workflow, ActionSet.CreateRegistry()).Errors;
        Assert.NotEmpty(errors);
        Assert.All(errors, e => Assert.Contains("is not available in this build", e, StringComparison.Ordinal));
    }

    [Fact]
    public void Every_route_target_exists()
    {
        var workflows = WorkflowJsonLoader.LoadDirectory(Repo.Path("workflows")).Select(w => w.Definition!).ToList();
        var ids = workflows.Select(w => w.WorkflowId).ToHashSet();
        var routes = workflows.SelectMany(w => w.Steps).Where(s => s.OnFailure.Mode == FailureMode.Route).Select(s => s.OnFailure.RouteTo!);
        Assert.All(routes, r => Assert.Contains(r, ids));
    }
}

/// <summary>Runs real processes through the executor (Linux/macOS only).</summary>
public class SysfsIntegrationTests
{
    [Fact]
    public void Sysfs_attributes_are_read_although_their_reported_size_is_wrong()
    {
        const string attribute = "/sys/devices/system/cpu/online";
        if (!OperatingSystem.IsLinux() || !File.Exists(attribute))
        {
            return;
        }

        // sysfs reports 4096 bytes for this file but returns a few; a length-trusting read throws.
        Assert.NotNull(new SystemRoot("/").ReadText(attribute));
    }
}

public class ProcessExecutorIntegrationTests
{
    private static (ProcessCommandExecutor Executor, MemoryAuditLog Audit, string Dir) Create(string extraTool = "")
    {
        var dir = Directory.CreateTempSubdirectory("shiva-exec-").FullName;
        var manifest = ToolManifest.Parse($$"""
            { "schema": "shiva.rescue.tools/1.0", "version": "test", "tools": [
              { "id": "echo", "platforms": ["linux"], "executable": "echo", "searchPaths": ["/bin", "/usr/bin"],
                "safetyClass": "R", "metadataOnly": true, "maxTimeoutSeconds": 5, "allowedArguments": ["hello"] },
              { "id": "sleep", "platforms": ["linux"], "executable": "sleep", "searchPaths": ["/bin", "/usr/bin"],
                "safetyClass": "R", "metadataOnly": true, "maxTimeoutSeconds": 1, "allowedArguments": ["30"] }
              {{extraTool}} ] }
            """);
        var audit = new MemoryAuditLog();
        return (new ProcessCommandExecutor(manifest, new PermissionService(new ExecutionScope()), audit, new NoDeviceAdmission("integration test"), "linux", dir), audit, dir);
    }

    [Fact]
    public async Task Runs_an_allowed_tool_and_captures_its_output()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var (executor, audit, _) = Create();
        var result = await executor.ExecuteAsync(new CommandRequest("t", "echo", [CommandArgument.Literal("hello")]), CancellationToken.None);

        Assert.Equal(CommandOutcome.Completed, result.Outcome);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("hello", result.StandardOutput.Trim());
        Assert.Equal("Completed", Assert.Single(audit.Events).Outcome);
    }

    [Fact]
    public async Task A_process_that_overruns_its_limit_is_killed()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var (executor, _, _) = Create();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var result = await executor.ExecuteAsync(new CommandRequest("t", "sleep", [CommandArgument.Literal("30")]), CancellationToken.None);

        Assert.Equal(CommandOutcome.TimedOut, result.Outcome);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "the process was not stopped at its time limit");
    }

    [Fact]
    public async Task A_shared_partition_tool_with_a_wrong_hash_is_refused()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var extra = """
            , { "id": "vendor-tool", "platforms": ["linux"], "executable": "vendor-tool.sh", "searchPaths": ["vendor"],
                "safetyClass": "R", "metadataOnly": true, "maxTimeoutSeconds": 5, "allowedArguments": [],
                "sha256": "0000000000000000000000000000000000000000000000000000000000000000" }
            """;
        var (executor, _, dir) = Create(extra);
        Directory.CreateDirectory(Path.Combine(dir, "vendor"));
        await File.WriteAllTextAsync(Path.Combine(dir, "vendor", "vendor-tool.sh"), "#!/bin/sh\necho tampered\n");

        var result = await executor.ExecuteAsync(new CommandRequest("t", "vendor-tool", []), CancellationToken.None);
        Assert.Equal(CommandOutcome.Denied, result.Outcome);
        Assert.Contains("integrity", result.Message, StringComparison.Ordinal);
    }
}

/// <summary>The full stack on the machine running the tests: real manifest, real executor, real Linux adapters.</summary>
public class EndToEndTests
{
    [Fact]
    public async Task Full_diagnostics_completes_on_this_machine_with_a_valid_report()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var job = Repo.JobWithConsent();
        var scope = new ExecutionScope();
        scope.Begin(job);
        var audit = new MemoryAuditLog();
        var manifest = ToolManifest.Load(Repo.Path("configuration", "tool-manifest.json"));
        var executor = new ProcessCommandExecutor(manifest, new PermissionService(scope), audit, new LinuxDeviceAdmission(new SystemRoot("/"), enforceReadOnly: false), "linux");
        var environment = new EnvironmentService();
        var platform = LinuxPlatform.Create(environment, new SystemRoot("/"), executor, new SerialHasher(new byte[32]));
        var workflow = WorkflowJsonLoader.LoadFile(Repo.Path("workflows", "full-diagnostics.json")).Definition!;

        var run = await new WorkflowEngine(ActionSet.CreateRegistry(), audit).RunAsync(new WorkflowContext(job, platform, workflow));

        Assert.Equal(WorkflowOutcome.Completed, run.Outcome);
        Assert.Equal(workflow.Steps.Count, run.Steps.Count);
        Assert.Contains(run.Findings, f => f.Check == "environment.host");
        Assert.Contains(audit.Events, e => e.Kind == "command" && e.ToolId == "lsblk");

        using var json = JsonDocument.Parse(ReportJsonWriter.Write(new DiagnosticReport(job.Number, "test", run)));
        Assert.Equal("completed", json.RootElement.GetProperty("workflow").GetProperty("outcome").GetString());
    }
}
