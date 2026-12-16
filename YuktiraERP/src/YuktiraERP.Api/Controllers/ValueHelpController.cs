using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Api.Controllers;

/// <summary>Value help (E2): searchable lists plus per-user recent and favorites.</summary>
[ApiController]
[Route("api/v1/core/value-help")]
[Authorize]
public class ValueHelpController : ControllerBase
{
    private readonly IValueHelpService _valueHelp;

    public ValueHelpController(IValueHelpService valueHelp) => _valueHelp = valueHelp;

    [HttpGet("{kind}")]
    public async Task<IActionResult> Search(string kind, [FromQuery] string? q, [FromQuery] int limit = 20, CancellationToken ct = default)
        => Ok(new { data = await _valueHelp.SearchAsync(TenantId, kind, q, limit, ct), tenantId = TenantId });

    [HttpPost("recent")]
    public async Task<IActionResult> RecordRecent([FromBody] ValueHelpUsageRequest request, CancellationToken ct)
    {
        await _valueHelp.RecordUsageAsync(TenantId, UserId, request.Kind, request.Value, request.Label ?? "", ct);
        return Ok(new { success = true });
    }

    [HttpGet("recent/{kind}")]
    public async Task<IActionResult> Recent(string kind, [FromQuery] int count = 10)
        => Ok(new { data = await _valueHelp.GetRecentAsync(TenantId, UserId, kind, count) });

    [HttpGet("favorites/{kind}")]
    public async Task<IActionResult> Favorites(string kind)
        => Ok(new { data = await _valueHelp.GetFavoritesAsync(TenantId, UserId, kind) });

    [HttpPost("favorite")]
    public async Task<IActionResult> ToggleFavorite([FromBody] ValueHelpUsageRequest request, CancellationToken ct)
    {
        var isFavorite = await _valueHelp.ToggleFavoriteAsync(TenantId, UserId, request.Kind, request.Value, request.Label ?? "", ct);
        return Ok(new { success = true, isFavorite });
    }

    private Guid TenantId =>
        Guid.TryParse(User.FindFirst("TenantId")?.Value, out var tid) ? tid : Guid.Empty;

    private string UserId =>
        User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "";
}

public class ValueHelpUsageRequest
{
    public string Kind { get; set; } = "";
    public string Value { get; set; } = "";
    public string? Label { get; set; }
}
