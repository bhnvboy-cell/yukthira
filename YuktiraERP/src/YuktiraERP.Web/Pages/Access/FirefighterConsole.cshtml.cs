using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Web.Pages.Access;

public class FirefighterConsoleModel : PageModel
{
    private readonly YuktiraDbContext _db;
    public FirefighterConsoleModel(YuktiraDbContext db) => _db = db;
    public List<GrcFirefighterLogReviewEntity> Reviews { get; set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        var tid = Guid.TryParse(User.FindFirst("TenantId")?.Value, out var t) ? t : Guid.Parse("00000000-0000-0000-0000-000000000001");
        Reviews = await _db.GrcFirefighterLogReviews.IgnoreQueryFilters()
            .Where(r => r.TenantId == tid && !r.IsDeleted)
            .OrderByDescending(r => r.CreatedAt).Take(50).ToListAsync(ct);
    }
}
