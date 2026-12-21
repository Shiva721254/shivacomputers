using Microsoft.Data.Sqlite;
using ShivaRescue.Application.Abstractions;
using ShivaRescue.Domain;
using ShivaRescue.Infrastructure.Jobs;

namespace ShivaRescue.UnitTests;

public sealed class JobStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = Fixtures.Now;
    private readonly string _root = Directory.CreateTempSubdirectory("shiva-jobs-").FullName;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void A_saved_job_comes_back_with_its_consent()
    {
        var store = SqliteJobStore.Open(_root);
        store.SaveJob(Job("CUST-001"), Now);

        var details = store.Details(JobNumber.Create(2026, 142))!;

        Assert.Equal(("CUST-001", JobStage.Diagnose, 0), (details.Summary.CustomerReference, details.Summary.Stage, details.Summary.Runs));
        var consent = Assert.Single(details.Consents);
        Assert.Equal((ConsentScope.Diagnose, "signed-intake-form", Now), (consent.Scope, consent.Method, consent.GrantedAt));
        Assert.Equal(Now.AddHours(24), consent.ExpiresAt);
    }

    [Fact]
    public void Saving_again_adds_only_new_consents()
    {
        var store = SqliteJobStore.Open(_root);
        var job = Job("CUST-001");
        store.SaveJob(job, Now);
        store.SaveJob(job, Now.AddMinutes(5));
        job.RecordConsent(new ConsentRecord(ConsentScope.CopyData, "CUST-001", "signed-intake-form", Now.AddMinutes(10)));
        store.SaveJob(job, Now.AddMinutes(10));

        Assert.Equal([ConsentScope.Diagnose, ConsentScope.CopyData], store.Details(job.Number)!.Consents.Select(c => c.Scope));
    }

    [Fact]
    public void A_job_number_cannot_be_reused_for_another_customer()
    {
        var store = SqliteJobStore.Open(_root);
        store.SaveJob(Job("CUST-001"), Now);

        var error = Assert.Throws<JobConflictException>(() => store.SaveJob(Job("CUST-999"), Now.AddMinutes(1)));

        Assert.Contains("CUST-001", error.Message, StringComparison.Ordinal);
        var details = store.Details(JobNumber.Create(2026, 142))!;
        Assert.Equal(("CUST-001", Now), (details.Summary.CustomerReference, details.Summary.UpdatedAt));
        Assert.Single(details.Consents);
    }

    [Fact]
    public void Runs_and_documents_are_listed_and_the_last_run_is_summarised()
    {
        var store = SqliteJobStore.Open(_root);
        var job = Job("CUST-001");
        store.SaveJob(job, Now);
        store.AddRun(job.Number, Run(FindingStatus.Error, Now.AddMinutes(1)), Now.AddMinutes(1));
        store.AddRun(job.Number, Run(FindingStatus.Critical, Now.AddMinutes(9)), Now.AddMinutes(9));
        store.AddDocument(job.Number, new JobDocument("customer-pdf-nl", "/vault/SC-2026-0142/report-nl.pdf", Now.AddMinutes(10)));

        var details = store.Details(job.Number)!;

        Assert.Equal((2, "completed", FindingStatus.Critical), (details.Summary.Runs, details.Summary.LastOutcome, details.Summary.LastHeadline));
        Assert.Equal(Now.AddMinutes(10), details.Summary.UpdatedAt);
        Assert.Equal("customer-pdf-nl", Assert.Single(details.Documents).Kind);
    }

    [Fact]
    public void Recent_jobs_come_newest_first_and_respect_the_limit()
    {
        var store = SqliteJobStore.Open(_root);
        for (var i = 1; i <= 5; i++)
        {
            store.SaveJob(Job("CUST-00" + i, sequence: i), Now.AddMinutes(i));
        }

        Assert.Equal(["SC-2026-0005", "SC-2026-0004", "SC-2026-0003"], store.Recent(3).Select(j => j.Job.Value));
    }

    [Fact]
    public void Text_with_quotes_is_stored_as_data_not_sql()
    {
        var store = SqliteJobStore.Open(_root);
        const string tricky = "CUST'); DROP TABLE jobs; --";
        store.SaveJob(Job(tricky), Now);

        Assert.Equal(tricky, store.Find(JobNumber.Create(2026, 142))!.CustomerReference);
    }

    [Fact]
    public void An_unknown_job_is_null()
    {
        var store = SqliteJobStore.Open(_root);
        Assert.Null(store.Find(JobNumber.Create(2026, 7)));
        Assert.Null(store.Details(JobNumber.Create(2026, 7)));
    }

    [Fact]
    public void A_database_from_a_newer_version_is_refused_instead_of_changed()
    {
        SqliteJobStore.Open(_root);
        using (var connection = new SqliteConnection($"Data Source={Path.Combine(_root, SqliteJobStore.FileName)};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version = 99;";
            command.ExecuteNonQuery();
        }

        Assert.Throws<InvalidDataException>(() => SqliteJobStore.Open(_root));
    }

    [Fact]
    public void The_database_file_is_readable_by_its_owner_only()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var store = SqliteJobStore.Open(_root);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(store.Path));
    }

    [Fact]
    public void Expired_jobs_and_their_children_are_pruned_while_recent_jobs_remain()
    {
        var store = SqliteJobStore.Open(_root);
        var oldJob = Job("CUST-OLD", sequence: 10);
        var newJob = Job("CUST-NEW", sequence: 11);
        store.SaveJob(oldJob, Now.AddDays(-120));
        store.AddRun(oldJob.Number, Run(FindingStatus.Pass, Now.AddDays(-120)), Now.AddDays(-120));
        store.AddDocument(oldJob.Number, new JobDocument("customer-pdf-en", "/vault/SC-2026-0010/report.pdf", Now.AddDays(-120)));
        store.SaveJob(newJob, Now.AddDays(-5));

        var cutoff = Now.AddDays(-90);
        Assert.Equal([oldJob.Number], store.ExpiredBefore(cutoff));
        Assert.Equal([oldJob.Number], store.DeleteExpiredBefore(cutoff));
        Assert.Null(store.Details(oldJob.Number));
        Assert.NotNull(store.Details(newJob.Number));
    }

    private static RepairJob Job(string customer, int sequence = 142)
    {
        var job = new RepairJob(JobNumber.Create(2026, sequence), customer, Now);
        job.RecordConsent(new ConsentRecord(ConsentScope.Diagnose, customer, "signed-intake-form", Now, Now.AddHours(24)));
        job.Advance(Now);
        return job;
    }

    private static JobRun Run(FindingStatus headline, DateTimeOffset at) =>
        new("full-diagnostics", "1.1", "completed", headline, headline, at, at.AddSeconds(12), 30, "/vault/SC-2026-0142/full-diagnostics.json");
}
