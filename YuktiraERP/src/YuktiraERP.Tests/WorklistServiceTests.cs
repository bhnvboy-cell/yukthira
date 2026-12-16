using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class WorklistServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task EmptyTenant_HasEmptyWorklist()
    {
        using var db = CreateDb();
        var summary = await new WorklistService(db).GetWorklistAsync(Guid.NewGuid());

        Assert.Empty(summary.Items);
        Assert.Equal(0, summary.TotalCount);
    }

    [Fact]
    public async Task AggregatesPendingApprovals_AndOpenExceptions()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.ApprovalRequests.AddRange(
            new ApprovalRequestEntity { TenantId = tenantId, Status = "Pending" },
            new ApprovalRequestEntity { TenantId = tenantId, Status = "Pending" },
            new ApprovalRequestEntity { TenantId = tenantId, Status = "Approved" });
        db.ExceptionWorklistItems.Add(new ExceptionWorklistItemEntity { TenantId = tenantId, ExceptionKey = "k1", Status = "Open" });
        db.ExceptionWorklistItems.Add(new ExceptionWorklistItemEntity { TenantId = tenantId, ExceptionKey = "k2", Status = "Resolved" });
        await db.SaveChangesAsync();

        var summary = await new WorklistService(db).GetWorklistAsync(tenantId);

        Assert.Equal(2, summary.Items.Single(i => i.Category == "Approvals").Count);
        Assert.Equal(1, summary.Items.Single(i => i.Category == "Exceptions").Count);
        Assert.Equal(3, summary.TotalCount);
    }

    [Fact]
    public async Task OverdueLots_AreCounted_ButRecentOnesAreNot()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var asOf = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
        db.InspectionLots.AddRange(
            new InspectionLotEntity { TenantId = tenantId, LotNumber = "OLD", Status = "InInspection", StartDate = asOf.AddDays(-10) },
            new InspectionLotEntity { TenantId = tenantId, LotNumber = "NEW", Status = "InInspection", StartDate = asOf.AddDays(-1) },
            new InspectionLotEntity { TenantId = tenantId, LotNumber = "DONE", Status = "UDPosted", StartDate = asOf.AddDays(-30) });
        await db.SaveChangesAsync();

        var summary = await new WorklistService(db).GetWorklistAsync(tenantId, asOf);

        Assert.Equal(1, summary.Items.Single(i => i.Category == "Quality").Count);
    }

    [Fact]
    public async Task FailedAutomation_And_NearExhaustedRanges_AreCounted()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.AutomationLogs.Add(new AutomationLogEntity { TenantId = tenantId, RuleId = Guid.NewGuid(), Status = "Failed" });
        db.NumberRangeDefinitions.Add(new NumberRangeDefinitionEntity
        {
            TenantId = tenantId, Module = "MM", Prefix = "PO", NextNumber = 95, MaxNumber = 100, WarningThresholdPercent = 80
        });
        await db.SaveChangesAsync();

        var summary = await new WorklistService(db).GetWorklistAsync(tenantId);

        Assert.Equal(1, summary.Items.Single(i => i.Category == "Automation").Count);
        Assert.Equal(1, summary.Items.Single(i => i.Category == "Number ranges").Count);
    }

    [Fact]
    public async Task OtherTenants_ItemsAreNotCounted()
    {
        using var db = CreateDb();
        var tenantA = Guid.NewGuid();
        db.ApprovalRequests.Add(new ApprovalRequestEntity { TenantId = Guid.NewGuid(), Status = "Pending" });
        await db.SaveChangesAsync();

        var summary = await new WorklistService(db).GetWorklistAsync(tenantA);
        Assert.Empty(summary.Items);
    }
}
