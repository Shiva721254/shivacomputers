using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ShivaRescue.Application.Security;
using ShivaRescue.Application.Workflows;
using ShivaRescue.Domain;

namespace ShivaRescue.Application.Reporting;

/// <summary>Everything one workflow run produced, ready to be stored with the job or exported.</summary>
public sealed record DiagnosticReport(JobNumber JobNumber, string Environment, WorkflowRun Run)
{
    /// <summary>Customer reference from intake, shown on the customer PDF. Not part of the JSON contract.</summary>
    public string? CustomerReference { get; init; }

    public FindingStatus WorstStatus =>
        Run.Findings.Where(f => f.Status != FindingStatus.Error).Select(f => f.Status).DefaultIfEmpty(FindingStatus.Pass).Max();
}

/// <summary>
/// Writes the versioned report contract shared by every host (ADR-0005).
/// Envelope <c>shiva.rescue.scan/1.1</c> (1.1 adds the <c>workflow</c> block to 1.0; all 1.0 fields are unchanged);
/// each finding <c>shiva.rescue.finding/1.0</c>. Every string passes through <see cref="Redactor"/>.
/// </summary>
public static class ReportJsonWriter
{
    public const string ScanSchema = "shiva.rescue.scan/1.1";
    public const string FindingSchema = "shiva.rescue.finding/1.0";

    public static string Write(DiagnosticReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        using var stream = new MemoryStream();
        Write(report, stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static void Write(DiagnosticReport report, Stream output)
    {
        ArgumentNullException.ThrowIfNull(report);
        var run = report.Run;
        using var json = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

        json.WriteStartObject();
        json.WriteString("schema", ScanSchema);
        json.WriteString("jobId", report.JobNumber.Value);
        json.WriteString("environment", report.Environment);
        json.WriteString("startedAt", Iso(run.StartedAt));
        json.WriteString("completedAt", Iso(run.CompletedAt));
        json.WriteString("worstStatus", Name(report.WorstStatus));

        json.WriteStartObject("workflow");
        json.WriteString("id", run.WorkflowId);
        json.WriteString("version", run.Version);
        json.WriteString("outcome", Name(run.Outcome));
        Nullable(json, "routedTo", run.RoutedTo);
        Nullable(json, "detail", run.Detail is null ? null : Redactor.Scrub(run.Detail));
        json.WriteStartArray("steps");
        foreach (var step in run.Steps)
        {
            json.WriteStartObject();
            json.WriteString("id", step.StepId);
            json.WriteString("action", step.Action);
            json.WriteString("outcome", Name(step.Result.Outcome));
            if (step.Result.ExitCode is { } code)
            {
                json.WriteNumber("exitCode", code);
            }
            else
            {
                json.WriteNull("exitCode");
            }

            Nullable(json, "detail", step.Result.Detail is null ? null : Redactor.Scrub(step.Result.Detail));
            json.WriteNumber("durationMs", (long)step.Duration.TotalMilliseconds);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();

        json.WriteStartArray("findings");
        foreach (var finding in run.Findings)
        {
            json.WriteStartObject();
            json.WriteString("schema", FindingSchema);
            json.WriteString("jobId", report.JobNumber.Value);
            json.WriteString("check", finding.Check);
            Nullable(json, "target", finding.Target);
            json.WriteString("status", Name(finding.Status));
            json.WriteString("summary", Redactor.Scrub(finding.Summary));
            json.WriteStartObject("evidence");
            foreach (var (key, value) in finding.Evidence.OrderBy(e => e.Key, StringComparer.Ordinal))
            {
                json.WriteString(key, Redactor.Scrub(value));
            }

            json.WriteEndObject();
            json.WriteString("collectedAt", Iso(finding.CollectedAt));
            json.WriteString("environment", report.Environment);
            json.WriteEndObject();
        }

        json.WriteEndArray();

        json.WriteStartArray("recommendations");
        foreach (var r in run.Remediation)
        {
            json.WriteStartObject();
            json.WriteString("id", r.Id);
            json.WriteString("safetyClass", SafetyClassCode(r.SafetyClass));
            Nullable(json, "target", r.Target);
            json.WriteString("text", Redactor.Scrub(r.Text));
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    public static string Name<T>(T value)
        where T : struct, Enum => value.ToString().ToLowerInvariant();

    public static string SafetyClassCode(SafetyClass safetyClass) => safetyClass switch
    {
        SafetyClass.Read => "R",
        SafetyClass.CopyOut => "C",
        SafetyClass.Write => "W",
        SafetyClass.Destructive => "D",
        _ => "?",
    };

    private static string Iso(DateTimeOffset value) => value.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

    private static void Nullable(Utf8JsonWriter json, string name, string? value)
    {
        if (value is null)
        {
            json.WriteNull(name);
        }
        else
        {
            json.WriteString(name, value);
        }
    }
}
