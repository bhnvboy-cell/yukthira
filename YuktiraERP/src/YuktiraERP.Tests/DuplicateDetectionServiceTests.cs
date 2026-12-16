using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class DuplicateDetectionServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static InvoiceVerificationEntity Invoice(Guid tenantId, string number, string vendor, decimal amount,
        string status = "Pending") => new()
    {
        TenantId = tenantId, InvoiceNumber = number, VendorName = vendor, Amount = amount, Status = status,
        Date = DateTime.UtcNow
    };

    [Fact]
    public async Task SameInvoiceNumber_IsDuplicate()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.InvoiceVerifications.Add(Invoice(tenantId, "INV-1", "ACME", 100m));
        await db.SaveChangesAsync();

        var result = await new DuplicateDetectionService(db)
            .CheckInvoiceAsync(tenantId, "INV-1", "Other Vendor", 999m);

        Assert.True(result.IsDuplicate);
        Assert.Contains(result.Matches, m => m.Reason == "Same invoice number");
    }

    [Fact]
    public async Task SameVendorAndAmount_DifferentNumber_IsDuplicate()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.InvoiceVerifications.Add(Invoice(tenantId, "INV-1", "ACME", 100m));
        await db.SaveChangesAsync();

        var result = await new DuplicateDetectionService(db)
            .CheckInvoiceAsync(tenantId, "INV-2", "ACME", 100m);

        Assert.True(result.IsDuplicate);
        Assert.Contains(result.Matches, m => m.Reason == "Same vendor and amount");
    }

    [Fact]
    public async Task DifferentInvoice_IsNotDuplicate()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.InvoiceVerifications.Add(Invoice(tenantId, "INV-1", "ACME", 100m));
        await db.SaveChangesAsync();

        var result = await new DuplicateDetectionService(db)
            .CheckInvoiceAsync(tenantId, "INV-9", "Beta", 55m);

        Assert.False(result.IsDuplicate);
        Assert.Empty(result.Matches);
    }

    [Fact]
    public async Task CancelledInvoice_IsIgnored()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.InvoiceVerifications.Add(Invoice(tenantId, "INV-1", "ACME", 100m, status: "Cancelled"));
        await db.SaveChangesAsync();

        var result = await new DuplicateDetectionService(db)
            .CheckInvoiceAsync(tenantId, "INV-1", "ACME", 100m);

        Assert.False(result.IsDuplicate);
    }

    [Fact]
    public async Task Policy_DefaultsToWarn_AndCanBeBlock()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.InvoiceVerifications.Add(Invoice(tenantId, "INV-1", "ACME", 100m));
        await db.SaveChangesAsync();
        var svc = new DuplicateDetectionService(db);

        Assert.Equal("WARN", (await svc.CheckInvoiceAsync(tenantId, "INV-1", "ACME", 100m)).Policy);

        db.SystemConfigs.Add(new SystemConfigEntity { Key = "dup.policy.invoice", Value = "BLOCK" });
        await db.SaveChangesAsync();

        Assert.Equal("BLOCK", (await svc.CheckInvoiceAsync(tenantId, "INV-1", "ACME", 100m)).Policy);
    }

    [Fact]
    public async Task Partner_MatchesByNameOrTaxId()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.Vendors.Add(new VendorEntity { TenantId = tenantId, Code = "V-1", Name = "ACME", TaxId = "TX-9" });
        await db.SaveChangesAsync();
        var svc = new DuplicateDetectionService(db);

        Assert.True((await svc.CheckPartnerAsync(tenantId, "acme")).IsDuplicate);
        Assert.True((await svc.CheckPartnerAsync(tenantId, "Different", "TX-9")).IsDuplicate);
        Assert.False((await svc.CheckPartnerAsync(tenantId, "Different", "TX-X")).IsDuplicate);
    }

    [Fact]
    public async Task Material_MatchesByName()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.MaterialMasters.Add(new MaterialMasterEntity { TenantId = tenantId, Code = "MAT-1", Name = "Widget" });
        await db.SaveChangesAsync();

        var svc = new DuplicateDetectionService(db);
        Assert.True((await svc.CheckMaterialAsync(tenantId, "Widget")).IsDuplicate);
        Assert.False((await svc.CheckMaterialAsync(tenantId, "Gadget")).IsDuplicate);
    }

    [Fact]
    public async Task Checks_AreTenantIsolated()
    {
        using var db = CreateDb();
        db.InvoiceVerifications.Add(Invoice(Guid.NewGuid(), "INV-1", "ACME", 100m));
        await db.SaveChangesAsync();

        var result = await new DuplicateDetectionService(db)
            .CheckInvoiceAsync(Guid.NewGuid(), "INV-1", "ACME", 100m);

        Assert.False(result.IsDuplicate);
    }

    [Fact]
    public async Task Override_IsAudited()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();

        var auditId = await new DuplicateDetectionService(db)
            .RecordOverrideAsync(tenantId, "Invoice", "INV-1", "Known recurring invoice", "alice");

        var entry = await db.AuditLogs.SingleAsync();
        Assert.Equal(auditId, entry.Id);
        Assert.Equal("DUPLICATE_OVERRIDE", entry.ActionType);
        Assert.Contains("Known recurring invoice", entry.Description);
        Assert.Equal(tenantId, entry.TenantId);
    }
}
