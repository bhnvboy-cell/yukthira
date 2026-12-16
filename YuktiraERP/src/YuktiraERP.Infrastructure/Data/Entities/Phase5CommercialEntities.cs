using System.ComponentModel.DataAnnotations;

namespace YuktiraERP.Infrastructure.Data.Entities;

public class RebateAgreementEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string AgreementNumber { get; set; } = "";
    [MaxLength(120)] public string CustomerCode { get; set; } = "";
    [MaxLength(60)] public string MaterialGroup { get; set; } = "*";
    public decimal RebatePercent { get; set; }
    public decimal AccruedAmount { get; set; }
    public decimal SettledAmount { get; set; }
    public DateTime ValidFrom { get; set; }
    public DateTime ValidTo { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Active";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class ProductAllocationRuleEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string MaterialCode { get; set; } = "";
    [MaxLength(60)] public string CustomerGroup { get; set; } = "*";
    [MaxLength(10)] public string Period { get; set; } = "2026-12";
    public decimal AllocatedQty { get; set; }
    public decimal ConsumedQty { get; set; }
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class SalesContractScheduleEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string DocumentNumber { get; set; } = "";
    [MaxLength(40)] public string OrderCategory { get; set; } = "SCHEDULING_AGREEMENT"; // DROP_SHIP, THIRD_PARTY, CONSIGNMENT, RETURNABLE_PACKAGING, SCHEDULING_AGREEMENT, CPQ_QUOTE
    [MaxLength(120)] public string CustomerCode { get; set; } = "";
    [MaxLength(60)] public string MaterialCode { get; set; } = "";
    public decimal TargetQuantity { get; set; }
    public decimal ReleasedQuantity { get; set; }
    public decimal UnitPrice { get; set; }
    public string CpqConfigJson { get; set; } = "{}";
    [MaxLength(30)] public string Status { get; set; } = "Active";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class ProcurementRfxEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string RfxNumber { get; set; } = "";
    [MaxLength(200)] public string Title { get; set; } = "";
    [MaxLength(60)] public string MaterialCode { get; set; } = "";
    public decimal Quantity { get; set; }
    public DateTime SubmissionDeadline { get; set; }
    [MaxLength(100)] public string CreatedBy { get; set; } = "";
    [MaxLength(30)] public string Status { get; set; } = "Open"; // Open, Awarded, Closed
    [MaxLength(60)] public string? AwardedVendorCode { get; set; }
}

public class ProcurementBidEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid RfxId { get; set; }
    [MaxLength(60)] public string VendorCode { get; set; } = "";
    public decimal UnitPrice { get; set; }
    public int LeadTimeDays { get; set; }
    public decimal QualityRating { get; set; } = 80m;
    public decimal CompositeScore { get; set; }
    public bool IsAwarded { get; set; }
}

public class ProcurementContractEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string ContractNumber { get; set; } = "";
    [MaxLength(60)] public string VendorCode { get; set; } = "";
    [MaxLength(20)] public string ContractType { get; set; } = "QUANTITY"; // QUANTITY, VALUE
    public decimal TargetAmountOrQty { get; set; }
    public decimal ReleasedAmountOrQty { get; set; }
    [MaxLength(500)] public string PunchoutCatalogUrl { get; set; } = "";
    public DateTime? ValidTo { get; set; }
    [MaxLength(100)] public string CreatedBy { get; set; } = "";
    [MaxLength(30)] public string Status { get; set; } = "Active";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class SupplierEvaluationEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string VendorCode { get; set; } = "";
    public decimal QualityScore { get; set; }
    public decimal DeliveryScore { get; set; }
    public decimal PriceScore { get; set; }
    public decimal OverallScore { get; set; }
    public bool IsBlocked { get; set; }
    [MaxLength(200)] public string BlockReason { get; set; } = "";
    public DateTime EvaluatedAt { get; set; } = DateTime.UtcNow;
}
