using System.Diagnostics;
using System.Text.RegularExpressions;

namespace YuktiraERP.Infrastructure.Telemetry;

/// <summary>
/// Built-in OpenTelemetry-compatible tracing surface. Uses System.Diagnostics.ActivitySource so
/// W3C trace-context propagates across API -> outbox -> worker without adding a third-party SDK.
/// <see cref="OtlpTraceExporter"/> subscribes to <see cref="SourceName"/> and POSTs OTLP/HTTP JSON
/// when configured; instrumentation and trace continuity do not depend on the exporter.
/// </summary>
public static class EnterpriseTelemetry
{
    public const string SourceName = "YuktiraERP";

    public static readonly ActivitySource Source = new(SourceName, "1.0.0");

    static EnterpriseTelemetry()
    {
        Activity.DefaultIdFormat = ActivityIdFormat.W3C;
    }

    public static string? CurrentTraceParent => Activity.Current?.Id;

    public static Activity? StartOutboxPublish(string messageId, string eventType, string? tenantId)
    {
        var activity = Source.StartActivity("outbox.publish", ActivityKind.Producer);
        if (activity == null) return null;
        activity.SetTag("messaging.system", "yuktira.outbox");
        activity.SetTag("messaging.operation", "publish");
        activity.SetTag("messaging.message.id", Truncate(messageId, 64));
        activity.SetTag("messaging.event.type", Truncate(eventType, 160));
        if (!string.IsNullOrEmpty(tenantId))
            activity.SetTag("tenant.id", tenantId);
        return activity;
    }

    public static Activity? StartOutboxEnqueue(string eventType, string aggregateId)
    {
        var activity = Source.StartActivity("outbox.enqueue", ActivityKind.Internal);
        if (activity == null) return null;
        activity.SetTag("messaging.system", "yuktira.outbox");
        activity.SetTag("messaging.operation", "enqueue");
        activity.SetTag("messaging.event.type", Truncate(eventType, 160));
        activity.SetTag("messaging.aggregate.id", Truncate(aggregateId, 64));
        return activity;
    }

    public static string Truncate(string? value, int max)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.Length <= max ? value : value[..max];
    }
}

/// <summary>
/// Central redaction used before any value becomes a span attribute or log field. Prevents secrets
/// and direct identifiers from leaving the process through telemetry.
/// </summary>
public static class TelemetryRedaction
{
    private static readonly string[] SensitiveKeys =
    {
        "password", "secret", "token", "authorization", "api-key", "apikey", "credential",
        "nationalid", "national_id", "iban", "account", "card", "cvv", "pin", "ssn"
    };

    private static readonly Regex JwtPattern = new(
        @"^[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+$", RegexOptions.Compiled);

    private static readonly Regex EmailPattern = new(
        @"^(?<first>.)[^@]*(?<domain>@.+)$", RegexOptions.Compiled);

    public static bool ShouldRedact(string key)
    {
        var k = key.Replace("-", "").Replace("_", "").ToLowerInvariant();
        return SensitiveKeys.Any(s => k.Contains(s.Replace("-", "").Replace("_", ""), StringComparison.Ordinal));
    }

    public static string Redact(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (JwtPattern.IsMatch(value)) return "[redacted-jwt]";
        var email = EmailPattern.Match(value);
        if (email.Success) return $"{email.Groups["first"].Value}***{email.Groups["domain"].Value}";
        return value.Length <= 4 ? "[redacted]" : "[redacted]";
    }

    public static string ForTelemetry(string key, string? value)
        => ShouldRedact(key) ? Redact(value) : EnterpriseTelemetry.Truncate(value, 256);
}
