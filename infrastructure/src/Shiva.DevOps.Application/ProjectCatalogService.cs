using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

/// <summary>Projects, repository catalog reads and internal associations, with authorization and audit.</summary>
public sealed class ProjectCatalogService(IProjectStore store, IAuditStore audit, AccessEvaluator access, TimeProvider time, StaleThreshold staleThreshold)
{
    public async Task<Page<ProjectDto>> ListProjectsAsync(Actor actor, PageRequest page, CancellationToken ct)
    {
        Guid? scope = AccessEvaluator.IsOwnerOperationAllowed(actor) ? null : actor.UserId ?? Guid.Empty;
        var rows = await store.ListProjectsAsync(scope, page with { Limit = page.Limit + 1 }, ct);
        return ToPage(rows.Select(r => ToDto(r.Project, r.RepositoryCount)).ToList(), page.Limit, p => p.Id);
    }

    public async Task<Result<ProjectDto>> GetProjectAsync(Actor actor, Guid projectId, CancellationToken ct)
    {
        if (!await access.CanReadProjectAsync(actor, projectId, ct))
        {
            await DeniedAsync(actor, "project.read", projectId, null, ct);
            return Result<ProjectDto>.Error(ResultStatus.NotFound, "not_found", "Project not found.");
        }

        var row = await store.GetProjectAsync(projectId, ct);
        return row is null
            ? Result<ProjectDto>.Error(ResultStatus.NotFound, "not_found", "Project not found.")
            : Result<ProjectDto>.Success(ToDto(row.Value.Project, row.Value.RepositoryCount));
    }

    public async Task<Result<ProjectDto>> CreateProjectAsync(Actor actor, CreateProjectRequest request, CancellationToken ct)
    {
        if (!AccessEvaluator.IsOwnerOperationAllowed(actor))
        {
            await DeniedAsync(actor, "project.create", null, null, ct);
            return Result<ProjectDto>.Error(ResultStatus.Forbidden, "forbidden", "Owner with MFA required.");
        }

        var project = Project.Create(request.Code, request.Name, time.GetUtcNow());
        if (await store.ProjectCodeExistsAsync(project.Code, ct))
        {
            return Result<ProjectDto>.Error(ResultStatus.Conflict, "duplicate_code", "A project with this code already exists.");
        }

        await store.AddProjectAsync(project, AuditEvent.Record(actor.Name, "project.created", AuditOutcome.Succeeded, actor.CorrelationId, time.GetUtcNow(), project.Id), ct);
        return Result<ProjectDto>.Success(ToDto(project, 0), ResultStatus.Created);
    }

    public async Task<Result<ProjectDto>> UpdateProjectAsync(Actor actor, Guid projectId, long? expectedVersion, UpdateProjectRequest request, CancellationToken ct)
    {
        if (!AccessEvaluator.IsOwnerOperationAllowed(actor))
        {
            await DeniedAsync(actor, "project.update", projectId, null, ct);
            return Result<ProjectDto>.Error(ResultStatus.Forbidden, "forbidden", "Owner with MFA required.");
        }

        if (expectedVersion is null)
        {
            return Result<ProjectDto>.Error(ResultStatus.PreconditionFailed, "version_required", "Send If-Match with the current project version.");
        }

        var row = await store.GetProjectAsync(projectId, ct);
        if (row is null)
        {
            return Result<ProjectDto>.Error(ResultStatus.NotFound, "not_found", "Project not found.");
        }

        ProjectStatus? status = null;
        if (request.Status is not null)
        {
            status = Enum.TryParse<ProjectStatus>(request.Status, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
                ? parsed
                : throw new DomainValidationException("status", "Status must be Active, Paused or Archived.");
        }

        var project = row.Value.Project;
        try
        {
            project.Update(expectedVersion.Value, request.Name, status, time.GetUtcNow());
            await store.SaveProjectAsync(project, AuditEvent.Record(actor.Name, "project.updated", AuditOutcome.Succeeded, actor.CorrelationId, time.GetUtcNow(), project.Id), ct);
        }
        catch (StaleVersionException)
        {
            return Result<ProjectDto>.Error(ResultStatus.PreconditionFailed, "stale_version", "The project was changed; reload and retry.");
        }

        return Result<ProjectDto>.Success(ToDto(project, row.Value.RepositoryCount));
    }

    public async Task<Page<RepositoryDto>> ListRepositoriesAsync(Actor actor, PageRequest page, CancellationToken ct)
    {
        Guid? scope = AccessEvaluator.IsOwnerOperationAllowed(actor) ? null : actor.UserId ?? Guid.Empty;
        var rows = await store.ListRepositoriesAsync(scope, page with { Limit = page.Limit + 1 }, ct);
        return ToPage(rows.Select(ToDto).ToList(), page.Limit, r => r.Id);
    }

    public async Task<Result<RepositoryDto>> GetRepositoryAsync(Actor actor, Guid repositoryId, CancellationToken ct)
    {
        if (!await access.CanReadRepositoryAsync(actor, repositoryId, ct))
        {
            await DeniedAsync(actor, "repository.read", null, repositoryId, ct);
            return Result<RepositoryDto>.Error(ResultStatus.NotFound, "not_found", "Repository not found.");
        }

        var view = await store.GetRepositoryAsync(repositoryId, ct);
        return view is null
            ? Result<RepositoryDto>.Error(ResultStatus.NotFound, "not_found", "Repository not found.")
            : Result<RepositoryDto>.Success(ToDto(view));
    }

    public async Task<Result<IReadOnlyList<RefDto>>> GetRefsAsync(Actor actor, Guid repositoryId, CancellationToken ct) =>
        await ReadRepositoryChildAsync(actor, repositoryId, async () =>
            (IReadOnlyList<RefDto>)(await store.GetRefsAsync(repositoryId, ct)).Select(r => new RefDto(r.RefName, r.CommitSha, r.TreeSha, r.ObservedAt)).ToList(), ct);

    public async Task<Result<IReadOnlyList<PullRequestDto>>> GetPullRequestsAsync(Actor actor, Guid repositoryId, CancellationToken ct) =>
        await ReadRepositoryChildAsync(actor, repositoryId, async () =>
            (IReadOnlyList<PullRequestDto>)(await store.GetPullRequestsAsync(repositoryId, ct))
                .Select(p => new PullRequestDto(p.Number, p.Title, p.State.ToString(), p.HeadSha, p.BaseRef, p.ObservedAt)).ToList(), ct);

    public async Task<Result<IReadOnlyList<PipelineDto>>> GetPipelinesAsync(Actor actor, Guid repositoryId, CancellationToken ct) =>
        await ReadRepositoryChildAsync(actor, repositoryId, async () =>
            (IReadOnlyList<PipelineDto>)(await store.GetPipelinesAsync(repositoryId, ct))
                .Select(p => new PipelineDto(p.ExternalRunId.ToString(System.Globalization.CultureInfo.InvariantCulture), p.Attempt, p.Name, p.HeadSha, p.Status.ToString(), p.Conclusion.ToString(), p.ObservedAt)).ToList(), ct);

    public async Task<Result<bool>> AssociateAsync(Actor actor, Guid projectId, Guid repositoryId, CancellationToken ct)
    {
        if (!AccessEvaluator.IsOwnerOperationAllowed(actor))
        {
            await DeniedAsync(actor, "project.repository.associate", projectId, repositoryId, ct);
            return Result<bool>.Error(ResultStatus.Forbidden, "forbidden", "Owner with MFA required.");
        }

        if (await store.GetProjectAsync(projectId, ct) is null || await store.GetRepositoryAsync(repositoryId, ct) is null)
        {
            return Result<bool>.Error(ResultStatus.NotFound, "not_found", "Project or repository not found.");
        }

        var now = time.GetUtcNow();
        var created = await store.AssociateAsync(ProjectRepository.Associate(projectId, repositoryId, now),
            AuditEvent.Record(actor.Name, "project.repository.associated", AuditOutcome.Succeeded, actor.CorrelationId, now, projectId, repositoryId), ct);
        return created
            ? Result<bool>.Success(true, ResultStatus.Created)
            : Result<bool>.Error(ResultStatus.Conflict, "already_associated", "The repository is already associated with this project.");
    }

    public async Task<Result<bool>> DissociateAsync(Actor actor, Guid projectId, Guid repositoryId, CancellationToken ct)
    {
        if (!AccessEvaluator.IsOwnerOperationAllowed(actor))
        {
            await DeniedAsync(actor, "project.repository.dissociate", projectId, repositoryId, ct);
            return Result<bool>.Error(ResultStatus.Forbidden, "forbidden", "Owner with MFA required.");
        }

        var now = time.GetUtcNow();
        var removed = await store.DissociateAsync(projectId, repositoryId,
            AuditEvent.Record(actor.Name, "project.repository.dissociated", AuditOutcome.Succeeded, actor.CorrelationId, now, projectId, repositoryId,
                "internal association only; external repository untouched"), ct);
        return removed
            ? Result<bool>.Success(true)
            : Result<bool>.Error(ResultStatus.NotFound, "not_found", "Association not found.");
    }

    public async Task<Result<IReadOnlyList<InstallationDto>>> ListInstallationsAsync(Actor actor, ISyncJobStore jobs, CancellationToken ct)
    {
        if (!AccessEvaluator.IsOwnerOperationAllowed(actor))
        {
            await DeniedAsync(actor, "installation.list", null, null, ct);
            return Result<IReadOnlyList<InstallationDto>>.Error(ResultStatus.Forbidden, "forbidden", "Owner with MFA required.");
        }

        var result = new List<InstallationDto>();
        foreach (var (installation, account, count) in await store.ListInstallationsAsync(ct))
        {
            var job = await jobs.GetLatestForInstallationAsync(installation.Id, ct);
            var run = job is null ? null : await jobs.GetLastRunAsync(job.Id, ct);
            result.Add(new InstallationDto(installation.Id, account.Login, installation.InstallationId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                installation.ProviderMode.ToString(), installation.Status.ToString(), count, job is null ? null : RepositorySyncService.ToDto(job, run)));
        }

        return Result<IReadOnlyList<InstallationDto>>.Success(result);
    }

    public async Task<Result<Page<AuditEventDto>>> ListAuditAsync(Actor actor, PageRequest page, CancellationToken ct)
    {
        var scope = await access.AuditScopeAsync(actor, ct);
        if (scope is { Count: 0 })
        {
            await DeniedAsync(actor, "audit.read", null, null, ct);
            return Result<Page<AuditEventDto>>.Error(ResultStatus.Forbidden, "forbidden", "Audit access requires the owner or an auditor membership.");
        }

        var rows = await audit.ListAsync(scope, includeUnscoped: scope is null, page with { Limit = page.Limit + 1 }, ct);
        var dtos = rows.Select(e => new AuditEventDto(e.Id, e.Actor, e.OperationId, e.EventType, e.ProjectId, e.RepositoryId, e.Outcome.ToString(), e.CorrelationId, e.Detail, e.CreatedAt)).ToList();
        return Result<Page<AuditEventDto>>.Success(ToPage(dtos, page.Limit, e => e.Id));
    }

    private async Task<Result<IReadOnlyList<T>>> ReadRepositoryChildAsync<T>(Actor actor, Guid repositoryId, Func<Task<IReadOnlyList<T>>> read, CancellationToken ct)
    {
        if (!await access.CanReadRepositoryAsync(actor, repositoryId, ct))
        {
            await DeniedAsync(actor, "repository.read", null, repositoryId, ct);
            return Result<IReadOnlyList<T>>.Error(ResultStatus.NotFound, "not_found", "Repository not found.");
        }

        return await store.GetRepositoryAsync(repositoryId, ct) is null
            ? Result<IReadOnlyList<T>>.Error(ResultStatus.NotFound, "not_found", "Repository not found.")
            : Result<IReadOnlyList<T>>.Success(await read());
    }

    private Task DeniedAsync(Actor actor, string operation, Guid? projectId, Guid? repositoryId, CancellationToken ct) =>
        audit.AppendAsync(AuditEvent.Record(actor.Name, operation, AuditOutcome.Denied, actor.CorrelationId, time.GetUtcNow(), projectId, repositoryId), ct);

    private RepositoryDto ToDto(RepositoryView view)
    {
        var r = view.Repository;
        var stale = view.AccessState is AccessState.Stale or AccessState.Unknown || time.GetUtcNow() - r.ObservedAt > staleThreshold.Value;
        return new RepositoryDto(r.Id, r.Provider.ToString(), r.ExternalId.ToString(System.Globalization.CultureInfo.InvariantCulture), r.Name,
            r.Visibility.ToString(), r.DefaultBranch, view.AccessState.ToString(),
            new ObservationDto(r.ObservedAt, stale, r.ProviderMode.ToString()), view.ProjectCodes);
    }

    private static ProjectDto ToDto(Project p, int repositoryCount) =>
        new(p.Id, p.Code, p.Name, p.Status.ToString(), p.Version, p.CreatedAt, p.UpdatedAt, repositoryCount);

    private static Page<T> ToPage<T>(List<T> rows, int limit, Func<T, Guid> id)
    {
        var more = rows.Count > limit;
        var items = more ? rows.Take(limit).ToList() : rows;
        return new Page<T>(items, more ? Cursors.Encode(id(items[^1])) : null);
    }
}

/// <summary>Observations older than this are shown as stale.</summary>
public sealed record StaleThreshold(TimeSpan Value);
