using System.Globalization;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Reporting;
using ShivaRescue.Application.Reporting.Pdf;
using ShivaRescue.Application.Workflows;
using ShivaRescue.Domain;
using ShivaRescue.Infrastructure.Audit;
using ShivaRescue.Infrastructure.Configuration;
using ShivaRescue.Infrastructure.Jobs;

namespace ShivaRescue.Hosting;

/// <summary>What a technician enters at intake before any workflow may read from the customer's device.</summary>
/// <param name="Job">The repair job number, for example <c>SC-2026-0142</c>.</param>
/// <param name="Customer">Customer reference; never a name or e-mail address.</param>
/// <param name="ConsentMethod">How consent was recorded, for example <c>signed-intake-form</c>.</param>
/// <param name="AllowCopy">Also record consent to copy data to technician storage.</param>
/// <param name="ReportsRoot">Folder for job folders; null = the default (vault, SHIVA_REPORTS_DIR or ./reports).</param>
public sealed record DiagnosticJobRequest(JobNumber Job, string Customer, string ConsentMethod, bool AllowCopy = false, string? ReportsRoot = null);

/// <summary>A job that has recorded consent and is ready to run; its audit log is open.</summary>
public sealed record PreparedJob(RepairJob Job, string ReportsDirectory, string AuditLogPath);

/// <summary>The stored outcome of one workflow run.</summary>
public sealed record DiagnosticJobResult(DiagnosticReport Report, string ReportsDirectory, string JsonReportPath, string AuditLogPath);

/// <summary>
/// The job lifecycle shared by every host: record consent, open the job's audit log, run the workflow
/// through the guarded engine, and store the JSON report (and, on request, the customer PDF).
/// No host builds its own executor or bypasses consent: the CLI and the technician app both come here.
/// </summary>
/// <param name="openStore">Opens the job database for a reports folder; default: SQLite file in that folder.</param>
public sealed class DiagnosticSession(RescueHost host, string version, TimeProvider? time = null, Func<string, IJobStore>? openStore = null)
{
    private static readonly TimeSpan ConsentLifetime = TimeSpan.FromHours(24);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Func<string, IJobStore> _openStore = openStore ?? SqliteJobStore.Open;

    public RescueHost Host => host;

    /// <summary>
    /// Records consent, saves the job in the job database, moves it to Diagnose and points the audit log at the
    /// job's folder. A job number that belongs to another customer is refused before anything is written.
    /// </summary>
    /// <exception cref="JobConflictException">The job number is already used for another customer reference.</exception>
    public PreparedJob Start(DiagnosticJobRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ConsentMethod);
        var now = _time.GetUtcNow();
        var reportsRoot = request.ReportsRoot ?? ConfigurationService.DefaultReportsDirectory();
        var job = CreateJobWithConsent(request, now);
        _openStore(reportsRoot).SaveJob(job, now);
        host.Scope.Begin(job);
        var reportsDirectory = Path.Combine(reportsRoot, request.Job.Value);
        var auditLog = new JsonLinesAuditLog(Path.Combine(reportsDirectory, "audit.jsonl"));
        host.Audit.Target = auditLog;
        auditLog.Record(ConsentEvent(request, now));
        return new PreparedJob(job, reportsDirectory, auditLog.FilePath);
    }

    /// <summary>Runs the workflow and writes the versioned JSON report next to the audit log.</summary>
    public async Task<DiagnosticJobResult> RunAsync(PreparedJob prepared, WorkflowDefinition workflow, IProgress<StepProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        var context = new WorkflowContext(prepared.Job, host.Platform, workflow);
        var run = await host.Engine.RunAsync(context, progress, cancellationToken);
        var report = new DiagnosticReport(prepared.Job.Number, EnvironmentLabel(), run) { CustomerReference = prepared.Job.CustomerReference };
        var jsonPath = Path.Combine(prepared.ReportsDirectory, $"{run.WorkflowId}-{Stamp(run.StartedAt)}.json");
        await using (var file = File.Create(jsonPath))
        {
            ReportJsonWriter.Write(report, file);
        }

        RecordRun(prepared, report, jsonPath);
        return new DiagnosticJobResult(report, prepared.ReportsDirectory, jsonPath, prepared.AuditLogPath);
    }

    /// <summary>The most recently updated jobs in a reports folder (default folder when null).</summary>
    public IReadOnlyList<JobSummary> RecentJobs(string? reportsRoot = null, int limit = 20) =>
        _openStore(reportsRoot ?? ConfigurationService.DefaultReportsDirectory()).Recent(limit);

    public JobDetails? FindJob(JobNumber job, string? reportsRoot = null) =>
        _openStore(reportsRoot ?? ConfigurationService.DefaultReportsDirectory()).Details(job);

    /// <summary>Prunes jobs updated more than <paramref name="olderThanDays"/> days ago from the job DB and reports folder.</summary>
    public JobPruneResult PruneJobs(int olderThanDays, bool dryRun = false, string? reportsRoot = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(olderThanDays, 1);
        var root = Path.GetFullPath(reportsRoot ?? ConfigurationService.DefaultReportsDirectory());
        var cutoff = _time.GetUtcNow().AddDays(-olderThanDays);
        var store = _openStore(root);
        if (dryRun)
        {
            return new JobPruneResult(cutoff, true, store.ExpiredBefore(cutoff), 0);
        }

        var deleted = store.DeleteExpiredBefore(cutoff);
        var removedDirs = RemoveJobDirectories(root, deleted);
        return new JobPruneResult(cutoff, false, deleted, removedDirs);
    }

    private static int RemoveJobDirectories(string root, IReadOnlyList<JobNumber> jobs)
    {
        var prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var removed = 0;
        foreach (var job in jobs)
        {
            var candidate = Path.GetFullPath(Path.Combine(root, job.Value));
            if (candidate.StartsWith(prefix, StringComparison.Ordinal) && Directory.Exists(candidate))
            {
                Directory.Delete(candidate, recursive: true);
                removed++;
            }
        }

        return removed;
    }

    /// <summary>Writes the customer PDF in the chosen language next to the JSON report and audits it.</summary>
    public string SavePdf(DiagnosticJobResult result, ReportLanguage language)
    {
        ArgumentNullException.ThrowIfNull(result);
        var run = result.Report.Run;
        var code = ReportTexts.For(language).Code;
        var path = Path.Combine(result.ReportsDirectory, $"{run.WorkflowId}-{Stamp(run.StartedAt)}-{code}.pdf");
        var now = _time.GetUtcNow();
        using (var file = File.Create(path))
        {
            CustomerReportPdf.Write(result.Report, language, now, file);
        }

        host.Audit.Record(new AuditEvent(now, "report", "customer-pdf") { JobId = result.Report.JobNumber.Value, Detail = Path.GetFileName(path) });
        StoreFor(result.ReportsDirectory).AddDocument(result.Report.JobNumber, new JobDocument("customer-pdf-" + code, path, now));
        return path;
    }

    private void RecordRun(PreparedJob prepared, DiagnosticReport report, string jsonPath)
    {
        var run = report.Run;
        var record = new JobRun(run.WorkflowId, run.Version, ReportJsonWriter.Name(run.Outcome), report.WorstStatus, CustomerReportPdf.HeadlineStatus(report), run.StartedAt, run.CompletedAt, run.Findings.Count, jsonPath);
        var store = StoreFor(prepared.ReportsDirectory);
        var now = _time.GetUtcNow();
        store.SaveJob(prepared.Job, now);
        store.AddRun(prepared.Job.Number, record, now);
    }

    /// <summary>The job database lives in the reports root, the parent of every job folder.</summary>
    private IJobStore StoreFor(string jobDirectory) => _openStore(Path.GetDirectoryName(Path.GetFullPath(jobDirectory))!);

    private string EnvironmentLabel() => $"{host.Host.Platform.ToString().ToLowerInvariant()}/shiva-rescue-{version}";

    private static RepairJob CreateJobWithConsent(DiagnosticJobRequest request, DateTimeOffset now)
    {
        var job = new RepairJob(request.Job, request.Customer, now);
        job.RecordConsent(new ConsentRecord(ConsentScope.Diagnose, request.Customer, request.ConsentMethod, now, now + ConsentLifetime));
        if (request.AllowCopy)
        {
            job.RecordConsent(new ConsentRecord(ConsentScope.CopyData, request.Customer, request.ConsentMethod, now, now + ConsentLifetime));
        }

        job.Advance(now); // Intake → Diagnose, which requires the consent recorded above.
        return job;
    }

    private static AuditEvent ConsentEvent(DiagnosticJobRequest request, DateTimeOffset now) => new(now, "consent", "intake")
    {
        JobId = request.Job.Value,
        Decision = request.AllowCopy ? "Diagnose, CopyData" : "Diagnose",
        Detail = "method: " + request.ConsentMethod,
    };

    private static string Stamp(DateTimeOffset at) => at.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
}
