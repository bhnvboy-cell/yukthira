using System;
using System.Linq;
using Xunit;
using YuktiraERP.Core.Domain.UI;

namespace YuktiraERP.Tests;

public class StandardButtonCatalogTests
{
    [Fact]
    public void StandardToolbar_HasFixedOrderAndAllNineButtons()
    {
        var codes = StandardButtonCatalog.StandardToolbar.Select(b => b.Code).ToList();
        Assert.Equal(new[]
        {
            "ENTER", "SAVE", "BACK", "EXIT", "CANCEL", "PRINT", "FIND", "HELP", "VALUE_HELP"
        }, codes);
    }

    [Fact]
    public void EveryPageType_HasExactlyOnePrimaryAction_ThatIsNotDestructive()
    {
        var destructive = new[] { "DELETE", "REJECT", "CANCEL", "MARK_DELETION" };
        foreach (var pageType in Enum.GetValues<TCodePageType>())
        {
            var primary = StandardButtonCatalog.PrimaryAction(pageType);
            Assert.False(string.IsNullOrEmpty(primary));
            Assert.DoesNotContain(primary, destructive);

            // The primary action must actually be available on that page type.
            var available = StandardButtonCatalog.ForPageType(pageType).Select(b => b.Code)
                .Concat(StandardButtonCatalog.StandardToolbar.Select(b => b.Code))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            Assert.Contains(primary, available);
        }
    }

    [Fact]
    public void CreateChange_RequiresSapCoreButtons()
    {
        var codes = StandardButtonCatalog.ForPageType(TCodePageType.CreateChange).Select(b => b.Code).ToList();
        Assert.Contains("POST", codes);
        Assert.Contains("CHECK", codes);
        Assert.Contains("HOLD", codes);
        Assert.Contains("DISPLAY_CHANGE", codes);
        Assert.Contains("DOCUMENT_FLOW", codes);
    }

    [Fact]
    public void ResultList_RequiresGridButtons()
    {
        var codes = StandardButtonCatalog.ForPageType(TCodePageType.ResultList).Select(b => b.Code).ToList();
        foreach (var expected in new[] { "SORT", "FILTER", "TOTALS", "LAYOUT", "COLUMN_CHOOSER", "EXPORT_EXCEL", "DETAILS", "REFRESH" })
            Assert.Contains(expected, codes);
    }

    [Fact]
    public void Conform_ReportsMissingButtons()
    {
        var rows = StandardButtonCatalog.Conform(TCodePageType.CreateChange,
            new[] { "ENTER", "SAVE", "BACK" });

        Assert.Contains(rows, r => r.ButtonCode == "ENTER" && r.Status == "Present");
        Assert.Contains(rows, r => r.ButtonCode == "PRINT" && r.Status == "Missing");
        Assert.Contains(rows, r => r.ButtonCode == "POST" && r.Status == "Missing");
    }

    [Fact]
    public void Conform_FullyImplementedPage_HasNoMissing()
    {
        var all = StandardButtonCatalog.StandardToolbar.Select(b => b.Code)
            .Concat(StandardButtonCatalog.ForPageType(TCodePageType.Display).Select(b => b.Code)).ToList();

        var rows = StandardButtonCatalog.Conform(TCodePageType.Display, all);

        Assert.All(rows, r => Assert.Equal("Present", r.Status));
    }

    [Fact]
    public void ProtectedButtons_AreMarkedAndCannotBeDropped()
    {
        Assert.True(StandardButtonCatalog.IsProtected("POST"));
        Assert.True(StandardButtonCatalog.IsProtected("DOCUMENT_FLOW"));
        Assert.True(StandardButtonCatalog.IsProtected("CHANGE_HISTORY"));
        Assert.True(StandardButtonCatalog.IsProtected("APPROVE"));
        Assert.True(StandardButtonCatalog.IsProtected("REJECT"));
        Assert.False(StandardButtonCatalog.IsProtected("SORT"));

        // A protected button missing from the page is reported Missing, never "Not applicable".
        var rows = StandardButtonCatalog.Conform(TCodePageType.CreateChange, new[] { "ENTER" });
        Assert.Equal("Missing", rows.Single(r => r.ButtonCode == "POST").Status);
    }

    [Fact]
    public void NoDuplicateButtonCodes()
    {
        var duplicates = StandardButtonCatalog.All
            .GroupBy(b => b.Code, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();
        Assert.Empty(duplicates);
    }

    [Fact]
    public void EveryApplicationButton_BelongsToAtLeastOnePageType()
    {
        Assert.All(StandardButtonCatalog.ApplicationToolbar, b => Assert.NotEmpty(b.PageTypes));
    }
}
