using System.Text;
using System.Text.RegularExpressions;
using ShivaRescue.Application.Reporting;
using ShivaRescue.Application.Reporting.Pdf;
using ShivaRescue.Application.Workflows;
using ShivaRescue.Domain;

namespace ShivaRescue.UnitTests;

/// <summary>Sample reports shared by the PDF tests.</summary>
internal static class SampleReports
{
    public static readonly DateTimeOffset Started = new(2026, 12, 14, 9, 30, 0, TimeSpan.Zero);

    public static DiagnosticReport Create(IReadOnlyList<Finding> findings, IReadOnlyList<Remediation>? remediation = null, WorkflowOutcome outcome = WorkflowOutcome.Completed, IReadOnlyList<StepRecord>? steps = null)
    {
        var run = new WorkflowRun("full-diagnostics", "1.0.0", outcome, steps ?? ReadSteps(), findings, remediation ?? [])
        {
            StartedAt = Started,
            CompletedAt = Started.AddSeconds(12),
        };
        return new DiagnosticReport(JobNumber.Parse("SC-2026-0142"), "linuxrescue/shiva-rescue-0.3.0", run) { CustomerReference = "CUST-001" };
    }

    public static IReadOnlyList<StepRecord> ReadSteps() =>
    [
        new("detect", "DetectEnvironment", OperationResult.Success("detect", []), TimeSpan.FromSeconds(1)),
        new("disk", "CheckDiskHealth", OperationResult.Success("disk", []), TimeSpan.FromSeconds(3)),
    ];

    public static IReadOnlyList<Finding> Mixed() =>
    [
        new("environment.host", FindingStatus.Info, "Shiva Rescue OS live system"),
        new("hardware.cpu", FindingStatus.Pass, "Intel Core i5-8250U, 4 cores"),
        new("storage.health", FindingStatus.Critical, "8 pending sectors and 12 reallocated sectors", "sda"),
        new("hardware.battery", FindingStatus.Degraded, "Battery holds 58 % of its design capacity"),
        new("storage.bitlocker", FindingStatus.Error, "Could not read volume headers"),
    ];

    /// <summary>The PDF as text: every byte is one character, so content streams can be searched.</summary>
    public static string Render(DiagnosticReport report, ReportLanguage language)
    {
        using var stream = new MemoryStream();
        CustomerReportPdf.Write(report, language, Started.AddMinutes(1), stream);
        return Encoding.Latin1.GetString(stream.ToArray());
    }
}

public class PdfDocumentTests
{
    [Fact]
    public void Output_is_a_complete_pdf_with_a_correct_cross_reference_table()
    {
        var pdf = SampleReports.Render(SampleReports.Create(SampleReports.Mixed()), ReportLanguage.English);

        Assert.StartsWith("%PDF-1.4\n", pdf, StringComparison.Ordinal);
        Assert.EndsWith("%%EOF\n", pdf, StringComparison.Ordinal);
        var startXref = int.Parse(Regex.Match(pdf, @"startxref\n(\d+)\n").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.StartsWith("xref", pdf[startXref..], StringComparison.Ordinal);
        var offsets = Regex.Matches(pdf[startXref..], @"(\d{10}) 00000 n ").Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).ToList();
        for (var i = 0; i < offsets.Count; i++)
        {
            Assert.StartsWith($"{i + 1} 0 obj", pdf[offsets[i]..], StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Stream_lengths_match_their_content()
    {
        var pdf = SampleReports.Render(SampleReports.Create(SampleReports.Mixed()), ReportLanguage.Dutch);

        foreach (Match m in Regex.Matches(pdf, @"<< /Length (\d+) >>\nstream\n"))
        {
            var length = int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            Assert.StartsWith("endstream", pdf[(m.Index + m.Length + length)..], StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_same_report_always_gives_the_same_bytes()
    {
        var report = SampleReports.Create(SampleReports.Mixed());
        Assert.Equal(SampleReports.Render(report, ReportLanguage.Dutch), SampleReports.Render(report, ReportLanguage.Dutch));
    }

    [Fact]
    public void Dutch_and_euro_characters_use_winansi_codes_and_reserved_characters_are_escaped()
    {
        Assert.Equal("kopi\u00EBren \\(\u0080 5\\)", PdfText.Escape("kopiëren (€ 5)"));
        Assert.Equal("?", PdfText.Escape("✓"));
    }

    [Fact]
    public void Wrapped_lines_never_exceed_the_width()
    {
        var text = string.Join(' ', Enumerable.Repeat("Schijfgezondheid verslechtert", 20)) + " " + new string('x', 200);
        var lines = PdfText.Wrap(text, PdfFont.Regular, 10, 150);

        Assert.True(lines.Count > 5);
        Assert.All(lines, line => Assert.True(PdfText.Width(line, PdfFont.Regular, 10) <= 150, line));
        Assert.Equal(text.Replace(" ", string.Empty, StringComparison.Ordinal), string.Concat(lines).Replace(" ", string.Empty, StringComparison.Ordinal));
    }

    [Fact]
    public void Helvetica_widths_match_the_adobe_metrics()
    {
        Assert.Equal(5.56, PdfText.Width("a", PdfFont.Regular, 10), 3);
        Assert.Equal(2.22, PdfText.Width("i", PdfFont.Regular, 10), 3);
        Assert.Equal(6.11, PdfText.Width("b", PdfFont.Bold, 10), 3);
    }

    [Fact]
    public void Many_findings_continue_on_a_second_page_with_page_numbers()
    {
        var findings = Enumerable.Range(1, 60).Select(i => new Finding("storage.inventory", FindingStatus.Detected, $"Disk {i}: 512 GB NVMe, GPT", $"nvme{i}n1")).ToList();
        var pdf = SampleReports.Render(SampleReports.Create(findings), ReportLanguage.English);

        var pages = Regex.Match(pdf, @"/Count (\d+)").Groups[1].Value;
        Assert.True(int.Parse(pages, System.Globalization.CultureInfo.InvariantCulture) >= 2);
        Assert.Contains("(Page 2 of " + pages + ")", pdf, StringComparison.Ordinal);
        Assert.True(Regex.Count(pdf, @"\(Component\) Tj") >= 2, "The table header repeats on the new page.");
    }
}

public class CustomerReportContentTests
{
    [Fact]
    public void Dutch_report_uses_dutch_titles_and_status_names()
    {
        var pdf = SampleReports.Render(SampleReports.Create(SampleReports.Mixed()), ReportLanguage.Dutch);

        Assert.Contains("(Diagnoserapport) Tj", pdf, StringComparison.Ordinal);
        Assert.Contains("(Schijfgezondheid) Tj", pdf, StringComparison.Ordinal);
        Assert.Contains("(Kritiek) Tj", pdf, StringComparison.Ordinal);
        Assert.Contains("(Niet gecontroleerd) Tj", pdf, StringComparison.Ordinal);
        Assert.Contains("(14-12-2026 09:30 UTC) Tj", pdf, StringComparison.Ordinal);
        Assert.Contains("(Pagina 1 van 1) Tj", pdf, StringComparison.Ordinal);
    }

    [Fact]
    public void English_report_uses_english_titles()
    {
        var pdf = SampleReports.Render(SampleReports.Create(SampleReports.Mixed()), ReportLanguage.English);

        Assert.Contains("(Diagnostic report) Tj", pdf, StringComparison.Ordinal);
        Assert.Contains("(Disk health) Tj", pdf, StringComparison.Ordinal);
        Assert.Contains("(2026-12-14 09:30 UTC) Tj", pdf, StringComparison.Ordinal);
    }

    [Fact]
    public void Secrets_in_engine_text_are_redacted_in_the_pdf()
    {
        var findings = new[] { new Finding("license.oem", FindingStatus.Detected, "OEM key ABCDE-FGHIJ-KLMNO-PQRST-VWXYZ in firmware") };
        var pdf = SampleReports.Render(SampleReports.Create(findings), ReportLanguage.English);

        Assert.DoesNotContain("ABCDE-FGHIJ", pdf, StringComparison.Ordinal);
        Assert.Contains("*****-*****-*****-*****-VWXYZ", pdf, StringComparison.Ordinal);
    }

    [Fact]
    public void Problems_come_first_and_technician_only_checks_are_left_out()
    {
        var findings = CustomerReportPdf.CustomerFindings(SampleReports.Create(SampleReports.Mixed()));

        Assert.DoesNotContain(findings, f => f.Check == "environment.host");
        Assert.Equal(["storage.health", "hardware.battery", "storage.bitlocker", "hardware.cpu"], findings.Select(f => f.Check));
    }

    [Fact]
    public void The_guard_status_of_a_development_host_does_not_make_the_customer_verdict_worse()
    {
        var findings = new[]
        {
            new Finding("hardware.cpu", FindingStatus.Pass, "Intel Core i5"),
            new Finding("storage.write-protection", FindingStatus.Degraded, "Writable: the read-only guard is not active for this disk", "sda"),
        };
        var report = SampleReports.Create(findings);
        var pdf = SampleReports.Render(report, ReportLanguage.English);

        Assert.Equal(FindingStatus.Degraded, report.WorstStatus);
        Assert.Equal(FindingStatus.Pass, CustomerReportPdf.CustomerWorstStatus(report));
        Assert.DoesNotContain("Write protection", pdf, StringComparison.Ordinal);
        Assert.Contains("(No problems were found in the checks that ran.) Tj", pdf, StringComparison.Ordinal);
    }

    [Fact]
    public void Advice_is_customer_text_without_duplicates_or_technician_steps()
    {
        Remediation[] remediation =
        [
            new("route", SafetyClass.Read, "Stop ordinary repair. Continue with workflow 'safe-imaging'."),
            new("image-failing-disk", SafetyClass.CopyOut, "Image this disk", "sda"),
            new("image-failing-disk", SafetyClass.CopyOut, "Image this disk", "sdb"),
            new("enable-read-only-guard", SafetyClass.Read, "Customer disks are writable."),
        ];
        var advice = CustomerReportPdf.CustomerAdvice(SampleReports.Create([], remediation), ReportTexts.Dutch);

        Assert.Equal([ReportTexts.Dutch.Advice["image-failing-disk"]], advice);
    }

    [Fact]
    public void Read_only_statement_appears_only_when_every_step_was_a_read_action()
    {
        var readOnly = SampleReports.Render(SampleReports.Create(SampleReports.Mixed()), ReportLanguage.English);
        StepRecord[] withWrite = [new("fix", "RepairBootConfiguration", OperationResult.Success("fix", []), TimeSpan.Zero)];
        var changed = SampleReports.Render(SampleReports.Create(SampleReports.Mixed(), steps: withWrite), ReportLanguage.English);

        Assert.Contains("Nothing on your device was changed.", readOnly, StringComparison.Ordinal);
        Assert.DoesNotContain("Nothing on your device was changed.", changed, StringComparison.Ordinal);
    }

    [Fact]
    public void An_incomplete_run_says_so()
    {
        var pdf = SampleReports.Render(SampleReports.Create(SampleReports.Mixed(), outcome: WorkflowOutcome.Cancelled), ReportLanguage.English);
        Assert.Contains("(Some checks could not be measured or did not run.", pdf, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ReportLanguage.English, "(Not every check could be completed, so we cannot confirm that everything is in order.) Tj", "(No problems were found")]
    [InlineData(ReportLanguage.Dutch, "(Niet alle controles konden worden voltooid. Wij kunnen dus niet bevestigen dat alles in orde is.) Tj", "(Er zijn geen problemen gevonden")]
    public void When_no_disk_could_be_checked_the_headline_never_says_no_problems(ReportLanguage language, string incomplete, string allClear)
    {
        var findings = new[]
        {
            new Finding("hardware.cpu", FindingStatus.Pass, "Intel Core i5"),
            new Finding("storage.inventory", FindingStatus.Detected, "Samsung SSD 860 EVO 500GB", "sda"),
            new Finding("storage.health", FindingStatus.Error, "Health data not available: the read-only guard refused sda", "sda"),
            new Finding("storage.health", FindingStatus.Error, "Health data not available: the read-only guard refused sdb", "sdb"),
        };
        var report = SampleReports.Create(findings);
        var pdf = SampleReports.Render(report, language);

        Assert.Equal(FindingStatus.Error, CustomerReportPdf.HeadlineStatus(report));
        Assert.Contains(incomplete, pdf, StringComparison.Ordinal);
        Assert.DoesNotContain(allClear, pdf, StringComparison.Ordinal);
        Assert.Contains(ReportTexts.For(language).NotCompletedStatement[..30], pdf, StringComparison.Ordinal);
    }

    [Fact]
    public void A_real_problem_still_leads_the_headline_when_other_checks_could_not_run()
    {
        var report = SampleReports.Create(SampleReports.Mixed());

        Assert.Equal(FindingStatus.Critical, CustomerReportPdf.HeadlineStatus(report));
    }

    [Fact]
    public void A_stopped_workflow_without_errors_is_not_reported_as_all_clear()
    {
        var report = SampleReports.Create([new Finding("hardware.cpu", FindingStatus.Pass, "Intel Core i5")], outcome: WorkflowOutcome.Stopped);

        Assert.Equal(FindingStatus.Error, CustomerReportPdf.HeadlineStatus(report));
    }
}

/// <summary>English and Dutch must stay complete and in step, like the sites' translation parity checks.</summary>
public class ReportTextParityTests
{
    private static readonly string[] ChecksTheRulesProduce =
    [
        "environment.host", "firmware.bootmode", "firmware.secureboot", "firmware.tpm", "hardware.battery", "hardware.cpu",
        "hardware.gpu", "hardware.memory", "hardware.system", "license.oem", "storage.bitlocker", "storage.health",
        "storage.inventory", "storage.write-protection", "network.adapters", "network.link", "network.address",
        "network.dns", "network.internet",
    ];

    public static TheoryData<ReportLanguage> Languages => [ReportLanguage.English, ReportLanguage.Dutch];

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_status_and_check_has_a_name(ReportLanguage language)
    {
        var texts = ReportTexts.For(language);
        Assert.All(Enum.GetValues<FindingStatus>(), s => Assert.False(string.IsNullOrWhiteSpace(texts.StatusNames[s])));
        Assert.All(ChecksTheRulesProduce, c => Assert.True(texts.CheckTitles.ContainsKey(c), c));
    }

    [Fact]
    public void Both_languages_have_the_same_keys()
    {
        Assert.Equal(ReportTexts.English.CheckTitles.Keys.Order(), ReportTexts.Dutch.CheckTitles.Keys.Order());
        Assert.Equal(ReportTexts.English.Advice.Keys.Order(), ReportTexts.Dutch.Advice.Keys.Order());
        Assert.Equal(ReportTexts.English.Verdicts.Keys.Order(), ReportTexts.Dutch.Verdicts.Keys.Order());
    }

    [Fact]
    public void Every_customer_relevant_recommendation_has_customer_advice()
    {
        var findings = new[]
        {
            new Finding("storage.health", FindingStatus.Critical, "x", "sda"),
            new Finding("storage.health", FindingStatus.Degraded, "x", "sdb"),
            new Finding("storage.bitlocker", FindingStatus.Detected, "x"),
            new Finding("hardware.memory", FindingStatus.Pass, "x"),
            new Finding("hardware.battery", FindingStatus.Degraded, "x"),
        };
        var technicianOnly = new[] { "enable-read-only-guard", "route" };

        var ids = Application.Reporting.RemediationAdvisor.From(findings).Select(r => r.Id).Except(technicianOnly);

        Assert.All(ids, id => Assert.True(ReportTexts.Dutch.Advice.ContainsKey(id), id));
    }
}
