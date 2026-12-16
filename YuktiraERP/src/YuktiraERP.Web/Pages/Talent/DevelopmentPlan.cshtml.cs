using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Web.Pages.Talent;

public class DevelopmentPlanModel : PageModel
{
    private readonly YuktiraDbContext _db;
    public DevelopmentPlanModel(YuktiraDbContext db) => _db = db;
    public List<SfDevelopmentPlanEntity> Plans { get; set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        var tid = Guid.TryParse(User.FindFirst("TenantId")?.Value, out var t) ? t : Guid.Parse("00000000-0000-0000-0000-000000000001");
        Plans = await _db.SfDevelopmentPlans.IgnoreQueryFilters()
            .Where(p => p.TenantId == tid && !p.IsDeleted)
            .OrderByDescending(p => p.CreatedAt).Take(100).ToListAsync(ct);
    }
}
