using Microsoft.AspNetCore.Authorization;
using YuktiraERP.Core.Domain.Modules;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Web.Pages;

/// <summary>Launchpad (U7): role tiles + worklist inbox + command palette hint.</summary>
[Authorize]
public class LaunchpadModel : YuktiraPageModel
{
    private readonly IModuleCatalog _catalog;
    private readonly IWorklistService _worklist;
    private readonly ITenantContext _tenant;

    public LaunchpadModel(IModuleCatalog catalog, IWorklistService worklist, ITenantContext tenant)
    {
        _catalog = catalog;
        _worklist = worklist;
        _tenant = tenant;
    }

    public List<IGrouping<string, ModuleDefinition>> ModuleGroups { get; private set; } = new();
    public WorklistSummary Worklist { get; private set; } = new(new List<WorklistItem>(), DateTime.UtcNow);

    public async Task OnGetAsync(CancellationToken ct)
    {
        ModuleGroups = _catalog.Modules.GroupBy(m => m.Category).ToList();
        Worklist = await _worklist.GetWorklistAsync(_tenant.TenantId, null, ct);
    }
}
