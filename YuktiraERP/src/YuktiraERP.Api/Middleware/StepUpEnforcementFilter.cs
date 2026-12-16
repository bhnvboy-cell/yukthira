using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Api.Middleware;

/// <summary>
/// Declarative marker requiring a valid, single-use, action-bound step-up grant
/// (<c>X-StepUp-Challenge-Id</c> and <c>X-StepUp-Nonce</c> headers) before executing a sensitive action.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false)]
public sealed class RequireStepUpAttribute : Attribute, IFilterFactory
{
    public string ActionName { get; }
    public bool IsReusable => false;

    public RequireStepUpAttribute(string actionName)
    {
        if (string.IsNullOrWhiteSpace(actionName))
            throw new ArgumentException("Step-up action name is required.", nameof(actionName));
        ActionName = actionName;
    }

    public IFilterMetadata CreateInstance(IServiceProvider serviceProvider)
    {
        var stepUp = serviceProvider.GetService(typeof(IStepUpChallengeService)) as IStepUpChallengeService;
        return new StepUpEnforcementFilter(ActionName, stepUp);
    }
}

public sealed class StepUpEnforcementFilter : IAsyncActionFilter
{
    public const string ChallengeIdHeader = "X-StepUp-Challenge-Id";
    public const string NonceHeader = "X-StepUp-Nonce";

    private readonly string _actionName;
    private readonly IStepUpChallengeService? _stepUp;

    public StepUpEnforcementFilter(string actionName, IStepUpChallengeService? stepUp)
    {
        _actionName = actionName;
        _stepUp = stepUp;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (_stepUp is null)
        {
            context.Result = new ObjectResult(new { error = "Step-up verification service unavailable." })
            {
                StatusCode = StatusCodes.Status503ServiceUnavailable
            };
            return;
        }

        var headers = context.HttpContext.Request.Headers;
        var challengeId = headers[ChallengeIdHeader].FirstOrDefault();
        var nonce = headers[NonceHeader].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(challengeId) || string.IsNullOrWhiteSpace(nonce))
        {
            context.Result = new ObjectResult(new
            {
                error = "Step-up authentication required for this action.",
                action = _actionName,
                requiredHeaders = new[] { ChallengeIdHeader, NonceHeader }
            })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
            return;
        }

        var user = context.HttpContext.User;
        var tenantClaim = user.FindFirst("tenant_id")?.Value ?? user.FindFirst("TenantId")?.Value;
        var userClaim = user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? user.FindFirst("sub")?.Value;
        if (!Guid.TryParse(tenantClaim, out var tenantId) || !Guid.TryParse(userClaim, out var userId))
        {
            context.Result = new UnauthorizedObjectResult(new { error = "Authenticated tenant and user claims are required for step-up." });
            return;
        }

        var roles = user.FindAll(ClaimTypes.Role).Select(c => c.Value).ToArray();
        var actor = new Actor(tenantId, userId, user.Identity?.Name ?? "", roles);

        var consumed = await _stepUp.ConsumeAsync(actor, _actionName, challengeId, nonce, context.HttpContext.RequestAborted);
        if (!consumed)
        {
            context.Result = new ObjectResult(new
            {
                error = "Step-up challenge is invalid, expired, mismatched, or already consumed.",
                action = _actionName
            })
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
            return;
        }

        await next();
    }
}
