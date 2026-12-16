using Microsoft.AspNetCore.Http;

namespace YuktiraERP.Infrastructure.Middleware;

/// <summary>
/// Adds X-API-Version and RFC 8594 Deprecation / Sunset headers for legacy unversioned /api/* routes.
/// </summary>
public class ApiVersioningMiddleware
{
    private readonly RequestDelegate _next;

    public ApiVersioningMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["X-API-Version"] = "3.2";
            var path = context.Request.Path.Value ?? "";
            if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) &&
                !path.StartsWith("/api/v1/", StringComparison.OrdinalIgnoreCase) &&
                !path.StartsWith("/api/graphql", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.Headers["Deprecation"] = "true";
                context.Response.Headers["Sunset"] = "Wed, 31 Dec 2027 23:59:59 GMT";
            }
            return Task.CompletedTask;
        });

        await _next(context);
    }
}
