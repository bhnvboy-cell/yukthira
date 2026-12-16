using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class PaymentProposalService : IPaymentProposalService
{
    private readonly YuktiraDbContext _db;
    private readonly IAccountingService _accounting;
    private readonly IAccountDeterminationService _determination;

    public PaymentProposalService(YuktiraDbContext db, IAccountingService accounting,
        IAccountDeterminationService determination)
    {
        _db = db;
        _accounting = accounting;
        _determination = determination;
    }

    public async Task<PaymentProposal> BuildProposalAsync(Guid tenantId, decimal maxAmount, string? method = null,
        CancellationToken ct = default)
    {
        if (maxAmount <= 0)
            throw new ArgumentException("MaxAmount must be greater than zero.", nameof(maxAmount));

        var openAp = await _db.APEntries.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.Status != "Paid" && a.Amount > a.PaidAmount)
            .OrderBy(a => a.Date)
            .ToListAsync(ct);

        var items = new List<ProposedPayment>();
        var remaining = maxAmount;
        foreach (var ap in openAp)
        {
            var due = ap.Amount - ap.PaidAmount;
            if (due <= 0 || due > remaining) continue;
            items.Add(new ProposedPayment(ap.Id, ap.DocumentNumber, ap.VendorName, due));
            remaining -= due;
        }

        return new PaymentProposal(items.Count, items.Sum(i => i.Amount),
            string.IsNullOrWhiteSpace(method) ? "ACH" : method, items);
    }

    public async Task<PaymentRunResult> ExecuteAsync(Guid tenantId, PaymentProposal proposal, string actor,
        CancellationToken ct = default)
    {
        if (proposal.Items.Count == 0)
            throw new InvalidOperationException("The payment proposal is empty.");

        var batchId = $"PAYRUN-{DateTime.UtcNow:yyyyMMddHHmmss}";
        var totalPaid = 0m;
        var paid = 0;

        foreach (var item in proposal.Items)
        {
            var ap = await _db.APEntries
                .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.Id == item.ApEntryId, ct);
            if (ap == null || ap.Status == "Paid") continue; // replay-safe: already paid items are skipped

            var due = ap.Amount - ap.PaidAmount;
            if (due <= 0) continue;

            ap.PaidAmount += due;
            ap.Status = "Paid";
            ap.UpdatedAt = DateTime.UtcNow;
            totalPaid += due;
            paid++;

            _db.Payments.Add(new PaymentEntity
            {
                TenantId = tenantId,
                PaymentNumber = $"{batchId}-{paid:D3}",
                Date = DateTime.UtcNow,
                PartyName = ap.VendorName,
                Type = "AP-Batch",
                Reference = ap.DocumentNumber,
                Amount = due,
                Method = proposal.Method,
                Status = "Posted"
            });
        }

        var journalDocument = "";
        if (totalPaid > 0)
        {
            var apAccount = await _determination.ResolveAccountAsync(tenantId, "WRX", "*", "2000");
            var bankAccount = await _determination.ResolveAccountAsync(tenantId, "BANK", "*", "1010");

            await _accounting.PostJournalEntryAsync(new JournalPostingRequest
            {
                DocumentNumber = batchId,
                EntryDate = DateTime.UtcNow,
                Reference = "F110",
                Description = $"Batch AP payment run ({paid} invoices) by {actor}",
                Lines = new List<JournalLine>
                {
                    new() { AccountCode = apAccount, Debit = totalPaid },
                    new() { AccountCode = bankAccount, Credit = totalPaid }
                }
            });
            journalDocument = batchId;
        }

        await _db.SaveChangesAsync(ct);
        return new PaymentRunResult(batchId, paid, totalPaid, journalDocument);
    }
}
