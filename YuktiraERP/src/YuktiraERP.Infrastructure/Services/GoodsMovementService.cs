using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public interface IGoodsMovementService
{
    Task<GoodsMovementResult> PostGoodsIssueAsync(string materialName, decimal quantity, string reason, string reference, string movementType, string userId);
    Task<GoodsMovementResult> PostGoodsReceiptAsync(string materialName, decimal quantity, string batchNo, string storageLocation, string reference, string userId);
    Task<GoodsMovementResult> PostTransferAsync(string materialName, decimal quantity, string fromLocation, string toLocation, string userId);
    Task<List<StockMovementEntity>> GetMaterialHistoryAsync(string materialName, int days = 30);
    Task<BackflushResult> ExecuteBackflushAsync(Guid productionOrderId, string userId);
}

public class BackflushResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public int ComponentsPosted { get; set; }
    public List<GoodsMovementResult> Movements { get; set; } = new();
}

public class GoodsMovementService : IGoodsMovementService
{
    private readonly YuktiraDbContext _db;
    private readonly YuktiraERP.Core.Interfaces.IMovementTypeEngineService? _mvtEngine;

    public GoodsMovementService(YuktiraDbContext db)
    {
        _db = db;
        _mvtEngine = null;
    }

    public GoodsMovementService(YuktiraDbContext db, YuktiraERP.Core.Interfaces.IMovementTypeEngineService mvtEngine)
    {
        _db = db;
        _mvtEngine = mvtEngine;
    }

    public async Task<GoodsMovementResult> PostGoodsIssueAsync(string materialName, decimal quantity, string reason, string reference, string movementType, string userId)
    {
        var material = await _db.MaterialMasters.FirstOrDefaultAsync(m => m.Name == materialName)
            ?? throw new InvalidOperationException($"Material {materialName} not found");

        var ledger = new StockLedgerService(_db);
        var matCode = string.IsNullOrWhiteSpace(material.Code) ? material.Name : material.Code;
        var ledgerOnHand = await ledger.GetOnHandAsync(Guid.Empty, matCode);
        var available = ledgerOnHand > 0 ? ledgerOnHand : material.Stock;

        if (_mvtEngine != null && int.TryParse(movementType, out var mvtNum))
        {
            var tenantId = material.Id != Guid.Empty ? Guid.Empty : Guid.Empty;
            var mvtConfig = await _mvtEngine.GetMovementTypeAsync(mvtNum, tenantId);
            if (mvtConfig != null)
            {
                if (!mvtConfig.IsActive)
                    throw new InvalidOperationException($"Movement type {mvtNum} is inactive");

                if (!mvtConfig.AllowsNegativeStock && available < quantity)
                    throw new InvalidOperationException($"Insufficient stock for {materialName}. Available: {available}, Requested: {quantity}");

                if (mvtConfig.RequiresReference && string.IsNullOrEmpty(reference))
                    throw new InvalidOperationException($"Movement type {mvtNum} requires a reference document");
            }
        }
        else
        {
            if (available < quantity)
                throw new InvalidOperationException($"Insufficient stock for {materialName}. Available: {available}, Requested: {quantity}");
        }

        // D1/H3: post goods issue through canonical append-only StockLedgerService (no direct material.Stock/StockItems mutation).
        var docNo = $"GI-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString()[..6]}";
        var posted = await ledger.PostMovementWithDeltaAsync(new YuktiraERP.Core.Interfaces.StockMovementRequest {
            TenantId = Guid.Empty,
            DocumentNumber = docNo,
            MovementNumber = "GI-1",
            MaterialCode = matCode,
            MaterialName = materialName,
            MovementType = movementType,
            Quantity = quantity,
            UOM = material.UOM,
            UnitPrice = material.Price,
            Reference = reference,
            PostedBy = userId
        }, -quantity);

        return new GoodsMovementResult
        {
            Success = true,
            Message = $"Goods issue posted for {quantity} {materialName}",
            MovementId = posted.MovementId,
            QuantityPosted = quantity
        };
    }

    public async Task<GoodsMovementResult> PostGoodsReceiptAsync(string materialName, decimal quantity, string batchNo, string storageLocation, string reference, string userId)
    {
        var material = await _db.MaterialMasters.FirstOrDefaultAsync(m => m.Name == materialName)
            ?? throw new InvalidOperationException($"Material {materialName} not found");

        if (!string.IsNullOrWhiteSpace(batchNo))
        {
            var existingBatch = await _db.Batches.FirstOrDefaultAsync(b => b.BatchNumber == batchNo && b.MaterialName == materialName);
            if (existingBatch != null)
            {
                existingBatch.Quantity += quantity;
                existingBatch.UpdatedAt = DateTime.UtcNow;
            }
            else
            {
                _db.Batches.Add(new BatchEntity
                {
                    BatchNumber = batchNo,
                    MaterialId = material.Id,
                    MaterialName = materialName,
                    ManufacturingDate = DateTime.UtcNow,
                    Status = "ACTIVE",
                    Quantity = quantity,
                    UnitOfMeasure = material.UOM,
                    StorageLocationName = storageLocation
                });
            }
        }

        // D1/H3: post goods receipt through canonical append-only StockLedgerService (no direct material.Stock/StockItems mutation).
        var ledger = new StockLedgerService(_db);
        var matCode = string.IsNullOrWhiteSpace(material.Code) ? material.Name : material.Code;
        var docNo = $"GR-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString()[..6]}";
        var posted = await ledger.PostMovementWithDeltaAsync(new YuktiraERP.Core.Interfaces.StockMovementRequest {
            TenantId = Guid.Empty,
            DocumentNumber = docNo,
            MovementNumber = "GR-1",
            MaterialCode = matCode,
            MaterialName = materialName,
            MovementType = "101",
            Quantity = quantity,
            StorageLocation = string.IsNullOrWhiteSpace(storageLocation) ? "0001" : storageLocation,
            BatchNumber = batchNo ?? "",
            UOM = material.UOM,
            UnitPrice = material.Price,
            Reference = reference,
            PostedBy = userId
        }, quantity);

        return new GoodsMovementResult
        {
            Success = true,
            Message = $"Goods receipt posted for {quantity} {materialName}",
            MovementId = posted.MovementId,
            QuantityPosted = quantity
        };
    }

    public async Task<GoodsMovementResult> PostTransferAsync(string materialName, decimal quantity, string fromLocation, string toLocation, string userId)
    {
        var material = await _db.MaterialMasters.FirstOrDefaultAsync(m => m.Name == materialName)
            ?? throw new InvalidOperationException($"Material {materialName} not found");

        var ledger = new StockLedgerService(_db);
        var matCode = string.IsNullOrWhiteSpace(material.Code) ? material.Name : material.Code;
        var ledgerOnHand = await ledger.GetOnHandAsync(Guid.Empty, matCode);
        var available = ledgerOnHand > 0 ? ledgerOnHand : material.Stock;

        if (available < quantity)
            throw new InvalidOperationException($"Insufficient stock for transfer of {materialName}");

        var docNo = $"TRF-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid().ToString()[..6]}";
        var refText = $"Transfer from {fromLocation} to {toLocation}";

        var issueResult = await ledger.PostMovementWithDeltaAsync(new YuktiraERP.Core.Interfaces.StockMovementRequest {
            TenantId = Guid.Empty,
            DocumentNumber = docNo,
            MovementNumber = "311-OUT",
            MaterialCode = matCode,
            MaterialName = materialName,
            MovementType = "311",
            Quantity = quantity,
            StorageLocation = fromLocation,
            UOM = material.UOM,
            UnitPrice = material.Price,
            Reference = refText,
            PostedBy = userId
        }, -quantity);

        await ledger.PostMovementWithDeltaAsync(new YuktiraERP.Core.Interfaces.StockMovementRequest {
            TenantId = Guid.Empty,
            DocumentNumber = docNo,
            MovementNumber = "311-IN",
            MaterialCode = matCode,
            MaterialName = materialName,
            MovementType = "311",
            Quantity = quantity,
            StorageLocation = toLocation,
            UOM = material.UOM,
            UnitPrice = material.Price,
            Reference = refText,
            PostedBy = userId
        }, quantity);

        var issueMovement = new { Id = issueResult.MovementId };

        return new GoodsMovementResult
        {
            Success = true,
            Message = $"Transfer posted: {quantity} {materialName} from {fromLocation} to {toLocation}",
            MovementId = issueMovement.Id,
            QuantityPosted = quantity
        };
    }

    public async Task<List<StockMovementEntity>> GetMaterialHistoryAsync(string materialName, int days = 30)
    {
        var cutoff = DateTime.UtcNow.AddDays(-days);
        return await _db.StockMovements
            .Where(m => m.MaterialName == materialName && m.CreatedAt >= cutoff)
            .OrderByDescending(m => m.CreatedAt)
            .ToListAsync();
    }

    public async Task<BackflushResult> ExecuteBackflushAsync(Guid productionOrderId, string userId)
    {
        var order = await _db.ProductionOrders.FindAsync(productionOrderId)
            ?? throw new InvalidOperationException("Production order not found");

        var components = await _db.BillOfMaterials
            .Where(b => b.ProductName == order.ProductName && b.Status == "Active")
            .ToListAsync();

        var result = new BackflushResult();

        foreach (var comp in components)
        {
            var componentQty = order.Quantity * comp.Quantity;
            try
            {
                var movement = await PostGoodsIssueAsync(
                    comp.ComponentName, componentQty,
                    "BACKFLUSH", order.OrderNumber, "GI", userId);
                result.Movements.Add(movement);
                result.ComponentsPosted++;
            }
            catch (InvalidOperationException ex)
            {
                result.Movements.Add(new GoodsMovementResult
                {
                    Success = false,
                    Message = ex.Message
                });
            }
        }

        result.Success = result.ComponentsPosted == components.Count;
        result.Message = result.Success
            ? $"Backflush completed: {result.ComponentsPosted} components issued"
            : $"Backflush partial: {result.ComponentsPosted}/{components.Count} components issued";

        return result;
    }
}
