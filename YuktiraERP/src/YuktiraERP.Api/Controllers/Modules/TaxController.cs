using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Api.Controllers.Modules;

[ApiController]
[Route("api/fi/[controller]")]
[Authorize]
public class TaxController : ControllerBase
{
    private readonly ITaxService _tax;
    private readonly ITenantContext _tenant;
    private readonly IEInvoiceSubmissionService _eInvoice;

    public TaxController(ITaxService tax, ITenantContext tenant, IEInvoiceSubmissionService eInvoice)
    {
        _tax = tax;
        _tenant = tenant;
        _eInvoice = eInvoice;
    }

    [HttpGet("codes")]
    public async Task<IActionResult> GetTaxCodes()
    {
        var result = await _tax.GetTaxCodesAsync(_tenant.TenantId);
        return Ok(new { data = result, tenantId = _tenant.TenantId });
    }

    [HttpPost("codes")]
    [Authorize(Policy = "PowerUserOrAbove")]
    public async Task<IActionResult> CreateTaxCode([FromBody] TaxCodeDto request)
    {
        try
        {
            var result = await _tax.CreateTaxCodeAsync(_tenant.TenantId, request);
            return Ok(new { success = true, data = result, tenantId = _tenant.TenantId });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPut("codes/{id:guid}")]
    [Authorize(Policy = "PowerUserOrAbove")]
    public async Task<IActionResult> UpdateTaxCode(Guid id, [FromBody] TaxCodeDto request)
    {
        try
        {
            var result = await _tax.UpdateTaxCodeAsync(_tenant.TenantId, id, request);
            if (result == null) return NotFound();
            return Ok(new { success = true, data = result, tenantId = _tenant.TenantId });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpDelete("codes/{id:guid}")]
    [Authorize(Policy = "PowerUserOrAbove")]
    public async Task<IActionResult> DeleteTaxCode(Guid id)
    {
        await _tax.DeleteTaxCodeAsync(_tenant.TenantId, id);
        return Ok(new { success = true, tenantId = _tenant.TenantId });
    }

    [HttpPost("calculate")]
    public async Task<IActionResult> Calculate([FromBody] TaxCalculationRequest request)
    {
        try
        {
            var result = await _tax.CalculateAsync(_tenant.TenantId, request);
            return Ok(new { success = true, data = result, tenantId = _tenant.TenantId });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpPost("post-invoice")]
    [Authorize(Policy = "PowerUserOrAbove")]
    public async Task<IActionResult> PostInvoice([FromBody] TaxCalculationRequest request)
    {
        try
        {
            var result = await _tax.PostInvoiceAsync(_tenant.TenantId, request);
            return Ok(new { success = true, data = result, tenantId = _tenant.TenantId });
        }
        catch (InvalidOperationException ex) { return BadRequest(new { error = ex.Message }); }
    }

    [HttpGet("transactions")]
    public async Task<IActionResult> GetTransactions([FromQuery] int limit = 100)
    {
        var result = await _tax.GetTaxTransactionsAsync(_tenant.TenantId, limit);
        return Ok(new { data = result, tenantId = _tenant.TenantId });
    }

    // ── Regional Tax Localization (GST / ZATCA / EU VAT / US) ──
    [HttpGet("localization")]
    public IActionResult GetTaxLocalization([FromQuery] string country = "IN")
    {
        var code = (country ?? "IN").Trim().ToUpperInvariant();
        var profile = code switch
        {
            "SA" => new { country = "SA", regime = "ZATCA_PHASE2", standardRate = 15.0m, eInvoiceStandard = "UBL 2.1 + TLV QR", components = new[] { "VAT 15%" } },
            "EU" or "DE" or "FR" => new { country = code, regime = "EU_PEPPOL", standardRate = 19.0m, eInvoiceStandard = "PEPPOL BIS Billing 3.0", components = new[] { "Standard VAT", "Reverse Charge" } },
            "US" => new { country = "US", regime = "US_SALES_TAX", standardRate = 8.25m, eInvoiceStandard = "EDI 810 / JSON", components = new[] { "State Tax", "County/City Tax" } },
            _ => new { country = "IN", regime = "INDIA_GST", standardRate = 18.0m, eInvoiceStandard = "NIC IRP (IRN + Signed QR)", components = new[] { "CGST 9%", "SGST 9%", "IGST 18%" } }
        };
        return Ok(new { data = profile, tenantId = _tenant.TenantId });
    }

    // ── Regional E-Invoicing Generator (IRN / ZATCA TLV / PEPPOL UBL) ──
    [HttpPost("einvoice")]
    [Authorize(Policy = "PowerUserOrAbove")]
    public async Task<IActionResult> GenerateEInvoice([FromBody] EInvoiceRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.InvoiceNumber) || request.NetAmount <= 0)
            return BadRequest(new { error = "InvoiceNumber and positive NetAmount are required" });

        var country = (request.CountryCode ?? "IN").Trim().ToUpperInvariant();
        var taxRate = request.TaxRate > 0 ? request.TaxRate : country switch { "SA" => 15m, "EU" or "DE" or "FR" => 19m, "US" => 8.25m, _ => 18m };
        var taxAmount = Math.Round(request.NetAmount * taxRate / 100m, 2);
        var totalAmount = request.NetAmount + taxAmount;
        var issueTime = DateTime.UtcNow;

        if (country == "SA")
        {
            var result = await _eInvoice.SubmitAsync(
                _tenant.TenantId,
                new EInvoiceSubmissionRequest(
                    request.InvoiceNumber,
                    "SA",
                    request.SellerName,
                    request.SellerTaxId,
                    request.BuyerName,
                    request.BuyerTaxId,
                    request.Currency,
                    request.NetAmount,
                    request.TaxRate,
                    true,
                    request.Lines?
                        .Select(l => new EInvoiceLineRequest(l.Description, l.Quantity, l.UnitPrice))
                        .ToList()),
                ct);

            if (!result.Success || result.Submission is null)
                return BadRequest(new { error = result.Error });

            var submission = result.Submission;
            return Ok(new
            {
                success = true,
                standard = submission.Standard,
                uuid = submission.InvoiceUuid,
                invoiceNumber = submission.InvoiceNumber,
                netAmount = submission.NetAmount,
                taxAmount = submission.TaxAmount,
                totalAmount = submission.TotalAmount,
                qrBase64 = submission.QrBase64,
                invoiceHash = submission.InvoiceHash,
                ublHash = submission.UblHash,
                cryptoStamp = submission.CryptoStamp,
                clearanceStatus = submission.ClearanceStatus,
                authorityRef = submission.AuthorityRef,
                status = submission.Status,
                submissionId = submission.Id,
                replayed = result.Replayed,
                tenantId = _tenant.TenantId
            });
        }

        if (country is "EU" or "DE" or "FR")
        {
            var ublXml = $"<Invoice xmlns=\"urn:oasis:names:specification:ubl:schema:xsd:Invoice-2\"><ID>{System.Security.SecurityElement.Escape(request.InvoiceNumber)}</ID><IssueDate>{issueTime:yyyy-MM-dd}</IssueDate><DocumentCurrencyCode>{System.Security.SecurityElement.Escape(request.Currency ?? "EUR")}</DocumentCurrencyCode><TaxTotal><TaxAmount currencyID=\"{System.Security.SecurityElement.Escape(request.Currency ?? "EUR")}\">{taxAmount:F2}</TaxAmount></TaxTotal><LegalMonetaryTotal><PayableAmount currencyID=\"{System.Security.SecurityElement.Escape(request.Currency ?? "EUR")}\">{totalAmount:F2}</PayableAmount></LegalMonetaryTotal></Invoice>";
            return Ok(new
            {
                success = true,
                standard = "PEPPOL-UBL-2.1",
                invoiceNumber = request.InvoiceNumber,
                netAmount = request.NetAmount,
                taxAmount,
                totalAmount,
                ublXml,
                tenantId = _tenant.TenantId
            });
        }

        // Default: India GST IRN
        var irnInput = $"{request.SellerTaxId}|{request.InvoiceNumber}|{issueTime:yyyyMMdd}|{totalAmount:F2}";
        var irn = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(irnInput))).ToLowerInvariant();
        return Ok(new
        {
            success = true,
            standard = "INDIA-GST-IRN",
            irn,
            ackNo = $"ACK-{issueTime:yyyyMMddHHmmss}",
            ackDate = issueTime,
            invoiceNumber = request.InvoiceNumber,
            netAmount = request.NetAmount,
            cgst = Math.Round(taxAmount / 2m, 2),
            sgst = Math.Round(taxAmount / 2m, 2),
            totalAmount,
            tenantId = _tenant.TenantId
        });
    }

    [HttpGet("einvoice/{invoiceNumber}")]
    public async Task<IActionResult> GetEInvoice(string invoiceNumber, CancellationToken ct)
    {
        var submission = await _eInvoice.GetAsync(_tenant.TenantId, invoiceNumber, ct);
        return submission == null
            ? NotFound(new { error = "E-invoice submission not found" })
            : Ok(new { data = submission, tenantId = _tenant.TenantId });
    }

    [HttpPost("einvoice/{invoiceNumber}/status")]
    [Authorize(Policy = "PowerUserOrAbove")]
    public async Task<IActionResult> SetEInvoiceStatus(
        string invoiceNumber,
        [FromBody] EInvoiceStatusRequest request,
        CancellationToken ct)
    {
        var result = await _eInvoice.TransitionAsync(
            _tenant.TenantId,
            invoiceNumber,
            request.Status,
            request.ResponseJson,
            ct);
        return result.Success
            ? Ok(new { success = true, data = result.Submission, tenantId = _tenant.TenantId })
            : BadRequest(new { error = result.Error });
    }
}

public class EInvoiceStatusRequest
{
    public string Status { get; set; } = string.Empty;
    public string? ResponseJson { get; set; }
}

public class EInvoiceRequest
{
    public string CountryCode { get; set; } = "IN";
    public string InvoiceNumber { get; set; } = string.Empty;
    public string SellerName { get; set; } = "YuktiraERP";
    public string SellerTaxId { get; set; } = string.Empty;
    public string? Currency { get; set; }
    public string? BuyerName { get; set; }
    public string? BuyerTaxId { get; set; }
    public decimal NetAmount { get; set; }
    public decimal TaxRate { get; set; }
    public List<EInvoiceLineModel>? Lines { get; set; }
}

public class EInvoiceLineModel
{
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; } = 1m;
    public decimal UnitPrice { get; set; }
}