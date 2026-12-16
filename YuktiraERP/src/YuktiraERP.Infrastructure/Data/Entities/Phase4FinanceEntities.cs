using System.ComponentModel.DataAnnotations;

namespace YuktiraERP.Infrastructure.Data.Entities;

public class LedgerGroupEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(30)] public string LedgerCode { get; set; } = "0L"; // 0L (Leading/IFRS), 2L (Local GAAP), TL (Tax)
    [MaxLength(100)] public string Name { get; set; } = "IFRS Leading Ledger";
    [MaxLength(40)] public string AccountingPrinciple { get; set; } = "IFRS";
    [MaxLength(20)] public string CurrencyType { get; set; } = "COMPANY"; // COMPANY, GROUP, HARD
    [MaxLength(10)] public string CurrencyCode { get; set; } = "USD";
    public bool IsLeading { get; set; }
    [MaxLength(10)] public string ClosedBeforePeriod { get; set; } = ""; // YYYY-MM
    public bool IsActive { get; set; } = true;
}

public class LedgerPostingEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(30)] public string LedgerCode { get; set; } = "0L";
    [MaxLength(60)] public string DocumentNumber { get; set; } = "";
    public DateTime PostingDate { get; set; } = DateTime.UtcNow;
    [MaxLength(10)] public string FiscalPeriod { get; set; } = ""; // YYYY-MM
    [MaxLength(40)] public string AccountCode { get; set; } = "";
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
    [MaxLength(10)] public string CurrencyCode { get; set; } = "USD";
    [MaxLength(200)] public string Description { get; set; } = "";
    public bool IsReversed { get; set; }
    [MaxLength(60)] public string? ReversalDocumentNumber { get; set; }
}

public class BankStatementImportEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(20)] public string Format { get; set; } = "MT940"; // MT940, CAMT053, CSV
    [MaxLength(80)] public string BankAccountNumber { get; set; } = "";
    [MaxLength(100)] public string StatementReference { get; set; } = "";
    public DateTime StatementDate { get; set; } = DateTime.UtcNow;
    public decimal OpeningBalance { get; set; }
    public decimal ClosingBalance { get; set; }
    public int LineCount { get; set; }
    public int MatchedCount { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Processed"; // Processed, Quarantined
    [MaxLength(500)] public string ErrorSummary { get; set; } = "";
}

public class ParsedBankStatementLineEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid StatementImportId { get; set; }
    public DateTime ValueDate { get; set; }
    public decimal Amount { get; set; } // + credit, - debit
    [MaxLength(120)] public string Reference { get; set; } = "";
    [MaxLength(250)] public string Counterparty { get; set; } = "";
    [MaxLength(30)] public string MatchStatus { get; set; } = "Unmatched"; // Unmatched, AutoMatched, ManualMatched, Cleared
    [MaxLength(60)] public string? MatchedDocumentNumber { get; set; }
    public decimal MatchConfidence { get; set; }
}

public class RevenueContractEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string ContractNumber { get; set; } = "";
    [MaxLength(150)] public string CustomerName { get; set; } = "";
    public decimal TotalTransactionPrice { get; set; }
    public decimal RecognizedAmount { get; set; }
    public decimal DeferredAmount { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Active";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class RevenueObligationEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid ContractId { get; set; }
    [MaxLength(150)] public string Description { get; set; } = "";
    public decimal StandaloneSellingPrice { get; set; }
    public decimal AllocatedPrice { get; set; }
    [MaxLength(20)] public string RecognitionPattern { get; set; } = "OverTime"; // PointInTime, OverTime
    public decimal RecognizedToDate { get; set; }
    public bool IsSatisfied { get; set; }
}

public class LeaseContractEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string LeaseNumber { get; set; } = "";
    [MaxLength(150)] public string LessorName { get; set; } = "";
    [MaxLength(150)] public string AssetDescription { get; set; } = "";
    public DateTime CommencementDate { get; set; }
    public int TermMonths { get; set; }
    public decimal MonthlyPayment { get; set; }
    public decimal AnnualDiscountRate { get; set; } = 0.05m;
    public decimal InitialRouAsset { get; set; }
    public decimal RemainingRouAsset { get; set; }
    public decimal LeaseLiability { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Active";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class FixedAssetEventEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string AssetCode { get; set; } = "";
    [MaxLength(30)] public string DepreciationArea { get; set; } = "01_IFRS"; // 01_IFRS, 02_TAX
    [MaxLength(30)] public string EventType { get; set; } = "COMPONENT"; // COMPONENT, IMPAIRMENT, REVALUATION, TRANSFER, RETIREMENT
    public DateTime EventDate { get; set; } = DateTime.UtcNow;
    public decimal Amount { get; set; }
    public decimal GainOrLoss { get; set; }
    [MaxLength(60)] public string TargetPlantOrCostCenter { get; set; } = "";
    [MaxLength(200)] public string Notes { get; set; } = "";
    [MaxLength(60)] public string PostedDocumentNumber { get; set; } = "";
}

public class CloseCockpitTaskEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(10)] public string FiscalPeriod { get; set; } = "";
    [MaxLength(40)] public string TaskCode { get; set; } = "";
    [MaxLength(150)] public string TaskName { get; set; } = "";
    [MaxLength(40)] public string DependsOnTaskCode { get; set; } = "";
    [MaxLength(40)] public string AutomationType { get; set; } = "MANUAL"; // MANUAL, FX_REVAL, GR_IR_CLEAR, ACCRUAL, IC_RECON
    [MaxLength(100)] public string Owner { get; set; } = "";
    [MaxLength(30)] public string Status { get; set; } = "Pending"; // Pending, Completed, SignedOff
    [MaxLength(100)] public string? SignedOffBy { get; set; }
    public DateTime? SignedOffAt { get; set; }
}

public class ConsolidationRuleEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(40)] public string GroupCode { get; set; } = "GRP1";
    [MaxLength(40)] public string SubsidiaryCode { get; set; } = "";
    public decimal OwnershipPercent { get; set; } = 100m;
    [MaxLength(20)] public string Method { get; set; } = "FULL"; // FULL, EQUITY
    public decimal GoodwillAmount { get; set; }
    public decimal MinorityInterestAmount { get; set; }
    public decimal CtaAdjustment { get; set; }
}

public class BudgetCommitmentEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(30)] public string BudgetVersion { get; set; } = "V1";
    [MaxLength(10)] public string FiscalYear { get; set; } = "2026";
    [MaxLength(40)] public string CostCenter { get; set; } = "";
    [MaxLength(40)] public string AccountCode { get; set; } = "";
    public decimal BudgetAmount { get; set; }
    public decimal CommittedAmount { get; set; }
    public decimal ActualAmount { get; set; }
    [MaxLength(120)] public string DriverFormula { get; set; } = "";
    [MaxLength(30)] public string ApprovalStatus { get; set; } = "Approved";
}
