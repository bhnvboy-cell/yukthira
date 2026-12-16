using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class SelectionVariantServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task SaveThenGet_RoundTripsFilter()
    {
        using var db = CreateDb();
        var svc = new SelectionVariantService(db);
        var tenantId = Guid.NewGuid();

        var id = await svc.SaveAsync(tenantId, "alice", "CLERK", "QA32", "My open lots", "{\"status\":\"InInspection\"}");
        var variant = await svc.GetAsync(tenantId, "alice", "CLERK", "QA32", "My open lots");

        Assert.NotNull(variant);
        Assert.Equal(id, variant!.Id);
        Assert.Contains("InInspection", variant.FilterJson);
    }

    [Fact]
    public async Task Save_SameNameTwice_Upserts()
    {
        using var db = CreateDb();
        var svc = new SelectionVariantService(db);
        var tenantId = Guid.NewGuid();

        var id1 = await svc.SaveAsync(tenantId, "alice", "CLERK", "QA32", "v", "{\"a\":1}");
        var id2 = await svc.SaveAsync(tenantId, "alice", "CLERK", "QA32", "v", "{\"a\":2}");

        Assert.Equal(id1, id2);
        Assert.Single(await db.SelectionVariants.ToListAsync());
        Assert.Contains("\"a\":2", (await svc.GetAsync(tenantId, "alice", "CLERK", "QA32", "v"))!.FilterJson);
    }

    [Fact]
    public async Task SharedVariant_IsVisibleToRole_ButNotToOtherRoles()
    {
        using var db = CreateDb();
        var svc = new SelectionVariantService(db);
        var tenantId = Guid.NewGuid();
        await svc.SaveAsync(tenantId, "admin", "CLERK", "QA32", "Team view", "{}", shared: true);

        Assert.Single(await svc.ListAsync(tenantId, "bob", "CLERK", "QA32"));
        Assert.Empty(await svc.ListAsync(tenantId, "bob", "MANAGER", "QA32"));
        Assert.NotNull(await svc.GetAsync(tenantId, "bob", "CLERK", "QA32", "Team view"));
    }

    [Fact]
    public async Task OwnVariant_TakesPrecedenceOverShared()
    {
        using var db = CreateDb();
        var svc = new SelectionVariantService(db);
        var tenantId = Guid.NewGuid();
        await svc.SaveAsync(tenantId, "admin", "CLERK", "QA32", "v", "{\"src\":\"shared\"}", shared: true);
        await svc.SaveAsync(tenantId, "bob", "CLERK", "QA32", "v", "{\"src\":\"own\"}");

        var found = await svc.GetAsync(tenantId, "bob", "CLERK", "QA32", "v");
        Assert.Contains("own", found!.FilterJson);
    }

    [Fact]
    public async Task Delete_OnlyByOwner()
    {
        using var db = CreateDb();
        var svc = new SelectionVariantService(db);
        var tenantId = Guid.NewGuid();
        var id = await svc.SaveAsync(tenantId, "alice", "CLERK", "QA32", "v", "{}");

        Assert.False(await svc.DeleteAsync(tenantId, "bob", id));
        Assert.True(await svc.DeleteAsync(tenantId, "alice", id));
        Assert.Null(await svc.GetAsync(tenantId, "alice", "CLERK", "QA32", "v"));
    }

    [Fact]
    public async Task Variants_AreTenantIsolated()
    {
        using var db = CreateDb();
        var svc = new SelectionVariantService(db);
        await svc.SaveAsync(Guid.NewGuid(), "alice", "CLERK", "QA32", "v", "{}");

        Assert.Empty(await svc.ListAsync(Guid.NewGuid(), "alice", "CLERK", "QA32"));
    }

    [Fact]
    public async Task List_IsFilteredByTCode()
    {
        using var db = CreateDb();
        var svc = new SelectionVariantService(db);
        var tenantId = Guid.NewGuid();
        await svc.SaveAsync(tenantId, "alice", "CLERK", "QA32", "a", "{}");
        await svc.SaveAsync(tenantId, "alice", "CLERK", "MMBE", "b", "{}");

        Assert.Single(await svc.ListAsync(tenantId, "alice", "CLERK", "QA32"));
    }
}
