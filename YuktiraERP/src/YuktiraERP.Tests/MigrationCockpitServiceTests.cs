using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class MigrationCockpitServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static MigrationCockpitService CreateService(YuktiraDbContext db) =>
        new(db, new ExcelPasteService());

    private const string Csv = "Material,Description,Unit,Value\nMAT-MIG-1,Widget A,EA,100\nMAT-MIG-2,Widget B,KG,250\n";

    private static Dictionary<string, string> Mapping() => new()
    {
        ["Code"] = "Material",
        ["Name"] = "Description",
        ["UOM"] = "Unit",
        ["Price"] = "Value"
    };

    [Fact]
    public async Task Stage_ValidatesRows_AndComputesTotals()
    {
        using var db = CreateDb();
        var load = await CreateService(db).StageAsync(Guid.NewGuid(), "MaterialMaster", "m.csv", Csv, Mapping(), "alice");

        Assert.Equal(2, load.StagedRows);
        Assert.Equal(2, load.ValidRows);
        Assert.Equal(0, load.ErrorRows);
        Assert.Equal(350m, load.TotalSourceValue);
        Assert.Equal("Staged", load.Status);
    }

    [Fact]
    public async Task Stage_RowWithBadNumber_IsAnError()
    {
        using var db = CreateDb();
        var csv = "Material,Description,Unit,Value\nMAT-1,Widget,EA,not-a-number\n";
        var load = await CreateService(db).StageAsync(Guid.NewGuid(), "MaterialMaster", "m.csv", csv, Mapping(), "alice");

        Assert.Equal(1, load.ErrorRows);
        Assert.Equal(0, load.ValidRows);
    }

    [Fact]
    public async Task Stage_RequiresMappedRequiredField()
    {
        using var db = CreateDb();
        var mapping = Mapping();
        mapping.Remove("Code");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            CreateService(db).StageAsync(Guid.NewGuid(), "MaterialMaster", "m.csv", Csv, mapping, "alice"));
    }

    [Fact]
    public async Task Stage_RejectsUnsupportedField()
    {
        using var db = CreateDb();
        var mapping = Mapping();
        mapping["Stock"] = "Value";

        await Assert.ThrowsAsync<ArgumentException>(() =>
            CreateService(db).StageAsync(Guid.NewGuid(), "MaterialMaster", "m.csv", Csv, mapping, "alice"));
    }

    [Fact]
    public async Task DryRun_CountsInserts_AndProjectsTotal()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var svc = CreateService(db);
        var load = await svc.StageAsync(tenantId, "MaterialMaster", "m.csv", Csv, Mapping(), "alice");

        var rec = await svc.DryRunAsync(tenantId, load.Id);

        Assert.Equal(2, rec.Inserts);
        Assert.Equal(0, rec.Updates);
        Assert.Equal(350m, rec.SourceValue);
        Assert.Equal(350m, rec.ProjectedValue);
        Assert.True(rec.IsBalanced);
        Assert.Empty(await db.MaterialMasters.ToListAsync()); // dry run writes nothing
    }

    [Fact]
    public async Task DryRun_DetectsUpdates_AgainstExistingRows()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.MaterialMasters.Add(new MaterialMasterEntity { TenantId = tenantId, Code = "MAT-MIG-1", Name = "Old", Price = 50m });
        await db.SaveChangesAsync();
        var svc = CreateService(db);
        var load = await svc.StageAsync(tenantId, "MaterialMaster", "m.csv", Csv, Mapping(), "alice");

        var rec = await svc.DryRunAsync(tenantId, load.Id);

        Assert.Equal(1, rec.Inserts);
        Assert.Equal(1, rec.Updates);
        Assert.Equal(50m, rec.ExistingValue);
        Assert.Equal(350m, rec.ProjectedValue); // 0 current other + 350 staged? current total 50 - existing 50 + source 350 = 350
    }

    [Fact]
    public async Task Commit_Upserts_AndReconciles()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var svc = CreateService(db);
        var load = await svc.StageAsync(tenantId, "MaterialMaster", "m.csv", Csv, Mapping(), "alice");

        var result = await svc.CommitAsync(tenantId, load.Id, "alice");

        Assert.True(result.Success);
        Assert.Equal("Committed", result.Status);
        Assert.True(result.Reconciliation.IsBalanced);
        var materials = await db.MaterialMasters.ToListAsync();
        Assert.Equal(2, materials.Count);
        Assert.Equal(350m, materials.Sum(m => m.Price));
        Assert.Equal("Widget A", materials.Single(m => m.Code == "MAT-MIG-1").Name);
    }

    [Fact]
    public async Task Commit_IsIdempotent()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var svc = CreateService(db);
        var load = await svc.StageAsync(tenantId, "MaterialMaster", "m.csv", Csv, Mapping(), "alice");

        await svc.CommitAsync(tenantId, load.Id, "alice");
        await svc.CommitAsync(tenantId, load.Id, "alice");

        Assert.Equal(2, await db.MaterialMasters.CountAsync());
    }

    [Fact]
    public async Task Rollback_RemovesCreated_AndRestoresUpdated()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        db.MaterialMasters.Add(new MaterialMasterEntity { TenantId = tenantId, Code = "MAT-MIG-2", Name = "Original", Price = 250m });
        await db.SaveChangesAsync();
        var svc = CreateService(db);
        var load = await svc.StageAsync(tenantId, "MaterialMaster", "m.csv", Csv, Mapping(), "alice");
        await svc.CommitAsync(tenantId, load.Id, "alice");

        await svc.RollbackAsync(tenantId, load.Id, "alice");

        var materials = await db.MaterialMasters.ToListAsync();
        Assert.Single(materials); // MAT-MIG-1 removed
        Assert.Equal("MAT-MIG-2", materials[0].Code);
        Assert.Equal("Original", materials[0].Name); // restored
        Assert.Equal("RolledBack", (await svc.GetLoadAsync(tenantId, load.Id))!.Status);
    }

    [Fact]
    public async Task Rollback_BeforeCommit_Throws()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var svc = CreateService(db);
        var load = await svc.StageAsync(tenantId, "MaterialMaster", "m.csv", Csv, Mapping(), "alice");

        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.RollbackAsync(tenantId, load.Id, "alice"));
    }

    [Fact]
    public async Task Loads_AreTenantIsolated()
    {
        using var db = CreateDb();
        var svc = CreateService(db);
        var load = await svc.StageAsync(Guid.NewGuid(), "MaterialMaster", "m.csv", Csv, Mapping(), "alice");

        Assert.Null(await svc.GetLoadAsync(Guid.NewGuid(), load.Id));
    }
}
