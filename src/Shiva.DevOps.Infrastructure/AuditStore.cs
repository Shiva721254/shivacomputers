using Microsoft.EntityFrameworkCore;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure;

/// <summary>
/// Append-only: inserts and reads only. The database additionally blocks UPDATE, DELETE and TRUNCATE on audit_events
/// with a trigger, and the runtime role has no such privileges.
/// </summary>
public sealed class AuditStore(SdmDbContext db) : IAuditStore
{
    public async Task AppendAsync(AuditEvent auditEvent, CancellationToken ct)
    {
        db.AuditEvents.Add(auditEvent);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<AuditEvent>> ListAsync(IReadOnlyCollection<Guid>? projectScope, bool includeUnscoped, PageRequest page, CancellationToken ct)
    {
        var query = db.AuditEvents.AsNoTracking();
        if (projectScope is not null)
        {
            var ids = projectScope.ToList();
            query = includeUnscoped
                ? query.Where(e => e.ProjectId == null || ids.Contains(e.ProjectId.Value))
                : query.Where(e => e.ProjectId != null && ids.Contains(e.ProjectId.Value));
        }

        // Newest first; UUIDv7 ids sort by creation time.
        if (page.AfterId is { } after)
        {
            query = query.Where(e => e.Id.CompareTo(after) < 0);
        }

        return await query.OrderByDescending(e => e.Id).Take(page.Limit).ToListAsync(ct);
    }
}
