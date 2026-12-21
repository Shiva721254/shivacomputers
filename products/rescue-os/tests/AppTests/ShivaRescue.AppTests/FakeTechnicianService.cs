using Avalonia;
using Avalonia.Headless;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Reporting;
using ShivaRescue.Application.Reporting.Pdf;
using ShivaRescue.Application.Workflows;
using ShivaRescue.Domain;
using ShivaRescue.Hosting;

[assembly: AvaloniaTestApplication(typeof(ShivaRescue.AppTests.TestAppBuilder))]

namespace ShivaRescue.AppTests;

/// <summary>Headless Avalonia with real Skia rendering, so tests can capture what the technician would see.</summary>
public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App.App>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

/// <summary>Stands in for the engine: returns a fixed report and records what the view model asked for.</summary>
internal sealed class FakeTechnicianService(bool reportProgress = false, IReadOnlyList<Finding>? findings = null) : ITechnicianService
{
    public List<DiagnosticJobRequest> Requests { get; } = [];

    public List<ReportLanguage> SavedPdfs { get; } = [];

    public TechnicianHostInfo Info { get; } = new("0.3.0", "Shiva Rescue OS live system (test)", IsPrivileged: true, EnforcesReadOnlyDisks: true, DevelopmentKey: false, HasAdapters: true);

    public Task<DiagnosticJobResult> RunDiagnosticsAsync(DiagnosticJobRequest request, IProgress<StepProgress>? progress, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        if (reportProgress)
        {
            progress?.Report(new StepProgress(1, 2, "detect", "DetectEnvironment", null, TimeSpan.Zero));
        }

        return Task.FromResult(new DiagnosticJobResult(Report(request.Job, findings), "/reports/" + request.Job.Value, "/reports/report.json", "/reports/audit.jsonl"));
    }

    public List<JobSummary> Jobs { get; } = [];

    public IReadOnlyList<JobSummary> RecentJobs(int limit) => [.. Jobs.Take(limit)];

    public string SavePdf(DiagnosticJobResult result, ReportLanguage language)
    {
        SavedPdfs.Add(language);
        return $"/reports/{result.Report.JobNumber.Value}/full-diagnostics-{ReportTexts.For(language).Code}.pdf";
    }

    public static DiagnosticReport Report(JobNumber job, IReadOnlyList<Finding>? findings = null)
    {
        findings ??=
        [
            new("storage.health", FindingStatus.Critical, "8 pending sectors and 12 reallocated sectors", "sda"),
            new("hardware.battery", FindingStatus.Degraded, "Battery holds 58 % of its design capacity"),
            new("hardware.cpu", FindingStatus.Pass, "Intel Core i5-8250U, 4 cores"),
            new("storage.write-protection", FindingStatus.Pass, "Read-only at kernel level", "sda"),
        ];
        Remediation[] remediation = [new("image-failing-disk", SafetyClass.CopyOut, "Image this disk to encrypted technician storage before any repair.", "sda")];
        var run = new WorkflowRun("full-diagnostics", "1.0.0", WorkflowOutcome.Completed, [], findings, remediation);
        return new DiagnosticReport(job, "linuxrescue/shiva-rescue-0.3.0", run) { CustomerReference = "CUST-001" };
    }
}
