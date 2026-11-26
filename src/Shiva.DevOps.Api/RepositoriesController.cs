using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shiva.DevOps.Application;

namespace Shiva.DevOps.Api;

[ApiController]
[Route("api/v1/repositories")]
[Authorize(Policy = Policies.Authenticated)]
public sealed class RepositoriesController(ProjectCatalogService catalog) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<Page<RepositoryDto>>> List([FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken ct) =>
        await catalog.ListRepositoriesAsync(HttpContext.ToActor(), PageRequest.Create(cursor, limit), ct);

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        this.ToActionResult(await catalog.GetRepositoryAsync(HttpContext.ToActor(), id, ct));

    [HttpGet("{id:guid}/refs")]
    public async Task<IActionResult> Refs(Guid id, CancellationToken ct) =>
        this.ToActionResult(await catalog.GetRefsAsync(HttpContext.ToActor(), id, ct));

    [HttpGet("{id:guid}/pull-requests")]
    public async Task<IActionResult> PullRequests(Guid id, CancellationToken ct) =>
        this.ToActionResult(await catalog.GetPullRequestsAsync(HttpContext.ToActor(), id, ct));

    [HttpGet("{id:guid}/pipelines")]
    public async Task<IActionResult> Pipelines(Guid id, CancellationToken ct) =>
        this.ToActionResult(await catalog.GetPipelinesAsync(HttpContext.ToActor(), id, ct));
}
