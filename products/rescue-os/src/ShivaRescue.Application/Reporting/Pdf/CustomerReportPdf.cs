using System.Globalization;
using ShivaRescue.Application.Security;
using ShivaRescue.Application.Workflows;
using ShivaRescue.Domain;

namespace ShivaRescue.Application.Reporting.Pdf;

/// <summary>
/// The customer PDF report (action <c>GenerateRepairReport</c>, Release 1) in English or Dutch.
/// It is built from the same <see cref="DiagnosticReport"/> as the JSON report, so both always agree.
/// Every text from the engine passes through <see cref="Redactor"/>; technician-only items (the test
/// environment, the guard's own status, routing and guard instructions) are left out because they mean nothing to a customer.
/// </summary>
public static class CustomerReportPdf
{
    private const string Business = "Shiva Computers";
    private const string Website = "shivacomputers.nl";
    private const double LabelWidth = 130;
    private static readonly double[] FindingColumns = [125, 118, ReportStyle.ContentWidth - 243];

    /// <summary>
    /// Checks about the rescue tool or the shop, not the customer's device: the test environment, whether our
    /// read-only guard is active, and the address, DNS and internet results, which depend on the shop's network.
    /// A writable disk on a development host, or a shop network without DHCP, must not read as a fault to a customer.
    /// </summary>
    private static readonly HashSet<string> TechnicianOnlyChecks = new(StringComparer.Ordinal)
    {
        "environment.host", "storage.write-protection", "network.address", "network.dns", "network.internet",
    };

    public static void Write(DiagnosticReport report, ReportLanguage language, DateTimeOffset printedAt, Stream output)
    {
        ArgumentNullException.ThrowIfNull(report);
        var texts = ReportTexts.For(language);
        var flow = new ReportFlow();
        WriteHeader(flow, texts);
        WriteJobDetails(flow, report, texts);
        WriteSummary(flow, report, texts);
        WriteFindings(flow, report, texts);
        WriteAdvice(flow, report, texts);
        flow.Footers($"{Business} · {texts.JobLabel} {report.JobNumber.Value}", texts.PageLabel);
        flow.Document.Save(output, $"{texts.Title} {report.JobNumber.Value}", printedAt);
    }

    /// <summary>Customer-facing findings, most severe first; ties keep the engine's order.</summary>
    public static IReadOnlyList<Finding> CustomerFindings(DiagnosticReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return [.. report.Run.Findings.Where(f => !TechnicianOnlyChecks.Contains(f.Check)).OrderByDescending(f => Severity(f.Status))];
    }

    /// <summary>The most severe customer-facing status; checks that could not run do not count as a problem.</summary>
    public static FindingStatus CustomerWorstStatus(DiagnosticReport report) =>
        CustomerFindings(report).Where(f => f.Status != FindingStatus.Error).Select(f => f.Status).DefaultIfEmpty(FindingStatus.Pass).Max();

    /// <summary>
    /// The status the headline speaks for. A real problem (worn or worse) always leads. Otherwise, if any check could
    /// not run, or the workflow did not finish, the headline is <see cref="FindingStatus.Error"/> ("not every check
    /// could be completed"): a report must never say "no problems" about something it could not check.
    /// </summary>
    public static FindingStatus HeadlineStatus(DiagnosticReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var worst = CustomerWorstStatus(report);
        if (worst >= FindingStatus.Degraded)
        {
            return worst;
        }

        return IsIncomplete(report) ? FindingStatus.Error : worst;
    }

    /// <summary>True when a customer-visible check could not run, or the workflow stopped before the end.</summary>
    public static bool IsIncomplete(DiagnosticReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return report.Run.Outcome is not (WorkflowOutcome.Completed or WorkflowOutcome.Routed)
            || CustomerFindings(report).Any(f => f.Status == FindingStatus.Error);
    }

    /// <summary>Customer advice texts for the run's remediation, without duplicates and without technician-only steps.</summary>
    public static IReadOnlyList<string> CustomerAdvice(DiagnosticReport report, ReportTexts texts)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(texts);
        return [.. report.Run.Remediation.Select(r => texts.Advice.GetValueOrDefault(r.Id)).OfType<string>().Distinct(StringComparer.Ordinal)];
    }

    /// <summary>True only when every step that ran is a read-only (class R) action, so the statement is provable.</summary>
    public static bool OnlyReadActionsRan(WorkflowRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.Steps.All(s => ActionCatalog.Find(s.Action)?.SafetyClass == SafetyClass.Read);
    }

    public static PdfColor StatusColor(FindingStatus status) => status switch
    {
        FindingStatus.Pass => new PdfColor(0.13, 0.55, 0.27),
        FindingStatus.Info or FindingStatus.Detected => new PdfColor(0.26, 0.45, 0.65),
        FindingStatus.Degraded => new PdfColor(0.86, 0.6, 0.05),
        FindingStatus.Repair => new PdfColor(0.88, 0.38, 0.05),
        FindingStatus.Critical => new PdfColor(0.76, 0.1, 0.12),
        _ => new PdfColor(0.55, 0.57, 0.6),
    };

    private static void WriteHeader(ReportFlow flow, ReportTexts texts)
    {
        flow.Paragraph(Business, new TextStyle(PdfFont.Bold, 11, ReportStyle.Brand));
        flow.Space(4);
        flow.Paragraph(texts.Title, new TextStyle(PdfFont.Bold, 22, PdfColor.Black));
        flow.Space(3);
        flow.Paragraph($"{texts.Product} · {Website}", TextStyle.Small);
        flow.Space(8);
        flow.Rule();
    }

    private static void WriteJobDetails(ReportFlow flow, DiagnosticReport report, ReportTexts texts)
    {
        var run = report.Run;
        flow.KeyValues(
            [
                (texts.JobLabel, report.JobNumber.Value),
                (texts.CustomerLabel, Redactor.Scrub(CustomerReference(report))),
                (texts.DateLabel, run.StartedAt.ToUniversalTime().ToString(texts.DateFormat, CultureInfo.InvariantCulture)),
                (texts.WorkflowLabel, $"{run.WorkflowId} {run.Version}"),
                (texts.SystemLabel, Redactor.Scrub(report.Environment)),
            ],
            LabelWidth);
    }

    private static void WriteSummary(ReportFlow flow, DiagnosticReport report, ReportTexts texts)
    {
        flow.Heading(texts.SummaryHeading);
        var headline = HeadlineStatus(report);
        flow.Callout(texts.Verdicts[headline], TextStyle.Strong, StatusColor(headline));
        if (IsIncomplete(report))
        {
            flow.Paragraph(texts.NotCompletedStatement, TextStyle.Body);
        }

        if (OnlyReadActionsRan(report.Run))
        {
            flow.Paragraph(texts.ReadOnlyStatement, TextStyle.Body);
        }
    }

    private static void WriteFindings(ReportFlow flow, DiagnosticReport report, ReportTexts texts)
    {
        flow.Heading(texts.FindingsHeading);
        var findings = CustomerFindings(report);
        if (findings.Count == 0)
        {
            flow.Paragraph(texts.NoFindings, TextStyle.Body);
            return;
        }

        TableCell[] header = [ReportFlow.Cell(texts.ComponentColumn, TextStyle.Strong), ReportFlow.Cell(texts.StatusColumn, TextStyle.Strong), ReportFlow.Cell(texts.DetailColumn, TextStyle.Strong)];
        flow.Table(FindingColumns, header, findings.Select(f => FindingRow(f, texts)));
        flow.Space(4);
        flow.Paragraph(texts.TechnicalNote, TextStyle.Small);
    }

    private static TableCell[] FindingRow(Finding finding, ReportTexts texts)
    {
        var component = finding.Target is null
            ? ReportFlow.Cell(texts.CheckTitle(finding.Check), TextStyle.Body)
            : new TableCell([(texts.CheckTitle(finding.Check), TextStyle.Body), (Redactor.Scrub(finding.Target), TextStyle.Small)]);
        var status = ReportFlow.Cell(texts.StatusNames[finding.Status], TextStyle.Strong, StatusColor(finding.Status));
        return [component, status, ReportFlow.Cell(Redactor.Scrub(finding.Summary), TextStyle.Body)];
    }

    private static void WriteAdvice(ReportFlow flow, DiagnosticReport report, ReportTexts texts)
    {
        flow.Heading(texts.AdviceHeading);
        var advice = CustomerAdvice(report, texts);
        if (advice.Count == 0)
        {
            flow.Paragraph(texts.NoAdvice, TextStyle.Body);
        }

        foreach (var line in advice)
        {
            flow.Paragraph("• " + line, TextStyle.Body, indent: 6);
            flow.Space(1);
        }

        flow.Space(6);
        flow.Paragraph(texts.Disclaimer, TextStyle.Small);
    }

    private static string CustomerReference(DiagnosticReport report) =>
        string.IsNullOrWhiteSpace(report.CustomerReference) ? "-" : report.CustomerReference;

    private static int Severity(FindingStatus status) => status switch
    {
        FindingStatus.Critical => 6,
        FindingStatus.Repair => 5,
        FindingStatus.Degraded => 4,
        FindingStatus.Error => 3,
        FindingStatus.Detected => 2,
        FindingStatus.Info => 1,
        _ => 0,
    };
}
