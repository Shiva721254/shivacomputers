using System.Text.RegularExpressions;

namespace Shiva.DevOps.Domain;

public enum ProviderKind
{
    GitHub = 0,
}

public enum GitHubAccountType
{
    User = 0,
    Organization = 1,
}

/// <summary>A GitHub user or organization identified by its immutable numeric ID.</summary>
public sealed partial class GitHubAccount
{
    private GitHubAccount()
    {
        Login = string.Empty;
    }

    public Guid Id { get; private set; }
    public ProviderKind Provider { get; private set; }
    public long ExternalId { get; private set; }
    public string Login { get; private set; }
    public GitHubAccountType AccountType { get; private set; }

    public static GitHubAccount Create(long externalId, string login, GitHubAccountType type) => new()
    {
        Id = Guid.CreateVersion7(),
        Provider = ProviderKind.GitHub,
        ExternalId = ExternalIds.Validate(externalId, "externalId"),
        Login = ValidateLogin(login),
        AccountType = type,
    };

    /// <summary>Logins may change; the external ID never does.</summary>
    public void Rename(string login) => Login = ValidateLogin(login);

    public static string ValidateLogin(string login)
    {
        if (login is null || !LoginPattern().IsMatch(login))
        {
            throw new DomainValidationException("login", "Invalid GitHub account login.");
        }

        return login;
    }

    [GeneratedRegex("^[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})$", RegexOptions.CultureInvariant)]
    private static partial Regex LoginPattern();
}

public static class ExternalIds
{
    public static long Validate(long value, string field)
    {
        if (value <= 0)
        {
            throw new DomainValidationException(field, "External IDs are positive integers.");
        }

        return value;
    }
}
