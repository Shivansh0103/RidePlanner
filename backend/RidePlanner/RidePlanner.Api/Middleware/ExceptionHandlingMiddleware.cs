using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using RidePlanner.Application.Exceptions;
using RidePlanner.Domain.Exceptions;

namespace RidePlanner.Api.Middleware;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception exception)
        {
            if (exception is NotFoundException)
            {
                _logger.LogWarning(exception, "Resource not found: {Message}", exception.Message);
            }
            else if (exception is ConflictException)
            {
                _logger.LogWarning(exception, "Resource conflict: {Message}", exception.Message);
            }
            else if (exception is UnauthorizedException)
            {
                _logger.LogWarning(exception, "Unauthorized access: {Message}", exception.Message);
            }
            else if (exception is ValidationException validationException)
            {
                _logger.LogWarning(exception, "Validation failures: {Count}", validationException.Errors.Count);
            }
            else if (exception is CopilotInvalidOutputException copilotInvalidEx)
            {
                _logger.LogWarning(copilotInvalidEx, "Copilot draft validation failure: {Count}", copilotInvalidEx.Errors.Count);
            }
            else if (exception is CopilotRateLimitException)
            {
                _logger.LogWarning(exception, "Copilot rate limit exceeded: {Message}", exception.Message);
            }
            else if (exception is CopilotUnavailableException)
            {
                _logger.LogWarning(exception, "Copilot service unavailable: {Message}", exception.Message);
            }
            else if (exception is CopilotTimeoutException)
            {
                _logger.LogWarning(exception, "Copilot request timed out: {Message}", exception.Message);
            }
            else if (exception is DomainException)
            {
                _logger.LogWarning(exception, "Domain validation exception: {Message}", exception.Message);
            }
            else
            {
                _logger.LogError(exception, "An unhandled exception occurred: {Message}", exception.Message);
            }

            var statusCode = exception switch
            {
                NotFoundException => StatusCodes.Status404NotFound,
                ConflictException => StatusCodes.Status409Conflict,
                UnauthorizedException => StatusCodes.Status401Unauthorized,
                ValidationException => StatusCodes.Status400BadRequest,
                CopilotInvalidOutputException => StatusCodes.Status422UnprocessableEntity,
                CopilotRateLimitException => StatusCodes.Status429TooManyRequests,
                CopilotUnavailableException => StatusCodes.Status503ServiceUnavailable,
                CopilotTimeoutException => StatusCodes.Status504GatewayTimeout,
                DomainException => StatusCodes.Status400BadRequest,
                _ => StatusCodes.Status500InternalServerError
            };

            var title = exception switch
            {
                NotFoundException => "Not Found",
                ConflictException => "Conflict",
                UnauthorizedException => "Unauthorized",
                ValidationException => "One or more validation errors occurred.",
                CopilotInvalidOutputException => "Unable to Process Expedition Draft",
                CopilotRateLimitException => "Too Many Requests",
                CopilotUnavailableException => "AI Copilot Temporarily Unavailable",
                CopilotTimeoutException => "AI Generation Timed Out",
                DomainException => "Bad Request",
                _ => "Internal Server Error"
            };

            var detail = exception switch
            {
                NotFoundException => exception.Message,
                ConflictException => exception.Message,
                UnauthorizedException => exception.Message,
                ValidationException => exception.Message,
                CopilotInvalidOutputException => exception.Message,
                CopilotRateLimitException => exception.Message,
                CopilotUnavailableException => exception.Message,
                CopilotTimeoutException => exception.Message,
                DomainException => exception.Message,
                _ => "An unexpected error occurred."
            };

            var type = statusCode switch
            {
                StatusCodes.Status404NotFound => "https://tools.ietf.org/html/rfc7231#section-6.5.4",
                StatusCodes.Status409Conflict => "https://tools.ietf.org/html/rfc7231#section-6.5.8",
                StatusCodes.Status401Unauthorized => "https://tools.ietf.org/html/rfc7235#section-3.1",
                StatusCodes.Status400BadRequest => "https://tools.ietf.org/html/rfc7231#section-6.5.1",
                StatusCodes.Status422UnprocessableEntity => "https://tools.ietf.org/html/rfc4918#section-11.2",
                StatusCodes.Status429TooManyRequests => "https://tools.ietf.org/html/rfc6585#section-4",
                StatusCodes.Status503ServiceUnavailable => "https://tools.ietf.org/html/rfc7231#section-6.6.4",
                StatusCodes.Status504GatewayTimeout => "https://tools.ietf.org/html/rfc7231#section-6.6.5",
                _ => "https://tools.ietf.org/html/rfc7231#section-6.6.1"
            };

            ProblemDetails problemDetails;

            if (exception is ValidationException valEx)
            {
                var valProblemDetails = new HttpValidationProblemDetails(valEx.Errors)
                {
                    Status = statusCode,
                    Title = title,
                    Detail = detail,
                    Type = type,
                    Instance = context.Request.Path
                };
                problemDetails = valProblemDetails;
            }
            else if (exception is CopilotInvalidOutputException copilotEx && copilotEx.Errors.Count > 0)
            {
                var copilotProblemDetails = new HttpValidationProblemDetails(copilotEx.Errors)
                {
                    Status = statusCode,
                    Title = title,
                    Detail = detail,
                    Type = type,
                    Instance = context.Request.Path
                };
                problemDetails = copilotProblemDetails;
            }
            else
            {
                problemDetails = new ProblemDetails
                {
                    Status = statusCode,
                    Title = title,
                    Detail = detail,
                    Type = type,
                    Instance = context.Request.Path
                };
            }

            if (exception is CopilotRateLimitException rateLimitEx && rateLimitEx.RetryAfterSeconds.HasValue)
            {
                context.Response.Headers.RetryAfter = Math.Max(1, rateLimitEx.RetryAfterSeconds.Value).ToString();
            }

            var correlationId = context.GetCorrelationId();
            if (!string.IsNullOrEmpty(correlationId))
            {
                problemDetails.Extensions["correlationId"] = correlationId;
            }

            context.Response.StatusCode = statusCode;

            await context.Response.WriteAsJsonAsync(problemDetails, problemDetails.GetType(), options: null, contentType: "application/problem+json");
        }
    }
}