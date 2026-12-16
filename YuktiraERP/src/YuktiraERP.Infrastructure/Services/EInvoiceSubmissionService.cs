using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Tax;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public sealed class EInvoiceSubmissionService : IEInvoiceSubmissionService
{
    private readonly YuktiraDbContext _db;
    private readonly IZatcaCryptoStamp _stamp;
    private readonly IZatcaClearanceClient _clearance;

    public EInvoiceSubmissionService(
        YuktiraDbContext db,
        IZatcaCryptoStamp stamp,
        IZatcaClearanceClient clearance)
    {
        _db = db;
        _stamp = stamp;
        _clearance = clearance;
    }

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static EInvoiceSubmissionDto ToDto(EInvoiceSubmissionEntity e) =>
        new(
            e.Id,
            e.InvoiceNumber,
            e.InvoiceUuid,
            e.Standard,
            e.Status,
            e.Currency,
            e.NetAmount,
            e.TaxAmount,
            e.TotalAmount,
            e.QrBase64,
            e.InvoiceHash,
            e.SubmittedAtUtc,
            e.UblHash,
            e.CryptoStamp,
            e.ClearanceStatus,
            e.AuthorityRef);

    private static bool SamePayload(
        EInvoiceSubmissionEntity e,
        EInvoiceSubmissionRequest r,
        string sellerName,
        string currency,
        decimal tax,
        decimal total)
        => string.Equals(e.SellerName, sellerName, StringComparison.Ordinal)
           && string.Equals(e.SellerTaxId, r.SellerTaxId.Trim(), StringComparison.Ordinal)
           && string.Equals(e.Currency, currency, StringComparison.Ordinal)
           && e.NetAmount == Round(r.NetAmount)
           && e.TaxAmount == tax
           && e.TotalAmount == total;

    private static IReadOnlyList<ZatcaUblLine> BuildLines(EInvoiceSubmissionRequest request, decimal net)
    {
        if (request.Lines is { Count: > 0 })
        {
            return request.Lines
                .Select(l => new ZatcaUblLine(
                    string.IsNullOrWhiteSpace(l.Description) ? "Line" : l.Description,
                    l.Quantity,
                    l.UnitPrice))
                .ToList();
        }

        return new[] { new ZatcaUblLine($"Invoice {request.InvoiceNumber.Trim()}", 1m, net) };
    }

    private string BuildUbl(EInvoiceSubmissionEntity entity, IReadOnlyList<ZatcaUblLine> lines)
        => ZatcaUbl.BuildInvoiceXml(new ZatcaUblInvoice(
            entity.InvoiceNumber,
            entity.InvoiceUuid,
            entity.SubmittedAtUtc ?? entity.CreatedAt,
            entity.SellerName,
            entity.SellerTaxId,
            entity.BuyerName,
            entity.BuyerTaxId,
            entity.Currency,
            lines,
            entity.TaxRate));

    private async Task ApplyClearanceAsync(EInvoiceSubmissionEntity entity, CancellationToken ct)
    {
        var result = await _clearance.ClearAsync(
            new ZatcaClearanceRequest(
                entity.InvoiceNumber,
                entity.InvoiceUuid,
                entity.SellerTaxId,
                entity.UblXml,
                entity.UblHash,
                entity.CryptoStamp),
            ct);

        entity.ClearanceStatus = result.Status;
        entity.AuthorityRef = result.AuthorityRef;
        entity.ResponseJson = string.IsNullOrWhiteSpace(result.ResponseJson) ? "{}" : result.ResponseJson;
        entity.SubmittedAtUtc ??= DateTime.UtcNow;
        entity.Status = result.Cleared
            ? "ACCEPTED"
            : string.Equals(result.Status, "ERROR", StringComparison.OrdinalIgnoreCase)
                ? "SUBMITTED"
                : "REJECTED";
        entity.UpdatedAt = DateTime.UtcNow;
    }

    public async Task<EInvoiceSubmissionResult> SubmitAsync(
        Guid tenantId,
        EInvoiceSubmissionRequest request,
        CancellationToken ct = default)
    {
        var country = (request.CountryCode ?? "SA").Trim().ToUpperInvariant();
        if (!string.Equals(country, "SA", StringComparison.Ordinal))
        {
            return new EInvoiceSubmissionResult(
                false,
                null,
                false,
                "Only KSA (SA) submissions are persisted; use /api/fi/tax/einvoice for other regimes.");
        }

        if (string.IsNullOrWhiteSpace(request.InvoiceNumber))
            return new EInvoiceSubmissionResult(false, null, false, "InvoiceNumber is required.");
        if (string.IsNullOrWhiteSpace(request.SellerTaxId))
            return new EInvoiceSubmissionResult(false, null, false, "SellerTaxId (VAT number) is required.");
        if (request.NetAmount <= 0)
            return new EInvoiceSubmissionResult(false, null, false, "NetAmount must be positive.");

        var invoiceNumber = request.InvoiceNumber.Trim();
        var sellerName = string.IsNullOrWhiteSpace(request.SellerName) ? "YuktiraERP" : request.SellerName.Trim();
        var currency = (request.Currency ?? "SAR").Trim().ToUpperInvariant();
        var taxRate = request.TaxRate > 0 ? request.TaxRate : 15m;
        var net = Round(request.NetAmount);
        var tax = Round(net * taxRate / 100m);
        var total = Round(net + tax);

        var existing = await _db.EInvoiceSubmissions
            .FirstOrDefaultAsync(e => e.TenantId == tenantId && e.InvoiceNumber == invoiceNumber, ct);
        if (existing != null)
        {
            if (!SamePayload(existing, request, sellerName, currency, tax, total))
            {
                return new EInvoiceSubmissionResult(
                    false,
                    ToDto(existing),
                    false,
                    "An e-invoice with this number already exists with different amounts or seller data.");
            }

            var retryable = string.Equals(existing.Status, "DRAFT", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(existing.ClearanceStatus, "ERROR", StringComparison.OrdinalIgnoreCase);
            if (request.Submit && retryable)
            {
                await ApplyClearanceAsync(existing, ct);
                await _db.SaveChangesAsync(ct);
                return new EInvoiceSubmissionResult(true, ToDto(existing), false, null);
            }

            return new EInvoiceSubmissionResult(true, ToDto(existing), true, null);
        }

        var issuedAt = DateTime.UtcNow;
        var entity = new EInvoiceSubmissionEntity
        {
            TenantId = tenantId,
            InvoiceNumber = invoiceNumber,
            InvoiceUuid = Guid.NewGuid().ToString(),
            CountryCode = country,
            Standard = ZatcaUbl.Standard,
            SellerName = sellerName,
            SellerTaxId = request.SellerTaxId.Trim(),
            BuyerName = request.BuyerName?.Trim() ?? "",
            BuyerTaxId = request.BuyerTaxId?.Trim() ?? "",
            Currency = currency,
            NetAmount = net,
            TaxRate = taxRate,
            TaxAmount = tax,
            TotalAmount = total,
            QrBase64 = ZatcaEInvoice.EncodeQrBase64(sellerName, request.SellerTaxId.Trim(), issuedAt, total, tax),
            InvoiceHash = ZatcaEInvoice.ComputeSubmissionHash(
                request.SellerTaxId.Trim(), invoiceNumber, issuedAt, net, tax, total),
            Status = "DRAFT",
            ClearanceStatus = "NOT_SUBMITTED",
            SubmittedAtUtc = request.Submit ? issuedAt : null,
            ResponseJson = "{}"
        };

        entity.UblXml = BuildUbl(entity, BuildLines(request, net));
        entity.UblHash = ZatcaUbl.ComputeUblHash(entity.UblXml);
        entity.CryptoStamp = _stamp.Stamp(entity.UblHash);

        if (request.Submit)
            await ApplyClearanceAsync(entity, ct);

        _db.EInvoiceSubmissions.Add(entity);
        await _db.SaveChangesAsync(ct);
        return new EInvoiceSubmissionResult(true, ToDto(entity), false, null);
    }

    public async Task<EInvoiceSubmissionDto?> GetAsync(
        Guid tenantId,
        string invoiceNumber,
        CancellationToken ct = default)
    {
        var entity = await _db.EInvoiceSubmissions.AsNoTracking()
            .FirstOrDefaultAsync(
                e => e.TenantId == tenantId && e.InvoiceNumber == invoiceNumber.Trim(),
                ct);
        return entity == null ? null : ToDto(entity);
    }

    public async Task<EInvoiceSubmissionResult> TransitionAsync(
        Guid tenantId,
        string invoiceNumber,
        string status,
        string? responseJson = null,
        CancellationToken ct = default)
    {
        var normalized = status.Trim().ToUpperInvariant();
        if (normalized is not ("SUBMITTED" or "ACCEPTED" or "REJECTED"))
            return new EInvoiceSubmissionResult(false, null, false, "Status must be SUBMITTED, ACCEPTED, or REJECTED.");

        var entity = await _db.EInvoiceSubmissions
            .FirstOrDefaultAsync(
                e => e.TenantId == tenantId && e.InvoiceNumber == invoiceNumber.Trim(),
                ct);
        if (entity == null)
            return new EInvoiceSubmissionResult(false, null, false, "E-invoice submission not found.");

        entity.Status = normalized;
        entity.ClearanceStatus = normalized switch
        {
            "ACCEPTED" => "CLEARED",
            "REJECTED" => "REJECTED",
            _ => entity.ClearanceStatus
        };
        if (!string.IsNullOrWhiteSpace(responseJson))
            entity.ResponseJson = responseJson;
        if (normalized == "SUBMITTED")
            entity.SubmittedAtUtc ??= DateTime.UtcNow;
        entity.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        return new EInvoiceSubmissionResult(true, ToDto(entity), false, null);
    }
}
