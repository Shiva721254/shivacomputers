using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

public sealed record PatchInput(string? Patch);

public sealed record PreparedPatchDto(Guid Id, Guid TaskId, string Sha256, int Bytes, Guid UploadedBy, DateTimeOffset UploadedAt);

/// <summary>Reads the newest prepared patch of a task for the scripted agent (null when none was uploaded).</summary>
public interface IPreparedPatches
{
    Task<(string Patch, string Sha256)?> LatestAsync(Guid taskId, CancellationToken ct);
}

/// <summary>SDM-P04-F03 prepared patch upload: Owner with MFA and a recent session; audited; append-only.</summary>
public sealed partial class GovernanceApprovalService
{
    public Task<GovResult<PreparedPatchDto>> UploadPatchAsync(GovCaller c, Guid projectId, Guid taskId, Mutation mutation, PatchInput r, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            const string evt = "governance.task.patch";
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<PreparedPatchDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
            {
                return denied;
            }

            if (!GovernanceAccess.IsRecentSession(c, s.Now))
            {
                return GovKernel.Fail<PreparedPatchDto>(s, c, 403, "reauthentication_required", "Sign in again (with MFA) within the last 10 minutes to upload a patch.", evt, projectId);
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt,
                async op =>
                {
                    if (!await s.AnyAsync(s.Query<DevelopmentTask>().Where(t => t.Id == taskId && t.ProjectId == projectId)))
                    {
                        return GovResult<PreparedPatchDto>.Fail(404, "not_found", "Unknown task.");
                    }

                    var patch = PreparedPatch.Upload(projectId, taskId, r.Patch, c.UserId, s.Now);
                    s.Add(patch);
                    s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"task {taskId} patch {patch.Sha256[..12]}", s.Now, op));
                    await s.FlushAsync();
                    return GovResult<PreparedPatchDto>.Created(PatchDto(patch), $"/api/v1/projects/{projectId}/tasks/{taskId}/prepared-patch");
                },
                async (id, status) => GovKernel.Replayed(await PatchById(s, projectId, id), status), e => e.Id);
        }, ct);

    public Task<GovResult<PreparedPatchDto>> GetPatchAsync(GovCaller c, Guid projectId, Guid taskId, CancellationToken ct) =>
        store.ReadAsync(async s =>
        {
            var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
            if (GovKernel.Require<PreparedPatchDto>(s, c, level, GovNeed.Detail, "governance.task.patch.read", projectId) is { } denied)
            {
                return denied;
            }

            var rows = await s.ListAsync(s.Query<PreparedPatch>().Where(p => p.TaskId == taskId && p.ProjectId == projectId).OrderByDescending(p => p.UploadedAt).Take(1));
            return rows.Count == 0 ? GovResult<PreparedPatchDto>.Fail(404, "not_found", "No prepared patch.") : GovResult<PreparedPatchDto>.Ok(PatchDto(rows[0]));
        }, ct);

    private static async Task<GovResult<PreparedPatchDto>> PatchById(IGovernanceSession s, Guid projectId, Guid? id)
    {
        var row = id is null ? null : await s.FirstAsync(s.Query<PreparedPatch>().Where(x => x.Id == id && x.ProjectId == projectId));
        return row is null ? GovResult<PreparedPatchDto>.Fail(404, "not_found", "Not found.") : GovResult<PreparedPatchDto>.Ok(PatchDto(row));
    }

    private static PreparedPatchDto PatchDto(PreparedPatch p) => new(p.Id, p.TaskId, p.Sha256, System.Text.Encoding.UTF8.GetByteCount(p.Patch), p.UploadedBy, p.UploadedAt);
}
