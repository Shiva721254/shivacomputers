using ShivaRescue.Domain;

namespace ShivaRescue.Application.Abstractions;

/// <summary>One line in the list of jobs: enough to find a job again and see how it ended.</summary>
/// <param name="CustomerReference">Reference only, never a name or address (data minimisation).</param>
/// <param name="LastHeadline">Customer headline of the last run (see the PDF report); null before the first run.</param>
public sealed record JobSummary(
    JobNumber Job,
    string CustomerReference,
    JobStage Stage,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int Runs,
    string? LastWorkflow,
    string? LastOutcome,
    FindingStatus? LastHeadline);

/// <summary>One workflow run of a job, pointing at its JSON report.</summary>
public sealed record JobRun(
    string WorkflowId,
    string WorkflowVersion,
    string Outcome,
    FindingStatus WorstStatus,
    FindingStatus HeadlineStatus,
    DateTimeOffset StartedAt,
    DateTimeOffset CompletedAt,
    int Findings,
    string ReportPath);

/// <summary>A file produced for the job, for example the Dutch customer PDF.</summary>
public sealed record JobDocument(string Kind, string Path, DateTimeOffset CreatedAt);

/// <summary>Everything stored about one job: consents (with method and time), runs and documents.</summary>
public sealed record JobDetails(JobSummary Summary, IReadOnlyList<ConsentRecord> Consents, IReadOnlyList<JobRun> Runs, IReadOnlyList<JobDocument> Documents);

/// <summary>Outcome of an AVG/GDPR retention prune run against the local job database and reports folder.</summary>
public sealed record JobPruneResult(DateTimeOffset CutoffUtc, bool DryRun, IReadOnlyList<JobNumber> Jobs, int DirectoriesRemoved);

/// <summary>
/// The local repair-job database (development plan: "local repair-job database", architecture specification:
/// SQLite where supported). It records what happened; the JSON reports and the audit log stay the evidence.
/// </summary>
public interface IJobStore
{
    JobSummary? Find(JobNumber job);

    JobDetails? Details(JobNumber job);

    /// <summary>Most recently updated first.</summary>
    IReadOnlyList<JobSummary> Recent(int limit);

    /// <summary>Creates the job, or updates its stage; consents not stored yet are added. Refuses a different customer.</summary>
    /// <exception cref="JobConflictException">The job number already belongs to another customer reference.</exception>
    void SaveJob(RepairJob job, DateTimeOffset now);

    void AddRun(JobNumber job, JobRun run, DateTimeOffset now);

    void AddDocument(JobNumber job, JobDocument document);

    /// <summary>Jobs whose last update is strictly earlier than <paramref name="cutoff"/>.</summary>
    IReadOnlyList<JobNumber> ExpiredBefore(DateTimeOffset cutoff);

    /// <summary>Deletes jobs (and their consents, runs and documents) updated strictly before <paramref name="cutoff"/>.</summary>
    IReadOnlyList<JobNumber> DeleteExpiredBefore(DateTimeOffset cutoff);
}

/// <summary>A job number was reused for another customer; nothing was written.</summary>
public sealed class JobConflictException : InvalidOperationException
{
    public JobConflictException()
    {
    }

    public JobConflictException(string message)
        : base(message)
    {
    }

    public JobConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
