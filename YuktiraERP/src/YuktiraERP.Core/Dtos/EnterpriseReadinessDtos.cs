namespace YuktiraERP.Core.Dtos;

// ── Condition pricing (Wave 1D / 068) ───────────────────────────────────────
public sealed record PriceContext(
    string MaterialCode,
    string MaterialGroup,
    string CustomerCode,
    string CustomerGroup,
    string SalesOrg,
    string DistributionChannel,
    string Plant,
    decimal Quantity,
    string Uom,
    string Currency,
    decimal? BaseUnitPrice = null);

public sealed record PriceTraceStep(
    int Step,
    string ConditionType,
    Guid? RecordId,
    decimal Base,
    decimal Rate,
    decimal Amount,
    string Currency,
    decimal BeforeAmount,
    decimal AfterAmount,
    string? SkipReason);

public sealed record ConditionPricingResult(
    bool Success,
    decimal BaseAmount,
    decimal NetAmount,
    decimal TaxAmount,
    decimal RebateAccrual,
    string Currency,
    IReadOnlyList<PriceTraceStep> Trace,
    IReadOnlyList<string> Errors);

public sealed record CreateConditionRecordRequest(
    string ConditionTypeCode,
    string SequenceCode,
    int Priority,
    string Currency,
    string Uom,
    DateTime ValidFrom,
    DateTime ValidTo,
    string CustomerCode = "*",
    string CustomerGroup = "*",
    string MaterialCode = "*",
    string MaterialGroup = "*",
    string SalesOrg = "*",
    string DistributionChannel = "*",
    string Plant = "*",
    decimal Rate = 0m,
    decimal Amount = 0m,
    decimal PercentageValue = 0m,
    decimal PerUnit = 0m,
    IReadOnlyList<ConditionScaleInput>? Scales = null);

public sealed record ConditionScaleInput(decimal FromQuantity, decimal Rate, decimal Amount);

public sealed record RebateSettlementRequest(
    Guid AgreementId,
    Guid SourceInvoiceId,
    decimal EligibleNet,
    string Currency,
    string FiscalPeriod,
    string LedgerCode = "0L",
    decimal? AgreementCap = null,
    DateTime? AsOf = null);

public sealed record RebateSettlementResult(
    bool Success,
    Guid? AccrualId,
    Guid? PostedJournalId,
    decimal SettledAmount,
    bool Replayed,
    string? Error);

// ── Product costing close (Wave 1D / 069) ───────────────────────────────────
public sealed record BomComponentInput(
    string ComponentMaterial,
    decimal QuantityPer,
    decimal UnitCost,
    string? ParentMaterial = null,
    decimal ScrapPercent = 0m);

public sealed record RoutingOperationInput(
    string OperationId,
    string WorkCenter,
    string CostCenter,
    string ActivityType,
    decimal Hours,
    decimal? RatePerUnit = null);

public sealed record CostRollupRequest(
    string MaterialCode,
    string Plant,
    string Currency,
    decimal LotSize,
    IReadOnlyList<BomComponentInput> Components,
    IReadOnlyList<RoutingOperationInput> Operations,
    string CostingVersion = "STD",
    DateTime? AsOf = null);

public sealed record CostComponentResult(
    int Level,
    string ParentMaterial,
    string ComponentMaterial,
    string CostElement,
    decimal Quantity,
    decimal UnitRate,
    decimal ExtendedCost);

public sealed record CostRollupResult(
    bool Success,
    Guid? EstimateId,
    decimal MaterialCost,
    decimal ConversionCost,
    decimal StandardTotal,
    IReadOnlyList<CostComponentResult> Components,
    IReadOnlyList<string> Errors);

public sealed record CostSettlementRequest(
    string ProductionOrder,
    string Period,
    string LedgerCode,
    decimal StandardAmount,
    decimal ActualAmount,
    decimal GoodQty,
    decimal ScrapQty,
    string IdempotencyKey,
    string Currency = "USD");

public sealed record CostSettlementResult(
    bool Success,
    Guid? SettlementId,
    string? PostingId,
    decimal VarianceAmount,
    string Status,
    string? Error);

// ── KSA / Gulf payroll rule sets (Wave 1D / 070) ────────────────────────────
public sealed record RegisterRuleSetRequest(
    string Country,
    string Version,
    DateTime EffectiveFrom,
    DateTime EffectiveTo,
    string SourceReference,
    string RuleJson,
    string ApprovalStatus = "Approved");

public sealed record CountryRuleSetDto(
    Guid Id,
    string Country,
    string Version,
    DateTime EffectiveFrom,
    DateTime EffectiveTo,
    string ApprovalStatus,
    string SourceReference,
    string Checksum);

public sealed record EmployeePayrollInput(
    string EmployeeId,
    decimal BasicPay,
    decimal Allowances,
    bool IsCitizen = true,
    decimal RetroAdjustment = 0m);

public sealed record PayrollRunRequest(
    string Country,
    string Period,
    DateTime AsOf,
    string? RuleSetVersion,
    IReadOnlyList<EmployeePayrollInput> Employees);

public sealed record PayrollRunLineDto(
    string EmployeeId,
    string LineCode,
    decimal Basis,
    decimal Rate,
    decimal Amount,
    string EmployeeOrEmployer,
    string Currency);

public sealed record PayrollRunResult(
    bool Success,
    Guid? RunId,
    string Country,
    string Period,
    string? RuleSetVersion,
    IReadOnlyList<PayrollRunLineDto> Lines,
    string? Error);

public sealed record EosbRequest(
    string EmployeeId,
    DateTime ServiceFrom,
    DateTime ServiceTo,
    decimal LastWage,
    string Currency,
    string TerminationType = "RESIGNATION");

public sealed record EosbAccrualResult(
    bool Success,
    Guid? AccrualId,
    decimal YearsOfService,
    decimal AccrualAmount,
    string Currency,
    string? Error);

public sealed record WpsBatchResult(
    bool Success,
    Guid? BatchId,
    int RecordCount,
    string FileHash,
    string Status,
    string BankFile,
    string? Error);

// ── Normalized identity policy (Wave 1C / 071) ──────────────────────────────
public sealed record Actor(
    Guid TenantId,
    Guid UserId,
    string Username,
    IReadOnlyCollection<string> Roles);

public sealed record ResourceScope(
    string? CompanyCode = null,
    string? Plant = null,
    string? Warehouse = null,
    string? CostCenter = null,
    string? SalesOrg = null);

public sealed record AuthorizationDecision(
    bool Allowed,
    string Reason,
    bool RequiresStepUp = false);

public sealed record StepUpChallenge(
    string ChallengeId,
    string Nonce,
    string Action,
    string Audience,
    DateTime ExpiresAtUtc);

public sealed record FieldPolicyResult(
    IReadOnlyDictionary<string, object?> Payload,
    IReadOnlyList<string> MaskedFields,
    IReadOnlyList<string> OmittedFields);
