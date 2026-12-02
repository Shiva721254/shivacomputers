namespace Shiva.DevOps.Application;

public sealed record MirrorResult(Guid RepositoryId, bool Created, int BranchCount);

/// <summary>
/// SDM-P04-F02. Keeps the local bare mirror of a GitHub repository current with fetch-only access, so workspaces never
/// contact a remote. Needs GitHub:WriteMode=Enabled for the token; otherwise mirrors stay operator-provided.
/// </summary>
public interface IMirrorSync
{
    Task<MirrorResult> SyncAsync(Guid repositoryId, CancellationToken ct);

    /// <summary>Repositories bound to a task (Phase 2 bindings) in GitHub provider mode: the set the worker keeps fresh.</summary>
    Task<IReadOnlyList<Guid>> BoundRepositoriesAsync(CancellationToken ct);
}

public sealed class MirrorSyncException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
