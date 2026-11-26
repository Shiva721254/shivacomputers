using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shiva.DevOps.Application;
using Shiva.DevOps.Infrastructure;

namespace Shiva.DevOps.Tests;

/// <summary>Migrations, ACLs, triggers, composite keys, real PostgreSQL concurrency and transaction failure injection.</summary>
[Collection("database")]
public sealed class GovernancePersistenceTests
{
    public const string InitialMigration = "20261126094439_InitialFoundation";

    public static readonly string[] GovernanceTables =
    [
        "milestones", "requirements", "requirement_revisions", "development_tasks", "task_dependencies", "task_requirement_links", "task_repositories",
        "approval_proposals", "proposal_tasks", "proposal_decisions", "execution_grants", "grant_scope_entries", "grant_operations", "grant_gates",
        "grant_revocations", "governance_controls", "governance_idempotency", "governance_policies", "policy_assignments", "architecture_decisions",
        "risk_records", "handoff_checkpoints",
    ];

    public static readonly string[] AppendOnly =
    [
        "requirements", "requirement_revisions", "approval_proposals", "proposal_tasks", "proposal_decisions", "execution_grants", "grant_scope_entries",
        "grant_operations", "grant_gates", "grant_revocations", "governance_policies", "policy_assignments", "architecture_decisions", "handoff_checkpoints",
    ];

    private static async Task MigrateToAsync(TestDatabase db, string? target)
    {
        var options = new DbContextOptionsBuilder<SdmDbContext>()
            .UseNpgsql(db.MigratorConnection, n => n.MigrationsHistoryTable("__ef_migrations_history", SdmDbContext.Schema)).Options;
        await using var context = new SdmDbContext(options);
        await context.GetService<IMigrator>().MigrateAsync(target);
    }

    [Fact]
    [Trait("Scenario", "P02-T50")]
    [Trait("Scenario", "P01-T19")]
    public async Task FreshInstallCreates38ApplicationTables()
    {
        await using var db = await TestDatabase.CreateAsync();
        var all = await db.ScalarAsync<long>("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'sdm' AND table_type = 'BASE TABLE'");
        Assert.Equal(38 + 7 + 1, all);   // 16 Phase 1 + 22 governance application tables, 7 Identity, EF history
        foreach (var t in GovernanceTables)
        {
            Assert.Equal(1L, await db.ScalarAsync<long>($"SELECT count(*) FROM information_schema.tables WHERE table_schema = 'sdm' AND table_name = '{t}'"));
        }

        Assert.Equal(2L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.__ef_migrations_history"));
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.governance_controls WHERE scope_key = 'global' AND NOT is_stopped AND epoch = 1"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.identity_users"));

        // The exact historical initial migration on its own still yields the original 16 + 7 + 1 layout.
        await using var initial = await TestDatabase.CreateAsync(migrate: false);
        await MigrateToAsync(initial, InitialMigration);
        Assert.Equal(16 + 7 + 1, await initial.ScalarAsync<long>("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'sdm' AND table_type = 'BASE TABLE'"));
        Assert.Equal(1L, await initial.ScalarAsync<long>("SELECT count(*) FROM sdm.__ef_migrations_history"));
    }

    [Fact]
    [Trait("Scenario", "P02-T51")]
    public async Task UpgradeFromInitialMigrationPreservesRowsAclAndTriggers()
    {
        await using var db = await TestDatabase.CreateAsync(migrate: false);
        await MigrateToAsync(db, InitialMigration);
        await using (var h = new ServiceHarness(db))
        {
            var installation = await h.SeedInstallationAsync();
            await h.RequestSyncAsync(installation.Id, "upgrade-sync-0001");
            Assert.True(await h.Worker.RunOnceAsync(CancellationToken.None));
        }

        async Task<string> Snapshot() => string.Join(";", await Task.WhenAll(new[] { "projects", "repositories", "repository_refs", "sync_jobs", "sync_runs", "audit_events", "installation_repositories" }
            .Select(async t => $"{t}={await db.ScalarAsync<long>($"SELECT count(*) FROM sdm.{t}")}")));
        var before = await Snapshot();
        var refsBefore = await db.ScalarAsync<string>("SELECT string_agg(ref_name || ':' || commit_sha, ',' ORDER BY ref_name, commit_sha) FROM sdm.repository_refs");
        Assert.NotEqual("", refsBefore);

        await MigrateToAsync(db, null);   // additive GovernanceFoundation with the separate migrator role
        Assert.Equal(before, await Snapshot());
        Assert.Equal(refsBefore, await db.ScalarAsync<string>("SELECT string_agg(ref_name || ':' || commit_sha, ',' ORDER BY ref_name, commit_sha) FROM sdm.repository_refs"));
        Assert.Equal(46L, await db.ScalarAsync<long>("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'sdm' AND table_type = 'BASE TABLE'"));
        Assert.False(await db.ScalarAsync<bool>("SELECT has_table_privilege('sdm_app', 'sdm.audit_events', 'UPDATE')"));
        await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync("DELETE FROM sdm.audit_events", db.MigratorConnection));

        // The upgraded database serves governance.
        await using var h2 = new ServiceHarness(db);
        Assert.Equal(1L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.governance_controls"));
    }

    [Fact]
    [Trait("Scenario", "P02-T31")]
    public async Task RuntimeRoleCannotRewriteImmutableRows()
    {
        await using var f = await GovFlow.StartAsync();
        var (_, _, grantId) = await f.GrantAsync();
        await f.Post($"{f.P}/grants/{grantId}/revoke", new { reason = "r" });
        await f.Post($"{f.P}/handoffs", new { summary = "s", nextAction = "n", evidenceReferences = Array.Empty<object>() }, expected: HttpStatusCode.Created);
        var pol = await f.Post($"{f.P}/policies", new { code = "POL", expectedLatestRevision = 0, profile = new { allowedOperations = new[] { "LocalImplement" }, allowedRefPrefixes = new[] { "feature/" }, protectedPaths = Array.Empty<string>(), maxGrantHours = 24, maxScopeEntries = 10, requireIndependentReview = false } }, expected: HttpStatusCode.Created);
        await f.Post($"{f.P}/policy-assignments", new { repositoryId = (Guid?)null, policyId = pol.GetProperty("id").GetGuid(), expectedSequence = 0 }, expected: HttpStatusCode.Created);
        await f.Post($"{f.P}/decisions", new { code = "ADR-1", title = "t", context = "c", decision = "d", consequences = "q", supersedesId = (Guid?)null }, expected: HttpStatusCode.Created);
        var db = f.Db;
        foreach (var t in AppendOnly.Append("governance_idempotency").Append("audit_events"))
        {
            Assert.True(await db.ScalarAsync<long>($"SELECT count(*) FROM sdm.{t}") > 0, $"{t} has rows");
            Assert.False(await db.ScalarAsync<bool>($"SELECT has_table_privilege('sdm_app', 'sdm.{t}', 'UPDATE')"), t);
            Assert.False(await db.ScalarAsync<bool>($"SELECT has_table_privilege('sdm_app', 'sdm.{t}', 'TRUNCATE')"), t);
            await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync($"UPDATE sdm.{t} SET project_id = project_id"));
            await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync($"TRUNCATE sdm.{t} CASCADE"));
            if (t != "governance_idempotency")
            {
                await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync($"DELETE FROM sdm.{t}"));
            }

            // Triggers hold even for the schema owner.
            await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync($"UPDATE sdm.{t} SET project_id = project_id", db.MigratorConnection));
        }

        Assert.Equal(AppendOnly.Length + 1, await db.ScalarAsync<long>(
            "SELECT count(DISTINCT event_object_table) FROM information_schema.triggers WHERE trigger_schema = 'sdm' AND action_statement LIKE '%governance_append_only%' AND event_manipulation = 'UPDATE'"));
        Assert.False(await db.ScalarAsync<bool>("SELECT has_table_privilege('sdm_backup', 'sdm.execution_grants', 'INSERT')"));
        Assert.True(await db.ScalarAsync<bool>("SELECT has_table_privilege('sdm_backup', 'sdm.execution_grants', 'SELECT')"));
        Assert.False(await db.ScalarAsync<bool>("SELECT has_schema_privilege('sdm_app', 'sdm', 'CREATE')"));
        await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync("DELETE FROM sdm.governance_controls"));
        Assert.Equal(0L, await db.ScalarAsync<long>("SELECT count(*) FROM information_schema.columns WHERE table_schema = 'sdm' AND column_name IN ('execution_allowed', 'token', 'secret', 'password')"));
    }

    [Fact]
    [Trait("Scenario", "P02-T32")]
    public async Task CompositeProjectForeignKeysRejectCrossProjectRows()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, _, grantId) = await f.GrantAsync();
        var other = await f.Post("/api/v1/projects", new { code = "OTHER", name = "Other" }, expected: HttpStatusCode.Created);
        var op = other.GetProperty("id").GetGuid();
        var om = (await f.Post($"/api/v1/projects/{op}/milestones", new { code = "M1", title = "m", description = "d" }, expected: HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var ot = (await f.Post($"/api/v1/projects/{op}/tasks", new { milestoneId = om, code = "T-9", title = "t", objective = "o", taskType = "Planning" }, expected: HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var db = f.Db;
        var cases = new[]
        {
            $"INSERT INTO sdm.task_dependencies (project_id, task_id, prerequisite_id, created_at) VALUES ('{f.ProjectId}', '{taskId}', '{ot}', now())",
            $"INSERT INTO sdm.task_dependencies (project_id, task_id, prerequisite_id, created_at) VALUES ('{op}', '{ot}', '{taskId}', now())",
            $"INSERT INTO sdm.development_tasks (id, project_id, milestone_id, code, title, objective, task_type, state, version, created_at, updated_at) VALUES (gen_random_uuid(), '{op}', (SELECT milestone_id FROM sdm.development_tasks WHERE id = '{taskId}'), 'X-1', 't', 'o', 'Planning', 'Draft', 1, now(), now())",
            $"INSERT INTO sdm.handoff_checkpoints (id, project_id, task_id, grant_id, summary, next_action, evidence_references, snapshot_digest, author_id, created_at) VALUES (gen_random_uuid(), '{op}', NULL, '{grantId}', 's', 'n', '[]', '{new string('a', 64)}', '{f.Owner.Id}', now())",
            $"INSERT INTO sdm.grant_revocations (id, project_id, grant_id, kind, revoked_by, revoked_at, reason, operation_id) VALUES (gen_random_uuid(), '{op}', '{grantId}', 'OwnerRevoked', '{f.Owner.Id}', now(), 'x', gen_random_uuid())",
            $"INSERT INTO sdm.proposal_tasks (project_id, proposal_id, task_id, task_version) VALUES ('{f.ProjectId}', (SELECT proposal_id FROM sdm.execution_grants WHERE id = '{grantId}'), '{ot}', 1)",
            $"INSERT INTO sdm.task_requirement_links (project_id, task_id, requirement_revision_id, linked_at) VALUES ('{op}', '{ot}', (SELECT requirement_revision_id FROM sdm.task_requirement_links LIMIT 1), now())",
        };
        foreach (var sql in cases)
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync(sql));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ex.SqlState);
        }

        Assert.Equal(PostgresErrorCodes.CheckViolation, (await Assert.ThrowsAsync<PostgresException>(() => db.ExecAsync(
            $"INSERT INTO sdm.task_dependencies (project_id, task_id, prerequisite_id, created_at) VALUES ('{f.ProjectId}', '{taskId}', '{taskId}', now())"))).SqlState);
        var fkCount = await db.ScalarAsync<long>($"SELECT count(*) FROM information_schema.table_constraints WHERE table_schema = 'sdm' AND constraint_type = 'FOREIGN KEY' AND table_name IN ({string.Join(",", GovernanceTables.Select(t => $"'{t}'"))})");
        var indexCount = await db.ScalarAsync<long>($"SELECT count(*) FROM pg_indexes WHERE schemaname = 'sdm' AND tablename IN ({string.Join(",", GovernanceTables.Select(t => $"'{t}'"))})");
        Assert.True(fkCount >= 45, $"foreign keys: {fkCount}");
        Assert.True(indexCount >= 60, $"indexes: {indexCount}");
    }

    [Fact]
    [Trait("Scenario", "P02-T04")]
    public async Task ConcurrentOppositeEdgesCannotCreateACycle()
    {
        await using var f = await GovFlow.StartAsync();
        var (m, _) = await f.MilestoneAsync();
        for (var round = 0; round < 5; round++)
        {
            var a = await f.Post($"{f.P}/tasks", new { milestoneId = m, code = $"A-{round}", title = "a", objective = "o", taskType = "Planning" }, expected: HttpStatusCode.Created);
            var b = await f.Post($"{f.P}/tasks", new { milestoneId = m, code = $"B-{round}", title = "b", objective = "o", taskType = "Planning" }, expected: HttpStatusCode.Created);
            Guid ai = a.GetProperty("id").GetGuid(), bi = b.GetProperty("id").GetGuid();
            var results = await Task.WhenAll(
                f.Send(HttpMethod.Post, $"{f.P}/tasks/{ai}/dependencies", new { prerequisiteId = bi }, "\"1\""),
                f.Send(HttpMethod.Post, $"{f.P}/tasks/{bi}/dependencies", new { prerequisiteId = ai }, "\"1\""));
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Equal(1L, await f.Count("task_dependencies", $"task_id IN ('{ai}', '{bi}')"));
        }
    }

    [Fact]
    [Trait("Scenario", "P02-T33")]
    public async Task ConcurrentApprovalsYieldOneGrant()
    {
        await using var f = await GovFlow.StartAsync();
        var (_, _, proposalId, digest) = await f.ProposalAsync();
        var keys = Enumerable.Range(0, 4).Select(_ => f.NextKey()).ToArray();
        var results = await Task.WhenAll(keys.Select(k => f.Send(HttpMethod.Post, $"{f.P}/proposals/{proposalId}/approve", new { proposalDigest = digest, acknowledged = true }, key: k)));
        var winners = results.Select((r, i) => (r, i)).Where(x => x.r.StatusCode == HttpStatusCode.OK).ToList();
        Assert.Single(winners);
        Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.OK), r => Assert.True(r.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.ServiceUnavailable, r.StatusCode.ToString()));
        Assert.Equal(1L, await f.Count("proposal_decisions"));
        Assert.Equal(1L, await f.Count("execution_grants"));
        Assert.Equal(1L, await f.Count("audit_events", "event_type = 'governance.proposal.approve' AND outcome = 'Succeeded'"));
        var grantId = (await f.Ok(winners[0].r)).GetProperty("id").GetGuid();
        var replay = await f.Ok(await f.Send(HttpMethod.Post, $"{f.P}/proposals/{proposalId}/approve", new { proposalDigest = digest, acknowledged = true }, key: keys[winners[0].i]));
        Assert.Equal(grantId, replay.GetProperty("id").GetGuid());
        Assert.Equal(1L, await f.Count("execution_grants"));
    }

    [Fact]
    [Trait("Scenario", "P02-T34")]
    public async Task ApprovalRacingRejectAndWithdrawHasOneTerminalDecision()
    {
        await using var f = await GovFlow.StartAsync();
        for (var round = 0; round < 3; round++)
        {
            var (m, _) = await f.MilestoneAsync($"M{round}");
            var rev = await f.RequirementAsync(m, $"REQ-{round}");
            var (taskId, key) = await f.ReadyExecutionTaskAsync(m, rev, $"T-{round}");
            var p = await f.Post($"{f.P}/proposals", f.ProposalBody($"RACE-{round}", taskId, key), expected: HttpStatusCode.Created);
            var id = p.GetProperty("id").GetGuid();
            var digest = p.GetProperty("proposalDigest").GetString();
            var other = round % 2 == 0 ? "reject" : "withdraw";
            var results = await Task.WhenAll(
                f.Send(HttpMethod.Post, $"{f.P}/proposals/{id}/approve", new { proposalDigest = digest, acknowledged = true }),
                f.Send(HttpMethod.Post, $"{f.P}/proposals/{id}/{other}", new { proposalDigest = digest, reason = "No." }));
            Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
            Assert.Equal(1L, await f.Count("proposal_decisions", $"proposal_id = '{id}'"));
            var approved = results[0].StatusCode == HttpStatusCode.OK;
            Assert.Equal(approved ? 1L : 0L, await f.Count("execution_grants", $"proposal_id = '{id}'"));
        }
    }

    private sealed class ThrowAt(string checkpoint) : IGovernanceFaults
    {
        public int Hits { get; private set; }

        public bool Armed { get; set; }

        public Task CheckpointAsync(string name, CancellationToken ct)
        {
            if (Armed && name == checkpoint)
            {
                Hits++;
                throw new InvalidOperationException("injected failure at " + name);
            }

            return Task.CompletedTask;
        }
    }

    [Theory]
    [Trait("Scenario", "P02-T36")]
    [InlineData("approve.after-grant")]
    [InlineData("approve.before-audit")]
    [InlineData("approve.before-commit")]
    [InlineData("store.before-commit")]
    public async Task InjectedFailuresRollBackEverything(string checkpoint)
    {
        var fault = new ThrowAt(checkpoint);
        await using var f = await GovFlow.StartAsync(services: s => s.AddSingleton<IGovernanceFaults>(fault));
        var (_, _, proposalId, digest) = await f.ProposalAsync();
        var key = f.NextKey();
        fault.Armed = true;
        var r = await f.Send(HttpMethod.Post, $"{f.P}/proposals/{proposalId}/approve", new { proposalDigest = digest, acknowledged = true }, key: key);
        Assert.Equal(HttpStatusCode.InternalServerError, r.StatusCode);
        Assert.True(fault.Hits >= 1);
        Assert.Equal(0L, await f.Count("proposal_decisions"));
        Assert.Equal(0L, await f.Count("execution_grants"));
        Assert.Equal(0L, await f.Count("grant_scope_entries"));
        Assert.Equal(0L, await f.Count("governance_idempotency", "route_key LIKE '%/approve'"));
        Assert.Equal(0L, await f.Count("audit_events", "event_type = 'governance.proposal.approve' AND outcome = 'Succeeded'"));
        fault.Armed = false;
        Assert.Equal("Pending", (await f.Ok(await f.Client.GetAsync($"{f.P}/proposals/{proposalId}"))).GetProperty("state").GetString());
    }

    private sealed class KillConnectionBeforeCommit(string superuserConnection) : IGovernanceFaults
    {
        public bool Armed { get; set; }

        public async Task CheckpointAsync(string name, CancellationToken ct)
        {
            if (Armed && name == "store.before-commit")
            {
                Armed = false;
                await using var admin = new NpgsqlConnection(superuserConnection);
                await admin.OpenAsync(ct);
                await using var cmd = new NpgsqlCommand("SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = current_database() AND usename = 'sdm_app' AND state = 'idle in transaction'", admin);
                await cmd.ExecuteNonQueryAsync(ct);
            }
        }
    }

    [Fact]
    [Trait("Scenario", "P02-T38")]
    public async Task UnknownCommitOutcomeIsReportedAndReconciled()
    {
        KillConnectionBeforeCommit? fault = null;
        await using var f = await GovFlow.StartAsync(services: s => s.AddSingleton<IGovernanceFaults>(sp => fault!));
        fault = new KillConnectionBeforeCommit(TestEnvironment.Connection(f.Db.Name, TestEnvironment.Superuser, TestEnvironment.SuperuserPassword));
        var (_, _, proposalId, digest) = await f.ProposalAsync();
        var key = f.NextKey();
        fault.Armed = true;
        var first = await f.Send(HttpMethod.Post, $"{f.P}/proposals/{proposalId}/approve", new { proposalDigest = digest, acknowledged = true }, key: key);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, first.StatusCode);
        Assert.Equal("commit_outcome_unknown", await GovFlow.Code(first));
        Assert.Equal(0L, await f.Count("proposal_decisions"));         // the store did not blindly retry

        // The client reconciles by retrying with the same key: exactly one decision results, and further retries replay it.
        var second = await f.Ok(await f.Send(HttpMethod.Post, $"{f.P}/proposals/{proposalId}/approve", new { proposalDigest = digest, acknowledged = true }, key: key));
        var third = await f.Ok(await f.Send(HttpMethod.Post, $"{f.P}/proposals/{proposalId}/approve", new { proposalDigest = digest, acknowledged = true }, key: key));
        Assert.Equal(second.GetProperty("id").GetGuid(), third.GetProperty("id").GetGuid());
        Assert.Equal(1L, await f.Count("proposal_decisions"));
        Assert.Equal(1L, await f.Count("execution_grants"));
    }
}
