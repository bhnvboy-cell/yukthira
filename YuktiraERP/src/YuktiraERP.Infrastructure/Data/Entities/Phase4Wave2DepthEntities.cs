using System.ComponentModel.DataAnnotations;

namespace YuktiraERP.Infrastructure.Data.Entities;

// Wave 2 depth: multi-entity consolidation
public class ConsolidationOwnershipEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(40)] public string GroupCode { get; set; } = "GRP1";
    [MaxLength(40)] public string ParentEntityCode { get; set; } = "";
    [MaxLength(40)] public string SubsidiaryCode { get; set; } = "";
    public decimal OwnershipPercent { get; set; } = 100m;
    [MaxLength(20)] public string Method { get; set; } = "FULL"; // FULL, EQUITY, PROPORTIONAL
    [MaxLength(10)] public string FunctionalCurrency { get; set; } = "USD";
    [MaxLength(10)] public string GroupCurrency { get; set; } = "USD";
    public decimal AcquisitionCost { get; set; }
    public decimal NetAssetsAtAcquisition { get; set; }
    public decimal GoodwillAmount { get; set; }
    public decimal MinorityInterestAmount { get; set; }
    public bool IsActive { get; set; } = true;
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class ConsolidationRunEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(40)] public string GroupCode { get; set; } = "";
    [MaxLength(10)] public string FiscalPeriod { get; set; } = "";
    [MaxLength(10)] public string GroupCurrency { get; set; } = "USD";
    [MaxLength(30)] public string Status { get; set; } = "Completed";
    public decimal TotalTranslatedRevenue { get; set; }
    public decimal TotalTranslatedCost { get; set; }
    public decimal TotalCta { get; set; }
    public decimal TotalMinorityInterest { get; set; }
    public decimal TotalGoodwill { get; set; }
    public decimal TotalEliminations { get; set; }
    [MaxLength(100)] public string RunBy { get; set; } = "system";
    public DateTime RunAtUtc { get; set; } = DateTime.UtcNow;
}

public class ConsolidationRunLineEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid RunId { get; set; }
    [MaxLength(40)] public string EntityCode { get; set; } = "";
    [MaxLength(10)] public string FunctionalCurrency { get; set; } = "";
    public decimal OwnershipPercent { get; set; }
    public decimal LocalRevenue { get; set; }
    public decimal LocalCost { get; set; }
    public decimal TranslatedRevenue { get; set; }
    public decimal TranslatedCost { get; set; }
    public decimal CtaAdjustment { get; set; }
    public decimal MinorityInterest { get; set; }
    public decimal EliminationAmount { get; set; }
}

public class ConsolidationIntercompanyEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(40)] public string GroupCode { get; set; } = "";
    [MaxLength(10)] public string FiscalPeriod { get; set; } = "";
    [MaxLength(40)] public string FromEntityCode { get; set; } = "";
    [MaxLength(40)] public string ToEntityCode { get; set; } = "";
    [MaxLength(40)] public string AccountCode { get; set; } = "";
    public decimal Amount { get; set; }
    [MaxLength(10)] public string Currency { get; set; } = "USD";
    public decimal GroupAmount { get; set; }
    [MaxLength(60)] public string DocumentNumber { get; set; } = "";
    public bool IsEliminated { get; set; }
    [MaxLength(60)] public string? EliminationDocumentNumber { get; set; }
}

// Wave 2 depth: component depreciation, impairment schedules
public class AssetComponentEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string AssetCode { get; set; } = "";
    [MaxLength(60)] public string ComponentCode { get; set; } = "";
    [MaxLength(150)] public string Description { get; set; } = "";
    public decimal AcquisitionCost { get; set; }
    public int UsefulLifeMonths { get; set; } = 60;
    public decimal ResidualValue { get; set; }
    public decimal AccumulatedDepreciation { get; set; }
    public decimal AccumulatedImpairment { get; set; }
    [MaxLength(30)] public string DepreciationMethod { get; set; } = "STRAIGHT_LINE";
    [MaxLength(30)] public string Status { get; set; } = "Active";
    public DateTime InServiceDate { get; set; } = DateTime.UtcNow;
}

public class ComponentDepreciationLineEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid ComponentId { get; set; }
    [MaxLength(60)] public string AssetCode { get; set; } = "";
    [MaxLength(60)] public string ComponentCode { get; set; } = "";
    [MaxLength(30)] public string DepreciationArea { get; set; } = "01_IFRS";
    [MaxLength(10)] public string FiscalPeriod { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal AccumulatedDepreciation { get; set; }
    public decimal CarryingValue { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Posted";
    public bool HasImpairment { get; set; }
    public decimal ImpairmentAmount { get; set; }
}

// Wave 2 depth: budget control with encumbrances
public class BudgetLineEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(30)] public string BudgetVersion { get; set; } = "V1";
    [MaxLength(10)] public string FiscalYear { get; set; } = "2026";
    [MaxLength(40)] public string CostCenter { get; set; } = "";
    [MaxLength(40)] public string AccountCode { get; set; } = "";
    public decimal BudgetAmount { get; set; }
    public decimal ActualAmount { get; set; }
    [MaxLength(10)] public string Currency { get; set; } = "USD";
    [MaxLength(30)] public string Status { get; set; } = "Approved";
}

public class BudgetEncumbranceEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid BudgetLineId { get; set; }
    [MaxLength(60)] public string DocumentNumber { get; set; } = "";
    public decimal Amount { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Reserved"; // Reserved, Consumed, Released, Expired
    [MaxLength(100)] public string ReservedBy { get; set; } = "";
    public DateTime ExpiresAtUtc { get; set; } = DateTime.UtcNow.AddDays(30);
    public DateTime? ReleasedAtUtc { get; set; }
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

// Wave 2 depth: malformed-import quarantine
public class ImportQuarantineEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(40)] public string ImportType { get; set; } = "BANK_STATEMENT";
    [MaxLength(20)] public string SourceFormat { get; set; } = "";
    [MaxLength(100)] public string SourceReference { get; set; } = "";
    [MaxLength(60)] public string ErrorCode { get; set; } = "";
    [MaxLength(500)] public string ErrorMessage { get; set; } = "";
    public string RawContent { get; set; } = "";
    [MaxLength(30)] public string Status { get; set; } = "Quarantined"; // Quarantined, Reprocessed, Discarded
    public int LineHint { get; set; }
    public DateTime? ReprocessedAtUtc { get; set; }
}

// Wave 2 depth: tax / XBRL / SAF-T artifacts
public class StatutoryArtifactEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(30)] public string ArtifactType { get; set; } = "XBRL"; // XBRL, SAFT, TAX_RETURN
    [MaxLength(40)] public string Regime { get; set; } = "";
    [MaxLength(10)] public string FiscalPeriod { get; set; } = "";
    [MaxLength(60)] public string ContentType { get; set; } = "application/xml";
    public string Content { get; set; } = "";
    [MaxLength(80)] public string ContentHash { get; set; } = "";
    [MaxLength(30)] public string Status { get; set; } = "Generated";
    public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;
}
