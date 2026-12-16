using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using YuktiraERP.Core.Security;

namespace YuktiraERP.Web.Pages.Admin;

[Authorize(Policy = "AdminOrAbove")]
public class PositionAuthorityModel : PageModel
{
    private readonly YuktiraERP.Core.Interfaces.IUserPositionService _positions;
    private readonly YuktiraERP.Core.Interfaces.ITenantContext _tenant;
    private readonly YuktiraERP.Core.Interfaces.IAdminUserService _users;
    public PositionAuthorityModel(
        YuktiraERP.Core.Interfaces.IUserPositionService positions,
        YuktiraERP.Core.Interfaces.ITenantContext tenant,
        YuktiraERP.Core.Interfaces.IAdminUserService users)
    { _positions = positions; _tenant = tenant; _users = users; }

    [BindProperty] public string? LookupUser { get; set; }
    [BindProperty] public string? PositionCode { get; set; }
    [BindProperty] public bool AllowConflicts { get; set; }
    [BindProperty] public DateTime? ValidFrom { get; set; }
    [BindProperty] public DateTime? ValidTo { get; set; }
    [BindProperty] public string? AllowedPlants { get; set; }
    [BindProperty] public string? AllowedCompanyCodes { get; set; }
    [BindProperty] public decimal? MaxAmount { get; set; }
    public List<YuktiraERP.Core.Interfaces.AdminUserDto> ActiveUsers { get; set; } = new();
    public IReadOnlyList<string> UserPositions { get; set; } = Array.Empty<string>();
    public IReadOnlyList<YuktiraERP.Core.Interfaces.AccessReviewItemDto> ReviewItems { get; set; } = Array.Empty<YuktiraERP.Core.Interfaces.AccessReviewItemDto>();
    public string? Message { get; set; }
    public bool IsError { get; set; }

    private async Task LoadUserAsync()
    {
        ActiveUsers = (await _users.GetAllAsync()).Where(u => u.IsActive).OrderBy(u => u.UserId).ToList();
        if (!string.IsNullOrWhiteSpace(LookupUser))
            UserPositions = await _positions.GetPositionsAsync(_tenant.TenantId, LookupUser.Trim());
        ReviewItems = await _positions.GetAccessReviewAsync(_tenant.TenantId);
    }

    public async Task OnPostLookupAsync() => await LoadUserAsync();

    public async Task OnPostAssignAsync()
    {
        var fromUtc = ValidFrom.HasValue ? DateTime.SpecifyKind(ValidFrom.Value.Date, DateTimeKind.Utc) : (DateTime?)null;
        var toUtc = ValidTo.HasValue ? DateTime.SpecifyKind(ValidTo.Value.Date.AddDays(1).AddSeconds(-1), DateTimeKind.Utc) : (DateTime?)null;
        var r = await _positions.AssignAsync(
            _tenant.TenantId, (LookupUser ?? "").Trim(), PositionCode ?? "", User.Identity?.Name ?? "admin",
            AllowConflicts, fromUtc, toUtc, AllowedPlants, AllowedCompanyCodes, MaxAmount);
        IsError = !r.Success;
        Message = r.Success ? "Position assigned." : r.Error + (r.Conflicts.Count > 0 ? " " + string.Join(" ", r.Conflicts.Select(c => c.Reason)) : "");
        await LoadUserAsync();
    }

    public async Task OnPostRevokeAsync()
    {
        var ok = await _positions.RevokeAsync(_tenant.TenantId, (LookupUser ?? "").Trim(), PositionCode ?? "");
        IsError = !ok; Message = ok ? "Position revoked." : "Assignment not found.";
        await LoadUserAsync();
    }

    public async Task OnPostCertifyAsync(Guid assignmentId)
    {
        var ok = await _positions.CertifyAsync(_tenant.TenantId, assignmentId, User.Identity?.Name ?? "admin");
        IsError = !ok; Message = ok ? "Assignment certified." : "Assignment not found.";
        await LoadUserAsync();
    }

    public async Task OnPostRevokeItemAsync(string userId, string positionCode)
    {
        var ok = await _positions.RevokeAsync(_tenant.TenantId, userId, positionCode);
        IsError = !ok; Message = ok ? "Position revoked." : "Assignment not found.";
        await LoadUserAsync();
    }

    public IReadOnlyList<PositionDefinition> Positions => PositionAuthorityCatalog.Positions;
    public IReadOnlyList<string> Modules => PositionAuthorityCatalog.Modules;
    [BindProperty] public List<string> Selected { get; set; } = new();
    public IReadOnlyList<SodConflict>? Conflicts { get; set; }

    public static string Letters(Authority a) =>
        a == Authority.None ? "–" :
        a == Authority.All ? "ALL" :
        string.Concat(
            a.HasFlag(Authority.Display) ? "D" : "", a.HasFlag(Authority.Create) ? "C" : "",
            a.HasFlag(Authority.Change) ? "M" : "", a.HasFlag(Authority.Delete) ? "X" : "",
            a.HasFlag(Authority.Approve) ? "A" : "", a.HasFlag(Authority.Post) ? "P" : "",
            a.HasFlag(Authority.Configure) ? "G" : "");

    public async Task OnGetAsync() => await LoadUserAsync();

    public async Task OnPostCheckAsync()
    {
        Conflicts = PositionAuthorityCatalog.CheckConflicts(Selected ?? new());
        await LoadUserAsync();
    }
}
