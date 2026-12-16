using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Api.Controllers.Modules;

[ApiController]
[Authorize(Policy = "PowerUserOrAbove")]
[Route("api/v1/commercial")]
public class CommercialDepthController : ControllerBase
{
    private readonly YuktiraDbContext _db;
    private readonly IPhase5CommercialService _svc;

    public CommercialDepthController(YuktiraDbContext db, IPhase5CommercialService svc)
    {
        _db = db;
        _svc = svc;
    }

    private Guid GetTenantId()
    {
        var claim = User.FindFirst("tenant_id")?.Value ?? User.FindFirst("TenantId")?.Value;
        return Guid.TryParse(claim, out var g) ? g : Guid.Parse("00000000-0000-0000-0000-000000000001");
    }

    // 1. Pricing Simulation & Rebates
    public record SimulatePriceRequest(string CustomerCode, string MaterialCode, decimal Quantity, decimal UnitPrice, decimal FreightPercent = 0m, decimal TaxPercent = 18m);

    [HttpPost("pricing/simulate")]
    public async Task<IActionResult> SimulatePricing([FromBody] SimulatePriceRequest req, CancellationToken ct)
    {
        var res = await _svc.SimulatePricingAsync(GetTenantId(), req.CustomerCode, req.MaterialCode, req.Quantity, req.UnitPrice, req.FreightPercent, req.TaxPercent, ct);
        return Ok(res);
    }

    public record CreateRebateRequest(string AgreementNumber, string CustomerCode, string MaterialGroup, decimal RebatePercent, DateTime ValidFrom, DateTime ValidTo);

    [HttpPost("rebates")]
    public async Task<IActionResult> CreateRebate([FromBody] CreateRebateRequest req, CancellationToken ct)
    {
        var ag = new RebateAgreementEntity
        {
            TenantId = GetTenantId(),
            AgreementNumber = req.AgreementNumber,
            CustomerCode = req.CustomerCode,
            MaterialGroup = req.MaterialGroup,
            RebatePercent = req.RebatePercent,
            ValidFrom = req.ValidFrom,
            ValidTo = req.ValidTo
        };
        _db.RebateAgreements.Add(ag);
        await _db.SaveChangesAsync(ct);
        return Ok(ag);
    }

    [HttpPost("rebates/{id:guid}/accrue")]
    public async Task<IActionResult> AccrueRebate(Guid id, [FromQuery] decimal salesAmount, [FromQuery] bool settle = false, CancellationToken ct = default)
        => Ok(await _svc.AccrueRebateAsync(GetTenantId(), id, salesAmount, settle, ct));

    // 2. ATP & Product Allocation
    [HttpPost("atp/check")]
    public async Task<IActionResult> CheckAtp([FromQuery] string materialCode, [FromQuery] string customerGroup = "*", [FromQuery] string period = "2026-12", [FromQuery] decimal qty = 1, [FromQuery] bool consume = false, CancellationToken ct = default)
        => Ok(await _svc.CheckAtpAndConsumeAllocationAsync(GetTenantId(), materialCode, customerGroup, period, qty, consume, ct));

    // 3. Sales Extras (Drop-Ship, 3rd-Party, Consignment, Scheduling Agreements, CPQ)
    public record CreateSalesScheduleRequest(string DocumentNumber, string OrderCategory, string CustomerCode, string MaterialCode, decimal TargetQuantity, decimal UnitPrice, string CpqConfigJson = "{}");

    [HttpPost("sales-schedules")]
    public async Task<IActionResult> CreateSalesSchedule([FromBody] CreateSalesScheduleRequest req, CancellationToken ct)
    {
        var item = new SalesContractScheduleEntity
        {
            TenantId = GetTenantId(),
            DocumentNumber = req.DocumentNumber,
            OrderCategory = req.OrderCategory.ToUpperInvariant(),
            CustomerCode = req.CustomerCode,
            MaterialCode = req.MaterialCode,
            TargetQuantity = req.TargetQuantity,
            UnitPrice = req.UnitPrice,
            CpqConfigJson = req.CpqConfigJson
        };
        _db.SalesContractSchedules.Add(item);
        await _db.SaveChangesAsync(ct);
        return Ok(item);
    }

    // 4. Procurement RFx, Bids, Contracts & Spend Analytics
    public record CreateRfxRequest(string RfxNumber, string Title, string MaterialCode, decimal Quantity, DateTime SubmissionDeadline);

    [HttpPost("procurement/rfx")]
    public async Task<IActionResult> CreateRfx([FromBody] CreateRfxRequest req, CancellationToken ct)
    {
        var rfx = new ProcurementRfxEntity
        {
            TenantId = GetTenantId(),
            RfxNumber = req.RfxNumber,
            Title = req.Title,
            MaterialCode = req.MaterialCode,
            Quantity = req.Quantity,
            SubmissionDeadline = req.SubmissionDeadline
        };
        _db.ProcurementRfx.Add(rfx);
        await _db.SaveChangesAsync(ct);
        return Ok(rfx);
    }

    public record SubmitBidRequest(string VendorCode, decimal UnitPrice, int LeadTimeDays, decimal QualityRating = 80m);

    [HttpPost("procurement/rfx/{rfxId:guid}/bids")]
    public async Task<IActionResult> SubmitBid(Guid rfxId, [FromBody] SubmitBidRequest req, CancellationToken ct)
    {
        var bid = new ProcurementBidEntity
        {
            TenantId = GetTenantId(),
            RfxId = rfxId,
            VendorCode = req.VendorCode,
            UnitPrice = req.UnitPrice,
            LeadTimeDays = req.LeadTimeDays,
            QualityRating = req.QualityRating
        };
        _db.ProcurementBids.Add(bid);
        await _db.SaveChangesAsync(ct);
        return Ok(bid);
    }

    [HttpPost("procurement/rfx/{rfxId:guid}/award")]
    public async Task<IActionResult> AwardRfx(Guid rfxId, CancellationToken ct)
        => Ok(await _svc.ScoreAndAwardRfxAsync(GetTenantId(), rfxId, ct));

    [HttpGet("procurement/spend-analytics")]
    public async Task<IActionResult> SpendAnalytics(CancellationToken ct)
    {
        var tenantId = GetTenantId();
        var topVendors = await _db.PurchaseOrders.AsNoTracking()
            .Where(p => p.TenantId == tenantId)
            .GroupBy(p => p.VendorCode)
            .Select(g => new { vendorCode = g.Key, orderCount = g.Count(), totalSpend = g.Sum(x => x.Amount) })
            .OrderByDescending(x => x.totalSpend)
            .Take(20)
            .ToListAsync(ct);
        return Ok(new { tenantId, topVendors });
    }

    // 5. Supplier Evaluation & Duplicate Vendor Detection
    public record EvaluateVendorRequest(string VendorCode, decimal QualityScore, decimal DeliveryScore, decimal PriceScore, decimal AutoBlockBelow = 50m);

    [HttpPost("vendors/evaluate")]
    public async Task<IActionResult> EvaluateVendor([FromBody] EvaluateVendorRequest req, CancellationToken ct)
        => Ok(await _svc.EvaluateSupplierAsync(GetTenantId(), req.VendorCode, req.QualityScore, req.DeliveryScore, req.PriceScore, req.AutoBlockBelow, ct));

    [HttpGet("vendors/duplicates")]
    public async Task<IActionResult> CheckDuplicateVendors([FromQuery] string name = "", [FromQuery] string taxId = "", CancellationToken ct = default)
        => Ok(await _svc.FindPotentialDuplicateVendorsAsync(GetTenantId(), name, taxId, ct));

    // ── Wave 2 depth: atomic ATP reservations ────────────────────────────
    public record ReserveAtpRequest(string MaterialCode, string CustomerGroup, string Period, decimal Quantity,
        DateTime ExpiresAtUtc, string ReservationNumber = "");

    [HttpPost("atp/reserve")]
    public async Task<IActionResult> ReserveAtp([FromBody] ReserveAtpRequest req, CancellationToken ct)
        => Ok(await _svc.ReserveAtpAsync(GetTenantId(), req.MaterialCode, req.CustomerGroup, req.Period,
            req.Quantity, req.ExpiresAtUtc, req.ReservationNumber, ct));

    [HttpPost("atp/{reservationId:guid}/confirm")]
    public async Task<IActionResult> ConfirmAtp(Guid reservationId, CancellationToken ct)
        => Ok(await _svc.ConfirmAtpAsync(GetTenantId(), reservationId, ct));

    [HttpPost("atp/{reservationId:guid}/release")]
    public async Task<IActionResult> ReleaseAtp(Guid reservationId, [FromQuery] bool asBackorder = false, CancellationToken ct = default)
        => Ok(await _svc.ReleaseAtpAsync(GetTenantId(), reservationId, asBackorder, ct));

    [HttpPost("atp/expire")]
    public async Task<IActionResult> ExpireAtpReservations([FromQuery] DateTime asOfUtc, CancellationToken ct = default)
        => Ok(new { expired = await _svc.ExpireAtpReservationsAsync(GetTenantId(), asOfUtc, ct) });

    // ── Wave 2 depth: CPQ rules ──────────────────────────────────────────
    public record CpQValidateRequest(string ProductCode, Dictionary<string, string> Selections);

    [HttpPost("cpq/validate")]
    public async Task<IActionResult> ValidateCpQ([FromBody] CpQValidateRequest req, CancellationToken ct)
    {
        var (isValid, violations) = await _svc.ValidateCpQConfigurationAsync(GetTenantId(), req.ProductCode,
            req.Selections, ct);
        return Ok(new { isValid, violations });
    }

    public record CpQPriceRequest(string ProductCode, Dictionary<string, string> Selections, decimal BasePrice);

    [HttpPost("cpq/price")]
    public async Task<IActionResult> PriceCpQ([FromBody] CpQPriceRequest req, CancellationToken ct)
        => Ok(new { price = await _svc.PriceCpQConfigurationAsync(GetTenantId(), req.ProductCode, req.Selections, req.BasePrice, ct) });

    public record CpQSnapshotRequest(string QuoteNumber, string ProductCode, Dictionary<string, string> Selections,
        decimal BasePrice, string CreatedBy = "system");

    [HttpPost("cpq/quotes/snapshot")]
    public async Task<IActionResult> SnapshotCpQQuote([FromBody] CpQSnapshotRequest req, CancellationToken ct)
        => Ok(await _svc.CreateCpQQuoteSnapshotAsync(GetTenantId(), req.QuoteNumber, req.ProductCode,
            req.Selections, req.BasePrice, req.CreatedBy, ct));

    // ── Wave 2 depth: drop-ship / consignment ownership ──────────────────
    public record DropShipRequest(string DocumentNumber, string MaterialCode, decimal Quantity,
        string CustomerCode, string LocationCode);

    [HttpPost("ownership/drop-ship")]
    public async Task<IActionResult> RecordDropShip([FromBody] DropShipRequest req, CancellationToken ct)
        => Ok(await _svc.RecordDropShipAsync(GetTenantId(), req.DocumentNumber, req.MaterialCode, req.Quantity,
            req.CustomerCode, req.LocationCode, ct));

    public record ConsignmentRequest(string DocumentNumber, string MaterialCode, decimal Quantity,
        string OwnerType, string OwnerCode, string LocationCode);

    [HttpPost("ownership/consignment")]
    public async Task<IActionResult> RecordConsignment([FromBody] ConsignmentRequest req, CancellationToken ct)
        => Ok(await _svc.RecordConsignmentAsync(GetTenantId(), req.DocumentNumber, req.MaterialCode, req.Quantity,
            req.OwnerType, req.OwnerCode, req.LocationCode, ct));

    public record TransferOwnershipRequest(string NewOwnerType, string NewOwnerCode, decimal Quantity);

    [HttpPost("ownership/{ownershipId:guid}/transfer")]
    public async Task<IActionResult> TransferOwnership(Guid ownershipId, [FromBody] TransferOwnershipRequest req, CancellationToken ct)
        => Ok(await _svc.TransferInventoryOwnershipAsync(GetTenantId(), ownershipId, req.NewOwnerType,
            req.NewOwnerCode, req.Quantity, ct));

    // ── Wave 2 depth: contract release ceilings ──────────────────────────
    public record ContractReleaseRequest(string ReleaseNumber, decimal AmountOrQty, string ReleasedBy);

    [HttpPost("procurement/contracts/{contractId:guid}/release")]
    public async Task<IActionResult> ReleaseFromContract(Guid contractId, [FromBody] ContractReleaseRequest req, CancellationToken ct)
        => Ok(await _svc.ReleaseFromContractAsync(GetTenantId(), contractId, req.ReleaseNumber, req.AmountOrQty, req.ReleasedBy, ct));

    // ── Wave 2 depth: RFx award with segregation of duties ───────────────
    [HttpPost("procurement/rfx/{rfxId:guid}/award-sod")]
    public async Task<IActionResult> AwardRfxWithSod(Guid rfxId, [FromQuery] string approvedBy,
        [FromQuery] DateTime? asOfUtc = null, CancellationToken ct = default)
        => Ok(await _svc.AwardRfxWithSodAsync(GetTenantId(), rfxId, approvedBy, asOfUtc, ct));

    // ── Wave 2 depth: subcontract component genealogy ────────────────────
    public record SubcontractConsumptionRequest(string ParentMaterialCode, string ComponentMaterialCode,
        string BatchNumber, string SupplierCode, string WorkOrderNumber, decimal QuantityConsumed,
        string GenealogyJson = "[]");

    [HttpPost("subcontract/consumption")]
    public async Task<IActionResult> RecordSubcontractConsumption([FromBody] SubcontractConsumptionRequest req, CancellationToken ct)
        => Ok(await _svc.RecordSubcontractConsumptionAsync(GetTenantId(), req.ParentMaterialCode,
            req.ComponentMaterialCode, req.BatchNumber, req.SupplierCode, req.WorkOrderNumber,
            req.QuantityConsumed, req.GenealogyJson, ct));

    [HttpGet("subcontract/{parentMaterialCode}/genealogy")]
    public async Task<IActionResult> GetSubcontractGenealogy(string parentMaterialCode, CancellationToken ct)
        => Ok(await _svc.GetSubcontractGenealogyAsync(GetTenantId(), parentMaterialCode, ct));
}
