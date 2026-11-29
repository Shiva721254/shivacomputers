using System.Text.RegularExpressions;

namespace Shiva.DevOps.Domain;

/// <summary>An observed branch head.</summary>
public sealed class RepositoryRef
{
    private RepositoryRef()
    {
        RefName = string.Empty;
        CommitSha = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid RepositoryId { get; private set; }
    public string RefName { get; private set; }
    public string CommitSha { get; private set; }
    public string? TreeSha { get; private set; }
    public DateTimeOffset ObservedAt { get; private set; }

    public static RepositoryRef Observe(Guid repositoryId, string refName, string commitSha, string? treeSha, DateTimeOffset observedAt) => new()
    {
        Id = Guid.CreateVersion7(),
        RepositoryId = repositoryId,
        RefName = RefNames.Validate(refName),
        CommitSha = GitHashes.Validate(commitSha, "commitSha"),
        TreeSha = treeSha is null ? null : GitHashes.Validate(treeSha, "treeSha"),
        ObservedAt = observedAt.ToUniversalTime(),
    };

    public void Update(string commitSha, string? treeSha, DateTimeOffset observedAt)
    {
        if (observedAt < ObservedAt)
        {
            return;
        }

        CommitSha = GitHashes.Validate(commitSha, "commitSha");
        TreeSha = treeSha is null ? null : GitHashes.Validate(treeSha, "treeSha");
        ObservedAt = observedAt.ToUniversalTime();
    }
}

/// <summary>Git object IDs: lowercase hexadecimal, 40 (SHA-1) or 64 (SHA-256) characters.</summary>
public static partial class GitHashes
{
    public static string Validate(string value, string field)
    {
        if (value is null || !HashPattern().IsMatch(value))
        {
            throw new DomainValidationException(field, "Git object IDs are 40 or 64 lowercase hexadecimal characters.");
        }

        return value;
    }

    public static bool IsValid(string? value) => value is not null && HashPattern().IsMatch(value);

    [GeneratedRegex("^(?:[0-9a-f]{40}|[0-9a-f]{64})$", RegexOptions.CultureInvariant)]
    private static partial Regex HashPattern();
}

public static class RefNames
{
    /// <summary>Conservative subset of git check-ref-format for branch names.</summary>
    public static string Validate(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name.StartsWith('/') || name.EndsWith('/')
            || name.EndsWith(".lock", StringComparison.Ordinal) || name.Contains("..", StringComparison.Ordinal)
            || name.Contains("@{", StringComparison.Ordinal)
            || name.Any(c => char.IsControl(c) || c is ' ' or '~' or '^' or ':' or '?' or '*' or '[' or '\\'))
        {
            throw new DomainValidationException("ref", "Invalid branch name.");
        }

        return name;
    }
}
