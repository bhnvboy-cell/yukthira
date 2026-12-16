using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Api.Middleware;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class StepUpEnforcementTests
{
    private static ActionExecutingContext CreateContext(Guid tenantId, Guid userId, string? challengeId, string? nonce)
    {
        var http = new DefaultHttpContext();
        if (challengeId is not null) http.Request.Headers[StepUpEnforcementFilter.ChallengeIdHeader] = challengeId;
        if (nonce is not null) http.Request.Headers[StepUpEnforcementFilter.NonceHeader] = nonce;
        http.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("tenant_id", tenantId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Name, "treasury-admin")
        }, "TestAuth"));

        var actionContext = new ActionContext(http, new RouteData(), new ActionDescriptor());
        return new ActionExecutingContext(actionContext, new List<IFilterMetadata>(), new Dictionary<string, object?>(), new object());
    }

    [Fact]
    public async Task StepUpFilter_AllowsSingleUseValidGrant_AndBlocksReplayWrongActionAndMissingHeaders()
    {
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        await using var db = new YuktiraDbContext(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"stepup_{Guid.NewGuid():N}")
            .Options);
        var service = new EnterpriseIdentityService(db);
        var actor = new Actor(tenantId, userId, "treasury-admin", ["ADMIN"]);

        // 1. Missing headers -> 403
        var filter = new StepUpEnforcementFilter("treasury.payment.approve", service);
        var missingCtx = CreateContext(tenantId, userId, null, null);
        var executed = false;
        await filter.OnActionExecutionAsync(missingCtx, () =>
        {
            executed = true;
            return Task.FromResult(new ActionExecutedContext(missingCtx, new List<IFilterMetadata>(), new object()));
        });
        Assert.False(executed);
        Assert.Equal(StatusCodes.Status403Forbidden, ((ObjectResult)missingCtx.Result!).StatusCode);

        // 2. Issue challenge for treasury.payment.approve -> wrong action filter rejects
        var challenge = await service.IssueAsync(actor, "treasury.payment.approve", "yuktira-api", TimeSpan.FromMinutes(5));
        var wrongActionFilter = new StepUpEnforcementFilter("payroll.release", service);
        var wrongCtx = CreateContext(tenantId, userId, challenge.ChallengeId, challenge.Nonce);
        await wrongActionFilter.OnActionExecutionAsync(wrongCtx, () =>
        {
            executed = true;
            return Task.FromResult(new ActionExecutedContext(wrongCtx, new List<IFilterMetadata>(), new object()));
        });
        Assert.False(executed);
        Assert.Equal(StatusCodes.Status403Forbidden, ((ObjectResult)wrongCtx.Result!).StatusCode);

        // 3. Valid single-use consumption succeeds
        var validCtx = CreateContext(tenantId, userId, challenge.ChallengeId, challenge.Nonce);
        await filter.OnActionExecutionAsync(validCtx, () =>
        {
            executed = true;
            return Task.FromResult(new ActionExecutedContext(validCtx, new List<IFilterMetadata>(), new object()));
        });
        Assert.True(executed);
        Assert.Null(validCtx.Result);

        // 4. Replay of same challenge/nonce -> 403
        executed = false;
        var replayCtx = CreateContext(tenantId, userId, challenge.ChallengeId, challenge.Nonce);
        await filter.OnActionExecutionAsync(replayCtx, () =>
        {
            executed = true;
            return Task.FromResult(new ActionExecutedContext(replayCtx, new List<IFilterMetadata>(), new object()));
        });
        Assert.False(executed);
        Assert.Equal(StatusCodes.Status403Forbidden, ((ObjectResult)replayCtx.Result!).StatusCode);
    }
}
