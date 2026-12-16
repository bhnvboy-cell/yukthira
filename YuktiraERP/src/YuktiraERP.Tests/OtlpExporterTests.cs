using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using YuktiraERP.Infrastructure.Telemetry;

namespace YuktiraERP.Tests;

public class OtlpExporterTests
{
    [Fact]
    public void FromActivity_MapsW3cIdsAndRedactsSensitiveTags()
    {
        Activity.DefaultIdFormat = ActivityIdFormat.W3C;
        using var activity = new Activity("outbox.publish");
        activity.SetIdFormat(ActivityIdFormat.W3C);
        activity.Start();
        activity.SetTag("messaging.system", "yuktira.outbox");
        activity.SetTag("password", "super-secret");
        activity.SetTag("tenant.id", "tenant-a");
        activity.SetStatus(ActivityStatusCode.Error, "boom");
        activity.Stop();

        var snapshot = OtlpJsonMapper.FromActivity(activity);

        Assert.Equal(32, snapshot.TraceId.Length);
        Assert.Equal(16, snapshot.SpanId.Length);
        Assert.Equal(1, snapshot.Kind); // Internal
        Assert.Equal(2, snapshot.StatusCode);
        Assert.True(snapshot.StartUnixNano > 0);
        Assert.True(snapshot.EndUnixNano >= snapshot.StartUnixNano);
        Assert.Equal("yuktira.outbox", snapshot.Attributes["messaging.system"]);
        Assert.Equal("tenant-a", snapshot.Attributes["tenant.id"]);
        Assert.NotEqual("super-secret", snapshot.Attributes["password"]);
    }

    [Fact]
    public void ToJson_EmitsOtlpResourceScopeAndSpanShape()
    {
        var snapshot = new SpanSnapshot(
            "0af7651916cd43dd8448eb211c80319c",
            "b7ad6b7169203331",
            null,
            "outbox.publish",
            4,
            1_700_000_000_000_000_000,
            1_700_000_000_100_000_000,
            new Dictionary<string, string> { ["messaging.system"] = "yuktira.outbox" },
            0,
            null);

        var json = OtlpJsonMapper.ToJson(new[] { snapshot });
        using var doc = JsonDocument.Parse(json);
        var resourceSpan = doc.RootElement.GetProperty("resourceSpans")[0];
        var scopeSpan = resourceSpan.GetProperty("scopeSpans")[0];
        var span = scopeSpan.GetProperty("spans")[0];

        Assert.Equal(snapshot.TraceId, span.GetProperty("traceId").GetString());
        Assert.Equal(snapshot.SpanId, span.GetProperty("spanId").GetString());
        Assert.Equal("outbox.publish", span.GetProperty("name").GetString());
        Assert.Equal(4, span.GetProperty("kind").GetInt32());
        Assert.Equal("1700000000000000000", span.GetProperty("startTimeUnixNano").GetString());
        Assert.False(span.TryGetProperty("parentSpanId", out _));
        Assert.Equal(
            "yuktira.outbox",
            span.GetProperty("attributes")[0].GetProperty("value").GetProperty("stringValue").GetString());
        Assert.Equal(
            "YuktiraERP",
            resourceSpan.GetProperty("resource").GetProperty("attributes")[0]
                .GetProperty("value").GetProperty("stringValue").GetString());
    }

    [Fact]
    public async Task ExportBatch_RetriesTransientFailures()
    {
        using var handler = new ScriptedHandler(
            HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.TooManyRequests,
            HttpStatusCode.OK);
        var exporter = new OtlpTraceExporter(
            "http://collector.local",
            NullLogger<OtlpTraceExporter>.Instance,
            handler,
            TimeSpan.FromMilliseconds(1));

        await exporter.ExportBatchAsync(new[] { Snapshot() }, CancellationToken.None);

        Assert.Equal(3, handler.Calls);
    }

    [Fact]
    public async Task ExportBatch_DoesNotRetryPermanentFailures()
    {
        using var handler = new ScriptedHandler(HttpStatusCode.BadRequest);
        var exporter = new OtlpTraceExporter(
            "http://collector.local",
            NullLogger<OtlpTraceExporter>.Instance,
            handler,
            TimeSpan.FromMilliseconds(1));

        await exporter.ExportBatchAsync(new[] { Snapshot() }, CancellationToken.None);

        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task ExportBatch_StopsAfterMaxAttempts()
    {
        using var handler = new ScriptedHandler(
            HttpStatusCode.InternalServerError,
            HttpStatusCode.InternalServerError,
            HttpStatusCode.InternalServerError,
            HttpStatusCode.OK);
        var exporter = new OtlpTraceExporter(
            "http://collector.local",
            NullLogger<OtlpTraceExporter>.Instance,
            handler,
            TimeSpan.FromMilliseconds(1));

        await exporter.ExportBatchAsync(new[] { Snapshot() }, CancellationToken.None);

        Assert.Equal(3, handler.Calls);
    }

    private static SpanSnapshot Snapshot() => new(
        "0af7651916cd43dd8448eb211c80319c",
        "b7ad6b7169203331",
        null,
        "outbox.publish",
        4,
        1_700_000_000_000_000_000,
        1_700_000_000_100_000_000,
        new Dictionary<string, string> { ["messaging.system"] = "yuktira.outbox" },
        0,
        null);

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly Queue<HttpStatusCode> _responses;

        public ScriptedHandler(params HttpStatusCode[] responses) => _responses = new(responses);

        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Calls++;
            var status = _responses.Count > 0 ? _responses.Dequeue() : HttpStatusCode.OK;
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }
}
