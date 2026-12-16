using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using YuktiraERP.Core.MultiPortal;

namespace YuktiraERP.Web.Pages.Access;

public class ApprovalInboxModel : PageModel
{
    private readonly IGrcGovernanceService _grc;
    public ApprovalInboxModel(IGrcGovernanceService grc) => _grc = grc;
    public IReadOnlyList<AccessRequestDetailDto> PendingRequests { get; set; } = [];
    public string? Message { get; set; }

    private Guid TenantId => Guid.TryParse(User.FindFirst("TenantId")?.Value, out var t) ? t : Guid.Parse("00000000-0000-0000-0000-000000000001");

    public async Task OnGetAsync(CancellationToken ct)
    {
        PendingRequests = (await _grc.ListRequestsAsync(TenantId, ct: ct))
            .Where(r => r.Status == "PendingApproval").ToList();
    }

    public async Task<IActionResult> OnPostAsync(Guid requestId, string decision, string? mitigatingControlId, CancellationToken ct)
    {
        try
        {
            var res = await _grc.ProcessApprovalDecisionAsync(new ApprovalDecisionCommand(
                TenantId, requestId, User.Identity?.Name ?? "admin", decision, "", mitigatingControlId), ct);
            Message = $"Request {res.RequestNumber}: {decision} processed → Status: {res.Status} (Stage: {res.CurrentStage}).";
        }
        catch (Exception ex) { Message = $"Error: {ex.Message}"; }
        await OnGetAsync(ct);
        return Page();
    }
}
