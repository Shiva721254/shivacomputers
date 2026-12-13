using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure.GitHubWrite;
using Shiva.DevOps.Infrastructure.Workspaces;

namespace Shiva.DevOps.Infrastructure;

/// <summary>
/// SDM-P04-F04 delivery worker step. Claims one due delivery (SKIP LOCKED, lease), then pushes the deterministic commit
/// and opens the pull request. Emergency stop and GitHub:WriteMode=Off hold deliveries without consuming attempts and
/// are re-checked before every external step. Every transition is audited as <c>system:delivery</c>.
/// </summary>
public sealed class DeliveryService(SdmDbContext db, TimeProvider time, IGitHubWriteTokens tokens, DeliveryGit git, GitHubPullRequests pulls, MirrorRemote remote)
{
    private const string Actor = "system:delivery";
    private static readonly HashSet<string> Permanent = ["target_ref_exists", "candidate_mismatch", "repository_not_allowed", "token_too_broad", "synthetic_repository", "pr_unexpected"];

    public async Task<bool> RunOnceAsync(string workerId, CancellationToken ct)
    {
        var delivery = await ClaimAsync(workerId, ct);
        if (delivery is null)
        {
            return false;
        }

        try
        {
            await DeliverAsync(delivery, ct);
        }
        catch (Exception ex) when (ex is WorkspaceException or GitHubWriteException or HeldException)
        {
            var code = ex switch { WorkspaceException w => w.Code, GitHubWriteException g => g.Code, _ => "held" };
            await UpdateAsync(delivery.Id, d =>
            {
                if (ex is HeldException)
                {
                    d.Hold(Now(), ex.Message);
                    return;
                }

                d.Fail($"{code}: {ex.Message}", Permanent.Contains(code), Now());
                Audit(d, "governance.delivery.fail", AuditOutcome.Failed, $"delivery {d.Id} {code}");
            }, ct);
        }

        return true;
    }

    private async Task<Delivery?> ClaimAsync(string workerId, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var now = Now();
        var d = await db.Set<Delivery>().FromSqlInterpolated($"""
            SELECT * FROM sdm.deliveries
            WHERE state IN ('Pending', 'Pushed') AND next_attempt_at <= {now} AND (lease_expires_at IS NULL OR lease_expires_at <= {now})
            ORDER BY next_attempt_at, id LIMIT 1 FOR UPDATE SKIP LOCKED
            """).SingleOrDefaultAsync(ct);
        if (d is null)
        {
            return null;
        }

        d.Claim(workerId, now, TimeSpan.FromMinutes(10));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return d;
    }

    private async Task DeliverAsync(Delivery d, CancellationToken ct)
    {
        var candidate = await db.Set<ExecutionCandidate>().AsNoTracking().SingleAsync(c => c.Id == d.CandidateId, ct);
        var execution = await db.Set<ExecutionRequest>().AsNoTracking().SingleAsync(e => e.Id == d.ExecutionId, ct);
        var binding = (await db.Set<TaskRepository>().AsNoTracking().Where(b => b.TaskId == execution.TaskId).ToListAsync(ct)).Single(b => b.BindingKey == execution.BindingKey);
        var repo = await db.Set<Repository>().AsNoTracking().SingleAsync(r => r.Id == binding.RepositoryId, ct);
        var task = await db.Set<DevelopmentTask>().AsNoTracking().SingleAsync(t => t.Id == execution.TaskId, ct);
        if (!tokens.Enabled)
        {
            throw new HeldException("Waiting: GitHub writes are off (GitHub:WriteMode=Off).");
        }

        if (repo.ProviderMode != ProviderMode.GitHub)
        {
            throw new GitHubWriteException("synthetic_repository", "Synthetic repositories cannot be delivered to GitHub.");
        }

        var token = await TokenAsync(d, repo, ct);
        if (d.State == DeliveryState.Pending)
        {
            await HoldIfStoppedAsync(d, ct);
            var commit = await git.CommitAndPushAsync(new DeliveryGit.Request(repo.Id, candidate.Id, candidate.BaselineCommit, candidate.Patch, Files(candidate),
                d.TargetRef, d.CommitTime, remote.UrlFor(repo.Name), token.Token, $"SDM {task.Code}: {task.Title}\n\nCandidate {candidate.Digest}\nExecution {execution.Id}"), ct);
            await UpdateAsync(d.Id, x =>
            {
                x.MarkPushed(commit.Sha, Now());
                Audit(x, "governance.delivery.push", AuditOutcome.Succeeded, $"delivery {x.Id} pushed {commit.Sha[..12]} to {x.TargetRef}{(commit.AlreadyPushed ? " (already present)" : string.Empty)}");
            }, ct);
        }

        await HoldIfStoppedAsync(d, ct);
        await StopIfCancelledAsync(d, ct);
        var pr = await pulls.FindOpenAsync(token.Token, repo.Name, d.TargetRef, ct)
            ?? await pulls.CreateAsync(token.Token, repo.Name, d.TargetRef, d.BaseRef, $"SDM {task.Code}: {task.Title}",
                $"Delivered by Shiva DevOps Manager after an independent review and the owner's Integrate decision.\n\nCandidate digest: `{candidate.Digest}`\nExecution: `{execution.Id}`\n\nMerging is up to the owner.", ct);
        await UpdateAsync(d.Id, x =>
        {
            x.MarkDelivered(pr.Number, pr.Url, Now());
            Audit(x, "governance.delivery.pr", AuditOutcome.Succeeded, $"delivery {x.Id} pull request #{pr.Number}");
        }, ct);
    }

    private async Task<GitHubWriteToken> TokenAsync(Delivery d, Repository repo, CancellationToken ct)
    {
        if (!tokens.Enabled)
        {
            throw new HeldException("Waiting: GitHub writes are off (GitHub:WriteMode=Off).");
        }

        var installation = await db.Set<GitHubInstallation>().AsNoTracking()
            .SingleOrDefaultAsync(i => i.AccountId == repo.AccountId && i.Status == InstallationStatus.Active && i.ProviderMode == ProviderMode.GitHub, ct)
            ?? throw new GitHubWriteException("installation_missing", "No active GitHub installation for this repository.");
        return await tokens.TokenForAsync(installation.InstallationId, repo.ExternalId, ct);
    }

    private async Task HoldIfStoppedAsync(Delivery d, CancellationToken ct)
    {
        var global = await db.Set<GovernanceControl>().AsNoTracking().SingleOrDefaultAsync(c => c.ScopeKey == GovernanceControl.GlobalKey, ct);
        var project = await db.Set<GovernanceControl>().AsNoTracking().SingleOrDefaultAsync(c => c.ScopeKey == GovernanceControl.ProjectKey(d.ProjectId), ct);
        if (global is null || global.IsStopped || project?.IsStopped == true)
        {
            throw new HeldException("Waiting: emergency stop is active.");
        }
    }

    private async Task StopIfCancelledAsync(Delivery d, CancellationToken ct)
    {
        if (await db.Set<Delivery>().AsNoTracking().AnyAsync(x => x.Id == d.Id && x.State == DeliveryState.Cancelled, ct))
        {
            throw new HeldException("Cancelled by the owner before the pull request was opened.");
        }
    }

    internal static IReadOnlyList<FileChange> Files(ExecutionCandidate c)
    {
        using var doc = JsonDocument.Parse(c.Document);
        return doc.RootElement.GetProperty("files").EnumerateArray().Select(f => new FileChange(
            f.GetProperty("path").GetString()!, Enum.Parse<ChangeKind>(f.GetProperty("changeKind").GetString()!),
            f.GetProperty("oldBlob").GetString(), f.GetProperty("newBlob").GetString(), f.GetProperty("oldMode").GetString(),
            f.GetProperty("newMode").GetString(), f.GetProperty("sha256").GetString())).ToList();
    }

    private async Task UpdateAsync(Guid id, Action<Delivery> change, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var d = await db.Set<Delivery>().SingleAsync(x => x.Id == id, ct);
        if (d.State == DeliveryState.Cancelled)
        {
            return;   // the owner cancelled while this step ran (only possible after the lease expired): keep the cancel
        }

        change(d);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private void Audit(Delivery d, string type, AuditOutcome outcome, string detail) =>
        db.Add(AuditEvent.Record(Actor, type, outcome, d.Id.ToString("N")[..32], Now(), projectId: d.ProjectId, detail: detail));

    private DateTimeOffset Now() => GovText.Micro(time.GetUtcNow());

    private sealed class HeldException(string message) : Exception(message);
}
