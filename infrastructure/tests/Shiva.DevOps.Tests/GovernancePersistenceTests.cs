using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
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

    private static Task MigrateToAsync(TestDatabase db, string? target) => db.MigrateToAsync(target);

    [Fact]
    [Trait("Scenario", "P02-T50")]
    [Trait("Scenario", "P01-T19")]
    [Trait("Scenario", "P02-R01-T01")]
    public async Task FreshInstallCreates38ApplicationTables()
    {
        await using var db = await TestDatabase.CreateAsync();
        var all = await db.ScalarAsync<long>("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'sdm' AND table_type = 'BASE TABLE'");
        Assert.Equal(38 + 6 + 7 + 1, all);   // 16 Phase 1 + 22 governance + 4 execution (P03) + prepared patches and deliveries (P04) application tables, 7 Identity, EF history
        foreach (var t in GovernanceTables)
        {
            Assert.Equal(1L, await db.ScalarAsync<long>($"SELECT count(*) FROM information_schema.tables WHERE table_schema = 'sdm' AND table_name = '{t}'"));
        }

        Assert.Equal(10L, await db.ScalarAsync<long>("SELECT count(*) FROM sdm.__ef_migrations_history"));   // 9 through P04 + DeliveryOwnerActions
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
    [Trait("Scenario", "P02-R01-T01")]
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

        await MigrateToAsync(db, null);   // additive GovernanceFoundation + ExecutionFoundation with the separate migrator role
        Assert.Equal(before, await Snapshot());
        Assert.Equal(refsBefore, await db.ScalarAsync<string>("SELECT string_agg(ref_name || ':' || commit_sha, ',' ORDER BY ref_name, commit_sha) FROM sdm.repository_refs"));
        Assert.Equal(52L, await db.ScalarAsync<long>("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'sdm' AND table_type = 'BASE TABLE'"));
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
                // The store's backend reaches "idle in transaction" a moment after this checkpoint is called.
                // Poll until it is terminated, so the test never races the server (acceptance finding P03-T00).
                for (var attempt = 0; attempt < 100; attempt++)
                {
                    await using var cmd = new NpgsqlCommand("SELECT count(*) FILTER (WHERE pg_terminate_backend(pid)) FROM pg_stat_activity WHERE datname = current_database() AND usename = 'sdm_app' AND state = 'idle in transaction'", admin);
                    if ((long)(await cmd.ExecuteScalarAsync(ct) ?? 0L) > 0)
                    {
                        return;
                    }
                    await Task.Delay(20, ct);
                }
                throw new InvalidOperationException("No idle-in-transaction backend appeared to terminate.");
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

    // ================================================================== SDM-P02-R01-F02 legacy snapshots and bounds

    /// <summary>Removes every R01 snapshot member, producing a schema-1 document exactly as the original candidate wrote it.</summary>
    private static string ToLegacy(string completeCanonical, Guid newProposalId, string newCode)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(completeCanonical)!.AsObject();
        foreach (var k in new[] { "snapshot", "effectivePolicies", "verificationRequirements", "canonicalization" })
        {
            node.Remove(k);
        }

        node["proposalId"] = newProposalId.ToString("D");
        node["code"] = newCode;
        foreach (var t in node["tasks"]!.AsArray())
        {
            var o = t!.AsObject();
            o.Remove("title"); o.Remove("objective"); o.Remove("milestoneCode");
            foreach (var r in o["requirementRevisions"]!.AsArray())
            {
                foreach (var k in new[] { "requirementCode", "title", "body", "criteria" })
                {
                    r!.AsObject().Remove(k);
                }
            }

            foreach (var p in o["prerequisites"]!.AsArray())
            {
                foreach (var k in new[] { "code", "state", "version" })
                {
                    p!.AsObject().Remove(k);
                }
            }
        }

        foreach (var b in node["bindings"]!.AsArray())
        {
            b!.AsObject().Remove("bindingIds");
            b.AsObject().Remove("inventory");
        }

        using var doc = System.Text.Json.JsonDocument.Parse(node.ToJsonString());
        return Canonical.SerializeText(doc.RootElement.Clone());
    }

    /// <summary>Exact schema-1 canonical document written by the pre-R01 candidate 6cb46f9 (captured from that commit's writer).</summary>
    public const string GoldenLegacyDocument = """
{"bindings":[{"accountId":"01a2198c-2911-757c-8930-4d28ab415d5d","associatedAt":"2026-11-26T20:29:03.4937030Z","bindingKey":"01a2198c-2acb-7cfa-89ff-9104764e3489:main","commitSha":"16fcc33c643f68faae7c17f75749676949683131","defaultBranch":"main","externalRepositoryId":"990100001","installationId":"01a2198c-2933-7858-9c31-01702aef8fe8","inventoryDigest":"9212898e0b0d9b28e7145b5d97af16b087cca0f7c3fc5151d7652d937795af17","observedAt":"2026-11-26T20:29:03.4937030Z","provider":"GitHub","providerMode":"Synthetic","refName":"main","repositoryId":"01a2198c-2acb-7cfa-89ff-9104764e3489","taskIds":["01a2198c-2f6d-70f3-942e-d5db96c63fcc"],"treeSha":"68f5ebd71ac107449c54e602064f22cba1e95955"}],"code":"PROP-1","controls":{"globalEpoch":1,"projectEpoch":1},"dependencyGraphDigest":"dc1b1a072e4a9783656aba59cc1d390c62625fe3f409f189aee5e4ad368a7d2b","durationHours":24,"executionAllowed":false,"expiresAt":"2026-11-27T20:29:03.4937030Z","gates":[{"code":"BASELINE","description":"Fresh observed baseline ref with matching commit and tree.","kind":"Intrinsic","operation":"LocalImplement"},{"code":"IDENTITY","description":"Exact repository, installation, account, association and provider mode.","kind":"Intrinsic","operation":"LocalImplement"},{"code":"PREREQUISITES","description":"All prerequisite tasks satisfied (planning complete; execution prerequisites need future verified acceptance).","kind":"Intrinsic","operation":"LocalImplement"},{"code":"SCOPE","description":"Declared changes stay inside the exact approved path scope.","kind":"Intrinsic","operation":"LocalImplement"},{"code":"BASELINE","description":"Fresh observed baseline ref with matching commit and tree.","kind":"Intrinsic","operation":"LocalVerify"},{"code":"IDENTITY","description":"Exact repository, installation, account, association and provider mode.","kind":"Intrinsic","operation":"LocalVerify"},{"code":"PREREQUISITES","description":"All prerequisite tasks satisfied (planning complete; execution prerequisites need future verified acceptance).","kind":"Intrinsic","operation":"LocalVerify"},{"code":"SCOPE","description":"Declared changes stay inside the exact approved path scope.","kind":"Intrinsic","operation":"LocalVerify"}],"inventoryAssurance":"Declared","kind":"programme-proposal","operationPlans":[{"bindingKey":"01a2198c-2acb-7cfa-89ff-9104764e3489:main","gateCodes":[],"operation":"LocalImplement","targetRef":"feature/gov-1"},{"bindingKey":"01a2198c-2acb-7cfa-89ff-9104764e3489:main","gateCodes":[],"operation":"LocalVerify","targetRef":"feature/gov-1"}],"policy":{"assignments":[{"policyId":null,"profileDigest":null,"scopeKey":"project","sequence":0},{"policyId":null,"profileDigest":null,"scopeKey":"repo:01a2198c-2acb-7cfa-89ff-9104764e3489","sequence":0}],"builtInDigest":"13cc8412af76d492aed2be37b7f81e97a0aeb4c21a80ef1992df92840dff68b0"},"prohibitedActions":["No execution: this record authorizes nothing outside Shiva DevOps Manager.","No force push, ref deletion, history rewrite or tag change.","No change to main, master, production, release, their descendants or the repository default branch.","No workflow, secret, credential, DNS, deployment or production operation.","No change outside the exact declared path scope; no rename, mode-only change or undeclared deletion.","No paid AI usage, live GitHub provider or external dispatch."],"projectCode":"GOV","projectId":"01a2198c-2bfb-76c8-8d7d-01f9874b6479","projectStatus":"Active","projectVersion":1,"proposalId":"01a2198c-324f-7339-83cd-9b504e27c05d","providerMode":"Synthetic","schemaVersion":1,"scope":[{"allowedMode":"100644","bindingKey":"01a2198c-2acb-7cfa-89ff-9104764e3489:main","changeKind":"Modify","expectedBlob":"bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb","expectedMode":"100644","path":"src/app.cs"},{"allowedMode":"100644","bindingKey":"01a2198c-2acb-7cfa-89ff-9104764e3489:main","changeKind":"Create","expectedBlob":null,"expectedMode":null,"path":"src/new.cs"}],"submittedAt":"2026-11-26T20:29:03.4937030Z","submittedBy":"01a2198c-24da-71a1-bcca-7228ed8e5764","tasks":[{"code":"T-1","id":"01a2198c-2f6d-70f3-942e-d5db96c63fcc","milestoneId":"01a2198c-2e0b-7c53-b65b-0db4a027af60","milestoneState":"Active","prerequisites":[],"requirementRevisions":[{"contentDigest":"6ec0562f034436cd25a76240957f609f259dabc1219c8d1186db8b00a03211a9","id":"01a2198c-2ef4-73eb-b746-74db80f7576e","requirementId":"01a2198c-2ee7-7633-b0db-9f615f22132f","revision":1}],"state":"Ready","taskType":"Execution","version":4}]}
""";

    private static SortedSet<string> KeyPaths(string json)
    {
        var set = new SortedSet<string>(StringComparer.Ordinal);
        void Walk(System.Text.Json.JsonElement e, string p)
        {
            if (e.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                foreach (var x in e.EnumerateObject())
                {
                    set.Add(p + "/" + x.Name);
                    Walk(x.Value, p + "/" + x.Name);
                }
            }
            else if (e.ValueKind == System.Text.Json.JsonValueKind.Array)
            {
                foreach (var x in e.EnumerateArray())
                {
                    Walk(x, p + "[]");
                }
            }
        }

        using var d = System.Text.Json.JsonDocument.Parse(json);
        Walk(d.RootElement, string.Empty);
        return set;
    }

    [Fact]
    [Trait("Scenario", "P02-R01-T07")]
    public void GoldenPreR01DocumentParsesAsLegacyAndKeepsItsDigest()
    {
        var doc = ProposalDocuments.Parse(GoldenLegacyDocument);
        Assert.Equal(1, doc.SchemaVersion);
        Assert.Null(doc.Snapshot);
        Assert.Contains("LEGACY_SNAPSHOT", string.Join(",", doc.IncompleteReasons()));
        // Stored bytes are hashed as stored: re-canonicalizing the golden text reproduces it byte for byte (no drift in the writer).
        using var parsed = System.Text.Json.JsonDocument.Parse(GoldenLegacyDocument);
        Assert.Equal(GoldenLegacyDocument, Canonical.SerializeText(parsed.RootElement.Clone()));
        Assert.Matches("^[0-9a-f]{64}$", Canonical.Digest("proposal", GoldenLegacyDocument));
    }

    [Fact]
    [Trait("Scenario", "P02-R01-T07")]
    public async Task LegacySnapshotsStayByteIdenticalAndCannotProduceAssignmentsOrApprovals()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, _, proposalId, _) = await f.ProposalAsync();
        var complete = await f.Db.ScalarAsync<string>($"SELECT canonical_document FROM sdm.approval_proposals WHERE id = '{proposalId}'");
        var task = await f.Ok(await f.Client.GetAsync($"{f.P}/tasks/{taskId}"));
        var now = f.Api.Clock.GetUtcNow();

        // Controlled fixture: the schema owner writes two legacy schema-1 proposals (one pending, one approved with a grant).
        var options = new DbContextOptionsBuilder<SdmDbContext>().UseNpgsql(f.Db.MigratorConnection).Options;
        Guid pendingId = Guid.CreateVersion7(), approvedId = Guid.CreateVersion7();
        var pendingText = ToLegacy(complete, pendingId, "LEGACY-P");
        var approvedText = ToLegacy(complete, approvedId, "LEGACY-A");
        Assert.Equal(KeyPaths(GoldenLegacyDocument), KeyPaths(pendingText));   // same member structure as the real pre-R01 writer
        Guid grantId;
        await using (var ctx = new SdmDbContext(options))
        {
            foreach (var (id, text, code) in new[] { (pendingId, pendingText, "LEGACY-P"), (approvedId, approvedText, "LEGACY-A") })
            {
                var proposal = ApprovalProposal.Create(id, f.ProjectId, code, text, f.Owner.Id, GovText.Micro(now), GovText.Micro(now).AddHours(24));
                ctx.Add(proposal);
                ctx.Add(ProposalTask.Create(f.ProjectId, id, taskId, long.Parse(task.GetProperty("version").GetString()!, System.Globalization.CultureInfo.InvariantCulture)));
            }

            var approvedProposal = ctx.ChangeTracker.Entries<ApprovalProposal>().Single(e => e.Entity.Id == approvedId).Entity;
            var decision = ProposalDecision.Create(f.ProjectId, approvedId, approvedProposal.ProposalDigest, ProposalDecisionKind.Approved, f.Owner.Id, GovText.Micro(now), "legacy fixture", Guid.CreateVersion7());
            var grant = ExecutionGrant.Create(f.ProjectId, approvedProposal, decision, 1, 1);
            grantId = grant.Id;
            ctx.Add(decision);
            ctx.Add(grant);
            var doc = ProposalDocuments.Parse(approvedText);
            foreach (var x in doc.Scope)
            {
                ctx.Add(GrantScopeEntry.Create(f.ProjectId, grant.Id, new ScopeRule(x.BindingKey, x.Path, Enum.Parse<ChangeKind>(x.ChangeKind), x.ExpectedBlob, x.ExpectedMode, x.AllowedMode)));
            }

            foreach (var o in doc.OperationPlans.Select(p => Enum.Parse<GovernanceOperation>(p.Operation)).Distinct())
            {
                ctx.Add(GrantOperationEntry.Create(f.ProjectId, grant.Id, o));
            }

            foreach (var g in doc.Gates)
            {
                ctx.Add(GrantGate.Create(f.ProjectId, grant.Id, new GateDefinition(g.Code, Enum.Parse<GovernanceOperation>(g.Operation), Enum.Parse<GateKind>(g.Kind), g.Description)));
            }

            await ctx.SaveChangesAsync();
        }

        Assert.Contains("LEGACY_SNAPSHOT", string.Join(",", ProposalDocuments.Parse(pendingText).IncompleteReasons()));
        var approve = await f.Send(HttpMethod.Post, $"{f.P}/proposals/{pendingId}/approve", new { proposalDigest = Canonical.Digest("proposal", pendingText), acknowledged = true });
        Assert.Equal("snapshot_incomplete", await GovFlow.Code(approve));
        var export = await f.Client.GetAsync($"{f.P}/grants/{grantId}/assignment");
        Assert.Equal(HttpStatusCode.Conflict, export.StatusCode);
        var problem = System.Text.Json.JsonDocument.Parse(await export.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("snapshot_incomplete", problem.GetProperty("code").GetString());
        Assert.Contains("new proposal", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Contains("SNAPSHOT_INCOMPLETE", (await f.Ok(await f.Client.GetAsync($"{f.P}/proposals/{pendingId}"))).GetProperty("driftWarnings").EnumerateArray().Select(x => x.GetString()));

        // Immutable bytes and digests unchanged; nothing was backfilled.
        Assert.Equal(pendingText, await f.Db.ScalarAsync<string>($"SELECT canonical_document FROM sdm.approval_proposals WHERE id = '{pendingId}'"));
        Assert.Equal(approvedText, await f.Db.ScalarAsync<string>($"SELECT canonical_document FROM sdm.approval_proposals WHERE id = '{approvedId}'"));
        Assert.Equal(0L, await f.Count("proposal_decisions", $"proposal_id = '{pendingId}'"));
        Assert.Equal(0L, await f.Count("audit_events", "event_type = 'governance.assignment.export' AND outcome = 'Succeeded'"));
        Assert.Equal(1L, await f.Count("execution_grants"));
        Assert.Equal(1L, await f.Count("proposal_decisions"));

        // The legacy grant is still a previewable record (status unaffected), but it never yields an assignment.
        var legacyGrant = await f.Ok(await f.Client.GetAsync($"{f.P}/grants/{grantId}"));
        Assert.False(legacyGrant.GetProperty("executionAllowed").GetBoolean());

        // The complete proposal still works and its export is complete.
        var original = await f.Ok(await f.Client.GetAsync($"{f.P}/proposals/{proposalId}"));
        Assert.Equal(complete, original.GetProperty("canonicalDocument").GetString());
        Assert.DoesNotContain("SNAPSHOT_INCOMPLETE", original.GetProperty("driftWarnings").EnumerateArray().Select(x => x.GetString()));
    }

    /// <summary>Re-derives a stored document variant: new id/code, optional marker, decomposed requirement body; canonical under the given rules.</summary>
    private static string Variant(string complete, Guid id, string code, string? marker, bool decompose, CanonicalRules rules)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(complete)!.AsObject();
        node["proposalId"] = id.ToString("D");
        node["code"] = code;
        node.Remove("canonicalization");
        if (marker is not null)
        {
            node["canonicalization"] = marker;
        }

        if (decompose)
        {
            foreach (var t in node["tasks"]!.AsArray())
            {
                foreach (var r in t!["requirementRevisions"]!.AsArray())
                {
                    r!["body"] = "Caf" + "e\u0301 body";    // what a pre-R02 (invariant-mode) writer stored for decomposed input
                }
            }
        }

        using var parsed = System.Text.Json.JsonDocument.Parse(node.ToJsonString());
        return Canonical.SerializeText(parsed.RootElement, rules);
    }

    /// <summary>Schema-owner fixture: persists an approved proposal with exactly the given bytes, its decision, grant and projections.</summary>
    private static async Task<Guid> InsertApprovedAsync(GovFlow f, DbContextOptions<SdmDbContext> options, Guid id, string code, string text, Guid taskId, long taskVersion)
    {
        var now = GovText.Micro(f.Api.Clock.GetUtcNow());
        await using var ctx = new SdmDbContext(options);
        var proposal = ApprovalProposal.Create(id, f.ProjectId, code, text, f.Owner.Id, now, now.AddHours(24));
        ctx.Add(proposal);
        ctx.Add(ProposalTask.Create(f.ProjectId, id, taskId, taskVersion));
        var decision = ProposalDecision.Create(f.ProjectId, id, proposal.ProposalDigest, ProposalDecisionKind.Approved, f.Owner.Id, now, "fixture", Guid.CreateVersion7());
        var grant = ExecutionGrant.Create(f.ProjectId, proposal, decision, 1, 1);
        ctx.Add(decision);
        ctx.Add(grant);
        var doc = ProposalDocuments.Parse(text);
        foreach (var x in doc.Scope)
        {
            ctx.Add(GrantScopeEntry.Create(f.ProjectId, grant.Id, new ScopeRule(x.BindingKey, x.Path, Enum.Parse<ChangeKind>(x.ChangeKind), x.ExpectedBlob, x.ExpectedMode, x.AllowedMode)));
        }

        foreach (var o in doc.OperationPlans.Select(p => Enum.Parse<GovernanceOperation>(p.Operation)).Distinct())
        {
            ctx.Add(GrantOperationEntry.Create(f.ProjectId, grant.Id, o));
        }

        foreach (var g in doc.Gates)
        {
            ctx.Add(GrantGate.Create(f.ProjectId, grant.Id, new GateDefinition(g.Code, Enum.Parse<GovernanceOperation>(g.Operation), Enum.Parse<GateKind>(g.Kind), g.Description)));
        }

        await ctx.SaveChangesAsync();
        return grant.Id;
    }

    [Fact]
    [Trait("Scenario", "P02-R02-T07")]
    [Trait("Scenario", "P02-R02-T05")]
    public async Task LegacyCanonicalizationStaysVerifiableButCannotAuthorizeAndForgedRulesFailClosed()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, key, proposalId, _) = await f.ProposalAsync();
        var complete = await f.Db.ScalarAsync<string>($"SELECT canonical_document FROM sdm.approval_proposals WHERE id = '{proposalId}'");
        Assert.Equal(Canonical.Canon2Name, ProposalDocuments.Parse(complete).Canonicalization);          // new proposals declare SDM-CANON-2
        Assert.True(ProposalDocuments.CanonicalIntact(complete));
        var task = await f.Ok(await f.Client.GetAsync($"{f.P}/tasks/{taskId}"));
        var version = long.Parse(task.GetProperty("version").GetString()!, System.Globalization.CultureInfo.InvariantCulture);
        var options = new DbContextOptionsBuilder<SdmDbContext>().UseNpgsql(f.Db.MigratorConnection).Options;

        // 1. Pre-R02 record (no marker, decomposed text, verbatim SDM-CANON-1 bytes): integrity holds under its original
        //    rules, its bytes and digest are untouched, but it never authorizes or exports an assignment.
        Guid legacyId = Guid.CreateVersion7(), forgedId = Guid.CreateVersion7(), unknownId = Guid.CreateVersion7();
        var legacyText = Variant(complete, legacyId, "LEGACY-C1", null, decompose: true, CanonicalRules.Canon1AsExecuted);
        Assert.Contains("e\u0301", legacyText, StringComparison.Ordinal);
        Assert.True(ProposalDocuments.CanonicalIntact(legacyText));
        var legacyGrant = await InsertApprovedAsync(f, options, legacyId, "LEGACY-C1", legacyText, taskId, version);
        var body = new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "feature/gov-1" };
        var e1 = await f.Evaluate(legacyGrant, body);
        Assert.DoesNotContain("GRANT_DIGEST_MISMATCH", e1.GetProperty("reasonCodes").EnumerateArray().Select(x => x.GetString()));   // verifiable
        Assert.False(e1.GetProperty("executionAllowed").GetBoolean());
        var x1 = await f.Client.GetAsync($"{f.P}/grants/{legacyGrant}/assignment");
        Assert.Equal(HttpStatusCode.Conflict, x1.StatusCode);
        var p1 = System.Text.Json.JsonDocument.Parse(await x1.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("snapshot_incomplete", p1.GetProperty("code").GetString());
        Assert.Contains("LEGACY_CANONICALIZATION", p1.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(legacyText, await f.Db.ScalarAsync<string>($"SELECT canonical_document FROM sdm.approval_proposals WHERE id = '{legacyId}'"));
        Assert.Equal(Canonical.Digest("proposal", legacyText), await f.Db.ScalarAsync<string>($"SELECT proposal_digest FROM sdm.approval_proposals WHERE id = '{legacyId}'"));

        // 2. Forged: the same decomposed record relabelled SDM-CANON-2, with every digest made consistent. The
        //    claimed rules cannot be established (text is not NFC), so the grant is invalidated and export refused.
        var forgedText = Variant(complete, forgedId, "FORGED-C2", Canonical.Canon2Name, decompose: true, CanonicalRules.Canon1AsExecuted);
        var forgedGrant = await InsertApprovedAsync(f, options, forgedId, "FORGED-C2", forgedText, taskId, version);
        var e2 = await f.Evaluate(forgedGrant, body);
        Assert.Contains("GRANT_DIGEST_MISMATCH", e2.GetProperty("reasonCodes").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal("Denied", e2.GetProperty("decision").GetString());
        Assert.Equal("Invalidated", (await f.Ok(await f.Client.GetAsync($"{f.P}/grants/{forgedGrant}"))).GetProperty("status").GetString());
        Assert.Equal("integrity_mismatch", await GovFlow.Code(await f.Client.GetAsync($"{f.P}/grants/{forgedGrant}/assignment")));

        // 3. Unknown rules name: fail closed the same way.
        var unknownText = Variant(complete, unknownId, "UNKNOWN-C9", "SDM-CANON-9", decompose: false, CanonicalRules.Canon2Nfc);
        var unknownGrant = await InsertApprovedAsync(f, options, unknownId, "UNKNOWN-C9", unknownText, taskId, version);
        Assert.Contains("GRANT_DIGEST_MISMATCH", (await f.Evaluate(unknownGrant, body)).GetProperty("reasonCodes").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal("integrity_mismatch", await GovFlow.Code(await f.Client.GetAsync($"{f.P}/grants/{unknownGrant}/assignment")));

        // No success audits for refused exports; the genuine CANON-2 proposal remains approvable and exportable.
        Assert.Equal(0L, await f.Count("audit_events", "event_type = 'governance.assignment.export' AND outcome = 'Succeeded'"));
        var digest = (await f.Ok(await f.Client.GetAsync($"{f.P}/proposals/{proposalId}"))).GetProperty("proposalDigest").GetString();
        var g = await f.Post($"{f.P}/proposals/{proposalId}/approve", new { proposalDigest = digest, acknowledged = true });
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync($"{f.P}/grants/{g.GetProperty("id").GetGuid()}/assignment")).StatusCode);
    }

    [Fact]
    [Trait("Scenario", "P02-R02-T09")]
    [Trait("Scenario", "P02-R02-T10")]
    public async Task PreR02CheckpointWithDecomposedTextStillVerifiesAndTamperingIsDetected()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, _, grantId) = await f.GrantAsync();
        var created = GovText.Micro(f.Api.Clock.GetUtcNow());
        string Seal(Guid id, string summary) => Canonical.Digest("handoff", Canonical.SerializeText(Canonical.Obj(
            ("authorId", f.Owner.Id), ("createdAt", created), ("evidenceReferences", Canonical.Raw("[]")), ("evidenceVerified", false),
            ("grantId", grantId), ("id", id), ("nextAction", "n"), ("projectId", f.ProjectId), ("summary", summary), ("taskId", taskId)), CanonicalRules.Canon1AsExecuted));
        async Task InsertAsync(Guid id, string summary, string digest) => await f.Db.ExecAsync($"""
            INSERT INTO sdm.handoff_checkpoints (id, project_id, task_id, grant_id, summary, next_action, evidence_references, snapshot_digest, author_id, created_at)
            VALUES ('{id}', '{f.ProjectId}', '{taskId}', '{grantId}', '{summary}', 'n', '[]', '{digest}', '{f.Owner.Id}', '{created:O}')
            """, f.Db.MigratorConnection);

        // Pre-R02 row: decomposed text sealed with SDM-CANON-1 as executed (verbatim), as the invariant-mode writer did.
        Guid legacyId = Guid.CreateVersion7(), upgradedId = Guid.CreateVersion7();
        var legacyDigest = Seal(legacyId, "Cafe\u0301");
        await InsertAsync(legacyId, "Cafe\u0301", legacyDigest);
        var x = await f.Client.GetAsync($"{f.P}/handoffs/{legacyId}/export");
        var raw = await x.Content.ReadAsStringAsync();
        Assert.True(x.StatusCode == HttpStatusCode.OK, raw);                                                       // verifiable under original rules
        var json = System.Text.Json.JsonDocument.Parse(raw).RootElement;
        Assert.Equal("Cafe\u0301", json.GetProperty("handoff").GetProperty("summary").GetString());                // historical text preserved
        Assert.Contains(legacyDigest, raw, StringComparison.Ordinal);
        Assert.NotEqual(legacyDigest, Seal(legacyId, "Caf\u00e9"));                                               // no silent digest replacement
        // P02-R02-T10: the (fresh, unstored) export digest is SDM-CANON-2 over the payload, so it equals the digest of the
        // NFC-equivalent payload, while the stored historical seal is reported unchanged.
        Assert.StartsWith("SDM-CANON-2", json.GetProperty("digestAlgorithm").GetString(), StringComparison.Ordinal);
        Assert.Equal(json.GetProperty("exportDigest").GetString(), GovernanceApiTests.IndependentDigest(raw, "handoff-export"));
        // A verifier that skips NFC does not reproduce the digest: the server's digest genuinely depends on NFC.
        var payload = System.Text.Json.Nodes.JsonNode.Parse(raw)!.AsObject();
        payload.Remove("exportDigest");
        using (var pd = System.Text.Json.JsonDocument.Parse(payload.ToJsonString()))
        {
            Assert.NotEqual(json.GetProperty("exportDigest").GetString(), Canonical.Digest("handoff-export", Canonical.SerializeText(pd.RootElement, CanonicalRules.Canon1AsExecuted)));
            Assert.Equal(json.GetProperty("exportDigest").GetString(), Canonical.Digest("handoff-export", Canonical.SerializeText(pd.RootElement, CanonicalRules.Canon2Nfc)));
        }

        // A silently "upgraded" (composed) copy that keeps the original seal does not verify and is refused.
        await InsertAsync(upgradedId, "Caf\u00e9", Seal(upgradedId, "Cafe\u0301"));
        Assert.Equal("integrity_mismatch", await GovFlow.Code(await f.Client.GetAsync($"{f.P}/handoffs/{upgradedId}/export")));

        // New checkpoints: decomposed input is stored NFC, and decomposed/composed input seal identical text.
        var n1 = await f.Post($"{f.P}/handoffs", new { taskId, grantId, summary = "Cafe\u0301", nextAction = "Ne\u0301xt", evidenceReferences = new[] { new { label = "Re\u0301sume\u0301", reference = "https://example.test/run/2", digest = (string?)null } } }, expected: HttpStatusCode.Created);
        Assert.Equal("N\u00e9xt", n1.GetProperty("nextAction").GetString());                          // R02-ARCH-3: every text field NFC at ingress
        Assert.Contains("R\u00e9sum\u00e9", await f.Db.ScalarAsync<string>($"SELECT evidence_references FROM sdm.handoff_checkpoints WHERE id = '{n1.GetProperty("id").GetGuid()}'"), StringComparison.Ordinal);
        var n2 = await f.Post($"{f.P}/handoffs", new { taskId, grantId, summary = "Caf\u00e9", nextAction = "n", evidenceReferences = Array.Empty<object>() }, expected: HttpStatusCode.Created);
        Assert.Equal("Caf\u00e9", n1.GetProperty("summary").GetString());
        Assert.Equal(n1.GetProperty("summary").GetString(), n2.GetProperty("summary").GetString());
        Assert.Equal(HttpStatusCode.OK, (await f.Client.GetAsync($"{f.P}/handoffs/{n1.GetProperty("id").GetGuid()}/export")).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await f.Send(HttpMethod.Post, $"{f.P}/handoffs", new { taskId, grantId, summary = "x\u0378", nextAction = "n", evidenceReferences = Array.Empty<object>() })).StatusCode);
    }

    [Fact]
    [Trait("Scenario", "P02-R01-T08")]
    public async Task OversizedCompleteSnapshotIsRejectedBeforePersistence()
    {
        await using var f = await GovFlow.StartAsync();
        var repos = (await f.Ok(await f.Client.GetAsync("/api/v1/repositories"))).GetProperty("items").EnumerateArray()
            .Where(r => r.GetProperty("accessState").GetString() == "Accessible").Select(r => r.GetProperty("id").GetGuid()).OrderBy(r => r == f.RepositoryId ? 0 : 1).Take(2).ToList();
        Assert.Equal(2, repos.Count);
        foreach (var repoId in repos.Where(x => x != f.RepositoryId))
        {
            Assert.Equal(HttpStatusCode.Created, (await f.Client.PostAsync($"{f.P}/repositories", new { repositoryId = repoId })).StatusCode);
        }

        var mains = new Dictionary<Guid, System.Text.Json.JsonElement>();
        foreach (var repoId in repos)
        {
            mains[repoId] = (await f.Ok(await f.Client.GetAsync($"/api/v1/repositories/{repoId}/refs"))).EnumerateArray().First(x => x.GetProperty("treeSha").ValueKind == System.Text.Json.JsonValueKind.String);
        }

        var (m, _) = await f.MilestoneAsync();
        var rev = await f.RequirementAsync(m);
        object Big(Guid repo, int salt)
        {
            var main = mains[repo];
            var inv = Enumerable.Range(0, 1000).Select(i => new { path = $"very/long/directory/name/segment-{salt:D2}/{new string('p', 120)}/{new string('q', 120)}/{new string('r', 120)}/{new string('s', 80)}/file-{i:D4}.txt", blob = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(BitConverter.GetBytes(i + (salt * 10000))))[..40], mode = "100644" }).ToArray();
            return new { repositoryId = repo, installationId = f.InstallationId, baselineRef = main.GetProperty("name").GetString(), commitSha = main.GetProperty("commitSha").GetString(), treeSha = main.GetProperty("treeSha").GetString(), inventory = inv };
        }

        var taskIds = new List<Guid>();
        var keys = new List<string>();
        for (var i = 0; i < 2; i++)
        {
            var t = await f.Post($"{f.P}/tasks", new { milestoneId = m, code = $"BIG-{i}", title = "Big", objective = "o", taskType = "Execution" }, expected: HttpStatusCode.Created);
            var id = t.GetProperty("id").GetGuid();
            t = await f.Post($"{f.P}/tasks/{id}/requirements", new { requirementRevisionIds = new[] { rev } }, $"\"{t.GetProperty("version").GetString()}\"");
            t = await f.Post($"{f.P}/tasks/{id}/repository-bindings", new { bindings = new[] { Big(repos[i], i) } }, $"\"{t.GetProperty("version").GetString()}\"");
            keys.AddRange(t.GetProperty("repositoryBindings").EnumerateArray().Select(b => b.GetProperty("bindingKey").GetString()!));
            await f.Patch($"{f.P}/tasks/{id}", new { state = "Ready" }, $"\"{t.GetProperty("version").GetString()}\"");
            taskIds.Add(id);
        }

        var r = await f.Send(HttpMethod.Post, $"{f.P}/proposals", new
        {
            code = "TOOBIG", taskIds, durationHours = 24, scope = Array.Empty<object>(),
            operationPlans = keys.Select(k => new { operation = "LocalImplement", bindingKey = k, targetRef = "feature/big", gateCodes = Array.Empty<string>() }).ToArray(), extraGates = Array.Empty<object>(),
        });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Equal("proposal_too_large", await GovFlow.Code(r));
        Assert.Equal(0L, await f.Count("approval_proposals"));
        Assert.Equal(0L, await f.Count("proposal_tasks"));
        Assert.Equal(0L, await f.Count("governance_idempotency", "route_key LIKE '%/proposals'"));
        Assert.Equal(0L, await f.Count("audit_events", "event_type = 'governance.proposal.submit' AND outcome = 'Succeeded'"));
        Assert.Equal(1_048_576, ApprovalProposal.MaxDocumentBytes);

        // A single large binding (one task) fits and is captured completely: 1000 entries, nothing truncated.
        var ok = await f.Post($"{f.P}/proposals", new
        {
            code = "FITS", taskIds = new[] { taskIds[0] }, durationHours = 24, scope = Array.Empty<object>(),
            operationPlans = keys.Take(1).Select(k => new { operation = "LocalImplement", bindingKey = k, targetRef = "feature/big", gateCodes = Array.Empty<string>() }).ToArray(), extraGates = Array.Empty<object>(),
        }, expected: HttpStatusCode.Created);
        var doc = ProposalDocuments.Parse(ok.GetProperty("canonicalDocument").GetString()!);
        Assert.All(doc.Bindings, b => Assert.Equal(1000, b.Inventory!.Count));
        Assert.Empty(doc.IncompleteReasons());
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(ok.GetProperty("canonicalDocument").GetString()!) <= ApprovalProposal.MaxDocumentBytes);
    }
}
