using System.Text.Json;
using Microsoft.Data.Sqlite;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Reporting.Pdf;
using ShivaRescue.Domain;
using ShivaRescue.Hosting;

namespace ShivaRescue.IntegrationTests;

/// <summary>
/// The shared job lifecycle on the machine running the tests, with the shipped configuration: the same path the
/// CLI and the technician app take (consent → audit log → guarded engine → JSON report → customer PDF).
/// </summary>
public sealed class SessionTests : IDisposable
{
    private readonly string _work = Directory.CreateTempSubdirectory("shiva-session-").FullName;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_work, recursive: true);
    }

    [Fact]
    public async Task A_job_records_consent_runs_and_stores_json_audit_and_both_pdfs()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var service = new TechnicianService(RescueHost.Build(new HostOptions(ConfigurationCopy())), "0.0.0-test");
        var result = await service.RunDiagnosticsAsync(Request(), progress: null, CancellationToken.None);
        var dutch = service.SavePdf(result, ReportLanguage.Dutch);
        var english = service.SavePdf(result, ReportLanguage.English);

        Assert.Equal(Path.Combine(_work, "reports", "SC-2026-9002"), result.ReportsDirectory);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(result.JsonReportPath));
        Assert.Equal("SC-2026-9002", json.RootElement.GetProperty("jobId").GetString());
        Assert.EndsWith("-nl.pdf", dutch, StringComparison.Ordinal);
        Assert.StartsWith("%PDF-1.4", await File.ReadAllTextAsync(english), StringComparison.Ordinal);
        AssertAudited(await File.ReadAllLinesAsync(result.AuditLogPath));
        AssertSavedInJobDatabase(result);
    }

    [Fact]
    public async Task A_second_diagnosis_joins_the_job_and_another_customer_is_refused()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var host = RescueHost.Build(new HostOptions(ConfigurationCopy()));
        var service = new TechnicianService(host, "0.0.0-test");
        await service.RunDiagnosticsAsync(Request(), progress: null, CancellationToken.None);
        await service.RunDiagnosticsAsync(Request(), progress: null, CancellationToken.None);
        var session = new DiagnosticSession(host, "0.0.0-test");

        Assert.Throws<JobConflictException>(() => session.Start(Request() with { Customer = "OTHER" }));
        var details = session.FindJob(JobNumber.Create(2026, 9002), Path.Combine(_work, "reports"))!;
        Assert.Equal(("TEST", 2, 2), (details.Summary.CustomerReference, details.Runs.Count, details.Consents.Count));
    }

    private void AssertSavedInJobDatabase(DiagnosticJobResult result)
    {
        var host = RescueHost.Build(new HostOptions(ConfigurationCopy()));
        var details = new DiagnosticSession(host, "0.0.0-test").FindJob(JobNumber.Create(2026, 9002), Path.Combine(_work, "reports"))!;
        var run = Assert.Single(details.Runs);
        Assert.Equal((result.JsonReportPath, "full-diagnostics"), (run.ReportPath, run.WorkflowId));
        Assert.Equal(["customer-pdf-nl", "customer-pdf-en"], details.Documents.Select(d => d.Kind));
        Assert.True(File.Exists(Path.Combine(_work, "reports", "shiva-jobs.db")));
    }

    private static void AssertAudited(string[] audit)
    {
        Assert.Contains(audit, line => line.Contains("\"consent\"", StringComparison.Ordinal) && line.Contains("signed-intake-form", StringComparison.Ordinal));
        Assert.Contains(audit, line => line.Contains("\"command\"", StringComparison.Ordinal) && line.Contains("lsblk", StringComparison.Ordinal));
        Assert.Equal(2, audit.Count(line => line.Contains("customer-pdf", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_host_on_a_development_machine_says_disks_are_not_enforced_read_only()
    {
        if (!OperatingSystem.IsLinux() || File.Exists("/etc/shiva-rescue/build-info") || Directory.Exists("/run/live/medium"))
        {
            return;
        }

        var info = new TechnicianService(RescueHost.Build(new HostOptions(ConfigurationCopy())), "0.0.0-test").Info;

        Assert.False(info.EnforcesReadOnlyDisks);
        Assert.True(info.HasAdapters);
    }

    [Fact]
    public void A_missing_consent_method_is_refused_before_anything_runs()
    {
        var session = new DiagnosticSession(RescueHost.Build(new HostOptions(ConfigurationCopy())), "0.0.0-test");

        Assert.Throws<ArgumentException>(() => session.Start(Request() with { ConsentMethod = " " }));
        Assert.False(Directory.Exists(Path.Combine(_work, "reports")));
    }

    [Fact]
    public void Prune_dry_run_and_apply_remove_only_expired_jobs_and_folders()
    {
        var reports = Path.Combine(_work, "reports");
        var host = RescueHost.Build(new HostOptions(ConfigurationCopy()));
        var oldSession = new DiagnosticSession(host, "0.0.0-test", new FixedTime(new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero)));
        var newSession = new DiagnosticSession(host, "0.0.0-test", new FixedTime(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero)));
        var oldJob = oldSession.Start(new DiagnosticJobRequest(JobNumber.Create(2026, 1), "OLD", "signed-intake-form", ReportsRoot: reports));
        var newJob = newSession.Start(new DiagnosticJobRequest(JobNumber.Create(2026, 2), "NEW", "signed-intake-form", ReportsRoot: reports));

        var preview = newSession.PruneJobs(olderThanDays: 90, dryRun: true, reportsRoot: reports);
        Assert.Equal([oldJob.Job.Number], preview.Jobs);
        Assert.Equal(0, preview.DirectoriesRemoved);
        Assert.True(Directory.Exists(oldJob.ReportsDirectory));

        var applied = newSession.PruneJobs(olderThanDays: 90, dryRun: false, reportsRoot: reports);
        Assert.Equal([oldJob.Job.Number], applied.Jobs);
        Assert.Equal(1, applied.DirectoriesRemoved);
        Assert.False(Directory.Exists(oldJob.ReportsDirectory));
        Assert.True(Directory.Exists(newJob.ReportsDirectory));
    }

    private sealed class FixedTime(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private DiagnosticJobRequest Request() =>
        new(JobNumber.Create(2026, 9002), "TEST", "signed-intake-form", ReportsRoot: Path.Combine(_work, "reports"));

    /// <summary>The shipped tool manifest and workflows, in the layout the published tool uses.</summary>
    private string ConfigurationCopy()
    {
        var config = Directory.CreateDirectory(Path.Combine(_work, "Configuration"));
        var workflows = config.CreateSubdirectory("workflows");
        File.Copy(Repo.Path("configuration", "tool-manifest.json"), Path.Combine(config.FullName, "tool-manifest.json"), overwrite: true);
        foreach (var file in Directory.GetFiles(Repo.Path("workflows"), "*.json"))
        {
            File.Copy(file, Path.Combine(workflows.FullName, Path.GetFileName(file)), overwrite: true);
        }

        return config.FullName;
    }
}
