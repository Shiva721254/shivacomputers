namespace Shiva.DevOps.Domain;

public enum RepositoryVisibility
{
    Public = 0,
    Private = 1,
    Internal = 2,
}

/// <summary>
/// A repository known to the catalog. Identity is (provider, external ID); names can change on rename or transfer.
/// </summary>
public sealed class Repository
{
    public const int NameMaxLength = 140;

    private Repository()
    {
        Name = string.Empty;
        DefaultBranch = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid AccountId { get; private set; }
    public ProviderKind Provider { get; private set; }
    public long ExternalId { get; private set; }

    /// <summary>Full name, e.g. owner/name.</summary>
    public string Name { get; private set; }
    public RepositoryVisibility Visibility { get; private set; }
    public string DefaultBranch { get; private set; }
    public bool Archived { get; private set; }
    public ProviderMode ProviderMode { get; private set; }
    public DateTimeOffset ObservedAt { get; private set; }
    public long Version { get; private set; }

    public static Repository Discover(Guid accountId, long externalId, string name, RepositoryVisibility visibility,
        string defaultBranch, bool archived, ProviderMode mode, DateTimeOffset observedAt) => new()
    {
        Id = Guid.CreateVersion7(),
        AccountId = accountId,
        Provider = ProviderKind.GitHub,
        ExternalId = ExternalIds.Validate(externalId, "externalId"),
        Name = ValidateName(name),
        Visibility = visibility,
        DefaultBranch = RefNames.Validate(defaultBranch),
        Archived = archived,
        ProviderMode = mode,
        ObservedAt = observedAt.ToUniversalTime(),
        Version = 1,
    };

    /// <summary>Updates mutable metadata from a newer observation; the identity is preserved.</summary>
    public bool ApplyObservation(Guid accountId, string name, RepositoryVisibility visibility, string defaultBranch,
        bool archived, DateTimeOffset observedAt)
    {
        if (observedAt < ObservedAt)
        {
            return false; // older data never overwrites newer data
        }

        AccountId = accountId;
        Name = ValidateName(name);
        Visibility = visibility;
        DefaultBranch = RefNames.Validate(defaultBranch);
        Archived = archived;
        ObservedAt = observedAt.ToUniversalTime();
        Version++;
        return true;
    }

    public static string ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > NameMaxLength || name.Count(c => c == '/') != 1
            || name.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)) || name.Contains("..", StringComparison.Ordinal))
        {
            throw new DomainValidationException("name", "Repository names have the form owner/name.");
        }

        return name;
    }
}
