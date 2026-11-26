using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

/// <summary>Append-only audit trail. There is intentionally no update or delete operation.</summary>
public interface IAuditStore
{
    Task AppendAsync(AuditEvent auditEvent, CancellationToken ct);

    Task<IReadOnlyList<AuditEvent>> ListAsync(IReadOnlyCollection<Guid>? projectScope, bool includeUnscoped, PageRequest page, CancellationToken ct);
}
