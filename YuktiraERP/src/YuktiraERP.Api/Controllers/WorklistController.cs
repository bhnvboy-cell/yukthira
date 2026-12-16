using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Api.Controllers;

/// <summary>Launchpad worklist / inbox (U7).</summary>
[ApiController]
[Route("api/v1/core/worklist")]
[Authorize]
public class WorklistController : ControllerBase
{
    private readonly IWorklistService _worklist;

    public WorklistController(IWorklistService worklist) => _worklist = worklist;

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var tenantId = Guid.TryParse(User.FindFirst("TenantId")?.Value, out var tid) ? tid : Guid.Empty;
        return Ok(await _worklist.GetWorklistAsync(tenantId, null, ct));
    }
}
