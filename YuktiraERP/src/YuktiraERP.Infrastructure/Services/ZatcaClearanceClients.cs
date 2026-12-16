using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Infrastructure.Services;

/// <summary>
/// Deterministic HMAC-SHA256 stamp over the UBL hash. It protects the submission envelope
/// in transit and binds the authority reference to the exact document; the ZATCA CSID
/// XAdES signature is applied by the configured clearance client.
/// </summary>
public sealed class HmacZatcaCryptoStamp : IZatcaCryptoStamp
{
    private readonly byte[] _key;

    public HmacZatcaCryptoStamp(string key, string? keyId = null)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("A stamp key is required.", nameof(key));
        _key = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        KeyId = string.IsNullOrWhiteSpace(keyId) ? "default" : keyId.Trim();
    }

    public string KeyId { get; }

    public string Stamp(string ublHash)
        => Convert.ToBase64String(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(ublHash ?? string.Empty)));
}

/// <summary>
/// Offline clearance simulator for local and test environments. It clears any envelope
/// that carries a document hash and stamp and returns a deterministic authority reference.
/// </summary>
public sealed class SimulatedZatcaClearanceClient : IZatcaClearanceClient
{
    public Task<ZatcaClearanceResult> ClearAsync(ZatcaClearanceRequest request, CancellationToken ct = default)
    {
        var cleared = !string.IsNullOrWhiteSpace(request.UblHash) && !string.IsNullOrWhiteSpace(request.CryptoStamp);
        var status = cleared ? "CLEARED" : "REJECTED";
        var authorityRef = cleared
            ? "SIM-" + request.UblHash[..Math.Min(12, request.UblHash.Length)].ToUpperInvariant()
            : "";
        var responseJson = JsonSerializer.Serialize(new
        {
            mode = "simulated",
            clearanceStatus = status,
            requestID = authorityRef,
            invoiceHash = request.UblHash,
            note = "ZATCA sandbox/CSID clearance is not configured; this result is simulated."
        });
        return Task.FromResult(new ZatcaClearanceResult(cleared, status, authorityRef, responseJson));
    }
}

/// <summary>
/// Posts the stamped UBL envelope to a ZATCA-compatible clearance endpoint. CSID
/// credentials are read from configuration and never logged.
/// </summary>
public sealed class HttpZatcaClearanceClient : IZatcaClearanceClient
{
    private readonly HttpClient _http;
    private readonly IConfiguration _configuration;

    public HttpZatcaClearanceClient(HttpClient http, IConfiguration configuration)
    {
        _http = http;
        _configuration = configuration;
    }

    public async Task<ZatcaClearanceResult> ClearAsync(ZatcaClearanceRequest request, CancellationToken ct = default)
    {
        var path = _configuration["Zatca:ClearancePath"] ?? "clearance/single";
        using var message = new HttpRequestMessage(HttpMethod.Post, path);

        var csid = _configuration["Zatca:Csid"];
        var secret = _configuration["Zatca:CsidSecret"];
        if (!string.IsNullOrWhiteSpace(csid) && !string.IsNullOrWhiteSpace(secret))
        {
            var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{csid}:{secret}"));
            message.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        }

        message.Headers.Add("X-Zatca-Stamp", request.CryptoStamp);
        message.Headers.Add("X-Zatca-Ubl-Hash", request.UblHash);

        var body = JsonSerializer.Serialize(new
        {
            invoiceHash = request.UblHash,
            invoiceUuid = request.InvoiceUuid,
            sellerVatNumber = request.SellerTaxId,
            stamp = request.CryptoStamp,
            invoice = Convert.ToBase64String(Encoding.UTF8.GetBytes(request.UblXml))
        });
        message.Content = new StringContent(body, Encoding.UTF8, "application/json");

        try
        {
            using var response = await _http.SendAsync(message, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            var (status, authorityRef) = ParseResponse(text);
            var cleared = response.IsSuccessStatusCode
                && (string.Equals(status, "CLEARED", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(status, "ACCEPTED", StringComparison.OrdinalIgnoreCase));
            if (!cleared && string.IsNullOrWhiteSpace(status))
                status = response.IsSuccessStatusCode ? "ERROR" : "REJECTED";

            return new ZatcaClearanceResult(
                cleared,
                status,
                authorityRef,
                string.IsNullOrWhiteSpace(text) ? "{}" : text);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Clearance transport failure is an explicit error, never a silent success.
            var json = JsonSerializer.Serialize(new { clearanceStatus = "ERROR", error = ex.Message });
            return new ZatcaClearanceResult(false, "ERROR", "", json);
        }
    }

    private static (string Status, string AuthorityRef) ParseResponse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return ("", "");
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var status = ReadString(root, "clearanceStatus")
                         ?? ReadString(root, "status")
                         ?? ReadString(root, "validationStatus")
                         ?? "";
            var authorityRef = ReadString(root, "requestID")
                               ?? ReadString(root, "authorityRef")
                               ?? ReadString(root, "clearanceUuid")
                               ?? "";
            return (status.ToUpperInvariant(), authorityRef);
        }
        catch (JsonException)
        {
            return ("", "");
        }
    }

    private static string? ReadString(JsonElement element, string property)
        => element.ValueKind == JsonValueKind.Object
           && element.TryGetProperty(property, out var value)
           && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
