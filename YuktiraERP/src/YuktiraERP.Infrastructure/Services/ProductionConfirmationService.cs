using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class ProductionConfirmationService : IProductionConfirmationService
{
    private readonly YuktiraDbContext _db;
    private readonly IStockLedgerService _stock;
    private readonly IUniversalJournalService _journal;
    private readonly IAccountDeterminationService _determination;

    public ProductionConfirmationService(YuktiraDbContext db, IStockLedgerService stock,
        IUniversalJournalService journal, IAccountDeterminationService determination)
    {
        _db = db;
        _stock = stock;
        _journal = journal;
        _determination = determination;
    }

    public async Task<ConfirmationResult> PostConfirmationAsync(Guid tenantId, Guid productionOrderId,
        decimal yieldQuantity, decimal scrapQuantity, string actor, string? confirmationNumber = null,
        CancellationToken ct = default)
    {
        var messages = new List<string>();
        var order = await _db.ProductionOrders
            .FirstOrDefaultAsync(o => o.TenantId == tenantId && o.Id == productionOrderId, ct);
        if (order == null)
            return new(false, false, "", 0, 0, "", new List<string> { "Production order not found." });
        if (yieldQuantity <= 0)
            return new(false, false, "", 0, 0, "", new List<string> { "Yield quantity must be positive." });

        var confirmationNumberToUse = string.IsNullOrWhiteSpace(confirmationNumber)
            ? $"CONF-{order.OrderNumber}-{(await _db.OrderConfirmations.CountAsync(c => c.TenantId == tenantId && c.ProductionOrderNumber == order.OrderNumber, ct) + 1):D3}"
            : confirmationNumber.Trim();

        var existing = await _db.OrderConfirmations
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.ConfirmationNumber == confirmationNumberToUse, ct);
        if (existing != null)
            return new(true, true, confirmationNumberToUse, 0, 0, "",
                new List<string> { $"Confirmation {confirmationNumberToUse} already posted (idempotent)." });

        var components = await _db.BillOfMaterials
            .Where(b => b.TenantId == tenantId && b.MaterialCode == order.MaterialCode &&
                        b.Status == "Active" && b.BOMUsage == "Production")
            .ToListAsync(ct);
        if (components.Count == 0)
            return new(false, false, confirmationNumberToUse, 0, 0, "",
                new List<string> { $"No active BOM components for material {order.MaterialCode}." });

        var useTransaction = _db.Database.IsRelational();
        var tx = useTransaction ? await _db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            var now = DateTime.UtcNow;
            var line = 0;
            decimal consumptionValue = 0m;

            foreach (var component in components)
            {
                var baseQty = component.BaseQuantity > 0 ? component.BaseQuantity : 1m;
                var qty = component.Quantity / baseQty * yieldQuantity * (1 + component.ComponentScrap / 100m);
                if (qty <= 0) continue;

                var price = await _db.MaterialMasters
                    .Where(m => m.TenantId == tenantId && m.Code == component.ComponentCode)
                    .Select(m => m.Price)
                    .FirstOrDefaultAsync(ct);

                await _stock.PostMovementAsync(new StockMovementRequest
                {
                    TenantId = tenantId,
                    MaterialCode = component.ComponentCode,
                    MaterialName = component.ComponentName,
                    MovementType = "261",
                    Quantity = qty,
                    UOM = component.UOM,
                    Plant = order.Plant,
                    StorageLocation = order.StorageLocation,
                    UnitPrice = price,
                    DocumentNumber = confirmationNumberToUse,
                    MovementNumber = $"C{++line}",
                    Reference = order.OrderNumber,
                    PostedBy = actor
                }, ct);

                consumptionValue += qty * price;
            }

            var productPrice = order.Quantity > 0 && order.PlannedCost > 0
                ? order.PlannedCost / order.Quantity
                : await _db.MaterialMasters
                    .Where(m => m.TenantId == tenantId && m.Code == order.MaterialCode)
                    .Select(m => m.Price)
                    .FirstOrDefaultAsync(ct);
            var productValue = yieldQuantity * productPrice;

            await _stock.PostMovementAsync(new StockMovementRequest
            {
                TenantId = tenantId,
                MaterialCode = order.MaterialCode,
                MaterialName = order.ProductName,
                MovementType = "101",
                Quantity = yieldQuantity,
                UOM = order.BaseUOM,
                Plant = order.Plant,
                StorageLocation = order.StorageLocation,
                BatchNumber = order.BatchNo ?? "",
                UnitPrice = productPrice,
                DocumentNumber = confirmationNumberToUse,
                MovementNumber = $"P{++line}",
                Reference = order.OrderNumber,
                PostedBy = actor
            }, ct);

            var fgAccount = await _determination.ResolveAccountAsync(tenantId, "FERT", "*", "1300");
            var rmAccount = await _determination.ResolveAccountAsync(tenantId, "BSX", "*", "1200");
            var varianceAccount = await _determination.ResolveAccountAsync(tenantId, "PRD", "*", "5000");

            var journalLines = new List<JournalLineItemRequest>
            {
                new() { GlAccount = fgAccount, DebitAmount = productValue, Currency = "INR", Description = "FG receipt" },
                new() { GlAccount = rmAccount, CreditAmount = consumptionValue, Currency = "INR", Description = "Component consumption" }
            };
            var variance = productValue - consumptionValue;
            if (variance > 0)
                journalLines.Add(new() { GlAccount = varianceAccount, CreditAmount = variance, Currency = "INR", Description = "Production variance" });
            else if (variance < 0)
                journalLines.Add(new() { GlAccount = varianceAccount, DebitAmount = -variance, Currency = "INR", Description = "Production variance" });

            var journal = await _journal.PostAsync(new JournalPostRequest
            {
                CompanyCode = "1000",
                FiscalYear = now.Year.ToString(),
                DocumentDate = now,
                PostingDate = now,
                DocumentType = "AF",
                Reference = order.OrderNumber,
                HeaderText = $"Production confirmation {confirmationNumberToUse}",
                LineItems = journalLines
            });
            if (!journal.Success)
                throw new InvalidOperationException($"Production journal failed: {journal.Message}");

            _db.OrderConfirmations.Add(new OrderConfirmationEntity
            {
                TenantId = tenantId,
                ConfirmationNumber = confirmationNumberToUse,
                ProductionOrderNumber = order.OrderNumber,
                YieldQuantity = yieldQuantity,
                ScrapQuantity = scrapQuantity,
                BackflushGoodsIssue = true,
                ConfirmedBy = actor,
                ConfirmationDate = now,
                Status = "Confirmed"
            });

            order.YieldQty += yieldQuantity;
            order.ScrapQty += scrapQuantity;
            order.ActualCost += consumptionValue;
            order.ConfirmedAt = now;
            order.ConfirmBy = actor;
            order.Status = order.YieldQty + order.ScrapQty >= order.Quantity ? "CONFIRMED" : "PARTIALLY_CONFIRMED";
            await _db.SaveChangesAsync(ct);

            if (tx != null) await tx.CommitAsync(ct);

            messages.Add($"Consumed {components.Count} component(s) worth {consumptionValue:F2}; received {yieldQuantity} {order.BaseUOM}.");
            return new(true, false, confirmationNumberToUse, consumptionValue, yieldQuantity,
                journal.DocumentNumber, messages);
        }
        catch (Exception ex)
        {
            if (tx != null) await tx.RollbackAsync(ct);
            return new(false, false, confirmationNumberToUse, 0, 0, "", new List<string> { ex.Message });
        }
        finally
        {
            if (tx != null) await tx.DisposeAsync();
        }
    }
}
