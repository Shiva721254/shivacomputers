using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shiva.DevOps.Application;

namespace Shiva.DevOps.Api;

[ApiController]
[Route("api/v1")]
[Authorize(Policy = Policies.Authenticated)]
public sealed class SynchronizationController(ProjectCatalogService catalog, RepositorySyncService sync, ISyncJobStore jobs) : ControllerBase
{
    [HttpGet("installations")]
    public async Task<IActionResult> Installations(CancellationToken ct) =>
        this.ToActionResult(await catalog.ListInstallationsAsync(HttpContext.ToActor(), jobs, ct));

    /// <summary>Durable, idempotent request; returns 202 with the job. The worker performs the read-only sync.</summary>
    [HttpPost("installations/{id:guid}/sync")]
    public async Task<IActionResult> Sync(Guid id, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken ct) =>
        this.ToActionResult(await sync.RequestAsync(HttpContext.ToActor(), id, idempotencyKey, ct),
            accepted => Accepted(accepted.StatusUrl, accepted));

    [HttpGet("sync-jobs/{id:guid}")]
    public async Task<IActionResult> Job(Guid id, CancellationToken ct) =>
        this.ToActionResult(await sync.GetJobAsync(HttpContext.ToActor(), id, ct));
}
