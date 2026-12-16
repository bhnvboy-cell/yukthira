using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class DocumentHistoryServiceTests
{
    private static YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static AuditLogEntity Log(Guid tenantId, string entity, string user, string description,
        string newValues = "", DateTime? at = null) => new()
    {
        TenantId = tenantId,
        EntityName = entity,
        UserName = user,
        ActionType = "UPDATE",
        Description = description,
        NewValues = newValues,
        Timestamp = at ?? DateTime.UtcNow
    };

    [Fact]
    public async Task ReturnsEntriesMentioningTheDocument_NewestFirst()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var docId = Guid.NewGuid();
        db.AuditLogs.AddRange(
            Log(tenantId, "InspectionLot", "alice", $"Updated lot {docId}", at: DateTime.UtcNow.AddMinutes(-10)),
            Log(tenantId, "InspectionLot", "bob", "Changed status", newValues: $"{{\"Id\":\"{docId}\"}}"),
            Log(tenantId, "InspectionLot", "carol", "Unrelated lot", newValues: $"{{\"Id\":\"{Guid.NewGuid()}\"}}"));
        await db.SaveChangesAsync();

        var history = await new DocumentHistoryService(db).GetHistoryAsync(tenantId, "InspectionLot", docId);

        Assert.Equal(2, history.Count);
        Assert.Equal("bob", history[0].UserName);
        Assert.Equal("alice", history[1].UserName);
    }

    [Fact]
    public async Task FiltersByTenantAndEntityType()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var docId = Guid.NewGuid();
        db.AuditLogs.AddRange(
            Log(tenantId, "InspectionLot", "alice", $"lot {docId}"),
            Log(Guid.NewGuid(), "InspectionLot", "other-tenant", $"lot {docId}"),
            Log(tenantId, "PurchaseOrder", "alice", $"po {docId}"));
        await db.SaveChangesAsync();

        var history = await new DocumentHistoryService(db).GetHistoryAsync(tenantId, "InspectionLot", docId);

        Assert.Single(history);
        Assert.Equal("alice", history[0].UserName);
    }

    [Fact]
    public async Task RespectsTakeLimit()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var docId = Guid.NewGuid();
        for (var i = 0; i < 5; i++) db.AuditLogs.Add(Log(tenantId, "Lot", $"user{i}", $"lot {docId}"));
        await db.SaveChangesAsync();

        Assert.Equal(3, (await new DocumentHistoryService(db).GetHistoryAsync(tenantId, "Lot", docId, take: 3)).Count);
    }

    [Fact]
    public async Task EmptyDocumentType_ReturnsEmpty()
    {
        using var db = CreateDb();
        Assert.Empty(await new DocumentHistoryService(db).GetHistoryAsync(Guid.NewGuid(), "", Guid.NewGuid()));
    }
}
