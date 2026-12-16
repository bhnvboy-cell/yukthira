using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Services;

public class AnalyticsService : IAnalyticsService
{
    private readonly YuktiraDbContext _db;

    public AnalyticsService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<List<PeriodAmount>> GetJournalTotalsByPeriodAsync(Guid tenantId, int fiscalYear,
        CancellationToken ct = default)
    {
        // Aggregation runs in SQL (GROUP BY); ordering is applied to the small result.
        var raw = await _db.UniversalJournals.AsNoTracking()
            .Where(j => j.TenantId == tenantId && j.FiscalYear == fiscalYear)
            .GroupBy(j => j.Period)
            .Select(g => new { Period = g.Key, Debit = g.Sum(x => x.DebitAmount), Credit = g.Sum(x => x.CreditAmount) })
            .ToListAsync(ct);

        return raw.OrderBy(x => x.Period)
            .Select(x => new PeriodAmount(x.Period, x.Debit, x.Credit))
            .ToList();
    }

    public async Task<List<AccountBalance>> GetTopAccountsByDebitAsync(Guid tenantId, int top = 10,
        CancellationToken ct = default)
    {
        var raw = await _db.UniversalJournals.AsNoTracking()
            .Where(j => j.TenantId == tenantId)
            .GroupBy(j => j.AccountCode)
            .Select(g => new { AccountCode = g.Key, Debit = g.Sum(x => x.DebitAmount), Credit = g.Sum(x => x.CreditAmount) })
            .ToListAsync(ct);

        return raw.OrderByDescending(a => a.Debit)
            .Take(Math.Clamp(top, 1, 100))
            .Select(a => new AccountBalance(a.AccountCode, a.Debit, a.Credit, a.Debit - a.Credit))
            .ToList();
    }

    public async Task<AnalyticsSummary> GetSummaryAsync(Guid tenantId, CancellationToken ct = default)
    {
        var query = _db.UniversalJournals.AsNoTracking().Where(j => j.TenantId == tenantId);
        var lines = await query.CountAsync(ct);
        var documents = await query.Select(j => j.DocumentNumber).Distinct().CountAsync(ct);
        var debit = await query.SumAsync(j => j.DebitAmount, ct);
        var credit = await query.SumAsync(j => j.CreditAmount, ct);

        return new AnalyticsSummary(lines, documents, debit, credit, Math.Abs(debit - credit) < 0.01m);
    }
}
