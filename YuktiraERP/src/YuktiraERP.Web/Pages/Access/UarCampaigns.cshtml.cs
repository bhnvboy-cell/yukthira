using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.MultiPortal;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Web.Pages.Access;

public class UarCampaignsModel : PageModel
{
    private readonly YuktiraDbContext _db;
    private readonly IGrcGovernanceService _grc;
    public UarCampaignsModel(YuktiraDbContext db, IGrcGovernanceService grc) { _db = db; _grc = grc; }
    public List<GrcUarReviewItemEntity> Items { get; set; } = [];
    public string? Message { get; set; }

    private Guid TenantId => Guid.TryParse(User.FindFirst("TenantId")?.Value, out var t) ? t : Guid.Parse("00000000-0000-0000-0000-000000000001");

    public async Task OnGetAsync(CancellationToken ct)
    {
        Items = await _db.GrcUarReviewItems.IgnoreQueryFilters()
            .Where(i => i.TenantId == TenantId && !i.IsDeleted)
            .OrderByDescending(i => i.CreatedAt).Take(100).ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostAsync(Guid itemId, string decision, CancellationToken ct)
    {
        try
        {
            await _grc.SubmitUarDecisionAsync(TenantId, itemId, User.Identity?.Name ?? "admin", decision, "", ct);
            Message = $"UAR item updated: {decision}.";
        }
        catch (Exception ex) { Message = $"Error: {ex.Message}"; }
        await OnGetAsync(ct);
        return Page();
    }
}
