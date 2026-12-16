using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ApprovalsController : ControllerBase
{
    private readonly IApprovalService _approvalService;
    private readonly IApprovalDelegationService _delegations;

    public ApprovalsController(IApprovalService approvalService, IApprovalDelegationService delegations)
    {
        _approvalService = approvalService;
        _delegations = delegations;
    }

    [HttpGet("pending")]
    public async Task<IActionResult> GetPending()
    {
        var tenantId = GetTenantId();
        var userId = GetUserId();
        var pending = await _approvalService.GetPendingApprovalsAsync(tenantId, userId);
        return Ok(pending);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var approval = await _approvalService.GetApprovalByIdAsync(id);
        if (approval == null) return NotFound();
        return Ok(approval);
    }

    [HttpPost("{id}/approve")]
    public async Task<IActionResult> Approve(Guid id, [FromBody] ApprovalActionRequest request)
    {
        var userId = GetUserId();
        var result = await _approvalService.ApproveAsync(id, userId, request.Comments);
        return Ok(new { success = result });
    }

    [HttpPost("{id}/reject")]
    public async Task<IActionResult> Reject(Guid id, [FromBody] ApprovalActionRequest request)
    {
        var userId = GetUserId();
        var result = await _approvalService.RejectAsync(id, userId, request.Comments ?? "Rejected");
        return Ok(new { success = result });
    }

    [HttpPost("{id}/escalate")]
    [Authorize(Policy = "AdminOrAbove")]
    public async Task<IActionResult> Escalate(Guid id)
    {
        var result = await _approvalService.EscalateAsync(id);
        return Ok(new { success = result });
    }

    [HttpGet("{id}/next-approver")]
    public async Task<IActionResult> GetNextApprover(Guid id)
    {
        var approverId = await _approvalService.GetNextApproverAsync(id);
        return Ok(new { approverId, configured = approverId != null });
    }

    [HttpPost("{id}/assign-approver")]
    [Authorize(Policy = "AdminOrAbove")]
    public async Task<IActionResult> AssignApprover(Guid id, [FromBody] AssignApproverRequest request)
    {
        var isAdmin = User.IsInRole("ADMIN") || User.IsInRole("SUPER_USER");
        var ok = await _approvalService.AssignApproverAsync(id, request.ApproverId, GetUserId(), isAdmin);
        return ok ? Ok(new { success = true }) : Conflict(new { success = false, message = "Request not pending or approver already assigned." });
    }

    [HttpGet("delegations")]
    public async Task<IActionResult> GetDelegations()
    {
        var tenantId = GetTenantId();
        var isAdmin = User.IsInRole("ADMIN") || User.IsInRole("SUPER_USER");
        var items = isAdmin
            ? await _delegations.GetActiveAsync(tenantId)
            : await _delegations.GetForUserAsync(tenantId, GetUserId());
        return Ok(items);
    }

    [HttpPost("delegations")]
    public async Task<IActionResult> CreateDelegation([FromBody] CreateDelegationRequest request)
    {
        var tenantId = GetTenantId();
        var callerId = GetUserId();
        var isAdmin = User.IsInRole("ADMIN") || User.IsInRole("SUPER_USER");
        var delegatorId = isAdmin && request.DelegatorId.HasValue && request.DelegatorId.Value != Guid.Empty
            ? request.DelegatorId.Value
            : callerId;

        var result = await _delegations.CreateAsync(
            tenantId, delegatorId, request.SubstituteId,
            request.ValidFromUtc, request.ValidToUtc,
            request.Module, request.Reason, User.Identity?.Name ?? callerId.ToString());
        return result.Success ? Ok(result) : BadRequest(result);
    }

    [HttpDelete("delegations/{id:guid}")]
    public async Task<IActionResult> RevokeDelegation(Guid id)
    {
        var ok = await _delegations.RevokeAsync(GetTenantId(), id);
        return ok ? Ok(new { success = true }) : NotFound();
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateApprovalRequest request)
    {
        var tenantId = GetTenantId();
        var userId = GetUserId();
        var id = await _approvalService.CreateApprovalRequestAsync(tenantId, request.Module, request.DocumentType, request.DocumentId, request.DocumentNumber, request.Amount, userId);
        return Ok(new { id });
    }

    private Guid GetUserId() =>
        Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var uid) ? uid : Guid.Empty;

    private Guid GetTenantId() =>
        Guid.TryParse(User.FindFirst("TenantId")?.Value, out var tid) ? tid : Guid.Empty;
}

public class AssignApproverRequest { public Guid ApproverId { get; set; } }
public class CreateDelegationRequest
{
    public Guid? DelegatorId { get; set; }
    public Guid SubstituteId { get; set; }
    public DateTime ValidFromUtc { get; set; }
    public DateTime ValidToUtc { get; set; }
    public string? Module { get; set; }
    public string? Reason { get; set; }
}
public class ApprovalActionRequest { public string? Comments { get; set; } }
public class CreateApprovalRequest
{
    public string Module { get; set; } = string.Empty;
    public string DocumentType { get; set; } = string.Empty;
    public string DocumentId { get; set; } = string.Empty;
    public string DocumentNumber { get; set; } = string.Empty;
    public decimal Amount { get; set; }
}
