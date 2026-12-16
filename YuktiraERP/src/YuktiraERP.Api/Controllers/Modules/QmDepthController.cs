using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Contracts.Qm;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Api.Controllers.Modules;

/// <summary>
/// QM depth API: QA32 worklist, QE51N results recording, QA11 usage decision,
/// inspection plans, certificates of analysis and cross-module integration triggers.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/qm")]
public class QmDepthController : ControllerBase
{
    private readonly IQmDepthService _qm;
    private readonly IQmQueryService _query;
    private readonly IQmLotCreationService _lots;
    private readonly IQmVendorRatingContract _vendorRatings;
    private readonly IPmCalibrationContract _calibration;
    private readonly ITenantContext _tenant;

    public QmDepthController(
        IQmDepthService qm,
        IQmQueryService query,
        IQmLotCreationService lots,
        IQmVendorRatingContract vendorRatings,
        IPmCalibrationContract calibration,
        ITenantContext tenant)
    {
        _qm = qm;
        _query = query;
        _lots = lots;
        _vendorRatings = vendorRatings;
        _calibration = calibration;
        _tenant = tenant;
    }

    private Guid TenantId => _tenant.TenantId != Guid.Empty
        ? _tenant.TenantId
        : Guid.Parse("00000000-0000-0000-0000-000000000001");

    // ── QA32 worklist ────────────────────────────────────────────────────────
    [HttpGet("worklist")]
    public async Task<IActionResult> GetWorklist([FromQuery] QmWorklistFilter filter, CancellationToken ct)
        => Ok(new { data = await _qm.GetWorklistAsync(filter, TenantId, ct) });

    // ── QE51N results recording ──────────────────────────────────────────────
    [HttpGet("lots/{lotId:guid}/results")]
    public async Task<IActionResult> GetResults(Guid lotId, CancellationToken ct)
    {
        var view = await _qm.GetLotResultsAsync(lotId, TenantId, ct);
        return view == null ? NotFound() : Ok(view);
    }

    [HttpPost("lots/{lotId:guid}/results")]
    public async Task<IActionResult> RecordResult(Guid lotId, [FromBody] QmResultRecordRequest request, CancellationToken ct)
    {
        var response = await _qm.RecordResultAsync(lotId, request, TenantId, ct);
        return response.Success ? Ok(response) : BadRequest(response);
    }

    // ── QA11 usage decision ──────────────────────────────────────────────────
    [HttpGet("lots/{lotId:guid}/usage-decision/preview")]
    public async Task<IActionResult> GetUsageDecisionPreview(Guid lotId, CancellationToken ct)
    {
        var view = await _qm.GetUsageDecisionPreviewAsync(lotId, TenantId, ct);
        return view == null ? NotFound() : Ok(view);
    }

    [HttpPost("lots/{lotId:guid}/usage-decision")]
    [Authorize(Policy = "PowerUserOrAbove")]
    public async Task<IActionResult> PostUsageDecision(Guid lotId, [FromBody] QmUsageDecisionRequest request, CancellationToken ct)
    {
        var response = await _qm.PostUsageDecisionAsync(lotId, request, TenantId, ct);
        return response.Success ? Ok(response) : BadRequest(response);
    }

    // ── Inspection plans & MICs ──────────────────────────────────────────────
    [HttpGet("plans")]
    public async Task<IActionResult> GetPlans([FromQuery] string? plant, [FromQuery] string? materialCode, CancellationToken ct)
        => Ok(new { data = await _qm.GetPlansAsync(TenantId, plant, materialCode, ct) });

    [HttpPost("plans")]
    [Authorize(Policy = "PowerUserOrAbove")]
    public async Task<IActionResult> CreatePlan([FromBody] QmPlanCreateRequest request, CancellationToken ct)
        => Ok(await _qm.CreatePlanAsync(request, TenantId, ct));

    // ── Certificate of analysis ──────────────────────────────────────────────
    [HttpGet("lots/{lotId:guid}/coa")]
    public async Task<IActionResult> GetCoa(Guid lotId, CancellationToken ct)
    {
        var coa = await _qm.GenerateCertificateOfAnalysisAsync(lotId, TenantId, ct);
        return coa == null ? NotFound() : Ok(coa);
    }

    // ── Quality notifications ────────────────────────────────────────────────
    [HttpPost("notifications")]
    public async Task<IActionResult> CreateNotification([FromBody] QmNotificationCreateRequest request, CancellationToken ct)
        => Ok(await _qm.CreateNotificationAsync(request, TenantId, ct));

    // ── Vendor quality rating (MM-facing) ────────────────────────────────────
    [HttpGet("vendor-rating/{vendorId:guid}")]
    public async Task<IActionResult> GetVendorRating(Guid vendorId, CancellationToken ct)
    {
        var rating = await _vendorRatings.GetVendorRatingAsync(vendorId, TenantId, ct);
        return rating == null ? NotFound() : Ok(rating);
    }

    // ── PM calibration guard ─────────────────────────────────────────────────
    [HttpGet("pm/equipment/{equipmentId}/calibration")]
    public async Task<IActionResult> GetCalibrationStatus(string equipmentId, CancellationToken ct)
    {
        var status = await _calibration.GetStatusAsync(equipmentId, DateTime.UtcNow, ct);
        return status == null ? NotFound() : Ok(status);
    }

    // ── MM/SD-facing batch release check ─────────────────────────────────────
    [HttpGet("batches/{batchNumber}/released")]
    public async Task<IActionResult> IsBatchReleased(string batchNumber, [FromQuery] string plant = "1000", CancellationToken ct = default)
        => Ok(new { batchNumber, plant, released = await _query.IsBatchReleasedAsync(batchNumber, plant, TenantId, ct) });

    // ── Integration triggers (MM/PP/SD adapters) ─────────────────────────────
    [HttpPost("integration/goods-receipt")]
    public async Task<IActionResult> TriggerGoodsReceiptLot([FromBody] QmLotCreateModel model, CancellationToken ct)
    {
        model.OriginCode = QmOrigins.GoodsReceipt;
        model.SourceModule = "MM";
        return Ok(await _lots.CreateLotAsync(model, TenantId, ct));
    }

    [HttpPost("integration/production-released")]
    public async Task<IActionResult> TriggerProductionReleasedLot([FromBody] QmLotCreateModel model, CancellationToken ct)
    {
        model.OriginCode = QmOrigins.InProcess;
        model.SourceModule = "PP";
        return Ok(await _lots.CreateLotAsync(model, TenantId, ct));
    }

    [HttpPost("integration/production-output")]
    public async Task<IActionResult> TriggerProductionOutputLot([FromBody] QmLotCreateModel model, CancellationToken ct)
    {
        model.OriginCode = QmOrigins.AfterProduction;
        model.SourceModule = "PP";
        return Ok(await _lots.CreateLotAsync(model, TenantId, ct));
    }

    [HttpPost("integration/outbound-delivery")]
    public async Task<IActionResult> TriggerOutboundDeliveryLot([FromBody] QmLotCreateModel model, CancellationToken ct)
    {
        model.OriginCode = QmOrigins.OutboundDelivery;
        model.SourceModule = "SD";
        return Ok(await _lots.CreateLotAsync(model, TenantId, ct));
    }
}
