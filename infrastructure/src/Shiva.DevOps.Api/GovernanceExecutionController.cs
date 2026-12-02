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

    [HttpPost(P + "executions/{executionId:guid}/cancel")]
    public Task<IActionResult> Cancel(Guid projectId, Guid executionId, CancellationToken ct) =>
        Mutate<CancelExecutionRequest, ExecutionDto>((r, m) => approvals.CancelExecutionAsync(Caller, projectId, executionId, m, r, ct));
}
