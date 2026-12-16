using System;
using System.IO;
using System.Linq;
using Xunit;

namespace YuktiraERP.Tests;

/// <summary>
/// Static accessibility guards for the shared shell and the new UI components
/// (U9). These are cheap, deterministic checks; full WCAG AA validation runs in
/// the browser (axe-core in CI).
/// </summary>
public class AccessibilityMarkupTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "YuktiraERP.sln")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string Read(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { RepoRoot() }.Concat(parts).ToArray()));

    [Fact]
    public void Layout_DeclaresLangAndDirection()
    {
        var layout = Read("src", "YuktiraERP.Web", "Pages", "Shared", "_Layout.cshtml");
        Assert.Contains("<html lang=", layout);
        Assert.Contains("dir=", layout);
    }

    [Fact]
    public void Layout_SkipLinkAndCommandPaletteAreAccessible()
    {
        var layout = Read("src", "YuktiraERP.Web", "Pages", "Shared", "_Layout.cshtml");
        Assert.Contains("skip-to-content", layout);
        Assert.Contains("id=\"ykCommandPalette\"", layout);
        Assert.Contains("aria-label=\"Command palette\"", layout);
    }

    [Fact]
    public void StandardToolbar_HasRolesLabelsAndShortcuts()
    {
        var partial = Read("src", "YuktiraERP.Web", "Pages", "Shared", "_StandardToolbar.cshtml");
        Assert.Equal(2, CountOccurrences(partial, "role=\"toolbar\""));
        Assert.Contains("aria-label=", partial);
        Assert.Contains("aria-keyshortcuts=", partial);
        Assert.Contains("aria-hidden=\"true\"", partial);
    }

    [Fact]
    public void Launchpad_UsesSemanticSectionsAndLabels()
    {
        var page = Read("src", "YuktiraERP.Web", "Pages", "Launchpad.cshtml");
        Assert.Contains("aria-labelledby=", page);
        Assert.Contains("<section", page);
        Assert.Contains("title=", page);
    }

    [Fact]
    public void CommandPaletteJs_UsesOptionRole()
    {
        var js = Read("src", "YuktiraERP.Web", "wwwroot", "js", "command-palette.js");
        Assert.Contains("setAttribute('role', 'option')", js);
        Assert.Contains("Escape", js);
    }

    [Fact]
    public void NewTokensFile_DefinesLightAndDarkSets()
    {
        var css = Read("src", "YuktiraERP.Web", "wwwroot", "css", "tokens.css");
        Assert.Contains("[data-theme=\"dark\"]", css);
        Assert.Contains("prefers-reduced-motion", css);
        Assert.Contains("--yk-color-focus", css);
    }

    private static int CountOccurrences(string haystack, string needle)
    {
        var count = 0;
        var index = 0;
        while ((index = haystack.IndexOf(needle, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += needle.Length;
        }
        return count;
    }
}
