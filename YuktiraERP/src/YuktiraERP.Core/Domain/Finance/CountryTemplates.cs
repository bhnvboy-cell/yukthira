namespace YuktiraERP.Core.Domain.Finance;

/// <summary>
/// Country go-live templates (X7): chart of accounts, tax codes and number
/// ranges applied by the setup wizard. One source shared with the platform
/// report service.
/// </summary>
public static class CountryTemplates
{
    public static IReadOnlyList<(string AccountCode, string AccountName, string Type)> ChartOfAccounts(string countryCode) =>
        (countryCode ?? "").Trim().ToUpperInvariant() switch
        {
            "IN" => new[] { ("1010", "Cash & Bank (INR)", "Asset"), ("1410", "IGST/CGST/SGST Input Credit", "Asset"), ("2210", "GST Output Payable", "Liability"), ("2250", "TDS Payable", "Liability"), ("4000", "Domestic Sales", "Revenue") },
            "SA" => new[] { ("1010", "Cash & Bank (SAR)", "Asset"), ("1410", "VAT Input Recoverable (ZATCA)", "Asset"), ("2210", "VAT Output Payable (15%)", "Liability"), ("2310", "GOSI & EOSB Provision", "Liability"), ("4000", "Operating Revenue", "Revenue") },
            "AE" => new[] { ("1010", "Cash & Bank (AED)", "Asset"), ("1410", "FTA VAT Recoverable (5%)", "Asset"), ("2210", "FTA VAT Payable (5%)", "Liability"), ("4000", "Sales Revenue", "Revenue") },
            _ => new[] { ("1010", "Cash & Bank (EUR)", "Asset"), ("1410", "EU Input VAT", "Asset"), ("2210", "EU Output VAT", "Liability"), ("4000", "Product Revenue", "Revenue") }
        };

    public static IReadOnlyList<(string Code, string Name, decimal Rate, string TaxType)> TaxCodes(string countryCode) =>
        (countryCode ?? "").Trim().ToUpperInvariant() switch
        {
            "IN" => new[] { ("GST5", "GST 5%", 5m, "GST"), ("GST12", "GST 12%", 12m, "GST"), ("GST18", "GST 18%", 18m, "GST"), ("GST28", "GST 28%", 28m, "GST") },
            "SA" => new[] { ("VAT15", "VAT 15%", 15m, "VAT"), ("VATEX", "VAT Exempt", 0m, "VAT") },
            "AE" => new[] { ("VAT5", "VAT 5%", 5m, "VAT"), ("VATEX", "VAT Exempt", 0m, "VAT") },
            _ => new[] { ("VAT10", "VAT 10%", 10m, "VAT"), ("VATEX", "VAT Exempt", 0m, "VAT") }
        };

    /// <summary>Standard number range objects every tenant needs at go-live.</summary>
    public static IReadOnlyList<(string Module, string Prefix, string Name)> NumberRanges() => new[]
    {
        ("MM", "PR", "Purchase Requisition"),
        ("MM", "PO", "Purchase Order"),
        ("MM", "GR", "Goods Receipt"),
        ("QM", "IL", "Inspection Lot"),
        ("FI", "AP", "AP Invoice"),
        ("FI", "JE", "Journal Entry"),
        ("SD", "SO", "Sales Order"),
        ("SD", "BI", "Billing Document")
    };
}
