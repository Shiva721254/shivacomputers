using System.Text.RegularExpressions;

namespace Shiva.DevOps.Domain;

public enum ProjectStatus
{
    Active = 0,
    Paused = 1,
    Archived = 2,
}

/// <summary>An internal project that groups repositories. Owned by Shiva DevOps Manager, not by GitHub.</summary>
public sealed partial class Project
{
    public const int CodeMaxLength = 32;
    public const int NameMaxLength = 120;

    private Project()
    {
        Code = string.Empty;
        Name = string.Empty;
    }

    public Guid Id { get; private set; }
    public string Code { get; private set; }
    public string Name { get; private set; }
    public ProjectStatus Status { get; private set; }

    /// <summary>Optimistic concurrency version; incremented on every change.</summary>
    public long Version { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static Project Create(string code, string name, DateTimeOffset now)
    {
        var project = new Project
        {
            Id = Guid.CreateVersion7(),
            Code = ValidateCode(code),
            Name = ValidateName(name),
            Status = ProjectStatus.Active,
            Version = 1,
            CreatedAt = now.ToUniversalTime(),
            UpdatedAt = now.ToUniversalTime(),
        };
        return project;
    }

    /// <summary>Applies an update when the caller holds the current version.</summary>
    public void Update(long expectedVersion, string? name, ProjectStatus? status, DateTimeOffset now)
    {
        if (expectedVersion != Version)
        {
            throw new StaleVersionException(Version);
        }

        if (name is not null)
        {
            Name = ValidateName(name);
        }

        if (status is not null)
        {
            if (!Enum.IsDefined(status.Value))
            {
                throw new DomainValidationException("status", "Unknown project status.");
            }

            Status = status.Value;
        }

        Version++;
        UpdatedAt = now.ToUniversalTime();
    }

    public static string ValidateCode(string code)
    {
        var value = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (!CodePattern().IsMatch(value))
        {
            throw new DomainValidationException("code", "Use 2–32 characters: A–Z, 0–9 and hyphens, starting with a letter.");
        }

        return value;
    }

    public static string ValidateName(string name)
    {
        var value = (name ?? string.Empty).Trim();
        if (value.Length is < 2 or > NameMaxLength || value.Any(char.IsControl))
        {
            throw new DomainValidationException("name", $"Use 2–{NameMaxLength} printable characters.");
        }

        return value;
    }

    [GeneratedRegex("^[A-Z][A-Z0-9-]{1,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}

/// <summary>Configuration value with optimistic concurrency (table system_settings).</summary>
public sealed partial class SystemSetting
{
    private SystemSetting()
    {
        Key = string.Empty;
        Value = string.Empty;
    }

    public string Key { get; private set; }
    public string Value { get; private set; }
    public long Version { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static SystemSetting Create(string key, string value, DateTimeOffset now)
    {
        if (!KeyPattern().IsMatch(key ?? string.Empty))
        {
            throw new DomainValidationException("key", "Setting keys use lowercase letters, digits, dots and hyphens.");
        }

        if (value is null || value.Length > 2000 || value.Any(char.IsControl))
        {
            throw new DomainValidationException("value", "Setting values are at most 2000 printable characters.");
        }

        return new SystemSetting { Key = key!, Value = value, Version = 1, UpdatedAt = now.ToUniversalTime() };
    }

    /// <summary>Replaces the value; the version moves on so concurrent writers are detected.</summary>
    public void Update(string value, DateTimeOffset now)
    {
        if (value is null || value.Length > 2000 || value.Any(char.IsControl))
        {
            throw new DomainValidationException("value", "Setting values are at most 2000 printable characters.");
        }

        Value = value;
        Version++;
        UpdatedAt = now.ToUniversalTime();
    }

    [GeneratedRegex("^[a-z][a-z0-9.-]{1,99}$", RegexOptions.CultureInvariant)]
    private static partial Regex KeyPattern();
}

public class DomainValidationException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}

public sealed class StaleVersionException(long currentVersion) : Exception("The resource was changed by someone else.")
{
    public long CurrentVersion { get; } = currentVersion;
}
