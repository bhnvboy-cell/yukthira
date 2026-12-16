namespace YuktiraERP.Core.Dtos;

public class QmWorklistFilter
{
    public string? OriginCode { get; set; }
    public string? Plant { get; set; }
    public string? MaterialCode { get; set; }
    public string? BatchNumber { get; set; }
    public string? TrafficLight { get; set; }
    public string? SystemStatus { get; set; }
    public string? SourceReference { get; set; }
    public int MaxHits { get; set; } = 100;
}

public class QmWorklistRow
{
    public Guid Id { get; set; }
    public string LotNumber { get; set; } = "";
    public string OriginCode { get; set; } = "";
    public string OriginDescription { get; set; } = "";
    public string SourceModule { get; set; } = "";
    public Guid? SourceReferenceId { get; set; }
    public string SourceReferenceNumber { get; set; } = "";
    public string MaterialCode { get; set; } = "";
    public string MaterialName { get; set; } = "";
    public string BatchNumber { get; set; } = "";
    public string Plant { get; set; } = "";
    public decimal LotQty { get; set; }
    public string Uom { get; set; } = "";
    public string SystemStatus { get; set; } = "";
    public string TrafficLight { get; set; } = "";
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
}

public class QmCharacteristicView
{
    public Guid PlanCharId { get; set; }
    public int SequenceNo { get; set; }
    public string MicCode { get; set; } = "";
    public string ShortText { get; set; } = "";
    public string CharType { get; set; } = "";
    public string Uom { get; set; } = "";
    public decimal? LowerSpec { get; set; }
    public decimal? UpperSpec { get; set; }
    public decimal? TargetValue { get; set; }
    public string? AllowedValuesJson { get; set; }
    public bool IsMandatory { get; set; }
    public string? RequiredEquipmentId { get; set; }
    public bool? EquipmentCalibrationValid { get; set; }
    public string? EquipmentCalibrationStatus { get; set; }
    public Guid? ResultId { get; set; }
    public decimal? NumericValue { get; set; }
    public string? QualitativeValue { get; set; }
    public string Valuation { get; set; } = "PENDING";
    public string DefectCode { get; set; } = "";
    public string InspectorUserId { get; set; } = "";
    public DateTime? RecordedAt { get; set; }
    public string Remarks { get; set; } = "";
}

public class QmLotResultsView
{
    public Guid LotId { get; set; }
    public string LotNumber { get; set; } = "";
    public string MaterialCode { get; set; } = "";
    public string MaterialName { get; set; } = "";
    public string BatchNumber { get; set; } = "";
    public string Plant { get; set; } = "";
    public decimal LotQty { get; set; }
    public string Uom { get; set; } = "";
    public string SystemStatus { get; set; } = "";
    public string TrafficLight { get; set; } = "";
    public Guid? InspectionPlanId { get; set; }
    public List<QmCharacteristicView> Characteristics { get; set; } = new();
    public List<string> DefectCodes { get; set; } = new();
    public bool AllMandatoryRecorded { get; set; }
}

public class QmResultRecordRequest
{
    public Guid? PlanCharId { get; set; }
    public decimal? NumericValue { get; set; }
    public string? QualitativeValue { get; set; }
    public string? DefectCode { get; set; }
    public string? EquipmentIdUsed { get; set; }
    public string InspectorUserId { get; set; } = "";
    public string? Remarks { get; set; }
}

public class QmResultRecordResponse
{
    public bool Success { get; set; }
    public Guid? ResultId { get; set; }
    public string Valuation { get; set; } = "PENDING";
    public string TrafficLight { get; set; } = "YELLOW";
    public bool CalibrationValid { get; set; } = true;
    public List<string> Errors { get; set; } = new();
}

public class QmUsageDecisionPreview
{
    public Guid LotId { get; set; }
    public string LotNumber { get; set; } = "";
    public decimal LotQty { get; set; }
    public string Uom { get; set; } = "";
    public bool AllMandatoryRecorded { get; set; }
    public bool HasRejectedCharacteristics { get; set; }
    public decimal SuggestedQualityScore { get; set; }
    public List<QmStockMovementPreview> StockMovements { get; set; } = new();
    public List<QmFinancialPostingPreview> FinancialPostings { get; set; } = new();
}

public class QmStockMovementPreview
{
    public string MovementType { get; set; } = "";
    public string FromStockType { get; set; } = "QUALITY_INSPECTION";
    public string ToStockType { get; set; } = "";
    public decimal Quantity { get; set; }
}

public class QmFinancialPostingPreview
{
    public string AccountCode { get; set; } = "";
    public string AccountName { get; set; } = "";
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}

public class QmUsageDecisionRequest
{
    public string UdCode { get; set; } = "ACCEPT";
    public decimal QualityScore { get; set; }
    public decimal UnrestrictedQty { get; set; }
    public decimal BlockedQty { get; set; }
    public decimal ScrapQty { get; set; }
    public decimal SampleQty { get; set; }
    public DateTime? SledBbdDate { get; set; }
    public string DecidedByUserId { get; set; } = "";
    public string? Notes { get; set; }
    public string? CostCenter { get; set; }
    public int TestCount { get; set; }
    public decimal InspectionHours { get; set; }
}

public class QmUsageDecisionResponse
{
    public bool Success { get; set; }
    public string LotStatus { get; set; } = "";
    public string TrafficLight { get; set; } = "";
    public Guid? EventId { get; set; }
    public List<string> Errors { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
}

public class QmPlanCreateRequest
{
    public string MaterialId { get; set; } = "";
    public string MaterialCode { get; set; } = "";
    public string MaterialName { get; set; } = "";
    public string PlantCode { get; set; } = "1000";
    public string InspectionOrigin { get; set; } = "01";
    public string Revision { get; set; } = "1";
    public string? Description { get; set; }
    public List<QmPlanCharacteristicRequest> Characteristics { get; set; } = new();
}

public class QmPlanCharacteristicRequest
{
    public int SequenceNo { get; set; }
    public string MicCode { get; set; } = "";
    public string ShortText { get; set; } = "";
    public string CharType { get; set; } = "QUANTITATIVE";
    public string Uom { get; set; } = "";
    public decimal? LowerSpec { get; set; }
    public decimal? UpperSpec { get; set; }
    public decimal? TargetValue { get; set; }
    public string? AllowedValuesJson { get; set; }
    public string? RequiredEquipmentId { get; set; }
    public bool IsMandatory { get; set; } = true;
}

public class QmPlanView
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string GroupKey { get; set; } = "";
    public int GroupCounter { get; set; }
    public string? PlantId { get; set; }
    public string? MaterialId { get; set; }
    public string? MaterialCode { get; set; }
    public string InspectionOrigin { get; set; } = "";
    public string Revision { get; set; } = "";
    public string OverallStatus { get; set; } = "";
    public string? Description { get; set; }
    public DateTime ValidFrom { get; set; }
    public DateTime? ValidTo { get; set; }
    public List<QmPlanCharacteristicView> Characteristics { get; set; } = new();
}

public class QmPlanCharacteristicView
{
    public Guid Id { get; set; }
    public int SequenceNo { get; set; }
    public string MicCode { get; set; } = "";
    public string ShortText { get; set; } = "";
    public string CharType { get; set; } = "";
    public string Uom { get; set; } = "";
    public decimal? LowerSpec { get; set; }
    public decimal? UpperSpec { get; set; }
    public decimal? TargetValue { get; set; }
    public string? AllowedValuesJson { get; set; }
    public string? RequiredEquipmentId { get; set; }
    public bool IsMandatory { get; set; }
}

public class QmCoaView
{
    public Guid LotId { get; set; }
    public string LotNumber { get; set; } = "";
    public string MaterialCode { get; set; } = "";
    public string MaterialName { get; set; } = "";
    public string BatchNumber { get; set; } = "";
    public string Plant { get; set; } = "";
    public DateTime IssuedAtUtc { get; set; } = DateTime.UtcNow;
    public string OverallResult { get; set; } = "PASSED";
    public string? CustomerName { get; set; }
    public List<QmCoaLine> Lines { get; set; } = new();
}

public class QmCoaLine
{
    public string MicCode { get; set; } = "";
    public string ShortText { get; set; } = "";
    public string? Uom { get; set; }
    public decimal? LowerSpec { get; set; }
    public decimal? UpperSpec { get; set; }
    public decimal? NumericValue { get; set; }
    public string? QualitativeValue { get; set; }
    public string Valuation { get; set; } = "";
}

public class QmNotificationCreateRequest
{
    public Guid? LotId { get; set; }
    public string? LotNumber { get; set; }
    public string DefectCategory { get; set; } = "VENDOR";
    public Guid? ReferenceEntityId { get; set; }
    public string MaterialCode { get; set; } = "";
    public string BatchNumber { get; set; } = "";
    public string Plant { get; set; } = "";
    public string DefectCode { get; set; } = "";
    public string Description { get; set; } = "";
    public string? RootCause { get; set; }
    public string? CorrectiveAction { get; set; }
    public string Priority { get; set; } = "Medium";
    public string CreatedBy { get; set; } = "";
}

public class QmNotificationView
{
    public Guid Id { get; set; }
    public string NotificationNumber { get; set; } = "";
    public Guid? LotId { get; set; }
    public string DefectCategory { get; set; } = "";
    public Guid? ReferenceEntityId { get; set; }
    public string Status { get; set; } = "";
    public string DefectCode { get; set; } = "";
    public string Description { get; set; } = "";
    public string? RootCause { get; set; }
    public string? CorrectiveAction { get; set; }
}

public class QmVendorRatingView
{
    public Guid VendorId { get; set; }
    public decimal Rating { get; set; } = 100;
    public int Inspections { get; set; }
    public int Rejections { get; set; }
    public DateTime LastUpdatedAtUtc { get; set; }
    public string Recommendation { get; set; } = "";
}

public class QmLotCreateModel
{
    public string OriginCode { get; set; } = "01";
    public string SourceModule { get; set; } = "MM";
    public Guid? SourceReferenceId { get; set; }
    public string SourceReferenceNumber { get; set; } = "";
    public Guid? MaterialId { get; set; }
    public string MaterialCode { get; set; } = "";
    public string MaterialName { get; set; } = "";
    public string BatchNumber { get; set; } = "";
    public string Plant { get; set; } = "1000";
    public decimal LotQty { get; set; }
    public string Uom { get; set; } = "EA";
    public Guid? VendorOrCustomerId { get; set; }
    public Guid? InspectionPlanId { get; set; }
    public DateTime? StartDate { get; set; }
}

public class QmLotCreatedInfo
{
    public Guid LotId { get; set; }
    public string LotNumber { get; set; } = "";
    public bool AlreadyExisted { get; set; }
}

public class CalibrationStatusView
{
    public string EquipmentId { get; set; } = "";
    public string Status { get; set; } = "UNKNOWN";
    public DateTime? LastCalibratedAt { get; set; }
    public DateTime? NextCalibrationDue { get; set; }
    public bool IsValid { get; set; }
}
