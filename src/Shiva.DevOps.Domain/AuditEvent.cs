namespace Shiva.DevOps.Domain;

public enum AuditOutcome
{
    Succeeded = 0,
    Denied = 1,
    Failed = 2,
}

/// <summary>Append-only audit record. Never contains secrets, cookies, MFA material or customer content.</summary>
public sealed class AuditEvent
{
    private AuditEvent()
    {
        Actor = string.Empty;
        EventType = string.Empty;
        CorrelationId = string.Empty;
    }

    public Guid Id { get; private set; }

    /// <summary>"user:{id}", "system:{component}" or "anonymous".</summary>
    public string Actor { get; private set; }
    public Guid OperationId { get; private set; }
    public string EventType { get; private set; }
    public Guid? ProjectId { get; private set; }
    public Guid? RepositoryId { get; private set; }
    public AuditOutcome Outcome { get; private set; }
    public string CorrelationId { get; private set; }

    /// <summary>Short sanitized detail (category codes, not raw provider or user content).</summary>
    public string? Detail { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static AuditEvent Record(string actor, string eventType, AuditOutcome outcome, string correlationId,
        DateTimeOffset now, Guid? projectId = null, Guid? repositoryId = null, string? detail = null, Guid? operationId = null) => new()
    {
        Id = Guid.CreateVersion7(),
        Actor = SafeText.Truncate(actor, 80),
        OperationId = operationId ?? Guid.CreateVersion7(),
        EventType = SafeText.Truncate(eventType, 80),
        ProjectId = projectId,
        RepositoryId = repositoryId,
        Outcome = outcome,
        CorrelationId = SafeText.Truncate(correlationId, 64),
        Detail = detail is null ? null : SafeText.Truncate(detail, 500),
        CreatedAt = now.ToUniversalTime(),
    };
}
