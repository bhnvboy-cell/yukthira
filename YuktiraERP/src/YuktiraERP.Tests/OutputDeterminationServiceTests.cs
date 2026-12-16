using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class OutputDeterminationServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task MatchingRules_ProduceActions_InPriorityOrder()
    {
        using var db = CreateDb();
        var svc = new OutputDeterminationService(db);
        var tenantId = Guid.NewGuid();

        await svc.AddRuleAsync(tenantId, new OutputRuleDefinition("Print PO", "PurchaseOrder", "{}",
            "PRINT", "warehouse-printer", "PRINT", Priority: 20));
        await svc.AddRuleAsync(tenantId, new OutputRuleDefinition("Email vendor", "PurchaseOrder", "{\"vendorEmail\":\"yes\"}",
            "EMAIL", "vendor@example.com", "EMAIL", Priority: 10));

        var actions = await svc.DetermineAsync(tenantId, "PurchaseOrder",
            new Dictionary<string, string> { ["vendorEmail"] = "yes" });

        Assert.Equal(2, actions.Count);
        Assert.Equal("EMAIL", actions[0].OutputType); // priority 10 first
        Assert.Equal("PRINT", actions[1].OutputType);
    }

    [Fact]
    public async Task NonMatchingCondition_IsSkipped()
    {
        using var db = CreateDb();
        var svc = new OutputDeterminationService(db);
        var tenantId = Guid.NewGuid();

        await svc.AddRuleAsync(tenantId, new OutputRuleDefinition("EDI", "Invoice", "{\"country\":\"SA\"}",
            "EDI", "zatca", "EDI"));

        var actions = await svc.DetermineAsync(tenantId, "Invoice", new Dictionary<string, string> { ["country"] = "IN" });
        Assert.Empty(actions);

        var matching = await svc.DetermineAsync(tenantId, "Invoice", new Dictionary<string, string> { ["country"] = "SA" });
        Assert.Single(matching);
    }

    [Fact]
    public async Task WrongDocumentType_IsIgnored()
    {
        using var db = CreateDb();
        var svc = new OutputDeterminationService(db);
        var tenantId = Guid.NewGuid();
        await svc.AddRuleAsync(tenantId, new OutputRuleDefinition("PO", "PurchaseOrder", "{}", "PRINT", "p"));

        Assert.Empty(await svc.DetermineAsync(tenantId, "Invoice", new Dictionary<string, string>()));
    }

    [Fact]
    public async Task Rules_AreTenantIsolated()
    {
        using var db = CreateDb();
        var svc = new OutputDeterminationService(db);
        await svc.AddRuleAsync(Guid.NewGuid(), new OutputRuleDefinition("PO", "PurchaseOrder", "{}", "PRINT", "p"));

        Assert.Empty(await svc.DetermineAsync(Guid.NewGuid(), "PurchaseOrder", new Dictionary<string, string>()));
    }
}
