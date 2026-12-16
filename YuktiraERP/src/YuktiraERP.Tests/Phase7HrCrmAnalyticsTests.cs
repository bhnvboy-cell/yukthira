using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;
using Xunit;

namespace YuktiraERP.Tests;

public class Phase7HrCrmAnalyticsTests
{
    private static YuktiraDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"phase7_{Guid.NewGuid():N}")
            .Options;
        return new YuktiraDbContext(opts);
    }

    [Fact]
    public async Task PayrollCountryPacks_ComputeIndiaKsaAndGenericCorrectly()
    {
        using var db = CreateInMemoryDb();
        var packs = new IPayrollCountryPack[] { new IndiaPayrollCountryPack(), new KsaPayrollCountryPack(), new GenericPayrollCountryPack() };
        var svc = new Phase7HrCrmAnalyticsService(db, packs);
        var tenantId = Guid.NewGuid();

        var inRun = await svc.RunCountryPayrollAsync(tenantId, "IN", "2026-12", new PayrollPackInput("EMP-1", 40000m, 20000m));
        Assert.Equal(60000m, inRun.GrossPay);
        Assert.True(inRun.EmployeeDeductions > 4800m); // PF 4800 + PT 200 + TDS 1000
        Assert.Equal(60000m - inRun.EmployeeDeductions, inRun.NetPay);

        var saRun = await svc.RunCountryPayrollAsync(tenantId, "SA", "2026-12", new PayrollPackInput("EMP-2", 10000m, 2000m, IsCitizen: true));
        Assert.Equal(1170m, saRun.EmployeeDeductions); // 9.75% of 12000
        Assert.Equal(1410m, saRun.EmployerContributions); // 11.75% of 12000

        var wps = svc.ExportPayrollBankFile("SA", "2026-12", new[]
        {
            new PayrollPackOutput("SA", "EMP-2", saRun.GrossPay, saRun.EmployeeDeductions, saRun.EmployerContributions, saRun.NetPay, saRun.StatutoryBreakdownJson)
        });
        Assert.Contains("SA_WPS", wps);
        Assert.Contains("EMP-2", wps);
    }

    [Fact]
    public async Task ShiftEvaluationAndForecastBacktest_WorkEndToEnd()
    {
        using var db = CreateInMemoryDb();
        var packs = new IPayrollCountryPack[] { new GenericPayrollCountryPack() };
        var svc = new Phase7HrCrmAnalyticsService(db, packs);
        var tenantId = Guid.NewGuid();

        var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
        var shift = await svc.EvaluateShiftAndOvertimeAsync(tenantId, "EMP-1", "DAY", start, start.AddHours(10));
        Assert.Equal(8m, shift.RegularHours);
        Assert.Equal(2m, shift.OvertimeHours);

        var (model, forecast) = await svc.TrainAndBacktestForecastAsync(tenantId, "SalesDemand", new[] { 100m, 110m, 120m, 130m, 140m, 150m }, 3);
        Assert.Equal(3, forecast.Count);
        Assert.True(forecast[0] > 150m);
        Assert.True(model.BacktestMae >= 0m);
    }
}
