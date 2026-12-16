using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;
using YuktiraERP.ExportEngine;

namespace YuktiraERP.Tests;

public class PrintRenderingTests
{
    private static Dictionary<string, object> PoData() => new()
    {
        ["po_number"] = "PO-1000",
        ["po_date"] = "2026-12-10",
        ["vendor_name"] = "ACME Supplies",
        ["payment_terms"] = "Net 30",
        ["grand_total"] = 1500m
    };

    [Theory]
    [InlineData("PO")]
    [InlineData("SO")]
    [InlineData("INVOICE")]
    public async Task RenderDocumentHtml_ReturnsHtml(string template)
    {
        var svc = new ExportService();

        var html = await svc.RenderDocumentHtmlAsync(template, PoData());

        Assert.False(string.IsNullOrWhiteSpace(html));
        Assert.Contains("<html", html, System.StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RenderDocumentHtml_Po_IncludesDocumentData()
    {
        var svc = new ExportService();

        var html = await svc.RenderDocumentHtmlAsync("PO", PoData());

        Assert.Contains("PO-1000", html);
    }

    [Fact]
    public async Task RenderDocumentHtml_UnknownTemplate_FallsBackToGenericHtml()
    {
        var svc = new ExportService();

        var html = await svc.RenderDocumentHtmlAsync("NOT-A-TEMPLATE", PoData());

        Assert.Contains("<html", html, System.StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RenderDocumentHtml_DoesNotThrowWithoutNativePdfLibrary()
    {
        // HTML rendering must always work; PDF conversion is the only part that
        // needs wkhtmltox.
        var svc = new ExportService();
        var html = await svc.RenderDocumentHtmlAsync("PO", PoData());
        Assert.NotEmpty(html);
    }
}
