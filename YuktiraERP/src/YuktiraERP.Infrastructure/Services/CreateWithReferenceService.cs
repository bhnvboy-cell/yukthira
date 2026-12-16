using System.Globalization;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Domain.Common;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class CreateWithReferenceService : ICreateWithReferenceService
{
    private readonly YuktiraDbContext _db;
    private readonly INumberRangeService _numberRange;

    public CreateWithReferenceService(YuktiraDbContext db, INumberRangeService numberRange)
    {
        _db = db;
        _numberRange = numberRange;
    }

    public async Task<CreateWithReferenceResult> CreateGoodsReceiptFromPoAsync(Guid tenantId, Guid purchaseOrderId,
        string actor, CancellationToken ct = default)
    {
        var po = await _db.PurchaseOrders.FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Id == purchaseOrderId, ct);
        if (po == null) return new(false, "", new List<string> { "Purchase order not found." });

        var items = await _db.PurchaseOrderItems
            .Where(i => i.PurchaseOrderId == po.Id && i.ReceivedQty < i.Quantity)
            .ToListAsync(ct);
        if (items.Count == 0)
            return new(false, "", new List<string> { $"Purchase order {po.PoNumber} has no open items." });

        var grnNumber = await _numberRange.GetNextNumberAsync(tenantId, "MM", "GR", DateTime.UtcNow.Year);
        var openQty = items.Sum(i => i.Quantity - i.ReceivedQty);

        var gr = new GoodsReceiptEntity
        {
            TenantId = tenantId,
            GrnNumber = grnNumber,
            Date = DateTime.UtcNow,
            PoNumber = po.PoNumber,
            MaterialName = items[0].MaterialName,
            QtyReceived = openQty.ToString(CultureInfo.InvariantCulture),
            QtyAccepted = "",
            Status = "Posted"
        };
        _db.GoodsReceipts.Add(gr);
        await _db.SaveChangesAsync(ct);

        foreach (var item in items)
        {
            item.ReceivedQty = item.Quantity;
            item.Status = "Received";
        }
        await _db.SaveChangesAsync(ct);

        var allItems = await _db.PurchaseOrderItems.CountAsync(i => i.PurchaseOrderId == po.Id, ct);
        var receivedItems = await _db.PurchaseOrderItems
            .CountAsync(i => i.PurchaseOrderId == po.Id && i.ReceivedQty >= i.Quantity, ct);
        po.Status = receivedItems >= allItems ? "Received" : "PartiallyReceived";

        _db.DocumentReferences.Add(new DocumentReference
        {
            SourceDocType = "PO", SourceDocId = po.Id,
            TargetDocType = "GR", TargetDocId = gr.Id,
            LinkType = DocumentFlowType.Successor
        });
        await _db.SaveChangesAsync(ct);

        return new(true, grnNumber, new List<string>
        {
            $"Goods receipt {grnNumber} created from {po.PoNumber} ({items.Count} item(s), {openQty} open qty) by {actor}."
        });
    }

    public async Task<CreateWithReferenceResult> CreatePurchaseOrderFromPrAsync(Guid tenantId,
        Guid purchaseRequisitionId, string actor, CancellationToken ct = default)
    {
        var pr = await _db.PurchaseRequisitions
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Id == purchaseRequisitionId, ct);
        if (pr == null) return new(false, "", new List<string> { "Purchase requisition not found." });

        var items = await _db.PurchaseRequisitionItems
            .Where(i => i.PurchaseRequisitionId == pr.Id && i.Status != "CONVERTED")
            .ToListAsync(ct);
        if (items.Count == 0)
            return new(false, "", new List<string> { $"Purchase requisition {pr.PrNumber} has no open items." });

        var poNumber = await _numberRange.GetNextNumberAsync(tenantId, "MM", "PO", DateTime.UtcNow.Year);
        var total = items.Sum(i => i.TotalPrice);
        var po = new PurchaseOrderEntity
        {
            TenantId = tenantId,
            PoNumber = poNumber,
            Date = DateTime.UtcNow,
            ItemName = items[0].MaterialName,
            Quantity = items.Sum(i => i.Quantity).ToString(CultureInfo.InvariantCulture),
            Amount = total,
            TotalAmount = total,
            ItemCount = items.Count,
            Status = "Approved"
        };
        _db.PurchaseOrders.Add(po);
        await _db.SaveChangesAsync(ct);

        var line = 1;
        foreach (var item in items)
        {
            _db.PurchaseOrderItems.Add(new PurchaseOrderItemEntity
            {
                TenantId = tenantId,
                PurchaseOrderId = po.Id,
                LineNumber = line++,
                MaterialName = item.MaterialName,
                MaterialCode = item.MaterialCode,
                Quantity = item.Quantity,
                UOM = item.UOM,
                UnitPrice = item.UnitPrice,
                TotalPrice = item.TotalPrice,
                Plant = item.Plant,
                StorageLocation = item.StorageLocation,
                Status = "OPEN"
            });
            item.Status = "CONVERTED";
        }
        pr.Status = "Converted";
        pr.ConvertedPoNumber = poNumber;

        _db.DocumentReferences.Add(new DocumentReference
        {
            SourceDocType = "PR", SourceDocId = pr.Id,
            TargetDocType = "PO", TargetDocId = po.Id,
            LinkType = DocumentFlowType.Successor
        });
        await _db.SaveChangesAsync(ct);

        return new(true, poNumber, new List<string>
        {
            $"Purchase order {poNumber} created from {pr.PrNumber} ({items.Count} item(s), total {total}) by {actor}."
        });
    }
}
