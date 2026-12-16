using YuktiraERP.Core.Domain.Common;
using YuktiraERP.Core.Dtos;

namespace YuktiraERP.Core.Contracts.Qm;

public static class QmOrigins
{
    public const string GoodsReceipt = "01";
    public const string InProcess = "03";
    public const string AfterProduction = "04";
    public const string OutboundDelivery = "10";

    public static string Describe(string origin) => origin switch
    {
        GoodsReceipt => "Goods Receipt",
        InProcess => "In-Process Inspection",
        AfterProduction => "Inspection after Production",
        OutboundDelivery => "Outbound Delivery",
        _ => origin
    };
}

public static class QmStockTypes
{
    public const string QualityInspection = "QualityInspection";
    public const string Unrestricted = "Unrestricted";
    public const string Blocked = "Blocked";
    public const string Scrapped = "Scrapped";
}

public record GoodsReceiptInspectionRequestedEvent(
    Guid GrId,
    string PoNumber,
    Guid VendorId,
    Guid MaterialId,
    string MaterialCode,
    string MaterialName,
    string BatchNo,
    string PlantCode,
    decimal Qty,
    string Uom) : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;
}

public record ProductionOrderReleasedEvent(
    Guid ProductionOrderId,
    string OrderNumber,
    Guid MaterialId,
    string MaterialCode,
    string MaterialName,
    string PlantCode,
    decimal Qty,
    string Uom,
    string? BatchNo) : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;
}

public record ProductionOutputInspectionRequestedEvent(
    Guid ProductionOrderId,
    string OrderNumber,
    Guid MaterialId,
    string MaterialCode,
    string MaterialName,
    string BatchNo,
    string PlantCode,
    decimal Qty,
    string Uom) : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;
}

public record OutboundDeliveryInspectionRequestedEvent(
    Guid DeliveryId,
    string DeliveryNumber,
    Guid MaterialId,
    string MaterialCode,
    string MaterialName,
    string BatchNo,
    string PlantCode,
    decimal Qty,
    string Uom,
    Guid? CustomerId) : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;
}

public record UsageDecisionPostedEvent(
    Guid LotId,
    string LotNumber,
    Guid MaterialId,
    string MaterialCode,
    string BatchNo,
    string PlantCode,
    decimal UnrestrictedQty,
    decimal BlockedQty,
    decimal ScrapQty,
    decimal SampleQty,
    DateTime? SledBbdDate,
    string UdCode,
    decimal QualityScore,
    decimal UnitCost,
    string CostCenter,
    int TestCount,
    decimal InspectionHours) : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;
}

public record QualityDefectDetectedEvent(
    Guid LotId,
    string LotNumber,
    string PlantCode,
    string MaterialCode,
    string BatchNo,
    string DefectCode,
    string Severity,
    string SourceReferenceNumber,
    Guid? ProductionOrderId) : IDomainEvent
{
    public Guid EventId { get; init; } = Guid.NewGuid();
    public DateTime OccurredAtUtc { get; init; } = DateTime.UtcNow;
}

public interface IQmDepthService
{
    Task<List<QmWorklistRow>> GetWorklistAsync(QmWorklistFilter filter, Guid tenantId, CancellationToken ct = default);
    Task<QmLotResultsView?> GetLotResultsAsync(Guid lotId, Guid tenantId, CancellationToken ct = default);
    Task<QmResultRecordResponse> RecordResultAsync(Guid lotId, QmResultRecordRequest request, Guid tenantId, CancellationToken ct = default);
    Task<QmUsageDecisionPreview?> GetUsageDecisionPreviewAsync(Guid lotId, Guid tenantId, CancellationToken ct = default);
    Task<QmUsageDecisionResponse> PostUsageDecisionAsync(Guid lotId, QmUsageDecisionRequest request, Guid tenantId, CancellationToken ct = default);
    Task<QmPlanView> CreatePlanAsync(QmPlanCreateRequest request, Guid tenantId, CancellationToken ct = default);
    Task<List<QmPlanView>> GetPlansAsync(Guid tenantId, string? plant, string? materialCode, CancellationToken ct = default);
    Task<QmCoaView?> GenerateCertificateOfAnalysisAsync(Guid lotId, Guid tenantId, CancellationToken ct = default);
    Task<QmNotificationView> CreateNotificationAsync(QmNotificationCreateRequest request, Guid tenantId, CancellationToken ct = default);
}

public interface IQmLotCreationService
{
    Task<QmLotCreatedInfo> CreateLotAsync(QmLotCreateModel model, Guid tenantId, CancellationToken ct = default);
}

/// <summary>Read-only QM projection contract consumed by MM/SD.</summary>
public interface IQmQueryService
{
    Task<QmLotResultsView?> GetLotResultsAsync(Guid lotId, Guid tenantId, CancellationToken ct = default);
    Task<QmCoaView?> GenerateCertificateOfAnalysisAsync(Guid lotId, Guid tenantId, CancellationToken ct = default);
    Task<bool> IsBatchReleasedAsync(string batchNumber, string plantCode, Guid tenantId, CancellationToken ct = default);
}

/// <summary>MM-owned stock movement command invoked from QM usage decisions.</summary>
public interface IMmStockCommandService
{
    Task ApplyUsageDecisionAsync(UsageDecisionPostedEvent evt, CancellationToken ct = default);
}

/// <summary>FI-owned double-entry posting for scrap and quality appraisal costs.</summary>
public interface IFiPostingService
{
    Task PostUsageDecisionCostsAsync(UsageDecisionPostedEvent evt, CancellationToken ct = default);
}

/// <summary>PP-owned quality hold flag applied when QM rejects an in-process characteristic.</summary>
public interface IPpQualityHoldService
{
    Task ApplyQualityHoldAsync(Guid? productionOrderId, string orderNumber, string reason, CancellationToken ct = default);
}

/// <summary>PM-owned calibration guard consulted before ALCOA+ result entry.</summary>
public interface IPmCalibrationContract
{
    Task<bool> IsEquipmentValidAsync(string equipmentId, DateTime asOfUtc, CancellationToken ct = default);
    Task<CalibrationStatusView?> GetStatusAsync(string equipmentId, DateTime asOfUtc, CancellationToken ct = default);
}

/// <summary>Rolling vendor quality rating consumed by MM during PO creation.</summary>
public interface IQmVendorRatingContract
{
    Task<QmVendorRatingView?> GetVendorRatingAsync(Guid vendorId, Guid tenantId, CancellationToken ct = default);
    Task ApplyInspectionOutcomeAsync(Guid vendorId, Guid tenantId, bool accepted, decimal qualityScore, CancellationToken ct = default);
}
