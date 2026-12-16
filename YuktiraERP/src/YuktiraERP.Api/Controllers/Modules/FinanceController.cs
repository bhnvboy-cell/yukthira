using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Api.Filters;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Security;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Api.Controllers.Modules;

[ApiController]
[Route("api/fi/[controller]")]
[Authorize]
[RequireAuthority("FI", Authority.Display)]
public class FinanceController : ControllerBase
{
    private readonly YuktiraDbContext _db;
    private readonly IAccountingService _accounting;
    private readonly ITenantContext _tenant;

    public FinanceController(YuktiraDbContext db, IAccountingService accounting, ITenantContext tenant)
    {
        _db = db;
        _accounting = accounting;
        _tenant = tenant;
    }

    [HttpGet("accounts")]
    public async Task<IActionResult> GetAccounts([FromQuery] int page = 1, [FromQuery] int pageSize = 200)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 500);
        var accounts = await _db.Accounts.AsNoTracking()
            .Where(a => a.IsActive)
            .OrderBy(a => a.AccountCode)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        return Ok(new { data = accounts, page, pageSize, tenantId = _tenant.TenantId });
    }

    [HttpGet("ledger")]
    public async Task<IActionResult> GetLedger()
    {
        var entries = await _db.GeneralLedgerEntries
            .Where(e => e.TenantId == _tenant.TenantId)
            .OrderByDescending(e => e.EntryDate)
            .Take(500)
            .ToListAsync();
        return Ok(new { data = entries, tenantId = _tenant.TenantId });
    }

    [HttpPost("journal")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Post)]
    public async Task<IActionResult> PostJournal([FromBody] JournalPostingRequest request)
    {
        try
        {
            await _accounting.PostJournalEntryAsync(request);
            return Ok(new { success = true, tenantId = _tenant.TenantId });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("trial-balance")]
    public async Task<IActionResult> TrialBalance([FromQuery] DateTime? asOfDate)
    {
        var result = await _accounting.GetTrialBalanceAsync(_tenant.TenantId, asOfDate);
        return Ok(new { data = result, tenantId = _tenant.TenantId });
    }

    [HttpGet("profit-loss")]
    public async Task<IActionResult> ProfitLoss([FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var fromDate = from ?? DateTime.Today.AddMonths(-1);
        var toDate = to ?? DateTime.Today;
        var result = await _accounting.GetProfitAndLossAsync(_tenant.TenantId, fromDate, toDate);
        return Ok(new { data = result, fromDate, toDate, tenantId = _tenant.TenantId });
    }

    [HttpGet("balance-sheet")]
    public async Task<IActionResult> BalanceSheet([FromQuery] DateTime? asOfDate)
    {
        var date = asOfDate ?? DateTime.Today;
        var result = await _accounting.GetBalanceSheetAsync(_tenant.TenantId, date);
        return Ok(new { data = result, asOfDate = date, tenantId = _tenant.TenantId });
    }

    [HttpGet("ap")]
    public async Task<IActionResult> GetAP([FromQuery] int page = 1, [FromQuery] int pageSize = 200)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 500);
        var items = await _db.APEntries.AsNoTracking()
            .Where(e => e.TenantId == _tenant.TenantId)
            .OrderByDescending(e => e.Date)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        return Ok(new { data = items, page, pageSize, tenantId = _tenant.TenantId });
    }

    [HttpPost("ap")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Post)]
    public async Task<IActionResult> CreateAP([FromBody] APEntryEntity model)
    {
        model.Id = Guid.NewGuid();
        model.TenantId = _tenant.TenantId;
        model.DocumentNumber = string.IsNullOrEmpty(model.DocumentNumber) ? $"AP-{DateTime.Now:yyyyMMdd}-{Guid.NewGuid():N}"[..18] : model.DocumentNumber;
        if (model.Date != default) model.Date = DateTime.SpecifyKind(model.Date, DateTimeKind.Utc);
        _db.APEntries.Add(model);
        await _db.SaveChangesAsync();
        return Ok(new { success = true, id = model.Id, documentNumber = model.DocumentNumber, tenantId = _tenant.TenantId });
    }

    [HttpGet("ar")]
    public async Task<IActionResult> GetAR([FromQuery] int page = 1, [FromQuery] int pageSize = 200)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 500);
        var items = await _db.AREntries.AsNoTracking()
            .Where(e => e.TenantId == _tenant.TenantId)
            .OrderByDescending(e => e.Date)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        return Ok(new { data = items, page, pageSize, tenantId = _tenant.TenantId });
    }

    [HttpPost("ar")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Post)]
    public async Task<IActionResult> CreateAR([FromBody] AREntryEntity model)
    {
        model.Id = Guid.NewGuid();
        model.TenantId = _tenant.TenantId;
        model.DocumentNumber = string.IsNullOrEmpty(model.DocumentNumber) ? $"AR-{DateTime.Now:yyyyMMdd}-{Guid.NewGuid():N}"[..18] : model.DocumentNumber;
        if (model.Date != default) model.Date = DateTime.SpecifyKind(model.Date, DateTimeKind.Utc);
        _db.AREntries.Add(model);
        await _db.SaveChangesAsync();
        return Ok(new { success = true, id = model.Id, documentNumber = model.DocumentNumber, tenantId = _tenant.TenantId });
    }

    // ── Finance loop endpoints: AP/AR aging ──
    [HttpGet("aging/ap")]
    public async Task<IActionResult> ApAging([FromQuery] DateTime? asOf)
    {
        var result = await _accounting.GetAccountsPayableAgingAsync(_tenant.TenantId, asOf ?? DateTime.Today);
        return Ok(new { data = result, tenantId = _tenant.TenantId });
    }

    [HttpGet("aging/ar")]
    public async Task<IActionResult> ArAging([FromQuery] DateTime? asOf)
    {
        var result = await _accounting.GetAccountsReceivableAgingAsync(_tenant.TenantId, asOf ?? DateTime.Today);
        return Ok(new { data = result, tenantId = _tenant.TenantId });
    }

    // ── Payments ──
    [HttpPost("payments")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Post)]
    public async Task<IActionResult> PostPayment([FromBody] PaymentRequest request)
    {
        try
        {
            await _accounting.PostPaymentAsync(_tenant.TenantId, request);
            return Ok(new { success = true, tenantId = _tenant.TenantId });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpGet("payments")]
    public async Task<IActionResult> GetPayments([FromQuery] int limit = 50)
    {
        var result = await _accounting.GetPaymentHistoryAsync(_tenant.TenantId, limit);
        return Ok(new { data = result, tenantId = _tenant.TenantId });
    }

    // ── Period close ──
    [HttpPost("periods/open")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Approve)]
    public async Task<IActionResult> OpenPeriod([FromBody] PeriodCloseRequest request)
    {
        try
        {
            await _accounting.OpenPeriodAsync(_tenant.TenantId, request);
            return Ok(new { success = true, tenantId = _tenant.TenantId });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("periods/{period}/close")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Approve)]
    public async Task<IActionResult> ClosePeriod(string period)
    {
        try
        {
            await _accounting.ClosePeriodAsync(_tenant.TenantId, period, User.Identity?.Name ?? "");
            return Ok(new { success = true, tenantId = _tenant.TenantId });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpGet("periods")]
    public async Task<IActionResult> GetPeriods()
    {
        var result = await _accounting.GetFiscalPeriodsAsync(_tenant.TenantId);
        return Ok(new { data = result, tenantId = _tenant.TenantId });
    }

    // ── Bank reconciliation ──
    [HttpPost("bank-reconciliation")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Post)]
    public async Task<IActionResult> PostBankReconciliation([FromBody] BankReconciliationRequest request)
    {
        try
        {
            await _accounting.PostBankReconciliationAsync(_tenant.TenantId, request);
            return Ok(new { success = true, tenantId = _tenant.TenantId });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpGet("bank-reconciliation")]
    public async Task<IActionResult> GetBankReconciliations([FromQuery] int limit = 50)
    {
        var result = await _accounting.GetBankReconciliationsAsync(_tenant.TenantId, limit);
        return Ok(new { data = result, tenantId = _tenant.TenantId });
    }

    // ── Depreciation ──
    [HttpPost("depreciation/run")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Post)]
    public async Task<IActionResult> RunDepreciation([FromBody] DepreciationRunRequest request)
    {
        try
        {
            await _accounting.RunDepreciationAsync(_tenant.TenantId, request);
            return Ok(new { success = true, tenantId = _tenant.TenantId });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpGet("depreciation")]
    public async Task<IActionResult> GetDepreciation([FromQuery] string? period = null)
    {
        var result = await _accounting.GetDepreciationScheduleAsync(_tenant.TenantId, period);
        return Ok(new { data = result, tenantId = _tenant.TenantId });
    }

    [HttpGet("fixed-assets")]
    public async Task<IActionResult> GetFixedAssets()
    {
        var items = await _db.FixedAssets.OrderByDescending(a => a.PurchaseDate).ToListAsync();
        return Ok(new { data = items, tenantId = _tenant.TenantId });
    }

    [HttpPost("fixed-assets")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Create)]
    public async Task<IActionResult> CreateFixedAsset([FromBody] FixedAssetEntity model)
    {
        model.Id = Guid.NewGuid();
        model.AssetCode = string.IsNullOrEmpty(model.AssetCode) ? $"FA-{DateTime.Now:yyyyMMdd}-{Guid.NewGuid():N}"[..18] : model.AssetCode;
        if (model.PurchaseDate != default) model.PurchaseDate = DateTime.SpecifyKind(model.PurchaseDate, DateTimeKind.Utc);
        try { model.ValidateLifecycle(); }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
        _db.FixedAssets.Add(model);
        await _db.SaveChangesAsync();
        return Ok(new { success = true, id = model.Id, assetCode = model.AssetCode, tenantId = _tenant.TenantId });
    }

    [HttpGet("fixed-assets/{id:guid}")]
    public async Task<IActionResult> GetFixedAsset(Guid id)
    {
        var item = await _db.FixedAssets.FirstOrDefaultAsync(a => a.Id == id);
        return item == null ? NotFound() : Ok(new { data = item, tenantId = _tenant.TenantId });
    }

    [HttpPut("fixed-assets/{id:guid}")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Change)]
    public async Task<IActionResult> UpdateFixedAsset(Guid id, [FromBody] FixedAssetEntity model)
    {
        var item = await _db.FixedAssets.FirstOrDefaultAsync(a => a.Id == id);
        if (item == null) return NotFound();
        try { model.ValidateLifecycle(); }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }

        item.AssetName = model.AssetName;
        item.Category = model.Category;
        item.Cost = model.Cost;
        item.SalvageValue = model.SalvageValue;
        item.UsefulLifeYears = model.UsefulLifeYears;
        item.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return Ok(new { success = true, id = item.Id, tenantId = _tenant.TenantId });
    }

    [HttpPost("fixed-assets/{id:guid}/dispose")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Post)]
    public async Task<IActionResult> DisposeFixedAsset(Guid id)
    {
        var item = await _db.FixedAssets.FirstOrDefaultAsync(a => a.Id == id);
        if (item == null) return NotFound();
        if (item.Status != "Active") return BadRequest(new { error = $"Asset is {item.Status}; only Active assets can be disposed" });

        var bookValue = item.BookValue(DateTime.UtcNow);
        item.MarkScrapped();
        item.UpdatedAt = DateTime.UtcNow;

        await _accounting.PostJournalEntryAsync(new JournalPostingRequest
        {
            DocumentNumber = item.AssetCode,
            EntryDate = DateTime.UtcNow,
            Reference = "F-ASSET-DISPOSE",
            Description = $"Disposal of fixed asset {item.AssetCode} ({item.AssetName}) at book value",
            Lines = new List<JournalLine>
            {
                new() { AccountCode = "1400", Debit = bookValue },
                new() { AccountCode = "1300", Credit = bookValue }
            }
        });

        await _db.SaveChangesAsync();
        return Ok(new { success = true, id = item.Id, status = item.Status, bookValue, tenantId = _tenant.TenantId });
    }

    [HttpPost("fixed-assets/{id:guid}/transfer")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Post)]
    public async Task<IActionResult> TransferFixedAsset(Guid id, [FromBody] AssetTransferRequest request)
    {
        var item = await _db.FixedAssets.FirstOrDefaultAsync(a => a.Id == id);
        if (item == null) return NotFound();
        if (item.Status == "Scrapped") return BadRequest(new { error = "Scrapped assets cannot be transferred" });
        if (string.IsNullOrWhiteSpace(request.ToDepartment)) return BadRequest(new { error = "Target department is required" });

        var bookValue = item.BookValue(DateTime.UtcNow);
        item.MarkTransferred();
        item.UpdatedAt = DateTime.UtcNow;

        await _accounting.PostJournalEntryAsync(new JournalPostingRequest
        {
            DocumentNumber = item.AssetCode,
            EntryDate = DateTime.UtcNow,
            Reference = "F-ASSET-TRANSFER",
            Description = $"Transfer of fixed asset {item.AssetCode} to {request.ToDepartment} (book value)",
            Lines = new List<JournalLine>
            {
                new() { AccountCode = "1300", Debit = bookValue },
                new() { AccountCode = "1300", Credit = bookValue }
            }
        });

        await _db.SaveChangesAsync();
        return Ok(new { success = true, id = item.Id, status = item.Status, toDepartment = request.ToDepartment, bookValue, tenantId = _tenant.TenantId });
    }

    public class AssetTransferRequest { public string ToDepartment { get; set; } = ""; }

    [HttpPost("ap/{id:guid}/pay")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Post)]
    public async Task<IActionResult> PayAP(Guid id)
    {
        var entry = await _db.APEntries.FindAsync(id);
        if (entry == null) return NotFound();
        if (entry.Status == "Paid") return BadRequest(new { error = "Entry is already paid" });

        entry.Status = "Paid";
        entry.PaidAmount = entry.Amount;
        entry.UpdatedAt = DateTime.UtcNow;

        await _accounting.PostJournalEntryAsync(new JournalPostingRequest
        {
            DocumentNumber = entry.DocumentNumber,
            EntryDate = DateTime.UtcNow,
            Reference = "F-03",
            Description = $"AP payment to {entry.VendorName}",
            Lines = new List<JournalLine>
            {
                new() { AccountCode = "2000", Debit = entry.Amount },
                new() { AccountCode = "1010", Credit = entry.Amount }
            }
        });

        await _db.SaveChangesAsync();
        return Ok(new { success = true, id = entry.Id, status = entry.Status, amount = entry.Amount, tenantId = _tenant.TenantId });
    }

    [HttpPost("ar/{id:guid}/pay")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Post)]
    public async Task<IActionResult> PayAR(Guid id)
    {
        var entry = await _db.AREntries.FindAsync(id);
        if (entry == null) return NotFound();
        if (entry.Status == "Paid") return BadRequest(new { error = "Entry is already paid" });

        try { entry.ApplyReceipt(entry.Amount); }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
        entry.Status = "Paid";
        entry.UpdatedAt = DateTime.UtcNow;

        await _accounting.PostJournalEntryAsync(new JournalPostingRequest
        {
            DocumentNumber = entry.DocumentNumber,
            EntryDate = DateTime.UtcNow,
            Reference = "F-28",
            Description = $"AR payment received from {entry.CustomerName}",
            Lines = new List<JournalLine>
            {
                new() { AccountCode = "1010", Debit = entry.Amount },
                new() { AccountCode = "1100", Credit = entry.Amount }
            }
        });

        await _db.SaveChangesAsync();
        return Ok(new { success = true, id = entry.Id, status = entry.Status, amount = entry.Amount, tenantId = _tenant.TenantId });
    }

    // ── AR Dunning Run (F150) ──
    [HttpPost("dunning/run")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Post)]
    public async Task<IActionResult> RunArDunning([FromQuery] DateTime? asOf)
    {
        var cutoff = asOf ?? DateTime.UtcNow;
        var openAr = await _db.AREntries
            .Where(a => a.TenantId == _tenant.TenantId && a.Status != "Paid" && a.Amount > a.ReceivedAmount)
            .ToListAsync();

        var notices = new List<object>();
        foreach (var ar in openAr)
        {
            var daysOverdue = (int)(cutoff - ar.Date).TotalDays - 30;
            if (daysOverdue <= 0) continue;

            var level = daysOverdue > 60 ? 3 : daysOverdue > 30 ? 2 : 1;
            ar.Status = $"Dunning-L{level}";
            ar.UpdatedAt = DateTime.UtcNow;
            notices.Add(new
            {
                ar.Id,
                ar.DocumentNumber,
                ar.CustomerName,
                Outstanding = ar.Amount - ar.ReceivedAmount,
                DaysOverdue = daysOverdue,
                DunningLevel = level
            });
        }

        if (notices.Count > 0)
            await _db.SaveChangesAsync();

        return Ok(new { success = true, noticesGenerated = notices.Count, notices, tenantId = _tenant.TenantId });
    }

    // ── Batch AP Payment Run (F110) ──
    [HttpPost("payment-run")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Post)]
    public async Task<IActionResult> ExecuteApPaymentRun([FromBody] BatchPaymentRunRequest request)
    {
        if (request.MaxAmount <= 0)
            return BadRequest(new { error = "MaxAmount must be greater than zero" });

        var openAp = await _db.APEntries
            .Where(a => a.TenantId == _tenant.TenantId && a.Status != "Paid" && a.Amount > a.PaidAmount)
            .OrderBy(a => a.Date)
            .ToListAsync();

        var batchId = $"PAYRUN-{DateTime.UtcNow:yyyyMMddHHmmss}";
        var remainingBudget = request.MaxAmount;
        var paidItems = new List<object>();
        decimal totalPaid = 0m;

        foreach (var ap in openAp)
        {
            var due = ap.Amount - ap.PaidAmount;
            if (due <= 0 || due > remainingBudget) continue;

            ap.PaidAmount += due;
            ap.Status = "Paid";
            ap.UpdatedAt = DateTime.UtcNow;
            remainingBudget -= due;
            totalPaid += due;

            _db.Payments.Add(new PaymentEntity
            {
                TenantId = _tenant.TenantId,
                PaymentNumber = $"{batchId}-{paidItems.Count + 1:D3}",
                Date = DateTime.UtcNow,
                PartyName = ap.VendorName,
                Type = "AP-Batch",
                Reference = ap.DocumentNumber,
                Amount = due,
                Method = string.IsNullOrWhiteSpace(request.Method) ? "ACH" : request.Method,
                Status = "Posted"
            });

            paidItems.Add(new { ap.DocumentNumber, ap.VendorName, AmountPaid = due });
        }

        if (totalPaid > 0)
        {
            var apAcct = await ResolveAccountAsync("WRX", "*", "2000");
            var bankAcct = await ResolveAccountAsync("BANK", "*", "1010");
            await _accounting.PostJournalEntryAsync(new JournalPostingRequest
            {
                DocumentNumber = batchId,
                EntryDate = DateTime.UtcNow,
                Reference = "F110",
                Description = $"Batch AP payment run ({paidItems.Count} invoices)",
                Lines = new List<JournalLine>
                {
                    new() { AccountCode = apAcct, Debit = totalPaid },
                    new() { AccountCode = bankAcct, Credit = totalPaid }
                }
            });
            await _db.SaveChangesAsync();
        }

        return Ok(new { success = true, batchId, paidCount = paidItems.Count, totalPaid, method = request.Method ?? "ACH", items = paidItems, tenantId = _tenant.TenantId });
    }

    // ── Landed Cost Allocation ──
    [HttpPost("landed-cost")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Post)]
    public async Task<IActionResult> AllocateLandedCost([FromBody] LandedCostRequest request)
    {
        var totalAdded = request.FreightCost + request.CustomsDuty;
        if (totalAdded <= 0)
            return BadRequest(new { error = "Total landed cost must be greater than zero" });

        var balances = await _db.StockBalances
            .Where(s => s.TenantId == _tenant.TenantId && s.MaterialCode == request.MaterialCode && s.Quantity > 0)
            .ToListAsync();

        if (balances.Count == 0)
            return NotFound(new { error = $"No active stock balances found for material {request.MaterialCode}" });

        var totalQty = balances.Sum(b => b.Quantity);
        foreach (var b in balances)
        {
            var share = Math.Round(totalAdded * (b.Quantity / totalQty), 2);
            b.TotalValue += share;
            b.UnitPrice = Math.Round(b.TotalValue / b.Quantity, 4);
        }

        var invAcct = await ResolveAccountAsync("BSX", request.ValuationClass ?? "*", "1200");
        var clearingAcct = await ResolveAccountAsync("WRX", "*", "2000");

        await _accounting.PostJournalEntryAsync(new JournalPostingRequest
        {
            DocumentNumber = string.IsNullOrWhiteSpace(request.Reference) ? $"LC-{DateTime.UtcNow:yyyyMMddHHmmss}" : request.Reference,
            EntryDate = DateTime.UtcNow,
            Reference = request.Reference ?? "LANDED-COST",
            Description = $"Landed cost allocation for {request.MaterialCode} (Freight: {request.FreightCost}, Customs: {request.CustomsDuty})",
            Lines = new List<JournalLine>
            {
                new() { AccountCode = invAcct, Debit = totalAdded },
                new() { AccountCode = clearingAcct, Credit = totalAdded }
            }
        });

        await _db.SaveChangesAsync();
        return Ok(new { success = true, materialCode = request.MaterialCode, allocatedAmount = totalAdded, updatedBatches = balances.Count, inventoryAccount = invAcct, clearingAccount = clearingAcct, tenantId = _tenant.TenantId });
    }

    // ── Configurable Account Determination (OBYC / VKOA) ──
    [HttpGet("account-determination")]
    public async Task<IActionResult> GetAccountDeterminationRules()
    {
        var rules = await _db.AccountDeterminationRules.AsNoTracking()
            .Where(r => r.TenantId == _tenant.TenantId && r.IsActive)
            .OrderBy(r => r.TransactionKey).ThenBy(r => r.ValuationClass)
            .ToListAsync();
        return Ok(new { data = rules, tenantId = _tenant.TenantId });
    }

    [HttpPost("account-determination")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Configure)]
    public async Task<IActionResult> UpsertAccountDeterminationRule([FromBody] AccountDeterminationRuleRequest request)
    {
        var key = request.TransactionKey.Trim().ToUpperInvariant();
        var valClass = string.IsNullOrWhiteSpace(request.ValuationClass) ? "*" : request.ValuationClass.Trim().ToUpperInvariant();
        var existing = await _db.AccountDeterminationRules
            .FirstOrDefaultAsync(r => r.TenantId == _tenant.TenantId && r.TransactionKey == key && r.ValuationClass == valClass);

        if (existing == null)
        {
            existing = new AccountDeterminationRuleEntity
            {
                TenantId = _tenant.TenantId,
                TransactionKey = key,
                ValuationClass = valClass,
                AccountCode = request.AccountCode.Trim(),
                Description = request.Description ?? "",
                IsActive = true
            };
            _db.AccountDeterminationRules.Add(existing);
        }
        else
        {
            existing.AccountCode = request.AccountCode.Trim();
            existing.Description = request.Description ?? existing.Description;
            existing.IsActive = true;
        }

        await _db.SaveChangesAsync();
        return Ok(new { success = true, data = existing, tenantId = _tenant.TenantId });
    }

    // ── Enterprise Org Structure (OX02) & Intercompany Clearing (OBYA) ──
    [HttpGet("org-structure")]
    public async Task<IActionResult> GetOrgStructure()
    {
        var orgs = await _db.OrgStructures.AsNoTracking()
            .Where(o => o.TenantId == _tenant.TenantId && o.IsActive)
            .OrderBy(o => o.CompanyCode).ThenBy(o => o.PlantCode)
            .ToListAsync();
        return Ok(new { data = orgs, tenantId = _tenant.TenantId });
    }

    [HttpPost("org-structure")]
    [Authorize(Policy = "AdminOrAbove")]
    [RequireAuthority("FI", Authority.Configure)]
    public async Task<IActionResult> UpsertOrgStructure([FromBody] OrgStructureEntity request)
    {
        request.Id = Guid.NewGuid();
        request.TenantId = _tenant.TenantId;
        _db.OrgStructures.Add(request);
        await _db.SaveChangesAsync();
        return Ok(new { success = true, data = request, tenantId = _tenant.TenantId });
    }

    [HttpPost("intercompany-clear")]
    [Authorize(Policy = "PowerUserOrAbove")]
    [RequireAuthority("FI", Authority.Post)]
    public async Task<IActionResult> PostIntercompanyClearing([FromBody] IntercompanyClearingRequest request)
    {
        if (request.Amount <= 0 || string.IsNullOrWhiteSpace(request.FromCompanyCode) || string.IsNullOrWhiteSpace(request.ToCompanyCode))
            return BadRequest(new { error = "FromCompanyCode, ToCompanyCode, and positive Amount are required" });

        var fromExists = await _db.OrgStructures.AsNoTracking().AnyAsync(o => o.TenantId == _tenant.TenantId && o.CompanyCode == request.FromCompanyCode && o.IsActive);
        var toExists = await _db.OrgStructures.AsNoTracking().AnyAsync(o => o.TenantId == _tenant.TenantId && o.CompanyCode == request.ToCompanyCode && o.IsActive);
        if (!fromExists || !toExists)
            return BadRequest(new { error = "Both FromCompanyCode and ToCompanyCode must exist in OrgStructure" });

        var icAcct = await ResolveAccountAsync("IC", "*", "2000");
        var arAcct = await ResolveAccountAsync("AR", "*", "1100");
        var docNum = $"IC-{DateTime.UtcNow:yyyyMMddHHmmss}";

        await _accounting.PostJournalEntryAsync(new JournalPostingRequest
        {
            DocumentNumber = docNum,
            EntryDate = DateTime.UtcNow,
            Reference = "OBYA",
            Description = $"Intercompany clearing {request.FromCompanyCode} -> {request.ToCompanyCode}: {request.Reference}",
            Lines = new List<JournalLine>
            {
                new() { AccountCode = arAcct, Debit = request.Amount },
                new() { AccountCode = icAcct, Credit = request.Amount }
            }
        });

        await _db.SaveChangesAsync();
        return Ok(new { success = true, documentNumber = docNum, fromCompany = request.FromCompanyCode, toCompany = request.ToCompanyCode, amount = request.Amount, tenantId = _tenant.TenantId });
    }

    // ── Hard Credit-Hold Gate (OVA8 / VKM1) ──
    [HttpPost("credit-check")]
    public async Task<IActionResult> CheckCustomerCredit([FromBody] CreditCheckRequest request)
    {
        var customer = await _db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == _tenant.TenantId && (c.Code == request.CustomerCode || c.Name == request.CustomerName));
        if (customer == null)
            return NotFound(new { error = "Customer not found" });

        var openAr = await _db.AREntries.AsNoTracking()
            .Where(a => a.TenantId == _tenant.TenantId && a.CustomerName == customer.Name && a.Status != "Paid")
            .SumAsync(a => a.Amount - a.ReceivedAmount);

        var openOrders = await _db.SalesOrders.AsNoTracking()
            .Where(s => s.TenantId == _tenant.TenantId && s.CustomerName == customer.Name && s.Status != "Completed" && s.Status != "Delivered" && s.Status != "Cancelled")
            .SumAsync(s => s.Amount);

        var exposure = openAr + openOrders + request.NewOrderAmount;
        var blocked = customer.Status.Equals("Credit Hold", StringComparison.OrdinalIgnoreCase) || (customer.CreditLimit > 0 && exposure > customer.CreditLimit);

        return Ok(new
        {
            customerCode = customer.Code,
            customerName = customer.Name,
            creditLimit = customer.CreditLimit,
            openAr,
            openOrders,
            projectedExposure = exposure,
            blocked,
            reason = blocked ? $"Credit exposure ({exposure:N2}) exceeds limit ({customer.CreditLimit:N2}) or customer is on Credit Hold" : "Approved",
            tenantId = _tenant.TenantId
        });
    }

    [HttpPost("credit-release/{orderId:guid}")]
    [Authorize(Policy = "AdminOrAbove")]
    [RequireAuthority("FI", Authority.Approve)]
    public async Task<IActionResult> ReleaseCreditHold(Guid orderId)
    {
        var order = await _db.SalesOrders.FirstOrDefaultAsync(s => s.Id == orderId && s.TenantId == _tenant.TenantId);
        if (order == null) return NotFound();
        order.Status = "Confirmed";
        order.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return Ok(new { success = true, orderId = order.Id, orderNumber = order.OrderNumber, status = order.Status, tenantId = _tenant.TenantId });
    }

    private async Task<string> ResolveAccountAsync(string transactionKey, string valuationClass, string fallbackAccount)
    {
        var rule = await _db.AccountDeterminationRules.AsNoTracking()
            .Where(r => r.TenantId == _tenant.TenantId && r.TransactionKey == transactionKey && r.IsActive &&
                (r.ValuationClass == valuationClass || r.ValuationClass == "*"))
            .OrderByDescending(r => r.ValuationClass == valuationClass)
            .FirstOrDefaultAsync();
        return rule?.AccountCode ?? fallbackAccount;
    }
}

public class BatchPaymentRunRequest
{
    public decimal MaxAmount { get; set; }
    public string? Method { get; set; } = "ACH";
}

public class LandedCostRequest
{
    public string MaterialCode { get; set; } = string.Empty;
    public decimal FreightCost { get; set; }
    public decimal CustomsDuty { get; set; }
    public string? ValuationClass { get; set; }
    public string? Reference { get; set; }
}

public class AccountDeterminationRuleRequest
{
    public string TransactionKey { get; set; } = string.Empty;
    public string? ValuationClass { get; set; } = "*";
    public string AccountCode { get; set; } = string.Empty;
    public string? Description { get; set; }
}

public class IntercompanyClearingRequest
{
    public string FromCompanyCode { get; set; } = string.Empty;
    public string ToCompanyCode { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string? Reference { get; set; }
}

public class CreditCheckRequest
{
    public string? CustomerCode { get; set; }
    public string? CustomerName { get; set; }
    public decimal NewOrderAmount { get; set; }
}
