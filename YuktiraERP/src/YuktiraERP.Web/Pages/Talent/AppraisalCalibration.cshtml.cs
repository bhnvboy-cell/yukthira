using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.MultiPortal;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Web.Pages.Talent;

public class AppraisalCalibrationModel : PageModel
{
    private readonly YuktiraDbContext _db;
    private readonly ISuccessFactorsService _sf;
    public AppraisalCalibrationModel(YuktiraDbContext db, ISuccessFactorsService sf) { _db = db; _sf = sf; }

    public IReadOnlyList<NineBoxSummaryDto> NineBox { get; set; } = [];
    public List<SfPerformanceReviewEntity> Reviews { get; set; } = [];
    public string? StatusMessage { get; set; }

    public int OutstandingCount => Reviews.Count(r => r.WeightedFinalScore >= 90m);
    public int ExcellentCount => Reviews.Count(r => r.WeightedFinalScore >= 80m && r.WeightedFinalScore < 90m);
    public int StrongCount => Reviews.Count(r => r.WeightedFinalScore >= 70m && r.WeightedFinalScore < 80m);
    public int MeetsCount => Reviews.Count(r => r.WeightedFinalScore >= 60m && r.WeightedFinalScore < 70m);
    public int NeedsImprovementCount => Reviews.Count(r => r.WeightedFinalScore < 60m);

    [BindProperty] public string EmployeeUserId { get; set; } = "";
    [BindProperty] public decimal GoalScore { get; set; } = 90m;
    [BindProperty] public decimal CompetencyScore { get; set; } = 88m;
    [BindProperty] public decimal SelfRating { get; set; } = 4.5m;
    [BindProperty] public decimal Peer360Rating { get; set; } = 4.6m;
    [BindProperty] public decimal ManagerRating { get; set; } = 4.7m;
    [BindProperty] public string PotentialRating { get; set; } = "High";
    [BindProperty] public string CalibrationLevel { get; set; } = "ExecCalibration";
    [BindProperty] public string? Comments { get; set; } = "";

    private Guid TenantId => Guid.TryParse(User.FindFirst("TenantId")?.Value, out var t) ? t : Guid.Parse("00000000-0000-0000-0000-000000000001");
    private string Cycle => $"{DateTime.UtcNow.Year}-Annual";

    public static string GetRatingBand(decimal score) => score >= 90m ? "Outstanding"
        : score >= 80m ? "Excellent"
        : score >= 70m ? "Strong"
        : score >= 60m ? "Meets Expectations"
        : "Needs Improvement";

    public static string GetRatingColor(decimal score) => score >= 90m ? "success"
        : score >= 80m ? "primary"
        : score >= 70m ? "info text-dark"
        : score >= 60m ? "secondary"
        : "danger";

    public async Task OnGetAsync(CancellationToken ct)
    {
        NineBox = await _sf.GetNineBoxGridAsync(TenantId, Cycle, ct);
        Reviews = await _db.SfPerformanceReviews.IgnoreQueryFilters()
            .Where(r => r.TenantId == TenantId && r.ReviewCycle == Cycle && !r.IsDeleted)
            .OrderByDescending(r => r.WeightedFinalScore).ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        var (id, score, cell) = await _sf.SavePerformanceReviewAsync(
            TenantId, EmployeeUserId.Trim(), Cycle,
            SelfRating, Peer360Rating, ManagerRating, GoalScore, CompetencyScore,
            PotentialRating, Comments ?? "", ct);

        // Persist the selected calibration level
        var entity = await _db.SfPerformanceReviews.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (entity != null && !string.IsNullOrWhiteSpace(CalibrationLevel))
        {
            entity.Status = CalibrationLevel;
            await _db.SaveChangesAsync(ct);
        }

        StatusMessage = $"Calibrated {EmployeeUserId}: {score:0.#}% ({GetRatingBand(score)}) · Calibration Level: {CalibrationLevel} · Box {cell}.";
        await OnGetAsync(ct);
        return Page();
    }
}
