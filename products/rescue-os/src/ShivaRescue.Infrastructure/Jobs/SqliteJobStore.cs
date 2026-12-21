using System.Globalization;
using Microsoft.Data.Sqlite;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Domain;

namespace ShivaRescue.Infrastructure.Jobs;

/// <summary>
/// The repair-job database in one SQLite file next to the job folders (in the encrypted vault on the rescue
/// system). Each call opens a short connection, so the CLI and the app can use the file one after the other.
/// The schema is versioned with <c>PRAGMA user_version</c>; the file is readable by its owner only.
/// </summary>
public sealed class SqliteJobStore : IJobStore
{
    public const string FileName = "shiva-jobs.db";
    public const int SchemaVersion = 1;
    private readonly string _connectionString;

    private SqliteJobStore(string path)
    {
        Path = path;
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path, ForeignKeys = true, Pooling = false }.ToString();
    }

    public string Path { get; }

    /// <summary>Opens (and if needed creates) <c>shiva-jobs.db</c> in <paramref name="reportsRoot"/>.</summary>
    public static SqliteJobStore Open(string reportsRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reportsRoot);
        Directory.CreateDirectory(reportsRoot);
        var store = new SqliteJobStore(System.IO.Path.Combine(reportsRoot, FileName));
        store.Migrate();
        RestrictToOwner(store.Path);
        return store;
    }

    public JobSummary? Find(JobNumber job)
    {
        using var connection = OpenConnection();
        using var command = Command(connection, JobSql.SummaryById, ("$job", job.Value));
        using var reader = command.ExecuteReader();
        return reader.Read() ? JobRows.Summary(reader) : null;
    }

    public JobDetails? Details(JobNumber job)
    {
        if (Find(job) is not { } summary)
        {
            return null;
        }

        using var connection = OpenConnection();
        var consents = ReadAll(connection, JobSql.ConsentsByJob, job, JobRows.Consent);
        var runs = ReadAll(connection, JobSql.RunsByJob, job, JobRows.Run);
        var documents = ReadAll(connection, JobSql.DocumentsByJob, job, JobRows.Document);
        return new JobDetails(summary, consents, runs, documents);
    }

    public IReadOnlyList<JobSummary> Recent(int limit)
    {
        using var connection = OpenConnection();
        using var command = Command(connection, JobSql.Recent, ("$limit", Math.Clamp(limit, 1, 1000)));
        using var reader = command.ExecuteReader();
        var result = new List<JobSummary>();
        while (reader.Read())
        {
            result.Add(JobRows.Summary(reader));
        }

        return result;
    }

    public void SaveJob(RepairJob job, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(job);
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        EnsureSameCustomer(connection, job);
        Execute(connection, JobSql.UpsertJob, ("$job", job.Number.Value), ("$customer", job.CustomerReference), ("$stage", job.Stage.ToString()), ("$created", Time(job.CreatedAt)), ("$now", Time(now)));
        foreach (var consent in job.Consents)
        {
            Execute(connection, JobSql.InsertConsent, JobRows.ConsentParameters(job.Number, consent));
        }

        transaction.Commit();
    }

    public void AddRun(JobNumber job, JobRun run, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(run);
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        Execute(connection, JobSql.InsertRun, JobRows.RunParameters(job, run));
        Execute(connection, JobSql.Touch, ("$job", job.Value), ("$now", Time(now)));
        transaction.Commit();
    }

    public void AddDocument(JobNumber job, JobDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        Execute(connection, JobSql.InsertDocument, ("$job", job.Value), ("$kind", document.Kind), ("$path", document.Path), ("$created", Time(document.CreatedAt)));
        Execute(connection, JobSql.Touch, ("$job", job.Value), ("$now", Time(document.CreatedAt)));
        transaction.Commit();
    }

    public IReadOnlyList<JobNumber> ExpiredBefore(DateTimeOffset cutoff)
    {
        using var connection = OpenConnection();
        return ReadExpired(connection, cutoff);
    }

    public IReadOnlyList<JobNumber> DeleteExpiredBefore(DateTimeOffset cutoff)
    {
        using var connection = OpenConnection();
        using var transaction = connection.BeginTransaction();
        var expired = ReadExpired(connection, cutoff);
        foreach (var job in expired)
        {
            DeleteJobRows(connection, job);
        }

        transaction.Commit();
        return expired;
    }

    internal static string Time(DateTimeOffset value) => value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static List<JobNumber> ReadExpired(SqliteConnection connection, DateTimeOffset cutoff)
    {
        using var command = Command(connection, JobSql.ExpiredBefore, ("$cutoff", Time(cutoff)));
        using var reader = command.ExecuteReader();
        var jobs = new List<JobNumber>();
        while (reader.Read())
        {
            jobs.Add(JobNumber.Parse(reader.GetString(0)));
        }

        return jobs;
    }

    private static void DeleteJobRows(SqliteConnection connection, JobNumber job)
    {
        Execute(connection, JobSql.DeleteDocumentsForJob, ("$job", job.Value));
        Execute(connection, JobSql.DeleteRunsForJob, ("$job", job.Value));
        Execute(connection, JobSql.DeleteConsentsForJob, ("$job", job.Value));
        Execute(connection, JobSql.DeleteJob, ("$job", job.Value));
    }

    private void Migrate()
    {
        using var connection = OpenConnection();
        using var check = Command(connection, "PRAGMA user_version;");
        var version = Convert.ToInt32(check.ExecuteScalar(), CultureInfo.InvariantCulture);
        if (version > SchemaVersion)
        {
            throw new InvalidDataException($"{Path} has schema {version}; this tool knows up to {SchemaVersion}. Use a newer Shiva Rescue OS.");
        }

        if (version < 1)
        {
            using var transaction = connection.BeginTransaction();
            Execute(connection, JobSql.SchemaV1);
            transaction.Commit();
        }
    }

    private static void EnsureSameCustomer(SqliteConnection connection, RepairJob job)
    {
        using var command = Command(connection, "SELECT customer_ref FROM jobs WHERE job_number = $job;", ("$job", job.Number.Value));
        if (command.ExecuteScalar() is string existing && !string.Equals(existing, job.CustomerReference, StringComparison.Ordinal))
        {
            throw new JobConflictException($"Job {job.Number} already belongs to customer reference '{existing}', not '{job.CustomerReference}'. Use a new job number.");
        }
    }

    private SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private static List<T> ReadAll<T>(SqliteConnection connection, string sql, JobNumber job, Func<SqliteDataReader, T> map)
    {
        using var command = Command(connection, sql, ("$job", job.Value));
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    private static void Execute(SqliteConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = Command(connection, sql, parameters);
        command.ExecuteNonQuery();
    }

    private static SqliteCommand Command(SqliteConnection connection, string sql, params (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return command;
    }

    private static void RestrictToOwner(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }
}
