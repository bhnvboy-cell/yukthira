using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Security;

namespace YuktiraERP.Web.Pages.Admin;

[Authorize(Policy = "AdminOrAbove")]
public class FirefighterModel : PageModel
{
    private readonly IFirefighterAccessService _firefighter;
    private readonly ITenantContext _tenant;
    private readonly IAdminUserService _users;

    public FirefighterModel(IFirefighterAccessService firefighter, ITenantContext tenant, IAdminUserService users)
    {
        _firefighter = firefighter;
        _tenant = tenant;
        _users = users;
    }

    public IReadOnlyList<FirefighterSessionDto> Sessions { get; set; } = Array.Empty<FirefighterSessionDto>();
    public List<AdminUserDto> ActiveUsers { get; set; } = new();
    public IReadOnlyList<PositionDefinition> Positions => PositionAuthorityCatalog.Positions;

    [BindProperty] public string UserId { get; set; } = "";
    [BindProperty] public string TicketReference { get; set; } = "";
    [BindProperty] public string Reason { get; set; } = "";
    [BindProperty] public string ElevatedPosition { get; set; } = "ADMIN";
    [BindProperty] public int DurationHours { get; set; } = 4;

    [TempData] public string? Message { get; set; }
    [TempData] public bool IsError { get; set; }

    public async Task OnGetAsync()
    {
        ActiveUsers = (await _users.GetAllAsync()).Where(u => u.IsActive).OrderBy(u => u.UserId).ToList();
        Sessions = await _firefighter.GetSessionsAsync(_tenant.TenantId);
    }

    public async Task<IActionResult> OnPostStartAsync()
    {
        var res = await _firefighter.StartSessionAsync(
            _tenant.TenantId, UserId, TicketReference, Reason,
            User.Identity?.Name ?? "admin", ElevatedPosition, DurationHours);
        IsError = !res.Success;
        Message = res.Success ? $"Firefighter session started for {UserId} ({DurationHours}h)." : (res.Error ?? "Failed to start session.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostEndAsync(Guid id)
    {
        var ok = await _firefighter.EndSessionAsync(_tenant.TenantId, id, User.Identity?.Name ?? "admin");
        IsError = !ok;
        Message = ok ? "Firefighter session ended." : "Active session not found.";
        return RedirectToPage();
    }
}
