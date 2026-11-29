namespace Shiva.DevOps.Domain;

public enum PullRequestState
{
    Open = 0,
    Closed = 1,
    Merged = 2,
}

public enum PipelineStatus
{
    Queued = 0,
    InProgress = 1,
    Completed = 2,
}

public enum PipelineConclusion
{
    None = 0,
    Success = 1,
    Failure = 2,
    Cancelled = 3,
    Skipped = 4,
    TimedOut = 5,
    ActionRequired = 6,
    Neutral = 7,
}

/// <summary>Last observed state of a pull request (read-only mirror).</summary>
public sealed class PullRequestObservation
{
    private PullRequestObservation()
    {
        Title = string.Empty;
        HeadSha = string.Empty;
        BaseRef = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid RepositoryId { get; private set; }
    public int Number { get; private set; }
    public string Title { get; private set; }
    public PullRequestState State { get; private set; }
    public string HeadSha { get; private set; }
    public string BaseRef { get; private set; }
    public DateTimeOffset ObservedAt { get; private set; }

    public static PullRequestObservation Observe(Guid repositoryId, int number, string title, PullRequestState state,
        string headSha, string baseRef, DateTimeOffset observedAt)
    {
        var observation = new PullRequestObservation { Id = Guid.CreateVersion7(), RepositoryId = repositoryId };
        observation.Update(number, title, state, headSha, baseRef, observedAt);
        return observation;
    }

    public void Update(int number, string title, PullRequestState state, string headSha, string baseRef, DateTimeOffset observedAt)
    {
        if (number <= 0)
        {
            throw new DomainValidationException("number", "Pull request numbers are positive.");
        }

        if (ObservedAt != default && observedAt < ObservedAt)
        {
            return;
        }

        Number = number;
        Title = SafeText.Truncate(title, 256);
        State = state;
        HeadSha = GitHashes.Validate(headSha, "headSha");
        BaseRef = RefNames.Validate(baseRef);
        ObservedAt = observedAt.ToUniversalTime();
    }
}

/// <summary>Last observed state of a CI run attempt (e.g. a GitHub Actions workflow run).</summary>
public sealed class PipelineObservation
{
    private PipelineObservation()
    {
        HeadSha = string.Empty;
        Name = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid RepositoryId { get; private set; }
    public long ExternalRunId { get; private set; }
    public int Attempt { get; private set; }
    public string Name { get; private set; }
    public string HeadSha { get; private set; }
    public PipelineStatus Status { get; private set; }
    public PipelineConclusion Conclusion { get; private set; }
    public DateTimeOffset ObservedAt { get; private set; }

    public static PipelineObservation Observe(Guid repositoryId, long externalRunId, int attempt, string name, string headSha,
        PipelineStatus status, PipelineConclusion conclusion, DateTimeOffset observedAt)
    {
        if (attempt <= 0)
        {
            throw new DomainValidationException("attempt", "Run attempts start at 1.");
        }

        var observation = new PipelineObservation
        {
            Id = Guid.CreateVersion7(),
            RepositoryId = repositoryId,
            ExternalRunId = ExternalIds.Validate(externalRunId, "externalRunId"),
            Attempt = attempt,
        };
        observation.Update(name, headSha, status, conclusion, observedAt);
        return observation;
    }

    public void Update(string name, string headSha, PipelineStatus status, PipelineConclusion conclusion, DateTimeOffset observedAt)
    {
        if (ObservedAt != default && observedAt < ObservedAt)
        {
            return;
        }

        if (status != PipelineStatus.Completed && conclusion != PipelineConclusion.None)
        {
            throw new DomainValidationException("conclusion", "Only completed runs have a conclusion.");
        }

        Name = SafeText.Truncate(name, 200);
        HeadSha = GitHashes.Validate(headSha, "headSha");
        Status = status;
        Conclusion = conclusion;
        ObservedAt = observedAt.ToUniversalTime();
    }
}

public static class SafeText
{
    /// <summary>Removes control characters and limits length; provider text is never trusted.</summary>
    public static string Truncate(string? value, int max)
    {
        var clean = new string((value ?? string.Empty).Where(c => !char.IsControl(c)).ToArray()).Trim();
        return clean.Length <= max ? clean : clean[..max];
    }
}
