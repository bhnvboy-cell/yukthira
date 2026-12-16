using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Domain.UI;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Web.Pages.BI;

/// <summary>Phase 9 (H4/H7): Live SQL-aggregated Universal Journal analytics dashboard.</summary>
[Authorize]
public class JournalAnalyticsModel : YuktiraPageModel
{
    private readonly IAnalyticsService _analytics;
    private readonly ITenantContext _tenant;

    public JournalAnalyticsModel(IAnalyticsService analytics, ITenantContext tenant)
    {
        _analytics = analytics;
        _tenant = tenant;
    }

    public TCodePageType PageType => TCodePageType.Overview;

    [BindProperty(SupportsGet = true)] public int FiscalYear { get; set; } = DateTime.UtcNow.Year;
    public AnalyticsSummary? Summary { get; set; }
    public List<PeriodAmount> PeriodTotals { get; set; } = new();
    public List<AccountBalance> TopAccounts { get; set; } = new();

    public async Task OnGetAsync(CancellationToken ct)
    {
        Summary = await _analytics.GetSummaryAsync(_tenant.TenantId, ct);
        PeriodTotals = await _analytics.GetJournalTotalsByPeriodAsync(_tenant.TenantId, FiscalYear, ct);
        TopAccounts = await _analytics.GetTopAccountsByDebitAsync(_tenant.TenantId, 10, ct);
    }
}
