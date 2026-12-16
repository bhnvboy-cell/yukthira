using System.Globalization;

namespace YuktiraERP.Core.Localization;

/// <summary>
/// Deterministic locale resolution, RTL direction, Unicode bidi isolation, and Gregorian/Hijri
/// display formatting helpers. Never mutates persisted UTC instants or business dates.
/// </summary>
public static class RtlLocaleHelper
{
    public const char LeftToRightIsolate = '\u2066';
    public const char PopDirectionalIsolate = '\u2069';

    private static readonly HashSet<string> SupportedLocales = new(StringComparer.OrdinalIgnoreCase)
    {
        "en", "en-GB", "ar", "ar-SA", "hi", "ta", "te", "kn", "ml", "fr", "es", "de"
    };

    private static readonly HashSet<string> RtlPrefixes = new(StringComparer.OrdinalIgnoreCase)
    {
        "ar", "he", "fa", "ur"
    };

    /// <summary>
    /// Resolves effective locale in strict precedence order: user preference -> tenant default -> "en".
    /// </summary>
    public static string ResolveLocale(string? userPreference, string? tenantDefault)
    {
        foreach (var candidate in new[] { userPreference, tenantDefault })
        {
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            var trimmed = candidate.Trim();
            if (SupportedLocales.Contains(trimmed)) return trimmed;
            var dash = trimmed.IndexOf('-');
            if (dash > 0)
            {
                var baseLang = trimmed[..dash];
                if (SupportedLocales.Contains(baseLang)) return baseLang;
            }
        }

        return "en";
    }

    public static bool IsRtl(string? locale)
    {
        if (string.IsNullOrWhiteSpace(locale)) return false;
        var baseLang = locale.Split('-')[0];
        return RtlPrefixes.Contains(baseLang);
    }

    public static string GetDirection(string? locale) => IsRtl(locale) ? "rtl" : "ltr";

    /// <summary>
    /// Wraps embedded LTR tokens (account codes, IBANs, URLs, numeric amounts) with Unicode LRI/PDI
    /// so they render cleanly inside RTL Arabic strings and PDF reports.
    /// </summary>
    public static string IsolateLtr(string token) =>
        string.IsNullOrEmpty(token) ? string.Empty : $"{LeftToRightIsolate}{token}{PopDirectionalIsolate}";

    /// <summary>
    /// Formats a persisted business date for display in either Gregorian or Hijri (Um Al-Qura)
    /// without altering the underlying stored date.
    /// </summary>
    public static string FormatBusinessDate(DateOnly businessDate, string locale, bool useHijriCalendar = false)
    {
        var dt = businessDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        if (!useHijriCalendar)
        {
            var culture = CultureInfo.GetCultureInfo(ResolveLocale(locale, "en"));
            return dt.ToString("yyyy-MM-dd", culture);
        }

        var hijri = new UmAlQuraCalendar();
        var year = hijri.GetYear(dt);
        var month = hijri.GetMonth(dt);
        var day = hijri.GetDayOfMonth(dt);
        return $"{year:D4}-{month:D2}-{day:D2} AH";
    }
}
