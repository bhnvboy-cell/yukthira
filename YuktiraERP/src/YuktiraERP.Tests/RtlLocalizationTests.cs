using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Localization;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class RtlLocalizationTests
{
    [Fact]
    public void LocaleFallback_RespectsUserThenTenantThenEnglish()
    {
        Assert.Equal("ar-SA", RtlLocaleHelper.ResolveLocale("ar-SA", "en"));
        Assert.Equal("ar", RtlLocaleHelper.ResolveLocale("ar-AE", "en"));
        Assert.Equal("en-GB", RtlLocaleHelper.ResolveLocale("xx-ZZ", "en-GB"));
        Assert.Equal("en", RtlLocaleHelper.ResolveLocale(null, null));
    }

    [Fact]
    public void DirectionAndBidiIsolation_ProtectAccountCodesAndAmountsInRtl()
    {
        Assert.True(RtlLocaleHelper.IsRtl("ar-SA"));
        Assert.Equal("rtl", RtlLocaleHelper.GetDirection("ar-SA"));
        Assert.Equal("ltr", RtlLocaleHelper.GetDirection("en-GB"));

        var isolated = RtlLocaleHelper.IsolateLtr("GL-140000 / 1,250.50 SAR");
        Assert.StartsWith(RtlLocaleHelper.LeftToRightIsolate.ToString(), isolated);
        Assert.EndsWith(RtlLocaleHelper.PopDirectionalIsolate.ToString(), isolated);
        Assert.Contains("GL-140000 / 1,250.50 SAR", isolated);
    }

    [Fact]
    public void HijriDisplayFormatting_PreservesStoredGregorianDateAcrossBoundary()
    {
        var storedDate = new DateOnly(2026, 12, 10);
        var hijriText = RtlLocaleHelper.FormatBusinessDate(storedDate, "ar-SA", useHijriCalendar: true);
        var gregorianText = RtlLocaleHelper.FormatBusinessDate(storedDate, "en-GB", useHijriCalendar: false);

        Assert.EndsWith(" AH", hijriText);
        Assert.Equal("2026-12-10", gregorianText);
        // Stored date value is immutable and unchanged
        Assert.Equal(2026, storedDate.Year);
        Assert.Equal(12, storedDate.Month);
        Assert.Equal(10, storedDate.Day);
    }

    [Fact]
    public async Task LocalizationService_IncludesArabicAndSaudiLocalesByDefault()
    {
        await using var db = new YuktiraDbContext(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"loc_{Guid.NewGuid():N}")
            .Options);
        var svc = new LocalizationService(db);
        var languages = await svc.GetLanguagesAsync();

        Assert.Contains(languages, l => l.Code == "ar");
        Assert.Contains(languages, l => l.Code == "ar-SA");
        Assert.Contains(languages, l => l.Code == "en-GB");
    }

    [Fact]
    public void SharedLayout_EmitsDynamicLangAndDirAttributesAndSkipLink()
    {
        var layoutPath = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "YuktiraERP.Web", "Pages", "Shared", "_Layout.cshtml"));
        Assert.True(File.Exists(layoutPath), $"Expected _Layout.cshtml at {layoutPath}");
        var content = File.ReadAllText(layoutPath);

        Assert.Contains("lang=\"@activeLang\"", content);
        Assert.Contains("dir=\"@textDir\"", content);
        Assert.Contains("skip-to-content", content);
        Assert.Contains("role=\"navigation\"", content);
    }
}
