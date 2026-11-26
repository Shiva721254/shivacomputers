using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure;

public sealed class ProjectStore(SdmDbContext db) : IProjectStore
{
    public async Task<IReadOnlyList<(Project Project, int RepositoryCount)>> ListProjectsAsync(Guid? visibleToUserId, PageRequest page, CancellationToken ct)
    {
        var query = db.Projects.AsNoTracking();
        if (visibleToUserId is { } userId)
        {
            query = query.Where(p => db.ProjectMemberships.Any(m => m.ProjectId == p.Id && m.UserId == userId));
        }

        if (page.AfterId is { } after)
        {
            query = query.Where(p => p.Id.CompareTo(after) > 0);
        }

        var rows = await query.OrderBy(p => p.Id).Take(page.Limit)
            .Select(p => new { Project = p, Count = db.ProjectRepositories.Count(a => a.ProjectId == p.Id) })
            .ToListAsync(ct);
        return rows.Select(r => (r.Project, r.Count)).ToList();
    }

    public async Task<(Project Project, int RepositoryCount)?> GetProjectAsync(Guid projectId, CancellationToken ct)
    {
        var project = await db.Projects.FirstOrDefaultAsync(p => p.Id == projectId, ct);
        return project is null ? null : (project, await db.ProjectRepositories.CountAsync(a => a.ProjectId == projectId, ct));
    }

    public Task<bool> ProjectCodeExistsAsync(string code, CancellationToken ct) => db.Projects.AnyAsync(p => p.Code == code, ct);

    public async Task AddProjectAsync(Project project, AuditEvent audit, CancellationToken ct)
    {
        db.Projects.Add(project);
        db.AuditEvents.Add(audit);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DomainValidationException("code", "A project with this code already exists.");
        }
    }

    public async Task SaveProjectAsync(Project project, AuditEvent audit, CancellationToken ct)
    {
        // The domain incremented Version; EF uses the original value as the concurrency token (optimistic lock).
        db.AuditEvents.Add(audit);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new StaleVersionException(project.Version - 1);
        }
    }

    public async Task<ProjectRole?> GetMembershipRoleAsync(Guid projectId, Guid userId, CancellationToken ct) =>
        await db.ProjectMemberships.AsNoTracking().Where(m => m.ProjectId == projectId && m.UserId == userId)
            .Select(m => (ProjectRole?)m.Role).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<Guid>> GetMemberProjectIdsAsync(Guid userId, CancellationToken ct) =>
        await db.ProjectMemberships.AsNoTracking().Where(m => m.UserId == userId).Select(m => m.ProjectId).ToListAsync(ct);

    public async Task<IReadOnlyList<RepositoryView>> ListRepositoriesAsync(Guid? visibleToUserId, PageRequest page, CancellationToken ct)
    {
        var query = db.Repositories.AsNoTracking();
        if (visibleToUserId is { } userId)
        {
            query = query.Where(r => db.ProjectRepositories.Any(a => a.RepositoryId == r.Id
                && db.ProjectMemberships.Any(m => m.ProjectId == a.ProjectId && m.UserId == userId)));
        }

        if (page.AfterId is { } after)
        {
            query = query.Where(r => r.Id.CompareTo(after) > 0);
        }

        var repositories = await query.OrderBy(r => r.Id).Take(page.Limit).ToListAsync(ct);
        return await ToViewsAsync(repositories, ct);
    }

    public async Task<RepositoryView?> GetRepositoryAsync(Guid repositoryId, CancellationToken ct)
    {
        var repository = await db.Repositories.AsNoTracking().FirstOrDefaultAsync(r => r.Id == repositoryId, ct);
        return repository is null ? null : (await ToViewsAsync([repository], ct))[0];
    }

    public Task<bool> IsRepositoryVisibleToAsync(Guid repositoryId, Guid userId, CancellationToken ct) =>
        db.ProjectRepositories.AnyAsync(a => a.RepositoryId == repositoryId
            && db.ProjectMemberships.Any(m => m.ProjectId == a.ProjectId && m.UserId == userId), ct);

    public async Task<IReadOnlyList<RepositoryRef>> GetRefsAsync(Guid repositoryId, CancellationToken ct) =>
        await db.RepositoryRefs.AsNoTracking().Where(r => r.RepositoryId == repositoryId).OrderBy(r => r.RefName).Take(PageRequest.MaxLimit).ToListAsync(ct);

    public async Task<IReadOnlyList<PullRequestObservation>> GetPullRequestsAsync(Guid repositoryId, CancellationToken ct) =>
        await db.PullRequestObservations.AsNoTracking().Where(p => p.RepositoryId == repositoryId).OrderByDescending(p => p.Number).Take(PageRequest.MaxLimit).ToListAsync(ct);

    public async Task<IReadOnlyList<PipelineObservation>> GetPipelinesAsync(Guid repositoryId, CancellationToken ct) =>
        await db.PipelineObservations.AsNoTracking().Where(p => p.RepositoryId == repositoryId)
            .OrderByDescending(p => p.ExternalRunId).ThenByDescending(p => p.Attempt).Take(PageRequest.MaxLimit).ToListAsync(ct);

    public async Task<bool> AssociateAsync(ProjectRepository association, AuditEvent audit, CancellationToken ct)
    {
        if (await db.ProjectRepositories.AnyAsync(a => a.ProjectId == association.ProjectId && a.RepositoryId == association.RepositoryId, ct))
        {
            return false;
        }

        db.ProjectRepositories.Add(association);
        db.AuditEvents.Add(audit);
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return false;
        }
    }

    public async Task<bool> DissociateAsync(Guid projectId, Guid repositoryId, AuditEvent audit, CancellationToken ct)
    {
        var association = await db.ProjectRepositories.FirstOrDefaultAsync(a => a.ProjectId == projectId && a.RepositoryId == repositoryId, ct);
        if (association is null)
        {
            return false;
        }

        db.ProjectRepositories.Remove(association); // internal row only; the repository and its observations remain
        db.AuditEvents.Add(audit);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<(GitHubInstallation Installation, GitHubAccount Account, int RepositoryCount)>> ListInstallationsAsync(CancellationToken ct)
    {
        var rows = await (from i in db.GitHubInstallations.AsNoTracking()
                          join a in db.GitHubAccounts.AsNoTracking() on i.AccountId equals a.Id
                          orderby i.Id
                          select new { i, a, Count = db.InstallationRepositories.Count(x => x.InstallationId == i.Id) })
            .Take(PageRequest.MaxLimit).ToListAsync(ct);
        return rows.Select(r => (r.i, r.a, r.Count)).ToList();
    }

    public async Task<(GitHubInstallation Installation, GitHubAccount Account)?> GetInstallationAsync(Guid installationId, CancellationToken ct)
    {
        var row = await (from i in db.GitHubInstallations.AsNoTracking()
                         join a in db.GitHubAccounts.AsNoTracking() on i.AccountId equals a.Id
                         where i.Id == installationId
                         select new { i, a }).FirstOrDefaultAsync(ct);
        return row is null ? null : (row.i, row.a);
    }

    public async Task<bool> DatabaseAvailableAsync(CancellationToken ct)
    {
        try
        {
            return await db.Database.CanConnectAsync(ct);
        }
        catch (NpgsqlException)
        {
            return false;
        }
    }

    private async Task<IReadOnlyList<RepositoryView>> ToViewsAsync(List<Repository> repositories, CancellationToken ct)
    {
        var ids = repositories.Select(r => r.Id).ToList();
        var access = await db.InstallationRepositories.AsNoTracking().Where(x => ids.Contains(x.RepositoryId))
            .Select(x => new { x.RepositoryId, x.AccessState }).ToListAsync(ct);
        var codes = await (from a in db.ProjectRepositories.AsNoTracking()
                           join p in db.Projects.AsNoTracking() on a.ProjectId equals p.Id
                           where ids.Contains(a.RepositoryId)
                           select new { a.RepositoryId, p.Code }).ToListAsync(ct);

        return repositories.Select(r =>
        {
            // When several installations see a repository, the most favourable state wins.
            var states = access.Where(x => x.RepositoryId == r.Id).Select(x => x.AccessState).ToList();
            var state = states.Count == 0 ? AccessState.Discovered : states.Min();
            return new RepositoryView(r, state, codes.Where(c => c.RepositoryId == r.Id).Select(c => c.Code).Order().ToList());
        }).ToList();
    }
}
