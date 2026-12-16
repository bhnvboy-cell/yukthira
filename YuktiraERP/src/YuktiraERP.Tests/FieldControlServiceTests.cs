using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class FieldControlServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static async Task<Guid> SeedRulesAsync(YuktiraDbContext db, string role = "*")
    {
        var tenantId = Guid.NewGuid();
        db.DocumentFieldControls.AddRange(
            new DocumentFieldControlEntity { TenantId = tenantId, Role = role, DocumentType = "PurchaseOrder", FieldName = "VendorName", State = "Required" },
            new DocumentFieldControlEntity { TenantId = tenantId, Role = role, DocumentType = "PurchaseOrder", FieldName = "InternalNote", State = "Hidden" },
            new DocumentFieldControlEntity { TenantId = tenantId, Role = role, DocumentType = "PurchaseOrder", FieldName = "PoNumber", State = "ReadOnly" });
        await db.SaveChangesAsync();
        return tenantId;
    }

    [Fact]
    public async Task GetStates_ReturnsConfiguredAndDefaultsOptional()
    {
        using var db = CreateDb();
        var tenantId = await SeedRulesAsync(db);
        var svc = new FieldControlService(db);

        var states = await svc.GetStatesAsync(tenantId, "ADMIN", "PurchaseOrder");

        Assert.Equal(FieldState.Required, states.Get("VendorName"));
        Assert.Equal(FieldState.Hidden, states.Get("InternalNote"));
        Assert.Equal(FieldState.ReadOnly, states.Get("PoNumber"));
        Assert.Equal(FieldState.Optional, states.Get("SomethingElse"));
    }

    [Fact]
    public async Task Validate_RequiredMissing_IsReportedWithFieldAndRule()
    {
        using var db = CreateDb();
        var tenantId = await SeedRulesAsync(db);
        var svc = new FieldControlService(db);

        var issues = await svc.ValidateAsync(tenantId, "ADMIN", "PurchaseOrder",
            new Dictionary<string, string?> { ["VendorName"] = " " });

        var issue = Assert.Single(issues);
        Assert.Equal("FC001", issue.Code);
        Assert.Equal("VendorName", issue.Field);
        Assert.Contains("required", issue.Message);
    }

    [Fact]
    public async Task Validate_HiddenFieldSupplied_IsRejected()
    {
        using var db = CreateDb();
        var tenantId = await SeedRulesAsync(db);
        var svc = new FieldControlService(db);

        var issues = await svc.ValidateAsync(tenantId, "ADMIN", "PurchaseOrder",
            new Dictionary<string, string?> { ["VendorName"] = "ACME", ["InternalNote"] = "hack" });

        var issue = Assert.Single(issues);
        Assert.Equal("FC002", issue.Code);
        Assert.Equal("InternalNote", issue.Field);
    }

    [Fact]
    public async Task Validate_ReadOnlyChange_IsRejected_ButSameValuePasses()
    {
        using var db = CreateDb();
        var tenantId = await SeedRulesAsync(db);
        var svc = new FieldControlService(db);
        var original = new Dictionary<string, string?> { ["PoNumber"] = "PO-1", ["VendorName"] = "ACME" };

        var changed = await svc.ValidateAsync(tenantId, "ADMIN", "PurchaseOrder",
            new Dictionary<string, string?> { ["PoNumber"] = "PO-2", ["VendorName"] = "ACME" }, original);
        Assert.Single(changed);
        Assert.Equal("FC003", changed[0].Code);

        var unchanged = await svc.ValidateAsync(tenantId, "ADMIN", "PurchaseOrder",
            new Dictionary<string, string?> { ["PoNumber"] = "PO-1", ["VendorName"] = "ACME" }, original);
        Assert.Empty(unchanged);
    }

    [Fact]
    public async Task SpecificRoleRule_OverridesWildcard()
    {
        using var db = CreateDb();
        var tenantId = await SeedRulesAsync(db);
        db.DocumentFieldControls.Add(new DocumentFieldControlEntity
        {
            TenantId = tenantId, Role = "READ_ONLY", DocumentType = "PurchaseOrder", FieldName = "VendorName", State = "ReadOnly"
        });
        await db.SaveChangesAsync();

        var svc = new FieldControlService(db);
        Assert.Equal(FieldState.ReadOnly, (await svc.GetStatesAsync(tenantId, "READ_ONLY", "PurchaseOrder")).Get("VendorName"));
        Assert.Equal(FieldState.Required, (await svc.GetStatesAsync(tenantId, "ADMIN", "PurchaseOrder")).Get("VendorName"));
    }

    [Fact]
    public async Task EnsureValid_ThrowsWithAllIssues()
    {
        using var db = CreateDb();
        var tenantId = await SeedRulesAsync(db);
        var svc = new FieldControlService(db);

        var ex = await Assert.ThrowsAsync<FieldControlViolationException>(() =>
            svc.EnsureValidAsync(tenantId, "ADMIN", "PurchaseOrder",
                new Dictionary<string, string?> { ["InternalNote"] = "x" }));

        Assert.Equal(2, ex.Issues.Count); // missing VendorName + hidden InternalNote
    }

    [Fact]
    public async Task Rules_AreTenantIsolated()
    {
        using var db = CreateDb();
        var tenantId = await SeedRulesAsync(db);
        var svc = new FieldControlService(db);

        var other = await svc.GetStatesAsync(Guid.NewGuid(), "ADMIN", "PurchaseOrder");
        Assert.Equal(FieldState.Optional, other.Get("VendorName"));
    }
}
