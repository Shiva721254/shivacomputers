using System.Globalization;
using Microsoft.Data.Sqlite;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Domain;

namespace ShivaRescue.Infrastructure.Jobs;

/// <summary>The SQL of the job database, in one place. Every value goes in as a parameter, never as text.</summary>
internal static class JobSql
{
    /// <summary>Schema 1. Consents are append-only; a run and a document always belong to an existing job.</summary>
    public const string SchemaV1 = """
        CREATE TABLE jobs (
            job_number   TEXT PRIMARY KEY,
            customer_ref TEXT NOT NULL,
            stage        TEXT NOT NULL,
            created_at   TEXT NOT NULL,
            updated_at   TEXT NOT NULL
        );
        CREATE TABLE consents (
            id          INTEGER PRIMARY KEY,
            job_number  TEXT NOT NULL REFERENCES jobs(job_number),
            scope       TEXT NOT NULL,
            granted_by  TEXT NOT NULL,
            method      TEXT NOT NULL,
            granted_at  TEXT NOT NULL,
            expires_at  TEXT,
            revoked_at  TEXT,
            UNIQUE (job_number, scope, granted_at)
        );
        CREATE TABLE runs (
            id               INTEGER PRIMARY KEY,
            job_number       TEXT NOT NULL REFERENCES jobs(job_number),
            workflow_id      TEXT NOT NULL,
            workflow_version TEXT NOT NULL,
            outcome          TEXT NOT NULL,
            worst_status     TEXT NOT NULL,
            headline_status  TEXT NOT NULL,
            started_at       TEXT NOT NULL,
            completed_at     TEXT NOT NULL,
            findings         INTEGER NOT NULL,
            report_path      TEXT NOT NULL
        );
        CREATE TABLE documents (
            id         INTEGER PRIMARY KEY,
            job_number TEXT NOT NULL REFERENCES jobs(job_number),
            kind       TEXT NOT NULL,
            path       TEXT NOT NULL,
            created_at TEXT NOT NULL
        );
        CREATE INDEX runs_by_job ON runs(job_number, started_at);
        CREATE INDEX jobs_by_update ON jobs(updated_at);
        PRAGMA user_version = 1;
        """;

    public const string UpsertJob = """
        INSERT INTO jobs (job_number, customer_ref, stage, created_at, updated_at)
        VALUES ($job, $customer, $stage, $created, $now)
        ON CONFLICT (job_number) DO UPDATE SET stage = excluded.stage, updated_at = excluded.updated_at;
        """;

    public const string InsertConsent = """
        INSERT OR IGNORE INTO consents (job_number, scope, granted_by, method, granted_at, expires_at, revoked_at)
        VALUES ($job, $scope, $grantedBy, $method, $granted, $expires, $revoked);
        """;

    public const string InsertRun = """
        INSERT INTO runs (job_number, workflow_id, workflow_version, outcome, worst_status, headline_status, started_at, completed_at, findings, report_path)
        VALUES ($job, $workflow, $version, $outcome, $worst, $headline, $started, $completed, $findings, $report);
        """;

    public const string InsertDocument = "INSERT INTO documents (job_number, kind, path, created_at) VALUES ($job, $kind, $path, $created);";

    public const string Touch = "UPDATE jobs SET updated_at = $now WHERE job_number = $job;";

    private const string SummarySelect = """
        SELECT j.job_number, j.customer_ref, j.stage, j.created_at, j.updated_at,
               (SELECT COUNT(*) FROM runs r WHERE r.job_number = j.job_number),
               l.workflow_id, l.outcome, l.headline_status
        FROM jobs j
        LEFT JOIN runs l ON l.id = (SELECT MAX(id) FROM runs r WHERE r.job_number = j.job_number)
        """;

    public const string SummaryById = SummarySelect + " WHERE j.job_number = $job;";

    public const string Recent = SummarySelect + " ORDER BY j.updated_at DESC, j.job_number DESC LIMIT $limit;";

    public const string ConsentsByJob = "SELECT scope, granted_by, method, granted_at, expires_at, revoked_at FROM consents WHERE job_number = $job ORDER BY granted_at, id;";

    public const string RunsByJob = """
        SELECT workflow_id, workflow_version, outcome, worst_status, headline_status, started_at, completed_at, findings, report_path
        FROM runs WHERE job_number = $job ORDER BY started_at, id;
        """;

    public const string DocumentsByJob = "SELECT kind, path, created_at FROM documents WHERE job_number = $job ORDER BY created_at, id;";

    public const string ExpiredBefore = "SELECT job_number FROM jobs WHERE updated_at < $cutoff ORDER BY updated_at, job_number;";

    public const string DeleteDocumentsForJob = "DELETE FROM documents WHERE job_number = $job;";

    public const string DeleteRunsForJob = "DELETE FROM runs WHERE job_number = $job;";

    public const string DeleteConsentsForJob = "DELETE FROM consents WHERE job_number = $job;";

    public const string DeleteJob = "DELETE FROM jobs WHERE job_number = $job;";
}

/// <summary>Maps rows to records and records to parameters.</summary>
internal static class JobRows
{
    public static JobSummary Summary(SqliteDataReader row) => new(
        JobNumber.Parse(row.GetString(0)),
        row.GetString(1),
        Enum.Parse<JobStage>(row.GetString(2)),
        Time(row.GetString(3)),
        Time(row.GetString(4)),
        row.GetInt32(5),
        row.IsDBNull(6) ? null : row.GetString(6),
        row.IsDBNull(7) ? null : row.GetString(7),
        row.IsDBNull(8) ? null : Enum.Parse<FindingStatus>(row.GetString(8)));

    public static ConsentRecord Consent(SqliteDataReader row) =>
        new(Enum.Parse<ConsentScope>(row.GetString(0)), row.GetString(1), row.GetString(2), Time(row.GetString(3)), OptionalTime(row, 4))
        {
            RevokedAt = OptionalTime(row, 5),
        };

    public static JobRun Run(SqliteDataReader row) => new(
        row.GetString(0),
        row.GetString(1),
        row.GetString(2),
        Enum.Parse<FindingStatus>(row.GetString(3)),
        Enum.Parse<FindingStatus>(row.GetString(4)),
        Time(row.GetString(5)),
        Time(row.GetString(6)),
        row.GetInt32(7),
        row.GetString(8));

    public static JobDocument Document(SqliteDataReader row) => new(row.GetString(0), row.GetString(1), Time(row.GetString(2)));

    public static (string, object?)[] ConsentParameters(JobNumber job, ConsentRecord consent) =>
    [
        ("$job", job.Value), ("$scope", consent.Scope.ToString()), ("$grantedBy", consent.GrantedBy), ("$method", consent.Method),
        ("$granted", SqliteJobStore.Time(consent.GrantedAt)), ("$expires", Optional(consent.ExpiresAt)), ("$revoked", Optional(consent.RevokedAt)),
    ];

    public static (string, object?)[] RunParameters(JobNumber job, JobRun run) =>
    [
        ("$job", job.Value), ("$workflow", run.WorkflowId), ("$version", run.WorkflowVersion), ("$outcome", run.Outcome),
        ("$worst", run.WorstStatus.ToString()), ("$headline", run.HeadlineStatus.ToString()), ("$started", SqliteJobStore.Time(run.StartedAt)),
        ("$completed", SqliteJobStore.Time(run.CompletedAt)), ("$findings", run.Findings), ("$report", run.ReportPath),
    ];

    private static string? Optional(DateTimeOffset? value) => value is { } time ? SqliteJobStore.Time(time) : null;

    private static DateTimeOffset Time(string value) => DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static DateTimeOffset? OptionalTime(SqliteDataReader row, int column) => row.IsDBNull(column) ? null : Time(row.GetString(column));
}
