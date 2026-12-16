using System.Globalization;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Infrastructure.Services;

public class BarcodeParserService : IBarcodeParserService
{
    private const char Gs = (char)29; // FNC1 / GS separator

    private static readonly Dictionary<string, (string Name, int FixedLength)> Ais = new()
    {
        ["00"] = ("SSCC", 18),
        ["01"] = ("GTIN", 14),
        ["02"] = ("Content GTIN", 14),
        ["10"] = ("Batch/Lot", 0),
        ["11"] = ("Production date", 6),
        ["12"] = ("Due date", 6),
        ["13"] = ("Packaging date", 6),
        ["15"] = ("Best before", 6),
        ["17"] = ("Expiry date", 6),
        ["20"] = ("Variant", 2),
        ["21"] = ("Serial number", 0),
        ["30"] = ("Quantity", 0),
        ["37"] = ("Count", 0),
        ["400"] = ("Order number", 0),
        ["410"] = ("GLN of party", 13),
        ["420"] = ("Postal code", 0)
    };

    public BarcodeParseResult Parse(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            throw new ArgumentException("Barcode content is required.", nameof(raw));

        var work = raw.Trim();

        // Symbology identifier prefixes (ISO/IEC 15424) OR human-readable parenthesized GS1 e.g. (01)...(10)...(17)...
        string symbology;
        var parenthesized = false;
        if (work.StartsWith("]C1", StringComparison.Ordinal)) { symbology = "GS1-128"; work = work[3..]; }
        else if (work.StartsWith("]d2", StringComparison.Ordinal)) { symbology = "GS1 DataMatrix"; work = work[3..]; }
        else if (work.StartsWith("]Q3", StringComparison.Ordinal)) { symbology = "GS1 QR"; work = work[3..]; }
        else if (work.StartsWith('(') && work.Contains(')'))
        {
            symbology = "GS1-128";
            parenthesized = true;
        }
        else
        {
            // Internal code: returned as-is, never guessed into fields.
            return new BarcodeParseResult(false, "INTERNAL",
                new List<BarcodeField> { new("", "Code", work) }, null, null, null, null, work);
        }

        var fields = new List<BarcodeField>();
        if (parenthesized)
        {
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(work, @"\((\d{2,4})\)([^()]+)"))
            {
                var ai = m.Groups[1].Value;
                var val = m.Groups[2].Value.Trim();
                var name = Ais.TryGetValue(ai, out var def) ? def.Name : $"AI {ai}";
                fields.Add(new BarcodeField(ai, name, val));
            }
        }
        else
        {
        var index = 0;
        while (index < work.Length)
        {
            if (work[index] == Gs) { index++; continue; }

            (string Ai, string Name, int FixedLength)? match = null;
            for (var len = Math.Min(4, work.Length - index); len >= 2; len--)
            {
                var candidate = work.Substring(index, len);
                if (Ais.TryGetValue(candidate, out var def))
                {
                    match = (candidate, def.Name, def.FixedLength);
                    break;
                }
            }

            if (match == null)
                throw new FormatException($"Unknown GS1 application identifier at position {index} in '{work}'.");

            index += match.Value.Ai.Length;

            string value;
            if (match.Value.FixedLength > 0)
            {
                if (index + match.Value.FixedLength > work.Length)
                    throw new FormatException($"AI {match.Value.Ai} needs {match.Value.FixedLength} characters.");
                value = work.Substring(index, match.Value.FixedLength);
                index += match.Value.FixedLength;
            }
            else
            {
                var end = work.IndexOf(Gs, index);
                if (end < 0) end = work.Length;
                value = work[index..end];
                index = end;
            }

            fields.Add(new BarcodeField(match.Value.Ai, match.Value.Name, value));
        }
        }

        string? Field(string ai) => fields.FirstOrDefault(f => f.Ai == ai)?.Value;

        var expiryRaw = Field("17") ?? Field("15");
        return new BarcodeParseResult(true, symbology, fields,
            Gtin: Field("01") ?? Field("02"),
            Batch: Field("10"),
            Expiry: expiryRaw == null ? null : ParseGs1Date(expiryRaw),
            Serial: Field("21"),
            Raw: raw.Trim());
    }

    /// <summary>GS1 date YYMMDD; day 00 means the last day of that month.</summary>
    internal static DateTime ParseGs1Date(string value)
    {
        if (value.Length != 6 || !int.TryParse(value, out _))
            throw new FormatException($"Invalid GS1 date '{value}'.");

        var year = 2000 + int.Parse(value[..2], CultureInfo.InvariantCulture);
        var month = int.Parse(value[2..4], CultureInfo.InvariantCulture);
        var day = int.Parse(value[4..6], CultureInfo.InvariantCulture);
        if (month is < 1 or > 12) throw new FormatException($"Invalid GS1 month in '{value}'.");

        if (day == 0) day = DateTime.DaysInMonth(year, month);
        return new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc);
    }
}
