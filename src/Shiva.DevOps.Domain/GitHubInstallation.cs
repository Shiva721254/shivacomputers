namespace Shiva.DevOps.Domain;

/// <summary>Synthetic data is generated locally; GitHub is a real provider (disabled in Phase 1).</summary>
public enum ProviderMode
{
    Synthetic = 0,
    GitHub = 1,
}

public enum InstallationStatus
{
    Active = 0,
    Restricted = 1,
    Suspended = 2,
}

/// <summary>A GitHub App installation that the observer may read from.</summary>
public sealed class GitHubInstallation
{
    private GitHubInstallation()
    {
        AppRegistrationRef = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }

    /// <summary>Reference to an app registration held outside this database; never a secret.</summary>
    public string AppRegistrationRef { get; private set; }
    public long InstallationId { get; private set; }
    public ProviderMode ProviderMode { get; private set; }
    public InstallationStatus Status { get; private set; }

    public static GitHubInstallation Create(Guid accountId, string appRegistrationRef, long installationId, ProviderMode mode)
    {
        if (string.IsNullOrWhiteSpace(appRegistrationRef) || appRegistrationRef.Length > 100 || appRegistrationRef.Any(char.IsControl))
        {
            throw new DomainValidationException("appRegistrationRef", "Invalid app registration reference.");
        }

        return new GitHubInstallation
        {
            Id = Guid.CreateVersion7(),
            AccountId = accountId,
            AppRegistrationRef = appRegistrationRef,
            InstallationId = ExternalIds.Validate(installationId, "installationId"),
            ProviderMode = mode,
            Status = InstallationStatus.Active,
        };
    }

    public void SetStatus(InstallationStatus status) => Status = status;
}
