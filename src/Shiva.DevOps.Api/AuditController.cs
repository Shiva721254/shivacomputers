using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shiva.DevOps.Application;

namespace Shiva.DevOps.Api;

/// <summary>Read-only audit access, scoped by role. There is no write, update or delete route.</summary>
[ApiController]
[Route("api/v1/audit")]
[Authorize(Policy = Policies.Authenticated)]
public sealed class AuditController(ProjectCatalogService catalog) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken ct) =>
        this.ToActionResult(await catalog.ListAuditAsync(HttpContext.ToActor(), PageRequest.Create(cursor, limit), ct));
}
