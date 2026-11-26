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

/// <summary>Phase 2 governance access levels for one project (P02-D02). There is no new IAM role.</summary>
public enum GovAccess
{
    /// <summary>No access: treated exactly like a missing resource (404).</summary>
    None = 0,

    /// <summary>Owner role without a completed MFA challenge: privileged reads and all mutations are refused (403).</summary>
    OwnerWithoutMfa = 1,

    /// <summary>Project Observer: planning reads and redacted counts only.</summary>
    Observer = 2,

    /// <summary>Project Auditor: planning reads plus detailed proposals, grants, policies and handoffs.</summary>
    Auditor = 3,

    /// <summary>Owner with MFA: all governance reads and writes.</summary>
    Owner = 4,
}

public enum GovNeed
{
    Read = 0,
    Detail = 1,
    Owner = 2,
}

public static class GovernanceAccess
{
    public const int RecentSessionMinutes = 10;

    /// <summary>
    /// Server-derived level. Service identities never authorize anything; an Owner without MFA keeps only the
    /// project membership they may hold, and otherwise gets an explicit MFA refusal.
    /// </summary>
    public static GovAccess Resolve(GovCaller caller, bool projectExists, ProjectRole? membership)
    {
        if (!projectExists || caller.Actor.UserId is null || caller.IsSyncService)
        {
            return GovAccess.None;
        }

        if (caller.Actor.IsOwner && caller.Actor.MfaSatisfied)
        {
            return GovAccess.Owner;
        }

        return membership switch
        {
            ProjectRole.Auditor => GovAccess.Auditor,
            ProjectRole.Observer => GovAccess.Observer,
            _ => caller.Actor.IsOwner ? GovAccess.OwnerWithoutMfa : GovAccess.None,
        };
    }

    /// <summary>Returns null when allowed, else (status, code).</summary>
    public static (int Status, string Code)? Check(GovAccess level, GovNeed need) => (level, need) switch
    {
        (GovAccess.None, _) => (404, "not_found"),
        (GovAccess.OwnerWithoutMfa, _) => (403, "mfa_required"),
        (GovAccess.Owner, _) => null,
        (GovAccess.Auditor, GovNeed.Read or GovNeed.Detail) => null,
        (GovAccess.Observer, GovNeed.Read) => null,
        _ => (403, "forbidden"),
    };

    /// <summary>
    /// Recent-session proxy (P02-D03): the trusted session-issued claim must be within ten minutes of server time and
    /// not in the future. It is not proof that a fresh TOTP challenge happened at this moment.
    /// </summary>
    public static bool IsRecentSession(GovCaller caller, DateTimeOffset now) =>
        caller.SessionIssuedAt is { } issued && issued <= now.AddSeconds(30) && now - issued <= TimeSpan.FromMinutes(RecentSessionMinutes);
}
