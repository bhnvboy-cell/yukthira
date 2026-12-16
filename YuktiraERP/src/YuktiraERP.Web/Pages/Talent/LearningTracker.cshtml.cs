using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Web.Pages.Talent;

public class LearningTrackerModel : PageModel
{
    private readonly YuktiraDbContext _db;
    public LearningTrackerModel(YuktiraDbContext db) => _db = db;
    public List<SfLmsCourseEntity> Courses { get; set; } = [];
    public string? StatusMessage { get; set; }

    [BindProperty] public string CourseCode { get; set; } = "";
    [BindProperty] public string Title { get; set; } = "";
    [BindProperty] public string MappedRolesCsv { get; set; } = "";
    [BindProperty] public string GateMode { get; set; } = "HardBlock";
    [BindProperty] public int ValidityDays { get; set; } = 365;

    private Guid TenantId => Guid.TryParse(User.FindFirst("TenantId")?.Value, out var t) ? t : Guid.Parse("00000000-0000-0000-0000-000000000001");

    public async Task OnGetAsync(CancellationToken ct)
    {
        Courses = await _db.SfLmsCourses.IgnoreQueryFilters()
            .Where(c => c.TenantId == TenantId && !c.IsDeleted)
            .OrderBy(c => c.CourseCode).Take(100).ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostAddCourseAsync(CancellationToken ct)
    {
        _db.SfLmsCourses.Add(new SfLmsCourseEntity
        {
            TenantId = TenantId,
            CourseCode = (CourseCode ?? "").Trim().ToUpperInvariant(),
            Title = Title ?? "",
            MappedRoleCodesCsv = MappedRolesCsv ?? "",
            GateMode = GateMode,
            ValidityDays = ValidityDays,
            IsMandatory = GateMode != "Optional"
        });
        await _db.SaveChangesAsync(ct);
        StatusMessage = $"Course {CourseCode} registered ({GateMode}).";
        await OnGetAsync(ct);
        return Page();
    }
}
