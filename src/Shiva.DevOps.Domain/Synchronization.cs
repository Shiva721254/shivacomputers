namespace Shiva.DevOps.Domain;

public enum SyncJobState
{
    Queued = 0,
    Running = 1,
    Retrying = 2,
    Succeeded = 3,
    Partial = 4,
    Blocked = 5,
    Failed = 6,
}

public enum SyncDisposition
{
    Complete = 0,
    Partial = 1,
    RateLimited = 2,
    PermissionDenied = 3,
    ProviderUnavailable = 4,
    InvalidResponse = 5,
    StaleLease = 6,
}

/// <summary>A durable request to synchronize one installation. Persisted before any work is dispatched.</summary>
public sealed class SyncJob
{
    public const int MaxAttempts = 3;

    /// <summary>Error code of a job that used all attempts, through ordinary retries or expired-lease recovery.</summary>
    public const string AttemptsExhaustedCode = "attempts_exhausted";

    /// <summary>True when another claim would exceed the attempt budget.</summary>
    public static bool IsExhausted(int attempts) => attempts >= MaxAttempts;

    private SyncJob()
    {
        IdempotencyKey = string.Empty;
        RequestFingerprint = string.Empty;
        RequestedBy = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid InstallationId { get; private set; }
    public SyncJobState State { get; private set; }
    public string IdempotencyKey { get; private set; }

    /// <summary>Hash of the authorized request parameters; same key with different parameters is a conflict.</summary>
    public string RequestFingerprint { get; private set; }
    public string RequestedBy { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset NextAttemptAt { get; private set; }
    public string? LeaseOwner { get; private set; }
    public DateTimeOffset? LeaseUntil { get; private set; }

    /// <summary>Monotonic token; every new lease increments it, so a stale worker can never write.</summary>
    public long FencingVersion { get; private set; }
    public string? LastErrorCode { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static SyncJob Request(Guid installationId, string idempotencyKey, string fingerprint, string requestedBy, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length is < 8 or > 100 || idempotencyKey.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
        {
            throw new DomainValidationException("idempotencyKey", "Idempotency keys are 8–100 visible characters.");
        }

        return new SyncJob
        {
            Id = Guid.CreateVersion7(),
            InstallationId = installationId,
            State = SyncJobState.Queued,
            IdempotencyKey = idempotencyKey,
            RequestFingerprint = fingerprint,
            RequestedBy = requestedBy,
            NextAttemptAt = now.ToUniversalTime(),
            CreatedAt = now.ToUniversalTime(),
            UpdatedAt = now.ToUniversalTime(),
        };
    }

    public static bool IsTerminal(SyncJobState state) =>
        state is SyncJobState.Succeeded or SyncJobState.Partial or SyncJobState.Blocked or SyncJobState.Failed;

    /// <summary>
    /// Bounded exponential backoff with jitter. Provider Retry-After wins when longer. Capped at 15 minutes.
    /// </summary>
    public static TimeSpan Backoff(int attempt, TimeSpan? retryAfter, double jitter)
    {
        var baseSeconds = Math.Min(900, 5 * Math.Pow(2, Math.Max(0, attempt - 1)));
        var withJitter = baseSeconds * (0.8 + (0.4 * Math.Clamp(jitter, 0, 1)));
        var delay = TimeSpan.FromSeconds(withJitter);
        if (retryAfter is { } ra && ra > delay)
        {
            delay = ra;
        }

        return delay > TimeSpan.FromMinutes(15) ? TimeSpan.FromMinutes(15) : delay;
    }
}

/// <summary>One execution attempt of a sync job.</summary>
public sealed class SyncRun
{
    private SyncRun()
    {
    }

    public Guid Id { get; private set; }
    public Guid JobId { get; private set; }
    public long FencingVersion { get; private set; }
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }
    public SyncDisposition? Disposition { get; private set; }
    public bool CompleteInventory { get; private set; }
    public string? ErrorCode { get; private set; }

    public static SyncRun Start(Guid jobId, long fencingVersion, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(), JobId = jobId, FencingVersion = fencingVersion, StartedAt = now.ToUniversalTime() };

    public void Finish(SyncDisposition disposition, bool completeInventory, string? errorCode, DateTimeOffset now)
    {
        Disposition = disposition;
        CompleteInventory = completeInventory;
        ErrorCode = errorCode;
        FinishedAt = now.ToUniversalTime();
    }
}

/// <summary>What a run observed for one repository.</summary>
public sealed class SyncInventoryEntry
{
    private SyncInventoryEntry()
    {
    }

    public Guid RunId { get; private set; }
    public Guid RepositoryId { get; private set; }
    public AccessState ObservedAccessState { get; private set; }

    public static SyncInventoryEntry Create(Guid runId, Guid repositoryId, AccessState state) =>
        new() { RunId = runId, RepositoryId = repositoryId, ObservedAccessState = state };
}

public enum OutboxState
{
    Pending = 0,
    Dispatched = 1,
    Failed = 2,
}

/// <summary>Transactional outbox message, written in the same transaction as the state change it announces.</summary>
public sealed class OutboxMessage
{
    private OutboxMessage()
    {
        EventType = string.Empty;
        Payload = string.Empty;
    }

    public Guid Id { get; private set; }
    public string EventType { get; private set; }

    /// <summary>JSON payload with identifiers only; validated as JSON by the database.</summary>
    public string Payload { get; private set; }
    public OutboxState State { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset RetryAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static OutboxMessage Create(string eventType, string jsonPayload, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        EventType = SafeText.Truncate(eventType, 80),
        Payload = jsonPayload,
        State = OutboxState.Pending,
        RetryAt = now.ToUniversalTime(),
        CreatedAt = now.ToUniversalTime(),
    };

    public void MarkDispatched() => State = OutboxState.Dispatched;

    public void MarkRetry(DateTimeOffset retryAt)
    {
        Attempts++;
        State = Attempts >= 5 ? OutboxState.Failed : OutboxState.Pending;
        RetryAt = retryAt.ToUniversalTime();
    }
}
