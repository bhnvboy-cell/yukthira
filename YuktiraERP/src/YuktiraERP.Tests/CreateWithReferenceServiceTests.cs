using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class CreateWithReferenceServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task GoodsReceiptFromPo_CopiesOpenItems_UpdatesReceivedQty_AndLinks()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var po = new PurchaseOrderEntity { TenantId = tenantId, PoNumber = "PO-1", VendorName = "ACME", TotalAmount = 300m, Status = "Approved" };
        db.PurchaseOrders.Add(po);
        await db.SaveChangesAsync();
        db.PurchaseOrderItems.AddRange(
            new PurchaseOrderItemEntity { TenantId = tenantId, PurchaseOrderId = po.Id, LineNumber = 1, MaterialName = "A", Quantity = 10, UnitPrice = 10, TotalPrice = 100 },
            new PurchaseOrderItemEntity { TenantId = tenantId, PurchaseOrderId = po.Id, LineNumber = 2, MaterialName = "B", Quantity = 20, UnitPrice = 10, ReceivedQty = 20, TotalPrice = 200 });
        await db.SaveChangesAsync();

        var svc = new CreateWithReferenceService(db, new NumberRangeService(db));
        var result = await svc.CreateGoodsReceiptFromPoAsync(tenantId, po.Id, "alice");

        Assert.True(result.Success, string.Join("; ", result.Messages));
        var gr = await db.GoodsReceipts.SingleAsync();
        Assert.Equal("10", gr.QtyReceived); // only the open item
        Assert.Equal("Received", (await db.PurchaseOrderItems.FirstAsync(i => i.LineNumber == 1)).Status);
        Assert.Equal("Received", (await db.PurchaseOrders.FindAsync(po.Id))!.Status);

        var link = await db.DocumentReferences.SingleAsync();
        Assert.Equal("PO", link.SourceDocType);
        Assert.Equal("GR", link.TargetDocType);
    }

    [Fact]
    public async Task GoodsReceiptFromPo_NoOpenItems_Fails()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var po = new PurchaseOrderEntity { TenantId = tenantId, PoNumber = "PO-2", Status = "Received" };
        db.PurchaseOrders.Add(po);
        await db.SaveChangesAsync();
        db.PurchaseOrderItems.Add(new PurchaseOrderItemEntity { TenantId = tenantId, PurchaseOrderId = po.Id, Quantity = 5, ReceivedQty = 5 });
        await db.SaveChangesAsync();

        var svc = new CreateWithReferenceService(db, new NumberRangeService(db));
        var result = await svc.CreateGoodsReceiptFromPoAsync(tenantId, po.Id, "alice");

        Assert.False(result.Success);
        Assert.Contains("no open items", result.Messages[0]);
        Assert.Empty(await db.GoodsReceipts.ToListAsync());
    }

    [Fact]
    public async Task GoodsReceiptFromPo_ForeignTenant_IsRejected()
    {
        using var db = CreateDb();
        var po = new PurchaseOrderEntity { TenantId = Guid.NewGuid(), PoNumber = "PO-3" };
        db.PurchaseOrders.Add(po);
        await db.SaveChangesAsync();

        var svc = new CreateWithReferenceService(db, new NumberRangeService(db));
        var result = await svc.CreateGoodsReceiptFromPoAsync(Guid.NewGuid(), po.Id, "alice");

        Assert.False(result.Success);
        Assert.Contains("not found", result.Messages[0]);
    }

    [Fact]
    public async Task PurchaseOrderFromPr_CopiesItems_AndConvertsPr()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var pr = new PurchaseRequisitionEntity { TenantId = tenantId, PrNumber = "PR-1", Status = "Approved" };
        db.PurchaseRequisitions.Add(pr);
        await db.SaveChangesAsync();
        db.PurchaseRequisitionItems.AddRange(
            new PurchaseRequisitionItemEntity { TenantId = tenantId, PurchaseRequisitionId = pr.Id, LineNumber = 1, MaterialName = "A", Quantity = 3, UnitPrice = 10, TotalPrice = 30 },
            new PurchaseRequisitionItemEntity { TenantId = tenantId, PurchaseRequisitionId = pr.Id, LineNumber = 2, MaterialName = "B", Quantity = 2, UnitPrice = 5, TotalPrice = 10 });
        await db.SaveChangesAsync();

        var svc = new CreateWithReferenceService(db, new NumberRangeService(db));
        var result = await svc.CreatePurchaseOrderFromPrAsync(tenantId, pr.Id, "alice");

        Assert.True(result.Success, string.Join("; ", result.Messages));
        var po = await db.PurchaseOrders.SingleAsync();
        Assert.Equal(40m, po.TotalAmount);
        Assert.Equal(2, await db.PurchaseOrderItems.CountAsync());
        Assert.Equal("Converted", (await db.PurchaseRequisitions.FindAsync(pr.Id))!.Status);
        Assert.All(await db.PurchaseRequisitionItems.ToListAsync(), i => Assert.Equal("CONVERTED", i.Status));
        Assert.Single(await db.DocumentReferences.ToListAsync());
    }

    [Fact]
    public async Task PurchaseOrderFromPr_AlreadyConverted_Fails()
    {
        using var db = CreateDb();
        var tenantId = Guid.NewGuid();
        var pr = new PurchaseRequisitionEntity { TenantId = tenantId, PrNumber = "PR-2" };
        db.PurchaseRequisitions.Add(pr);
        await db.SaveChangesAsync();

        var svc = new CreateWithReferenceService(db, new NumberRangeService(db));
        var result = await svc.CreatePurchaseOrderFromPrAsync(tenantId, pr.Id, "alice");

        Assert.False(result.Success);
        Assert.Empty(await db.PurchaseOrders.ToListAsync());
    }
}
