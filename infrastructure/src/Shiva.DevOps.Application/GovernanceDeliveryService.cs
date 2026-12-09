using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Application;

/// <summary>Body of a delivery action. The reason is required to cancel and ignored on retry.</summary>
public sealed record DeliveryActionInput(string? Reason);

/// <summary>
/// Owner actions on a GitHub delivery (ACCEPTANCE-P04 finding 4): retry a failed delivery, or cancel one that has not
/// been delivered. Owner with MFA and a recent session; idempotent mutations; audited. Both wait while a worker holds
/// the lease. Retry is blocked by an emergency stop because it re-arms an outbound write; cancel never is.
/// </summary>
public sealed partial class GovernanceApprovalService
{
    private const int DeliveryReasonMaxChars = 400;

    public Task<GovResult<DeliveryDto>> RetryDeliveryAsync(GovCaller c, Guid projectId, Guid executionId, Mutation mutation, CancellationToken ct) =>
        DeliveryActionAsync(c, projectId, executionId, mutation, "governance.delivery.retry", (s, d) => RetryAsync(s, projectId, d), ct);

    public Task<GovResult<DeliveryDto>> CancelDeliveryAsync(GovCaller c, Guid projectId, Guid executionId, Mutation mutation, DeliveryActionInput r, CancellationToken ct) =>
        DeliveryActionAsync(c, projectId, executionId, mutation, "governance.delivery.cancel", (s, d) => CancelAsync(s, d, r), ct);

    private Task<GovResult<DeliveryDto>> DeliveryActionAsync(GovCaller c, Guid projectId, Guid executionId, Mutation mutation, string evt,
        Func<IGovernanceSession, Delivery, Task<GovResult<DeliveryDto>?>> action, CancellationToken ct) =>
        store.WriteAsync(async s =>
        {
            if (await OwnerWithRecentSessionAsync(s, c, projectId, evt) is { } denied)
            {
                return denied;
            }

            return await GovKernel.MutateAsync(s, c, mutation, projectId, evt,
                op => ApplyDeliveryActionAsync(s, c, projectId, executionId, evt, op, action),
                async (id, status) => GovKernel.Replayed(await DeliveryById(s, projectId, id), status), e => e.Id);
        }, ct);

    private static async Task<GovResult<DeliveryDto>?> OwnerWithRecentSessionAsync(IGovernanceSession s, GovCaller c, Guid projectId, string evt)
    {
        var (level, _) = await GovKernel.AccessAsync(s, c, projectId);
        if (GovKernel.Require<DeliveryDto>(s, c, level, GovNeed.Owner, evt, projectId) is { } denied)
        {
            return denied;
        }

        return GovernanceAccess.IsRecentSession(c, s.Now)
            ? null
            : GovKernel.Fail<DeliveryDto>(s, c, 403, "reauthentication_required", "Sign in again (with MFA) within the last 10 minutes to change a delivery.", evt, projectId);
    }

    private static async Task<GovResult<DeliveryDto>> ApplyDeliveryActionAsync(IGovernanceSession s, GovCaller c, Guid projectId, Guid executionId, string evt, Guid op,
        Func<IGovernanceSession, Delivery, Task<GovResult<DeliveryDto>?>> action)
    {
        var delivery = await s.FirstAsync(s.Tracked<Delivery>().Where(x => x.ExecutionId == executionId && x.ProjectId == projectId));
        if (delivery is null)
        {
            return GovResult<DeliveryDto>.Fail(404, "not_found", "No delivery.");
        }

        if (delivery.IsLeased(s.Now))
        {
            return GovResult<DeliveryDto>.Fail(409, "delivery_busy", "The delivery worker is processing this delivery; try again in a few minutes.");
        }

        if (await action(s, delivery) is { } refused)
        {
            return refused;
        }

        s.Add(GovKernel.Audit(c, evt, AuditOutcome.Succeeded, projectId, $"delivery {delivery.Id} {delivery.State}", s.Now, op));
        await s.FlushAsync();
        return GovResult<DeliveryDto>.Ok(DeliveryDtoOf(delivery));
    }

    private static async Task<GovResult<DeliveryDto>?> RetryAsync(IGovernanceSession s, Guid projectId, Delivery delivery)
    {
        if (delivery.State != DeliveryState.Failed)
        {
            return GovResult<DeliveryDto>.Fail(409, "delivery_not_failed", "Only a failed delivery can be retried.");
        }

        var global = await s.LockControlAsync(GovernanceControl.GlobalKey);
        var project = await s.LockControlAsync(GovernanceControl.ProjectKey(projectId));
        if (global?.IsStopped != false || project?.IsStopped == true)
        {
            return GovResult<DeliveryDto>.Fail(409, "emergency_stop", "A delivery cannot be retried while an emergency stop is active.");
        }

        delivery.Retry(s.Now);
        return null;
    }

    private static Task<GovResult<DeliveryDto>?> CancelAsync(IGovernanceSession s, Delivery delivery, DeliveryActionInput r)
    {
        var reason = GovText.Required("reason", r.Reason, DeliveryReasonMaxChars);
        if (!delivery.CanCancel)
        {
            return Task.FromResult<GovResult<DeliveryDto>?>(GovResult<DeliveryDto>.Fail(409, "delivery_finished", "This delivery is already delivered or cancelled."));
        }

        delivery.Cancel(s.Now, reason);
        return Task.FromResult<GovResult<DeliveryDto>?>(null);
    }

    private static async Task<GovResult<DeliveryDto>> DeliveryById(IGovernanceSession s, Guid projectId, Guid? id)
    {
        var d = id is null ? null : await s.FirstAsync(s.Query<Delivery>().Where(x => x.Id == id && x.ProjectId == projectId));
        return d is null ? GovResult<DeliveryDto>.Fail(404, "not_found", "No delivery.") : GovResult<DeliveryDto>.Ok(DeliveryDtoOf(d));
    }

    private static DeliveryDto DeliveryDtoOf(Delivery d) => new(d.Id, d.State.ToString(), d.TargetRef, d.BaseRef, d.CommitSha, d.PullRequestNumber,
        d.PullRequestUrl, d.Attempts, d.LastError, d.NextAttemptAt, d.UpdatedAt);
}
