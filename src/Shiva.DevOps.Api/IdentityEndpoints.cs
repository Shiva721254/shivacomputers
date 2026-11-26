using System.Globalization;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;

namespace Shiva.DevOps.Api;

public sealed record LoginRequest(string Email, string Password);

public sealed record CodeRequest(string Code);

public sealed record LoginResponse(string Status);

public sealed record MfaSetupResponse(string SharedKey, string AuthenticatorUri);

public sealed record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

/// <summary>
/// Identity-compatible authentication routes: sign-in with TOTP MFA and recovery codes, MFA enrollment, logout and
/// session revocation. There is no registration route; owners are provisioned explicitly from the command line.
/// </summary>
public static class IdentityEndpoints
{
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan AbsoluteTimeout = TimeSpan.FromHours(8);
    public const string CookieName = "__Host-sdm.session";
    public const string AuthRateLimit = "auth";

    public static IServiceCollection AddSdmIdentity(this IServiceCollection services)
    {
        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.AddIdentityCore<AppUser>(DependencyInjection.ConfigureSdmIdentity).AddSdmIdentityStores().AddSignInManager();

        services.ConfigureApplicationCookie(o =>
        {
            o.Cookie.Name = CookieName;
            o.Cookie.HttpOnly = true;
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.Path = "/";
            o.ExpireTimeSpan = IdleTimeout;   // inactivity timeout
            o.SlidingExpiration = true;
            o.Events = new CookieAuthenticationEvents
            {
                OnRedirectToLogin = c => ProblemDetailsConfiguration.Write(c.HttpContext, 401, "unauthenticated", "Sign in first."),
                OnRedirectToAccessDenied = c => ProblemDetailsConfiguration.Write(c.HttpContext, 403, "forbidden", "Not allowed."),
                OnValidatePrincipal = async c =>
                {
                    // Absolute lifetime, independent of sliding renewal.
                    var issued = c.Principal?.FindFirst(Policies.SessionIssuedClaimType)?.Value;
                    var time = c.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
                    if (issued is null || !long.TryParse(issued, NumberStyles.None, CultureInfo.InvariantCulture, out var unix)
                        || time.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(unix) > AbsoluteTimeout)
                    {
                        c.RejectPrincipal();
                        await c.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                        return;
                    }

                    // Security stamp: revocation (logout, MFA change, revoke-all) takes effect on the next request.
                    await SecurityStampValidator.ValidatePrincipalAsync(c);
                },
            };
        });
        services.ConfigureExternalCookie(o => o.Cookie.SecurePolicy = CookieSecurePolicy.Always);
        services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, o =>
        {
            o.Cookie.Name = "__Host-sdm.2fa";
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.ExpireTimeSpan = TimeSpan.FromMinutes(5);
        });
        services.Configure<SecurityStampValidatorOptions>(o =>
        {
            o.ValidationInterval = TimeSpan.Zero;
            o.OnRefreshingPrincipal = ctx =>
            {
                // Keep session issue time and MFA state when the principal is refreshed.
                var keep = ctx.CurrentPrincipal?.Claims.Where(c => c.Type is Policies.SessionIssuedClaimType or Policies.MfaClaimType).ToList() ?? [];
                if (ctx.NewPrincipal?.Identity is ClaimsIdentity identity)
                {
                    identity.AddClaims(keep.Select(c => new Claim(c.Type, c.Value)));
                }

                return Task.CompletedTask;
            };
        });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(Policies.Authenticated, p => p.RequireAuthenticatedUser())
            .AddPolicy(Policies.OwnerMfa, p => p.RequireRole(Roles.Owner).RequireClaim(Policies.MfaClaimType, "true"));

        // Explicit per-user limit for MFA enrolment (setup + verification). Enforced inside the endpoints because the
        // shared rate-limiting middleware runs before authentication and cannot partition by user.
        services.AddSingleton(sp => new MfaEnrolmentLimiter(sp.GetRequiredService<IConfiguration>().GetValue("Security:MfaAttemptsPerMinute", 5)));

        services.AddAntiforgery(o =>
        {
            o.HeaderName = "X-XSRF-TOKEN";
            o.Cookie.Name = "__Host-sdm.xsrf";
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.HttpOnly = true;
        });
        return services;
    }

    /// <summary>Validates the anti-forgery token on every state-changing /api request.</summary>
    public static IApplicationBuilder UseCsrfProtection(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (context.Request.Path.StartsWithSegments("/api")
            && !HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method) && !HttpMethods.IsOptions(context.Request.Method))
        {
            var antiforgery = context.RequestServices.GetRequiredService<IAntiforgery>();
            if (!await antiforgery.IsRequestValidAsync(context))
            {
                await Audit(context, "csrf.rejected", AuditOutcome.Denied, context.Request.Path);
                await ProblemDetailsConfiguration.Write(context, 403, "csrf_invalid", "Missing or invalid anti-forgery token. Fetch /api/v1/auth/csrf and retry.");
                return;
            }
        }

        await next();
    });

    /// <summary>The acting principal for application services.</summary>
    public static Actor ToActor(this HttpContext context)
    {
        var user = context.User;
        Guid? id = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsed) ? parsed : null;
        return new Actor(id, user.IsInRole(Roles.Owner), user.HasClaim(Policies.MfaClaimType, "true"), context.CorrelationId());
    }

    public static void MapSdmIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/v1/auth");

        auth.MapGet("/csrf", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new { token = tokens.RequestToken, headerName = "X-XSRF-TOKEN" });
        }).AllowAnonymous();

        auth.MapPost("/login", async (LoginRequest request, HttpContext context, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            var user = string.IsNullOrWhiteSpace(request.Email) ? null : await users.FindByEmailAsync(request.Email.Trim());
            if (user is null)
            {
                await Audit(context, "auth.login", AuditOutcome.Denied, "unknown account");
                return Failure();
            }

            if (user.TwoFactorEnabled)
            {
                var result = await signIn.PasswordSignInAsync(user, request.Password ?? string.Empty, isPersistent: false, lockoutOnFailure: true);
                if (result.RequiresTwoFactor)
                {
                    await Audit(context, "auth.password.accepted", AuditOutcome.Succeeded, "mfa challenge issued", user.Id);
                    return Results.Ok(new LoginResponse("mfa_required"));
                }

                await Audit(context, "auth.login", AuditOutcome.Denied, result.IsLockedOut ? "locked out" : "invalid password", user.Id);
                return Failure();
            }

            var check = await signIn.CheckPasswordSignInAsync(user, request.Password ?? string.Empty, lockoutOnFailure: true);
            if (!check.Succeeded)
            {
                await Audit(context, "auth.login", AuditOutcome.Denied, check.IsLockedOut ? "locked out" : "invalid password", user.Id);
                return Failure();
            }

            await SignInSessionAsync(context, signIn, user, mfa: false);
            await Audit(context, "auth.login", AuditOutcome.Succeeded, "password only (MFA not enrolled)", user.Id);
            return Results.Ok(new LoginResponse(await users.IsInRoleAsync(user, Roles.Owner) ? "mfa_enrollment_required" : "signed_in"));
        }).AllowAnonymous().RequireRateLimiting(AuthRateLimit);

        auth.MapPost("/login/mfa", (CodeRequest request, HttpContext context, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
            CompleteSecondFactorAsync(context, users, signIn, request.Code, recovery: false)).AllowAnonymous().RequireRateLimiting(AuthRateLimit);

        auth.MapPost("/login/recovery", (CodeRequest request, HttpContext context, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
            CompleteSecondFactorAsync(context, users, signIn, request.Code, recovery: true)).AllowAnonymous().RequireRateLimiting(AuthRateLimit);

        auth.MapPost("/logout", async (HttpContext context, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            var user = await users.GetUserAsync(context.User);
            if (user is not null)
            {
                await users.UpdateSecurityStampAsync(user); // invalidates every copy of the session cookie
            }

            await signIn.SignOutAsync();
            await Audit(context, "auth.logout", AuditOutcome.Succeeded, null, user?.Id);
            return Results.NoContent();
        }).RequireAuthorization(Policies.Authenticated);

        auth.MapPost("/sessions/revoke", async (HttpContext context, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            var user = await users.GetUserAsync(context.User);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            await users.UpdateSecurityStampAsync(user);
            await signIn.SignOutAsync();
            await Audit(context, "auth.sessions.revoked", AuditOutcome.Succeeded, "all sessions", user.Id);
            return Results.NoContent();
        }).RequireAuthorization(Policies.Authenticated);

        // Generating an authenticator key changes security state, so setup is a CSRF-protected POST (never GET).
        auth.MapPost("/mfa/setup", async (HttpContext context, UserManager<AppUser> users, SignInManager<AppUser> signIn, MfaEnrolmentLimiter limiter) =>
        {
            var user = await users.GetUserAsync(context.User);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            using var permit = limiter.Acquire(user.Id);
            if (!permit.IsAcquired)
            {
                await Audit(context, "auth.mfa.setup", AuditOutcome.Denied, "rate limited", user.Id);
                return Problem(429, "rate_limited", "Too many MFA attempts; wait a minute.");
            }

            if (user.TwoFactorEnabled)
            {
                await Audit(context, "auth.mfa.setup", AuditOutcome.Denied, "already enrolled", user.Id);
                return Problem(409, "mfa_already_enabled", "MFA is already enabled.");
            }

            var key = await users.GetAuthenticatorKeyAsync(user);
            if (string.IsNullOrEmpty(key))
            {
                // Resetting the key changes the security stamp; re-issue this session (same issue time, same MFA state).
                IdentityResult reset;
                try
                {
                    reset = await users.ResetAuthenticatorKeyAsync(user);
                }
                catch (DbUpdateException)
                {
                    reset = IdentityResult.Failed();   // a concurrent setup stored a key first
                }

                if (!reset.Succeeded)
                {
                    DiscardPendingIdentityChanges(context);
                    await Audit(context, "auth.mfa.setup", AuditOutcome.Failed, "key not persisted", user.Id);
                    return Problem(409, "mfa_setup_conflict", "Enrolment changed concurrently. Reload and try again.");
                }

                key = await users.GetAuthenticatorKeyAsync(user);
                await RefreshSessionAsync(context, signIn, user);
            }

            if (string.IsNullOrEmpty(key))
            {
                return Problem(409, "mfa_setup_conflict", "Enrolment changed concurrently. Reload and try again.");
            }

            await Audit(context, "auth.mfa.setup", AuditOutcome.Succeeded, "authenticator key issued (not logged)", user.Id);
            context.Response.Headers.CacheControl = "no-store";
            var label = Uri.EscapeDataString("Shiva DevOps Manager:" + user.Email);
            return Results.Ok(new MfaSetupResponse(key, $"otpauth://totp/{label}?secret={key}&issuer={Uri.EscapeDataString("Shiva DevOps Manager")}&digits=6"));
        }).RequireAuthorization(Policies.Authenticated);

        auth.MapPost("/mfa/enable", async (CodeRequest request, HttpContext context, UserManager<AppUser> users, SignInManager<AppUser> signIn, MfaEnrolmentLimiter limiter, SdmDbContext db) =>
        {
            var user = await users.GetUserAsync(context.User);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            using var permit = limiter.Acquire(user.Id);
            if (!permit.IsAcquired)
            {
                await Audit(context, "auth.mfa.enable", AuditOutcome.Denied, "rate limited", user.Id);
                return Problem(429, "rate_limited", "Too many MFA attempts; wait a minute.");
            }

            // Initial enrolment only: never re-enrol or regenerate recovery codes for an enrolled account.
            if (user.TwoFactorEnabled)
            {
                await Audit(context, "auth.mfa.enable", AuditOutcome.Denied, "already enrolled", user.Id);
                return Problem(409, "mfa_already_enabled", "MFA is already enabled.");
            }

            // The code is validated before anything is written.
            var code = StrictCode(request.Code);
            if (code is null || !await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, code))
            {
                await Audit(context, "auth.mfa.enable", AuditOutcome.Denied, "invalid code", user.Id);
                return Problem(422, "invalid_code", "The verification code is not valid.");
            }

            var outcome = await EnrolAtomicallyAsync(db, users, user.Id, code, context.RequestAborted);
            if (outcome.Codes is null)
            {
                await Audit(context, "auth.mfa.enable", outcome.Conflict ? AuditOutcome.Denied : AuditOutcome.Failed, outcome.Reason, user.Id);
                return outcome.Conflict
                    ? Problem(409, "mfa_already_enabled", "MFA is already enabled.")
                    : Problem(409, "mfa_enrolment_conflict", "Enrolment could not be completed; nothing was changed. Try again.");
            }

            // Only after a successful commit: issue the MFA-satisfied session (original issue time kept) and disclose codes.
            await SignInSessionAsync(context, signIn, outcome.User!, mfa: true, context.User.FindFirst(Policies.SessionIssuedClaimType)?.Value);
            await Audit(context, "auth.mfa.enabled", AuditOutcome.Succeeded, "recovery codes issued (not logged)", user.Id);
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new RecoveryCodesResponse(outcome.Codes));
        }).RequireAuthorization(Policies.Authenticated);
    }

    private sealed record EnrolmentOutcome(IReadOnlyList<string>? Codes, AppUser? User, bool Conflict, string Reason);

    /// <summary>
    /// Enables MFA, stores recovery codes and rotates the security stamp in ONE PostgreSQL transaction. Identity's EF
    /// store shares this request's scoped <see cref="SdmDbContext"/>, so its SaveChanges calls join the transaction.
    /// The user row is locked FOR UPDATE and eligibility is re-checked inside the transaction, which serializes
    /// concurrent enrolments for the same account. Any failed result, exception or cancellation rolls everything back
    /// and discards tracked changes; nothing is committed, disclosed or signed in unless every step succeeded.
    /// </summary>
    private static async Task<EnrolmentOutcome> EnrolAtomicallyAsync(SdmDbContext db, UserManager<AppUser> users, Guid userId, string code, CancellationToken ct)
    {
        db.ChangeTracker.Clear();   // never let entities loaded earlier in the request leak into this unit of work
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, ct);
        try
        {
            var locked = await db.Users.FromSqlInterpolated($"SELECT * FROM sdm.identity_users WHERE id = {userId} FOR UPDATE").SingleOrDefaultAsync(ct);
            if (locked is null)
            {
                return await AbortAsync("account missing", conflict: false);
            }

            if (locked.TwoFactorEnabled)
            {
                return await AbortAsync("already enrolled (concurrent request committed first)", conflict: true);
            }

            if (!await users.VerifyTwoFactorTokenAsync(locked, users.Options.Tokens.AuthenticatorTokenProvider, code))
            {
                return await AbortAsync("authenticator key changed during enrolment", conflict: false);
            }

            if (!(await users.SetTwoFactorEnabledAsync(locked, true)).Succeeded)
            {
                return await AbortAsync("enable not persisted", conflict: false);
            }

            var codes = (await users.GenerateNewTwoFactorRecoveryCodesAsync(locked, 10))?.ToList();
            if (codes is not { Count: 10 })
            {
                return await AbortAsync("recovery codes not persisted", conflict: false);
            }

            if (!(await users.UpdateSecurityStampAsync(locked)).Succeeded)   // other sessions must sign in again with MFA
            {
                return await AbortAsync("security stamp not persisted", conflict: false);
            }

            await tx.CommitAsync(ct);
            return new EnrolmentOutcome(codes, locked, Conflict: false, "committed");
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or OperationCanceledException or Npgsql.NpgsqlException)
        {
            return await AbortAsync(ex is OperationCanceledException ? "cancelled before commit" : "persistence error", conflict: false);
        }

        async Task<EnrolmentOutcome> AbortAsync(string reason, bool conflict)
        {
            try
            {
                await tx.RollbackAsync(CancellationToken.None);
            }
            catch (InvalidOperationException)
            {
                // already completed or connection broken: PostgreSQL discards the uncommitted transaction
            }

            db.ChangeTracker.Clear();
            return new EnrolmentOutcome(null, null, conflict, reason);
        }
    }

    private static async Task<IResult> CompleteSecondFactorAsync(HttpContext context, UserManager<AppUser> users, SignInManager<AppUser> signIn, string? code, bool recovery)
    {
        var user = await signIn.GetTwoFactorAuthenticationUserAsync();
        if (user is null)
        {
            return Problem(401, "mfa_session_missing", "Sign in with your password first.");
        }

        if (await users.IsLockedOutAsync(user))
        {
            await Audit(context, "auth.mfa", AuditOutcome.Denied, "locked out", user.Id);
            return Failure();
        }

        var valid = recovery
            ? (await users.RedeemTwoFactorRecoveryCodeAsync(user, (code ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal))).Succeeded
            : StrictCode(code) is { } totp && await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, totp);
        if (!valid)
        {
            await users.AccessFailedAsync(user);
            await Audit(context, recovery ? "auth.recovery" : "auth.mfa", AuditOutcome.Denied, "invalid code", user.Id);
            return Failure();
        }

        await context.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme);
        if (!(await users.ResetAccessFailedCountAsync(user)).Succeeded)
        {
            return Failure();
        }

        await SignInSessionAsync(context, signIn, user, mfa: true);
        await Audit(context, recovery ? "auth.recovery.used" : "auth.mfa", AuditOutcome.Succeeded, null, user.Id);
        return Results.Ok(new LoginResponse("signed_in"));
    }

    /// <summary>
    /// A failed Identity write leaves modified entities in the request's change tracker; discard them so a later
    /// unrelated SaveChanges (for example the audit record) cannot persist half-applied authentication state.
    /// </summary>
    private static void DiscardPendingIdentityChanges(HttpContext context) =>
        context.RequestServices.GetRequiredService<SdmDbContext>().ChangeTracker.Clear();

    /// <summary>Re-issues the current session after a security-stamp change without extending its absolute lifetime.</summary>
    private static Task RefreshSessionAsync(HttpContext context, SignInManager<AppUser> signIn, AppUser user) =>
        SignInSessionAsync(context, signIn, user, context.User.HasClaim(Policies.MfaClaimType, "true"), context.User.FindFirst(Policies.SessionIssuedClaimType)?.Value);

    private static Task SignInSessionAsync(HttpContext context, SignInManager<AppUser> signIn, AppUser user, bool mfa, string? issuedAt = null)
    {
        var time = context.RequestServices.GetRequiredService<TimeProvider>();
        var claims = new List<Claim>
        {
            new(Policies.SessionIssuedClaimType, issuedAt ?? time.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
            new(Policies.MfaClaimType, mfa ? "true" : "false"),
            new("amr", mfa ? "mfa" : "pwd"),
        };
        return signIn.SignInWithClaimsAsync(user, new AuthenticationProperties { IsPersistent = false }, claims);
    }

    /// <summary>Exactly six ASCII digits; spaces are the only separators tolerated. Excess or foreign characters reject the code.</summary>
    public static string? StrictCode(string? code)
    {
        var compact = (code ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal);
        return compact.Length == 6 && compact.All(char.IsAsciiDigit) ? compact : null;
    }

    private static IResult Failure() => Problem(401, "invalid_credentials", "Sign-in failed.");

    private static IResult Problem(int status, string code, string detail) =>
        Results.Problem(detail: detail, statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = code, ["retryable"] = false });

    internal static async Task Audit(HttpContext context, string eventType, AuditOutcome outcome, string? detail, Guid? userId = null)
    {
        var store = context.RequestServices.GetRequiredService<IAuditStore>();
        var time = context.RequestServices.GetRequiredService<TimeProvider>();
        var actor = userId is { } id ? $"user:{id}" : context.ToActor().Name;
        await store.AppendAsync(AuditEvent.Record(actor, eventType, outcome, context.CorrelationId(), time.GetUtcNow(), detail: detail), context.RequestAborted);
    }

    internal static string Base64(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
}

/// <summary>Per-user fixed-window limiter for MFA enrolment operations.</summary>
public sealed class MfaEnrolmentLimiter(int permitsPerMinute) : IDisposable
{
    private readonly PartitionedRateLimiter<Guid> limiter = PartitionedRateLimiter.Create<Guid, Guid>(id =>
        RateLimitPartition.GetFixedWindowLimiter(id, _ => new FixedWindowRateLimiterOptions { PermitLimit = Math.Max(1, permitsPerMinute), Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

    public RateLimitLease Acquire(Guid userId) => limiter.AttemptAcquire(userId);

    public void Dispose() => limiter.Dispose();
}
