using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

/// <summary>H3/D1: the legacy goods-movement service writes through the stock ledger.</summary>
public class InventoryMovementLedgerTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options);

    private static PostGoodsMovementRequestDto Receipt() => new()
    {
        MovementType = 101,
        HeaderText = "GR test",
        Reference = "PO-1",
        Lines = new()
        {
            new PostGoodsMovementLineDto
            {
                MaterialCode = "MAT-1", MaterialName = "Widget", Plant = "1000",
                StorageLocation = "0001", Quantity = 10m, UOM = "EA", UnitPrice = 5m
            }
        }
    };

    [Fact]
    public async Task GoodsReceipt_WritesMovementToLedger_AndReconciles()
    {
        using var db = CreateDb();
        var svc = new InventoryMovementService(db, new StockLedgerService(db));

        var result = await svc.PostGoodsReceiptAsync(Receipt(), Guid.NewGuid(), "tester");

        Assert.True(result.Success, string.Join("; ", result.Errors));
        Assert.Single(await db.StockMovements.ToListAsync());
        var reconciliation = await new StockLedgerService(db).ReconcileAsync(
            (await db.StockBalances.SingleAsync()).TenantId);
        Assert.True(reconciliation.IsConsistent);
    }

    [Fact]
    public async Task GoodsIssue_DecreasesThroughLedger()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var svc = new InventoryMovementService(db, new StockLedgerService(db));
        await svc.PostGoodsReceiptAsync(Receipt(), tenantId, "tester");

        var issue = await svc.PostGoodsIssueAsync(new PostGoodsMovementRequestDto
        {
            MovementType = 201,
            Lines = new()
            {
                new PostGoodsMovementLineDto
                {
                    MaterialCode = "MAT-1", MaterialName = "Widget", Plant = "1000",
                    StorageLocation = "0001", Quantity = 4m, UOM = "EA", UnitPrice = 5m
                }
            }
        }, tenantId, "tester");

        Assert.True(issue.Success, string.Join("; ", issue.Errors));
        var qty = await new StockLedgerService(db).GetOnHandAsync(tenantId, "MAT-1");
        Assert.Equal(6m, qty); // 10 received - 4 issued
    }
}
