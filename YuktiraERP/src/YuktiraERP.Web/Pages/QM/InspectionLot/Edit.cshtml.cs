using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data.Entities;
namespace YuktiraERP.Web.Pages.QM.InspectionLot;
[Authorize]
public class EditModel : PageModel
{
    private const string LockType = "InspectionLot";
    private readonly IRepository<InspectionLotEntity, Guid> _repo;
    private readonly IDocumentLockService _locks;
    private readonly ITenantContext _tenant;
    public EditModel(IRepository<InspectionLotEntity, Guid> repo, IDocumentLockService locks, ITenantContext tenant)
    { _repo = repo; _locks = locks; _tenant = tenant; }
    [BindProperty] public InspectionLotEntity Lot { get; set; } = new();
    /// <summary>Set when another user holds the exclusive lock; the page is then display-only.</summary>
    public string? LockedByOther { get; set; }
    private string Me => User.Identity?.Name ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "unknown";

    public async Task<IActionResult> OnGetAsync(Guid? id)
    {
        if (id == null || id == Guid.Empty) return RedirectToPage("/QM/Index");
        var entity = await _repo.GetByIdAsync(id.Value);
        if (entity == null) return NotFound();
        Lot = entity;
        var r = await _locks.TryAcquireAsync(_tenant.TenantId, LockType, id.Value.ToString(), Me);
        if (!r.Acquired) LockedByOther = r.Message;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var held = await _locks.GetLockAsync(_tenant.TenantId, LockType, Lot.Id.ToString());
        if (held != null && !string.Equals(held.LockedBy, Me, StringComparison.OrdinalIgnoreCase))
        {
            LockedByOther = $"Inspection lot is locked by {held.LockedBy} until {held.ExpiresAt:u}.";
            return Page();
        }
        if (!ModelState.IsValid) return Page();
        await _repo.UpdateAsync(Lot);
        await _locks.ReleaseAsync(_tenant.TenantId, LockType, Lot.Id.ToString(), Me);
        return RedirectToPage("/QM/Index");
    }

    /// <summary>Cancel: release the lock held by the current user.</summary>
    public async Task<IActionResult> OnPostCancelAsync(Guid id)
    {
        await _locks.ReleaseAsync(_tenant.TenantId, LockType, id.ToString(), Me);
        return RedirectToPage("/QM/Index");
    }
}
