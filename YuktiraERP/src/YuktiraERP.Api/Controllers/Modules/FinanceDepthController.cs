using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Api.Controllers.Modules;

[ApiController]
[Authorize(Policy = "PowerUserOrAbove")]
[Route("api/v1/fi")]
public class FinanceDepthController : ControllerBase
{
    private readonly YuktiraDbContext _db;
    private readonly IPhase4FinanceService _fi;

    public FinanceDepthController(YuktiraDbContext db, IPhase4FinanceService fi)
    {
        _db = db;
        _fi = fi;
    }

    private Guid GetTenantId()
    {
        var claim = User.FindFirst("tenant_id")?.Value ?? User.FindFirst("TenantId")?.Value;
        return Guid.TryParse(claim, out var g) ? g : Guid.Parse("00000000-0000-0000-0000-000000000001");
    }

    // 1. Parallel Ledgers
    [HttpGet("ledgers")]
    public async Task<IActionResult> ListLedgers([FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var tenantId = GetTenantId();
        var data = await _db.LedgerGroups.AsNoTracking().Where(l => l.TenantId == tenantId)
            .OrderBy(l => l.LedgerCode).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return Ok(new { page, pageSize, data });
    }

    public record CreateLedgerRequest(string LedgerCode, string Name, string AccountingPrinciple, string CurrencyType = "COMPANY", string CurrencyCode = "USD", bool IsLeading = false);

    [HttpPost("ledgers")]
    public async Task<IActionResult> CreateLedger([FromBody] CreateLedgerRequest req, CancellationToken ct)
    {
        var entity = new LedgerGroupEntity
        {
            TenantId = GetTenantId(),
            LedgerCode = req.LedgerCode,
            Name = req.Name,
            AccountingPrinciple = req.AccountingPrinciple,
            CurrencyType = req.CurrencyType,
            CurrencyCode = req.CurrencyCode,
            IsLeading = req.IsLeading
        };
        _db.LedgerGroups.Add(entity);
        await _db.SaveChangesAsync(ct);
        return Created($"/api/v1/fi/ledgers/{entity.Id}", entity);
    }

    public record PostLedgerRequest(string LedgerCode, string DocumentNumber, DateTime PostingDate, List<LedgerLineInput> Lines, string CurrencyCode = "USD");

    [HttpPost("ledgers/post")]
    public async Task<IActionResult> PostToLedger([FromBody] PostLedgerRequest req, CancellationToken ct)
    {
        var lines = await _fi.PostBalancedEntryAsync(GetTenantId(), req.LedgerCode, req.DocumentNumber, req.PostingDate, req.Lines, req.CurrencyCode, ct);
        return Ok(new { req.DocumentNumber, req.LedgerCode, lineCount = lines.Count, totalDebit = lines.Sum(l => l.Debit) });
    }

    public record ReverseLedgerRequest(string LedgerCode, string DocumentNumber, DateTime ReversalDate);

    [HttpPost("ledgers/reverse")]
    public async Task<IActionResult> ReverseLedgerDoc([FromBody] ReverseLedgerRequest req, CancellationToken ct)
    {
        var lines = await _fi.ReverseDocumentAsync(GetTenantId(), req.LedgerCode, req.DocumentNumber, req.ReversalDate, ct);
        return Ok(new { reversed = req.DocumentNumber, reversalDocument = lines[0].DocumentNumber, lineCount = lines.Count });
    }

    // 2. Bank Statement Import & Auto-Match
    public record ImportBankStmtRequest(string Format, string BankAccountNumber, string StatementReference, string RawContent);

    [HttpPost("bank-statements/import")]
    public async Task<IActionResult> ImportBankStatement([FromBody] ImportBankStmtRequest req, CancellationToken ct)
    {
        var import = await _fi.ImportAndAutoMatchBankStatementAsync(GetTenantId(), req.Format, req.BankAccountNumber, req.StatementReference, req.RawContent, ct);
        return Ok(import);
    }

    [HttpGet("bank-statements/{importId:guid}/lines")]
    public async Task<IActionResult> GetBankStatementLines(Guid importId, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var tenantId = GetTenantId();
        var data = await _db.ParsedBankStatementLines.AsNoTracking()
            .Where(l => l.TenantId == tenantId && l.StatementImportId == importId)
            .OrderBy(l => l.ValueDate).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return Ok(new { page, pageSize, data });
    }

    // 3. IFRS 15 Revenue Recognition
    public record ObligationInput(string Description, decimal Ssp, string Pattern = "OverTime");
    public record CreateRevenueContractRequest(string ContractNumber, string CustomerName, decimal TotalTransactionPrice, DateTime StartDate, DateTime EndDate, List<ObligationInput> Obligations);

    [HttpPost("ifrs15/contracts")]
    public async Task<IActionResult> CreateRevenueContract([FromBody] CreateRevenueContractRequest req, CancellationToken ct)
    {
        var contract = await _fi.CreateRevenueContractAsync(
            GetTenantId(), req.ContractNumber, req.CustomerName, req.TotalTransactionPrice, req.StartDate, req.EndDate,
            req.Obligations.Select(o => (o.Description, o.Ssp, o.Pattern)).ToList(), ct);
        return Ok(contract);
    }

    // 4. IFRS 16 Lease Accounting
    public record CreateLeaseRequest(string LeaseNumber, string LessorName, string AssetDescription, DateTime CommencementDate, int TermMonths, decimal MonthlyPayment, decimal AnnualDiscountRate = 0.05m);

    [HttpPost("ifrs16/leases")]
    public async Task<IActionResult> CreateLease([FromBody] CreateLeaseRequest req, CancellationToken ct)
    {
        var lease = await _fi.CreateLeaseContractAsync(
            GetTenantId(), req.LeaseNumber, req.LessorName, req.AssetDescription,
            req.CommencementDate, req.TermMonths, req.MonthlyPayment, req.AnnualDiscountRate, ct);
        return Ok(lease);
    }

    [HttpPost("ifrs16/leases/{leaseId:guid}/run-month")]
    public async Task<IActionResult> RunLeaseMonth(Guid leaseId, CancellationToken ct)
    {
        var res = await _fi.RunMonthlyLeaseScheduleAsync(GetTenantId(), leaseId, ct);
        return Ok(new { res.InterestExpense, res.PrincipalReduction, res.RouDepreciation, res.EndingLiability, res.EndingRouAsset });
    }

    // 5. Fixed Assets Lifecycle Events
    public record FixedAssetEventRequest(string AssetCode, string DepreciationArea, string EventType, decimal Amount, decimal CarryingValue, string TargetCostCenter = "", string Notes = "");

    [HttpPost("assets/events")]
    public async Task<IActionResult> RecordAssetEvent([FromBody] FixedAssetEventRequest req, CancellationToken ct)
    {
        var ev = await _fi.RecordFixedAssetEventAsync(
            GetTenantId(), req.AssetCode, req.DepreciationArea, req.EventType, req.Amount, req.CarryingValue, req.TargetCostCenter, req.Notes, ct);
        return Ok(ev);
    }

    // 6. Cash & Treasury
    [HttpGet("treasury/liquidity-forecast")]
    public async Task<IActionResult> LiquidityForecast(CancellationToken ct)
    {
        var tenantId = GetTenantId();
        var openAr = await _db.AREntries.AsNoTracking().Where(a => a.TenantId == tenantId && a.Status != "Paid")
            .SumAsync(a => a.Amount - a.ReceivedAmount, ct);
        var openAp = await _db.APEntries.AsNoTracking().Where(a => a.TenantId == tenantId && a.Status != "Paid")
            .SumAsync(a => a.Amount - a.PaidAmount, ct);
        return Ok(new { tenantId, expectedInflows = openAr, expectedOutflows = openAp, netProjectedLiquidity = openAr - openAp });
    }

    public record SepaPaymentItem(string EndToEndId, string CreditorName, string CreditorIban, decimal Amount, string Currency = "EUR");
    public record SepaPainRequest(string MessageId, string DebtorName, string DebtorIban, List<SepaPaymentItem> Payments);

    [HttpPost("treasury/sepa-pain001")]
    public IActionResult GenerateSepaPain001([FromBody] SepaPainRequest req)
    {
        var xml = _fi.GenerateSepaPain001Xml(req.MessageId, req.DebtorName, req.DebtorIban,
            req.Payments.Select(p => (p.EndToEndId, p.CreditorName, p.CreditorIban, p.Amount, p.Currency)));
        return Content(xml, "application/xml");
    }

    // 7. Financial Close Cockpit
    [HttpGet("close-cockpit")]
    public async Task<IActionResult> ListCloseTasks([FromQuery] string fiscalPeriod, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var tenantId = GetTenantId();
        var data = await _db.CloseCockpitTasks.AsNoTracking()
            .Where(t => t.TenantId == tenantId && (string.IsNullOrEmpty(fiscalPeriod) || t.FiscalPeriod == fiscalPeriod))
            .OrderBy(t => t.TaskCode).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return Ok(new { page, pageSize, data });
    }

    [HttpPost("close-cockpit/{taskId:guid}/execute")]
    public async Task<IActionResult> ExecuteCloseTask(Guid taskId, CancellationToken ct)
    {
        var task = await _fi.ExecuteCloseTaskAsync(GetTenantId(), taskId, User.Identity?.Name ?? "system", ct);
        return Ok(task);
    }

    // 8. Statutory, Consolidation & Budgeting
    [HttpGet("statutory/vat-gst-return")]
    public async Task<IActionResult> GetStatutoryReturn([FromQuery] string regime = "IN_GSTR3B", [FromQuery] string period = "2026-12", CancellationToken ct = default)
    {
        var tenantId = GetTenantId();
        var postings = await _db.LedgerPostings.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.FiscalPeriod == period)
            .ToListAsync(ct);

        var outputTax = postings.Where(p => p.AccountCode.StartsWith("22")).Sum(p => p.Credit - p.Debit);
        var inputTax = postings.Where(p => p.AccountCode.StartsWith("14")).Sum(p => p.Debit - p.Credit);
        return Ok(new { regime, period, outputTax, inputTax, netPayable = outputTax - inputTax });
    }

    [HttpGet("statutory/saft-export")]
    public async Task<IActionResult> ExportSafT([FromQuery] string period = "2026-12", CancellationToken ct = default)
    {
        var tenantId = GetTenantId();
        var count = await _db.LedgerPostings.AsNoTracking().CountAsync(p => p.TenantId == tenantId && p.FiscalPeriod == period, ct);
        var xml = $@"<?xml version=""1.0"" encoding=""UTF-8""?><AuditFile><Header><AuditFileVersion>2.00</AuditFileVersion><Period>{period}</Period><TenantId>{tenantId}</TenantId><PostingCount>{count}</PostingCount></Header></AuditFile>";
        return Content(xml, "application/xml");
    }

    [HttpGet("budgets/commitments")]
    public async Task<IActionResult> ListBudgetCommitments([FromQuery] string version = "V1", [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var tenantId = GetTenantId();
        var data = await _db.BudgetCommitments.AsNoTracking()
            .Where(b => b.TenantId == tenantId && b.BudgetVersion == version)
            .OrderBy(b => b.CostCenter).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(b => new
            {
                b.Id,
                b.BudgetVersion,
                b.FiscalYear,
                b.CostCenter,
                b.AccountCode,
                b.BudgetAmount,
                b.CommittedAmount,
                b.ActualAmount,
                AvailableAmount = b.BudgetAmount - b.CommittedAmount - b.ActualAmount
            })
            .ToListAsync(ct);
        return Ok(new { page, pageSize, data });
    }

    // ── Wave 2 depth: consolidation ──────────────────────────────────────
    public record ConsolidationOwnershipRequest(string GroupCode, string ParentEntityCode, string SubsidiaryCode,
        decimal OwnershipPercent, string Method, string FunctionalCurrency, string GroupCurrency,
        decimal AcquisitionCost = 0m, decimal NetAssetsAtAcquisition = 0m, string AcquisitionDate = "");

    [HttpPost("consolidation/ownership")]
    public async Task<IActionResult> UpsertConsolidationOwnership([FromBody] ConsolidationOwnershipRequest req, CancellationToken ct)
        => Ok(await _fi.UpsertConsolidationOwnershipAsync(GetTenantId(), req.GroupCode, req.ParentEntityCode,
            req.SubsidiaryCode, req.OwnershipPercent, req.Method, req.FunctionalCurrency, req.GroupCurrency,
            req.AcquisitionCost, req.NetAssetsAtAcquisition, ct));

    public record ConsolidationRunRequest(string GroupCode, string FiscalPeriod, string GroupCurrency,
        List<ConsolidationEntityInput> Entities, List<ConsolidationIntercompanyInput> Intercompany);

    [HttpPost("consolidation/run")]
    public async Task<IActionResult> RunConsolidation([FromBody] ConsolidationRunRequest req, CancellationToken ct)
        => Ok(await _fi.RunConsolidationAsync(GetTenantId(), req.GroupCode, req.FiscalPeriod, req.GroupCurrency,
            req.Entities, req.Intercompany ?? new List<ConsolidationIntercompanyInput>(), "system", ct));

    // ── Wave 2 depth: component depreciation / impairment ────────────────
    public record AssetComponentRequest(string AssetCode, string ComponentCode, string Description,
        decimal AcquisitionCost, int UsefulLifeMonths, decimal ResidualValue = 0m,
        string DepreciationMethod = "STRAIGHT_LINE", DateTime? InServiceDate = null);

    [HttpPost("assets/components")]
    public async Task<IActionResult> RegisterAssetComponent([FromBody] AssetComponentRequest req, CancellationToken ct)
        => Ok(await _fi.RegisterAssetComponentAsync(GetTenantId(), req.AssetCode, req.ComponentCode, req.Description,
            req.AcquisitionCost, req.UsefulLifeMonths, req.ResidualValue, req.DepreciationMethod, ct));

    [HttpPost("assets/components/depreciation")]
    public async Task<IActionResult> RunComponentDepreciation([FromQuery] string assetCode, [FromQuery] string period,
        [FromQuery] string area = "01_IFRS", CancellationToken ct = default)
        => Ok(await _fi.RunComponentDepreciationAsync(GetTenantId(), assetCode, period, area, ct));

    public record ComponentImpairmentRequest(string AssetCode, string ComponentCode, string Period,
        decimal ImpairmentAmount, string DepreciationArea = "01_IFRS");

    [HttpPost("assets/components/impairment")]
    public async Task<IActionResult> RecordComponentImpairment([FromBody] ComponentImpairmentRequest req, CancellationToken ct)
        => Ok(await _fi.RecordComponentImpairmentAsync(GetTenantId(), req.AssetCode, req.ComponentCode,
            req.Period, req.ImpairmentAmount, req.DepreciationArea, ct));

    // ── Wave 2 depth: budget control ─────────────────────────────────────
    public record BudgetLineRequest(string BudgetVersion, string FiscalYear, string CostCenter,
        string AccountCode, decimal BudgetAmount);

    [HttpPost("budgets/lines")]
    public async Task<IActionResult> UpsertBudgetLine([FromBody] BudgetLineRequest req, CancellationToken ct)
        => Ok(await _fi.UpsertBudgetLineAsync(GetTenantId(), req.BudgetVersion, req.FiscalYear, req.CostCenter,
            req.AccountCode, req.BudgetAmount, ct));

    public record ReserveBudgetRequest(Guid BudgetLineId, string DocumentNumber, decimal Amount,
        string ReservedBy, DateTime? ExpiresAtUtc = null);

    [HttpPost("budgets/reserve")]
    public async Task<IActionResult> ReserveBudget([FromBody] ReserveBudgetRequest req, CancellationToken ct)
        => Ok(await _fi.ReserveBudgetAsync(GetTenantId(), req.BudgetLineId, req.DocumentNumber, req.Amount,
            req.ReservedBy, req.ExpiresAtUtc, ct));

    [HttpPost("budgets/{encumbranceId:guid}/release")]
    public async Task<IActionResult> ReleaseBudget(Guid encumbranceId, CancellationToken ct)
        => Ok(await _fi.ReleaseBudgetAsync(GetTenantId(), encumbranceId, ct));

    [HttpPost("budgets/{encumbranceId:guid}/consume")]
    public async Task<IActionResult> ConsumeBudget(Guid encumbranceId, CancellationToken ct)
        => Ok(await _fi.ConsumeBudgetAsync(GetTenantId(), encumbranceId, ct));

    [HttpGet("budgets/availability")]
    public async Task<IActionResult> GetBudgetAvailability([FromQuery] string budgetVersion, [FromQuery] string fiscalYear,
        [FromQuery] string costCenter, [FromQuery] string accountCode, CancellationToken ct = default)
    {
        var (budget, committed, actual, available) = await _fi.GetBudgetAvailabilityAsync(GetTenantId(),
            budgetVersion, fiscalYear, costCenter, accountCode, ct);
        return Ok(new { budget, committed, actual, available });
    }

    // ── Wave 2 depth: import quarantine ──────────────────────────────────
    [HttpGet("imports/quarantine")]
    public async Task<IActionResult> ListQuarantine([FromQuery] string? importType = null, CancellationToken ct = default)
        => Ok(await _fi.ListQuarantineAsync(GetTenantId(), importType, ct));

    // ── Wave 2 depth: statutory artifacts ────────────────────────────────
    public record StatutoryArtifactRequest(string ArtifactType, string Regime, string FiscalPeriod);

    [HttpPost("statutory-artifacts")]
    public async Task<IActionResult> GenerateStatutoryArtifact([FromBody] StatutoryArtifactRequest req, CancellationToken ct)
        => Ok(await _fi.GenerateStatutoryArtifactAsync(GetTenantId(), req.ArtifactType, req.Regime, req.FiscalPeriod, ct));
}
