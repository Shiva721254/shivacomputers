using System.Globalization;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Reporting;
using ShivaRescue.Application.Rules;
using ShivaRescue.Application.Security;
using ShivaRescue.Application.Workflows;
using ShivaRescue.Domain;
using ShivaRescue.Hosting;
using ShivaRescue.Infrastructure.Workflows;

namespace ShivaRescue.CLI;

/// <summary>Terminal output for technicians. Everything shown passes through the redactor.</summary>
internal sealed class ConsoleView(TextWriter output, bool useColor)
{
    private const string Reset = "\e[0m";
    private const string Bold = "\e[1m";
    private const string Dim = "\e[2m";

    public void Help(string version) => output.WriteLine($"""
        Shiva Rescue OS technician tool {version}

        Usage:
          shiva-rescue scan --job SC-2026-0142 --consent signed-intake-form [--customer CUST-001] [--pdf nl|en]
              Run the full read-only diagnostics workflow. Exit code 2 = critical finding.
              --pdf also writes the customer PDF report in Dutch (nl) or English (en).
          shiva-rescue workflow list
          shiva-rescue workflow validate <workflow-id | file.json>
          shiva-rescue workflow run <workflow-id> --job ... --consent ... [--allow-copy]
          shiva-rescue jobs             Recent jobs from the job database (in the reports folder).
          shiva-rescue jobs show <job>  Consents, runs and documents of one job.
          shiva-rescue jobs prune --older-than <days> [--dry-run]
                                        Remove jobs and report folders older than <days> (AVG/GDPR retention).
          shiva-rescue devices          List disks (device metadata only; no job needed).
          shiva-rescue environment      Show the detected host and adapter set.
          shiva-rescue version | help

        Options:
          --reports <dir>   Where reports and the audit log go (default: SHIVA_REPORTS_DIR, the vault, or ./reports)
          --config <dir>    Configuration folder with tool-manifest.json and workflows/
          --no-color        Plain output

        Every workflow needs a job number and recorded customer consent. Nothing in this release writes to a
        customer disk; actions that would are reported as not available.
        """);

    public void Environment(RescueHost app, string version)
    {
        output.WriteLine($"{Style(Bold)}shiva-rescue {version}{Style(Reset)}");
        output.WriteLine($"Host:           {app.Host.Platform} · {app.Host.Description}");
        output.WriteLine($"Privileges:     {(app.Host.IsPrivileged ? "administrator" : "standard user")}");
        output.WriteLine($"Adapters:       {app.AdapterSet}");
        output.WriteLine($"Configuration:  {app.Configuration.Root}");
        output.WriteLine($"Serial hashing: {(app.DevelopmentKey ? Color("33", "development key (install /etc/shiva-rescue/hash.key)") : "installation key")}");
    }

    public void Header(string version, RepairJob job, WorkflowDefinition workflow, RescueHost app)
    {
        output.WriteLine($"{Style(Bold)}Shiva Rescue OS · {workflow.Name}{Style(Reset)} {Style(Dim)}v{version} · workflow {workflow.WorkflowId} {workflow.Version} · job {job.Number}{Style(Reset)}");
        output.WriteLine($"{Style(Dim)}Host: {app.Host.Platform} · {app.AdapterSet}{Style(Reset)}");
        if (!app.Host.IsPrivileged)
        {
            output.WriteLine(Color("33", "Not running as administrator: drive health and the OEM key check will be limited."));
        }

        if (app.DevelopmentKey)
        {
            output.WriteLine(Color("33", "Using the development serial-hash key. Install /etc/shiva-rescue/hash.key for production."));
        }

        output.WriteLine();
    }

    public void Step(StepProgress p)
    {
        if (p.Result is null)
        {
            return;
        }

        var (code, label) = p.Result.Outcome switch
        {
            OperationOutcome.Succeeded => ("32", "succeeded"),
            OperationOutcome.Unsupported or OperationOutcome.Unavailable => ("33", p.Result.Outcome.ToString().ToLowerInvariant()),
            OperationOutcome.Blocked => ("33", "blocked"),
            _ => ("31", p.Result.Outcome.ToString().ToLowerInvariant()),
        };
        var detail = p.Result.Detail is null ? string.Empty : $"  {Style(Dim)}{Redactor.Scrub(p.Result.Detail)}{Style(Reset)}";
        output.WriteLine($"{Style(Dim)}[{p.Index}/{p.Total}]{Style(Reset)} {p.Action,-26} {Color(code, label.PadRight(11))} {Style(Dim)}{p.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s{Style(Reset)}{detail}");
    }

    public void Report(DiagnosticReport report)
    {
        var run = report.Run;
        if (run.Findings.Count > 0)
        {
            output.WriteLine();
            output.WriteLine($"{Style(Bold)}{"STATUS",-10} {"CHECK",-24} {"TARGET",-12} SUMMARY{Style(Reset)}");
            foreach (var f in run.Findings)
            {
                output.WriteLine($"{Tag(f.Status)} {f.Check,-24} {Truncate(f.Target ?? "-", 12),-12} {Redactor.Scrub(f.Summary)}");
            }
        }

        if (run.Remediation.Count > 0)
        {
            output.WriteLine();
            output.WriteLine($"{Style(Bold)}Recommended next steps{Style(Reset)}");
            var n = 1;
            foreach (var r in run.Remediation)
            {
                var target = r.Target is null ? string.Empty : $" [{r.Target}]";
                output.WriteLine($"  {n++}. ({ReportJsonWriter.SafetyClassCode(r.SafetyClass)}){target} {Redactor.Scrub(r.Text)}");
            }
        }

        output.WriteLine();
        var outcome = run.Outcome switch
        {
            WorkflowOutcome.Completed => Color("32", "completed"),
            WorkflowOutcome.Routed => Color("33", "routed to " + run.RoutedTo),
            _ => Color("31", run.Outcome.ToString().ToLowerInvariant()),
        };
        output.WriteLine($"Workflow {outcome}{(run.Detail is null || run.Outcome == WorkflowOutcome.Routed ? string.Empty : ": " + Redactor.Scrub(run.Detail))}");
        var seconds = (run.CompletedAt - run.StartedAt).TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);
        output.WriteLine($"{Style(Dim)}{run.Findings.Count} findings · {run.Steps.Count} steps · {seconds} s · worst status: {ReportJsonWriter.Name(report.WorstStatus)}{Style(Reset)}");
    }

    public void Jobs(IReadOnlyList<JobSummary> jobs)
    {
        if (jobs.Count == 0)
        {
            output.WriteLine("No jobs yet.");
            return;
        }

        output.WriteLine($"{Style(Bold)}{"JOB",-13} {"CUSTOMER",-14} {"STAGE",-9} {"RUNS",4}  {"LAST RESULT",-12} UPDATED (UTC){Style(Reset)}");
        foreach (var j in jobs)
        {
            var last = j.LastHeadline is { } status ? ReportJsonWriter.Name(status) : "-";
            output.WriteLine($"{j.Job.Value,-13} {Truncate(j.CustomerReference, 14),-14} {j.Stage,-9} {j.Runs,4}  {last,-12} {UtcText(j.UpdatedAt)}");
        }
    }

    public void Job(JobDetails details)
    {
        var s = details.Summary;
        output.WriteLine($"{Style(Bold)}Job {s.Job}{Style(Reset)} · customer {s.CustomerReference} · stage {s.Stage} · created {UtcText(s.CreatedAt)}");
        output.WriteLine($"{Style(Bold)}Consents{Style(Reset)}");
        foreach (var c in details.Consents)
        {
            output.WriteLine($"  {c.Scope,-10} {c.Method} · {UtcText(c.GrantedAt)}{(c.ExpiresAt is { } e ? " → " + UtcText(e) : string.Empty)}");
        }

        output.WriteLine($"{Style(Bold)}Runs{Style(Reset)}");
        foreach (var r in details.Runs)
        {
            output.WriteLine($"  {UtcText(r.StartedAt)}  {r.WorkflowId} {r.WorkflowVersion}  {r.Outcome}  headline {ReportJsonWriter.Name(r.HeadlineStatus)}  {r.Findings} findings  {r.ReportPath}");
        }

        output.WriteLine($"{Style(Bold)}Documents{Style(Reset)}");
        foreach (var d in details.Documents)
        {
            output.WriteLine($"  {UtcText(d.CreatedAt)}  {d.Kind,-16} {d.Path}");
        }
    }

    public void PruneResult(JobPruneResult result)
    {
        var verb = result.DryRun ? "Would prune" : "Pruned";
        output.WriteLine($"{verb} {result.Jobs.Count} job(s) updated before {UtcText(result.CutoffUtc)} UTC (report folders removed: {result.DirectoriesRemoved}).");
        foreach (var job in result.Jobs)
        {
            output.WriteLine($"  - {job.Value}");
        }
    }

    private static string UtcText(DateTimeOffset at) => at.ToUniversalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    public void Saved(string report, string audit)
    {
        output.WriteLine($"Report:    {report}");
        output.WriteLine($"Audit log: {audit}");
    }

    public void WorkflowList(IReadOnlyList<LoadedWorkflow> workflows, ActionRegistry registry)
    {
        output.WriteLine($"{Style(Bold)}{"WORKFLOW",-26} {"VERSION",-8} {"STATUS",-14} NAME{Style(Reset)}");
        foreach (var w in workflows)
        {
            if (w.Definition is null)
            {
                output.WriteLine($"{Path.GetFileName(w.Source),-26} {"-",-8} {Color("31", "unreadable".PadRight(14))} {(w.Errors.Count > 0 ? w.Errors[0] : string.Empty)}");
                continue;
            }

            var validation = WorkflowValidator.Validate(w.Definition, registry);
            var status = validation.IsValid ? Color("32", "ready".PadRight(14)) : Color("33", "not available".PadRight(14));
            output.WriteLine($"{w.Definition.WorkflowId,-26} {w.Definition.Version,-8} {status} {w.Definition.Name}");
        }
    }

    public void Validation(string source, IReadOnlyList<string> errors)
    {
        if (errors.Count == 0)
        {
            output.WriteLine($"{Color("32", "Valid")}: {source}");
            return;
        }

        output.WriteLine($"{Color("31", "Not valid")}: {source}");
        foreach (var error in errors)
        {
            output.WriteLine("  - " + error);
        }
    }

    public void Devices(CapabilityResult<IReadOnlyList<StorageDevice>> inventory)
    {
        if (!inventory.IsSupported)
        {
            output.WriteLine($"{Color("33", inventory.Status.ToString())}: {inventory.Reason}");
            return;
        }

        output.WriteLine($"{Style(Bold)}{"DEVICE",-14} {"SIZE",-9} {"BUS",-6} {"TABLE",-6} {"RO",-3} MODEL{Style(Reset)}");
        foreach (var disk in inventory.Value!)
        {
            var role = disk.IsRescueMedium ? Color("36", " [rescue/technician drive]") : string.Empty;
            output.WriteLine($"{disk.Path,-14} {StorageRules.FormatSize(disk.SizeBytes),-9} {disk.Transport ?? "-",-6} {disk.PartitionTable ?? "-",-6} {(disk.ReadOnly ? "yes" : "no"),-3} {disk.Model ?? "-"}{role}");
            foreach (var part in disk.Partitions)
            {
                var enc = part.Encryption == VolumeEncryption.None ? string.Empty : $" [{part.Encryption}]";
                output.WriteLine($"  {part.Name,-12} {StorageRules.FormatSize(part.SizeBytes),-9} {part.FileSystem ?? "-",-6} {"",-6} {(part.ReadOnly ? "yes" : "no"),-3} {part.Label}{enc}");
            }
        }
    }

    private string Tag(FindingStatus status)
    {
        var (code, text) = status switch
        {
            FindingStatus.Pass => ("32", "PASS"),
            FindingStatus.Info => ("34", "INFO"),
            FindingStatus.Detected => ("36", "DETECTED"),
            FindingStatus.Degraded => ("33", "DEGRADED"),
            FindingStatus.Repair => ("33", "REPAIR"),
            FindingStatus.Critical => ("31;1", "CRITICAL"),
            _ => ("35", "ERROR"),
        };
        return Color(code, text.PadRight(10));
    }

    private string Color(string code, string text) => useColor ? $"\e[{code}m{text}{Reset}" : text;

    private string Style(string code) => useColor ? code : string.Empty;

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}
