using System.Diagnostics;
using System.Net;
using Npgsql;

namespace Shiva.DevOps.Tests;

/// <summary>Restart durability, stop/revoke racing previews, and backup/restore with post-restore authority invalidation.</summary>
[Collection("database")]
public sealed class GovernanceRecoveryTests
{
    /// <summary>
    /// The documented post-restore procedure (docs/OPERATIONS.md), run with the migrator role before the API is exposed:
    /// re-apply the runtime ACL and stop governance with a new epoch so restored grants can never become usable again.
    /// </summary>
    public const string PostRestoreSql = """
        REVOKE UPDATE, DELETE, TRUNCATE ON sdm.requirements, sdm.requirement_revisions, sdm.approval_proposals, sdm.proposal_tasks,
            sdm.proposal_decisions, sdm.execution_grants, sdm.grant_scope_entries, sdm.grant_operations, sdm.grant_gates, sdm.grant_revocations,
            sdm.governance_policies, sdm.policy_assignments, sdm.architecture_decisions, sdm.handoff_checkpoints, sdm.audit_events FROM sdm_app;
        REVOKE UPDATE, TRUNCATE ON sdm.governance_idempotency FROM sdm_app;
        REVOKE DELETE, TRUNCATE ON sdm.governance_controls FROM sdm_app;
        UPDATE sdm.governance_controls SET is_stopped = true, epoch = epoch + 1, version = version + 1,
            reason = 'post-restore stop: restored authority must be re-proposed', changed_by = NULL, changed_at = now();
        """;

    [Fact]
    [Trait("Scenario", "P02-T24")]
    public async Task GovernanceStateSurvivesRestart()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, key, grantId) = await f.GrantAsync();
        var (_, _, revokedId) = await f.GrantAsync("PROP-2");
        await f.Post($"{f.P}/grants/{revokedId}/revoke", new { reason = "r" });
        var before = await f.Ok(await f.Client.GetAsync($"{f.P}/grants"));

        // New host process (new API factory, new pools) over the same database.
        NpgsqlConnection.ClearAllPools();
        using var restarted = new ApiFactory(f.Db, f.Api.Clock);
        var owner = new TestUser(f.Owner.Id, f.Owner.Email, f.Owner.Password, restarted.NewClient(), restarted);
        typeof(TestUser).GetProperty(nameof(TestUser.RecoveryCodes))!.SetValue(owner, f.Owner.RecoveryCodes);
        Assert.True((await owner.ReauthenticateAsync()).IsSuccessStatusCode);
        var after = await f.Ok(await owner.Client.GetAsync($"{f.P}/grants"));
        Assert.Equal(before.GetRawText(), after.GetRawText());
        var statuses = after.GetProperty("items").EnumerateArray().ToDictionary(x => x.GetProperty("id").GetGuid(), x => x.GetProperty("status").GetString());
        Assert.Equal("Active", statuses[grantId]);
        Assert.Equal("Revoked", statuses[revokedId]);
        Assert.Equal(2, (await f.Ok(await owner.Client.GetAsync($"{f.P}/proposals"))).GetProperty("items").GetArrayLength());
        var preview = await f.Ok(await owner.Client.SendAsync(HttpMethod.Post, $"{f.P}/grants/{grantId}/evaluate", new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "feature/gov-1" }, null));
        Assert.Equal("PreviewAllowed", preview.GetProperty("decision").GetString());
    }

    [Fact]
    [Trait("Scenario", "P02-T35")]
    public async Task StopAndRevokeRacingPreviewsAreOrdered()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, key, grantId) = await f.GrantAsync();
        var body = new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "feature/gov-1" };
        var control = await f.Ok(await f.Client.GetAsync($"{f.P}/governance-control"));
        var previews = Enumerable.Range(0, 6).Select(_ => f.Send(HttpMethod.Post, $"{f.P}/grants/{grantId}/evaluate", body)).ToList();
        var stop = f.Send(HttpMethod.Post, $"{f.P}/governance-control/stop", new { reason = "race" }, $"\"{control.GetProperty("version").GetString()}\"");
        var all = await Task.WhenAll(previews.Append(stop));
        Assert.Equal(HttpStatusCode.OK, all[^1].StatusCode);
        foreach (var p in all[..^1])
        {
            Assert.True(p.StatusCode is HttpStatusCode.OK or HttpStatusCode.ServiceUnavailable, p.StatusCode.ToString());
        }

        // Everything after the committed stop is denied.
        var after = await f.Evaluate(grantId, body);
        Assert.Equal("Denied", after.GetProperty("decision").GetString());
        Assert.Contains("EMERGENCY_STOP", after.GetProperty("reasonCodes").EnumerateArray().Select(x => x.GetString()));

        var revoke = f.Send(HttpMethod.Post, $"{f.P}/grants/{grantId}/revoke", new { reason = "race" });
        var during = f.Send(HttpMethod.Post, $"{f.P}/grants/{grantId}/evaluate", body);
        var raced = await Task.WhenAll(revoke, during);
        Assert.Equal(HttpStatusCode.OK, raced[0].StatusCode);
        Assert.Contains("GRANT_REVOKED", (await f.Evaluate(grantId, body)).GetProperty("reasonCodes").EnumerateArray().Select(x => x.GetString()));

        // Previews are never stored as permissions.
        Assert.Equal(0L, await f.Db.ScalarAsync<long>("SELECT count(*) FROM information_schema.columns WHERE table_schema = 'sdm' AND (column_name LIKE '%allowed%' OR column_name LIKE '%permission%')")
            - await f.Db.ScalarAsync<long>("SELECT count(*) FROM information_schema.columns WHERE table_schema = 'sdm' AND column_name = 'allowed_mode'"));
    }

    [Fact]
    [Trait("Scenario", "P02-T52")]
    public async Task RestoredGrantsRequireANewProposal()
    {
        await using var f = await GovFlow.StartAsync();
        var (taskId, key, grantId) = await f.GrantAsync();
        var dump = Path.Combine(Path.GetTempPath(), $"sdm-gov-backup-{Guid.NewGuid():N}.dump");
        try
        {
            await Run("pg_dump", $"-h {TestEnvironment.Host} -p {TestEnvironment.Port} -U sdm_backup -d {f.Db.Name} -n sdm -Fc -f {dump}", TestEnvironment.BackupPassword);
            await using var target = await TestDatabase.CreateEmptyForRestoreAsync();
            await using (var admin = new NpgsqlConnection(TestEnvironment.Connection(target.Name, TestEnvironment.Superuser, TestEnvironment.SuperuserPassword)))
            {
                await admin.OpenAsync();
                await using var drop = new NpgsqlCommand("DROP SCHEMA sdm", admin);
                await drop.ExecuteNonQueryAsync();
            }

            await Run("pg_restore", $"-h {TestEnvironment.Host} -p {TestEnvironment.Port} -U sdm_migrator -d {target.Name} --no-owner --no-privileges --exit-on-error {dump}", TestEnvironment.MigratorPassword);
            await target.ExecAsync("GRANT USAGE ON SCHEMA sdm TO sdm_app, sdm_backup; GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA sdm TO sdm_app; GRANT SELECT ON ALL TABLES IN SCHEMA sdm TO sdm_backup; " + PostRestoreSql, target.MigratorConnection);

            foreach (var t in GovernancePersistenceTests.GovernanceTables)
            {
                Assert.Equal(await f.Db.ScalarAsync<long>($"SELECT count(*) FROM sdm.{t}"), await target.ScalarAsync<long>($"SELECT count(*) FROM sdm.{t}"));
            }

            Assert.False(await target.ScalarAsync<bool>("SELECT has_table_privilege('sdm_app', 'sdm.execution_grants', 'UPDATE')"));
            await Assert.ThrowsAsync<PostgresException>(() => target.ExecAsync("DELETE FROM sdm.execution_grants", target.MigratorConnection));

            using var api = new ApiFactory(target, f.Api.Clock);
            var owner = new TestUser(f.Owner.Id, f.Owner.Email, f.Owner.Password, api.NewClient(), api);
            typeof(TestUser).GetProperty(nameof(TestUser.RecoveryCodes))!.SetValue(owner, f.Owner.RecoveryCodes);
            Assert.True((await owner.ReauthenticateAsync()).IsSuccessStatusCode);
            var grant = await f.Ok(await owner.Client.GetAsync($"{f.P}/grants/{grantId}"));
            Assert.Equal("Invalidated", grant.GetProperty("status").GetString());
            var preview = await f.Ok(await owner.Client.SendAsync(HttpMethod.Post, $"{f.P}/grants/{grantId}/evaluate", new { taskId, operation = "LocalImplement", bindingKey = key, targetRef = "feature/gov-1" },
                new Dictionary<string, string>()));
            Assert.Equal("Denied", preview.GetProperty("decision").GetString());
            var reasons = preview.GetProperty("reasonCodes").EnumerateArray().Select(x => x.GetString()).ToList();
            Assert.Contains("EMERGENCY_STOP", reasons);
            Assert.Contains("CONTROL_EPOCH_DRIFT", reasons);
            Assert.True((await f.Ok(await owner.Client.GetAsync("/api/v1/governance-control"))).GetProperty("isStopped").GetBoolean());
        }
        finally
        {
            File.Delete(dump);
        }
    }

    private static async Task Run(string tool, string arguments, string password)
    {
        var bin = Environment.GetEnvironmentVariable("SDM_PG_BIN");
        var info = new ProcessStartInfo(string.IsNullOrEmpty(bin) ? tool : Path.Combine(bin, tool), arguments)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        info.Environment["PGPASSWORD"] = password;
        using var process = Process.Start(info)!;
        var error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, $"{tool} exited {process.ExitCode}: {error}");
    }
}
