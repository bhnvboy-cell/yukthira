using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class ExcelPasteServiceTests
{
    private static byte[] BuildWorkbook(params string[][] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Paste");
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                sheet.Cell(r + 1, c + 1).Value = rows[r][c];
        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }

    [Fact]
    public async Task ParsesRows_AndValidatesRequiredColumns()
    {
        var xlsx = BuildWorkbook(
            new[] { "Material", "Quantity" },
            new[] { "MAT-1", "5" },
            new[] { "MAT-2", "3" });

        var result = await new ExcelPasteService().ParseLineItemsAsync(xlsx, new[] { "Material", "Quantity" });

        Assert.True(result.IsValid);
        Assert.Equal(2, result.TotalRows);
        Assert.Equal(2, result.ValidRows);
        Assert.Equal("MAT-1", result.Rows[0].Values["Material"]);
    }

    [Fact]
    public async Task MissingRequiredValue_MarksRowInvalid()
    {
        var xlsx = BuildWorkbook(
            new[] { "Material", "Quantity" },
            new[] { "MAT-1", "" },
            new[] { "MAT-2", "3" });

        var result = await new ExcelPasteService().ParseLineItemsAsync(xlsx, new[] { "Material", "Quantity" });

        Assert.False(result.IsValid);
        Assert.Equal(1, result.ValidRows);
        Assert.Contains(result.Rows[0].Errors, e => e.Contains("Quantity"));
    }

    [Fact]
    public async Task MissingHeaderColumn_FailsTheFile()
    {
        var xlsx = BuildWorkbook(new[] { "Material" }, new[] { "MAT-1" });

        var result = await new ExcelPasteService().ParseLineItemsAsync(xlsx, new[] { "Material", "Quantity" });

        Assert.Contains(result.FileErrors, e => e.Contains("Quantity"));
        Assert.Empty(result.Rows);
    }

    [Fact]
    public async Task BlankLines_AreSkipped()
    {
        var xlsx = BuildWorkbook(
            new[] { "Material" },
            new[] { "MAT-1" },
            new[] { "" });

        var result = await new ExcelPasteService().ParseLineItemsAsync(xlsx, new[] { "Material" });

        Assert.Equal(1, result.TotalRows);
    }

    [Fact]
    public async Task EmptyFile_IsRejected()
    {
        var result = await new ExcelPasteService().ParseLineItemsAsync(Array.Empty<byte>(), new[] { "Material" });
        Assert.NotEmpty(result.FileErrors);
    }

    [Fact]
    public void CsvPaste_ParsesTabSeparatedRows()
    {
        var csv = "Material\tQuantity\nMAT-1\t5\nMAT-2\t\n";

        var result = new ExcelPasteService().ParseLineItemsFromCsv(csv, new[] { "Material", "Quantity" });

        Assert.Equal(2, result.TotalRows);
        Assert.Equal(1, result.ValidRows);
        Assert.False(result.Rows[1].IsValid);
    }

    [Fact]
    public void CsvPaste_MissingColumn_Fails()
    {
        var result = new ExcelPasteService().ParseLineItemsFromCsv("Material\nMAT-1", new[] { "Quantity" });
        Assert.Contains(result.FileErrors, e => e.Contains("Quantity"));
    }
}
