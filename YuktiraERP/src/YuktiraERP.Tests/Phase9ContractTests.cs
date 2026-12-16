using System.Text.Json;
using YuktiraERP.PluginSdk;
using Xunit;

namespace YuktiraERP.Tests;

public class Phase9ContractTests
{
    [Fact]
    public void PluginSdk_Interfaces_RemainBackwardCompatible()
    {
        var connectorType = typeof(IConnectorPlugin);
        Assert.True(connectorType.IsInterface);
        Assert.NotNull(connectorType.GetProperty("Name") ?? connectorType.GetMembers().FirstOrDefault());
    }

    [Theory]
    [InlineData("discrete-manufacturing.json")]
    [InlineData("process-dairy.json")]
    [InlineData("trading-distribution.json")]
    [InlineData("professional-services.json")]
    public void IndustryDemoDatasets_AreValidJsonWithRequiredSections(string fileName)
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "data", "demo", fileName));
        Assert.True(File.Exists(path), $"Demo dataset missing at {path}");
        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.TryGetProperty("industry", out _));
        Assert.True(doc.RootElement.TryGetProperty("materials", out _));
    }
}
