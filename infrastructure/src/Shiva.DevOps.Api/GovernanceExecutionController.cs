using Microsoft.AspNetCore.Mvc;
using Shiva.DevOps.Application;

namespace Shiva.DevOps.Api;

/// <summary>SDM-P03-F01 execution requests: admit (policy-checked), read, list and cancel. Nothing here runs code.</summary>
[Route("api/v1")]
public sealed class GovernanceExecutionController(GovernanceApprovalService approvals) : GovernanceControllerBase
{
    private const string P = "projects/{projectId:guid}/";

    [HttpPost(P + "grants/{grantId:guid}/executions")]
    public Task<IActionResult> RequestExecution(Guid projectId, Guid grantId, CancellationToken ct) =>
        Mutate<ExecutionRequestInput, ExecutionDto>((r, m) => approvals.RequestExecutionAsync(Caller, projectId, grantId, m, r, ct));

    [HttpGet(P + "executions")]
    public async Task<IActionResult> List(Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        Result(await approvals.ListExecutionsAsync(Caller, projectId, cursor, limit, ct));

    [HttpGet(P + "executions/{executionId:guid}")]
    public async Task<IActionResult> Get(Guid projectId, Guid executionId, CancellationToken ct) =>
        Result(await approvals.GetExecutionAsync(Caller, projectId, executionId, ct));

    [HttpGet(P + "executions/{executionId:guid}/candidate")]
    public async Task<IActionResult> Candidate(Guid projectId, Guid executionId, CancellationToken ct) =>
        Result(await approvals.GetCandidateAsync(Caller, projectId, executionId, ct));

    [HttpPost(P + "executions/{executionId:guid}/candidate/reviews")]
    public Task<IActionResult> Review(Guid projectId, Guid executionId, CancellationToken ct) =>
        Mutate<ReviewInput, ReviewDto>((r, m) => approvals.SubmitReviewAsync(Caller, projectId, executionId, m, r, ct));

    [HttpGet(P + "executions/{executionId:guid}/candidate/reviews")]
    public async Task<IActionResult> Reviews(Guid projectId, Guid executionId, CancellationToken ct) =>
        Result(await approvals.ListReviewsAsync(Caller, projectId, executionId, ct));

    [HttpPost(P + "executions/{executionId:guid}/candidate/integration")]
    public Task<IActionResult> Decide(Guid projectId, Guid executionId, CancellationToken ct) =>
        Mutate<IntegrationInput, IntegrationDto>((r, m) => approvals.DecideIntegrationAsync(Caller, projectId, executionId, m, r, ct));

    [HttpGet(P + "executions/{executionId:guid}/candidate/integration")]
    public async Task<IActionResult> Integration(Guid projectId, Guid executionId, CancellationToken ct) =>
        Result(await approvals.GetIntegrationAsync(Caller, projectId, executionId, ct));

    /// <summary>Downloads the patch bundle (apply with <c>git apply</c>); its SHA-256 is in the header and the decision record.</summary>
    [HttpGet(P + "executions/{executionId:guid}/candidate/bundle")]
    public async Task<IActionResult> Bundle(Guid projectId, Guid executionId, CancellationToken ct)
    {
        var result = await approvals.GetBundleAsync(Caller, projectId, executionId, ct);
        if (result.Value is not { } bundle || result.Status != 200)
        {
            return Result(result);
        }

        Response.Headers["X-Content-SHA256"] = bundle.Sha256;
        Response.Headers.CacheControl = "no-store";
        return File(System.Text.Encoding.UTF8.GetBytes(bundle.Patch), "text/x-diff", bundle.FileName);
    }

    [HttpPost(P + "tasks/{taskId:guid}/prepared-patch")]
    public Task<IActionResult> UploadPatch(Guid projectId, Guid taskId, CancellationToken ct) =>
        Mutate<PatchInput, PreparedPatchDto>((r, m) => approvals.UploadPatchAsync(Caller, projectId, taskId, m, r, ct));

    [HttpGet(P + "tasks/{taskId:guid}/prepared-patch")]
    public async Task<IActionResult> PreparedPatch(Guid projectId, Guid taskId, CancellationToken ct) =>
        Result(await approvals.GetPatchAsync(Caller, projectId, taskId, ct));

    [HttpGet(P + "executions/{executionId:guid}/candidate/delivery")]
    public async Task<IActionResult> Delivery(Guid projectId, Guid executionId, CancellationToken ct) =>
        Result(await approvals.GetDeliveryAsync(Caller, projectId, executionId, ct));

    /// <summary>Owner retry of a failed delivery (MFA, recent session; blocked by an emergency stop).</summary>
    [HttpPost(P + "executions/{executionId:guid}/candidate/delivery/retry")]
    public Task<IActionResult> RetryDelivery(Guid projectId, Guid executionId, CancellationToken ct) =>
        Mutate<DeliveryActionInput, DeliveryDto>((_, m) => approvals.RetryDeliveryAsync(Caller, projectId, executionId, m, ct));

    /// <summary>Owner cancel of a delivery that is not delivered yet (MFA, recent session; reason required).</summary>
    [HttpPost(P + "executions/{executionId:guid}/candidate/delivery/cancel")]
    public Task<IActionResult> CancelDelivery(Guid projectId, Guid executionId, CancellationToken ct) =>
        Mutate<DeliveryActionInput, DeliveryDto>((r, m) => approvals.CancelDeliveryAsync(Caller, projectId, executionId, m, r, ct));

    [HttpPost(P + "executions/{executionId:guid}/cancel")]
    public Task<IActionResult> Cancel(Guid projectId, Guid executionId, CancellationToken ct) =>
        Mutate<CancelExecutionRequest, ExecutionDto>((r, m) => approvals.CancelExecutionAsync(Caller, projectId, executionId, m, r, ct));
}
