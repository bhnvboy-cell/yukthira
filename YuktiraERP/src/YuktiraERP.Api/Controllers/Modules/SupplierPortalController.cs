using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Api.Controllers.Modules;

/// <summary>
/// Limited-scope Supplier Portal API: view POs, confirm delivery / ASN, submit invoices, and track payment status.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/supplier-portal")]
public class SupplierPortalController : ControllerBase
{
    private readonly YuktiraDbContext _db;

    public SupplierPortalController(YuktiraDbContext db)
    {
        _db = db;
    }

    private Guid GetTenantId()
    {
        var claim = User.FindFirst("tenant_id")?.Value ?? User.FindFirst("TenantId")?.Value;
        return Guid.TryParse(claim, out var g) ? g : Guid.Parse("00000000-0000-0000-0000-000000000001");
    }

    [HttpGet("purchase-orders")]
    public async Task<IActionResult> GetVendorPurchaseOrders([FromQuery] string vendorCode, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var tenantId = GetTenantId();
        var data = await _db.PurchaseOrders.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.VendorCode == vendorCode)
            .OrderByDescending(p => p.Date)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(p => new { p.Id, p.PoNumber, p.Date, p.ItemName, p.Quantity, p.Amount, p.Status })
            .ToListAsync(ct);
        return Ok(new { page, pageSize, data });
    }

    public record ConfirmAsnRequest(string PoNumber, string TrackingNumber, DateTime EstimatedArrival);

    [HttpPost("asn")]
    public async Task<IActionResult> ConfirmPoAndSubmitAsn([FromBody] ConfirmAsnRequest req, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        var po = await _db.PurchaseOrders.FirstOrDefaultAsync(p => p.TenantId == tenantId && p.PoNumber == req.PoNumber, ct);
        if (po == null) return NotFound(new { error = "Purchase order not found." });

        po.Status = "ASN_Confirmed";
        await _db.SaveChangesAsync(ct);
        return Ok(new { po.PoNumber, po.Status, req.TrackingNumber, req.EstimatedArrival });
    }

    public record SubmitVendorInvoiceRequest(string VendorName, string InvoiceNumber, decimal Amount);

    [HttpPost("invoices")]
    public async Task<IActionResult> SubmitInvoice([FromBody] SubmitVendorInvoiceRequest req, CancellationToken ct)
    {
        var ap = new APEntryEntity
        {
            TenantId = GetTenantId(),
            DocumentNumber = req.InvoiceNumber,
            Date = DateTime.UtcNow,
            VendorName = req.VendorName,
            Amount = req.Amount,
            PaidAmount = 0m,
            Status = "Open"
        };
        _db.APEntries.Add(ap);
        await _db.SaveChangesAsync(ct);
        return Ok(new { ap.Id, ap.DocumentNumber, ap.Status });
    }

    [HttpGet("payments")]
    public async Task<IActionResult> GetPaymentStatus([FromQuery] string vendorName, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var tenantId = GetTenantId();
        var data = await _db.APEntries.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.VendorName == vendorName)
            .OrderByDescending(a => a.Date)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new { a.DocumentNumber, a.Date, a.Amount, a.PaidAmount, a.Status })
            .ToListAsync(ct);
        return Ok(new { page, pageSize, data });
    }
}
