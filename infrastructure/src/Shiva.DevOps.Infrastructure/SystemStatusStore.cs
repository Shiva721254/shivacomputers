using Microsoft.EntityFrameworkCore;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure;

/// <summary>Worker heartbeat in system_settings (key worker.heartbeat, value "&lt;version&gt;") and backlog counts.</summary>
public sealed class SystemStatusStore(SdmDbContext db) : ISystemStatusStore
{
    public const string HeartbeatKey = "worker.heartbeat";

    public async Task RecordWorkerHeartbeatAsync(string version, DateTimeOffset now, CancellationToken ct)
    {
        var value = string.IsNullOrWhiteSpace(version) ? "unknown" : version.Trim();
        var setting = await db.SystemSettings.SingleOrDefaultAsync(s => s.Key == HeartbeatKey, ct);
        if (setting is null)
        {
            db.SystemSettings.Add(SystemSetting.Create(HeartbeatKey, value, now));
        }
        else
        {
            setting.Update(value, now);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear(); // a parallel worker wrote first; its heartbeat is just as good
        }
    }

    public async Task<SystemActivity> ReadActivityAsync(CancellationToken ct)
    {
        var heartbeat = await db.SystemSettings.AsNoTracking().SingleOrDefaultAsync(s => s.Key == HeartbeatKey, ct);
        var pending = await db.OutboxMessages.CountAsync(m => m.State == OutboxState.Pending, ct);
        var failed = await db.OutboxMessages.CountAsync(m => m.State == OutboxState.Failed, ct);
        var lastSync = await db.SyncRuns.AsNoTracking().Where(r => r.FinishedAt != null)
            .OrderByDescending(r => r.FinishedAt).Select(r => new { r.FinishedAt, r.Disposition }).FirstOrDefaultAsync(ct);
        return new SystemActivity(heartbeat?.UpdatedAt, heartbeat?.Value, pending, failed, lastSync?.FinishedAt, lastSync?.Disposition?.ToString());
    }
}
