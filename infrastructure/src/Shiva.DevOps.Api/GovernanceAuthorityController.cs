using Microsoft.AspNetCore.Mvc;
using Shiva.DevOps.Application;

namespace Shiva.DevOps.Api;

/// <summary>Proposals, approvals, grants, previews, policies and emergency stop. No endpoint executes anything.</summary>
[Route("api/v1")]
public sealed class GovernanceAuthorityController(GovernanceApprovalService approvals, GovernanceExportService exports) : GovernanceControllerBase
{
    private const string P = "projects/{projectId:guid}/";

    [HttpGet(P + "proposals")]
    public async Task<IActionResult> ListProposals(Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        Result(await approvals.ListProposalsAsync(Caller, projectId, cursor, limit, ct));

    [HttpPost(P + "proposals")]
    public Task<IActionResult> Submit(Guid projectId, CancellationToken ct) =>
        Mutate<ProposalRequest, ProposalDetail>((r, m) => approvals.SubmitAsync(Caller, projectId, m, r, ct));

    [HttpGet(P + "proposals/{proposalId:guid}")]
    public async Task<IActionResult> GetProposal(Guid projectId, Guid proposalId, CancellationToken ct) =>
        Result(await approvals.GetProposalAsync(Caller, projectId, proposalId, ct));

    [HttpPost(P + "proposals/{proposalId:guid}/approve")]
    public Task<IActionResult> Approve(Guid projectId, Guid proposalId, CancellationToken ct) =>
        Mutate<ApproveRequest, GrantDetail>((r, m) => approvals.ApproveAsync(Caller, projectId, proposalId, m, r, ct));

    [HttpPost(P + "proposals/{proposalId:guid}/reject")]
    public Task<IActionResult> Reject(Guid projectId, Guid proposalId, CancellationToken ct) =>
        Mutate<ReasonedDecisionRequest, DecisionDto>((r, m) => approvals.RejectAsync(Caller, projectId, proposalId, m, r, ct));

    [HttpPost(P + "proposals/{proposalId:guid}/withdraw")]
    public Task<IActionResult> Withdraw(Guid projectId, Guid proposalId, CancellationToken ct) =>
        Mutate<ReasonedDecisionRequest, DecisionDto>((r, m) => approvals.WithdrawAsync(Caller, projectId, proposalId, m, r, ct));

    [HttpGet(P + "grants")]
    public async Task<IActionResult> ListGrants(Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        Result(await approvals.ListGrantsAsync(Caller, projectId, cursor, limit, ct));

    [HttpGet(P + "grants/{grantId:guid}")]
    public async Task<IActionResult> GetGrant(Guid projectId, Guid grantId, CancellationToken ct) =>
        Result(await approvals.GetGrantAsync(Caller, projectId, grantId, ct));

    [HttpPost(P + "grants/{grantId:guid}/revoke")]
    public Task<IActionResult> Revoke(Guid projectId, Guid grantId, CancellationToken ct) =>
        Mutate<RevokeRequest, GrantDetail>((r, m) => approvals.RevokeAsync(Caller, projectId, grantId, m, r, ct));

    /// <summary>Fresh preview each call; returns 200 with Denied/Blocked decisions; executionAllowed is always false.</summary>
    [HttpPost(P + "grants/{grantId:guid}/evaluate")]
    public Task<IActionResult> Evaluate(Guid projectId, Guid grantId, CancellationToken ct) =>
        WithBody<EvaluateRequest, EvaluationDto>(r => approvals.EvaluateAsync(Caller, projectId, grantId, r, ct));

    [HttpGet(P + "grants/{grantId:guid}/assignment")]
    public async Task<IActionResult> Assignment(Guid projectId, Guid grantId, CancellationToken ct) =>
        Result(await exports.ExportAssignmentAsync(Caller, projectId, grantId, ct));

    [HttpGet(P + "policies")]
    public async Task<IActionResult> ListPolicies(Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        Result(await approvals.ListPoliciesAsync(Caller, projectId, cursor, limit, ct));

    [HttpPost(P + "policies")]
    public Task<IActionResult> CreatePolicy(Guid projectId, CancellationToken ct) =>
        Mutate<PolicyRequest, PolicyRevisionDto>((r, m) => approvals.CreatePolicyAsync(Caller, projectId, m, r, ct));

    [HttpGet(P + "policy-assignments")]
    public async Task<IActionResult> ListAssignments(Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        Result(await approvals.ListAssignmentsAsync(Caller, projectId, cursor, limit, ct));

    [HttpPost(P + "policy-assignments")]
    public Task<IActionResult> Assign(Guid projectId, CancellationToken ct) =>
        Mutate<PolicyAssignmentRequest, PolicyAssignmentDto>((r, m) => approvals.AssignPolicyAsync(Caller, projectId, m, r, ct));

    [HttpGet(P + "governance-control")]
    public async Task<IActionResult> ProjectControl(Guid projectId, CancellationToken ct) =>
        Result(await approvals.GetControlAsync(Caller, projectId, ct));

    [HttpPost(P + "governance-control/stop")]
    public Task<IActionResult> ProjectStop(Guid projectId, CancellationToken ct) =>
        Mutate<ControlStopRequest, ControlDto>((r, m) => approvals.SetControlAsync(Caller, projectId, m, stop: true, r.Reason, acknowledged: true, ct));

    [HttpPost(P + "governance-control/resume")]
    public Task<IActionResult> ProjectResume(Guid projectId, CancellationToken ct) =>
        Mutate<ControlResumeRequest, ControlDto>((r, m) => approvals.SetControlAsync(Caller, projectId, m, stop: false, r.Reason, r.Acknowledged, ct));

    [HttpGet("governance-control")]
    public async Task<IActionResult> GlobalControl(CancellationToken ct) =>
        Result(await approvals.GetControlAsync(Caller, null, ct));

    [HttpPost("governance-control/stop")]
    public Task<IActionResult> GlobalStop(CancellationToken ct) =>
        Mutate<ControlStopRequest, ControlDto>((r, m) => approvals.SetControlAsync(Caller, null, m, stop: true, r.Reason, acknowledged: true, ct));

    [HttpPost("governance-control/resume")]
    public Task<IActionResult> GlobalResume(CancellationToken ct) =>
        Mutate<ControlResumeRequest, ControlDto>((r, m) => approvals.SetControlAsync(Caller, null, m, stop: false, r.Reason, r.Acknowledged, ct));
}
