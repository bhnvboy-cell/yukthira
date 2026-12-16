using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Api.Controllers;

/// <summary>Command palette search (U8, Ctrl+K).</summary>
[ApiController]
[Route("api/v1/core/command-palette")]
[Authorize]
public class CommandPaletteController : ControllerBase
{
    private readonly ICommandPaletteService _palette;

    public CommandPaletteController(ICommandPaletteService palette) => _palette = palette;

    [HttpGet]
    public async Task<IActionResult> Search([FromQuery] string? q, [FromQuery] int limit = 20, CancellationToken ct = default)
    {
        var tenantId = Guid.TryParse(User.FindFirst("TenantId")?.Value, out var tid) ? tid : Guid.Empty;
        return Ok(new { data = await _palette.SearchAsync(tenantId, q, limit, ct) });
    }
}
