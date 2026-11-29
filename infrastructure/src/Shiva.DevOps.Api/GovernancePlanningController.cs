using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shiva.DevOps.Application;

namespace Shiva.DevOps.Api;

/// <summary>
/// Shared governance HTTP plumbing: verified caller from claims, bounded strict JSON body reading (413/415/422),
/// Idempotency-Key + If-Match envelope and request digest. Authorization decisions live in the services.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.Authenticated)]
public abstract class GovernanceControllerBase : ControllerBase
{
    protected GovCaller Caller
    {
        get
        {
            var issued = User.FindFirst(Policies.SessionIssuedClaimType)?.Value;
            DateTimeOffset? at = long.TryParse(issued, NumberStyles.None, CultureInfo.InvariantCulture, out var unix) ? DateTimeOffset.FromUnixTimeSeconds(unix) : null;
            return new GovCaller(HttpContext.ToActor(), at, User.IsInRole(Roles.SyncService));
        }
    }

    protected async Task<IActionResult> Mutate<TReq, TRes>(Func<TReq, Mutation, Task<GovResult<TRes>>> call)
        where TReq : class
    {
        var (body, raw, error) = await ReadAsync<TReq>();
        if (error is not null)
        {
            return error;
        }

        var path = Request.Path.Value!.ToLowerInvariant();
        var digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{Request.Method}\n{path}\n").Concat(raw).ToArray()));
        var key = Request.Headers["Idempotency-Key"].ToString();
        var ifMatch = Request.Headers.IfMatch.ToString();
        var mutation = new Mutation($"{Request.Method} {path}", string.IsNullOrEmpty(key) ? null : key, digest, string.IsNullOrEmpty(ifMatch) ? null : ifMatch);
        return this.ToGovernanceResult(await call(body!, mutation));
    }

    protected async Task<IActionResult> WithBody<TReq, TRes>(Func<TReq, Task<GovResult<TRes>>> call)
        where TReq : class
    {
        var (body, _, error) = await ReadAsync<TReq>();
        return error ?? this.ToGovernanceResult(await call(body!));
    }

    protected IActionResult Result<T>(GovResult<T> result) => this.ToGovernanceResult(result);

    private async Task<(T? Body, byte[] Raw, IActionResult? Error)> ReadAsync<T>()
        where T : class
    {
        if (Request.ContentLength > GovernanceJson.MaxBodyBytes)
        {
            return (null, [], this.GovernanceProblem(413, "payload_too_large", "Request bodies are limited to 1 MiB."));
        }

        var type = Request.ContentType ?? string.Empty;
        if (!type.StartsWith("application/json", StringComparison.OrdinalIgnoreCase))
        {
            return (null, [], this.GovernanceProblem(415, "unsupported_media_type", "Send application/json."));
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = await Request.Body.ReadAsync(chunk, HttpContext.RequestAborted)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > GovernanceJson.MaxBodyBytes)
            {
                return (null, [], this.GovernanceProblem(413, "payload_too_large", "Request bodies are limited to 1 MiB."));
            }
        }

        var raw = buffer.ToArray();
        try
        {
            var body = JsonSerializer.Deserialize<T>(raw, GovernanceJson.Options);
            return body is null
                ? (null, raw, this.GovernanceProblem(422, "validation_failed", "body: A JSON object is required."))
                : (body, raw, null);
        }
        catch (JsonException ex)
        {
            var where = ex.Path is { Length: > 0 } p ? p : "body";
            return (null, raw, this.GovernanceProblem(422, "validation_failed", $"{where}: Malformed, unknown, duplicate or mistyped JSON member."));
        }
    }
}

[Route("api/v1/projects/{projectId:guid}")]
public sealed class GovernancePlanningController(GovernancePlanningService planning) : GovernanceControllerBase
{
    [HttpGet("milestones")]
    public async Task<IActionResult> ListMilestones(Guid projectId, string? cursor, int? limit, CancellationToken ct) =>
        Result(await planning.ListMilestonesAsync(Caller, projectId, cursor, limit, ct));

    [HttpPost("milestones")]
    public Task<IActionResult> CreateMilestone(Guid projectId, CancellationToken ct) =>
        Mutate<CreateMilestoneRequest, MilestoneDto>((r, m) => planning.CreateMilestoneAsync(Caller, projectId, m, r, ct));

    [HttpGet("milestones/{milestoneId:guid}")]
    public async Task<IActionResult> GetMilestone(Guid projectId, Guid milestoneId, CancellationToken ct) =>
        Result(await planning.GetMilestoneAsync(Caller, projectId, milestoneId, ct));

    [HttpPatch("milestones/{milestoneId:guid}")]
    public Task<IActionResult> UpdateMilestone(Guid projectId, Guid milestoneId, CancellationToken ct) =>
        Mutate<UpdateMilestoneRequest, MilestoneDto>((r, m) => planning.UpdateMilestoneAsync(Caller, projectId, milestoneId, m, r, ct));

    [HttpGet("milestones/{milestoneId:guid}/requirements")]
    public async Task<IActionResult> ListRequirements(Guid projectId, Guid milestoneId, string? cursor, int? limit, CancellationToken ct) =>
        Result(await planning.ListRequirementsAsync(Caller, projectId, milestoneId, cursor, limit, ct));

    [HttpPost("milestones/{milestoneId:guid}/requirements")]
    public Task<IActionResult> CreateRequirement(Guid projectId, Guid milestoneId, CancellationToken ct) =>
        Mutate<CreateRequirementRequest, RequirementRevisionDto>((r, m) => planning.CreateRequirementAsync(Caller, projectId, milestoneId, m, r, ct));

    [HttpGet("requirements/{requirementId:guid}/revisions")]
    public async Task<IActionResult> ListRevisions(Guid projectId, Guid requirementId, string? cursor, int? limit, CancellationToken ct) =>
        Result(await planning.ListRevisionsAsync(Caller, projectId, requirementId, cursor, limit, ct));

    [HttpPost("requirements/{requirementId:guid}/revisions")]
    public Task<IActionResult> CreateRevision(Guid projectId, Guid requirementId, CancellationToken ct) =>
        Mutate<CreateRevisionRequest, RequirementRevisionDto>((r, m) => planning.CreateRevisionAsync(Caller, projectId, requirementId, m, r, ct));

    [HttpGet("requirements/{requirementId:guid}/revisions/{revisionId:guid}")]
    public async Task<IActionResult> GetRevision(Guid projectId, Guid requirementId, Guid revisionId, CancellationToken ct) =>
        Result(await planning.GetRevisionAsync(Caller, projectId, requirementId, revisionId, ct));

    [HttpGet("tasks")]
    public async Task<IActionResult> ListTasks(Guid projectId, Guid? milestoneId, string? state, string? cursor, int? limit, CancellationToken ct) =>
        Result(await planning.ListTasksAsync(Caller, projectId, milestoneId, state, cursor, limit, ct));

    [HttpPost("tasks")]
    public Task<IActionResult> CreateTask(Guid projectId, CancellationToken ct) =>
        Mutate<CreateTaskRequest, TaskDto>((r, m) => planning.CreateTaskAsync(Caller, projectId, m, r, ct));

    [HttpGet("tasks/{taskId:guid}")]
    public async Task<IActionResult> GetTask(Guid projectId, Guid taskId, CancellationToken ct) =>
        Result(await planning.GetTaskAsync(Caller, projectId, taskId, ct));

    [HttpPatch("tasks/{taskId:guid}")]
    public Task<IActionResult> UpdateTask(Guid projectId, Guid taskId, CancellationToken ct) =>
        Mutate<UpdateTaskRequest, TaskDto>((r, m) => planning.UpdateTaskAsync(Caller, projectId, taskId, m, r, ct));

    [HttpPost("tasks/{taskId:guid}/dependencies")]
    public Task<IActionResult> AddDependency(Guid projectId, Guid taskId, CancellationToken ct) =>
        Mutate<DependencyRequest, TaskDto>((r, m) => planning.AddDependencyAsync(Caller, projectId, taskId, m, r, ct));

    [HttpPost("tasks/{taskId:guid}/dependencies/remove")]
    public Task<IActionResult> RemoveDependency(Guid projectId, Guid taskId, CancellationToken ct) =>
        Mutate<DependencyRequest, TaskDto>((r, m) => planning.RemoveDependencyAsync(Caller, projectId, taskId, m, r, ct));

    [HttpPost("tasks/{taskId:guid}/requirements")]
    public Task<IActionResult> ReplaceRequirements(Guid projectId, Guid taskId, CancellationToken ct) =>
        Mutate<TaskRequirementsRequest, TaskDto>((r, m) => planning.ReplaceRequirementLinksAsync(Caller, projectId, taskId, m, r, ct));

    [HttpPost("tasks/{taskId:guid}/repository-bindings")]
    public Task<IActionResult> ReplaceBindings(Guid projectId, Guid taskId, CancellationToken ct) =>
        Mutate<RepositoryBindingsRequest, TaskDto>((r, m) => planning.ReplaceBindingsAsync(Caller, projectId, taskId, m, r, ct));

    [HttpGet("progress")]
    public async Task<IActionResult> Progress(Guid projectId, CancellationToken ct) =>
        Result(await planning.ProgressAsync(Caller, projectId, ct));
}
