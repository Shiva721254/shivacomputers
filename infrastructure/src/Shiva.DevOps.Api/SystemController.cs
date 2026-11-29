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
public sealed class SystemController(IProjectStore store, IGitHubObserver observer, TimeProvider time, UserManager<AppUser> users) : ControllerBase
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
}
