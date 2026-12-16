using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using YuktiraERP.Core.Contracts.Qm;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.PluginSdk;

namespace YuktiraERP.Infrastructure.Services;

/// <summary>
/// MM goods receipt booked -> request a goods-receipt inspection lot (origin 01).
/// </summary>
public sealed class GoodsReceiptInspectionRequestedHandler : IDomainEventHandler<GoodsReceiptInspectionRequestedEvent>
{
    private readonly YuktiraDbContext _db;
    private readonly IQmLotCreationService _lots;
    private readonly ITenantContext _tenant;
    private readonly ILogger<GoodsReceiptInspectionRequestedHandler>? _logger;

    public GoodsReceiptInspectionRequestedHandler(
        YuktiraDbContext db,
        IQmLotCreationService lots,
        ITenantContext tenant,
        ILogger<GoodsReceiptInspectionRequestedHandler>? logger = null)
    {
        _db = db;
        _lots = lots;
        _tenant = tenant;
        _logger = logger;
    }

    public async Task HandleAsync(GoodsReceiptInspectionRequestedEvent evt, CancellationToken ct = default)
    {
        var tenantId = _tenant.TenantId;
        if (tenantId == Guid.Empty)
        {
            tenantId = await _db.GoodsReceipts
                .IgnoreQueryFilters()
                .Where(g => g.Id == evt.GrId)
                .Select(g => g.TenantId)
                .FirstOrDefaultAsync(ct);
        }

        if (tenantId == Guid.Empty)
        {
            _logger?.LogWarning("Skipping QM lot creation for GR {GrId}: tenant could not be resolved.", evt.GrId);
            return;
        }

        await _lots.CreateLotAsync(new QmLotCreateModel
        {
            OriginCode = QmOrigins.GoodsReceipt,
            SourceModule = "MM",
            SourceReferenceId = evt.GrId,
            SourceReferenceNumber = evt.PoNumber,
            MaterialId = evt.MaterialId,
            MaterialCode = evt.MaterialCode,
            MaterialName = evt.MaterialName,
            BatchNumber = evt.BatchNo,
            Plant = evt.PlantCode,
            LotQty = evt.Qty,
            Uom = evt.Uom,
            VendorOrCustomerId = evt.VendorId
        }, tenantId, ct);
    }
}

/// <summary>
/// PP order released -> in-process inspection lot (origin 03).
/// </summary>
public sealed class ProductionOrderReleasedHandler : IDomainEventHandler<ProductionOrderReleasedEvent>
{
    private readonly YuktiraDbContext _db;
    private readonly IQmLotCreationService _lots;
    private readonly ITenantContext _tenant;
    private readonly ILogger<ProductionOrderReleasedHandler>? _logger;

    public ProductionOrderReleasedHandler(
        YuktiraDbContext db,
        IQmLotCreationService lots,
        ITenantContext tenant,
        ILogger<ProductionOrderReleasedHandler>? logger = null)
    {
        _db = db;
        _lots = lots;
        _tenant = tenant;
        _logger = logger;
    }

    public async Task HandleAsync(ProductionOrderReleasedEvent evt, CancellationToken ct = default)
    {
        var tenantId = await ResolveTenantAsync(_db, _tenant.TenantId, evt.ProductionOrderId, ct);
        if (tenantId == Guid.Empty)
        {
            _logger?.LogWarning("Skipping in-process QM lot for order {OrderNumber}: tenant unresolved.", evt.OrderNumber);
            return;
        }

        await _lots.CreateLotAsync(new QmLotCreateModel
        {
            OriginCode = QmOrigins.InProcess,
            SourceModule = "PP",
            SourceReferenceId = evt.ProductionOrderId,
            SourceReferenceNumber = evt.OrderNumber,
            MaterialId = evt.MaterialId,
            MaterialCode = evt.MaterialCode,
            MaterialName = evt.MaterialName,
            BatchNumber = evt.BatchNo ?? "",
            Plant = evt.PlantCode,
            LotQty = evt.Qty,
            Uom = evt.Uom
        }, tenantId, ct);
    }

    internal static async Task<Guid> ResolveTenantAsync(YuktiraDbContext db, Guid contextTenant, Guid productionOrderId, CancellationToken ct)
    {
        if (contextTenant != Guid.Empty) return contextTenant;

        return await db.ProductionOrders
            .IgnoreQueryFilters()
            .Where(o => o.Id == productionOrderId)
            .Select(o => o.TenantId)
            .FirstOrDefaultAsync(ct);
    }
}

/// <summary>
/// PP goods receipt of finished output -> inspection after production (origin 04).
/// </summary>
public sealed class ProductionOutputInspectionRequestedHandler : IDomainEventHandler<ProductionOutputInspectionRequestedEvent>
{
    private readonly YuktiraDbContext _db;
    private readonly IQmLotCreationService _lots;
    private readonly ITenantContext _tenant;
    private readonly ILogger<ProductionOutputInspectionRequestedHandler>? _logger;

    public ProductionOutputInspectionRequestedHandler(
        YuktiraDbContext db,
        IQmLotCreationService lots,
        ITenantContext tenant,
        ILogger<ProductionOutputInspectionRequestedHandler>? logger = null)
    {
        _db = db;
        _lots = lots;
        _tenant = tenant;
        _logger = logger;
    }

    public async Task HandleAsync(ProductionOutputInspectionRequestedEvent evt, CancellationToken ct = default)
    {
        var tenantId = await ProductionOrderReleasedHandler.ResolveTenantAsync(
            _db, _tenant.TenantId, evt.ProductionOrderId, ct);
        if (tenantId == Guid.Empty)
        {
            _logger?.LogWarning("Skipping after-production QM lot for order {OrderNumber}: tenant unresolved.", evt.OrderNumber);
            return;
        }

        await _lots.CreateLotAsync(new QmLotCreateModel
        {
            OriginCode = QmOrigins.AfterProduction,
            SourceModule = "PP",
            SourceReferenceId = evt.ProductionOrderId,
            SourceReferenceNumber = evt.OrderNumber,
            MaterialId = evt.MaterialId,
            MaterialCode = evt.MaterialCode,
            MaterialName = evt.MaterialName,
            BatchNumber = evt.BatchNo,
            Plant = evt.PlantCode,
            LotQty = evt.Qty,
            Uom = evt.Uom
        }, tenantId, ct);
    }
}

/// <summary>
/// SD outbound delivery before goods issue -> delivery inspection lot (origin 10).
/// </summary>
public sealed class OutboundDeliveryInspectionRequestedHandler : IDomainEventHandler<OutboundDeliveryInspectionRequestedEvent>
{
    private readonly YuktiraDbContext _db;
    private readonly IQmLotCreationService _lots;
    private readonly ITenantContext _tenant;
    private readonly ILogger<OutboundDeliveryInspectionRequestedHandler>? _logger;

    public OutboundDeliveryInspectionRequestedHandler(
        YuktiraDbContext db,
        IQmLotCreationService lots,
        ITenantContext tenant,
        ILogger<OutboundDeliveryInspectionRequestedHandler>? logger = null)
    {
        _db = db;
        _lots = lots;
        _tenant = tenant;
        _logger = logger;
    }

    public async Task HandleAsync(OutboundDeliveryInspectionRequestedEvent evt, CancellationToken ct = default)
    {
        var tenantId = _tenant.TenantId;
        if (tenantId == Guid.Empty)
        {
            var soNumber = await _db.Deliveries
                .IgnoreQueryFilters()
                .Where(d => d.Id == evt.DeliveryId)
                .Select(d => d.SoNumber)
                .FirstOrDefaultAsync(ct);

            if (!string.IsNullOrWhiteSpace(soNumber))
            {
                tenantId = await _db.SalesOrders
                    .IgnoreQueryFilters()
                    .Where(s => s.OrderNumber == soNumber)
                    .Select(s => s.TenantId)
                    .FirstOrDefaultAsync(ct);
            }
        }

        if (tenantId == Guid.Empty)
        {
            _logger?.LogWarning("Skipping outbound QM lot for delivery {DeliveryNumber}: tenant unresolved.", evt.DeliveryNumber);
            return;
        }

        await _lots.CreateLotAsync(new QmLotCreateModel
        {
            OriginCode = QmOrigins.OutboundDelivery,
            SourceModule = "SD",
            SourceReferenceId = evt.DeliveryId,
            SourceReferenceNumber = evt.DeliveryNumber,
            MaterialId = evt.MaterialId,
            MaterialCode = evt.MaterialCode,
            MaterialName = evt.MaterialName,
            BatchNumber = evt.BatchNo,
            Plant = evt.PlantCode,
            LotQty = evt.Qty,
            Uom = evt.Uom,
            VendorOrCustomerId = evt.CustomerId
        }, tenantId, ct);
    }
}

/// <summary>
/// QA11 usage decision -> MM moves stock from quality inspection to unrestricted / blocked / scrap.
/// </summary>
public sealed class UsageDecisionPostedMmHandler : IDomainEventHandler<UsageDecisionPostedEvent>
{
    private readonly IMmStockCommandService _stock;

    public UsageDecisionPostedMmHandler(IMmStockCommandService stock) => _stock = stock;

    public Task HandleAsync(UsageDecisionPostedEvent evt, CancellationToken ct = default)
        => _stock.ApplyUsageDecisionAsync(evt, ct);
}

/// <summary>
/// QA11 usage decision -> FI posts scrap write-off and quality appraisal cost.
/// </summary>
public sealed class UsageDecisionPostedFiHandler : IDomainEventHandler<UsageDecisionPostedEvent>
{
    private readonly IFiPostingService _fi;

    public UsageDecisionPostedFiHandler(IFiPostingService fi) => _fi = fi;

    public Task HandleAsync(UsageDecisionPostedEvent evt, CancellationToken ct = default)
        => _fi.PostUsageDecisionCostsAsync(evt, ct);
}

/// <summary>
/// QE51N rejection on in-process output -> PP quality hold on the producing order.
/// </summary>
public sealed class QualityDefectDetectedPpHandler : IDomainEventHandler<QualityDefectDetectedEvent>
{
    private readonly IPpQualityHoldService _hold;
    private readonly ILogger<QualityDefectDetectedPpHandler>? _logger;

    public QualityDefectDetectedPpHandler(
        IPpQualityHoldService hold,
        ILogger<QualityDefectDetectedPpHandler>? logger = null)
    {
        _hold = hold;
        _logger = logger;
    }

    public async Task HandleAsync(QualityDefectDetectedEvent evt, CancellationToken ct = default)
    {
        if (!string.Equals(evt.Severity, "MAJOR", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(evt.Severity, "CRITICAL", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!evt.ProductionOrderId.HasValue && string.IsNullOrWhiteSpace(evt.SourceReferenceNumber))
        {
            _logger?.LogDebug("Defect on lot {LotNumber} has no production order reference; no hold applied.", evt.LotNumber);
            return;
        }

        await _hold.ApplyQualityHoldAsync(
            evt.ProductionOrderId,
            evt.SourceReferenceNumber,
            $"QM defect {evt.DefectCode} ({evt.Severity}) on lot {evt.LotNumber}",
            ct);
    }
}
