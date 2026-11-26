using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Api;

/// <summary>RFC 9457 Problem Details with stable codes, correlation IDs and no internal details.</summary>
public static partial class ProblemDetailsConfiguration
{
    public const string CorrelationHeader = "X-Correlation-Id";
    private const string CorrelationItem = "sdm.correlation";

    public static string CorrelationId(this HttpContext context) =>
        context.Items[CorrelationItem] as string ?? context.TraceIdentifier;

    public static IServiceCollection AddSdmProblemDetails(this IServiceCollection services) =>
        services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
        {
            ctx.ProblemDetails.Extensions["correlationId"] = ctx.HttpContext.CorrelationId();
            ctx.ProblemDetails.Extensions.TryAdd("code", CodeFor(ctx.ProblemDetails.Status ?? 500));
            ctx.ProblemDetails.Extensions.TryAdd("retryable", (ctx.ProblemDetails.Status ?? 500) is 429 or 503);
            ctx.ProblemDetails.Type ??= $"https://shiva-devops-manager.local/problems/{ctx.ProblemDetails.Extensions["code"]}";
        });

    /// <summary>Accepts a caller-supplied correlation ID only when it is short and safe; otherwise generates one.</summary>
    public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        var incoming = context.Request.Headers[CorrelationHeader].ToString();
        var id = SafeCorrelation().IsMatch(incoming) ? incoming : Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
        context.Items[CorrelationItem] = id;
        context.Response.Headers[CorrelationHeader] = id;
        await next();
    });

    public static IApplicationBuilder UseSdmExceptionHandling(this IApplicationBuilder app) => app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
    {
        var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        var (status, code, detail) = error switch
        {
            DomainValidationException v => (StatusCodes.Status422UnprocessableEntity, "validation_failed", $"{v.Field}: {v.Message}"),
            StaleVersionException => (StatusCodes.Status412PreconditionFailed, "stale_version", "The resource was changed; reload and retry."),
            BadHttpRequestException => (StatusCodes.Status400BadRequest, "bad_request", "The request could not be read."),
            OperationCanceledException => (StatusCodes.Status503ServiceUnavailable, "unavailable", "The request was cancelled."),
            Npgsql.NpgsqlException => (StatusCodes.Status503ServiceUnavailable, "database_unavailable", "The database is unavailable."),
            _ => (StatusCodes.Status500InternalServerError, "internal_error", "An unexpected error occurred."),
        };
        await Write(context, status, code, detail);
    }));

    public static Task Write(HttpContext context, int status, string code, string detail)
    {
        context.Response.StatusCode = status;
        return context.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = TitleFor(status),
                Detail = detail,
                Extensions = { ["code"] = code, ["retryable"] = status is 429 or 503 },
            },
        }).AsTask();
    }

    /// <summary>Maps application results to HTTP responses.</summary>
    public static IActionResult ToActionResult<T>(this ControllerBase controller, Result<T> result, Func<T, IActionResult>? success = null)
    {
        if (result.Status is ResultStatus.Ok or ResultStatus.Created or ResultStatus.Accepted)
        {
            return success?.Invoke(result.Value!) ?? controller.Ok(result.Value);
        }

        var status = result.Status switch
        {
            ResultStatus.NotFound => 404,
            ResultStatus.Forbidden => 403,
            ResultStatus.Conflict => 409,
            ResultStatus.PreconditionFailed => 412,
            ResultStatus.Invalid => 422,
            _ => 400,
        };
        return controller.Problem(new ProblemDetails
        {
            Status = status,
            Title = TitleFor(status),
            Detail = result.Detail,
            Extensions = { ["code"] = result.Code ?? CodeFor(status), ["retryable"] = false },
        });
    }

    /// <summary>
    /// Maps governance results (which carry an exact HTTP status) to responses: ETag/Location on success, RFC 9457
    /// problem details with the stable governance code on failure. Bodies use the governance JSON contract.
    /// </summary>
    public static IActionResult ToGovernanceResult<T>(this ControllerBase controller, GovResult<T> result)
    {
        if (result.IsSuccess)
        {
            if (result.ETag is { } etag)
            {
                controller.Response.Headers.ETag = etag;
            }

            if (result.Location is { } location)
            {
                controller.Response.Headers.Location = location;
            }

            return new JsonResult(result.Value, GovernanceJson.Options) { StatusCode = result.Status };
        }

        if (result.Status == 429)
        {
            controller.Response.Headers.RetryAfter = "60";
        }

        return GovernanceProblem(controller, result.Status, result.Code ?? CodeFor(result.Status), result.Detail ?? TitleFor(result.Status));
    }

    public static IActionResult GovernanceProblem(this ControllerBase controller, int status, string code, string detail) =>
        controller.Problem(new ProblemDetails
        {
            Status = status,
            Title = TitleFor(status),
            Detail = detail,
            Type = $"https://shiva-devops-manager.local/problems/{code}",
            Extensions = { ["code"] = code, ["retryable"] = status is 429 or 503, ["correlationId"] = controller.HttpContext.CorrelationId() },
        });

    private static IActionResult Problem(this ControllerBase controller, ProblemDetails problem) =>
        new ObjectResult(problem) { StatusCode = problem.Status, ContentTypes = { "application/problem+json" } };

    public static string CodeFor(int status) => status switch
    {
        400 => "bad_request",
        401 => "unauthenticated",
        403 => "forbidden",
        404 => "not_found",
        405 => "method_not_allowed",
        409 => "conflict",
        412 => "stale_version",
        413 => "payload_too_large",
        415 => "unsupported_media_type",
        422 => "validation_failed",
        428 => "precondition_required",
        429 => "rate_limited",
        503 => "unavailable",
        _ => "error",
    };

    private static string TitleFor(int status) => status switch
    {
        400 => "Bad request",
        401 => "Authentication required",
        403 => "Forbidden",
        404 => "Not found",
        409 => "Conflict",
        412 => "Precondition failed",
        413 => "Payload too large",
        415 => "Unsupported media type",
        422 => "Validation failed",
        428 => "Precondition required",
        429 => "Too many requests",
        503 => "Service unavailable",
        _ => "Error",
    };

    [GeneratedRegex("^[A-Za-z0-9-]{8,64}$")]
    private static partial Regex SafeCorrelation();
}
