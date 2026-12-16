using System.Net.Http.Headers;
using System.Text.Json;

namespace YuktiraERP.Web.Middleware;

public class ApiReverseProxyMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string _apiBaseUrl;
    private readonly ILogger<ApiReverseProxyMiddleware> _logger;
    private static readonly HttpClient _httpClient = new() { Timeout = TimeSpan.FromSeconds(100) };

    private static readonly HashSet<string> HopByHopRequestHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Host", "Connection", "Keep-Alive", "Transfer-Encoding", "TE", "Trailer", "Upgrade", "Cookie",
        "Content-Type", "Content-Length"
    };

    private static readonly HashSet<string> HopByHopResponseHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Transfer-Encoding", "Connection", "Keep-Alive", "Content-Type"
    };

    public ApiReverseProxyMiddleware(
        RequestDelegate next,
        IConfiguration configuration,
        ILogger<ApiReverseProxyMiddleware> logger)
    {
        _next = next;
        _logger = logger;
        _apiBaseUrl = (configuration["ApiBaseUrl"]
            ?? configuration["Services:ApiBaseUrl"]
            ?? "http://localhost:5000").TrimEnd('/');
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments("/api"))
        {
            await _next(context);
            return;
        }

        using var targetRequest = new HttpRequestMessage
        {
            Method = new HttpMethod(context.Request.Method),
            RequestUri = new Uri($"{_apiBaseUrl}{context.Request.Path}{context.Request.QueryString}")
        };

        var hasBody = context.Request.ContentLength > 0
            || context.Request.Headers.ContainsKey("Transfer-Encoding")
            || (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method) && !HttpMethods.IsDelete(context.Request.Method) && context.Request.ContentType != null);

        if (hasBody)
        {
            var streamContent = new StreamContent(context.Request.Body);
            if (!string.IsNullOrEmpty(context.Request.ContentType) &&
                MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var mediaType))
            {
                streamContent.Headers.ContentType = mediaType;
            }
            targetRequest.Content = streamContent;
        }

        var accessToken = context.User?.FindFirst("AccessToken")?.Value;
        if (!string.IsNullOrWhiteSpace(accessToken))
            targetRequest.Headers.TryAddWithoutValidation("Authorization", $"Bearer {accessToken}");

        var tenantId = context.User?.FindFirst("TenantId")?.Value;
        if (!string.IsNullOrWhiteSpace(tenantId))
            targetRequest.Headers.TryAddWithoutValidation("X-Tenant-Id", tenantId);

        foreach (var header in context.Request.Headers)
        {
            if (HopByHopRequestHeaders.Contains(header.Key))
                continue;
            targetRequest.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
        }

        try
        {
            using var response = await _httpClient.SendAsync(
                targetRequest,
                HttpCompletionOption.ResponseHeadersRead,
                context.RequestAborted);

            context.Response.StatusCode = (int)response.StatusCode;

            foreach (var header in response.Headers)
            {
                if (!HopByHopResponseHeaders.Contains(header.Key))
                    context.Response.Headers[header.Key] = header.Value.ToArray();
            }

            foreach (var header in response.Content.Headers)
            {
                if (!HopByHopResponseHeaders.Contains(header.Key) && !header.Key.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                    context.Response.Headers[header.Key] = header.Value.ToArray();
            }

            if (response.Content.Headers.ContentType != null)
                context.Response.ContentType = response.Content.Headers.ContentType.ToString();

            await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Reverse proxy request to {Uri} failed", targetRequest.RequestUri);
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsync(JsonSerializer.Serialize(new { error = "Upstream API unreachable" }));
        }
    }
}
