using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Tests;

public class CommandPaletteServiceTests
{
    private static YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static async Task SeedTCodesAsync(YuktiraDbContext db)
    {
        db.TransactionCodes.AddRange(
            new TransactionCodeEntity { Code = "ME21N", Name = "Create Purchase Order", Route = "/MM/PO/Create", Status = "Active", SortOrder = 1 },
            new TransactionCodeEntity { Code = "VA01", Name = "Create Sales Order", Route = "/SD/SalesOrder/Create", Status = "Active", SortOrder = 2 },
            new TransactionCodeEntity { Code = "MIGO", Name = "Goods Movement", Route = "/MM/Migo", Status = "Active", SortOrder = 3 },
            new TransactionCodeEntity { Code = "OLD1", Name = "Inactive", Route = "/x", Status = "Inactive", SortOrder = 4 });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Search_ByCode_ReturnsMatchingTCode()
    {
        using var db = CreateDb();
        await SeedTCodesAsync(db);
        var svc = new YuktiraERP.Infrastructure.Services.CommandPaletteService(db, new YuktiraERP.Infrastructure.Services.ModuleCatalog());

        var results = await svc.SearchAsync(Guid.NewGuid(), "ME21");

        Assert.Contains(results, r => r.Type == "TCode" && r.Code == "ME21N" && r.Route == "/MM/PO/Create");
        Assert.DoesNotContain(results, r => r.Code == "VA01");
    }

    [Fact]
    public async Task Search_ByName_IsCaseInsensitive()
    {
        using var db = CreateDb();
        await SeedTCodesAsync(db);
        var svc = new YuktiraERP.Infrastructure.Services.CommandPaletteService(db, new YuktiraERP.Infrastructure.Services.ModuleCatalog());

        var results = await svc.SearchAsync(Guid.NewGuid(), "purchase order");

        Assert.Contains(results, r => r.Code == "ME21N");
    }

    [Fact]
    public async Task InactiveTCodes_AreExcluded()
    {
        using var db = CreateDb();
        await SeedTCodesAsync(db);
        var svc = new YuktiraERP.Infrastructure.Services.CommandPaletteService(db, new YuktiraERP.Infrastructure.Services.ModuleCatalog());

        var results = await svc.SearchAsync(Guid.NewGuid(), "OLD1");

        Assert.DoesNotContain(results, r => r.Code == "OLD1");
    }

    [Fact]
    public async Task Search_AlsoMatchesModules()
    {
        using var db = CreateDb();
        var svc = new YuktiraERP.Infrastructure.Services.CommandPaletteService(db, new YuktiraERP.Infrastructure.Services.ModuleCatalog());

        var results = await svc.SearchAsync(Guid.NewGuid(), "Materials");

        Assert.Contains(results, r => r.Type == "Module" && r.Code == "MM");
    }

    [Fact]
    public async Task Search_RespectsLimit()
    {
        using var db = CreateDb();
        await SeedTCodesAsync(db);
        var svc = new YuktiraERP.Infrastructure.Services.CommandPaletteService(db, new YuktiraERP.Infrastructure.Services.ModuleCatalog());

        var results = await svc.SearchAsync(Guid.NewGuid(), null, limit: 5);

        Assert.True(results.Count <= 5);
    }
}
