namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Barcode / QR scanning (E9): parses GS1-128 / GS1 DataMatrix element strings
/// (application identifiers) and internal codes into structured fields for
/// goods receipt, counts, batch lookup, delivery and MES confirmation.
/// </summary>
public interface IBarcodeParserService
{
    BarcodeParseResult Parse(string raw);
}

public record BarcodeField(string Ai, string Name, string Value);

public record BarcodeParseResult(bool IsGs1, string Symbology, List<BarcodeField> Fields,
    string? Gtin, string? Batch, DateTime? Expiry, string? Serial, string Raw);
