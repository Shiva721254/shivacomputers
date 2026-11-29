namespace ShivaRescue.Application.Abstractions;

/// <summary>
/// One audit record. Every value must be redacted before it reaches the log; the
/// <see cref="Security.Redactor"/> is applied by the log implementation as a second safeguard.
/// </summary>
public sealed record AuditEvent(DateTimeOffset Timestamp, string Kind, string OperationId)
{
    public string? JobId { get; init; }

    public string? ToolId { get; init; }

    public string? Arguments { get; init; }

    public string? Target { get; init; }

    public string? SafetyClass { get; init; }

    public string? Decision { get; init; }

    public string? Outcome { get; init; }

    public int? ExitCode { get; init; }

    public long? DurationMs { get; init; }

    public string? Detail { get; init; }
}

public interface IAuditLog
{
    void Record(AuditEvent auditEvent);
}

public sealed class NullAuditLog : IAuditLog
{
    public static readonly NullAuditLog Instance = new();

    public void Record(AuditEvent auditEvent)
    {
    }
}
