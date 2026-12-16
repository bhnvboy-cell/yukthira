using System;
using System.Linq;
using Xunit;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class BarcodeParserServiceTests
{
    private const char GS = (char)29;
    private readonly BarcodeParserService _svc = new();

    [Fact]
    public void ParsesGs1_128_WithBatchExpirySerial()
    {
        var raw = "]C1" + "01" + "09501114123456" + "10" + "ABC123" + GS + "17" + "270131" + "21" + "SN0001";

        var result = _svc.Parse(raw);

        Assert.True(result.IsGs1);
        Assert.Equal("GS1-128", result.Symbology);
        Assert.Equal("09501114123456", result.Gtin);
        Assert.Equal("ABC123", result.Batch);
        Assert.Equal(new DateTime(2027, 1, 31), result.Expiry);
        Assert.Equal("SN0001", result.Serial);
        Assert.Equal(4, result.Fields.Count);
        Assert.Contains(result.Fields, f => f.Ai == "10" && f.Name == "Batch/Lot");
    }

    [Fact]
    public void ParsesFixedLengthOnly()
    {
        var result = _svc.Parse("]C1010950111412345617270131");

        Assert.Equal("09501114123456", result.Gtin);
        Assert.Equal(new DateTime(2027, 1, 31), result.Expiry);
        Assert.Null(result.Batch);
    }

    [Fact]
    public void ParsesDataMatrix()
    {
        var result = _svc.Parse("]d20109501114123456");
        Assert.Equal("GS1 DataMatrix", result.Symbology);
        Assert.Equal("09501114123456", result.Gtin);
    }

    [Fact]
    public void ExpiryDayZero_MeansEndOfMonth()
    {
        var result = _svc.Parse("]C10109501114123456172707" + "00");
        Assert.Equal(new DateTime(2027, 7, 31), result.Expiry);
    }

    [Fact]
    public void InternalCode_IsReturnedNotGuessed()
    {
        var result = _svc.Parse("MAT-100/B-2027");

        Assert.False(result.IsGs1);
        Assert.Equal("INTERNAL", result.Symbology);
        Assert.Null(result.Gtin);
        Assert.Single(result.Fields);
        Assert.Equal("MAT-100/B-2027", result.Fields[0].Value);
    }

    [Fact]
    public void VariableFieldAtEnd_IsConsumed()
    {
        var result = _svc.Parse("]C10109501114123456" + "10" + "LOT-9");
        Assert.Equal("LOT-9", result.Batch);
    }

    [Fact]
    public void UnknownAi_Throws()
    {
        Assert.Throws<FormatException>(() => _svc.Parse("]C199" + "123456"));
    }

    [Fact]
    public void Empty_Throws()
    {
        Assert.Throws<ArgumentException>(() => _svc.Parse(" "));
    }

    [Fact]
    public void GtinFromContentAi02_When01Missing()
    {
        var result = _svc.Parse("]C102" + "09501114123456");
        Assert.Equal("09501114123456", result.Gtin);
    }

    [Fact]
    public void Raw_IsPreserved()
    {
        var raw = "]C10109501114123456";
        Assert.Equal(raw, _svc.Parse(raw).Raw);
    }
}
