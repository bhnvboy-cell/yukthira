using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using YuktiraERP.Api.Controllers.Modules;
using YuktiraERP.Api.Filters;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Security;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class RequireAuthorityFilterTests
{
    private sealed class FixedTenantContext(Guid tenantId) : ITenantContext
    {
        public Guid TenantId { get; } = tenantId;
        public string TenantCode => "T1";
        public string TenantName => "Tenant 1";
        public bool IsResolved => true;
    }

    private static YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static (HttpContext Http, Guid TenantId, UserPositionService Positions) BuildContext(
        YuktiraDbContext db, string username, string role)
    {
        var tenantId = Guid.NewGuid();
        var positions = new UserPositionService(db);
        var services = new ServiceCollection()
            .AddSingleton<ITenantContext>(new FixedTenantContext(tenantId))
            .AddSingleton<IUserPositionService>(positions)
            .BuildServiceProvider();

        var identity = new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Name, username),
            new Claim(ClaimTypes.Role, role)
        }, "TestAuth");

        var http = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(identity)
        };
        return (http, tenantId, positions);
    }

    private static ActionExecutingContext MakeActionContext(HttpContext http) =>
        new(
            new ActionContext(http, new RouteData(), new ActionDescriptor()),
            new List<IFilterMetadata>(),
            new Dictionary<string, object?>(),
            controller: new object());

    [Fact]
    public async Task Filter_DeniesWith403_WhenPositionLacksActivity()
    {
        using var db = CreateDb();
        var (http, tenantId, positions) = BuildContext(db, "buyer1", SecurityRoleRank.PowerUser);
        await positions.AssignAsync(tenantId, "buyer1", "BUYER", "admin");

        var filter = new RequireAuthorityAttribute("FI", Authority.Post);
        var ctx = MakeActionContext(http);
        var nextCalled = false;

        await filter.OnActionExecutionAsync(ctx, () =>
        {
            nextCalled = true;
            return Task.FromResult<ActionExecutedContext>(null!);
        });

        Assert.False(nextCalled);
        var obj = Assert.IsType<ObjectResult>(ctx.Result);
        Assert.Equal(403, obj.StatusCode);
    }

    [Fact]
    public async Task Filter_Allows_WhenPositionGrantsActivity()
    {
        using var db = CreateDb();
        var (http, tenantId, positions) = BuildContext(db, "ap1", SecurityRoleRank.PowerUser);
        await positions.AssignAsync(tenantId, "ap1", "AP_CLERK", "admin");

        var filter = new RequireAuthorityAttribute("FI", Authority.Post);
        var ctx = MakeActionContext(http);
        var nextCalled = false;

        await filter.OnActionExecutionAsync(ctx, () =>
        {
            nextCalled = true;
            return Task.FromResult<ActionExecutedContext>(null!);
        });

        Assert.True(nextCalled);
        Assert.Null(ctx.Result);
    }

    [Fact]
    public async Task Filter_AlwaysAllowsAdmin_EvenIfPositionIsRestricted()
    {
        using var db = CreateDb();
        var (http, tenantId, positions) = BuildContext(db, "admin1", SecurityRoleRank.Admin);
        await positions.AssignAsync(tenantId, "admin1", "AUDITOR", "admin");

        var filter = new RequireAuthorityAttribute("FI", Authority.Configure);
        var ctx = MakeActionContext(http);
        var nextCalled = false;

        await filter.OnActionExecutionAsync(ctx, () =>
        {
            nextCalled = true;
            return Task.FromResult<ActionExecutedContext>(null!);
        });

        Assert.True(nextCalled);
    }

    [Fact]
    public async Task Filter_AllowsLegacyUser_WithNoAssignedPosition()
    {
        using var db = CreateDb();
        var (http, _, _) = BuildContext(db, "legacy_pu", SecurityRoleRank.PowerUser);

        var filter = new RequireAuthorityAttribute("SD", Authority.Approve);
        var ctx = MakeActionContext(http);
        var nextCalled = false;

        await filter.OnActionExecutionAsync(ctx, () =>
        {
            nextCalled = true;
            return Task.FromResult<ActionExecutedContext>(null!);
        });

        Assert.True(nextCalled);
    }

    [Fact]
    public async Task CrudController_EnforcesModuleAuthority()
    {
        using var db = CreateDb();
        var (http, tenantId, positions) = BuildContext(db, "auditor1", SecurityRoleRank.PowerUser);
        await positions.AssignAsync(tenantId, "auditor1", "AUDITOR", "admin");

        var repo = new EfRepository<PurchaseOrderEntity, Guid>(db);
        var controller = new POController(repo, new FixedTenantContext(tenantId))
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };

        // AUDITOR has Display in MM -> GetAll allowed
        var getResult = await controller.GetAll();
        Assert.IsType<OkObjectResult>(getResult);

        // AUDITOR lacks Create in MM -> Create denied with 403
        var createResult = await controller.Create(new PurchaseOrderEntity { PoNumber = "PO-TEST-1" });
        var denied = Assert.IsType<ObjectResult>(createResult);
        Assert.Equal(403, denied.StatusCode);
    }
}
