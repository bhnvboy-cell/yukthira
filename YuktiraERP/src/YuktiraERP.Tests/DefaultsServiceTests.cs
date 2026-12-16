using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Domain.MasterData;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class DefaultsServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task PurchaseOrder_DefaultsFromVendor_WithTrace()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.Vendors.Add(new VendorEntity { TenantId = tenantId, Code = "V-1", Name = "ACME", PaymentTerms = "NET45" });
        await db.SaveChangesAsync();

        var defaults = await new DefaultsService(db).GetDefaultsAsync(tenantId, "PurchaseOrder", "V-1");

        Assert.Contains(defaults, d => d.Field == "VendorName" && d.Value == "ACME" && d.Source.Contains("V-1"));
        Assert.Contains(defaults, d => d.Field == "PaymentTerms" && d.Value == "NET45" && d.Source.Contains("vendor"));
    }

    [Fact]
    public async Task SalesOrder_DefaultsFromCustomer()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.Customers.Add(new CustomerEntity { TenantId = tenantId, Code = "C-1", Name = "Beta Inc", PaymentTerms = "NET30", CreditLimit = 50000m });
        await db.SaveChangesAsync();

        var defaults = await new DefaultsService(db).GetDefaultsAsync(tenantId, "SalesOrder", "C-1");

        Assert.Contains(defaults, d => d.Field == "CustomerName" && d.Value == "Beta Inc");
        Assert.Contains(defaults, d => d.Field == "CreditLimit" && d.Value == "50000");
    }

    [Fact]
    public async Task PartnerMaster_EnrichesCurrency_WhenPresent()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.MasterBusinessPartners.Add(new BusinessPartner
        {
            TenantId = tenantId, Code = "BP-1", Name = "Partner", CurrencyCode = "SAR", PaymentTermsCode = "NET60"
        });
        await db.SaveChangesAsync();

        var defaults = await new DefaultsService(db).GetDefaultsAsync(tenantId, "PurchaseOrder", "BP-1");

        Assert.Contains(defaults, d => d.Field == "Currency" && d.Value == "SAR" && d.Source.Contains("business partner"));
        Assert.Contains(defaults, d => d.Field == "PaymentTerms" && d.Value == "NET60");
    }

    [Fact]
    public async Task Material_AddsUomAndPrice()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.MaterialMasters.Add(new MaterialMasterEntity { TenantId = tenantId, Code = "MAT-1", Name = "Widget", UOM = "KG", Price = 12.5m });
        await db.SaveChangesAsync();

        var defaults = await new DefaultsService(db).GetDefaultsAsync(tenantId, "PurchaseOrder", "V-1", "MAT-1");

        Assert.Contains(defaults, d => d.Field == "UOM" && d.Value == "KG");
        Assert.Contains(defaults, d => d.Field == "UnitPrice" && d.Value == "12.5");
    }

    [Fact]
    public async Task UnknownPartner_ReturnsNoPartnerDefaults()
    {
        using var db = CreateDb();
        var defaults = await new DefaultsService(db).GetDefaultsAsync(Guid.NewGuid(), "PurchaseOrder", "NOPE");
        Assert.Empty(defaults);
    }

    [Fact]
    public async Task Defaults_AreTenantIsolated()
    {
        using var db = CreateDb();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        db.Vendors.Add(new VendorEntity { TenantId = tenantA, Code = "V-1", Name = "ACME", PaymentTerms = "NET30" });
        await db.SaveChangesAsync();

        var other = await new DefaultsService(db).GetDefaultsAsync(tenantB, "PurchaseOrder", "V-1");
        Assert.Empty(other);
    }
}
