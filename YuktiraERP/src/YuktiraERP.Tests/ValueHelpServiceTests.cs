using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class ValueHelpServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static async Task<Guid> SeedMaterialsAsync(YuktiraDbContext db)
    {
        var tenantId = Guid.NewGuid();
        db.MaterialMasters.AddRange(
            new MaterialMasterEntity { TenantId = tenantId, Code = "MAT-100", Name = "Widget", UOM = "EA" },
            new MaterialMasterEntity { TenantId = tenantId, Code = "MAT-200", Name = "Gadget", UOM = "KG" },
            new MaterialMasterEntity { TenantId = Guid.NewGuid(), Code = "MAT-999", Name = "Other Tenant" });
        await db.SaveChangesAsync();
        return tenantId;
    }

    [Fact]
    public async Task Search_FiltersByQuery_AcrossCodeAndName()
    {
        using var db = CreateDb();
        var tenantId = await SeedMaterialsAsync(db);
        var svc = new ValueHelpService(db);

        var byCode = await svc.SearchAsync(tenantId, "materials", "100");
        Assert.Single(byCode);
        Assert.Equal("MAT-100", byCode[0].Value);

        var byName = await svc.SearchAsync(tenantId, "materials", "gadget");
        Assert.Single(byName);
        Assert.Equal("MAT-200", byName[0].Value);
    }

    [Fact]
    public async Task Search_WithoutQuery_ReturnsAllFromKind()
    {
        using var db = CreateDb();
        var tenantId = await SeedMaterialsAsync(db);
        var svc = new ValueHelpService(db);

        var all = await svc.SearchAsync(tenantId, "materials");
        Assert.Equal(3, all.Count); // no tenant context in tests → no global filter
    }

    [Fact]
    public async Task Search_UnknownKind_ReturnsEmpty()
    {
        using var db = CreateDb();
        var svc = new ValueHelpService(db);
        Assert.Empty(await svc.SearchAsync(Guid.NewGuid(), "does-not-exist"));
    }

    [Fact]
    public async Task Search_Plants_ComesFromStaticList()
    {
        using var db = CreateDb();
        var svc = new ValueHelpService(db);
        var plants = await svc.SearchAsync(Guid.NewGuid(), "plants", "1000");
        Assert.Single(plants);
        Assert.Equal("1000", plants[0].Value);
    }

    [Fact]
    public async Task Recent_IsOrderedByLastUse_AndIsolatedPerUserAndTenant()
    {
        using var db = CreateDb();
        var svc = new ValueHelpService(db);
        var tenantId = Guid.NewGuid();
        var user = "alice";

        await svc.RecordUsageAsync(tenantId, user, "materials", "MAT-1", "Widget");
        await Task.Delay(10);
        await svc.RecordUsageAsync(tenantId, user, "materials", "MAT-2", "Gadget");
        await svc.RecordUsageAsync(Guid.NewGuid(), user, "materials", "OTHER", "Other tenant");
        await svc.RecordUsageAsync(tenantId, "bob", "materials", "BOB-1", "Bob's");

        var recent = await svc.GetRecentAsync(tenantId, user, "materials");
        Assert.Equal(2, recent.Count);
        Assert.Equal("MAT-2", recent[0].Value); // most recent first
        Assert.Equal("MAT-1", recent[1].Value);
    }

    [Fact]
    public async Task RecordUsage_SameValueTwice_UpdatesInsteadOfDuplicating()
    {
        using var db = CreateDb();
        var svc = new ValueHelpService(db);
        var tenantId = Guid.NewGuid();

        await svc.RecordUsageAsync(tenantId, "alice", "materials", "MAT-1", "Widget");
        await svc.RecordUsageAsync(tenantId, "alice", "materials", "MAT-1", "Widget");

        Assert.Single(await db.ValueHelpUsages.ToListAsync());
    }

    [Fact]
    public async Task ToggleFavorite_CreatesThenFlips()
    {
        using var db = CreateDb();
        var svc = new ValueHelpService(db);
        var tenantId = Guid.NewGuid();

        Assert.True(await svc.ToggleFavoriteAsync(tenantId, "alice", "materials", "MAT-1", "Widget"));
        Assert.Single(await svc.GetFavoritesAsync(tenantId, "alice", "materials"));

        Assert.False(await svc.ToggleFavoriteAsync(tenantId, "alice", "materials", "MAT-1"));
        Assert.Empty(await svc.GetFavoritesAsync(tenantId, "alice", "materials"));
    }
}
