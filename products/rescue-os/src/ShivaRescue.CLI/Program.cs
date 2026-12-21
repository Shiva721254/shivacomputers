using System.Reflection;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Workflows;
using ShivaRescue.CLI;
using ShivaRescue.Domain;
using ShivaRescue.Hosting;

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

RescueHost app;
try
{
    app = RescueHost.Build(new HostOptions(options.ConfigDir, options.Root));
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
        var loaded = app.FindWorkflow(options.Positional[2]);
        var errors = loaded.Definition is null ? loaded.Errors : WorkflowValidator.Validate(loaded.Definition, app.Engine.Registry).Errors;
        view.Validation(loaded.Source, errors);
        return errors.Count == 0 ? ExitCodes.Ok : ExitCodes.NotCompleted;
    }

    case "workflow" when options.Positional.Count >= 3 && options.Positional[1] == "run":
        return await RunWorkflowAsync(app, options.Positional[2]);

    case "scan":
        return await RunWorkflowAsync(app, "full-diagnostics");

    case "jobs" when options.Positional.Count >= 3 && options.Positional[1] == "show":
        return ShowJob(app, options.Positional[2]);

    case "jobs" when options.Positional.Count == 2 && options.Positional[1] == "prune":
        return PruneJobs(app);

    case "jobs" when options.Positional.Count == 1:
        view.Jobs(new DiagnosticSession(app, version).RecentJobs(options.ReportsDir));
        return ExitCodes.Ok;

    default:
        Console.Error.WriteLine($"Unknown command '{string.Join(' ', options.Positional)}'. Run 'shiva-rescue help'.");
        return ExitCodes.Usage;
}

async Task<int> RunWorkflowAsync(RescueHost app, string workflowRef)
{
    var loaded = app.FindWorkflow(workflowRef);
    if (loaded.Definition is null)
    {
        view.Validation(loaded.Source, loaded.Errors);
        return ExitCodes.NotCompleted;
    }

    if (options.Job is not { } jobNumber || options.Consent is null)
    {
        Console.Error.WriteLine("A workflow reads from the customer's device and needs a job and recorded consent:");
        Console.Error.WriteLine("  --job SC-2026-0142 --consent signed-intake-form   [--customer CUST-001] [--allow-copy] [--pdf nl|en]");
        return ExitCodes.Usage;
    }

    // The same job lifecycle as the technician app: consent, audit log, guarded engine, stored report.
    var session = new DiagnosticSession(app, version);
    PreparedJob prepared;
    try
    {
        prepared = session.Start(new DiagnosticJobRequest(jobNumber, options.Customer, options.Consent, options.AllowCopy, options.ReportsDir));
    }
    catch (JobConflictException ex)
    {
        Console.Error.WriteLine("Error: " + ex.Message);
        return ExitCodes.Usage;
    }

    using var cancel = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) =>
    {
        e.Cancel = true;
        cancel.Cancel();
    };

    view.Header(version, prepared.Job, loaded.Definition, app);
    var result = await session.RunAsync(prepared, loaded.Definition, new Progress<StepProgress>(view.Step), cancel.Token);
    view.Report(result.Report);
    view.Saved(result.JsonReportPath, result.AuditLogPath);
    if (options.Pdf is { } language)
    {
        Console.WriteLine($"PDF:       {session.SavePdf(result, language)}");
    }

    return result.Report.Run.Outcome switch
    {
        WorkflowOutcome.Cancelled => ExitCodes.Cancelled,
        WorkflowOutcome.Invalid or WorkflowOutcome.Blocked or WorkflowOutcome.Stopped => ExitCodes.NotCompleted,
        WorkflowOutcome.Routed => ExitCodes.Attention,
        _ => result.Report.WorstStatus == FindingStatus.Critical ? ExitCodes.Attention : ExitCodes.Ok,
    };
}

int ShowJob(RescueHost app, string reference)
{
    if (!JobNumber.TryParse(reference, out var job))
    {
        Console.Error.WriteLine($"Job number must look like SC-2026-0142, got '{reference}'.");
        return ExitCodes.Usage;
    }

    var details = new DiagnosticSession(app, version).FindJob(job, options.ReportsDir);
    if (details is null)
    {
        Console.Error.WriteLine($"No job {job} in the job database.");
        return ExitCodes.NotCompleted;
    }

    view.Job(details);
    return ExitCodes.Ok;
}

int PruneJobs(RescueHost app)
{
    if (options.OlderThanDays is not { } days)
    {
        Console.Error.WriteLine("Specify retention age: jobs prune --older-than <days> [--dry-run]");
        return ExitCodes.Usage;
    }

    var result = new DiagnosticSession(app, version).PruneJobs(days, options.DryRun, options.ReportsDir);
    view.PruneResult(result);
    return ExitCodes.Ok;
}
