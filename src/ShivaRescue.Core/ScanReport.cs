using System.Globalization;
using System.Text;
using System.Text.Json;
using ShivaRescue.Domain;

namespace ShivaRescue.Core;

/// <summary>Everything one scan produced, ready to be stored in the job or exported.</summary>
public sealed record ScanReport(
    JobNumber? JobNumber,
    string Environment,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt,
    IReadOnlyList<Finding> Findings,
    IReadOnlyList<Recommendation> Recommendations)
{
    public FindingStatus WorstStatus =>
        Findings.Count == 0 ? FindingStatus.Pass : Findings.Where(f => f.Status != FindingStatus.Error).Select(f => f.Status).DefaultIfEmpty(FindingStatus.Pass).Max();
}

/// <summary>
/// Writes the versioned JSON contract shared by the Linux and Windows PE environments (ADR-05).
/// Envelope: <c>shiva.rescue.scan/1.0</c>; each finding: <c>shiva.rescue.finding/1.0</c>.
/// Every string passes through <see cref="Redactor"/> as a last line of defence.
/// </summary>
public static class ScanJsonWriter
{
    public const string ScanSchema = "shiva.rescue.scan/1.0";
    public const string FindingSchema = "shiva.rescue.finding/1.0";

    public static string Write(ScanReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        using var stream = new MemoryStream();
        Write(report, stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    public static void Write(ScanReport report, Stream output)
    {
        ArgumentNullException.ThrowIfNull(report);
        using var json = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true });

        json.WriteStartObject();
        json.WriteString("schema", ScanSchema);
        WriteNullable(json, "jobId", report.JobNumber?.Value);
        json.WriteString("environment", report.Environment);
        json.WriteString("startedAt", Iso(report.StartedAt));
        json.WriteString("completedAt", Iso(report.CompletedAt));
        json.WriteString("worstStatus", StatusName(report.WorstStatus));

        json.WriteStartArray("findings");
        foreach (var finding in report.Findings)
        {
            WriteFinding(json, finding, report.JobNumber, report.Environment);
        }

        json.WriteEndArray();

        json.WriteStartArray("recommendations");
        foreach (var rec in report.Recommendations)
        {
            json.WriteStartObject();
            json.WriteString("id", rec.Id);
            json.WriteString("safetyClass", SafetyClassCode(rec.SafetyClass));
            WriteNullable(json, "target", rec.Target);
            json.WriteString("text", Redactor.Scrub(rec.Text));
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void WriteFinding(Utf8JsonWriter json, Finding finding, JobNumber? job, string environment)
    {
        json.WriteStartObject();
        json.WriteString("schema", FindingSchema);
        WriteNullable(json, "jobId", job?.Value);
        json.WriteString("check", finding.Check);
        WriteNullable(json, "target", finding.Target);
        json.WriteString("status", StatusName(finding.Status));
        json.WriteString("summary", Redactor.Scrub(finding.Summary));
        json.WriteStartObject("evidence");
        foreach (var (key, value) in finding.Evidence.OrderBy(e => e.Key, StringComparer.Ordinal))
        {
            json.WriteString(key, Redactor.Scrub(value));
        }

        json.WriteEndObject();
        json.WriteString("collectedAt", Iso(finding.CollectedAt));
        json.WriteString("environment", environment);
        json.WriteEndObject();
    }

    public static string StatusName(FindingStatus status) => status.ToString().ToLowerInvariant();

    public static string SafetyClassCode(SafetyClass safetyClass) => safetyClass switch
    {
        SafetyClass.Read => "R",
        SafetyClass.CopyOut => "C",
        SafetyClass.Write => "W",
        SafetyClass.Destructive => "D",
        _ => "?",
    };

    private static string Iso(DateTimeOffset value) => value.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);

    private static void WriteNullable(Utf8JsonWriter json, string name, string? value)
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
