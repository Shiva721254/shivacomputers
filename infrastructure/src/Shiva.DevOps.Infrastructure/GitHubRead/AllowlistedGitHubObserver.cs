using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure.GitHubRead;

/// <summary>
/// SDM-P05-F01. Wraps the real read-only <see cref="GitHubObserver"/> so it serves exactly one thing: the configured
/// GitHub installation and its allowlisted repositories. Any other installation (for example the old synthetic one,
/// whose invented id must never reach GitHub) or repository is answered locally with PermissionDenied, without a request.
/// Repositories outside the allowlist are also dropped from inventories, as a second lock behind the down-scoped token.
/// </summary>
public sealed class AllowlistedGitHubObserver(IGitHubObserver inner, GitHubReadOptions options, TimeProvider time) : IGitHubObserver
{
    public ProviderMode Mode => ProviderMode.GitHub;

    public async Task<ObserverResult<ObservedRepository>> GetRepositoriesAsync(InstallationReference installation, CancellationToken cancellationToken)
    {
        if (!Serves(installation))
        {
            return Denied<ObservedRepository>();
        }

        var result = await inner.GetRepositoriesAsync(installation, cancellationToken);
        return result with { Items = result.Items.Where(r => options.AllowedRepositoryIds.Contains(r.ExternalId)).ToList() };
    }

    public Task<ObserverResult<ObservedRepository>> GetRepositoryAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken) =>
        Serves(installation, repository) ? inner.GetRepositoryAsync(installation, repository, cancellationToken) : Task.FromResult(Denied<ObservedRepository>());

    public Task<ObserverResult<ObservedRef>> GetRefsAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken) =>
        Serves(installation, repository) ? inner.GetRefsAsync(installation, repository, cancellationToken) : Task.FromResult(Denied<ObservedRef>());

    public Task<ObserverResult<ObservedPullRequest>> GetPullRequestsAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken) =>
        Serves(installation, repository) ? inner.GetPullRequestsAsync(installation, repository, cancellationToken) : Task.FromResult(Denied<ObservedPullRequest>());

    public Task<ObserverResult<ObservedPipeline>> GetPipelinesAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken) =>
        Serves(installation, repository) ? inner.GetPipelinesAsync(installation, repository, cancellationToken) : Task.FromResult(Denied<ObservedPipeline>());

    private bool Serves(InstallationReference installation) =>
        installation.Mode == ProviderMode.GitHub && installation.InstallationId == options.InstallationId;

    private bool Serves(InstallationReference installation, RepositoryReference repository) =>
        Serves(installation) && options.AllowedRepositoryIds.Contains(repository.ExternalId);

    private ObserverResult<T> Denied<T>() => ObserverResult<T>.Fail(ObserverError.PermissionDenied, Mode, time.GetUtcNow());
}
