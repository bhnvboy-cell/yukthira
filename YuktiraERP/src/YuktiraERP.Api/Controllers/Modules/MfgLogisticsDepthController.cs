using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Api.Controllers.Modules;

[ApiController]
[Authorize(Policy = "PowerUserOrAbove")]
[Route("api/v1/mfg")]
public class MfgLogisticsDepthController : ControllerBase
{
    private readonly YuktiraDbContext _db;
    private readonly IPhase6MfgLogisticsService _svc;

    public MfgLogisticsDepthController(YuktiraDbContext db, IPhase6MfgLogisticsService svc)
    {
        _db = db;
        _svc = svc;
    }

    private Guid GetTenantId()
    {
        var claim = User.FindFirst("tenant_id")?.Value ?? User.FindFirst("TenantId")?.Value;
        return Guid.TryParse(claim, out var g) ? g : Guid.Parse("00000000-0000-0000-0000-000000000001");
    }

    public record CostRollupRequest(
        string MaterialCode,
        decimal MaterialCost,
        decimal LaborAndOverheadCost,
        decimal CoProductCredit,
        decimal ActualTotalCost,
        decimal WipAmount,
        decimal PriceVariance,
        decimal UsageVariance,
        decimal LotSizeVariance,
        bool SettleToFi = true);

    [HttpPost("costing/rollup-settle")]
    public async Task<IActionResult> RollupAndSettle([FromBody] CostRollupRequest req, CancellationToken ct)
        => Ok(await _svc.RollupAndSettleCostAsync(
            GetTenantId(),
            req.MaterialCode,
            req.MaterialCost,
            req.LaborAndOverheadCost,
            req.CoProductCredit,
            req.ActualTotalCost,
            req.WipAmount,
            req.PriceVariance,
            req.UsageVariance,
            req.LotSizeVariance,
            req.SettleToFi,
            ct));

    public record CreateEcoRequest(string ChangeNumber, string TargetMaterialCode, string BomVersion, string RoutingVersion, DateTime EffectivityDate, string Description);

    [HttpPost("plm/eco")]
    public async Task<IActionResult> CreateEco([FromBody] CreateEcoRequest req, CancellationToken ct)
    {
        var eco = new EngineeringChangeOrderEntity
        {
            TenantId = GetTenantId(),
            ChangeNumber = req.ChangeNumber,
            TargetMaterialCode = req.TargetMaterialCode,
            BomVersion = req.BomVersion,
            RoutingVersion = req.RoutingVersion,
            EffectivityDate = req.EffectivityDate,
            Description = req.Description
        };
        _db.EngineeringChangeOrders.Add(eco);
        await _db.SaveChangesAsync(ct);
        return Ok(eco);
    }

    [HttpPost("kanban/{cycleId:guid}/trigger")]
    public async Task<IActionResult> TriggerKanban(Guid cycleId, [FromQuery] string status = "Empty", CancellationToken ct = default)
        => Ok(await _svc.TriggerKanbanSignalAsync(GetTenantId(), cycleId, status, ct));

    public record RecordEpcisRequest(string GtinOrMaterial, string SerialNumber, string BatchNumber, string BizStep = "commissioning", string Disposition = "active");

    [HttpPost("serialization/epcis2")]
    public async Task<IActionResult> RecordEpcis2([FromBody] RecordEpcisRequest req, CancellationToken ct)
        => Ok(await _svc.RecordEpcis2EventAsync(GetTenantId(), req.GtinOrMaterial, req.SerialNumber, req.BatchNumber, req.BizStep, req.Disposition, ct));

    [HttpGet("serialization/sscc")]
    public IActionResult GenerateSscc([FromQuery] string companyPrefix = "0614141", [FromQuery] string serialRef = "000001")
        => Ok(new { sscc18 = _svc.GenerateSscc18(companyPrefix, serialRef) });

    public record CreateFreightOrderRequest(string ShipmentNumber, string CarrierCode, string RouteName, string Origin, string Destination, decimal FreightCost);

    [HttpPost("tms/freight-orders")]
    public async Task<IActionResult> CreateFreightOrder([FromBody] CreateFreightOrderRequest req, CancellationToken ct)
    {
        var fo = new FreightOrderEntity
        {
            TenantId = GetTenantId(),
            ShipmentNumber = req.ShipmentNumber,
            CarrierCode = req.CarrierCode,
            RouteName = req.RouteName,
            Origin = req.Origin,
            Destination = req.Destination,
            FreightCost = req.FreightCost
        };
        _db.FreightOrders.Add(fo);
        await _db.SaveChangesAsync(ct);
        return Ok(fo);
    }

    public record SaveDemandPlanRequest(string ScenarioName, string MaterialCode, string Period, decimal StatisticalBaselineQty, decimal ManualOverrideQty, decimal RequiredCapacityHours, bool PublishToMrp);

    [HttpPost("sop/demand-plans")]
    public async Task<IActionResult> SaveDemandPlan([FromBody] SaveDemandPlanRequest req, CancellationToken ct)
        => Ok(await _svc.SaveAndPublishDemandPlanAsync(GetTenantId(), req.ScenarioName, req.MaterialCode, req.Period, req.StatisticalBaselineQty, req.ManualOverrideQty, req.RequiredCapacityHours, req.PublishToMrp, ct));

    public record MesOutboxIngestRequest(string IdempotencyKey, string EventType, string ReferenceNumber, string PayloadJson);

    [HttpPost("mes/outbox-ingest")]
    public async Task<IActionResult> IngestMesOutbox([FromBody] MesOutboxIngestRequest req, CancellationToken ct)
    {
        var (rec, wasDuplicate) = await _svc.IngestMesOutboxAsync(GetTenantId(), req.IdempotencyKey, req.EventType, req.ReferenceNumber, req.PayloadJson, ct);
        return Ok(new { rec.Id, rec.IdempotencyKey, rec.EventType, rec.Status, wasDuplicate });
    }

    // ── Wave 2 depth: variant resolver ───────────────────────────────────
    public record ResolveVariantRequest(string ClassCode, string ProductCode, Dictionary<string, string> Selections);

    [HttpPost("variants/resolve")]
    public async Task<IActionResult> ResolveVariant([FromBody] ResolveVariantRequest req, CancellationToken ct)
        => Ok(await _svc.ResolveVariantAsync(GetTenantId(), req.ClassCode, req.ProductCode, req.Selections, ct));

    // ── Wave 2 depth: engineering change revisions ───────────────────────
    public record CreateEcRevisionRequest(string ChangeNumber, string Revision, string MaterialCode,
        string BomVersion, string RoutingVersion, DateTime EffectivityFrom, DateTime? EffectivityTo,
        string CreatedBy = "system");

    [HttpPost("engineering/revisions")]
    public async Task<IActionResult> CreateEngineeringRevision([FromBody] CreateEcRevisionRequest req, CancellationToken ct)
        => Ok(await _svc.CreateEngineeringChangeRevisionAsync(GetTenantId(), req.ChangeNumber, req.Revision,
            req.MaterialCode, req.BomVersion, req.RoutingVersion, req.EffectivityFrom, req.EffectivityTo, req.CreatedBy, ct));

    [HttpGet("engineering/revisions/effective")]
    public async Task<IActionResult> GetEffectiveRevision([FromQuery] string materialCode, [FromQuery] DateTime? asOfUtc = null, CancellationToken ct = default)
        => Ok(await _svc.GetEffectiveRevisionAsync(GetTenantId(), materialCode, asOfUtc ?? DateTime.UtcNow, ct));

    [HttpPost("engineering/revisions/{revisionId:guid}/supersede")]
    public async Task<IActionResult> SupersedeRevision(Guid revisionId, [FromQuery] string supersededBy, CancellationToken ct = default)
        => Ok(await _svc.SupersedeEngineeringRevisionAsync(GetTenantId(), revisionId, supersededBy, ct));

    // ── Wave 2 depth: handling units, cross-dock and kitting ─────────────
    public record CreateHandlingUnitRequest(string HuNumber, Guid? ParentHuId, string MaterialCode,
        decimal Quantity, string LocationCode, string HuType = "LPN");

    [HttpPost("warehouse/handling-units")]
    public async Task<IActionResult> CreateHandlingUnit([FromBody] CreateHandlingUnitRequest req, CancellationToken ct)
        => Ok(await _svc.CreateHandlingUnitAsync(GetTenantId(), req.HuNumber, req.ParentHuId, req.MaterialCode,
            req.Quantity, req.LocationCode, req.HuType, ct));

    public record CreateWarehouseTaskRequest(string TaskNumber, string TaskType, string SourceHuNumber,
        string TargetHuNumber, string MaterialCode, decimal Quantity);

    [HttpPost("warehouse/tasks")]
    public async Task<IActionResult> CreateWarehouseTask([FromBody] CreateWarehouseTaskRequest req, CancellationToken ct)
        => Ok(await _svc.CreateWarehouseTaskAsync(GetTenantId(), req.TaskNumber, req.TaskType, req.SourceHuNumber,
            req.TargetHuNumber, req.MaterialCode, req.Quantity, ct));

    [HttpPost("warehouse/tasks/{taskId:guid}/complete")]
    public async Task<IActionResult> CompleteWarehouseTask(Guid taskId, [FromQuery] string completedBy, CancellationToken ct = default)
        => Ok(await _svc.CompleteWarehouseTaskAsync(GetTenantId(), taskId, completedBy, ct));

    // ── Wave 2 depth: lot recall traversal ───────────────────────────────
    public record RecallTraversalRequest(string RecallNumber, string SourceBatchNumber);

    [HttpPost("quality/recalls/traverse")]
    public async Task<IActionResult> TraverseRecall([FromBody] RecallTraversalRequest req, CancellationToken ct)
        => Ok(await _svc.TraverseLotRecallAsync(GetTenantId(), req.RecallNumber, req.SourceBatchNumber, ct));

    // ── Wave 2 depth: TMS loads ──────────────────────────────────────────
    public record CreateTransportLoadRequest(string LoadNumber, string CarrierCode, string Mode,
        string Origin, string Destination, decimal WeightKg, decimal VolumeM3,
        bool IsDangerousGoods = false, string DangerousGoodsClass = "");

    [HttpPost("transport/loads")]
    public async Task<IActionResult> CreateTransportLoad([FromBody] CreateTransportLoadRequest req, CancellationToken ct)
        => Ok(await _svc.CreateTransportLoadAsync(GetTenantId(), req.LoadNumber, req.CarrierCode, req.Mode,
            req.Origin, req.Destination, req.WeightKg, req.VolumeM3, req.IsDangerousGoods, req.DangerousGoodsClass, ct));

    [HttpPost("transport/loads/{loadId:guid}/rate-tender")]
    public async Task<IActionResult> RateAndTenderLoad(Guid loadId, CancellationToken ct)
        => Ok(await _svc.RateAndTenderTransportLoadAsync(GetTenantId(), loadId, ct));

    [HttpPost("transport/loads/{loadId:guid}/quarantine")]
    public async Task<IActionResult> QuarantineLoad(Guid loadId, [FromQuery] string reason, CancellationToken ct = default)
        => Ok(await _svc.QuarantineTransportLoadAsync(GetTenantId(), loadId, reason, ct));
}
