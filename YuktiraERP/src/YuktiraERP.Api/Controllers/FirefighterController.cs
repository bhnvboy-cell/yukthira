using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Api.Controllers;

[ApiController]
[Route("api/security/firefighter")]
[Authorize(Policy = "AdminOrAbove")]
public class FirefighterController : ControllerBase
{
    private readonly IFirefighterAccessService _firefighter;
    private readonly ITenantContext _tenant;

    public FirefighterController(IFirefighterAccessService firefighter, ITenantContext tenant)
    {
        _firefighter = firefighter;
        _tenant = tenant;
    }

    [HttpGet]
    public async Task<IActionResult> GetSessions([FromQuery] bool activeOnly = false)
        => Ok(await _firefighter.GetSessionsAsync(_tenant.TenantId, activeOnly));

    [HttpPost("start")]
    public async Task<IActionResult> Start([FromBody] StartFirefighterRequest request)
    {
        var granter = User.Identity?.Name ?? "admin";
        var res = await _firefighter.StartSessionAsync(
            _tenant.TenantId, request.UserId, request.TicketReference, request.Reason,
            granter, request.ElevatedPosition ?? "ADMIN", request.DurationHours <= 0 ? 4 : request.DurationHours);
        return res.Success ? Ok(res) : BadRequest(res);
    }

    [HttpPost("{id:guid}/end")]
    public async Task<IActionResult> End(Guid id)
    {
        var ok = await _firefighter.EndSessionAsync(_tenant.TenantId, id, User.Identity?.Name ?? "admin");
        return ok ? Ok(new { success = true }) : NotFound();
    }
}

public class StartFirefighterRequest
{
    public string UserId { get; set; } = "";
    public string TicketReference { get; set; } = "";
    public string Reason { get; set; } = "";
    public string? ElevatedPosition { get; set; } = "ADMIN";
    public int DurationHours { get; set; } = 4;
}
