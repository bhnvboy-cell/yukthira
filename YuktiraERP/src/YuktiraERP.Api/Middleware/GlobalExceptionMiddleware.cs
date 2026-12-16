using System.Collections.Generic;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using YuktiraERP.Core.Exceptions;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Api.Middleware;

public class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;
    private readonly IHostEnvironment _env;

    public GlobalExceptionMiddleware(RequestDelegate next, ILogger<GlobalExceptionMiddleware> logger, IHostEnvironment env)
    {
        _next = next;
        _logger = logger;
        _env = env;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            if (context.Response.HasStarted)
            {
                _logger.LogError(ex, "Unhandled exception occurred after response started");
                throw;
            }

            _logger.LogError(ex, "Unhandled exception: {Message}", ex.Message);

            var (status, title, errorCode) = MapException(ex);

            context.Response.Clear();
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/problem+json";

            var exposeDetail = _env.IsDevelopment() || status != StatusCodes.Status500InternalServerError;
            var problem = new
            {
                type = status switch
                {
                    StatusCodes.Status400BadRequest => "https://tools.ietf.org/html/rfc7231#section-6.5.1",
                    StatusCodes.Status401Unauthorized => "https://tools.ietf.org/html/rfc7235#section-3.1",
                    StatusCodes.Status403Forbidden => "https://tools.ietf.org/html/rfc7231#section-6.5.3",
                    StatusCodes.Status404NotFound => "https://tools.ietf.org/html/rfc7231#section-6.5.4",
                    StatusCodes.Status409Conflict => "https://tools.ietf.org/html/rfc7231#section-6.5.8",
                    StatusCodes.Status503ServiceUnavailable => "https://tools.ietf.org/html/rfc7231#section-6.6.4",
                    _ => "https://tools.ietf.org/html/rfc7231#section-6.6.1"
                },
                title,
                status,
                code = errorCode,
                detail = exposeDetail ? ex.Message : "An unexpected error occurred. Please try again later.",
                traceId = context.TraceIdentifier
            };

            await context.Response.WriteAsync(JsonSerializer.Serialize(problem));
        }
    }

    public static (int Status, string Title, string Code) MapException(Exception ex) => ex switch
    {
        DomainErrorException de => de.Kind switch
        {
            DomainErrorKind.NotFound => (StatusCodes.Status404NotFound, "Not Found", de.ErrorCode),
            DomainErrorKind.Conflict => (StatusCodes.Status409Conflict, "Conflict", de.ErrorCode),
            DomainErrorKind.Validation => (StatusCodes.Status400BadRequest, "Validation Error", de.ErrorCode),
            DomainErrorKind.Forbidden => (StatusCodes.Status403Forbidden, "Forbidden", de.ErrorCode),
            DomainErrorKind.Transient => (StatusCodes.Status503ServiceUnavailable, "Service Unavailable", de.ErrorCode),
            _ => (StatusCodes.Status500InternalServerError, "Internal Server Error", de.ErrorCode)
        },
        System.Collections.Generic.KeyNotFoundException => (StatusCodes.Status404NotFound, "Not Found", "NOT_FOUND"),
        DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Concurrency Conflict", "CONCURRENCY_CONFLICT"),
        ScimPreconditionFailedException => (StatusCodes.Status409Conflict, "Precondition Failed", "PRECONDITION_FAILED"),
        ArgumentException => (StatusCodes.Status400BadRequest, "Validation Error", "VALIDATION_ERROR"),
        InvalidDataException => (StatusCodes.Status400BadRequest, "Invalid Data", "INVALID_DATA"),
        UnauthorizedAccessException => (StatusCodes.Status401Unauthorized, "Unauthorized", "UNAUTHORIZED"),
        KmsUnavailableException => (StatusCodes.Status503ServiceUnavailable, "KMS Unavailable", "KMS_UNAVAILABLE"),
        TimeoutException => (StatusCodes.Status503ServiceUnavailable, "Service Unavailable", "TIMEOUT"),
        _ => (StatusCodes.Status500InternalServerError, "Internal Server Error", "INTERNAL_ERROR")
    };
}
