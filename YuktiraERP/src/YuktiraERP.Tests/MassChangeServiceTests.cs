using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class MassChangeServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static async Task<(Guid TenantId, List<Guid> Ids)> SeedMaterialsAsync(YuktiraDbContext db, int count)
    {
        var tenantId = Guid.NewGuid();
        var ids = new List<Guid>();
        for (int i = 0; i < count; i++)
        {
            var e = new MaterialMasterEntity { TenantId = tenantId, Code = $"MAT-{i:D2}", Name = "Old", UOM = "EA" };
            db.MaterialMasters.Add(e);
            ids.Add(e.Id);
        }
        await db.SaveChangesAsync();
        return (tenantId, ids);
    }

    [Fact]
    public async Task Preview_ComputesDiff_WithoutWriting()
    {
        using var db = CreateDb();
        var (tenantId, ids) = await SeedMaterialsAsync(db, 2);
        var svc = new MassChangeService(db);

        var preview = await svc.PreviewAsync(tenantId, new MassChangeRequest
        {
            EntityType = "MaterialMaster", Ids = ids,
            Changes = new() { ["UOM"] = "KG" }
        });

        Assert.Equal(2, preview.Affected);
        Assert.All(preview.Rows, r => Assert.Contains(r.Fields, f => f.Field == "UOM" && f.Before == "EA" && f.After == "KG"));
        Assert.All(await db.MaterialMasters.ToListAsync(), m => Assert.Equal("EA", m.UOM)); // untouched
    }

    [Fact]
    public async Task Execute_BelowThreshold_AppliesAndStoresRollback()
    {
        using var db = CreateDb();
        var (tenantId, ids) = await SeedMaterialsAsync(db, 3);
        var svc = new MassChangeService(db);

        var result = await svc.ExecuteAsync(tenantId, new MassChangeRequest
        {
            EntityType = "MaterialMaster", Ids = ids,
            Changes = new() { ["Name"] = "New" }
        }, "alice");

        Assert.False(result.RequiresApproval);
        Assert.Equal("Applied", result.Status);
        Assert.All(await db.MaterialMasters.ToListAsync(), m => Assert.Equal("New", m.Name));

        var run = await db.MassChangeRuns.SingleAsync();
        Assert.Contains("Old", run.RollbackJson); // rollback info captured (old field values)
    }

    [Fact]
    public async Task Execute_AboveThreshold_RequiresApproval_AndDoesNotApply()
    {
        using var db = CreateDb();
        var (tenantId, ids) = await SeedMaterialsAsync(db, 5);
        db.SystemConfigs.Add(new SystemConfigEntity { Key = "masschange.approval_threshold", Value = "2" });
        await db.SaveChangesAsync();
        var svc = new MassChangeService(db);

        var result = await svc.ExecuteAsync(tenantId, new MassChangeRequest
        {
            EntityType = "MaterialMaster", Ids = ids,
            Changes = new() { ["Name"] = "New" }
        }, "alice");

        Assert.True(result.RequiresApproval);
        Assert.Equal("PendingApproval", result.Status);
        Assert.All(await db.MaterialMasters.ToListAsync(), m => Assert.Equal("Old", m.Name));
    }

    [Fact]
    public async Task Approve_AppliesPendingRun()
    {
        using var db = CreateDb();
        var (tenantId, ids) = await SeedMaterialsAsync(db, 4);
        db.SystemConfigs.Add(new SystemConfigEntity { Key = "masschange.approval_threshold", Value = "1" });
        await db.SaveChangesAsync();
        var svc = new MassChangeService(db);

        var run = await svc.ExecuteAsync(tenantId, new MassChangeRequest
        {
            EntityType = "MaterialMaster", Ids = ids,
            Changes = new() { ["Status"] = "Blocked" }
        }, "alice");

        var approved = await svc.ApproveAsync(tenantId, run.RunId, "manager");

        Assert.Equal("Applied", approved.Status);
        Assert.All(await db.MaterialMasters.ToListAsync(), m => Assert.Equal("Blocked", m.Status));
    }

    [Fact]
    public async Task Rollback_RestoresOldValues()
    {
        using var db = CreateDb();
        var (tenantId, ids) = await SeedMaterialsAsync(db, 2);
        var svc = new MassChangeService(db);

        var run = await svc.ExecuteAsync(tenantId, new MassChangeRequest
        {
            EntityType = "MaterialMaster", Ids = ids,
            Changes = new() { ["UOM"] = "KG", ["Name"] = "New" }
        }, "alice");
        Assert.All(await db.MaterialMasters.ToListAsync(), m => Assert.Equal("KG", m.UOM));

        var rolled = await svc.RollbackAsync(tenantId, run.RunId, "alice");

        Assert.Equal("RolledBack", rolled.Status);
        var materials = await db.MaterialMasters.ToListAsync();
        Assert.All(materials, m => Assert.Equal("EA", m.UOM));
        Assert.All(materials, m => Assert.Equal("Old", m.Name));
    }

    [Fact]
    public async Task UnknownField_IsRejected()
    {
        using var db = CreateDb();
        var (tenantId, ids) = await SeedMaterialsAsync(db, 1);
        var svc = new MassChangeService(db);

        await Assert.ThrowsAsync<ArgumentException>(() => svc.PreviewAsync(tenantId, new MassChangeRequest
        {
            EntityType = "MaterialMaster", Ids = ids,
            Changes = new() { ["Stock"] = "999" }
        }));
    }

    [Fact]
    public async Task UnknownEntityType_IsRejected()
    {
        using var db = CreateDb();
        await Assert.ThrowsAsync<ArgumentException>(() => new MassChangeService(db)
            .PreviewAsync(Guid.NewGuid(), new MassChangeRequest { EntityType = "Nope" }));
    }

    [Fact]
    public async Task ForeignTenantIds_AreIgnored()
    {
        using var db = CreateDb();
        var (tenantId, ids) = await SeedMaterialsAsync(db, 2);
        var svc = new MassChangeService(db);

        var result = await svc.ExecuteAsync(Guid.NewGuid(), new MassChangeRequest
        {
            EntityType = "MaterialMaster", Ids = ids,
            Changes = new() { ["Name"] = "Hacked" }
        }, "mallory");

        Assert.Equal(0, result.Affected);
        Assert.All(await db.MaterialMasters.ToListAsync(), m => Assert.Equal("Old", m.Name));
    }
}
