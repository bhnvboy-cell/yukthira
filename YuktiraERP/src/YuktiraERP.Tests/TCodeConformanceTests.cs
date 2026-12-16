using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Domain.UI;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class TCodeConformanceTests
{
    private static (YuktiraDbContext Db, TransactionCodeService Codes) Create()
    {
        var db = new YuktiraDbContext(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        return (db, new TransactionCodeService(db, new ModuleCatalog()));
    }

    [Fact]
    public async Task Report_CoversEverySeededTCode_AndIsPendingWithoutRegistrations()
    {
        var (db, codes) = Create();
        using var _ = db;
        var svc = new TCodeConformanceService(codes, new ButtonRegistrationStore());

        var rows = await svc.GetReportAsync();

        Assert.Equal(172, rows.Count);
        Assert.All(rows, r => Assert.Equal("Pending", r.Status));
        Assert.All(rows, r => Assert.False(string.IsNullOrEmpty(r.PrimaryAction)));
    }

    [Fact]
    public async Task RegisteredFullButtonSet_BecomesConformant()
    {
        var (db, codes) = Create();
        using var _ = db;
        var svc = new TCodeConformanceService(codes, new ButtonRegistrationStore());

        var row = (await svc.GetReportAsync()).First(r => r.Code == "MM01");
        var pageType = Enum.Parse<TCodePageType>(row.PageType);
        var required = StandardButtonCatalog.StandardToolbar.Select(b => b.Code)
            .Concat(StandardButtonCatalog.ForPageType(pageType).Select(b => b.Code));

        svc.RegisterImplementedButtons("MM01", required);

        var updated = (await svc.GetReportAsync()).First(r => r.Code == "MM01");
        Assert.Equal("Conformant", updated.Status);
        Assert.Equal(updated.RequiredButtons, updated.ImplementedButtons);
    }

    [Fact]
    public async Task PartialRegistration_IsReportedPartial()
    {
        var (db, codes) = Create();
        using var _ = db;
        var svc = new TCodeConformanceService(codes, new ButtonRegistrationStore());

        svc.RegisterImplementedButtons("VA01", new[] { "ENTER", "SAVE" });

        var row = (await svc.GetReportAsync()).First(r => r.Code == "VA01");
        Assert.Equal("Partial", row.Status);
        Assert.Equal(2, row.ImplementedButtons);
    }

    [Theory]
    [InlineData("/MM/Material/Create", "CreateChange")]
    [InlineData("/MM/Material/Display", "Display")]
    [InlineData("/MM/StockOverview", "Overview")]
    [InlineData("/PP/MrpRun", "Run")]
    [InlineData("/QM/InspectionLot/Select", "SelectionList")]
    [InlineData("/SD/SalesOrder/List", "ResultList")]
    [InlineData("/Admin/SystemConfig", "Configuration")]
    [InlineData("/Approval/Pending", "Worklist")]
    [InlineData("/Transactions/Engine/RFSCAN", "Kiosk")]
    public void PageType_IsDerivedFromRoute(string route, string expected)
    {
        Assert.Equal(expected, TransactionCodeService.GetPageTypeForRoute(route));
    }

    [Fact]
    public async Task EverySeededPageType_IsAKnownPageType()
    {
        var (db, codes) = Create();
        using var lease = db;
        var all = await codes.GetAllAsync();

        Assert.All(all, t => Assert.True(
            Enum.TryParse<TCodePageType>(t.PageType, ignoreCase: true, out _),
            $"{t.Code} has unknown page type '{t.PageType}'"));
    }
}
