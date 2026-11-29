using System.Globalization;
using System.Reflection;
using ShivaRescue.Application.Reporting;
using ShivaRescue.Application.Workflows;
using ShivaRescue.CLI;
using ShivaRescue.Domain;
using ShivaRescue.Infrastructure.Audit;
using ShivaRescue.Infrastructure.Configuration;
using ShivaRescue.Infrastructure.Workflows;

var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
var options = CliOptions.Parse(args);
var view = new ConsoleView(Console.Out, useColor: options.Color && !Console.IsOutputRedirected);

if (options.Error is not null)
{
    Console.Error.WriteLine("Error: " + options.Error);
    Console.Error.WriteLine("Run 'shiva-rescue help' for usage.");
    return ExitCodes.Usage;
}

switch (options.Command)
{
    case "version":
        Console.WriteLine($"shiva-rescue {version}");
        return ExitCodes.Ok;
    case "help":
        view.Help(version);
        return ExitCodes.Ok;
}

Composition app;
try
{
    app = Composition.Build(options);
}
catch (UnauthorizedAccessException)
{
    // The serial-hash key is readable by root only (0400), so disk commands need sudo.
    Console.Error.WriteLine("This command needs administrator rights. Run it with sudo:");
    Console.Error.WriteLine("  sudo shiva-rescue " + string.Join(' ', args));
    return ExitCodes.Usage;
}
catch (Exception ex) when (ex is DirectoryNotFoundException or InvalidDataException or IOException)
{
    Console.Error.WriteLine("Configuration error: " + ex.Message);
    return ExitCodes.Usage;
}

switch (options.Command)
{
    case "environment":
        view.Environment(app, version);
        return ExitCodes.Ok;

    case "devices":
    {
        var inventory = await app.Platform.Storage.GetInventoryAsync(CancellationToken.None);
        view.Devices(inventory);
        return inventory.IsSupported ? ExitCodes.Ok : ExitCodes.NotCompleted;
    }

    case "workflow" when options.Positional.Count >= 2 && options.Positional[1] == "list":
        view.WorkflowList(app.Configuration.LoadWorkflows(), app.Engine.Registry);
        return ExitCodes.Ok;

    case "workflow" when options.Positional.Count >= 3 && options.Positional[1] == "validate":
    {
        var loaded = FindWorkflow(app, options.Positional[2]);
        var errors = loaded.Definition is null ? loaded.Errors : WorkflowValidator.Validate(loaded.Definition, app.Engine.Registry).Errors;
        view.Validation(loaded.Source, errors);
        return errors.Count == 0 ? ExitCodes.Ok : ExitCodes.NotCompleted;
    }

    case "workflow" when options.Positional.Count >= 3 && options.Positional[1] == "run":
        return await RunWorkflowAsync(app, options.Positional[2]);

    case "scan":
        return await RunWorkflowAsync(app, "full-diagnostics");

    default:
        Console.Error.WriteLine($"Unknown command '{string.Join(' ', options.Positional)}'. Run 'shiva-rescue help'.");
        return ExitCodes.Usage;
}

async Task<int> RunWorkflowAsync(Composition app, string workflowRef)
{
    var loaded = FindWorkflow(app, workflowRef);
    if (loaded.Definition is null)
    {
        view.Validation(loaded.Source, loaded.Errors);
        return ExitCodes.NotCompleted;
    }

    if (options.Job is not { } jobNumber || options.Consent is null)
    {
        Console.Error.WriteLine("A workflow reads from the customer's device and needs a job and recorded consent:");
        Console.Error.WriteLine("  --job SC-2026-0142 --consent signed-intake-form   [--customer CUST-001] [--allow-copy]");
        return ExitCodes.Usage;
    }

    var now = DateTimeOffset.UtcNow;
    var job = new RepairJob(jobNumber, options.Customer, now);
    job.RecordConsent(new ConsentRecord(ConsentScope.Diagnose, options.Customer, options.Consent, now, now.AddHours(24)));
    if (options.AllowCopy)
    {
        job.RecordConsent(new ConsentRecord(ConsentScope.CopyData, options.Customer, options.Consent, now, now.AddHours(24)));
    }

    job.Advance(now); // Intake → Diagnose, which requires the consent recorded above.
    app.Scope.Begin(job);

    var reportsDir = Path.Combine(options.ReportsDir ?? ConfigurationService.DefaultReportsDirectory(), jobNumber.Value);
    var auditLog = new JsonLinesAuditLog(Path.Combine(reportsDir, "audit.jsonl"));
    app.Audit.Target = auditLog;
    auditLog.Record(new ShivaRescue.Application.Abstractions.AuditEvent(now, "consent", "intake")
    {
        JobId = jobNumber.Value,
        Decision = $"Diagnose{(options.AllowCopy ? ", CopyData" : string.Empty)}",
        Detail = "method: " + options.Consent,
    });

    using var cancel = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true;
        cancel.Cancel();
    };

    view.Header(version, job, loaded.Definition, app);
    var context = new WorkflowContext(job, app.Platform, loaded.Definition);
    var run = await app.Engine.RunAsync(context, new Progress<StepProgress>(view.Step), cancel.Token);

    var report = new DiagnosticReport(jobNumber, $"{app.Host.Platform.ToString().ToLowerInvariant()}/shiva-rescue-{version}", run);
    view.Report(report);

    var reportFile = Path.Combine(reportsDir, $"{run.WorkflowId}-{run.StartedAt.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.json");
    await using (var file = File.Create(reportFile))
    {
        ReportJsonWriter.Write(report, file);
    }

    view.Saved(reportFile, auditLog.FilePath);

    return run.Outcome switch
    {
        WorkflowOutcome.Cancelled => ExitCodes.Cancelled,
        WorkflowOutcome.Invalid or WorkflowOutcome.Blocked or WorkflowOutcome.Stopped => ExitCodes.NotCompleted,
        WorkflowOutcome.Routed => ExitCodes.Attention,
        _ => report.WorstStatus == FindingStatus.Critical ? ExitCodes.Attention : ExitCodes.Ok,
    };
}

static LoadedWorkflow FindWorkflow(Composition app, string reference)
{
    if (reference.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && File.Exists(reference))
    {
        return WorkflowJsonLoader.LoadFile(reference);
    }

    return app.Configuration.LoadWorkflows().FirstOrDefault(w => w.Definition?.WorkflowId == reference)
        ?? new LoadedWorkflow(reference, null, [$"No workflow '{reference}' in {app.Configuration.WorkflowsDirectory}."]);
}
