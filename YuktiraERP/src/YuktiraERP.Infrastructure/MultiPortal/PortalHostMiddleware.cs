using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using YuktiraERP.Core.MultiPortal;

namespace YuktiraERP.Infrastructure.MultiPortal;

/// <summary>
/// SAP IAS-style host-level portal fencing middleware:
/// - talent.* allows only PA* / SF* HCM & Talent T-codes and /api/talent/* routes.
/// - access.* allows only SU* / GRC* Identity & GRC T-codes and /api/grc/* routes.
/// - erp.* exposes the full ERP suite.
/// Cross-portal requests receive 403 Forbidden with a direct redirect link to the target subdomain.
/// </summary>
public class PortalHostMiddleware
{
    private readonly RequestDelegate _next;
    private readonly PortalOptions _options;

    public PortalHostMiddleware(RequestDelegate next, IOptions<PortalOptions> options)
    {
        _next = next;
        _options = options.Value;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var hostHeader = context.Request.Headers["X-Forwarded-Host"].FirstOrDefault()
            ?? context.Request.Host.Value;
        var currentPortal = PortalPolicy.ResolvePortal(hostHeader);
        context.Items["CurrentPortal"] = currentPortal;

        if (!_options.EnforceHostFencing || currentPortal == PortalKind.Erp)
        {
            await _next(context);
            return;
        }

        var tcode = ResolveRequestedTCode(context);
        if (!string.IsNullOrWhiteSpace(tcode) && !PortalPolicy.IsTCodeAllowedOnPortal(currentPortal, tcode))
        {
            var targetPortal = PortalPolicy.GetTargetPortalForTCode(tcode);
            var targetUrl = $"{_options.GetBaseUrl(targetPortal)}{context.Request.Path}{context.Request.QueryString}";
            await WriteForbiddenAsync(context, currentPortal, targetPortal, tcode, targetUrl);
            return;
        }

        // Also fence route prefixes /api/grc/* vs /api/talent/*
        var path = context.Request.Path.Value ?? "";
        if (currentPortal == PortalKind.Talent &&
            (path.StartsWith("/api/grc", StringComparison.OrdinalIgnoreCase) ||
             path.StartsWith("/Access", StringComparison.OrdinalIgnoreCase)))
        {
            var targetUrl = $"{_options.GetBaseUrl(PortalKind.Access)}{context.Request.Path}{context.Request.QueryString}";
            await WriteForbiddenAsync(context, currentPortal, PortalKind.Access, "GRC", targetUrl);
            return;
        }

        if (currentPortal == PortalKind.Access &&
            (path.StartsWith("/api/talent", StringComparison.OrdinalIgnoreCase) ||
             path.StartsWith("/Talent", StringComparison.OrdinalIgnoreCase)))
        {
            var targetUrl = $"{_options.GetBaseUrl(PortalKind.Talent)}{context.Request.Path}{context.Request.QueryString}";
            await WriteForbiddenAsync(context, currentPortal, PortalKind.Talent, "SF", targetUrl);
            return;
        }

        await _next(context);
    }

    private static string? ResolveRequestedTCode(HttpContext context)
    {
        var endpoint = context.GetEndpoint();
        var attr = endpoint?.Metadata.GetMetadata<RequiresTCodeAttribute>();
        if (attr != null) return attr.TCode;

        if (context.Request.Query.TryGetValue("tcode", out var qVal) && !string.IsNullOrWhiteSpace(qVal))
            return qVal.ToString().Trim().ToUpperInvariant();

        if (context.Request.Headers.TryGetValue("X-Yuktira-TCode", out var hVal) && !string.IsNullOrWhiteSpace(hVal))
            return hVal.ToString().Trim().ToUpperInvariant();

        var path = context.Request.Path.Value ?? "";
        const string enginePrefix = "/Transactions/Engine/";
        var idx = path.IndexOf(enginePrefix, StringComparison.OrdinalIgnoreCase);
        if (idx >= 0)
        {
            var rest = path[(idx + enginePrefix.Length)..].Split('/')[0];
            if (!string.IsNullOrWhiteSpace(rest)) return rest.ToUpperInvariant();
        }

        const string tcodeApiPrefix = "/api/v1/tcode/";
        var apiIdx = path.IndexOf(tcodeApiPrefix, StringComparison.OrdinalIgnoreCase);
        if (apiIdx >= 0)
        {
            var rest = path[(apiIdx + tcodeApiPrefix.Length)..].Split('/')[0];
            if (!string.IsNullOrWhiteSpace(rest)) return rest.ToUpperInvariant();
        }

        return null;
    }

    private static async Task WriteForbiddenAsync(
        HttpContext context,
        PortalKind currentPortal,
        PortalKind targetPortal,
        string tcode,
        string targetUrl)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.Headers["X-Yuktira-Target-Portal"] = targetUrl;
        context.Response.ContentType = "application/json";
        var payload = new
        {
            error = "CrossPortalTCodeForbidden",
            message = $"T-Code '{tcode}' is not permitted on the {currentPortal} portal. Open it on the {targetPortal} portal.",
            tcode,
            currentPortal = currentPortal.ToString(),
            targetPortal = targetPortal.ToString(),
            targetUrl
        };
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
}
