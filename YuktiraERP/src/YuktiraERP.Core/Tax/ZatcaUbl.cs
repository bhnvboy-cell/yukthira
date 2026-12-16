using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace YuktiraERP.Core.Tax;

public sealed record ZatcaUblLine(string Description, decimal Quantity, decimal UnitPrice);

public sealed record ZatcaUblInvoice(
    string InvoiceNumber,
    string InvoiceUuid,
    DateTime IssuedAtUtc,
    string SellerName,
    string SellerVatNumber,
    string? BuyerName,
    string? BuyerVatNumber,
    string Currency,
    IReadOnlyList<ZatcaUblLine> Lines,
    decimal TaxRate = 15m);

/// <summary>
/// Produces the ZATCA UBL 2.1 invoice document and its base64 SHA-256 hash. Cryptographic
/// stamping and CSID clearance are separate steps and are not performed here.
/// </summary>
public static class ZatcaUbl
{
    public const string Standard = "ZATCA-UBL21-PHASE2";
    public const string InvoiceNamespace = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2";
    public const string CacNamespace = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    public const string CbcNamespace = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly XNamespace Invoice = InvoiceNamespace;
    private static readonly XNamespace Cac = CacNamespace;
    private static readonly XNamespace Cbc = CbcNamespace;

    public static string BuildInvoiceXml(ZatcaUblInvoice invoice)
    {
        var lines = invoice.Lines.Count > 0
            ? invoice.Lines
            : new[] { new ZatcaUblLine($"Invoice {invoice.InvoiceNumber}", 1m, Net(invoice)) };

        var currency = string.IsNullOrWhiteSpace(invoice.Currency) ? "SAR" : invoice.Currency.Trim().ToUpperInvariant();
        var net = 0m;
        var tax = 0m;
        var lineElements = new List<XElement>(lines.Count);
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var lineNet = Round(line.Quantity * line.UnitPrice);
            var lineTax = Round(lineNet * invoice.TaxRate / 100m);
            net = Round(net + lineNet);
            tax = Round(tax + lineTax);

            lineElements.Add(new XElement(Cac + "InvoiceLine",
                new XElement(Cbc + "ID", (index + 1).ToString(Inv)),
                new XElement(Cbc + "InvoicedQuantity",
                    line.Quantity.ToString("F2", Inv),
                    new XAttribute("unitCode", "PCE")),
                new XElement(Cbc + "LineExtensionAmount",
                    lineNet.ToString("F2", Inv),
                    CurrencyAttribute(currency)),
                new XElement(Cac + "TaxTotal",
                    new XElement(Cbc + "TaxAmount", lineTax.ToString("F2", Inv), CurrencyAttribute(currency)),
                    new XElement(Cbc + "RoundingAmount",
                        Round(lineNet + lineTax).ToString("F2", Inv),
                        CurrencyAttribute(currency))),
                new XElement(Cac + "Item",
                    new XElement(Cbc + "Name", line.Description)),
                new XElement(Cac + "Price",
                    new XElement(Cbc + "PriceAmount",
                        line.UnitPrice.ToString("F2", Inv),
                        CurrencyAttribute(currency)))));
        }

        var total = Round(net + tax);
        var issued = invoice.IssuedAtUtc.ToUniversalTime();

        var document = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(Invoice + "Invoice",
                new XAttribute(XNamespace.Xmlns + "cac", CacNamespace),
                new XAttribute(XNamespace.Xmlns + "cbc", CbcNamespace),
                new XElement(Cbc + "ProfileID", "reporting:1.0"),
                new XElement(Cbc + "ID", invoice.InvoiceNumber),
                new XElement(Cbc + "UUID", invoice.InvoiceUuid),
                new XElement(Cbc + "IssueDate", issued.ToString("yyyy-MM-dd", Inv)),
                new XElement(Cbc + "IssueTime", issued.ToString("HH:mm:ss", Inv)),
                new XElement(Cbc + "InvoiceTypeCode", "388"),
                new XElement(Cbc + "DocumentCurrencyCode", currency),
                new XElement(Cac + "AccountingSupplierParty",
                    new XElement(Cac + "Party",
                        new XElement(Cac + "PartyName",
                            new XElement(Cbc + "Name", invoice.SellerName)),
                        new XElement(Cac + "PartyTaxScheme",
                            new XElement(Cbc + "CompanyID", invoice.SellerVatNumber),
                            new XElement(Cac + "TaxScheme", new XElement(Cbc + "ID", "VAT"))))),
                new XElement(Cac + "AccountingCustomerParty",
                    new XElement(Cac + "Party",
                        new XElement(Cac + "PartyName",
                            new XElement(Cbc + "Name", invoice.BuyerName ?? string.Empty)),
                        new XElement(Cac + "PartyTaxScheme",
                            new XElement(Cbc + "CompanyID", invoice.BuyerVatNumber ?? string.Empty),
                            new XElement(Cac + "TaxScheme", new XElement(Cbc + "ID", "VAT"))))),
                new XElement(Cac + "TaxTotal",
                    new XElement(Cbc + "TaxAmount", tax.ToString("F2", Inv), CurrencyAttribute(currency)),
                    new XElement(Cac + "TaxSubtotal",
                        new XElement(Cbc + "TaxableAmount", net.ToString("F2", Inv), CurrencyAttribute(currency)),
                        new XElement(Cbc + "TaxAmount", tax.ToString("F2", Inv), CurrencyAttribute(currency)),
                        new XElement(Cac + "TaxCategory",
                            new XElement(Cbc + "ID", "S"),
                            new XElement(Cbc + "Percent", invoice.TaxRate.ToString("F2", Inv)),
                            new XElement(Cac + "TaxScheme", new XElement(Cbc + "ID", "VAT"))))),
                new XElement(Cac + "LegalMonetaryTotal",
                    new XElement(Cbc + "LineExtensionAmount", net.ToString("F2", Inv), CurrencyAttribute(currency)),
                    new XElement(Cbc + "TaxExclusiveAmount", net.ToString("F2", Inv), CurrencyAttribute(currency)),
                    new XElement(Cbc + "TaxInclusiveAmount", total.ToString("F2", Inv), CurrencyAttribute(currency)),
                    new XElement(Cbc + "PayableAmount", total.ToString("F2", Inv), CurrencyAttribute(currency))),
                lineElements));

        return document.ToString(SaveOptions.DisableFormatting);
    }

    public static string ComputeUblHash(string xml)
        => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(xml)));

    private static decimal Net(ZatcaUblInvoice invoice)
        => invoice.Lines.Count == 0 ? 0m : invoice.Lines.Sum(l => Round(l.Quantity * l.UnitPrice));

    private static decimal Round(decimal value)
        => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static XAttribute CurrencyAttribute(string currency) => new("currencyID", currency);
}
