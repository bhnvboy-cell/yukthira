using System.Globalization;
using System.Text;
using System.Xml.Linq;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public record LedgerLineInput(string AccountCode, decimal Debit, decimal Credit, string Description = "");

public record ConsolidationEntityInput(
    string EntityCode, string FunctionalCurrency, decimal Revenue, decimal Cost,
    decimal Assets, decimal Liabilities, decimal ClosingRate, decimal AverageRate,
    decimal OwnershipPercent, decimal AcquisitionCost = 0m, decimal NetAssetsAtAcquisition = 0m);

public record ConsolidationIntercompanyInput(
    string FromEntityCode, string ToEntityCode, string AccountCode, decimal Amount,
    string Currency, decimal GroupAmount, string DocumentNumber = "");

public interface IPhase4FinanceService
{
    Task<IReadOnlyList<LedgerPostingEntity>> PostBalancedEntryAsync(
        Guid tenantId, string ledgerCode, string documentNumber, DateTime postingDate,
        IReadOnlyList<LedgerLineInput> lines, string currencyCode = "USD", CancellationToken ct = default);

    Task<IReadOnlyList<LedgerPostingEntity>> ReverseDocumentAsync(
        Guid tenantId, string ledgerCode, string documentNumber, DateTime reversalDate, CancellationToken ct = default);

    Task<BankStatementImportEntity> ImportAndAutoMatchBankStatementAsync(
        Guid tenantId, string format, string bankAccount, string statementRef, string rawContent, CancellationToken ct = default);

    Task<RevenueContractEntity> CreateRevenueContractAsync(
        Guid tenantId, string contractNumber, string customerName, decimal totalPrice, DateTime startDate, DateTime endDate,
        IReadOnlyList<(string Description, decimal Ssp, string Pattern)> obligations, CancellationToken ct = default);

    Task<LeaseContractEntity> CreateLeaseContractAsync(
        Guid tenantId, string leaseNumber, string lessorName, string assetDesc, DateTime commencementDate,
        int termMonths, decimal monthlyPayment, decimal annualDiscountRate, CancellationToken ct = default);

    Task<(decimal InterestExpense, decimal PrincipalReduction, decimal RouDepreciation, decimal EndingLiability, decimal EndingRouAsset)>
        RunMonthlyLeaseScheduleAsync(Guid tenantId, Guid leaseId, CancellationToken ct = default);

    Task<FixedAssetEventEntity> RecordFixedAssetEventAsync(
        Guid tenantId, string assetCode, string area, string eventType, decimal amount, decimal carryingValue,
        string targetCostCenter = "", string notes = "", CancellationToken ct = default);

    string GenerateSepaPain001Xml(string msgId, string debtorName, string debtorIban, IEnumerable<(string EndToEndId, string CreditorName, string CreditorIban, decimal Amount, string Currency)> payments);
    string GeneratePositivePayCsv(string bankAccount, IEnumerable<(string CheckNumber, DateTime IssueDate, string Payee, decimal Amount)> checks);

    Task<CloseCockpitTaskEntity> ExecuteCloseTaskAsync(Guid tenantId, Guid taskId, string executedBy, CancellationToken ct = default);

    // Wave 2 depth: consolidation
    Task<ConsolidationOwnershipEntity> UpsertConsolidationOwnershipAsync(
        Guid tenantId, string groupCode, string parentCode, string subsidiaryCode,
        decimal ownershipPercent, string method, string functionalCurrency, string groupCurrency,
        decimal acquisitionCost = 0m, decimal netAssetsAtAcquisition = 0m, CancellationToken ct = default);

    Task<ConsolidationRunEntity> RunConsolidationAsync(
        Guid tenantId, string groupCode, string fiscalPeriod, string groupCurrency,
        IReadOnlyList<ConsolidationEntityInput> entities, IReadOnlyList<ConsolidationIntercompanyInput> intercompany,
        string runBy = "system", CancellationToken ct = default);

    // Wave 2 depth: component depreciation / impairment
    Task<AssetComponentEntity> RegisterAssetComponentAsync(
        Guid tenantId, string assetCode, string componentCode, string description,
        decimal acquisitionCost, int usefulLifeMonths, decimal residualValue = 0m,
        string method = "STRAIGHT_LINE", CancellationToken ct = default);

    Task<IReadOnlyList<ComponentDepreciationLineEntity>> RunComponentDepreciationAsync(
        Guid tenantId, string assetCode, string period, string depreciationArea = "01_IFRS", CancellationToken ct = default);

    Task<ComponentDepreciationLineEntity> RecordComponentImpairmentAsync(
        Guid tenantId, string assetCode, string componentCode, string period, decimal impairmentAmount,
        string depreciationArea = "01_IFRS", CancellationToken ct = default);

    // Wave 2 depth: budget control with concurrent encumbrances
    Task<BudgetLineEntity> UpsertBudgetLineAsync(
        Guid tenantId, string budgetVersion, string fiscalYear, string costCenter, string accountCode,
        decimal budgetAmount, CancellationToken ct = default);

    Task<BudgetEncumbranceEntity> ReserveBudgetAsync(
        Guid tenantId, Guid budgetLineId, string documentNumber, decimal amount, string reservedBy,
        DateTime? expiresAtUtc = null, CancellationToken ct = default);

    Task<BudgetEncumbranceEntity> ReleaseBudgetAsync(Guid tenantId, Guid encumbranceId, CancellationToken ct = default);
    Task<BudgetEncumbranceEntity> ConsumeBudgetAsync(Guid tenantId, Guid encumbranceId, CancellationToken ct = default);

    Task<(decimal Budget, decimal Committed, decimal Actual, decimal Available)> GetBudgetAvailabilityAsync(
        Guid tenantId, string budgetVersion, string fiscalYear, string costCenter, string accountCode, CancellationToken ct = default);

    // Wave 2 depth: import quarantine
    Task<IReadOnlyList<ImportQuarantineEntity>> ListQuarantineAsync(Guid tenantId, string? importType = null, CancellationToken ct = default);

    // Wave 2 depth: tax / XBRL / SAF-T artifacts
    Task<StatutoryArtifactEntity> GenerateStatutoryArtifactAsync(
        Guid tenantId, string artifactType, string regime, string fiscalPeriod, CancellationToken ct = default);
}

public class Phase4FinanceService : IPhase4FinanceService
{
    private readonly YuktiraDbContext _db;

    public Phase4FinanceService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<LedgerPostingEntity>> PostBalancedEntryAsync(
        Guid tenantId, string ledgerCode, string documentNumber, DateTime postingDate,
        IReadOnlyList<LedgerLineInput> lines, string currencyCode = "USD", CancellationToken ct = default)
    {
        if (lines == null || lines.Count < 2)
            throw new InvalidOperationException("Double-entry posting requires at least 2 lines.");

        if (lines.Any(l => l.Debit < 0 || l.Credit < 0 || (l.Debit > 0 && l.Credit > 0)))
            throw new InvalidOperationException("Each journal line must have a non-negative single-sided Debit or Credit.");

        var totalDebit = lines.Sum(l => l.Debit);
        var totalCredit = lines.Sum(l => l.Credit);
        if (totalDebit <= 0 || totalDebit != totalCredit)
            throw new InvalidOperationException($"Unbalanced journal entry '{documentNumber}': ΣDebit ({totalDebit}) != ΣCredit ({totalCredit}).");

        var fiscalPeriod = postingDate.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var ledger = await _db.LedgerGroups
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(l => l.TenantId == tenantId && l.LedgerCode == ledgerCode, ct);

        if (ledger != null && !string.IsNullOrWhiteSpace(ledger.ClosedBeforePeriod)
            && string.Compare(fiscalPeriod, ledger.ClosedBeforePeriod, StringComparison.Ordinal) < 0)
        {
            throw new InvalidOperationException($"Period '{fiscalPeriod}' is closed for ledger '{ledgerCode}' (closed before {ledger.ClosedBeforePeriod}).");
        }

        var entities = lines.Select(l => new LedgerPostingEntity
        {
            TenantId = tenantId,
            LedgerCode = ledgerCode,
            DocumentNumber = documentNumber,
            PostingDate = postingDate,
            FiscalPeriod = fiscalPeriod,
            AccountCode = l.AccountCode,
            Debit = l.Debit,
            Credit = l.Credit,
            CurrencyCode = currencyCode,
            Description = l.Description
        }).ToList();

        _db.LedgerPostings.AddRange(entities);
        await _db.SaveChangesAsync(ct);
        return entities;
    }

    public async Task<IReadOnlyList<LedgerPostingEntity>> ReverseDocumentAsync(
        Guid tenantId, string ledgerCode, string documentNumber, DateTime reversalDate, CancellationToken ct = default)
    {
        var originals = await _db.LedgerPostings
            .IgnoreQueryFilters()
            .Where(p => p.TenantId == tenantId && p.LedgerCode == ledgerCode && p.DocumentNumber == documentNumber && !p.IsReversed)
            .ToListAsync(ct);

        if (originals.Count == 0)
            throw new InvalidOperationException($"Document '{documentNumber}' not found or already reversed in ledger '{ledgerCode}'.");

        var reversalDoc = $"REV-{documentNumber}";
        var reversalInputs = originals.Select(o => new LedgerLineInput(o.AccountCode, o.Credit, o.Debit, $"Reversal of {documentNumber}")).ToList();

        foreach (var orig in originals)
        {
            orig.IsReversed = true;
            orig.ReversalDocumentNumber = reversalDoc;
        }

        return await PostBalancedEntryAsync(tenantId, ledgerCode, reversalDoc, reversalDate, reversalInputs, originals[0].CurrencyCode, ct);
    }

    public async Task<BankStatementImportEntity> ImportAndAutoMatchBankStatementAsync(
        Guid tenantId, string format, string bankAccount, string statementRef, string rawContent, CancellationToken ct = default)
    {
        List<(DateTime Date, decimal Amount, string Reference, string Counterparty)> parsedLines;
        try
        {
            parsedLines = ParseBankStatementLines(format, rawContent);
        }
        catch (Exception ex) when (ex is FormatException or System.Xml.XmlException or ArgumentException)
        {
            var quarantined = new BankStatementImportEntity
            {
                TenantId = tenantId,
                Format = format.ToUpperInvariant(),
                BankAccountNumber = bankAccount,
                StatementReference = statementRef,
                StatementDate = DateTime.UtcNow,
                LineCount = 0,
                Status = "Quarantined",
                ErrorSummary = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message
            };
            _db.BankStatementImports.Add(quarantined);
            _db.ImportQuarantines.Add(new ImportQuarantineEntity
            {
                TenantId = tenantId,
                ImportType = "BANK_STATEMENT",
                SourceFormat = format.ToUpperInvariant(),
                SourceReference = statementRef,
                ErrorCode = ex.GetType().Name,
                ErrorMessage = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message,
                RawContent = rawContent,
                Status = "Quarantined"
            });
            await _db.SaveChangesAsync(ct);
            return quarantined;
        }

        var import = new BankStatementImportEntity
        {
            TenantId = tenantId,
            Format = format.ToUpperInvariant(),
            BankAccountNumber = bankAccount,
            StatementReference = statementRef,
            StatementDate = DateTime.UtcNow,
            LineCount = parsedLines.Count,
            Status = "Processed"
        };
        _db.BankStatementImports.Add(import);

        var openAr = await _db.AREntries.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.Status != "Paid")
            .ToListAsync(ct);
        var openAp = await _db.APEntries.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.Status != "Paid")
            .ToListAsync(ct);

        int matched = 0;
        foreach (var (date, amount, reference, counterparty) in parsedLines)
        {
            string status = "Unmatched";
            string? matchedDoc = null;
            decimal confidence = 0m;

            if (amount > 0)
            {
                var arMatch = openAr.FirstOrDefault(a =>
                    Math.Abs((a.Amount - a.ReceivedAmount) - amount) <= 0.01m &&
                    (string.IsNullOrWhiteSpace(reference) || reference.Contains(a.DocumentNumber, StringComparison.OrdinalIgnoreCase)));
                arMatch ??= openAr.FirstOrDefault(a => Math.Abs((a.Amount - a.ReceivedAmount) - amount) <= 0.01m);
                if (arMatch != null)
                {
                    status = "AutoMatched";
                    matchedDoc = arMatch.DocumentNumber;
                    confidence = !string.IsNullOrWhiteSpace(reference) && reference.Contains(arMatch.DocumentNumber, StringComparison.OrdinalIgnoreCase) ? 0.98m : 0.75m;
                    matched++;
                }
            }
            else if (amount < 0)
            {
                var absAmt = Math.Abs(amount);
                var apMatch = openAp.FirstOrDefault(a => Math.Abs((a.Amount - a.PaidAmount) - absAmt) <= 0.01m);
                if (apMatch != null)
                {
                    status = "AutoMatched";
                    matchedDoc = apMatch.DocumentNumber;
                    confidence = !string.IsNullOrWhiteSpace(reference) && reference.Contains(apMatch.DocumentNumber, StringComparison.OrdinalIgnoreCase) ? 0.98m : 0.75m;
                    matched++;
                }
            }

            _db.ParsedBankStatementLines.Add(new ParsedBankStatementLineEntity
            {
                TenantId = tenantId,
                StatementImportId = import.Id,
                ValueDate = date,
                Amount = amount,
                Reference = reference,
                Counterparty = counterparty,
                MatchStatus = status,
                MatchedDocumentNumber = matchedDoc,
                MatchConfidence = confidence
            });
        }

        import.MatchedCount = matched;
        await _db.SaveChangesAsync(ct);
        return import;
    }

    private static List<(DateTime Date, decimal Amount, string Reference, string Counterparty)> ParseBankStatementLines(string format, string raw)
    {
        var result = new List<(DateTime, decimal, string, string)>();
        var fmt = format.Trim().ToUpperInvariant();

        if (fmt == "CAMT053")
        {
            var doc = XDocument.Parse(raw);
            foreach (var ntry in doc.Descendants().Where(e => e.Name.LocalName == "Ntry"))
            {
                var amtStr = ntry.Elements().FirstOrDefault(e => e.Name.LocalName == "Amt")?.Value ?? "0";
                var cdtDbt = ntry.Elements().FirstOrDefault(e => e.Name.LocalName == "CdtDbtInd")?.Value ?? "CRDT";
                var amt = decimal.TryParse(amtStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0m;
                if (string.Equals(cdtDbt, "DBIT", StringComparison.OrdinalIgnoreCase)) amt = -amt;
                var dtStr = ntry.Descendants().FirstOrDefault(e => e.Name.LocalName == "Dt")?.Value;
                var dt = DateTime.TryParse(dtStr, out var d) ? d : DateTime.UtcNow;
                var refStr = ntry.Descendants().FirstOrDefault(e => e.Name.LocalName == "EndToEndId" || e.Name.LocalName == "Ustrd")?.Value ?? "";
                result.Add((dt, amt, refStr, ""));
            }
            return result;
        }

        if (fmt == "MT940")
        {
            foreach (var line in raw.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (line.StartsWith(":61:", StringComparison.Ordinal))
                {
                    // :61:260115C1500,00NTRFINV-1001
                    var body = line[4..];
                    var isDebit = body.Contains('D');
                    var idx = body.IndexOfAny(new[] { 'C', 'D' });
                    if (idx > 0)
                    {
                        var rest = body[(idx + 1)..];
                        var numChars = new string(rest.TakeWhile(c => char.IsDigit(c) || c == ',' || c == '.').ToArray()).Replace(',', '.');
                        if (decimal.TryParse(numChars, NumberStyles.Any, CultureInfo.InvariantCulture, out var amt))
                        {
                            if (isDebit) amt = -amt;
                            var reference = rest[numChars.Length..];
                            result.Add((DateTime.UtcNow, amt, reference, ""));
                        }
                    }
                }
            }
            return result;
        }

        // CSV: date,amount,reference,counterparty
        foreach (var line in raw.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Skip(1))
        {
            var cols = line.Split(',');
            if (cols.Length >= 2 && decimal.TryParse(cols[1], NumberStyles.Any, CultureInfo.InvariantCulture, out var amt))
            {
                var dt = DateTime.TryParse(cols[0], out var d) ? d : DateTime.UtcNow;
                var reference = cols.Length > 2 ? cols[2] : "";
                var party = cols.Length > 3 ? cols[3] : "";
                result.Add((dt, amt, reference, party));
            }
        }
        return result;
    }

    public async Task<RevenueContractEntity> CreateRevenueContractAsync(
        Guid tenantId, string contractNumber, string customerName, decimal totalPrice, DateTime startDate, DateTime endDate,
        IReadOnlyList<(string Description, decimal Ssp, string Pattern)> obligations, CancellationToken ct = default)
    {
        if (obligations.Count == 0)
            throw new InvalidOperationException("IFRS 15 contract requires at least one performance obligation.");

        var totalSsp = obligations.Sum(o => o.Ssp);
        if (totalSsp <= 0)
            throw new InvalidOperationException("Total standalone selling price must be positive.");

        var contract = new RevenueContractEntity
        {
            TenantId = tenantId,
            ContractNumber = contractNumber,
            CustomerName = customerName,
            TotalTransactionPrice = totalPrice,
            DeferredAmount = totalPrice,
            RecognizedAmount = 0m,
            StartDate = startDate,
            EndDate = endDate
        };
        _db.RevenueContracts.Add(contract);

        decimal allocatedRunning = 0m;
        for (int i = 0; i < obligations.Count; i++)
        {
            var o = obligations[i];
            var allocated = i == obligations.Count - 1
                ? totalPrice - allocatedRunning
                : Math.Round(totalPrice * (o.Ssp / totalSsp), 2, MidpointRounding.AwayFromZero);
            allocatedRunning += allocated;

            _db.RevenueObligations.Add(new RevenueObligationEntity
            {
                TenantId = tenantId,
                ContractId = contract.Id,
                Description = o.Description,
                StandaloneSellingPrice = o.Ssp,
                AllocatedPrice = allocated,
                RecognitionPattern = o.Pattern
            });
        }

        await _db.SaveChangesAsync(ct);
        return contract;
    }

    public async Task<LeaseContractEntity> CreateLeaseContractAsync(
        Guid tenantId, string leaseNumber, string lessorName, string assetDesc, DateTime commencementDate,
        int termMonths, decimal monthlyPayment, decimal annualDiscountRate, CancellationToken ct = default)
    {
        if (termMonths <= 0 || monthlyPayment <= 0)
            throw new InvalidOperationException("Lease term and monthly payment must be positive.");

        var r = (double)(annualDiscountRate / 12m);
        double pv = r == 0
            ? (double)monthlyPayment * termMonths
            : (double)monthlyPayment * (1.0 - Math.Pow(1.0 + r, -termMonths)) / r;

        var initialPv = Math.Round((decimal)pv, 2, MidpointRounding.AwayFromZero);
        var lease = new LeaseContractEntity
        {
            TenantId = tenantId,
            LeaseNumber = leaseNumber,
            LessorName = lessorName,
            AssetDescription = assetDesc,
            CommencementDate = commencementDate,
            TermMonths = termMonths,
            MonthlyPayment = monthlyPayment,
            AnnualDiscountRate = annualDiscountRate,
            InitialRouAsset = initialPv,
            RemainingRouAsset = initialPv,
            LeaseLiability = initialPv
        };
        _db.LeaseContracts.Add(lease);
        await _db.SaveChangesAsync(ct);
        return lease;
    }

    public async Task<(decimal InterestExpense, decimal PrincipalReduction, decimal RouDepreciation, decimal EndingLiability, decimal EndingRouAsset)>
        RunMonthlyLeaseScheduleAsync(Guid tenantId, Guid leaseId, CancellationToken ct = default)
    {
        var lease = await _db.LeaseContracts.IgnoreQueryFilters()
            .FirstOrDefaultAsync(l => l.TenantId == tenantId && l.Id == leaseId, ct)
            ?? throw new InvalidOperationException("Lease contract not found.");

        var monthlyRate = lease.AnnualDiscountRate / 12m;
        var interest = Math.Round(lease.LeaseLiability * monthlyRate, 2, MidpointRounding.AwayFromZero);
        var principal = Math.Max(0m, lease.MonthlyPayment - interest);
        var rouDep = Math.Round(lease.InitialRouAsset / lease.TermMonths, 2, MidpointRounding.AwayFromZero);

        lease.LeaseLiability = Math.Max(0m, lease.LeaseLiability - principal);
        lease.RemainingRouAsset = Math.Max(0m, lease.RemainingRouAsset - rouDep);

        await PostBalancedEntryAsync(tenantId, "0L", $"IFRS16-{lease.LeaseNumber}-{DateTime.UtcNow:yyyyMMddHHmmss}", DateTime.UtcNow, new[]
        {
            new LedgerLineInput("6310", interest, 0m, "IFRS 16 Lease Interest Expense"),
            new LedgerLineInput("2410", principal, 0m, "IFRS 16 Lease Liability Reduction"),
            new LedgerLineInput("1010", 0m, interest + principal, "Lease Cash Payment"),
            new LedgerLineInput("6410", rouDep, 0m, "IFRS 16 ROU Asset Depreciation"),
            new LedgerLineInput("1615", 0m, rouDep, "Accumulated ROU Depreciation")
        }, ct: ct);

        return (interest, principal, rouDep, lease.LeaseLiability, lease.RemainingRouAsset);
    }

    public async Task<FixedAssetEventEntity> RecordFixedAssetEventAsync(
        Guid tenantId, string assetCode, string area, string eventType, decimal amount, decimal carryingValue,
        string targetCostCenter = "", string notes = "", CancellationToken ct = default)
    {
        var type = eventType.ToUpperInvariant();
        decimal gainOrLoss = type == "RETIREMENT" ? amount - carryingValue : 0m;
        var docNo = $"FA-{type[..Math.Min(3, type.Length)]}-{DateTime.UtcNow:yyyyMMddHHmmss}";

        var lines = new List<LedgerLineInput>();
        if (type == "IMPAIRMENT")
        {
            lines.Add(new LedgerLineInput("6450", amount, 0m, $"Impairment Loss {assetCode}"));
            lines.Add(new LedgerLineInput("1690", 0m, amount, $"Accumulated Impairment {assetCode}"));
        }
        else if (type == "REVALUATION")
        {
            lines.Add(new LedgerLineInput("1600", amount, 0m, $"Revaluation Upward {assetCode}"));
            lines.Add(new LedgerLineInput("3200", 0m, amount, $"Revaluation Reserve {assetCode}"));
        }
        else if (type == "RETIREMENT")
        {
            lines.Add(new LedgerLineInput("1010", amount, 0m, $"Disposal Proceeds {assetCode}"));
            if (gainOrLoss < 0)
                lines.Add(new LedgerLineInput("6900", Math.Abs(gainOrLoss), 0m, $"Loss on Asset Retirement {assetCode}"));
            lines.Add(new LedgerLineInput("1600", 0m, carryingValue, $"Derecognize Asset {assetCode}"));
            if (gainOrLoss > 0)
                lines.Add(new LedgerLineInput("4900", 0m, gainOrLoss, $"Gain on Asset Retirement {assetCode}"));
        }
        else
        {
            // TRANSFER or COMPONENT capitalization
            lines.Add(new LedgerLineInput("1600", amount, 0m, $"{type} Debit {assetCode}"));
            lines.Add(new LedgerLineInput("1601", 0m, amount, $"{type} Credit {assetCode}"));
        }

        if (lines.Sum(l => l.Debit) > 0)
        {
            await PostBalancedEntryAsync(tenantId, area.StartsWith("02") ? "TL" : "0L", docNo, DateTime.UtcNow, lines, ct: ct);
        }

        var ev = new FixedAssetEventEntity
        {
            TenantId = tenantId,
            AssetCode = assetCode,
            DepreciationArea = area,
            EventType = type,
            EventDate = DateTime.UtcNow,
            Amount = amount,
            GainOrLoss = gainOrLoss,
            TargetPlantOrCostCenter = targetCostCenter,
            Notes = notes,
            PostedDocumentNumber = docNo
        };
        _db.FixedAssetEvents.Add(ev);
        await _db.SaveChangesAsync(ct);
        return ev;
    }

    public string GenerateSepaPain001Xml(
        string msgId, string debtorName, string debtorIban,
        IEnumerable<(string EndToEndId, string CreditorName, string CreditorIban, decimal Amount, string Currency)> payments)
    {
        var list = payments.ToList();
        var total = list.Sum(p => p.Amount);
        var sb = new StringBuilder();
        sb.AppendLine(@"<?xml version=""1.0"" encoding=""UTF-8""?>");
        sb.AppendLine(@"<Document xmlns=""urn:iso:std:iso:20022:tech:xsd:pain.001.001.03"">");
        sb.AppendLine("  <CstmrCdtTrfInitn>");
        sb.AppendLine($"    <GrpHdr><MsgId>{msgId}</MsgId><CreDtTm>{DateTime.UtcNow:O}</CreDtTm><NbOfTxs>{list.Count}</NbOfTxs><CtrlSum>{total:0.00}</CtrlSum></GrpHdr>");
        sb.AppendLine($"    <PmtInf><PmtInfId>{msgId}-PMT</PmtInfId><PmtMtd>TRF</PmtMtd><Dbtr><Nm>{debtorName}</Nm></Dbtr><DbtrAcct><Id><IBAN>{debtorIban}</IBAN></Id></DbtrAcct>");
        foreach (var p in list)
        {
            sb.AppendLine($"      <CdtTrfTxInf><PmtId><EndToEndId>{p.EndToEndId}</EndToEndId></PmtId><Amt><InstdAmt Ccy=\"{p.Currency}\">{p.Amount:0.00}</InstdAmt></Amt><Cdtr><Nm>{p.CreditorName}</Nm></Cdtr><CdtrAcct><Id><IBAN>{p.CreditorIban}</IBAN></Id></CdtrAcct></CdtTrfTxInf>");
        }
        sb.AppendLine("    </PmtInf>");
        sb.AppendLine("  </CstmrCdtTrfInitn>");
        sb.AppendLine("</Document>");
        return sb.ToString();
    }

    public string GeneratePositivePayCsv(string bankAccount, IEnumerable<(string CheckNumber, DateTime IssueDate, string Payee, decimal Amount)> checks)
    {
        var sb = new StringBuilder();
        sb.AppendLine("BankAccount,CheckNumber,IssueDate,Payee,Amount");
        foreach (var c in checks)
            sb.AppendLine($"{bankAccount},{c.CheckNumber},{c.IssueDate:yyyy-MM-dd},\"{c.Payee.Replace("\"", "\"\"")}\",{c.Amount:0.00}");
        return sb.ToString();
    }

    public async Task<CloseCockpitTaskEntity> ExecuteCloseTaskAsync(Guid tenantId, Guid taskId, string executedBy, CancellationToken ct = default)
    {
        var task = await _db.CloseCockpitTasks.IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.TenantId == tenantId && t.Id == taskId, ct)
            ?? throw new InvalidOperationException("Close cockpit task not found.");

        if (!string.IsNullOrWhiteSpace(task.DependsOnTaskCode))
        {
            var depDone = await _db.CloseCockpitTasks.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(t => t.TenantId == tenantId && t.FiscalPeriod == task.FiscalPeriod &&
                               t.TaskCode == task.DependsOnTaskCode &&
                               (t.Status == "Completed" || t.Status == "SignedOff"), ct);
            if (!depDone)
                throw new InvalidOperationException($"Prerequisite close task '{task.DependsOnTaskCode}' is not completed.");
        }

        task.Status = "Completed";
        task.SignedOffBy = executedBy;
        task.SignedOffAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return task;
    }

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> BudgetLocks = new();

    public async Task<ConsolidationOwnershipEntity> UpsertConsolidationOwnershipAsync(
        Guid tenantId, string groupCode, string parentCode, string subsidiaryCode,
        decimal ownershipPercent, string method, string functionalCurrency, string groupCurrency,
        decimal acquisitionCost = 0m, decimal netAssetsAtAcquisition = 0m, CancellationToken ct = default)
    {
        if (ownershipPercent < 0m || ownershipPercent > 100m)
            throw new InvalidOperationException("Ownership percentage must be between 0 and 100.");

        var entity = await _db.ConsolidationOwnerships.IgnoreQueryFilters()
            .FirstOrDefaultAsync(o => o.TenantId == tenantId && o.GroupCode == groupCode && o.SubsidiaryCode == subsidiaryCode, ct);

        if (entity == null)
        {
            entity = new ConsolidationOwnershipEntity { TenantId = tenantId, GroupCode = groupCode, SubsidiaryCode = subsidiaryCode };
            _db.ConsolidationOwnerships.Add(entity);
        }

        entity.ParentEntityCode = parentCode;
        entity.OwnershipPercent = ownershipPercent;
        entity.Method = method.ToUpperInvariant();
        entity.FunctionalCurrency = functionalCurrency.ToUpperInvariant();
        entity.GroupCurrency = groupCurrency.ToUpperInvariant();
        entity.AcquisitionCost = acquisitionCost;
        entity.NetAssetsAtAcquisition = netAssetsAtAcquisition;
        entity.GoodwillAmount = Math.Round(acquisitionCost - (ownershipPercent / 100m) * netAssetsAtAcquisition, 2, MidpointRounding.AwayFromZero);
        entity.MinorityInterestAmount = Math.Round(netAssetsAtAcquisition * (1m - ownershipPercent / 100m), 2, MidpointRounding.AwayFromZero);

        await _db.SaveChangesAsync(ct);
        return entity;
    }

    public async Task<ConsolidationRunEntity> RunConsolidationAsync(
        Guid tenantId, string groupCode, string fiscalPeriod, string groupCurrency,
        IReadOnlyList<ConsolidationEntityInput> entities, IReadOnlyList<ConsolidationIntercompanyInput> intercompany,
        string runBy = "system", CancellationToken ct = default)
    {
        if (entities.Count == 0)
            throw new InvalidOperationException("Consolidation requires at least one reporting entity.");

        var ownerships = await _db.ConsolidationOwnerships.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.GroupCode == groupCode && o.IsActive)
            .ToListAsync(ct);

        var run = new ConsolidationRunEntity
        {
            TenantId = tenantId,
            GroupCode = groupCode,
            FiscalPeriod = fiscalPeriod,
            GroupCurrency = groupCurrency.ToUpperInvariant(),
            Status = "Completed",
            RunBy = runBy
        };
        _db.ConsolidationRuns.Add(run);

        var entityCodes = entities.Select(e => e.EntityCode).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var lines = new List<ConsolidationRunLineEntity>();

        foreach (var e in entities)
        {
            var own = ownerships.FirstOrDefault(o => string.Equals(o.SubsidiaryCode, e.EntityCode, StringComparison.OrdinalIgnoreCase));
            var ownership = own?.OwnershipPercent ?? e.OwnershipPercent;
            var translatedRevenue = Math.Round(e.Revenue * e.AverageRate, 2, MidpointRounding.AwayFromZero);
            var translatedCost = Math.Round(e.Cost * e.AverageRate, 2, MidpointRounding.AwayFromZero);
            var netAssetsLocal = e.Assets - e.Liabilities;
            var translatedNetAssets = Math.Round(netAssetsLocal * e.ClosingRate, 2, MidpointRounding.AwayFromZero);
            var cta = Math.Round(translatedNetAssets - netAssetsLocal * e.AverageRate, 2, MidpointRounding.AwayFromZero);
            var minority = Math.Round(translatedNetAssets * (1m - ownership / 100m), 2, MidpointRounding.AwayFromZero);
            var acquisition = own?.AcquisitionCost ?? e.AcquisitionCost;
            var netAssetsAtAcq = own?.NetAssetsAtAcquisition ?? e.NetAssetsAtAcquisition;
            var goodwill = acquisition > 0m
                ? Math.Round(acquisition - (ownership / 100m) * netAssetsAtAcq, 2, MidpointRounding.AwayFromZero)
                : own?.GoodwillAmount ?? 0m;
            var elimination = Math.Round(intercompany
                .Where(i => string.Equals(i.FromEntityCode, e.EntityCode, StringComparison.OrdinalIgnoreCase)
                            && entityCodes.Contains(i.ToEntityCode))
                .Sum(i => i.GroupAmount), 2, MidpointRounding.AwayFromZero);

            var line = new ConsolidationRunLineEntity
            {
                TenantId = tenantId,
                RunId = run.Id,
                EntityCode = e.EntityCode,
                FunctionalCurrency = e.FunctionalCurrency.ToUpperInvariant(),
                OwnershipPercent = ownership,
                LocalRevenue = e.Revenue,
                LocalCost = e.Cost,
                TranslatedRevenue = translatedRevenue,
                TranslatedCost = translatedCost,
                CtaAdjustment = cta,
                MinorityInterest = minority,
                EliminationAmount = elimination
            };
            lines.Add(line);

            run.TotalTranslatedRevenue += translatedRevenue;
            run.TotalTranslatedCost += translatedCost;
            run.TotalCta += cta;
            run.TotalMinorityInterest += minority;
            run.TotalGoodwill += goodwill;
            run.TotalEliminations += elimination;
        }

        run.TotalTranslatedRevenue = Math.Round(run.TotalTranslatedRevenue, 2);
        run.TotalTranslatedCost = Math.Round(run.TotalTranslatedCost, 2);
        run.TotalCta = Math.Round(run.TotalCta, 2);
        run.TotalMinorityInterest = Math.Round(run.TotalMinorityInterest, 2);
        run.TotalGoodwill = Math.Round(run.TotalGoodwill, 2);
        run.TotalEliminations = Math.Round(run.TotalEliminations, 2);

        _db.ConsolidationRunLines.AddRange(lines);

        var seq = 0;
        foreach (var ic in intercompany.Where(i => entityCodes.Contains(i.FromEntityCode) && entityCodes.Contains(i.ToEntityCode)))
        {
            _db.ConsolidationIntercompanys.Add(new ConsolidationIntercompanyEntity
            {
                TenantId = tenantId,
                GroupCode = groupCode,
                FiscalPeriod = fiscalPeriod,
                FromEntityCode = ic.FromEntityCode,
                ToEntityCode = ic.ToEntityCode,
                AccountCode = ic.AccountCode,
                Amount = ic.Amount,
                Currency = ic.Currency.ToUpperInvariant(),
                GroupAmount = ic.GroupAmount,
                DocumentNumber = ic.DocumentNumber,
                IsEliminated = true,
                EliminationDocumentNumber = $"ELIM-{fiscalPeriod}-{++seq:D4}"
            });
        }

        await _db.SaveChangesAsync(ct);
        return run;
    }

    public async Task<AssetComponentEntity> RegisterAssetComponentAsync(
        Guid tenantId, string assetCode, string componentCode, string description,
        decimal acquisitionCost, int usefulLifeMonths, decimal residualValue = 0m,
        string method = "STRAIGHT_LINE", CancellationToken ct = default)
    {
        if (acquisitionCost <= 0m || usefulLifeMonths <= 0)
            throw new InvalidOperationException("Component acquisition cost and useful life must be positive.");

        var existing = await _db.AssetComponents.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.AssetCode == assetCode && c.ComponentCode == componentCode, ct);
        var component = existing ?? new AssetComponentEntity { TenantId = tenantId, AssetCode = assetCode, ComponentCode = componentCode };

        if (existing == null)
        {
            _db.AssetComponents.Add(component);
        }

        component.Description = description;
        component.AcquisitionCost = acquisitionCost;
        component.UsefulLifeMonths = usefulLifeMonths;
        component.ResidualValue = residualValue;
        component.DepreciationMethod = method.ToUpperInvariant();
        component.Status = "Active";

        await _db.SaveChangesAsync(ct);
        return component;
    }

    public async Task<IReadOnlyList<ComponentDepreciationLineEntity>> RunComponentDepreciationAsync(
        Guid tenantId, string assetCode, string period, string depreciationArea = "01_IFRS", CancellationToken ct = default)
    {
        var components = await _db.AssetComponents.IgnoreQueryFilters()
            .Where(c => c.TenantId == tenantId && c.AssetCode == assetCode && c.Status == "Active")
            .ToListAsync(ct);

        if (components.Count == 0)
            throw new InvalidOperationException($"No active asset components found for '{assetCode}'.");

        var lines = new List<ComponentDepreciationLineEntity>();
        foreach (var c in components)
        {
            if (c.DepreciationMethod != "STRAIGHT_LINE")
                continue;

            var depreciableBase = Math.Max(0m, c.AcquisitionCost - c.ResidualValue);
            var monthly = Math.Round(depreciableBase / c.UsefulLifeMonths, 2, MidpointRounding.AwayFromZero);
            var remaining = Math.Max(0m, depreciableBase - c.AccumulatedDepreciation);
            var amount = Math.Min(monthly, remaining);
            if (amount <= 0m)
                continue;

            c.AccumulatedDepreciation += amount;
            var carrying = Math.Max(0m, c.AcquisitionCost - c.AccumulatedDepreciation - c.AccumulatedImpairment);

            lines.Add(new ComponentDepreciationLineEntity
            {
                TenantId = tenantId,
                ComponentId = c.Id,
                AssetCode = c.AssetCode,
                ComponentCode = c.ComponentCode,
                DepreciationArea = depreciationArea,
                FiscalPeriod = period,
                Amount = amount,
                AccumulatedDepreciation = c.AccumulatedDepreciation,
                CarryingValue = carrying,
                Status = "Posted"
            });
        }

        if (lines.Count > 0)
        {
            _db.ComponentDepreciationLines.AddRange(lines);
            await PostBalancedEntryAsync(tenantId, "0L", $"DEP-{assetCode}-{period}", DateTime.UtcNow, new[]
            {
                new LedgerLineInput("6420", lines.Sum(l => l.Amount), 0m, $"Component depreciation {assetCode} {period}"),
                new LedgerLineInput("1690", 0m, lines.Sum(l => l.Amount), $"Accumulated component depreciation {assetCode}")
            }, ct: ct);
        }

        await _db.SaveChangesAsync(ct);
        return lines;
    }

    public async Task<ComponentDepreciationLineEntity> RecordComponentImpairmentAsync(
        Guid tenantId, string assetCode, string componentCode, string period, decimal impairmentAmount,
        string depreciationArea = "01_IFRS", CancellationToken ct = default)
    {
        if (impairmentAmount <= 0m)
            throw new InvalidOperationException("Impairment amount must be positive.");

        var component = await _db.AssetComponents.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.AssetCode == assetCode && c.ComponentCode == componentCode, ct)
            ?? throw new InvalidOperationException($"Asset component '{assetCode}/{componentCode}' not found.");

        var carrying = Math.Max(0m, component.AcquisitionCost - component.AccumulatedDepreciation - component.AccumulatedImpairment);
        if (impairmentAmount > carrying)
            throw new InvalidOperationException($"Impairment {impairmentAmount} exceeds carrying value {carrying}.");

        component.AccumulatedImpairment += impairmentAmount;
        var newCarrying = carrying - impairmentAmount;

        var line = new ComponentDepreciationLineEntity
        {
            TenantId = tenantId,
            ComponentId = component.Id,
            AssetCode = assetCode,
            ComponentCode = componentCode,
            DepreciationArea = depreciationArea,
            FiscalPeriod = period,
            Amount = 0m,
            AccumulatedDepreciation = component.AccumulatedDepreciation,
            CarryingValue = newCarrying,
            Status = "Posted",
            HasImpairment = true,
            ImpairmentAmount = impairmentAmount
        };
        _db.ComponentDepreciationLines.Add(line);

        await PostBalancedEntryAsync(tenantId, "0L", $"IMP-{assetCode}-{componentCode}-{period}", DateTime.UtcNow, new[]
        {
            new LedgerLineInput("6450", impairmentAmount, 0m, $"Component impairment {assetCode}/{componentCode}"),
            new LedgerLineInput("1690", 0m, impairmentAmount, $"Accumulated impairment {assetCode}/{componentCode}")
        }, ct: ct);

        await _db.SaveChangesAsync(ct);
        return line;
    }

    public async Task<BudgetLineEntity> UpsertBudgetLineAsync(
        Guid tenantId, string budgetVersion, string fiscalYear, string costCenter, string accountCode,
        decimal budgetAmount, CancellationToken ct = default)
    {
        var line = await _db.BudgetLines.IgnoreQueryFilters()
            .FirstOrDefaultAsync(b => b.TenantId == tenantId && b.BudgetVersion == budgetVersion && b.FiscalYear == fiscalYear
                                      && b.CostCenter == costCenter && b.AccountCode == accountCode, ct);

        if (line == null)
        {
            line = new BudgetLineEntity
            {
                TenantId = tenantId,
                BudgetVersion = budgetVersion,
                FiscalYear = fiscalYear,
                CostCenter = costCenter,
                AccountCode = accountCode
            };
            _db.BudgetLines.Add(line);
        }

        line.BudgetAmount = budgetAmount;
        await _db.SaveChangesAsync(ct);
        return line;
    }

    public async Task<BudgetEncumbranceEntity> ReserveBudgetAsync(
        Guid tenantId, Guid budgetLineId, string documentNumber, decimal amount, string reservedBy,
        DateTime? expiresAtUtc = null, CancellationToken ct = default)
    {
        if (amount <= 0m)
            throw new InvalidOperationException("Encumbrance amount must be positive.");

        var gate = BudgetLocks.GetOrAdd($"{tenantId}:{budgetLineId}", _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            var line = await _db.BudgetLines.IgnoreQueryFilters()
                .FirstOrDefaultAsync(b => b.TenantId == tenantId && b.Id == budgetLineId, ct)
                ?? throw new InvalidOperationException("Budget line not found.");

            var expired = await _db.BudgetEncumbrances.IgnoreQueryFilters()
                .Where(e => e.TenantId == tenantId && e.BudgetLineId == budgetLineId && e.Status == "Reserved" && e.ExpiresAtUtc <= DateTime.UtcNow)
                .ToListAsync(ct);
            foreach (var e in expired)
                e.Status = "Expired";

            var committed = await _db.BudgetEncumbrances.IgnoreQueryFilters()
                .Where(e => e.TenantId == tenantId && e.BudgetLineId == budgetLineId && e.Status == "Reserved")
                .SumAsync(e => e.Amount, ct);

            var available = line.BudgetAmount - committed - line.ActualAmount;
            if (amount > available)
                throw new InvalidOperationException($"Budget exceeded: requested {amount}, available {available}.");

            var enc = new BudgetEncumbranceEntity
            {
                TenantId = tenantId,
                BudgetLineId = budgetLineId,
                DocumentNumber = documentNumber,
                Amount = amount,
                Status = "Reserved",
                ReservedBy = reservedBy,
                ExpiresAtUtc = expiresAtUtc ?? DateTime.UtcNow.AddDays(30)
            };
            _db.BudgetEncumbrances.Add(enc);
            await _db.SaveChangesAsync(ct);
            return enc;
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<BudgetEncumbranceEntity> ReleaseBudgetAsync(Guid tenantId, Guid encumbranceId, CancellationToken ct = default)
    {
        var enc = await _db.BudgetEncumbrances.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.TenantId == tenantId && e.Id == encumbranceId, ct)
            ?? throw new InvalidOperationException("Budget encumbrance not found.");

        if (enc.Status == "Consumed")
            throw new InvalidOperationException("Consumed encumbrance cannot be released.");

        enc.Status = "Released";
        enc.ReleasedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return enc;
    }

    public async Task<BudgetEncumbranceEntity> ConsumeBudgetAsync(Guid tenantId, Guid encumbranceId, CancellationToken ct = default)
    {
        var enc = await _db.BudgetEncumbrances.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.TenantId == tenantId && e.Id == encumbranceId, ct)
            ?? throw new InvalidOperationException("Budget encumbrance not found.");

        if (enc.Status != "Reserved")
            throw new InvalidOperationException($"Only reserved encumbrances can be consumed (current: {enc.Status}).");

        var line = await _db.BudgetLines.IgnoreQueryFilters()
            .FirstOrDefaultAsync(b => b.TenantId == tenantId && b.Id == enc.BudgetLineId, ct)
            ?? throw new InvalidOperationException("Budget line not found.");

        line.ActualAmount += enc.Amount;
        enc.Status = "Consumed";
        await _db.SaveChangesAsync(ct);
        return enc;
    }

    public async Task<(decimal Budget, decimal Committed, decimal Actual, decimal Available)> GetBudgetAvailabilityAsync(
        Guid tenantId, string budgetVersion, string fiscalYear, string costCenter, string accountCode, CancellationToken ct = default)
    {
        var line = await _db.BudgetLines.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(b => b.TenantId == tenantId && b.BudgetVersion == budgetVersion && b.FiscalYear == fiscalYear
                                      && b.CostCenter == costCenter && b.AccountCode == accountCode, ct);
        if (line == null)
            return (0m, 0m, 0m, 0m);

        var committed = await _db.BudgetEncumbrances.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.TenantId == tenantId && e.BudgetLineId == line.Id && e.Status == "Reserved")
            .SumAsync(e => e.Amount, ct);

        return (line.BudgetAmount, committed, line.ActualAmount, line.BudgetAmount - committed - line.ActualAmount);
    }

    public async Task<IReadOnlyList<ImportQuarantineEntity>> ListQuarantineAsync(
        Guid tenantId, string? importType = null, CancellationToken ct = default)
    {
        var query = _db.ImportQuarantines.IgnoreQueryFilters().AsNoTracking()
            .Where(q => q.TenantId == tenantId && q.Status == "Quarantined");
        if (!string.IsNullOrWhiteSpace(importType))
            query = query.Where(q => q.ImportType == importType);
        return await query.OrderByDescending(q => q.CreatedAt).Take(200).ToListAsync(ct);
    }

    public async Task<StatutoryArtifactEntity> GenerateStatutoryArtifactAsync(
        Guid tenantId, string artifactType, string regime, string fiscalPeriod, CancellationToken ct = default)
    {
        var type = artifactType.Trim().ToUpperInvariant();
        var postings = await _db.LedgerPostings.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.FiscalPeriod == fiscalPeriod)
            .ToListAsync(ct);

        string content;
        string contentType = "application/xml";

        if (type == "SAFT")
        {
            var entries = string.Join(Environment.NewLine, postings.Select(p =>
                $"    <JournalLine><Account>{System.Security.SecurityElement.Escape(p.AccountCode)}</Account><Document>{System.Security.SecurityElement.Escape(p.DocumentNumber)}</Document><Debit>{p.Debit:0.00}</Debit><Credit>{p.Credit:0.00}</Credit></JournalLine>"));
            content = $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<AuditFile xmlns=""urn:OECD:StandardAuditFile-Tax:SAF-T:1.0"">
  <Header><AuditFileVersion>1.0</AuditFileVersion><FiscalPeriod>{fiscalPeriod}</FiscalPeriod><Regime>{System.Security.SecurityElement.Escape(regime)}</Regime></Header>
  <GeneralLedgerEntries>
{entries}
  </GeneralLedgerEntries>
</AuditFile>";
        }
        else if (type == "XBRL")
        {
            var facts = string.Join(Environment.NewLine, postings.GroupBy(p => p.AccountCode).Select(g =>
                $"    <xbrli:fact name=\"{System.Security.SecurityElement.Escape(g.Key)}\">{g.Sum(x => x.Debit - x.Credit):0.00}</xbrli:fact>"));
            content = $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<xbrli:xbrl xmlns:xbrli=""http://www.xbrl.org/2003/instance"">
  <xbrli:context id=""P{fiscalPeriod}""><xbrli:period><xbrli:instant>{fiscalPeriod}-01</xbrli:instant></xbrli:period></xbrli:context>
{facts}
</xbrli:xbrl>";
        }
        else
        {
            var outputTax = postings.Where(p => p.AccountCode.StartsWith("22")).Sum(p => p.Credit - p.Debit);
            var inputTax = postings.Where(p => p.AccountCode.StartsWith("14")).Sum(p => p.Debit - p.Credit);
            content = $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<TaxReturn><Regime>{System.Security.SecurityElement.Escape(regime)}</Regime><Period>{fiscalPeriod}</Period><OutputTax>{outputTax:0.00}</OutputTax><InputTax>{inputTax:0.00}</InputTax><NetPayable>{outputTax - inputTax:0.00}</NetPayable></TaxReturn>";
            contentType = "application/xml";
        }

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content))).ToLowerInvariant();
        var artifact = new StatutoryArtifactEntity
        {
            TenantId = tenantId,
            ArtifactType = type,
            Regime = regime,
            FiscalPeriod = fiscalPeriod,
            ContentType = contentType,
            Content = content,
            ContentHash = hash,
            Status = "Generated"
        };
        _db.StatutoryArtifacts.Add(artifact);
        await _db.SaveChangesAsync(ct);
        return artifact;
    }
}
