namespace Shiva.DevOps.Domain;

/// <summary>Access states of a repository for one installation.</summary>
public enum AccessState
{
    Discovered = 0,
    Registered = 1,
    Accessible = 2,
    Stale = 3,
    AccessLost = 4,
    Suspended = 5,
    Archived = 6,
    Unknown = 7,
}

/// <summary>Internal link between a project and a repository. Removing it never touches the external repository.</summary>
public sealed class ProjectRepository
{
    private ProjectRepository()
    {
    }

    public Guid ProjectId { get; private set; }
    public Guid RepositoryId { get; private set; }
    public DateTimeOffset AssociatedAt { get; private set; }

    public static ProjectRepository Associate(Guid projectId, Guid repositoryId, DateTimeOffset now) =>
        new() { ProjectId = projectId, RepositoryId = repositoryId, AssociatedAt = now.ToUniversalTime() };
}

/// <summary>What an installation can currently see of a repository.</summary>
public sealed class InstallationRepository
{
    private InstallationRepository()
    {
    }

    public Guid InstallationId { get; private set; }
    public Guid RepositoryId { get; private set; }
    public AccessState AccessState { get; private set; }
    public DateTimeOffset LastSeenAt { get; private set; }

    public static InstallationRepository Seen(Guid installationId, Guid repositoryId, bool archived, DateTimeOffset now) => new()
    {
        InstallationId = installationId,
        RepositoryId = repositoryId,
        AccessState = archived ? AccessState.Archived : AccessState.Accessible,
        LastSeenAt = now.ToUniversalTime(),
    };

    public void MarkSeen(bool archived, DateTimeOffset now)
    {
        AccessState = archived ? AccessState.Archived : AccessState.Accessible;
        LastSeenAt = now.ToUniversalTime();
    }

    /// <summary>Only a complete, authoritative inventory may report lost access.</summary>
    public void MarkAccessLost() => AccessState = AccessState.AccessLost;

    /// <summary>Provider outage: keep the last-known data, flag it as stale.</summary>
    public void MarkStale()
    {
        if (AccessState is AccessState.Accessible or AccessState.Archived)
        {
            AccessState = AccessState.Stale;
        }
    }

    public void MarkSuspended() => AccessState = AccessState.Suspended;
}
