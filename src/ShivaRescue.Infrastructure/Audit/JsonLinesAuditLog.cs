using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Application.Security;

namespace ShivaRescue.Infrastructure.Audit;

/// <summary>
/// Append-only audit log, one JSON object per line. Every text value is redacted again here,
/// so a mistake upstream cannot leak a key into the log.
/// </summary>
public sealed class JsonLinesAuditLog : IAuditLog
{
    private readonly string _path;
    private static readonly UTF8Encoding NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private readonly Lock _gate = new();

    public JsonLinesAuditLog(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }
    }

    public string FilePath => _path;

    public void Record(AuditEvent auditEvent)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);
        var line = Serialize(auditEvent);
        lock (_gate)
        {
            File.AppendAllText(_path, line + "\n", NoBom);
        }
    }

    public static string Serialize(AuditEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteString("ts", e.Timestamp.ToString("O", CultureInfo.InvariantCulture));
            json.WriteString("kind", e.Kind);
            json.WriteString("operation", Redactor.Scrub(e.OperationId));
            Text(json, "job", e.JobId);
            Text(json, "tool", e.ToolId);
            Text(json, "args", e.Arguments);
            Text(json, "target", e.Target);
            Text(json, "safetyClass", e.SafetyClass);
            Text(json, "decision", e.Decision);
            Text(json, "outcome", e.Outcome);
            if (e.ExitCode is { } code)
            {
                json.WriteNumber("exitCode", code);
            }

            if (e.DurationMs is { } ms)
            {
                json.WriteNumber("durationMs", ms);
            }

            Text(json, "detail", e.Detail);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Text(Utf8JsonWriter json, string name, string? value)
    {
        if (value is not null)
        {
            json.WriteString(name, Redactor.Scrub(value));
        }
    }
}

/// <summary>Keeps audit events in memory; used by tests and by hosts that write the log later.</summary>
public sealed class MemoryAuditLog : IAuditLog
{
    private readonly List<AuditEvent> _events = [];
    private readonly Lock _gate = new();

    public IReadOnlyList<AuditEvent> Events
    {
        get
        {
            lock (_gate)
            {
                return [.. _events];
            }
        }
    }

    public void Record(AuditEvent auditEvent)
    {
        lock (_gate)
        {
            _events.Add(auditEvent);
        }
    }
}
