using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using PhysioClinic.Resources;
using PhysioFlow.Domain.Exceptions;

namespace PhysioClinic.Middlewares;

public sealed class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, IStringLocalizer<SharedResource> localizer)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            var correlationId = context.Items["X-Correlation-ID"]?.ToString() ?? context.TraceIdentifier;

            var (statusCode, titleKey, detail) = ex switch
            {
                ConcurrencyConflictException cce => (StatusCodes.Status409Conflict, "Error_ConcurrencyConflict", cce.Message),
                NotFoundException nfe => (StatusCodes.Status404NotFound, "Error_NotFound", nfe.Message),
                ForbiddenAccessException fae => (StatusCodes.Status403Forbidden, "Error_Forbidden", fae.Message),
                DomainException de => (StatusCodes.Status400BadRequest, "Error_DomainValidation", de.Message),
                OperationCanceledException => (StatusCodes.Status499ClientClosedRequest, "Error_RequestCancelled", localizer["Error_RequestCancelled"].Value),
                _ => (StatusCodes.Status500InternalServerError, "Error_Unexpected", localizer["Error_Unexpected"].Value)
            };

            if (statusCode >= 500)
            {
                _logger.LogError(ex, "Unhandled exception (CorrelationId: {CorrelationId})", correlationId);
            }
            else
            {
                _logger.LogWarning(ex, "Handled domain exception {StatusCode} (CorrelationId: {CorrelationId})", statusCode, correlationId);
            }

            if (IsApiOrAjaxRequest(context.Request))
            {
                context.Response.StatusCode = statusCode;
                context.Response.ContentType = "application/problem+json";

                var problem = new ProblemDetails
                {
                    Status = statusCode,
                    Title = localizer[titleKey].Value,
                    Detail = detail,
                    Instance = context.Request.Path,
                    Type = $"https://httpstatuses.com/{statusCode}"
                };
                problem.Extensions["correlationId"] = correlationId;

                await context.Response.WriteAsJsonAsync(problem, context.RequestAborted);
                return;
            }

            if (statusCode == StatusCodes.Status403Forbidden)
            {
                context.Response.Redirect("/Account/AccessDenied");
                return;
            }

            context.Response.StatusCode = statusCode;
            context.Response.Redirect($"/Home/Error?correlationId={Uri.EscapeDataString(correlationId)}");
        }
    }

    private static bool IsApiOrAjaxRequest(HttpRequest request)
    {
        if (request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(request.Headers["X-Requested-With"], "XMLHttpRequest", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var accept = request.Headers.Accept.ToString();
        return accept.Contains("application/json", StringComparison.OrdinalIgnoreCase)
            && !accept.Contains("text/html", StringComparison.OrdinalIgnoreCase);
    }
}
