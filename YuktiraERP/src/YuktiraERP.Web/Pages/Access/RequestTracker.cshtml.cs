using Microsoft.AspNetCore.Mvc.RazorPages;
using YuktiraERP.Core.MultiPortal;

namespace YuktiraERP.Web.Pages.Access;

public class RequestTrackerModel : PageModel
{
    private readonly IGrcGovernanceService _grc;
    public RequestTrackerModel(IGrcGovernanceService grc) => _grc = grc;
    public IReadOnlyList<AccessRequestDetailDto> Requests { get; set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        var tid = Guid.TryParse(User.FindFirst("TenantId")?.Value, out var t) ? t : Guid.Parse("00000000-0000-0000-0000-000000000001");
        Requests = await _grc.ListRequestsAsync(tid, ct: ct);
    }
}
