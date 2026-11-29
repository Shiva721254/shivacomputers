using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

public sealed record RepositoryView(Repository Repository, AccessState AccessState, IReadOnlyList<string> ProjectCodes);

/// <summary>Persistence for projects, memberships, associations and the repository catalog.</summary>
public interface IProjectStore
{
    Task<IReadOnlyList<(Project Project, int RepositoryCount)>> ListProjectsAsync(Guid? visibleToUserId, PageRequest page, CancellationToken ct);

    Task<(Project Project, int RepositoryCount)?> GetProjectAsync(Guid projectId, CancellationToken ct);

    Task<bool> ProjectCodeExistsAsync(string code, CancellationToken ct);

    Task AddProjectAsync(Project project, AuditEvent audit, CancellationToken ct);

    /// <summary>Saves an updated project; throws <see cref="StaleVersionException"/> on a concurrent change.</summary>
    Task SaveProjectAsync(Project project, AuditEvent audit, CancellationToken ct);

    Task<ProjectRole?> GetMembershipRoleAsync(Guid projectId, Guid userId, CancellationToken ct);

    Task<IReadOnlyList<Guid>> GetMemberProjectIdsAsync(Guid userId, CancellationToken ct);

    Task<IReadOnlyList<RepositoryView>> ListRepositoriesAsync(Guid? visibleToUserId, PageRequest page, CancellationToken ct);

    Task<RepositoryView?> GetRepositoryAsync(Guid repositoryId, CancellationToken ct);

    Task<bool> IsRepositoryVisibleToAsync(Guid repositoryId, Guid userId, CancellationToken ct);

    Task<IReadOnlyList<RepositoryRef>> GetRefsAsync(Guid repositoryId, CancellationToken ct);

    Task<IReadOnlyList<PullRequestObservation>> GetPullRequestsAsync(Guid repositoryId, CancellationToken ct);

    Task<IReadOnlyList<PipelineObservation>> GetPipelinesAsync(Guid repositoryId, CancellationToken ct);

    /// <summary>Returns false when the association already exists.</summary>
    Task<bool> AssociateAsync(ProjectRepository association, AuditEvent audit, CancellationToken ct);

    /// <summary>Removes only the internal association row. Returns false when it did not exist.</summary>
    Task<bool> DissociateAsync(Guid projectId, Guid repositoryId, AuditEvent audit, CancellationToken ct);

    Task<IReadOnlyList<(GitHubInstallation Installation, GitHubAccount Account, int RepositoryCount)>> ListInstallationsAsync(CancellationToken ct);

    Task<(GitHubInstallation Installation, GitHubAccount Account)?> GetInstallationAsync(Guid installationId, CancellationToken ct);

    Task<bool> DatabaseAvailableAsync(CancellationToken ct);
}
