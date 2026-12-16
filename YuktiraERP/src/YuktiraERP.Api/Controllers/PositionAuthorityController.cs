using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Security;

namespace YuktiraERP.Api.Controllers;

[ApiController]
[Route("api/security/positions")]
[Authorize]
public class PositionAuthorityController : ControllerBase
{
    private readonly IUserPositionService _positions;
    private readonly IApprovalService _approvals;
    private readonly ITenantContext _tenant;

    public PositionAuthorityController(
        IUserPositionService positions,
        IApprovalService approvals,
        ITenantContext tenant)
    {
        _positions = positions;
        _approvals = approvals;
        _tenant = tenant;
    }

    [HttpGet("users/{userId}")]
    [Authorize(Policy = "AdminOrAbove")]
    public async Task<IActionResult> GetUserPositions(string userId)
        => Ok(new { userId, positions = await _positions.GetPositionsAsync(_tenant.TenantId, userId) });

    [HttpPost("users/{userId}/{positionCode}")]
    [Authorize(Policy = "AdminOrAbove")]
    public async Task<IActionResult> Assign(
        string userId,
        string positionCode,
        [FromQuery] bool allowConflicts = false,
        [FromQuery] DateTime? validFromUtc = null,
        [FromQuery] DateTime? validToUtc = null,
        [FromQuery] string? allowedPlants = null,
        [FromQuery] string? allowedCompanyCodes = null,
        [FromQuery] decimal? maxAmount = null)
    {
        var r = await _positions.AssignAsync(
            _tenant.TenantId, userId, positionCode, User.Identity?.Name ?? "admin",
            allowConflicts, validFromUtc, validToUtc, allowedPlants, allowedCompanyCodes, maxAmount);
        return r.Success ? Ok(r) : Conflict(r);
    }

    [HttpGet("access-review")]
    [Authorize(Policy = "AdminOrAbove")]
    public async Task<IActionResult> GetAccessReview([FromQuery] int staleAfterDays = 90)
        => Ok(await _positions.GetAccessReviewAsync(_tenant.TenantId, staleAfterDays));

    [HttpPost("access-review/{assignmentId:guid}/certify")]
    [Authorize(Policy = "AdminOrAbove")]
    public async Task<IActionResult> Certify(Guid assignmentId, [FromQuery] DateTime? newValidToUtc = null)
    {
        var ok = await _positions.CertifyAsync(_tenant.TenantId, assignmentId, User.Identity?.Name ?? "admin", newValidToUtc);
        return ok ? Ok(new { success = true }) : NotFound();
    }

    [HttpDelete("users/{userId}/{positionCode}")]
    [Authorize(Policy = "AdminOrAbove")]
    public async Task<IActionResult> Revoke(string userId, string positionCode)
        => await _positions.RevokeAsync(_tenant.TenantId, userId, positionCode) ? Ok(new { success = true }) : NotFound();

    /// <summary>Self-service position request (SAP GRC Access Request): any authenticated user can request a position for approval.</summary>
    [HttpPost("requests")]
    public async Task<IActionResult> RequestPosition([FromBody] PositionAccessRequest request)
    {
        var pos = PositionAuthorityCatalog.Find(request.PositionCode ?? "");
        if (pos == null) return BadRequest(new { error = $"Unknown position '{request.PositionCode}'." });

        var username = User.Identity?.Name ?? "";
        if (string.IsNullOrWhiteSpace(username)) return BadRequest(new { error = "User identity is required." });

        var callerId = Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var g) ? g : Guid.Empty;
        var current = await _positions.GetPositionsAsync(_tenant.TenantId, username);
        var conflicts = PositionAuthorityCatalog.CheckConflicts(current.Append(pos.Code));

        var reqId = await _approvals.CreateApprovalRequestAsync(
            _tenant.TenantId, "BASIS", "PositionRequest", pos.Code, $"{username}:{pos.Code}", 0m, callerId);

        return Ok(new { requestId = reqId, positionCode = pos.Code, conflicts, hasConflicts = conflicts.Count > 0 });
    }

    /// <summary>Admin approval of a self-service position request: enforces maker-checker and auto-assigns the position.</summary>
    [HttpPost("requests/{approvalRequestId:guid}/approve")]
    [Authorize(Policy = "AdminOrAbove")]
    public async Task<IActionResult> ApprovePositionRequest(Guid approvalRequestId, [FromQuery] bool allowConflicts = false)
    {
        var approval = await _approvals.GetApprovalByIdAsync(approvalRequestId);
        if (approval == null || !string.Equals(approval.DocumentType, "PositionRequest", StringComparison.OrdinalIgnoreCase))
            return NotFound();

        var approverId = Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var g) ? g : Guid.Empty;
        var approved = await _approvals.ApproveAsync(approvalRequestId, approverId, "Position request approved");
        if (!approved) return Conflict(new { error = "Approval rejected (maker-checker or already actioned)." });

        // DocumentNumber format is "BASIS PositionRequest {username}:{positionCode}"
        var token = approval.DocumentNumber.Split(' ').LastOrDefault() ?? "";
        var parts = token.Split(':');
        if (parts.Length != 2) return BadRequest(new { error = "Invalid position request payload." });

        var assigned = await _positions.AssignAsync(
            _tenant.TenantId, parts[0], parts[1], User.Identity?.Name ?? "admin", allowConflicts);
        return assigned.Success ? Ok(new { success = true, assigned }) : Conflict(assigned);
    }

    [HttpGet]
    [Authorize(Policy = "AdminOrAbove")]
    public IActionResult GetCatalog() => Ok(new
    {
        modules = PositionAuthorityCatalog.Modules,
        positions = PositionAuthorityCatalog.Positions.Select(p => new
        {
            p.Code, p.Name, p.Description,
            grants = p.Grants.ToDictionary(g => g.Key, g => g.Value.ToString())
        }),
        sodRules = PositionAuthorityCatalog.SodRules
    });

    [HttpPost("check")]
    [Authorize(Policy = "AdminOrAbove")]
    public IActionResult Check([FromBody] PositionCheckRequest request)
    {
        var conflicts = PositionAuthorityCatalog.CheckConflicts(request.Positions ?? new List<string>());
        return Ok(new { conflicts, hasConflicts = conflicts.Count > 0 });
    }
}

public class PositionCheckRequest { public List<string>? Positions { get; set; } }
public class PositionAccessRequest { public string? PositionCode { get; set; } public string? Reason { get; set; } }
