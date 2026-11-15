using System.Text.Json;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Modules;
using ShivaRescue.Application.Reporting;
using ShivaRescue.Application.Workflows;
using ShivaRescue.Domain;
using ShivaRescue.Infrastructure.Audit;
using ShivaRescue.Infrastructure.Platform;
using ShivaRescue.Infrastructure.Workflows;

namespace ShivaRescue.UnitTests;

public class WorkflowLoaderTests
{
    [Fact]
    public void Parses_steps_failure_behaviour_and_consent()
    {
        var loaded = WorkflowJsonLoader.Parse("""
            { "schema": "shiva.rescue.workflow/1.0", "workflowId": "x", "name": "X", "version": "1.0",
              "requiresConsent": ["Diagnose", "CopyData"],
              "steps": [ { "action": "CollectStorageInventory" },
                         { "action": "CheckDiskHealth", "onFailure": "route:safe-imaging", "requires": ["CollectStorageInventory"], "timeoutSeconds": 90 } ] }
            """);

        var wf = loaded.Definition!;
        Assert.Empty(loaded.Errors);
        Assert.Equal(new[] { ConsentScope.Diagnose, ConsentScope.CopyData }, wf.RequiresConsent);
        Assert.Equal(FailureMode.Route, wf.Steps[1].OnFailure.Mode);
        Assert.Equal("safe-imaging", wf.Steps[1].OnFailure.RouteTo);
        Assert.Equal(TimeSpan.FromSeconds(90), wf.Steps[1].Timeout);
    }

    [Theory]
    [InlineData("\"stpes\": []", "Unknown property 'stpes'")]
    [InlineData("\"steps\": [ { \"action\": \"CheckDiskHealth\", \"onFail\": \"continue\" } ]", "Unknown step property 'onFail'")]
    [InlineData("\"steps\": [ { \"action\": \"CheckDiskHealth\", \"onFailure\": \"ignore\" } ]", "onFailure must be")]
    [InlineData("\"steps\": [ { \"command\": \"rm -rf /\" } ]", "Unknown step property 'command'")]
    public void Typos_and_raw_commands_are_errors_not_silently_ignored(string fragment, string expected)
    {
        var json = "{ \"schema\": \"shiva.rescue.workflow/1.0\", \"workflowId\": \"x\", \"name\": \"X\", \"version\": \"1.0\", " + fragment + " }";
        Assert.Contains(WorkflowJsonLoader.Parse(json).Errors, e => e.Contains(expected, StringComparison.Ordinal));
    }
}

public class WorkflowValidatorTests
{
    private static readonly ActionRegistry Registry = ActionSet.CreateRegistry();

    private static WorkflowDefinition Workflow(params WorkflowStep[] steps) => new("test", "Test", "1.0", steps);

    private static IReadOnlyList<string> Errors(WorkflowDefinition wf) => WorkflowValidator.Validate(wf, Registry).Errors;

    [Fact]
    public void A_read_only_workflow_with_known_actions_is_valid() =>
        Assert.Empty(Errors(Workflow(new WorkflowStep("CollectStorageInventory", "CollectStorageInventory"), new WorkflowStep("CheckDiskHealth", "CheckDiskHealth"))));

    [Fact]
    public void Unknown_actions_are_rejected() =>
        Assert.Contains(Errors(Workflow(new WorkflowStep("x", "FormatEverything"))), e => e.Contains("unknown action", StringComparison.Ordinal));

    [Fact]
    public void Known_but_unimplemented_actions_are_reported_with_their_release() =>
        Assert.Contains(Errors(Workflow(new WorkflowStep("RequestRepairApproval", "RequestRepairApproval"), new WorkflowStep("RepairBootConfiguration", "RepairBootConfiguration"))),
            e => e.Contains("not available in this build (planned for R2)", StringComparison.Ordinal));

    [Fact]
    public void Changing_steps_must_come_after_an_approval_gate() =>
        Assert.Contains(Errors(Workflow(new WorkflowStep("RepairBootConfiguration", "RepairBootConfiguration"))),
            e => e.Contains("must come after a RequestRepairApproval", StringComparison.Ordinal));

    [Fact]
    public void Copying_data_requires_copy_consent() =>
        Assert.Contains(Errors(Workflow(new WorkflowStep("RequestRepairApproval", "RequestRepairApproval"), new WorkflowStep("CreateDiskImage", "CreateDiskImage"))),
            e => e.Contains("requiresConsent must include CopyData", StringComparison.Ordinal));

    [Fact]
    public void Changing_steps_may_not_continue_after_failure() =>
        Assert.Contains(Errors(Workflow(new WorkflowStep("RequestRepairApproval", "RequestRepairApproval"), new WorkflowStep("RepairSystemFiles", "RepairSystemFiles") { OnFailure = FailureBehavior.Continue })),
            e => e.Contains("may not continue after a failure", StringComparison.Ordinal));

    [Fact]
    public void Prerequisites_must_be_earlier_steps() =>
        Assert.Contains(Errors(Workflow(new WorkflowStep("CheckDiskHealth", "CheckDiskHealth") { Requires = ["CollectStorageInventory"] })),
            e => e.Contains("not an earlier step", StringComparison.Ordinal));

    [Fact]
    public void Every_workflow_needs_diagnose_consent() =>
        Assert.Contains(Errors(Workflow(new WorkflowStep("DetectEnvironment", "DetectEnvironment")) with { RequiresConsent = [] }),
            e => e.Contains("Diagnose", StringComparison.Ordinal));
}

public class WorkflowEngineTests
{
    private sealed class StubAction(string id, Func<WorkflowContext, CancellationToken, Task<OperationResult>> run) : IWorkflowAction
    {
        public string Id => id;

        public TimeSpan DefaultTimeout => TimeSpan.FromMilliseconds(200);

        public Task<OperationResult> ExecuteAsync(WorkflowContext context, CancellationToken cancellationToken) => run(context, cancellationToken);
    }

    private static Task<OperationResult> Ok(string id, FindingStatus status = FindingStatus.Pass) =>
        Task.FromResult(OperationResult.Success(id, [new Finding(id, status, "result", "nvme0n1")]));

    private static (WorkflowEngine Engine, MemoryAuditLog Audit) Engine(params IWorkflowAction[] actions)
    {
        var audit = new MemoryAuditLog();
        return (new WorkflowEngine(new ActionRegistry(actions), audit), audit);
    }

    private static WorkflowContext Context(WorkflowDefinition workflow, RepairJob? job = null)
    {
        job ??= Fixtures.JobWithConsent(ConsentScope.Diagnose);
        if (job.Stage == JobStage.Intake && job.HasValidConsent(ConsentScope.Diagnose, Fixtures.Now))
        {
            job.Advance(Fixtures.Now);
        }

        var platform = UnsupportedPlatform.Create(new Infrastructure.Hosting.EnvironmentService(), "test");
        return new WorkflowContext(job, platform, workflow, new FixedTime(Fixtures.Now));
    }

    private static WorkflowDefinition Workflow(params WorkflowStep[] steps) => new("test", "Test", "1.0", steps);

    [Fact]
    public async Task Nothing_runs_without_consent()
    {
        var ran = false;
        var (engine, _) = Engine(new StubAction("DetectEnvironment", (_, _) => { ran = true; return Ok("DetectEnvironment"); }));
        var run = await engine.RunAsync(Context(Workflow(new WorkflowStep("DetectEnvironment", "DetectEnvironment")), Fixtures.JobWithConsent()));

        Assert.Equal(WorkflowOutcome.Blocked, run.Outcome);
        Assert.False(ran);
    }

    [Fact]
    public async Task An_invalid_workflow_runs_nothing()
    {
        var (engine, _) = Engine(new StubAction("DetectEnvironment", (_, _) => Ok("DetectEnvironment")));
        var run = await engine.RunAsync(Context(Workflow(new WorkflowStep("CheckDiskHealth", "CheckDiskHealth"))));

        Assert.Equal(WorkflowOutcome.Invalid, run.Outcome);
        Assert.Empty(run.Steps);
    }

    [Fact]
    public async Task A_critical_disk_routes_to_safe_imaging_and_stops_ordinary_repair()
    {
        var later = false;
        var (engine, audit) = Engine(
            new StubAction("CheckDiskHealth", (_, _) => Ok("storage.health", FindingStatus.Critical)),
            new StubAction("GenerateDiagnosticReport", (_, _) => { later = true; return Ok("x"); }));

        var run = await engine.RunAsync(Context(Workflow(
            new WorkflowStep("CheckDiskHealth", "CheckDiskHealth") { OnFailure = FailureBehavior.RouteToWorkflow("safe-imaging") },
            new WorkflowStep("GenerateDiagnosticReport", "GenerateDiagnosticReport"))));

        Assert.Equal(WorkflowOutcome.Routed, run.Outcome);
        Assert.Equal("safe-imaging", run.RoutedTo);
        Assert.False(later);
        Assert.Equal("route", run.Remediation[0].Id);
        Assert.Contains(audit.Events, e => e.Kind == "workflow" && e.Outcome == "Routed");
    }

    [Fact]
    public async Task Continue_records_the_problem_and_runs_the_rest()
    {
        var (engine, _) = Engine(
            new StubAction("CheckDiskHealth", (_, _) => Ok("storage.health", FindingStatus.Critical)),
            new StubAction("DetectOemLicense", (_, _) => Ok("license.oem")));

        var run = await engine.RunAsync(Context(Workflow(
            new WorkflowStep("CheckDiskHealth", "CheckDiskHealth") { OnFailure = FailureBehavior.Continue },
            new WorkflowStep("DetectOemLicense", "DetectOemLicense"))));

        Assert.Equal(WorkflowOutcome.Completed, run.Outcome);
        Assert.Equal(2, run.Findings.Count);
        Assert.Equal("image-failing-disk", run.Remediation[0].Id);
    }

    [Fact]
    public async Task Default_failure_behaviour_is_stop()
    {
        var (engine, _) = Engine(
            new StubAction("CheckDiskHealth", (_, _) => Task.FromResult(OperationResult.Of("x", OperationOutcome.Unavailable, "smartctl missing"))),
            new StubAction("DetectOemLicense", (_, _) => Ok("license.oem")));

        var run = await engine.RunAsync(Context(Workflow(new WorkflowStep("CheckDiskHealth", "CheckDiskHealth"), new WorkflowStep("DetectOemLicense", "DetectOemLicense"))));

        Assert.Equal(WorkflowOutcome.Stopped, run.Outcome);
        Assert.Single(run.Steps);
    }

    [Fact]
    public async Task A_hanging_step_times_out_and_a_throwing_step_fails_without_crashing()
    {
        var (engine, _) = Engine(
            new StubAction("CheckDiskHealth", async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return OperationResult.Of("x", OperationOutcome.Succeeded, ""); }),
            new StubAction("DetectOemLicense", (_, _) => throw new InvalidOperationException("boom ABCDE-FGHIJ-KLMNO-PQRST-VWXY9")));

        var run = await engine.RunAsync(Context(Workflow(
            new WorkflowStep("CheckDiskHealth", "CheckDiskHealth") { OnFailure = FailureBehavior.Continue },
            new WorkflowStep("DetectOemLicense", "DetectOemLicense") { OnFailure = FailureBehavior.Continue })));

        Assert.Equal(OperationOutcome.TimedOut, run.Steps[0].Result.Outcome);
        Assert.Equal(OperationOutcome.Failed, run.Steps[1].Result.Outcome);
        Assert.DoesNotContain("ABCDE", run.Steps[1].Result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_step_whose_prerequisite_failed_is_blocked()
    {
        var (engine, _) = Engine(
            new StubAction("CollectStorageInventory", (_, _) => Task.FromResult(OperationResult.Of("x", OperationOutcome.Unavailable, "lsblk missing"))),
            new StubAction("CheckDiskHealth", (_, _) => Ok("storage.health")));

        var run = await engine.RunAsync(Context(Workflow(
            new WorkflowStep("CollectStorageInventory", "CollectStorageInventory") { OnFailure = FailureBehavior.Continue },
            new WorkflowStep("CheckDiskHealth", "CheckDiskHealth") { Requires = ["CollectStorageInventory"] })));

        Assert.Equal(WorkflowOutcome.Blocked, run.Outcome);
        Assert.Contains("Prerequisite", run.Steps[1].Result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unsupported_capabilities_are_reported_explicitly()
    {
        var registry = ActionSet.CreateRegistry();
        var engine = new WorkflowEngine(registry);
        var run = await engine.RunAsync(Context(Workflow(new WorkflowStep("CheckDiskHealth", "CheckDiskHealth") { OnFailure = FailureBehavior.Continue })));

        var step = Assert.Single(run.Steps);
        Assert.Equal(OperationOutcome.Unsupported, step.Result.Outcome);
        Assert.Contains("Not implemented for test", step.Result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_approval_gate_blocks_until_every_changing_step_is_approved()
    {
        var job = Fixtures.JobWithConsent(ConsentScope.Diagnose, ConsentScope.CopyData);
        job.Advance(Fixtures.Now);
        var workflow = new WorkflowDefinition("gate", "Gate", "1.0",
        [
            new WorkflowStep("RequestRepairApproval", "RequestRepairApproval"),
            new WorkflowStep("CreateDiskImage", "CreateDiskImage"),
        ]) { RequiresConsent = [ConsentScope.Diagnose, ConsentScope.CopyData] };

        var context = new WorkflowContext(job, UnsupportedPlatform.Create(new Infrastructure.Hosting.EnvironmentService(), "test"), workflow, new FixedTime(Fixtures.Now));
        var gate = new Application.Modules.Repair.RequestRepairApprovalAction();

        var result = await gate.ExecuteAsync(context, CancellationToken.None);
        Assert.Equal(OperationOutcome.Blocked, result.Outcome);
        Assert.Contains("CreateDiskImage", result.Detail, StringComparison.Ordinal);
    }
}

public class ReportTests
{
    private static DiagnosticReport Sample()
    {
        Finding[] findings =
        [
            new("storage.health", FindingStatus.Critical, "NVMe critical warning: available spare below threshold", "nvme0n1")
            {
                Evidence = new Dictionary<string, string> { ["criticalWarning"] = "0x01", ["note"] = "key ABCDE-FGHIJ-KLMNO-PQRST-VWXY9" },
                CollectedAt = Fixtures.Now,
            },
            new("storage.health", FindingStatus.Error, "smartctl is not installed", "sda") { CollectedAt = Fixtures.Now },
        ];
        var steps = new[] { new StepRecord("CheckDiskHealth", "CheckDiskHealth", OperationResult.Success("CheckDiskHealth", findings), TimeSpan.FromMilliseconds(120)) };
        var run = new WorkflowRun("storage-health", "1.0", WorkflowOutcome.Routed, steps, findings, RemediationAdvisor.From(findings))
        {
            RoutedTo = "safe-imaging",
            StartedAt = Fixtures.Now,
            CompletedAt = Fixtures.Now.AddSeconds(2),
        };
        return new DiagnosticReport(JobNumber.Parse("SC-2026-0142"), "linuxrescue/shiva-rescue-0.2.0", run);
    }

    [Fact]
    public void Json_follows_the_versioned_contract()
    {
        using var doc = JsonDocument.Parse(ReportJsonWriter.Write(Sample()));
        var root = doc.RootElement;

        Assert.Equal("shiva.rescue.scan/1.1", root.GetProperty("schema").GetString());
        Assert.Equal("critical", root.GetProperty("worstStatus").GetString());
        Assert.Equal("routed", root.GetProperty("workflow").GetProperty("outcome").GetString());
        Assert.Equal("safe-imaging", root.GetProperty("workflow").GetProperty("routedTo").GetString());
        Assert.Equal("shiva.rescue.finding/1.0", root.GetProperty("findings")[0].GetProperty("schema").GetString());
        Assert.Equal("2026-11-15T14:32:10+01:00", root.GetProperty("findings")[0].GetProperty("collectedAt").GetString());
    }

    [Fact]
    public void Json_never_contains_a_full_product_key() =>
        Assert.DoesNotContain("ABCDE-FGHIJ", ReportJsonWriter.Write(Sample()), StringComparison.Ordinal);

    [Fact]
    public void Errors_do_not_count_towards_the_worst_status() =>
        Assert.Equal(FindingStatus.Critical, Sample().WorstStatus);
}
