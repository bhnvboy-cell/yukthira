using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class SetupWizardServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task ApplyIndiaTemplate_CreatesAccountsTaxCodesAndRanges()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();

        var result = await new SetupWizardService(db).ApplyCountryTemplateAsync(tenantId, "IN");

        Assert.Equal("IN", result.CountryCode);
        Assert.Equal(5, result.AccountsCreated);
        Assert.Equal(4, result.TaxCodesCreated);
        Assert.Equal(8, result.NumberRangesCreated);
        Assert.Equal(5, await db.Accounts.CountAsync());
        Assert.True(await db.TaxCodes.AnyAsync(t => t.TenantId == tenantId && t.Code == "GST18"));
        Assert.True(await db.NumberRangeDefinitions.AnyAsync(n => n.TenantId == tenantId && n.Prefix == "IL"));
    }

    [Fact]
    public async Task ApplyTwice_IsIdempotent()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var svc = new SetupWizardService(db);

        await svc.ApplyCountryTemplateAsync(tenantId, "SA");
        var second = await svc.ApplyCountryTemplateAsync(tenantId, "SA");

        Assert.Equal(0, second.AccountsCreated);
        Assert.Equal(0, second.TaxCodesCreated);
        Assert.Equal(0, second.NumberRangesCreated);
        Assert.Single(await db.TaxCodes.Where(t => t.Code == "VAT15").ToListAsync());
    }

    [Fact]
    public async Task UnknownCountry_UsesGenericTemplate()
    {
        using var db = CreateDb();
        var result = await new SetupWizardService(db).ApplyCountryTemplateAsync(Guid.NewGuid(), "XX");

        Assert.Equal("XX", result.CountryCode);
        Assert.Equal(4, result.AccountsCreated);
        Assert.True(await db.TaxCodes.AnyAsync(t => t.Code == "VAT10"));
    }

    [Fact]
    public async Task TaxCodesAndRanges_AreTenantIsolated()
    {
        using var db = CreateDb();
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var svc = new SetupWizardService(db);

        await svc.ApplyCountryTemplateAsync(tenantA, "IN");

        Assert.NotEmpty(await db.TaxCodes.Where(t => t.TenantId == tenantA).ToListAsync());
        Assert.Empty(await db.TaxCodes.Where(t => t.TenantId == tenantB).ToListAsync());
        Assert.Empty(await db.NumberRangeDefinitions.Where(n => n.TenantId == tenantB).ToListAsync());
    }

    [Fact]
    public async Task Checklist_TracksProgress()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var svc = new SetupWizardService(db);

        var before = await svc.GetChecklistAsync(tenantId);
        Assert.False(before.Items.Single(i => i.Code == "tax").Done);
        Assert.False(before.Items.Single(i => i.Code == "numrange").Done);

        await svc.ApplyCountryTemplateAsync(tenantId, "IN");
        var after = await svc.GetChecklistAsync(tenantId);

        Assert.True(after.Items.Single(i => i.Code == "coa").Done);
        Assert.True(after.Items.Single(i => i.Code == "tax").Done);
        Assert.True(after.Items.Single(i => i.Code == "numrange").Done);
        Assert.True(after.Completed > before.Completed);
    }

    [Fact]
    public async Task Checklist_UsersAndOrg_RequireRealData()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var svc = new SetupWizardService(db);

        Assert.False((await svc.GetChecklistAsync(tenantId)).Items.Single(i => i.Code == "users").Done);

        db.AdminUsers.Add(new AdminUserEntity { UserId = "admin", UserName = "admin" });
        db.OrgStructures.Add(new OrgStructureEntity { TenantId = tenantId, CompanyCode = "1000", PlantCode = "1000", IsActive = true });
        await db.SaveChangesAsync();

        var after = await svc.GetChecklistAsync(tenantId);
        Assert.True(after.Items.Single(i => i.Code == "users").Done);
        Assert.True(after.Items.Single(i => i.Code == "org").Done);
    }
}
