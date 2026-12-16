using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace YuktiraERP.Infrastructure.Telemetry;

public sealed record SpanSnapshot(
    string TraceId,
    string SpanId,
    string? ParentSpanId,
    string Name,
    int Kind,
    long StartUnixNano,
    long EndUnixNano,
    IReadOnlyDictionary<string, string> Attributes,
    int StatusCode,
    string? StatusMessage);

/// <summary>
/// Maps <see cref="Activity"/> instances to OTLP/HTTP JSON (the "open source" OTLP JSON encoding)
/// so tracing can be exported without the OpenTelemetry NuGet packages.
/// </summary>
public static class OtlpJsonMapper
{
    public const string ServiceName = "YuktiraERP";
    public const string ServiceVersion = "1.0.0";

    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static SpanSnapshot FromActivity(Activity activity)
    {
        var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var tag in activity.TagObjects)
        {
            var key = tag.Key;
            var value = Convert.ToString(tag.Value, CultureInfo.InvariantCulture) ?? string.Empty;
            attributes[key] = TelemetryRedaction.ForTelemetry(key, value);
        }

        var parent = activity.ParentSpanId == default ? null : activity.ParentSpanId.ToHexString();
        var statusCode = activity.Status switch
        {
            ActivityStatusCode.Error => 2,
            ActivityStatusCode.Ok => 1,
            _ => 0
        };

        return new SpanSnapshot(
            activity.TraceId.ToHexString(),
            activity.SpanId.ToHexString(),
            parent,
            activity.DisplayName,
            MapKind(activity.Kind),
            ToUnixNano(activity.StartTimeUtc),
            ToUnixNano(activity.StartTimeUtc + activity.Duration),
            attributes,
            statusCode,
            statusCode == 0 ? null : activity.StatusDescription);
    }

    public static string ToJson(
        IReadOnlyCollection<SpanSnapshot> spans,
        string serviceName = ServiceName,
        string serviceVersion = ServiceVersion)
    {
        var payload = new
        {
            resourceSpans = new[]
            {
                new
                {
                    resource = new
                    {
                        attributes = new object[]
                        {
                            new { key = "service.name", value = new { stringValue = serviceName } },
                            new { key = "service.version", value = new { stringValue = serviceVersion } }
                        }
                    },
                    scopeSpans = new[]
                    {
                        new
                        {
                            scope = new { name = EnterpriseTelemetry.SourceName, version = serviceVersion },
                            spans = spans.Select(s => new
                            {
                                traceId = s.TraceId,
                                spanId = s.SpanId,
                                parentSpanId = s.ParentSpanId,
                                name = s.Name,
                                kind = s.Kind,
                                startTimeUnixNano = s.StartUnixNano.ToString(CultureInfo.InvariantCulture),
                                endTimeUnixNano = s.EndUnixNano.ToString(CultureInfo.InvariantCulture),
                                attributes = s.Attributes
                                    .Select(a => new { key = a.Key, value = new { stringValue = a.Value } })
                                    .ToArray(),
                                status = new { code = s.StatusCode, message = s.StatusMessage }
                            }).ToArray()
                        }
                    }
                }
            }
        };

        return JsonSerializer.Serialize(payload, Options);
    }

    private static int MapKind(ActivityKind kind) => kind switch
    {
        ActivityKind.Internal => 1,
        ActivityKind.Server => 2,
        ActivityKind.Client => 3,
        ActivityKind.Producer => 4,
        ActivityKind.Consumer => 5,
        _ => 0
    };

    private static long ToUnixNano(DateTime utc)
        => (utc.ToUniversalTime().Ticks - DateTime.UnixEpoch.Ticks) * 100;
}

/// <summary>
/// Subscribes to <see cref="EnterpriseTelemetry.SourceName"/> and POSTs OTLP/HTTP JSON batches to
/// <c>{endpoint}/v1/traces</c>. Enabled only when <c>Telemetry:Otlp:Endpoint</c> is configured.
/// </summary>
public sealed class OtlpTraceExporter : BackgroundService
{
    private const int MaxAttempts = 3;

    private readonly string _endpoint;
    private readonly ILogger<OtlpTraceExporter> _logger;
    private readonly HttpClient _http;
    private readonly TimeSpan _retryBaseDelay;
    private readonly Channel<SpanSnapshot> _channel = Channel.CreateBounded<SpanSnapshot>(
        new BoundedChannelOptions(4096) { FullMode = BoundedChannelFullMode.DropOldest });
    private ActivityListener? _listener;

    public OtlpTraceExporter(
        string endpoint,
        ILogger<OtlpTraceExporter> logger,
        HttpMessageHandler? handler = null,
        TimeSpan? retryBaseDelay = null)
    {
        _endpoint = endpoint.TrimEnd('/');
        _logger = logger;
        _http = handler is null ? new HttpClient() : new HttpClient(handler, disposeHandler: false);
        _retryBaseDelay = retryBaseDelay ?? TimeSpan.FromMilliseconds(200);
    }

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        _listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == EnterpriseTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                if (activity.IsAllDataRequested)
                    _channel.Writer.TryWrite(OtlpJsonMapper.FromActivity(activity));
            }
        };
        ActivitySource.AddActivityListener(_listener);
        return base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var batch = new List<SpanSnapshot>(256);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var first = await _channel.Reader.ReadAsync(stoppingToken);
                batch.Clear();
                batch.Add(first);
                while (batch.Count < 256 && _channel.Reader.TryRead(out var next))
                    batch.Add(next);

                await ExportBatchAsync(batch, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "OTLP trace export failed; spans were dropped.");
            }
        }

        await DrainAsync();
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _channel.Writer.TryComplete();
        await base.StopAsync(cancellationToken);
        _listener?.Dispose();
        _http.Dispose();
    }

    internal async Task ExportBatchAsync(IReadOnlyCollection<SpanSnapshot> spans, CancellationToken ct)
    {
        if (spans.Count == 0) return;

        var json = OtlpJsonMapper.ToJson(spans);
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            try
            {
                using var content = new StringContent(json, Encoding.UTF8, "application/json");
                using var response = await _http.PostAsync($"{_endpoint}/v1/traces", content, ct);
                if (response.IsSuccessStatusCode) return;

                if (!IsTransient(response.StatusCode) || attempt == MaxAttempts)
                {
                    _logger.LogWarning(
                        "OTLP collector returned {StatusCode}; spans were dropped.",
                        (int)response.StatusCode);
                    return;
                }
            }
            catch (Exception ex) when (
                !ct.IsCancellationRequested &&
                (ex is HttpRequestException or TaskCanceledException))
            {
                if (attempt == MaxAttempts)
                {
                    _logger.LogWarning(
                        ex,
                        "OTLP trace export failed after {Attempts} attempts; spans were dropped.",
                        MaxAttempts);
                    return;
                }
            }

            var delay = TimeSpan.FromMilliseconds(
                _retryBaseDelay.TotalMilliseconds * Math.Pow(2, attempt - 1));
            _logger.LogWarning(
                "OTLP trace export attempt {Attempt} failed; retrying in {Delay} ms.",
                attempt,
                (int)delay.TotalMilliseconds);
            await Task.Delay(delay, ct);
        }
    }

    private async Task DrainAsync()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var batch = new List<SpanSnapshot>(256);
        try
        {
            while (_channel.Reader.TryRead(out var first))
            {
                batch.Clear();
                batch.Add(first);
                while (batch.Count < 256 && _channel.Reader.TryRead(out var next))
                    batch.Add(next);

                await ExportBatchAsync(batch, cts.Token);
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("OTLP trace drain timed out; pending spans were dropped.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "OTLP trace drain failed; pending spans were dropped.");
        }
    }

    private static bool IsTransient(HttpStatusCode status)
        => (int)status >= 500
           || status is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout;
}
