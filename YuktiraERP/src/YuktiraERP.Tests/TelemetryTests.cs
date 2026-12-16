using System.Diagnostics;
using YuktiraERP.Infrastructure.Telemetry;
using Xunit;

namespace YuktiraERP.Tests;

public class TelemetryTests
{
    [Fact]
    public void Redaction_MasksSecretsAndDirectIdentifiers()
    {
        Assert.Equal("[redacted-jwt]", TelemetryRedaction.Redact("aaa.bbb.ccc"));
        Assert.Equal("a***@example.com", TelemetryRedaction.Redact("alice@example.com"));
        Assert.Equal("[redacted]", TelemetryRedaction.Redact("1234"));

        Assert.True(TelemetryRedaction.ShouldRedact("nationalId"));
        Assert.True(TelemetryRedaction.ShouldRedact("Authorization"));
        Assert.True(TelemetryRedaction.ShouldRedact("api-key"));
        Assert.False(TelemetryRedaction.ShouldRedact("orderId"));
        Assert.False(TelemetryRedaction.ShouldRedact("materialCode"));

        var longValue = new string('x', 400);
        Assert.Equal(256, TelemetryRedaction.ForTelemetry("orderId", longValue).Length);
        Assert.Equal("[redacted]", TelemetryRedaction.ForTelemetry("password", "hunter2"));
    }

    [Fact]
    public void OutboxActivity_UsesW3cTraceContextAndSafeTags()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == EnterpriseTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            SampleUsingParentId = (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.AllData
        };
        ActivitySource.AddActivityListener(listener);

        using var activity = EnterpriseTelemetry.StartOutboxPublish(
            Guid.NewGuid().ToString(), "YuktiraERP.Core.Domain.Common.TestEvent", Guid.NewGuid().ToString());

        Assert.NotNull(activity);
        Assert.Equal(ActivityKind.Producer, activity!.Kind);
        Assert.Equal(32, activity.TraceId.ToHexString().Length); // W3C 128-bit trace id
        Assert.Equal("yuktira.outbox", activity.GetTagItem("messaging.system"));
        Assert.NotNull(activity.GetTagItem("tenant.id"));
    }

    [Fact]
    public void Telemetry_TruncatesHighCardinalityValues()
    {
        var value = EnterpriseTelemetry.Truncate(new string('a', 500), 64);
        Assert.Equal(64, value.Length);
    }
}
