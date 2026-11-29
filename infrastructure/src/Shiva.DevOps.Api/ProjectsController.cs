using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shiva.DevOps.Application;

namespace Shiva.DevOps.Api;

[ApiController]
[Route("api/v1/projects")]
[Authorize(Policy = Policies.Authenticated)]
public sealed class ProjectsController(ProjectCatalogService catalog) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<Page<ProjectDto>>> List([FromQuery] string? cursor, [FromQuery] int? limit, CancellationToken ct) =>
        await catalog.ListProjectsAsync(HttpContext.ToActor(), PageRequest.Create(cursor, limit), ct);

    [HttpPost]
    public async Task<IActionResult> Create(CreateProjectRequest request, CancellationToken ct) =>
        this.ToActionResult(await catalog.CreateProjectAsync(HttpContext.ToActor(), request, ct), p =>
        {
            Response.Headers.ETag = ETag(p.Version);
            return Created($"/api/v1/projects/{p.Id}", p);
        });

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        this.ToActionResult(await catalog.GetProjectAsync(HttpContext.ToActor(), id, ct), p =>
        {
            Response.Headers.ETag = ETag(p.Version);
            return Ok(p);
        });

    /// <summary>Requires If-Match with the current version (optimistic concurrency); 412 when stale.</summary>
    [HttpPatch("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, UpdateProjectRequest request, CancellationToken ct) =>
        this.ToActionResult(await catalog.UpdateProjectAsync(HttpContext.ToActor(), id, ParseIfMatch(Request.Headers.IfMatch.ToString()), request, ct), p =>
        {
            Response.Headers.ETag = ETag(p.Version);
            return Ok(p);
        });

    [HttpPost("{id:guid}/repositories")]
    public async Task<IActionResult> Associate(Guid id, AssociateRepositoryRequest request, CancellationToken ct) =>
        this.ToActionResult(await catalog.AssociateAsync(HttpContext.ToActor(), id, request.RepositoryId, ct),
            _ => StatusCode(StatusCodes.Status201Created));

    /// <summary>Removes the internal association only; the external repository is never touched.</summary>
    [HttpDelete("{id:guid}/repositories/{repositoryId:guid}")]
    public async Task<IActionResult> Dissociate(Guid id, Guid repositoryId, CancellationToken ct) =>
        this.ToActionResult(await catalog.DissociateAsync(HttpContext.ToActor(), id, repositoryId, ct), _ => NoContent());

    private static string ETag(long version) => $"\"{version.ToString(CultureInfo.InvariantCulture)}\"";

    private static long? ParseIfMatch(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith("W/", StringComparison.Ordinal))
        {
            trimmed = trimmed[2..];
        }

        trimmed = trimmed.Trim('"');
        return long.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var version) ? version : null;
    }
}
