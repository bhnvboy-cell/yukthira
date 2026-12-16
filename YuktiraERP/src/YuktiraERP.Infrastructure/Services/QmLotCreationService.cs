using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Contracts.Qm;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

/// <summary>
/// Creates QM inspection lots from cross-module source documents without any
/// database-level foreign keys into MM/PP/SD schemas.
/// </summary>
public class QmLotCreationService : IQmLotCreationService
{
    private const long FirstLotNumber = 4_000_000_000L;
    private static readonly SemaphoreSlim LotNumberGate = new(1, 1);

    private readonly YuktiraDbContext _db;

    public QmLotCreationService(YuktiraDbContext db) => _db = db;

    public async Task<QmLotCreatedInfo> CreateLotAsync(QmLotCreateModel model, Guid tenantId, CancellationToken ct = default)
    {
        if (model.SourceReferenceId.HasValue)
        {
            var existing = await _db.InspectionLots
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(l => l.TenantId == tenantId
                    && l.OriginCode == model.OriginCode
                    && l.SourceReferenceId == model.SourceReferenceId, ct);

            if (existing != null)
                return new QmLotCreatedInfo { LotId = existing.Id, LotNumber = existing.LotNumber, AlreadyExisted = true };
        }

        var planId = model.InspectionPlanId ?? await ResolvePlanIdAsync(model, tenantId, ct);
        var lotNumber = await NextLotNumberAsync(tenantId, ct);

        var lot = new InspectionLotEntity
        {
            TenantId = tenantId,
            LotNumber = lotNumber,
            MaterialId = model.MaterialId,
            MaterialCode = model.MaterialCode,
            MaterialName = model.MaterialName,
            BatchNumber = model.BatchNumber,
            Plant = model.Plant,
            OriginCode = model.OriginCode,
            InspectionType = model.OriginCode,
            SourceModule = model.SourceModule,
            SourceReferenceId = model.SourceReferenceId,
            SourceReferenceNumber = model.SourceReferenceNumber,
            VendorOrCustomerId = model.VendorOrCustomerId,
            InspectionPlanId = planId,
            InspectionPlanID = planId?.ToString() ?? "",
            LotQty = model.LotQty,
            Quantity = model.LotQty.ToString("0.####"),
            BaseUOM = model.Uom,
            StartDate = model.StartDate ?? DateTime.UtcNow,
            SystemStatus = "REL",
            Status = "Created",
            TrafficLight = "YELLOW"
        };

        _db.InspectionLots.Add(lot);
        await _db.SaveChangesAsync(ct);

        return new QmLotCreatedInfo { LotId = lot.Id, LotNumber = lot.LotNumber };
    }

    private async Task<Guid?> ResolvePlanIdAsync(QmLotCreateModel model, Guid tenantId, CancellationToken ct)
    {
        var materialId = model.MaterialId?.ToString() ?? model.MaterialCode;
        var now = DateTime.UtcNow;

        var plan = await _db.QmInspectionPlanHeaders
            .IgnoreQueryFilters()
            .Where(p => p.TenantId == tenantId
                && p.MaterialId == materialId
                && (p.PlantId == null || p.PlantId == model.Plant)
                && p.ValidFrom <= now
                && (p.ValidTo == null || p.ValidTo >= now))
            .OrderByDescending(p => p.GroupCounter)
            .FirstOrDefaultAsync(ct);

        return plan?.Id;
    }

    private async Task<string> NextLotNumberAsync(Guid tenantId, CancellationToken ct)
    {
        await LotNumberGate.WaitAsync(ct);
        try
        {
            var last = await _db.InspectionLots
                .IgnoreQueryFilters()
                .Where(l => l.TenantId == tenantId)
                .OrderByDescending(l => l.LotNumber)
                .Select(l => l.LotNumber)
                .FirstOrDefaultAsync(ct);

            long next = FirstLotNumber;
            if (long.TryParse(last, out var parsed) && parsed >= FirstLotNumber)
                next = parsed + 1;

            return next.ToString();
        }
        finally
        {
            LotNumberGate.Release();
        }
    }
}
