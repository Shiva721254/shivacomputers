using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Infrastructure;

/// <summary>Failure modes that tests and the local demo can inject into the synthetic provider.</summary>
public enum SyntheticFault
{
    None = 0,
    IncompleteInventory = 1,
    PermissionDenied = 2,
    RateLimited = 3,
    Outage = 4,
    InvalidSchema = 5,
}

/// <summary>Mutable synthetic provider state (singleton). All data is invented and labelled synthetic.</summary>
public sealed class SyntheticProviderState
{
    public const long AccountExternalId = 990_000_001;
    public const string AccountLogin = "synthetic-shiva";
    public const long InstallationExternalId = 77_000_001;
    public const string AppRegistrationRef = "synthetic-observer";

    private readonly Lock gate = new();
    private List<ObservedRepository> repositories = DefaultRepositories();

    public SyntheticFault Fault { get; set; }

    public TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Optional artificial delay per inventory call, used to exercise leases and restarts.</summary>
    public TimeSpan Delay { get; set; }

    public IReadOnlyList<ObservedRepository> Repositories
    {
        get
        {
            lock (gate)
            {
                return repositories.ToList();
            }
        }
    }

    public void Replace(IEnumerable<ObservedRepository> items)
    {
        lock (gate)
        {
            repositories = items.ToList();
        }
    }

    public void Reset()
    {
        lock (gate)
        {
            repositories = DefaultRepositories();
        }

        Fault = SyntheticFault.None;
        Delay = TimeSpan.Zero;
    }

    public static ObservedAccount Account => new(AccountExternalId, AccountLogin, GitHubAccountType.Organization);

    public static List<ObservedRepository> DefaultRepositories() =>
    [
        new(990_100_001, Account, $"{AccountLogin}/demo-website", RepositoryVisibility.Public, "main", false),
        new(990_100_002, Account, $"{AccountLogin}/demo-api", RepositoryVisibility.Private, "main", false),
        new(990_100_003, Account, $"{AccountLogin}/demo-mobile", RepositoryVisibility.Private, "develop", false),
        new(990_100_004, Account, $"{AccountLogin}/demo-legacy", RepositoryVisibility.Private, "master", true),
    ];

    /// <summary>Deterministic fake hex IDs derived from the repository and a label.</summary>
    public static string Sha(long repositoryId, string label) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{repositoryId}:{label}")))[..40]; // fake 40-hex object ID, not security
}

/// <summary>Default observer: reads only from <see cref="SyntheticProviderState"/>. Never touches the network.</summary>
public sealed class SyntheticGitHubObserver(SyntheticProviderState state, TimeProvider time) : IGitHubObserver
{
    public ProviderMode Mode => ProviderMode.Synthetic;

    public async Task<ObserverResult<ObservedRepository>> GetRepositoriesAsync(InstallationReference installation, CancellationToken cancellationToken)
    {
        if (state.Delay > TimeSpan.Zero)
        {
            await Task.Delay(state.Delay, cancellationToken);
        }

        var now = time.GetUtcNow();
        return state.Fault switch
        {
            SyntheticFault.PermissionDenied => ObserverResult<ObservedRepository>.Fail(ObserverError.PermissionDenied, Mode, now),
            SyntheticFault.RateLimited => ObserverResult<ObservedRepository>.Fail(ObserverError.RateLimited, Mode, now, state.RetryAfter),
            SyntheticFault.Outage => ObserverResult<ObservedRepository>.Fail(ObserverError.ProviderUnavailable, Mode, now),
            SyntheticFault.InvalidSchema => ObserverResult<ObservedRepository>.Fail(ObserverError.InvalidResponse, Mode, now),
            SyntheticFault.IncompleteInventory => new ObserverResult<ObservedRepository>(ObservationStatus.Partial,
                state.Repositories.Take(Math.Max(0, state.Repositories.Count - 1)).ToList(), ObserverError.None, Mode, now),
            _ => ObserverResult<ObservedRepository>.Ok(state.Repositories, Mode, now),
        };
    }

    public Task<ObserverResult<ObservedRepository>> GetRepositoryAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken)
    {
        var found = state.Repositories.Where(r => r.ExternalId == repository.ExternalId).ToList();
        return Task.FromResult(found.Count == 0
            ? ObserverResult<ObservedRepository>.Fail(ObserverError.NotFound, Mode, time.GetUtcNow())
            : ObserverResult<ObservedRepository>.Ok(found, Mode, time.GetUtcNow()));
    }

    public Task<ObserverResult<ObservedRef>> GetRefsAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken)
    {
        var id = repository.ExternalId;
        var branch = state.Repositories.FirstOrDefault(r => r.ExternalId == id)?.DefaultBranch ?? "main";
        IReadOnlyList<ObservedRef> refs =
        [
            new(branch, SyntheticProviderState.Sha(id, branch), SyntheticProviderState.Sha(id, branch + ":tree")),
            new("feature/synthetic-change", SyntheticProviderState.Sha(id, "feature"), null),
        ];
        return Task.FromResult(ObserverResult<ObservedRef>.Ok(refs, Mode, time.GetUtcNow()));
    }

    public Task<ObserverResult<ObservedPullRequest>> GetPullRequestsAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken)
    {
        var id = repository.ExternalId;
        IReadOnlyList<ObservedPullRequest> pulls =
        [
            new(1, "[synthetic] Add feature", PullRequestState.Open, SyntheticProviderState.Sha(id, "feature"), "main"),
            new(2, "[synthetic] Earlier change", PullRequestState.Merged, SyntheticProviderState.Sha(id, "earlier"), "main"),
        ];
        return Task.FromResult(ObserverResult<ObservedPullRequest>.Ok(pulls, Mode, time.GetUtcNow()));
    }

    public Task<ObserverResult<ObservedPipeline>> GetPipelinesAsync(InstallationReference installation, RepositoryReference repository, CancellationToken cancellationToken)
    {
        var id = repository.ExternalId;
        IReadOnlyList<ObservedPipeline> runs =
        [
            new((id * 10) + 1, 1, "[synthetic] Tests", SyntheticProviderState.Sha(id, "earlier"), PipelineStatus.Completed, PipelineConclusion.Success),
            new((id * 10) + 2, 1, "[synthetic] Tests", SyntheticProviderState.Sha(id, "feature"), PipelineStatus.Completed, PipelineConclusion.Failure),
            new((id * 10) + 2, 2, "[synthetic] Tests", SyntheticProviderState.Sha(id, "feature"), PipelineStatus.InProgress, PipelineConclusion.None),
        ];
        return Task.FromResult(ObserverResult<ObservedPipeline>.Ok(runs, Mode, time.GetUtcNow()));
    }
}

/// <summary>Creates the synthetic account and installation, and provisions owners explicitly. Never creates defaults.</summary>
public sealed class SdmSetup(SdmDbContext db, UserManager<AppUser> users, RoleManager<AppRole> roles, TimeProvider time)
{
    public async Task EnsureRolesAsync(CancellationToken ct)
    {
        foreach (var role in Roles.All)
        {
            if (!await roles.RoleExistsAsync(role))
            {
                var result = await roles.CreateAsync(new AppRole(role));
                if (!result.Succeeded)
                {
                    throw new InvalidOperationException($"Could not create role {role}.");
                }
            }
        }

        ct.ThrowIfCancellationRequested();
    }

    /// <summary>Creates the synthetic account and installation once. Idempotent.</summary>
    public async Task<GitHubInstallation> EnsureSyntheticInstallationAsync(CancellationToken ct)
    {
        var account = await db.GitHubAccounts.FirstOrDefaultAsync(a => a.ExternalId == SyntheticProviderState.AccountExternalId, ct);
        if (account is null)
        {
            account = GitHubAccount.Create(SyntheticProviderState.AccountExternalId, SyntheticProviderState.AccountLogin, GitHubAccountType.Organization);
            db.GitHubAccounts.Add(account);
        }

        var installation = await db.GitHubInstallations.FirstOrDefaultAsync(i => i.InstallationId == SyntheticProviderState.InstallationExternalId, ct);
        if (installation is null)
        {
            installation = GitHubInstallation.Create(account.Id, SyntheticProviderState.AppRegistrationRef, SyntheticProviderState.InstallationExternalId, ProviderMode.Synthetic);
            db.GitHubInstallations.Add(installation);
            db.AuditEvents.Add(AuditEvent.Record("system:setup", "installation.synthetic.created", AuditOutcome.Succeeded, "setup", time.GetUtcNow()));
        }

        await db.SaveChangesAsync(ct);
        return installation;
    }

    /// <summary>
    /// P05-F01 operator command: records the real installation of the read-only GitHub App so the worker can sync it.
    /// Only in <c>Observer:Mode=GitHub</c>, and only the installation named in the configuration. Idempotent.
    /// The account id is GitHub's numeric user/organization id, which later syncs match on.
    /// </summary>
    public async Task<string> RegisterGitHubInstallationAsync(GitHubRead.GitHubReadOptions options, long installationId, ObservedAccount owner, CancellationToken ct)
    {
        if (!options.Enabled || installationId != options.InstallationId)
        {
            throw new InvalidOperationException("Set Observer:Mode=GitHub and use the installation id from GitHub:Read:InstallationId.");
        }

        var account = await EnsureGitHubAccountAsync(owner, ct);
        var existing = await db.GitHubInstallations.FirstOrDefaultAsync(i => i.InstallationId == installationId && i.ProviderMode == ProviderMode.GitHub, ct);
        if (existing is not null)
        {
            return existing.AccountId == account.Id ? $"Installation {installationId} is already registered ({existing.Id})." : throw new InvalidOperationException("This installation is registered for another account.");
        }

        var installation = GitHubInstallation.Create(account.Id, $"github-read-app-{options.AppId}", installationId, ProviderMode.GitHub);
        db.GitHubInstallations.Add(installation);
        db.AuditEvents.Add(AuditEvent.Record("system:setup", "installation.github.registered", AuditOutcome.Succeeded, "setup", time.GetUtcNow(), detail: $"installation {installationId}"));
        await db.SaveChangesAsync(ct);
        return $"Installation {installationId} registered for {owner.Login} ({installation.Id}). Start a sync in SDM.";
    }

    private async Task<GitHubAccount> EnsureGitHubAccountAsync(ObservedAccount owner, CancellationToken ct)
    {
        var account = await db.GitHubAccounts.FirstOrDefaultAsync(a => a.Provider == ProviderKind.GitHub && a.ExternalId == owner.ExternalId, ct);
        if (account is not null)
        {
            return account;
        }

        account = GitHubAccount.Create(owner.ExternalId, owner.Login, owner.Type);
        db.GitHubAccounts.Add(account);
        return account;
    }

    /// <summary>Explicit owner provisioning. The password comes from the operator, never from source or defaults.</summary>
    public async Task<AppUser> ProvisionUserAsync(string email, string password, string role, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("A password must be supplied explicitly (SDM_PROVISION_PASSWORD).");
        }

        await EnsureRolesAsync(ct);
        if (await users.FindByEmailAsync(email) is not null)
        {
            throw new InvalidOperationException("A user with this email already exists.");
        }

        var user = new AppUser { Id = Guid.CreateVersion7(), UserName = email, Email = email, EmailConfirmed = true, CreatedAt = time.GetUtcNow() };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            throw new InvalidOperationException("User not created: " + string.Join("; ", created.Errors.Select(e => e.Code)));
        }

        await users.AddToRoleAsync(user, role);
        db.AuditEvents.Add(AuditEvent.Record("system:setup", "user.provisioned", AuditOutcome.Succeeded, "setup", time.GetUtcNow(), detail: $"role {role}"));
        await db.SaveChangesAsync(ct);
        return user;
    }

    public async Task GrantMembershipAsync(Guid projectId, Guid userId, ProjectRole role, CancellationToken ct)
    {
        db.ProjectMemberships.Add(ProjectMembership.Grant(projectId, userId, role, time.GetUtcNow()));
        db.AuditEvents.Add(AuditEvent.Record("system:setup", "project.membership.granted", AuditOutcome.Succeeded, "setup", time.GetUtcNow(), projectId, detail: role.ToString()));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// P04-F08 operator command: gives an existing non-owner account a project role (Auditor reviews candidates). Owners
    /// cannot be members (they already have full access) and an account gets at most one membership per project.
    /// </summary>
    public async Task<string> GrantMembershipByEmailAsync(string email, string projectCode, ProjectRole role, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(email) ?? throw new InvalidOperationException("No user with this email.");
        if (await users.IsInRoleAsync(user, Roles.Owner))
        {
            throw new InvalidOperationException("Owners already have full access; use a separate account for independent reviews.");
        }

        var project = await db.Projects.SingleOrDefaultAsync(p => p.Code == projectCode, ct) ?? throw new InvalidOperationException("No project with this code.");
        if (await db.ProjectMemberships.AnyAsync(m => m.ProjectId == project.Id && m.UserId == user.Id, ct))
        {
            throw new InvalidOperationException("This account is already a member of the project.");
        }

        await GrantMembershipAsync(project.Id, user.Id, role, ct);
        return $"{email} is now {role} on {project.Code}.";
    }
}
