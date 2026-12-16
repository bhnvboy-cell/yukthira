namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// AP payment proposal and run (A5/F110): first build a read-only proposal of
/// due items within a budget, then execute it (marks items paid, creates
/// payments and posts the bank/AP journal in one step).
/// </summary>
public interface IPaymentProposalService
{
    Task<PaymentProposal> BuildProposalAsync(Guid tenantId, decimal maxAmount, string? method = null,
        CancellationToken ct = default);

    Task<PaymentRunResult> ExecuteAsync(Guid tenantId, PaymentProposal proposal, string actor,
        CancellationToken ct = default);
}

public record ProposedPayment(Guid ApEntryId, string DocumentNumber, string VendorName, decimal Amount);

public record PaymentProposal(int Count, decimal TotalAmount, string Method, List<ProposedPayment> Items);

public record PaymentRunResult(string BatchId, int PaidCount, decimal TotalPaid, string JournalDocument);
