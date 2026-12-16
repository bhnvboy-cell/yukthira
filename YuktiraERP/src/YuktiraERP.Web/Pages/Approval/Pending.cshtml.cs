using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Authorization;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data.Entities;
namespace YuktiraERP.Web.Pages.Approval;
[Authorize]
public class PendingModel : PageModel
{
    private readonly IRepository<ApprovalRequestEntity, Guid> _repo;
    private readonly IApprovalService _approvals;
    private readonly IAdminUserService _users;
    public PendingModel(IRepository<ApprovalRequestEntity, Guid> repo, IApprovalService approvals, IAdminUserService users)
    { _repo = repo; _approvals = approvals; _users = users; }
    public List<ApprovalRequestEntity> Items { get; set; } = new();
    public List<AdminUserDto> ActiveUsers { get; set; } = new();
    public Dictionary<Guid, string> UserDisplayNames { get; } = new();
    /// <summary>Next approver per request id; absent = none configured.</summary>
    public Dictionary<Guid, Guid> NextApprovers { get; } = new();
    public bool IsAdmin => User.IsInRole("ADMIN") || User.IsInRole("SUPER_USER");
    [TempData] public string? Message { get; set; }

    public async Task OnGetAsync()
    {
        ActiveUsers = (await _users.GetAllAsync()).Where(u => u.IsActive).OrderBy(u => u.UserId).ToList();
        foreach (var u in ActiveUsers)
            UserDisplayNames[u.Id] = string.IsNullOrWhiteSpace(u.UserName) ? u.UserId : $"{u.UserId} ({u.UserName})";

        Items = (await _repo.GetAllAsync()).Where(a => a.Status == "Pending").ToList();
        foreach (var a in Items)
        {
            var next = await _approvals.GetNextApproverAsync(a.Id);
            if (next != null) NextApprovers[a.Id] = next.Value;
        }
    }

    public async Task<IActionResult> OnPostAssignAsync(Guid id, Guid approverId)
    {
        if (!IsAdmin) return Forbid();
        var uid = Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var g) ? g : Guid.Empty;
        var ok = await _approvals.AssignApproverAsync(id, approverId, uid, true);
        Message = ok ? "Approver assigned." : "Could not assign: request not pending or approver already set.";
        return RedirectToPage();
    }
}
