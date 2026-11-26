using System.Text.Json.Serialization;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

public sealed record Page<T>(IReadOnlyList<T> Items, string? NextCursor);

public sealed record PageRequest(string? Cursor, int Limit)
{
    public const int MaxLimit = 100;

    public static PageRequest Create(string? cursor, int? limit) =>
        new(cursor, Math.Clamp(limit ?? 50, 1, MaxLimit));

    public Guid? AfterId => Cursors.Decode(Cursor);
}

public static class Cursors
{
    public static string Encode(Guid id) => Convert.ToBase64String(id.ToByteArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static Guid? Decode(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor))
        {
            return null;
        }

        try
        {
            var padded = cursor.Replace('-', '+').Replace('_', '/');
            padded += new string('=', (4 - (padded.Length % 4)) % 4);
            var bytes = Convert.FromBase64String(padded);
            return bytes.Length == 16 ? new Guid(bytes) : throw new DomainValidationException("cursor", "Invalid cursor.");
        }
        catch (FormatException)
        {
            throw new DomainValidationException("cursor", "Invalid cursor.");
        }
    }
}

public sealed record MeDto(Guid Id, string Email, IReadOnlyList<string> Roles, bool MfaEnabled, bool MfaSatisfied, DateTimeOffset SessionIssuedAt, DateTimeOffset SessionExpiresAt);

public sealed record ProjectDto(Guid Id, string Code, string Name, string Status, long Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int RepositoryCount);

public sealed record CreateProjectRequest(string Code, string Name);

public sealed record UpdateProjectRequest(string? Name, string? Status);

public sealed record AssociateRepositoryRequest(Guid RepositoryId);

public sealed record ObservationDto(DateTimeOffset ObservedAt, bool IsStale, string ProviderMode);

public sealed record RepositoryDto(
    Guid Id,
    string Provider,
    [property: JsonPropertyName("externalId")] string ExternalId,
    string Name,
    string Visibility,
    string DefaultBranch,
    string AccessState,
    ObservationDto Observation,
    IReadOnlyList<string> ProjectCodes);

public sealed record RefDto(string Name, string CommitSha, string? TreeSha, DateTimeOffset ObservedAt);

public sealed record PullRequestDto(int Number, string Title, string State, string HeadSha, string BaseRef, DateTimeOffset ObservedAt);

public sealed record PipelineDto(string ExternalRunId, int Attempt, string Name, string HeadSha, string Status, string Conclusion, DateTimeOffset ObservedAt);

public sealed record InstallationDto(Guid Id, string AccountLogin, string InstallationId, string ProviderMode, string Status, int RepositoryCount, SyncJobDto? LastJob);

public sealed record SyncRequest(string IdempotencyKey);

public sealed record SyncAcceptedDto(Guid JobId, string State, string ProviderMode, string StatusUrl);

public sealed record SyncJobDto(
    Guid Id,
    Guid InstallationId,
    string State,
    int Attempts,
    DateTimeOffset NextAttemptAt,
    string? LastErrorCode,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    SyncRunDto? LastRun);

public sealed record SyncRunDto(Guid Id, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt, string? Disposition, bool CompleteInventory, string? ErrorCode);

public sealed record AuditEventDto(Guid Id, string Actor, Guid OperationId, string EventType, Guid? ProjectId, Guid? RepositoryId, string Outcome, string CorrelationId, string? Detail, DateTimeOffset CreatedAt);

public sealed record HealthDto(string Status, string Database, string ProviderMode, DateTimeOffset CheckedAt, string Version);

/// <summary>Who is acting, as established by the authentication layer.</summary>
public sealed record Actor(Guid? UserId, bool IsOwner, bool MfaSatisfied, string CorrelationId)
{
    public string AuditName => UserId is { } id ? $"user:{id}" : "anonymous";

    public static Actor System(string component, string correlationId) => new(null, false, false, correlationId) { SystemName = component };

    public string? SystemName { get; init; }

    public string Name => SystemName is null ? AuditName : $"system:{SystemName}";
}

/// <summary>Application results map 1:1 onto API status codes.</summary>
public enum ResultStatus
{
    Ok = 0,
    Created = 1,
    Accepted = 2,
    NotFound = 3,
    Forbidden = 4,
    Conflict = 5,
    PreconditionFailed = 6,
    Invalid = 7,
}

public sealed record Result<T>(ResultStatus Status, T? Value, string? Code = null, string? Detail = null)
{
    public static Result<T> Success(T value, ResultStatus status = ResultStatus.Ok) => new(status, value);

    public static Result<T> Error(ResultStatus status, string code, string detail) => new(status, default, code, detail);
}
