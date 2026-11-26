using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

public static class Roles
{
    /// <summary>Local administrator; global authority; MFA required for owner operations.</summary>
    public const string Owner = "Owner";

    /// <summary>Global marker for users that hold project-scoped Observer/Auditor memberships.</summary>
    public const string Member = "Member";

    /// <summary>Non-human synchronization identity used only by the worker (audit actor system:sync-worker).</summary>
    public const string SyncService = "SyncService";

    public static readonly IReadOnlyList<string> All = [Owner, Member, SyncService];
}

public static class Policies
{
    /// <summary>Any signed-in user whose session is valid.</summary>
    public const string Authenticated = "authenticated";

    /// <summary>Owner role with a completed MFA challenge in this session.</summary>
    public const string OwnerMfa = "owner-mfa";

    public const string MfaClaimType = "sdm:mfa";
    public const string SessionIssuedClaimType = "sdm:issued";
}

/// <summary>Server-side resource authorization. Every protected read goes through these checks.</summary>
public sealed class AccessEvaluator(IProjectStore projects)
{
    public async Task<bool> CanReadProjectAsync(Actor actor, Guid projectId, CancellationToken ct)
    {
        if (actor.IsOwner && actor.MfaSatisfied)
        {
            return true;
        }

        return actor.UserId is { } userId && await projects.GetMembershipRoleAsync(projectId, userId, ct) is not null;
    }

    public async Task<bool> CanReadRepositoryAsync(Actor actor, Guid repositoryId, CancellationToken ct)
    {
        if (actor.IsOwner && actor.MfaSatisfied)
        {
            return true;
        }

        return actor.UserId is { } userId && await projects.IsRepositoryVisibleToAsync(repositoryId, userId, ct);
    }

    /// <summary>
    /// Audit scope: owner sees everything; auditors see events for their projects; observers see nothing.
    /// Returns null for "everything".
    /// </summary>
    public async Task<IReadOnlyCollection<Guid>?> AuditScopeAsync(Actor actor, CancellationToken ct)
    {
        if (actor.IsOwner && actor.MfaSatisfied)
        {
            return null;
        }

        if (actor.UserId is not { } userId)
        {
            return [];
        }

        var scope = new List<Guid>();
        foreach (var projectId in await projects.GetMemberProjectIdsAsync(userId, ct))
        {
            if (await projects.GetMembershipRoleAsync(projectId, userId, ct) == ProjectRole.Auditor)
            {
                scope.Add(projectId);
            }
        }

        return scope;
    }

    /// <summary>Owner operations need the Owner role and MFA in the current session.</summary>
    public static bool IsOwnerOperationAllowed(Actor actor) => actor.IsOwner && actor.MfaSatisfied;
}
