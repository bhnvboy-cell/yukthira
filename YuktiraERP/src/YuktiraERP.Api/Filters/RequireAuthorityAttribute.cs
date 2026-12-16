using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Security;

namespace YuktiraERP.Api.Filters;

/// <summary>
/// Requires the caller to hold the activity in the module through an assigned position.
/// SUPER_USER and ADMIN always pass. Users with no position fall back to rank-based access.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public class RequireAuthorityAttribute : Attribute, IAsyncActionFilter
{
    private readonly string _module;
    private readonly Authority _activity;
    public RequireAuthorityAttribute(string module, Authority activity) { _module = module; _activity = activity; }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var user = context.HttpContext.User;
        if (user.IsInRole(SecurityRoleRank.SuperUser) || user.IsInRole(SecurityRoleRank.Admin)) { await next(); return; }

        var sp = context.HttpContext.RequestServices;
        var tenant = sp.GetRequiredService<ITenantContext>();
        var svc = sp.GetRequiredService<IUserPositionService>();
        var name = user.Identity?.Name ?? "";
        if (!await svc.HasAuthorityAsync(tenant.TenantId, name, _module, _activity))
        {
            // Check for an active time-boxed firefighter session (SAP GRC EAM) and audit the action if granted.
            var ff = sp.GetService<IFirefighterAccessService>();
            var session = ff != null ? await ff.GetActiveSessionAsync(tenant.TenantId, name) : null;
            if (session != null &&
                (PositionAuthorityCatalog.AuthorityOf(new[] { session.ElevatedPosition }, _module) & _activity) == _activity)
            {
                await ff!.LogActionAsync(tenant.TenantId, session.Id, _module, _activity.ToString(),
                    $"{context.HttpContext.Request.Method} {context.HttpContext.Request.Path}");
                await next();
                return;
            }

            context.Result = new ObjectResult(new { error = $"Your position does not grant {_activity} in {_module}." }) { StatusCode = 403 };
            return;
        }
        await next();
    }
}
