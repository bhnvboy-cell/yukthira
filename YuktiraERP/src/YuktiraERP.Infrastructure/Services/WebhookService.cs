using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class WebhookService : IWebhookService
{
    private readonly YuktiraDbContext _db;
    private readonly HttpClient _http;

    private static readonly string[] _supportedEvents = new[]
    {
        "document.created", "document.updated", "document.deleted",
        "approval.submitted", "approval.approved", "approval.rejected",
        "workflow.started", "workflow.completed", "workflow.step",
        "qc.result.recorded", "qc.specification.violated",
        "grn.created", "grn.verified",
        "po.created", "po.approved", "po.received",
        "so.created", "so.confirmed", "so.shipped",
        "order.created", "order.updated", "order.shipped",
        "notification.sent", "integration.sync.completed"
    };

    public WebhookService(YuktiraDbContext db, HttpClient http) { _db = db; _http = http; }

    public async Task DispatchAsync(Guid tenantId, string eventType, string entityType, string entityId, object? payload = null)
    {
        var hooks = await _db.Webhooks
            .Where(w => w.TenantId == tenantId && w.EventType == eventType && w.IsActive)
            .ToListAsync();

        foreach (var hook in hooks)
            await DispatchSingleAsync(hook, eventType, entityType, entityId, payload);

        if (hooks.Count > 0) await _db.SaveChangesAsync();
    }

    private async Task DispatchSingleAsync(WebhookEntity hook, string eventType, string entityType, string entityId, object? payload)
    {
        var envelope = new
        {
            event_type = eventType,
            tenant_id = hook.TenantId.ToString(),
            entity_type = entityType,
            entity_id = entityId,
            data = payload,
            timestamp = DateTime.UtcNow
        };
        var json = JsonSerializer.Serialize(envelope);
        var content = new StringContent(json, Encoding.UTF8, "application/json");
        ApplySignatureHeaders(content, hook.SecretKey, json);

        try
        {
            var resp = await _http.PostAsync(hook.TargetUrl, content);
            hook.LastTriggeredAt = DateTime.UtcNow;
            _db.WebhookDeliveryLogs.Add(new WebhookDeliveryLogEntity
            {
                TenantId = hook.TenantId, WebhookId = hook.Id, EventType = eventType,
                TargetUrl = hook.TargetUrl, StatusCode = (int)resp.StatusCode,
                IsSuccess = resp.IsSuccessStatusCode, AttemptedAt = DateTime.UtcNow
            });
        }
        catch (Exception ex)
        {
            _db.WebhookDeliveryLogs.Add(new WebhookDeliveryLogEntity
            {
                TenantId = hook.TenantId, WebhookId = hook.Id, EventType = eventType,
                TargetUrl = hook.TargetUrl, StatusCode = 0, IsSuccess = false,
                ErrorMessage = ex.Message, AttemptedAt = DateTime.UtcNow
            });
        }
    }

    public async Task<List<WebhookDeliveryLogDto>> GetDeliveryLogsAsync(Guid tenantId, Guid webhookId, int page = 1, int pageSize = 20)
    {
        return await _db.WebhookDeliveryLogs
            .Where(l => l.TenantId == tenantId && l.WebhookId == webhookId)
            .OrderByDescending(l => l.AttemptedAt)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(l => new WebhookDeliveryLogDto
            {
                Id = l.Id, WebhookId = l.WebhookId, EventType = l.EventType,
                TargetUrl = l.TargetUrl, StatusCode = l.StatusCode,
                IsSuccess = l.IsSuccess, ErrorMessage = l.ErrorMessage, AttemptedAt = l.AttemptedAt
            }).ToListAsync();
    }

    public async Task<bool> RetryDeliveryAsync(Guid tenantId, Guid logId)
    {
        var log = await _db.WebhookDeliveryLogs.FirstOrDefaultAsync(l => l.Id == logId && l.TenantId == tenantId);
        if (log == null) return false;

        var hook = await _db.Webhooks.FirstOrDefaultAsync(w => w.Id == log.WebhookId && w.TenantId == tenantId && w.IsActive);
        if (hook == null) return false;

        await DispatchSingleAsync(hook, log.EventType, "", "", null);
        await _db.SaveChangesAsync();
        return true;
    }

    public Task<List<string>> GetSupportedEventTypesAsync() => Task.FromResult(_supportedEvents.ToList());

    public static void ApplySignatureHeaders(HttpContent content, string secretKey, string payload, DateTimeOffset? now = null)
    {
        if (string.IsNullOrEmpty(secretKey))
            return;

        var ts = (now ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds().ToString();
        var sig = ComputeSignature(secretKey, ts, payload);
        content.Headers.Add("X-Yuktira-Timestamp", ts);
        content.Headers.Add("X-Yuktira-Signature", sig);
    }

    public static string ComputeSignature(string secretKey, string timestamp, string payload)
    {
        var keyBytes = Encoding.UTF8.GetBytes(secretKey);
        var msgBytes = Encoding.UTF8.GetBytes($"{timestamp}.{payload}");
        var hash = HMACSHA256.HashData(keyBytes, msgBytes);
        return $"sha256={Convert.ToHexString(hash).ToLowerInvariant()}";
    }

    public static bool VerifySignature(
        string secretKey,
        string timestamp,
        string payload,
        string signatureHeader,
        int replayWindowSeconds = 300,
        DateTimeOffset? now = null)
    {
        if (string.IsNullOrEmpty(secretKey) || string.IsNullOrWhiteSpace(timestamp) || string.IsNullOrWhiteSpace(signatureHeader))
            return false;

        if (!long.TryParse(timestamp, out var unixSeconds))
            return false;

        var current = now ?? DateTimeOffset.UtcNow;
        if (Math.Abs(current.ToUnixTimeSeconds() - unixSeconds) > replayWindowSeconds)
            return false;

        var expected = ComputeSignature(secretKey, timestamp, payload);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(signatureHeader.Trim()));
    }
}
