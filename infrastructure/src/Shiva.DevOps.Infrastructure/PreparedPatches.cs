using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure;

/// <summary>Newest uploaded patch per task, read in its own scope so the singleton agent can use it.</summary>
public sealed class PreparedPatches(IServiceScopeFactory scopes) : IPreparedPatches
{
    public async Task<(string Patch, string Sha256)?> LatestAsync(Guid taskId, CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SdmDbContext>();
        var row = await db.Set<PreparedPatch>().AsNoTracking().Where(p => p.TaskId == taskId).OrderByDescending(p => p.UploadedAt).FirstOrDefaultAsync(ct);
        return row is null ? null : (row.Patch, row.Sha256);
    }
}
