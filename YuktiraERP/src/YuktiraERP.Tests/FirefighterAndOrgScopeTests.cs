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
using YuktiraERP.Api.Filters;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Security;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class FirefighterAndOrgScopeTests
{
    private sealed class FixedTenant(Guid id) : ITenantContext
    {
        public Guid TenantId { get; } = id;
        public string TenantCode => "T1";
        public string TenantName => "Tenant 1";
        public bool IsResolved => true;
    }

    private static YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task Firefighter_EnforcesMakerChecker_Ticket_AndDuration()
    {
        using var db = CreateDb();
        var svc = new FirefighterAccessService(db);
        var tenant = Guid.NewGuid();

        // Self-grant rejected
        Assert.False((await svc.StartSessionAsync(tenant, "admin1", "INC-1", "Fix", "admin1")).Success);
        // Missing ticket rejected
        Assert.False((await svc.StartSessionAsync(tenant, "bob", "", "Fix", "admin1")).Success);
        // Invalid duration rejected
        Assert.False((await svc.StartSessionAsync(tenant, "bob", "INC-1", "Fix", "admin1", durationHours: 12)).Success);

        var ok = await svc.StartSessionAsync(tenant, "bob", "INC-42", "Month-end close fix", "admin1", "FINANCE_MANAGER", 2);
        Assert.True(ok.Success);
        Assert.NotNull(await svc.GetActiveSessionAsync(tenant, "bob"));
        // Expired after 3 hours
        Assert.Null(await svc.GetActiveSessionAsync(tenant, "bob", DateTime.UtcNow.AddHours(3)));

        Assert.True(await svc.EndSessionAsync(tenant, ok.Session!.Id, "admin1"));
        Assert.Null(await svc.GetActiveSessionAsync(tenant, "bob"));
    }

    [Fact]
    public async Task RequireAuthority_AllowsDuringFirefighterSession_AndLogsAction()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var positions = new UserPositionService(db);
        var firefighter = new FirefighterAccessService(db);

        await positions.AssignAsync(tenantId, "buyer1", "BUYER", "admin");
        var ff = await firefighter.StartSessionAsync(tenantId, "buyer1", "INC-99", "Urgent posting", "admin", "ADMIN", 2);
        Assert.True(ff.Success);

        var sp = new ServiceCollection()
            .AddSingleton<ITenantContext>(new FixedTenant(tenantId))
            .AddSingleton<IUserPositionService>(positions)
            .AddSingleton<IFirefighterAccessService>(firefighter)
            .BuildServiceProvider();

        var http = new DefaultHttpContext
        {
            RequestServices = sp,
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.Name, "buyer1"),
                new Claim(ClaimTypes.Role, SecurityRoleRank.PowerUser)
            }, "TestAuth"))
        };
        http.Request.Method = "POST";
        http.Request.Path = "/api/fi/journal";

        var ctx = new ActionExecutingContext(
            new ActionContext(http, new RouteData(), new ActionDescriptor()),
            new List<IFilterMetadata>(),
            new Dictionary<string, object?>(),
            controller: new object());

        var nextCalled = false;
        var filter = new RequireAuthorityAttribute("FI", Authority.Post);
        await filter.OnActionExecutionAsync(ctx, () =>
        {
            nextCalled = true;
            return Task.FromResult<ActionExecutedContext>(null!);
        });

        Assert.True(nextCalled);
        var active = await firefighter.GetActiveSessionAsync(tenantId, "buyer1");
        Assert.NotNull(active);
        Assert.Single(active!.Actions);
        Assert.Equal("FI", active.Actions[0].Module);
        Assert.Equal("Post", active.Actions[0].Activity);
        Assert.Equal("POST /api/fi/journal", active.Actions[0].Path);
    }

    [Fact]
    public async Task OrgScope_EnforcesPlant_CompanyCode_AndMaxAmount()
    {
        using var db = CreateDb();
        var svc = new UserPositionService(db);
        var tenant = Guid.NewGuid();

        var assigned = await svc.AssignAsync(
            tenant, "buyer1", "BUYER", "admin",
            allowedPlants: "1000,2000",
            allowedCompanyCodes: "C01",
            maxAmount: 25000m);
        Assert.True(assigned.Success);

        // Allowed plant, company, amount
        Assert.True(await svc.HasOrgAuthorityAsync(tenant, "buyer1", "MM", Authority.Create, plant: "1000", companyCode: "C01", amount: 15000m));
        // Wrong plant
        Assert.False(await svc.HasOrgAuthorityAsync(tenant, "buyer1", "MM", Authority.Create, plant: "3000", companyCode: "C01", amount: 15000m));
        // Wrong company code
        Assert.False(await svc.HasOrgAuthorityAsync(tenant, "buyer1", "MM", Authority.Create, plant: "1000", companyCode: "C02", amount: 15000m));
        // Exceeds max amount
        Assert.False(await svc.HasOrgAuthorityAsync(tenant, "buyer1", "MM", Authority.Create, plant: "1000", companyCode: "C01", amount: 30000m));
        // Activity not granted (Approve)
        Assert.False(await svc.HasOrgAuthorityAsync(tenant, "buyer1", "MM", Authority.Approve, plant: "1000", companyCode: "C01", amount: 1000m));
    }

    [Fact]
    public async Task PositionRequestWorkflow_EnforcesMakerChecker_AndAutoAssignsOnApprove()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var positions = new UserPositionService(db);
        var approvals = new ApprovalService(db);
        var tenant = new FixedTenant(tenantId);

        var requestorId = Guid.NewGuid();
        var adminId = Guid.NewGuid();

        var controller = new YuktiraERP.Api.Controllers.PositionAuthorityController(positions, approvals, tenant)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.Name, "alice"),
                        new Claim(ClaimTypes.NameIdentifier, requestorId.ToString()),
                        new Claim(ClaimTypes.Role, SecurityRoleRank.NormalUser)
                    }, "TestAuth"))
                }
            }
        };

        var reqResult = await controller.RequestPosition(new YuktiraERP.Api.Controllers.PositionAccessRequest { PositionCode = "BUYER" });
        var ok = Assert.IsType<OkObjectResult>(reqResult);
        var reqId = (Guid)ok.Value!.GetType().GetProperty("requestId")!.GetValue(ok.Value)!;

        // Requestor cannot self-approve (maker-checker)
        var selfApprove = await controller.ApprovePositionRequest(reqId);
        Assert.IsType<ConflictObjectResult>(selfApprove);

        // Admin approves -> BUYER is automatically assigned to alice
        controller.ControllerContext.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Name, "admin1"),
            new Claim(ClaimTypes.NameIdentifier, adminId.ToString()),
            new Claim(ClaimTypes.Role, SecurityRoleRank.Admin)
        }, "TestAuth"));

        var adminApprove = await controller.ApprovePositionRequest(reqId);
        Assert.IsType<OkObjectResult>(adminApprove);
        Assert.Contains("BUYER", await positions.GetPositionsAsync(tenantId, "alice"));
    }
}
