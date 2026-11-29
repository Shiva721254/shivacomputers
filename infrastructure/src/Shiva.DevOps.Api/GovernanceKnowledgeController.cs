using Microsoft.AspNetCore.Mvc;
using Shiva.DevOps.Application;

namespace Shiva.DevOps.Api;

/// <summary>Architecture decisions, risks and handoff checkpoints. References are metadata only; nothing is fetched.</summary>
[Route("api/v1/projects/{projectId:guid}")]
public sealed class GovernanceKnowledgeController(GovernanceExportService knowledge) : GovernanceControllerBase
{
    [HttpGet("decisions")]
    public async Task<IActionResult> ListDecisions(Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        Result(await knowledge.ListDecisionsAsync(Caller, projectId, cursor, limit, ct));

    [HttpPost("decisions")]
    public Task<IActionResult> CreateDecision(Guid projectId, CancellationToken ct) =>
        Mutate<CreateArchitectureDecisionRequest, ArchitectureDecisionDto>((r, m) => knowledge.CreateDecisionAsync(Caller, projectId, m, r, ct));

    [HttpGet("decisions/{decisionId:guid}")]
    public async Task<IActionResult> GetDecision(Guid projectId, Guid decisionId, CancellationToken ct) =>
        Result(await knowledge.GetDecisionAsync(Caller, projectId, decisionId, ct));

    [HttpGet("risks")]
    public async Task<IActionResult> ListRisks(Guid projectId, string? state, string? cursor, int? limit, CancellationToken ct) =>
        Result(await knowledge.ListRisksAsync(Caller, projectId, state, cursor, limit, ct));

    [HttpPost("risks")]
    public Task<IActionResult> CreateRisk(Guid projectId, CancellationToken ct) =>
        Mutate<CreateRiskRequest, RiskDto>((r, m) => knowledge.CreateRiskAsync(Caller, projectId, m, r, ct));

    [HttpGet("risks/{riskId:guid}")]
    public async Task<IActionResult> GetRisk(Guid projectId, Guid riskId, CancellationToken ct) =>
        Result(await knowledge.GetRiskAsync(Caller, projectId, riskId, ct));

    [HttpPatch("risks/{riskId:guid}")]
    public Task<IActionResult> UpdateRisk(Guid projectId, Guid riskId, CancellationToken ct) =>
        Mutate<UpdateRiskRequest, RiskDto>((r, m) => knowledge.UpdateRiskAsync(Caller, projectId, riskId, m, r, ct));

    [HttpGet("handoffs")]
    public async Task<IActionResult> ListHandoffs(Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        Result(await knowledge.ListHandoffsAsync(Caller, projectId, cursor, limit, ct));

    [HttpPost("handoffs")]
    public Task<IActionResult> CreateHandoff(Guid projectId, CancellationToken ct) =>
        Mutate<CreateHandoffRequest, HandoffDto>((r, m) => knowledge.CreateHandoffAsync(Caller, projectId, m, r, ct));

    [HttpGet("handoffs/{handoffId:guid}")]
    public async Task<IActionResult> GetHandoff(Guid projectId, Guid handoffId, CancellationToken ct) =>
        Result(await knowledge.GetHandoffAsync(Caller, projectId, handoffId, ct));

    [HttpGet("handoffs/{handoffId:guid}/export")]
    public async Task<IActionResult> ExportHandoff(Guid projectId, Guid handoffId, CancellationToken ct) =>
        Result(await knowledge.ExportHandoffAsync(Caller, projectId, handoffId, ct));
}
