using Microsoft.EntityFrameworkCore;
using Npgsql;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace Shiva.DevOps.Tests;

/// <summary>Real PostgreSQL: migration, constraints, role separation and audit immutability.</summary>
[Collection("database")]
public sealed class PersistenceTests
{
    [Fact]
    [Trait("Scenario", "P01-T19")]
    [Trait("Scenario", "P02-R01-T01")]
    public async Task InitialMigrationCreatesTheSixteenApplicationTablesAndIdentityTables()
    {
        // Historical assertion (SDM-P02-R01-F01): applies to exactly the initial migration, explicitly targeted on an
        // isolated empty database. Later additive migrations are verified separately (GovernancePersistenceTests).
        await using var db = await TestDatabase.CreateAtMigrationAsync(TestDatabase.InitialMigration);
        var tables = await db.ScalarAsync<long>("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'sdm' AND table_type = 'BASE TABLE'");
        var expected = new[]
        {
            "projects", "project_memberships", "github_accounts", "github_installations", "repositories", "project_repositories",
            "installation_repositories", "repository_refs", "pull_request_observations", "pipeline_observations", "sync_jobs", "sync_runs",
            "sync_inventory_entries", "audit_events", "system_settings", "outbox_messages",
        };
        foreach (var table in expected)
        {
            Assert.Equal(1L, await db.ScalarAsync<long>($"SELECT count(*) FROM information_schema.tables WHERE table_schema = 'sdm' AND table_name = '{table}'"));
        }

        Assert.Equal(16 + 7 + 1, tables); // 16 application + 7 Identity + EF migrations history
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.__ef_migrations_history"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.identity_users")); // no built-in accounts
        Assert.Equal(TestDatabase.InitialMigration, await db.ScalarAsync<string>("SELECT \"MigrationId\" FROM sdm.__ef_migrations_history"));
    }

    [Fact]
    [Trait("Scenario", "P01-T20")]
    public async Task ForeignKeyUniqueAndCheckConstraintsAreEnforced()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var harness = new ServiceHarness(db);
        var installation = await harness.SeedInstallationAsync();

        // Foreign key: repository for a non-existent account.
        var fk = await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync(
            $"INSERT INTO sdm.repositories (id, account_id, provider, external_id, name, visibility, default_branch, archived, provider_mode, observed_at, version) " +
            $"VALUES ('{Guid.NewGuid()}', '{Guid.NewGuid()}', 'GitHub', 5, 'a/b', 'Private', 'main', false, 'Synthetic', now(), 1)"));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, fk.SqlState);

        // Unique: same provider + external ID twice.
        var account = await db.ScalarAsync<Guid>("SELECT id FROM sdm.github_accounts LIMIT 1");
        var insertRepo = $"INSERT INTO sdm.repositories (id, account_id, provider, external_id, name, visibility, default_branch, archived, provider_mode, observed_at, version) VALUES ('{{0}}', '{account}', 'GitHub', 777, 'a/b', 'Private', 'main', false, 'Synthetic', now(), 1)";
        await db.ExecAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture, insertRepo, Guid.NewGuid()));
        var unique = await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture, insertRepo, Guid.NewGuid())));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, unique.SqlState);

        // Check constraints: negative external ID, bad hash, unknown enum, negative counters, invalid JSON payload.
        foreach (var sql in new[]
        {
            $"INSERT INTO sdm.github_accounts (id, provider, external_id, login, account_type) VALUES ('{Guid.NewGuid()}', 'GitHub', -1, 'x', 'User')",
            $"INSERT INTO sdm.github_accounts (id, provider, external_id, login, account_type) VALUES ('{Guid.NewGuid()}', 'GitLab', 9, 'x', 'User')",
            $"INSERT INTO sdm.repository_refs (id, repository_id, ref_name, commit_sha, observed_at) SELECT '{Guid.NewGuid()}', id, 'main', 'NOTHEX', now() FROM sdm.repositories LIMIT 1",
            $"INSERT INTO sdm.sync_jobs (id, installation_id, state, idempotency_key, request_fingerprint, requested_by, attempts, next_attempt_at, fencing_version, created_at, updated_at) VALUES ('{Guid.NewGuid()}', '{installation.Id}', 'Queued', 'key-12345', 'f', 'u', -1, now(), 0, now(), now())",
            $"INSERT INTO sdm.outbox_messages (id, event_type, payload, state, attempts, retry_at, created_at) VALUES ('{Guid.NewGuid()}', 'x', '[1]', 'Pending', 0, now(), now())",
        })
        {
            var check = await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync(sql));
            Assert.Equal(PostgresErrorCodes.CheckViolation, check.SqlState);
        }

        // Scoped idempotency uniqueness.
        var job = $"INSERT INTO sdm.sync_jobs (id, installation_id, state, idempotency_key, request_fingerprint, requested_by, attempts, next_attempt_at, fencing_version, created_at, updated_at) VALUES ('{{0}}', '{installation.Id}', 'Queued', 'same-key-1', 'f', 'u', 0, now(), 0, now(), now())";
        await db.ExecAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture, job, Guid.NewGuid()));
        var dup = await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture, job, Guid.NewGuid())));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, dup.SqlState);
    }

    [Fact]
    [Trait("Scenario", "P01-T19")]
    public async Task RuntimeRoleCannotChangeTheSchema()
    {
        await using var db = await TestDatabase.CreateAsync();
        foreach (var sql in new[]
        {
            "CREATE TABLE sdm.intruder (id int)",
            "ALTER TABLE sdm.projects ADD COLUMN intruder int",
            "DROP TABLE sdm.system_settings",
            "CREATE TABLE public.intruder (id int)",
        })
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync(sql));
            Assert.Contains(ex.SqlState, new[] { PostgresErrorCodes.InsufficientPrivilege, "42501" });
        }
    }

    [Fact]
    [Trait("Scenario", "P01-T37")]
    public async Task AuditHistoryIsAppendOnlyEvenForTheSchemaOwner()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var harness = new ServiceHarness(db);
        await harness.SeedInstallationAsync(); // writes an audit event
        Assert.True(await db.ScalarAsync<long>("SELECT count(*) FROM sdm.audit_events") >= 1);

        foreach (var connection in new[] { db.AppConnection, db.MigratorConnection })
        {
            foreach (var sql in new[] { "UPDATE sdm.audit_events SET outcome = 'Failed'", "DELETE FROM sdm.audit_events", "TRUNCATE sdm.audit_events" })
            {
                var ex = await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync(sql, connection));
                Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
            }
        }

        Assert.True(await db.ScalarAsync<long>("SELECT count(*) FROM sdm.audit_events") >= 1);
    }

    [Fact]
    [Trait("Scenario", "P01-T38")]
    public async Task BackupRoleIsReadOnly()
    {
        await using var db = await TestDatabase.CreateAsync();
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.projects", db.BackupConnection));
        var ex = await Assert.ThrowsAsync<PostgresException>(() =>
            db.ExecAsync($"INSERT INTO sdm.system_settings (key, value, version, updated_at) VALUES ('x.y', 'v', 1, now())", db.BackupConnection));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, ex.SqlState);
    }

    [Fact]
    [Trait("Scenario", "P01-T20")]
    public async Task ProjectOptimisticConcurrencyIsEnforcedByTheDatabase()
    {
        await using var db = await TestDatabase.CreateAsync();
        await using var harness = new ServiceHarness(db);
        var project = Project.Create("CONC", "Concurrency", DateTimeOffset.UtcNow);
        await harness.DbAsync(async ctx =>
        {
            ctx.Projects.Add(project);
            await ctx.SaveChangesAsync();
            return 0;
        });

        // Two contexts load version 1; the second save must fail.
        await using var scope1 = ((IServiceProvider)harness.Services).CreateAsyncScope();
        await using var scope2 = ((IServiceProvider)harness.Services).CreateAsyncScope();
        var a = await scope1.ServiceProvider.GetRequiredService<SdmDbContext>().Projects.SingleAsync(p => p.Id == project.Id);
        var b = await scope2.ServiceProvider.GetRequiredService<SdmDbContext>().Projects.SingleAsync(p => p.Id == project.Id);
        a.Update(1, "Writer A", null, DateTimeOffset.UtcNow);
        b.Update(1, "Writer B", null, DateTimeOffset.UtcNow);
        await scope1.ServiceProvider.GetRequiredService<SdmDbContext>().SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => scope2.ServiceProvider.GetRequiredService<SdmDbContext>().SaveChangesAsync());
    }
}
