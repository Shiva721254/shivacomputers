using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.FileProviders;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;

namespace Shiva.DevOps.Api;

/// <summary>
/// API composition root. Commands (run once, then exit):
///   migrate                       apply migrations with ConnectionStrings:SdmMigrations (schema-owner role)
///   seed-synthetic                create the synthetic GitHub account and installation
///   provision-user EMAIL ROLE     create a user; password from SDM_PROVISION_PASSWORD (never a default)
///   grant-membership EMAIL PROJECT_CODE ROLE   give a non-owner account a project role (Auditor/Observer)
///   register-installation INSTALLATION_ID ACCOUNT_ID LOGIN [User|Organization]   real read-only installation (Observer:Mode=GitHub)
/// Without a command the web server starts. There is no public registration.
/// </summary>
#pragma warning disable CA1052 // WebApplicationFactory<Program> needs an instantiable type argument
public class Program
#pragma warning restore CA1052
{
    protected Program()
    {
    }

    public static async Task<int> Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args.Where(a => !IsCommand(a)).ToArray());
        if (args.Length > 0 && IsCommand(args[0]))
        {
            return await RunCommandAsync(builder, args);
        }

        var app = Build(builder);
        await app.RunAsync();
        return 0;
    }

    /// <summary>Every operator command. A verb missing here silently starts the web server instead (found 14 Dec 2026).</summary>
    public static readonly IReadOnlySet<string> Commands = new HashSet<string>(StringComparer.Ordinal)
    {
        "migrate", "seed-synthetic", "provision-user", "grant-membership", "register-installation",
    };

    public static bool IsCommand(string arg) => Commands.Contains(arg);

    public static WebApplication Build(WebApplicationBuilder builder)
    {
        builder.Services.AddSdmInfrastructure(builder.Configuration);
        builder.Services.AddSdmIdentity();
        builder.Services.AddSdmProblemDetails();
        builder.Services.AddControllers().ConfigureApiBehaviorOptions(o => o.InvalidModelStateResponseFactory = ctx =>
            new Microsoft.AspNetCore.Mvc.ObjectResult(new Microsoft.AspNetCore.Mvc.ProblemDetails
            {
                Status = 422,
                Title = "Validation failed",
                Detail = "The request body is invalid.",
                Extensions = { ["code"] = "validation_failed", ["retryable"] = false, ["correlationId"] = ctx.HttpContext.CorrelationId() },
            }) { StatusCode = 422 });
        builder.Services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddPolicy(IdentityEndpoints.AuthRateLimit, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = builder.Configuration.GetValue("Security:AuthAttemptsPerMinute", 10), Window = TimeSpan.FromMinutes(1) }));
            o.OnRejected = (ctx, _) => new ValueTask(ProblemDetailsConfiguration.Write(ctx.HttpContext, 429, "rate_limited", "Too many attempts; wait a minute."));
        });
        builder.Services.AddHsts(o => o.MaxAge = TimeSpan.FromDays(180));

        var app = builder.Build();
        app.UseCorrelationId();
        app.UseSdmExceptionHandling();
        app.UseLocalhostTunnelScheme(builder.Configuration.GetValue<bool>(LocalhostTunnel.SettingKey));
        app.UseStatusCodePages(async ctx =>
        {
            if (ctx.HttpContext.Request.Path.StartsWithSegments("/api") && !ctx.HttpContext.Response.HasStarted && ctx.HttpContext.Response.ContentLength is null)
            {
                var status = ctx.HttpContext.Response.StatusCode;
                await ProblemDetailsConfiguration.Write(ctx.HttpContext, status, ProblemDetailsConfiguration.CodeFor(status), "See status code.");
            }
        });
        if (!app.Environment.IsDevelopment())
        {
            app.UseHsts();
        }

        app.Use(async (context, next) =>
        {
            var h = context.Response.Headers;
            h.ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
            h.XContentTypeOptions = "nosniff";
            h.XFrameOptions = "DENY";
            h["Referrer-Policy"] = "no-referrer";
            h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            if (context.Request.Path.StartsWithSegments("/api"))
            {
                h.CacheControl = "no-store";
            }

            await next();
        });

        var webRoot = Path.Combine(app.Environment.ContentRootPath, "wwwroot");
        if (Directory.Exists(webRoot))
        {
            app.UseDefaultFiles();
            app.UseStaticFiles();
        }

        app.UseRouting();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseCsrfProtection();
        app.UseAuthorization();
        app.MapSdmIdentityEndpoints();
        app.MapControllers();
        app.Map("/api/{**rest}", (HttpContext ctx) => ProblemDetailsConfiguration.Write(ctx, 404, "not_found", "Unknown API route.")).AllowAnonymous();
        if (File.Exists(Path.Combine(webRoot, "index.html")))
        {
            app.MapFallbackToFile("index.html", new StaticFileOptions { FileProvider = new PhysicalFileProvider(webRoot) }).AllowAnonymous();
        }

        return app;
    }

    private static async Task<int> RunCommandAsync(WebApplicationBuilder builder, string[] args)
    {
        if (args[0] == "migrate")
        {
            var migrations = builder.Configuration.GetConnectionString("SdmMigrations")
                ?? throw new InvalidOperationException("ConnectionStrings:SdmMigrations (schema owner role) is required for migrate.");
            await DependencyInjection.MigrateAsync(migrations, CancellationToken.None);
            Console.WriteLine("Migrations applied.");
            return 0;
        }

        builder.Services.AddSdmInfrastructure(builder.Configuration);
        builder.Services.AddSdmIdentity();
        await using var provider = builder.Services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var setup = scope.ServiceProvider.GetRequiredService<SdmSetup>();
        await setup.EnsureRolesAsync(CancellationToken.None);

        if (args[0] == "seed-synthetic")
        {
            var installation = await setup.EnsureSyntheticInstallationAsync(CancellationToken.None);
            Console.WriteLine($"Synthetic installation ready: {installation.Id}");
            return 0;
        }

        if (args[0] == "register-installation")
        {
            return await RegisterInstallationAsync(setup, scope.ServiceProvider, args);
        }

        if (args[0] == "grant-membership")
        {
            if (args.Length < 4 || !Enum.TryParse<ProjectRole>(args[3], out var role) || !Enum.IsDefined(role))
            {
                Console.Error.WriteLine("Usage: grant-membership EMAIL PROJECT_CODE Auditor|Observer");
                return 2;
            }

            Console.WriteLine(await setup.GrantMembershipByEmailAsync(args[1], args[2], role, CancellationToken.None));
            return 0;
        }

        if (args.Length < 3 || !Roles.All.Contains(args[2]) || args[2] == Roles.SyncService)
        {
            Console.Error.WriteLine("Usage: provision-user EMAIL Owner|Member   (password from SDM_PROVISION_PASSWORD)");
            return 2;
        }

        var user = await setup.ProvisionUserAsync(args[1], Environment.GetEnvironmentVariable("SDM_PROVISION_PASSWORD") ?? string.Empty, args[2], CancellationToken.None);
        Console.WriteLine($"Provisioned {args[2]} {user.Id}. Sign in and enrol MFA before owner operations.");
        _ = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        return 0;
    }
    /// <summary>P05-F01: register-installation INSTALLATION_ID ACCOUNT_ID ACCOUNT_LOGIN [User|Organization].</summary>
    private static async Task<int> RegisterInstallationAsync(SdmSetup setup, IServiceProvider services, string[] args)
    {
        const string usage = "Usage: register-installation INSTALLATION_ID ACCOUNT_ID ACCOUNT_LOGIN [User|Organization]";
        var type = GitHubAccountType.User;
        if (args.Length is < 4 or > 5 || !long.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var installationId)
            || !long.TryParse(args[2], NumberStyles.None, CultureInfo.InvariantCulture, out var accountId)
            || (args.Length == 5 && !Enum.TryParse(args[4], ignoreCase: false, out type)) || !Enum.IsDefined(type))
        {
            Console.Error.WriteLine(usage);
            return 2;
        }

        var options = services.GetRequiredService<Shiva.DevOps.Infrastructure.GitHubRead.GitHubReadOptions>();
        var owner = new ObservedAccount(accountId, GitHubAccount.ValidateLogin(args[3]), type);
        Console.WriteLine(await setup.RegisterGitHubInstallationAsync(options, installationId, owner, CancellationToken.None));
        return 0;
    }
}
