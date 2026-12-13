namespace Shiva.DevOps.Domain;

public enum DeliveryState
{
    Pending = 0,
    Pushed = 1,
    Delivered = 2,
    Failed = 3,
    Cancelled = 4,
}

/// <summary>
/// SDM-P04-F04 delivery of an integrated candidate to GitHub: a deterministic commit (baseline + verified patch) is
/// pushed to the grant's approved target ref, which must not exist yet, and a pull request into the binding's baseline
/// ref is opened. Merging always stays with the owner. Created by the Integrate decision; processed by the delivery
/// worker with a lease; every step is idempotent so a retry cannot duplicate or overwrite anything.
/// </summary>
public sealed class Delivery
{
    public const int MaxAttempts = 5;

    private Delivery()
    {
        CandidateDigest = TargetRef = BaseRef = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid ExecutionId { get; private set; }
    public Guid CandidateId { get; private set; }
    public string CandidateDigest { get; private set; }
    public string TargetRef { get; private set; }
    public string BaseRef { get; private set; }
    public DateTimeOffset CommitTime { get; private set; }
    public DeliveryState State { get; private set; }
    public string? CommitSha { get; private set; }
    public long? PullRequestNumber { get; private set; }
    public string? PullRequestUrl { get; private set; }
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }
    public DateTimeOffset NextAttemptAt { get; private set; }
    public string? LeaseOwner { get; private set; }
    public DateTimeOffset? LeaseExpiresAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static Delivery Plan(ExecutionCandidate candidate, ExecutionRequest execution, string baseRef, DateTimeOffset decidedAt)
    {
        var now = GovText.Micro(decidedAt);
        return new Delivery
        {
            Id = Guid.CreateVersion7(),
            ProjectId = candidate.ProjectId,
            ExecutionId = candidate.ExecutionId,
            CandidateId = candidate.Id,
            CandidateDigest = candidate.Digest,
            TargetRef = execution.TargetRef,
            BaseRef = baseRef,
            CommitTime = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, TimeSpan.Zero),
            State = DeliveryState.Pending,
            NextAttemptAt = now,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public bool IsDue(DateTimeOffset now) =>
        State is DeliveryState.Pending or DeliveryState.Pushed && NextAttemptAt <= now && (LeaseExpiresAt is null || LeaseExpiresAt <= now);

    public void Claim(string worker, DateTimeOffset now, TimeSpan lease)
    {
        LeaseOwner = worker;
        LeaseExpiresAt = GovText.Micro(now + lease);
        Attempts++;
        UpdatedAt = GovText.Micro(now);
    }

    public void MarkPushed(string commitSha, DateTimeOffset now)
    {
        CommitSha = commitSha;
        State = DeliveryState.Pushed;
        UpdatedAt = GovText.Micro(now);
    }

    public void MarkDelivered(long number, string url, DateTimeOffset now)
    {
        PullRequestNumber = number;
        PullRequestUrl = url;
        State = DeliveryState.Delivered;
        Release(now, null);
    }

    /// <summary>Transient problems retry with backoff; permanent ones (or too many attempts) end the delivery.</summary>
    public void Fail(string error, bool permanent, DateTimeOffset now)
    {
        if (permanent || Attempts >= MaxAttempts)
        {
            State = DeliveryState.Failed;
        }

        NextAttemptAt = GovText.Micro(now + TimeSpan.FromMinutes(Math.Pow(2, Math.Min(Attempts, 6))));
        Release(now, error.Length > 500 ? error[..500] : error);
    }

    /// <summary>Held (emergency stop or GitHub writes off): no attempt is consumed; checked again in a minute.</summary>
    public void Hold(DateTimeOffset now, string reason)
    {
        Attempts = Math.Max(0, Attempts - 1);
        NextAttemptAt = GovText.Micro(now + TimeSpan.FromMinutes(1));
        Release(now, reason);
    }

    /// <summary>True while a worker holds the lease; owner actions wait until it is released or has expired.</summary>
    public bool IsLeased(DateTimeOffset now) => LeaseExpiresAt is { } expires && expires > now;

    /// <summary>A delivery can be cancelled until it is delivered (or already cancelled).</summary>
    public bool CanCancel => State is DeliveryState.Pending or DeliveryState.Pushed or DeliveryState.Failed;

    /// <summary>
    /// Owner retry of a failed delivery: the attempt budget starts again and the next run is due now. A delivery whose
    /// commit is already on GitHub resumes at the pull request step; pushing again is idempotent in any case.
    /// </summary>
    public void Retry(DateTimeOffset now)
    {
        if (State != DeliveryState.Failed)
        {
            throw new InvalidOperationException("Only a failed delivery can be retried.");
        }

        State = CommitSha is null ? DeliveryState.Pending : DeliveryState.Pushed;
        Attempts = 0;
        NextAttemptAt = GovText.Micro(now);
        Release(now, null);
    }

    /// <summary>Owner cancel: the worker never picks the delivery up again. A branch already pushed stays on GitHub.</summary>
    public void Cancel(DateTimeOffset now, string reason)
    {
        if (!CanCancel)
        {
            throw new InvalidOperationException("This delivery can no longer be cancelled.");
        }

        State = DeliveryState.Cancelled;
        Release(now, "Cancelled by owner: " + reason);
    }

    public void Release(DateTimeOffset now, string? error)
    {
        LastError = error;
        LeaseOwner = null;
        LeaseExpiresAt = null;
        UpdatedAt = GovText.Micro(now);
    }
}
