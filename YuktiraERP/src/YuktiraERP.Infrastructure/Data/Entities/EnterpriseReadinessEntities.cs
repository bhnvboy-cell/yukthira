using System.ComponentModel.DataAnnotations;

namespace YuktiraERP.Infrastructure.Data.Entities;

// ── Pricing (schema: pricing) ───────────────────────────────────────────────
public class ConditionTypeEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(8)] public string Code { get; set; } = "";
    [MaxLength(120)] public string Description { get; set; } = "";
    // AMOUNT | PERCENT | QUANTITY
    [MaxLength(20)] public string CalculationType { get; set; } = "AMOUNT";
    // ADDITIVE | SUBTRACTIVE
    [MaxLength(20)] public string Polarity { get; set; } = "ADDITIVE";
    // VALUE | QUANTITY | WEIGHT | VOLUME
    [MaxLength(20)] public string ScaleBasis { get; set; } = "VALUE";
    [MaxLength(20)] public string RoundingMode { get; set; } = "HALF_UP";
    public bool Statistical { get; set; }
    [MaxLength(4)] public string AccountKey { get; set; } = "";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class AccessSequenceEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(20)] public string Code { get; set; } = "";
    public int Priority { get; set; } = 100;
    public bool Active { get; set; } = true;
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class AccessStepEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid SequenceId { get; set; }
    public int StepNo { get; set; }
    [MaxLength(8)] public string ConditionTypeCode { get; set; } = "";
    [MaxLength(400)] public string FieldSetCsv { get; set; } = "MaterialCode,CustomerCode";
    public bool ExclusiveAccess { get; set; }
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class ConditionRecordEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(8)] public string ConditionTypeCode { get; set; } = "";
    [MaxLength(20)] public string SequenceCode { get; set; } = "";
    public int Priority { get; set; } = 100;
    [MaxLength(3)] public string Currency { get; set; } = "";
    [MaxLength(6)] public string Uom { get; set; } = "";
    public DateTime ValidFrom { get; set; }
    public DateTime ValidTo { get; set; }
    [MaxLength(120)] public string CustomerCode { get; set; } = "*";
    [MaxLength(60)] public string CustomerGroup { get; set; } = "*";
    [MaxLength(60)] public string MaterialCode { get; set; } = "*";
    [MaxLength(60)] public string MaterialGroup { get; set; } = "*";
    [MaxLength(30)] public string SalesOrg { get; set; } = "*";
    [MaxLength(30)] public string DistributionChannel { get; set; } = "*";
    [MaxLength(30)] public string Plant { get; set; } = "*";
    public decimal Rate { get; set; }
    public decimal Amount { get; set; }
    public decimal PercentageValue { get; set; }
    public decimal PerUnit { get; set; }
    [MaxLength(20)] public string Status { get; set; } = "Active";
    public DateTime? DeletedAt { get; set; }
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class ConditionScaleEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid RecordId { get; set; }
    public decimal FromQuantity { get; set; }
    public decimal Rate { get; set; }
    public decimal Amount { get; set; }
}

public class PriceRequestEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(120)] public string IdempotencyKey { get; set; } = "";
    [MaxLength(64)] public string RequestHash { get; set; } = "";
    public string OrderContextJson { get; set; } = "{}";
    [MaxLength(3)] public string Currency { get; set; } = "";
    public decimal NetAmount { get; set; }
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class PriceTraceEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid RequestId { get; set; }
    public int Step { get; set; }
    [MaxLength(8)] public string ConditionType { get; set; } = "";
    public Guid? RecordId { get; set; }
    public decimal Base { get; set; }
    public decimal Rate { get; set; }
    public decimal Amount { get; set; }
    [MaxLength(3)] public string Currency { get; set; } = "";
    public decimal BeforeAmount { get; set; }
    public decimal AfterAmount { get; set; }
    [MaxLength(200)] public string? SkipReason { get; set; }
}

public class RebateAccrualEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid AgreementId { get; set; }
    public Guid? SourceInvoiceId { get; set; }
    public decimal EligibleNet { get; set; }
    public decimal Accrual { get; set; }
    public Guid? PostedJournalId { get; set; }
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

// ── Product costing (schema: costing) ───────────────────────────────────────
public class CostEstimateEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string MaterialCode { get; set; } = "";
    [MaxLength(20)] public string Plant { get; set; } = "";
    [MaxLength(3)] public string Currency { get; set; } = "";
    [MaxLength(20)] public string CostingVersion { get; set; } = "STD";
    public decimal LotSize { get; set; } = 1m;
    public decimal MaterialCost { get; set; }
    public decimal ConversionCost { get; set; }
    public decimal StandardTotal { get; set; }
    [MaxLength(20)] public string Status { get; set; } = "Estimated";
    public DateTime EffectiveFrom { get; set; }
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class CostComponentEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid EstimateId { get; set; }
    public int Level { get; set; }
    [MaxLength(60)] public string ParentMaterial { get; set; } = "";
    [MaxLength(60)] public string ComponentMaterial { get; set; } = "";
    [MaxLength(40)] public string CostElement { get; set; } = "MATERIAL";
    public decimal Quantity { get; set; }
    public decimal UnitRate { get; set; }
    public decimal ExtendedCost { get; set; }
}

public class CostActivityRateEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(20)] public string Plant { get; set; } = "";
    [MaxLength(30)] public string CostCenter { get; set; } = "";
    [MaxLength(8)] public string ActivityType { get; set; } = "";
    [MaxLength(3)] public string Currency { get; set; } = "";
    public decimal RatePerUnit { get; set; }
    public DateTime ValidFrom { get; set; }
    public DateTime ValidTo { get; set; }
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class CostSettlementEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string ProductionOrder { get; set; } = "";
    [MaxLength(20)] public string Period { get; set; } = "";
    [MaxLength(20)] public string LedgerCode { get; set; } = "";
    [MaxLength(3)] public string Currency { get; set; } = "";
    public decimal StandardAmount { get; set; }
    public decimal ActualAmount { get; set; }
    public decimal VarianceAmount { get; set; }
    public decimal GoodQty { get; set; }
    public decimal ScrapQty { get; set; }
    [MaxLength(120)] public string IdempotencyKey { get; set; } = "";
    [MaxLength(40)] public string? PostingId { get; set; }
    [MaxLength(20)] public string Status { get; set; } = "Settled";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class CostVarianceEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid SettlementId { get; set; }
    [MaxLength(20)] public string Category { get; set; } = "TOTAL";
    public decimal StandardAmount { get; set; }
    public decimal ActualAmount { get; set; }
    public decimal VarianceAmount { get; set; }
    [MaxLength(20)] public string Status { get; set; } = "Posted";
}

public class WipBalanceEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string ProductionOrder { get; set; } = "";
    [MaxLength(20)] public string Period { get; set; } = "";
    [MaxLength(3)] public string Currency { get; set; } = "";
    public decimal OpeningBalance { get; set; }
    public decimal Debits { get; set; }
    public decimal Credits { get; set; }
    public decimal ClosingBalance { get; set; }
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

// ── Payroll rule sets (schemas: people / tax) ───────────────────────────────
public class CountryRuleSetEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(3)] public string Country { get; set; } = "";
    [MaxLength(20)] public string RuleVersion { get; set; } = "";
    public DateTime EffectiveFrom { get; set; }
    public DateTime EffectiveTo { get; set; }
    [MaxLength(20)] public string ApprovalStatus { get; set; } = "Approved";
    [MaxLength(200)] public string SourceReference { get; set; } = "";
    [MaxLength(64)] public string Checksum { get; set; } = "";
    public string RuleJson { get; set; } = "{}";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class PayrollRunEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(3)] public string Country { get; set; } = "";
    [MaxLength(10)] public string Period { get; set; } = "";
    [MaxLength(20)] public string RuleSetVersion { get; set; } = "";
    [MaxLength(64)] public string InputHash { get; set; } = "";
    public decimal GrossTotal { get; set; }
    public decimal DeductionTotal { get; set; }
    public decimal NetTotal { get; set; }
    [MaxLength(20)] public string Status { get; set; } = "Released";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class PayrollRunLineEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid RunId { get; set; }
    [MaxLength(60)] public string EmployeeId { get; set; } = "";
    [MaxLength(40)] public string LineCode { get; set; } = "";
    public decimal Basis { get; set; }
    public decimal Rate { get; set; }
    public decimal Amount { get; set; }
    [MaxLength(20)] public string EmployeeOrEmployer { get; set; } = "EMPLOYEE";
    [MaxLength(3)] public string Currency { get; set; } = "";
}

public class EosbAccrualEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string EmployeeId { get; set; } = "";
    public DateTime ServiceFrom { get; set; }
    public DateTime ServiceTo { get; set; }
    public decimal YearsOfService { get; set; }
    public decimal LastWage { get; set; }
    public decimal AccrualAmount { get; set; }
    [MaxLength(3)] public string Currency { get; set; } = "";
    [MaxLength(20)] public string TerminationType { get; set; } = "RESIGNATION";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class WpsBatchEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid RunId { get; set; }
    [MaxLength(20)] public string FormatVersion { get; set; } = "SIF";
    public int RecordCount { get; set; }
    [MaxLength(64)] public string FileHash { get; set; } = "";
    [MaxLength(20)] public string Status { get; set; } = "Generated";
    public string BankFilePayload { get; set; } = "";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class PayrollTaxRuleEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(3)] public string Country { get; set; } = "";
    [MaxLength(20)] public string RuleSetVersion { get; set; } = "";
    [MaxLength(40)] public string LineCode { get; set; } = "";
    [MaxLength(20)] public string Category { get; set; } = "GOSI";
    public decimal Rate { get; set; }
    public decimal Cap { get; set; }
}

// ── Identity policy (schema: identity) ──────────────────────────────────────
public class PermissionEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(120)] public string PermissionKey { get; set; } = "";
    [MaxLength(120)] public string Description { get; set; } = "";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class RolePermissionEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(80)] public string Role { get; set; } = "";
    [MaxLength(120)] public string PermissionKey { get; set; } = "";
    // ALLOW | DENY
    [MaxLength(10)] public string Effect { get; set; } = "ALLOW";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class OrgAssignmentEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    [MaxLength(20)] public string Dimension { get; set; } = "company";
    [MaxLength(60)] public string Value { get; set; } = "";
    public bool IncludeDescendants { get; set; } = true;
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class PolicyRuleEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(120)] public string PermissionKey { get; set; } = "";
    [MaxLength(10)] public string Effect { get; set; } = "Deny";
    public int Priority { get; set; } = 100;
    // allow-listed condition AST; empty means unconditional
    public string ConditionJson { get; set; } = "{}";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class FieldPolicyEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(120)] public string FieldName { get; set; } = "";
    [MaxLength(40)] public string Purpose { get; set; } = "*";
    // MASK | OMIT | ALLOW
    [MaxLength(10)] public string Effect { get; set; } = "MASK";
    [MaxLength(80)] public string? Role { get; set; }
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

public class StepUpChallengeEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid UserId { get; set; }
    [MaxLength(80)] public string ChallengeId { get; set; } = "";
    [MaxLength(80)] public string Nonce { get; set; } = "";
    [MaxLength(120)] public string Action { get; set; } = "";
    [MaxLength(120)] public string Audience { get; set; } = "";
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? ConsumedAtUtc { get; set; }
    [MaxLength(20)] public string Status { get; set; } = "Pending";
}

// ── KSA e-invoice submissions (schema: tax) ─────────────────────────────────
public class EInvoiceSubmissionEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string InvoiceNumber { get; set; } = "";
    [MaxLength(40)] public string InvoiceUuid { get; set; } = "";
    [MaxLength(3)] public string CountryCode { get; set; } = "SA";
    [MaxLength(40)] public string Standard { get; set; } = "";
    [MaxLength(200)] public string SellerName { get; set; } = "";
    [MaxLength(40)] public string SellerTaxId { get; set; } = "";
    [MaxLength(200)] public string BuyerName { get; set; } = "";
    [MaxLength(40)] public string BuyerTaxId { get; set; } = "";
    [MaxLength(3)] public string Currency { get; set; } = "SAR";
    public decimal NetAmount { get; set; }
    public decimal TaxRate { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public string QrBase64 { get; set; } = "";
    [MaxLength(64)] public string InvoiceHash { get; set; } = "";
    public string UblXml { get; set; } = "";
    [MaxLength(64)] public string UblHash { get; set; } = "";
    public string CryptoStamp { get; set; } = "";
    // DRAFT | SUBMITTED | ACCEPTED | REJECTED
    [MaxLength(20)] public string Status { get; set; } = "DRAFT";
    // NOT_SUBMITTED | CLEARED | REJECTED | ERROR
    [MaxLength(20)] public string ClearanceStatus { get; set; } = "NOT_SUBMITTED";
    [MaxLength(120)] public string AuthorityRef { get; set; } = "";
    public DateTime? SubmittedAtUtc { get; set; }
    public string ResponseJson { get; set; } = "{}";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

// ── SCIM 2.0 idempotency ledger (schema: identity) ──────────────────────────
public class ScimResourceEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(255)] public string? ExternalId { get; set; }
    // User | Group
    [MaxLength(40)] public string ResourceType { get; set; } = "User";
    [MaxLength(20)] public string ScimVersion { get; set; } = "2.0";
    public Guid? UserId { get; set; }
    public string ResourceJson { get; set; } = "{}";
    public int Version { get; set; } = 1;
    public DateTime? DeletedAtUtc { get; set; }
    [MaxLength(120)] public string LastActor { get; set; } = "";
    [MaxLength(40)] public string LastSource { get; set; } = "";
}
