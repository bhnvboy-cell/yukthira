using System.Linq;
using Xunit;
using YuktiraERP.Core.Domain.UI;

namespace YuktiraERP.Tests;

public class MessageCatalogTests
{
    [Fact]
    public void Resolve_FormatsArguments()
    {
        var msg = MessageCatalog.Resolve(MessageType.Error, 1, "VendorName");

        Assert.NotNull(msg);
        Assert.Equal("Field 'VendorName' is required.", msg!.Text);
        Assert.Equal('E', msg.TypeCode);
        Assert.Equal("E001", msg.Key);
        Assert.Equal("help.field.required", msg.HelpKey);
    }

    [Fact]
    public void Resolve_JournalImbalance_NamesBothTotalsAndFix()
    {
        var msg = MessageCatalog.Resolve(MessageType.Error, 4, 100m, 90m);
        Assert.NotNull(msg);
        Assert.Contains("100", msg!.Text);
        Assert.Contains("90", msg.Text);
        Assert.Contains("Correct the lines", msg.Text);
    }

    [Fact]
    public void Resolve_UnknownNumber_ReturnsNull()
    {
        Assert.Null(MessageCatalog.Resolve(MessageType.Error, 999));
    }

    [Fact]
    public void Get_UnknownNumber_FallsBackToWarning()
    {
        var msg = MessageCatalog.Get(MessageType.Error, 999);
        Assert.Equal(MessageType.Warning, msg.Type);
        Assert.Contains("Unknown message", msg.Text);
    }

    [Fact]
    public void Catalog_HasUniqueTypeAndNumber()
    {
        var duplicates = MessageCatalog.All
            .GroupBy(m => (m.Type, m.Number))
            .Where(g => g.Count() > 1)
            .ToList();
        Assert.Empty(duplicates);
    }

    [Fact]
    public void EveryMessage_HasNonEmptyText()
    {
        Assert.All(MessageCatalog.All, m => Assert.False(string.IsNullOrWhiteSpace(m.Text)));
    }

    [Fact]
    public void SuccessMessages_AreNotErrors()
    {
        var posted = MessageCatalog.Resolve(MessageType.Success, 1, "PO-1");
        Assert.NotNull(posted);
        Assert.Equal('S', posted!.TypeCode);
        Assert.Contains("PO-1", posted.Text);
    }
}
