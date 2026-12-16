using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.MultiPortal;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Web.Pages.Talent;

public class GoalBoardModel : PageModel
{
    private readonly YuktiraDbContext _db;
    private readonly ISuccessFactorsService _sf;
    public GoalBoardModel(YuktiraDbContext db, ISuccessFactorsService sf) { _db = db; _sf = sf; }

    public List<SfGoalEntity> Goals { get; set; } = [];
    public decimal TotalWeightage => Goals.Sum(g => g.WeightagePercent);
    public decimal WeightedAchievement => TotalWeightage > 0
        ? Math.Round(Goals.Sum(g => g.WeightagePercent * g.ProgressPercent) / TotalWeightage, 1)
        : 0m;
    public string ProjectedRatingBand => WeightedAchievement >= 90m ? "Outstanding"
        : WeightedAchievement >= 80m ? "Excellent"
        : WeightedAchievement >= 70m ? "Strong"
        : WeightedAchievement >= 60m ? "Meets Expectations"
        : "Needs Improvement";
    public string ProjectedBandColor => WeightedAchievement >= 90m ? "success"
        : WeightedAchievement >= 80m ? "primary"
        : WeightedAchievement >= 70m ? "info text-dark"
        : WeightedAchievement >= 60m ? "secondary"
        : "danger";
    public string? ValidationMessage { get; set; }

    [BindProperty] public string? OwnerUserId { get; set; }
    [BindProperty] public string? CascadeLevel { get; set; } = "Individual";
    [BindProperty] public string? Title { get; set; } = "";
    [BindProperty] public string? MetricTarget { get; set; } = "";
    [BindProperty] public decimal WeightagePercent { get; set; } = 30m;
    [BindProperty] public decimal ProgressPercent { get; set; } = 85m;

    private Guid TenantId => Guid.TryParse(User.FindFirst("TenantId")?.Value, out var t) ? t : Guid.Parse("00000000-0000-0000-0000-000000000001");

    public async Task OnGetAsync(CancellationToken ct)
    {
        Goals = await _db.SfGoals.IgnoreQueryFilters()
            .Where(g => g.TenantId == TenantId && !g.IsDeleted)
            .OrderByDescending(g => g.CycleYear).ThenBy(g => g.OwnerUserId).Take(100).ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostAddGoalAsync(CancellationToken ct)
    {
        var owner = string.IsNullOrWhiteSpace(OwnerUserId) ? (User.Identity?.Name ?? "superadmin") : OwnerUserId.Trim();
        _db.SfGoals.Add(new SfGoalEntity
        {
            TenantId = TenantId,
            OwnerUserId = owner,
            CascadeLevel = CascadeLevel ?? "Individual",
            Title = Title ?? "",
            MetricTarget = MetricTarget ?? "",
            WeightagePercent = WeightagePercent,
            ProgressPercent = ProgressPercent,
            Status = ProgressPercent >= 100m ? "Completed" : ProgressPercent < 60m ? "Behind" : "OnTrack",
            CycleYear = DateTime.UtcNow.Year
        });
        await _db.SaveChangesAsync(ct);
        ValidationMessage = $"Added Objective/KPI '{Title}' for {owner} (Weight: {WeightagePercent:0.##}%, Achievement: {ProgressPercent:0.##}%).";
        await OnGetAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostSubmitPlanAsync(CancellationToken ct)
    {
        var owner = string.IsNullOrWhiteSpace(OwnerUserId) ? (User.Identity?.Name ?? "superadmin") : OwnerUserId.Trim();
        var res = await _sf.SubmitGoalPlanAsync(TenantId, owner, DateTime.UtcNow.Year, ct);
        ValidationMessage = res.IsValid
            ? $"Objectives & KPI plan submitted for {owner} ({res.GoalCount} objectives, {res.TotalWeightagePercent:0.##}% total weightage)."
            : $"Validation failed for {owner}: {string.Join(" | ", res.Errors)}";
        await OnGetAsync(ct);
        return Page();
    }
}
