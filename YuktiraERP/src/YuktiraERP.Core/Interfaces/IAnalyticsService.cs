namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Analytics over live data (H4/H7): aggregations are pushed into SQL
/// (GROUP BY over the universal journal), never loaded into memory to sum.
/// </summary>
public interface IAnalyticsService
{
    Task<List<PeriodAmount>> GetJournalTotalsByPeriodAsync(Guid tenantId, int fiscalYear,
        CancellationToken ct = default);

    Task<List<AccountBalance>> GetTopAccountsByDebitAsync(Guid tenantId, int top = 10,
        CancellationToken ct = default);

    Task<AnalyticsSummary> GetSummaryAsync(Guid tenantId, CancellationToken ct = default);
}

public record PeriodAmount(int Period, decimal Debit, decimal Credit);

public record AccountBalance(string AccountCode, decimal Debit, decimal Credit, decimal Net);

public record AnalyticsSummary(int JournalLines, int DistinctDocuments, decimal TotalDebit,
    decimal TotalCredit, bool IsBalanced);
