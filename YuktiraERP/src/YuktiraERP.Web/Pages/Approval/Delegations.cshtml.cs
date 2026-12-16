using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Security;

namespace YuktiraERP.Web.Pages.Approval;

[Authorize]
public class DelegationsModel : PageModel
{
    private readonly IApprovalDelegationService _delegations;
    private readonly ITenantContext _tenant;
    private readonly IAdminUserService _users;

    public DelegationsModel(IApprovalDelegationService delegations, ITenantContext tenant, IAdminUserService users)
    {
        _delegations = delegations;
        _tenant = tenant;
        _users = users;
    }

    public IReadOnlyList<ApprovalDelegationDto> ActiveDelegations { get; set; } = Array.Empty<ApprovalDelegationDto>();
    public List<AdminUserDto> ActiveUsers { get; set; } = new();
    public Dictionary<Guid, string> UserNames { get; } = new();
    public IReadOnlyList<string> Modules => PositionAuthorityCatalog.Modules;
    public bool IsAdmin => User.IsInRole("ADMIN") || User.IsInRole("SUPER_USER");

    [BindProperty] public Guid? DelegatorId { get; set; }
    [BindProperty] public Guid SubstituteId { get; set; }
    [BindProperty] public DateTime ValidFrom { get; set; } = DateTime.UtcNow.Date;
    [BindProperty] public DateTime ValidTo { get; set; } = DateTime.UtcNow.Date.AddDays(7);
    [BindProperty] public string? Module { get; set; }
    [BindProperty] public string? Reason { get; set; }

    [TempData] public string? Message { get; set; }
    [TempData] public bool IsError { get; set; }

    private Guid CurrentUserId =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var g) ? g : Guid.Empty;

    public async Task OnGetAsync()
    {
        ActiveUsers = (await _users.GetAllAsync()).Where(u => u.IsActive).OrderBy(u => u.UserId).ToList();
        foreach (var u in ActiveUsers) UserNames[u.Id] = $"{u.UserId} ({u.Role})";
        ActiveDelegations = IsAdmin
            ? await _delegations.GetActiveAsync(_tenant.TenantId)
            : await _delegations.GetForUserAsync(_tenant.TenantId, CurrentUserId);
    }

    public async Task<IActionResult> OnPostCreateAsync()
    {
        var delegator = IsAdmin && DelegatorId.HasValue && DelegatorId.Value != Guid.Empty
            ? DelegatorId.Value
            : CurrentUserId;

        var res = await _delegations.CreateAsync(
            _tenant.TenantId, delegator, SubstituteId,
            DateTime.SpecifyKind(ValidFrom, DateTimeKind.Utc),
            DateTime.SpecifyKind(ValidTo.Date.AddDays(1).AddSeconds(-1), DateTimeKind.Utc),
            Module, Reason, User.Identity?.Name ?? CurrentUserId.ToString());

        IsError = !res.Success;
        Message = res.Success ? "Substitute approver assigned." : (res.Error ?? "Could not create delegation.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRevokeAsync(Guid id)
    {
        var ok = await _delegations.RevokeAsync(_tenant.TenantId, id);
        IsError = !ok;
        Message = ok ? "Delegation revoked." : "Delegation not found.";
        return RedirectToPage();
    }
}
