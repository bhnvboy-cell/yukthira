using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Domain.MasterData;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class BusinessPartnerServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task EnsurePartner_CreatesOnce_Idempotent()
    {
        using var db = CreateDb();
        var svc = new BusinessPartnerService(db);
        var tenantId = Guid.NewGuid();

        var p1 = await svc.EnsurePartnerAsync(tenantId, "V-100", "ACME Supplies", PartnerRole.Vendor);
        var p2 = await svc.EnsurePartnerAsync(tenantId, "V-100", "ACME Supplies", PartnerRole.Vendor);

        Assert.Equal(p1.Id, p2.Id);
        Assert.Equal(1, await db.MasterBusinessPartners.CountAsync());
        Assert.Equal(1, await db.MasterBusinessPartnerRoles.CountAsync());
    }

    [Fact]
    public async Task EnsurePartner_AddsSecondRole_AndUpdatesType()
    {
        using var db = CreateDb();
        var svc = new BusinessPartnerService(db);
        var tenantId = Guid.NewGuid();

        await svc.EnsurePartnerAsync(tenantId, "BP-1", "Dual Co", PartnerRole.Vendor);
        var partner = await svc.EnsurePartnerAsync(tenantId, "BP-1", "Dual Co", PartnerRole.Customer);

        Assert.Equal(PartnerType.Both, partner.Type);
        var roles = await svc.GetRolesAsync(tenantId, "BP-1");
        Assert.Equal(2, roles.Count);
        Assert.Contains(PartnerRole.Vendor, roles);
        Assert.Contains(PartnerRole.Customer, roles);
    }

    [Fact]
    public async Task ListByRole_ReturnsOnlyMatchingPartners()
    {
        using var db = CreateDb();
        var svc = new BusinessPartnerService(db);
        var tenantId = Guid.NewGuid();

        await svc.EnsurePartnerAsync(tenantId, "V-1", "Vendor One", PartnerRole.Vendor);
        await svc.EnsurePartnerAsync(tenantId, "C-1", "Customer One", PartnerRole.Customer);

        var vendors = await svc.ListByRoleAsync(tenantId, PartnerRole.Vendor);
        var customers = await svc.ListByRoleAsync(tenantId, PartnerRole.Customer);

        Assert.Single(vendors);
        Assert.Equal("V-1", vendors[0].Code);
        Assert.Single(customers);
        Assert.Equal("C-1", customers[0].Code);
    }

    [Fact]
    public async Task Partners_AreTenantIsolated()
    {
        using var db = CreateDb();
        var svc = new BusinessPartnerService(db);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        await svc.EnsurePartnerAsync(tenantA, "V-1", "A Vendor", PartnerRole.Vendor);
        await svc.EnsurePartnerAsync(tenantB, "V-1", "B Vendor", PartnerRole.Vendor);

        var a = await svc.GetPartnerAsync(tenantA, "V-1");
        var b = await svc.GetPartnerAsync(tenantB, "V-1");

        Assert.NotNull(a);
        Assert.NotNull(b);
        Assert.NotEqual(a!.Id, b!.Id);
        Assert.Equal("A Vendor", a.Name);
        Assert.Equal("B Vendor", b.Name);
    }

    [Fact]
    public async Task EnsurePartner_EmptyCode_Throws()
    {
        using var db = CreateDb();
        var svc = new BusinessPartnerService(db);

        await Assert.ThrowsAsync<ArgumentException>(
            () => svc.EnsurePartnerAsync(Guid.NewGuid(), " ", "X", PartnerRole.Customer));
    }
}
