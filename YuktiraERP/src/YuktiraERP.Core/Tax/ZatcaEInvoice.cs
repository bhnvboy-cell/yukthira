using System.Security.Cryptography;
using System.Text;

namespace YuktiraERP.Core.Tax;

/// <summary>
/// ZATCA Phase 1 QR (TLV) and deterministic submission-hash helpers.
/// The QR contains tags 1..5: seller name, VAT number, timestamp, invoice total, VAT total.
/// Real ZATCA Phase 2 clearance additionally needs a CSID, cryptographic stamp, and UBL XML.
/// </summary>
public static class ZatcaEInvoice
{
    public const string Standard = "ZATCA-Phase1-QR";

    public static byte[] BuildQrTlv(params string?[] values)
    {
        using var ms = new MemoryStream();
        for (var index = 0; index < values.Length; index++)
        {
            var tag = (byte)(index + 1);
            var bytes = Encoding.UTF8.GetBytes(values[index] ?? string.Empty);
            var length = (byte)Math.Min(bytes.Length, 255);
            ms.WriteByte(tag);
            ms.WriteByte(length);
            ms.Write(bytes, 0, length);
        }
        return ms.ToArray();
    }

    public static string EncodeQrBase64(string? sellerName, string? vatNumber, DateTime issuedAtUtc, decimal total, decimal vat)
        => Convert.ToBase64String(BuildQrTlv(
            sellerName,
            vatNumber,
            issuedAtUtc.ToString("O"),
            total.ToString("F2"),
            vat.ToString("F2")));

    public static string ComputeSubmissionHash(
        string sellerTaxId,
        string invoiceNumber,
        DateTime issuedAtUtc,
        decimal net,
        decimal tax,
        decimal total)
    {
        var canonical = string.Join('|',
            sellerTaxId.Trim().ToUpperInvariant(),
            invoiceNumber.Trim().ToUpperInvariant(),
            issuedAtUtc.ToString("yyyyMMddHHmmss"),
            net.ToString("F2"),
            tax.ToString("F2"),
            total.ToString("F2"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }
}
