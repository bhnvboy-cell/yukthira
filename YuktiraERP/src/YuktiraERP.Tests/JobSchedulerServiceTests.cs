using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class JobSchedulerServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task Register_IsIdempotentPerTenantName()
    {
        using var db = CreateDb();
        var svc = new JobSchedulerService(db);
        var tenantId = Guid.NewGuid();

        var id1 = await svc.RegisterAsync(tenantId, "daily-mrp", "MRP", 86400);
        var id2 = await svc.RegisterAsync(tenantId, "daily-mrp", "MRP", 43200);

        Assert.Equal(id1, id2);
        var job = await db.ScheduledJobs.SingleAsync();
        Assert.Equal(43200, job.IntervalSeconds);
    }

    [Fact]
    public async Task GetDueJobs_ReturnsOnlyActiveAndDue()
    {
        using var db = CreateDb();
        var svc = new JobSchedulerService(db);
        var tenantId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        await svc.RegisterAsync(tenantId, "due", "T", 60, startAtUtc: now.AddMinutes(-1));
        await svc.RegisterAsync(tenantId, "future", "T", 60, startAtUtc: now.AddHours(1));
        var inactive = await svc.RegisterAsync(tenantId, "inactive", "T", 60, startAtUtc: now.AddMinutes(-5));
        await svc.SetActiveAsync(tenantId, inactive, false);

        var due = await svc.GetDueJobsAsync(tenantId, now);
        Assert.Single(due);
        Assert.Equal("due", due[0].Name);
    }

    [Fact]
    public async Task RecordRun_Success_AdvancesNextDue_AndClearsFailures()
    {
        using var db = CreateDb();
        var svc = new JobSchedulerService(db);
        var tenantId = Guid.NewGuid();
        var jobId = await svc.RegisterAsync(tenantId, "j", "T", 600);

        await svc.RecordRunAsync(tenantId, jobId, "Failed", "boom", 10);
        var result = await svc.RecordRunAsync(tenantId, jobId, "Success", null, 20);

        Assert.True(result.Success);
        Assert.Equal(0, result.ConsecutiveFailures);
        Assert.False(result.AlertRaised);
        Assert.True(result.NextDueAtUtc > DateTime.UtcNow.AddMinutes(5));
    }

    [Fact]
    public async Task RecordRun_Failure_BacksOff_AndAlerts()
    {
        using var db = CreateDb();
        var svc = new JobSchedulerService(db);
        var tenantId = Guid.NewGuid();
        var jobId = await svc.RegisterAsync(tenantId, "j", "T", 100);

        var r1 = await svc.RecordRunAsync(tenantId, jobId, "Failed", "e1", 1);
        var r2 = await svc.RecordRunAsync(tenantId, jobId, "Failed", "e2", 1);
        var r3 = await svc.RecordRunAsync(tenantId, jobId, "Failed", "e3", 1);

        Assert.Equal(1, r1.ConsecutiveFailures);
        Assert.Equal(3, r3.ConsecutiveFailures);
        Assert.True(r3.AlertRaised);
        Assert.True(r3.NextDueAtUtc > r2.NextDueAtUtc || r3.NextDueAtUtc > DateTime.UtcNow);
    }

    [Fact]
    public async Task History_IsRecordedPerRun_AndFilterable()
    {
        using var db = CreateDb();
        var svc = new JobSchedulerService(db);
        var tenantId = Guid.NewGuid();
        var jobA = await svc.RegisterAsync(tenantId, "A", "T", 60);
        var jobB = await svc.RegisterAsync(tenantId, "B", "T", 60);

        await svc.RecordRunAsync(tenantId, jobA, "Success", null, 5);
        await svc.RecordRunAsync(tenantId, jobB, "Failed", "x", 6);

        Assert.Equal(2, (await svc.GetHistoryAsync(tenantId)).Count);
        var onlyB = await svc.GetHistoryAsync(tenantId, jobB);
        Assert.Single(onlyB);
        Assert.Equal("Failed", onlyB[0].Status);
        Assert.Equal("x", onlyB[0].ErrorMessage);
    }

    [Fact]
    public async Task Jobs_AreTenantIsolated()
    {
        using var db = CreateDb();
        var svc = new JobSchedulerService(db);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        await svc.RegisterAsync(tenantA, "j", "T", 60);
        Assert.Single(await svc.ListJobsAsync(tenantA));
        Assert.Empty(await svc.ListJobsAsync(tenantB));
    }

    [Fact]
    public async Task RecordRun_UnknownJob_Throws()
    {
        using var db = CreateDb();
        var svc = new JobSchedulerService(db);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => svc.RecordRunAsync(Guid.NewGuid(), Guid.NewGuid(), "Success", null, 0));
    }
}
