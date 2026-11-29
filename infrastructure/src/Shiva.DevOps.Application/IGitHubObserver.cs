using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

/// <summary>Outcome of one observer call. Absence of data never proves deletion.</summary>
public enum ObservationStatus
{
    Complete = 0,
    Partial = 1,
    Inaccessible = 2,
    Stale = 3,
    Failed = 4,
}

public enum ObserverError
{
    None = 0,
    RateLimited = 1,
    PermissionDenied = 2,
    NotFound = 3,
    ProviderUnavailable = 4,
    InvalidResponse = 5,
    Unauthorized = 6,
    NotModified = 7,
}

public sealed record InstallationReference(long InstallationId, ProviderMode Mode);

public sealed record RepositoryReference(long ExternalId, string FullName);

public sealed record ObservedAccount(long ExternalId, string Login, GitHubAccountType Type);

public sealed record ObservedRepository(
    long ExternalId,
    ObservedAccount Owner,
    string FullName,
    RepositoryVisibility Visibility,
    string DefaultBranch,
    bool Archived);

public sealed record ObservedRef(string Name, string CommitSha, string? TreeSha);

public sealed record ObservedPullRequest(int Number, string Title, PullRequestState State, string HeadSha, string BaseRef);

public sealed record ObservedPipeline(long RunId, int Attempt, string Name, string HeadSha, PipelineStatus Status, PipelineConclusion Conclusion);

/// <summary>Typed observer result with provenance (provider mode and observation time).</summary>
public sealed record ObserverResult<T>(
    ObservationStatus Status,
    IReadOnlyList<T> Items,
    ObserverError Error,
    ProviderMode Mode,
    DateTimeOffset ObservedAt,
    TimeSpan? RetryAfter = null)
{
    public static ObserverResult<T> Ok(IReadOnlyList<T> items, ProviderMode mode, DateTimeOffset at) =>
        new(ObservationStatus.Complete, items, ObserverError.None, mode, at);

    /// <summary>
    /// HTTP 304 without a request validator from us (Phase 1 sends none): non-authoritative. Items are empty; callers
    /// keep last-known data and must not infer that the collection is complete.
    /// </summary>
    public static ObserverResult<T> NotModified(ProviderMode mode, DateTimeOffset at) =>
        new(ObservationStatus.Stale, [], ObserverError.NotModified, mode, at);

    public static ObserverResult<T> Fail(ObserverError error, ProviderMode mode, DateTimeOffset at, TimeSpan? retryAfter = null) =>
        new(error is ObserverError.NotFound or ObserverError.PermissionDenied ? ObservationStatus.Inaccessible : ObservationStatus.Failed,
            [], error, mode, at, retryAfter);
}

/// <summary>
/// Completeness of one child collection (branches, pull requests or CI runs) of a repository observation.
/// Only an authoritative (complete, error-free) collection may remove previously observed entries or count as
/// complete; a not-modified (304) collection is preserved but never authoritative.
/// </summary>
public sealed record CollectionState(ObservationStatus Status, ObserverError Error)
{
    public static readonly CollectionState Complete = new(ObservationStatus.Complete, ObserverError.None);

    public bool IsAuthoritative => Status == ObservationStatus.Complete && Error == ObserverError.None;

    public bool IsNotModified => Error == ObserverError.NotModified;

    public static CollectionState Of<T>(ObserverResult<T> result) => new(result.Status, result.Error);
}

/// <summary>
/// Read-only view of GitHub. There are deliberately no mutation methods: the Phase 1 observer cannot write.
/// </summary>
public interface IGitHubObserver
{
    ProviderMode Mode { get; }

    Task<ObserverResult<ObservedRepository>> GetRepositoriesAsync(InstallationReference installation, CancellationToken cancellationToken);

    Task<ObserverResult<ObservedRepository>> GetRepositoryAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken);

    Task<ObserverResult<ObservedRef>> GetRefsAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken);

    Task<ObserverResult<ObservedPullRequest>> GetPullRequestsAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken);

    Task<ObserverResult<ObservedPipeline>> GetPipelinesAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken);
}
