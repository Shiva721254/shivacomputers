using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Shiva.DevOps.Application;
using Shiva.DevOps.Infrastructure;

namespace Shiva.DevOps.Api;

[ApiController]
[Route("api/v1")]
[Authorize(Policy = Policies.Authenticated)]
public sealed class SystemController(IProjectStore store, IGitHubObserver observer, TimeProvider time, UserManager<AppUser> users, ISystemStatusStore status, IHostInspector host) : ControllerBase
{
    [HttpGet("me")]
    public async Task<ActionResult<MeDto>> Me()
    {
        var user = await users.GetUserAsync(User);
        if (user is null)
        {
            return Unauthorized();
        }

        var issued = long.TryParse(User.FindFirst(Policies.SessionIssuedClaimType)?.Value, out var unix)
            ? DateTimeOffset.FromUnixTimeSeconds(unix)
            : time.GetUtcNow();
        Response.Headers.CacheControl = "no-store";
        return new MeDto(user.Id, user.Email ?? string.Empty, (await users.GetRolesAsync(user)).ToList(), user.TwoFactorEnabled,
            User.HasClaim(Policies.MfaClaimType, "true"), issued, issued + IdentityEndpoints.AbsoluteTimeout);
    }

    /// <summary>Restricted to authenticated users; reports no secrets or connection details.</summary>
    [HttpGet("system/health")]
    public async Task<ActionResult<HealthDto>> Health(CancellationToken ct)
    {
        var database = await store.DatabaseAvailableAsync(ct);
        var dto = new HealthDto(database ? "Healthy" : "Degraded", database ? "Available" : "Unavailable", observer.Mode.ToString(), time.GetUtcNow(),
            typeof(SystemController).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.1.0");
        return database ? Ok(dto) : StatusCode(StatusCodes.Status503ServiceUnavailable, dto);
    }

    /// <summary>Database, worker heartbeat, backlog, latest backup and disk space for the System page. No secrets or paths.</summary>
    [HttpGet("system/status")]
    public async Task<ActionResult<SystemStatusDto>> Status(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var database = await store.DatabaseAvailableAsync(ct);
        var activity = database ? await status.ReadActivityAsync(ct) : new SystemActivity(null, null, 0, 0, null, null);
        var worker = SystemStatusRules.WorkerState(activity.WorkerSeenAt, now);
        var backup = SystemStatusRules.Backup(host.ReadBackups(), now);
        var disk = SystemStatusRules.Disk(host.ReadDisk());
        Response.Headers.CacheControl = "no-store";
        return new SystemStatusDto(SystemStatusRules.Overall(database, worker, backup, disk, activity.FailedOutbox), database ? "Available" : "Unavailable",
            worker, activity.WorkerSeenAt, activity.WorkerVersion, activity.PendingOutbox, activity.FailedOutbox, activity.LastSyncFinishedAt,
            activity.LastSyncDisposition, backup, disk, observer.Mode.ToString(), AppVersion, now);
    }

    private static string AppVersion =>
        typeof(SystemController).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.1.0";
}
