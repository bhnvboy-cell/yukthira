using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Security;

namespace YuktiraERP.Infrastructure.Services;

public record BuiltInConnectorInfo(string Code, string Name, string Category, string[] RequiredCredentialKeys);

public interface IPhase8PlatformService
{
    IReadOnlyList<BuiltInConnectorInfo> GetBuiltInConnectorCatalog();
    Task<IntegrationConnectorConfigEntity> UpsertConnectorAsync(Guid tenantId, string code, string displayName, string category, string rawCredentialsJson, string mappingJson, CancellationToken ct = default);
    Task<CustomFieldValueEntity> SetCustomFieldValueAsync(Guid tenantId, string targetEntity, Guid recordId, string fieldName, string value, CancellationToken ct = default);
    (string MicSha256, string MdnPayload) BuildAs2MdnReceipt(string originalMessageId, string rawPayload);
    string BuildAs4Ebms3Envelope(string messageId, string service, string action, string payloadXml);
    string BuildAsyncApi30Json(string serverHost);
    string ConvertGregorianToHijri(DateTime gregorianDate);
    IReadOnlyList<(string AccountCode, string AccountName, string Type)> GetCountryCoaTemplate(string countryCode);

    // Wave 2 depth: dynamic custom schema versioning and migrations
    Task<CustomSchemaVersionEntity> PublishCustomSchemaVersionAsync(Guid tenantId, string targetEntity,
        string schemaJson, string publishedBy, CancellationToken ct = default);
    Task<CustomSchemaMigrationEntity> MigrateCustomSchemaAsync(Guid tenantId, string targetEntity,
        int fromVersion, int toVersion, string transformJson, CancellationToken ct = default);
    Task<CustomSchemaVersionEntity> GetCustomSchemaVersionAsync(Guid tenantId, string targetEntity, CancellationToken ct = default);

    // Wave 2 depth: outbound connector SSRF/DNS/quota and DLQ
    Task<ConnectorOutboundAttemptEntity> ValidateAndRecordOutboundAsync(Guid tenantId, string connectorCode,
        string destination, string payload, CancellationToken ct = default);
    Task<ConnectorOutboundAttemptEntity> RecordConnectorFailureAsync(Guid tenantId, Guid attemptId,
        string errorCode, string errorMessage, int maxAttempts = 3, CancellationToken ct = default);
    Task<ConnectorDeadLetterEntity> ReplayConnectorDlqAsync(Guid tenantId, Guid deadLetterId, CancellationToken ct = default);

    // Wave 2 depth: offline mobile registration and conflict resolution
    Task<MobileDeviceRegistrationEntity> RegisterMobileDeviceAsync(Guid tenantId, string deviceId, string userId,
        string platform, string pushToken, CancellationToken ct = default);
    Task<MobileDeviceRegistrationEntity> SetPushOptOutAsync(Guid tenantId, string deviceId, bool optOut, CancellationToken ct = default);
    Task<OfflineSyncConflictEntity> RegisterOfflineConflictAsync(Guid tenantId, string deviceId, string entityType,
        Guid recordId, int clientVersion, int serverVersion, string clientPayloadJson, string serverPayloadJson,
        string resolutionStrategy = "ServerWins", CancellationToken ct = default);
    Task<OfflineSyncConflictEntity> ResolveOfflineConflictAsync(Guid tenantId, Guid conflictId,
        string resolutionStrategy, string resolvedBy, CancellationToken ct = default);
}

public class Phase8PlatformService : IPhase8PlatformService
{
    private readonly YuktiraDbContext _db;
    private readonly IEncryptionService _encryption;

    public Phase8PlatformService(YuktiraDbContext db, IEncryptionService encryption)
    {
        _db = db;
        _encryption = encryption;
    }

    public IReadOnlyList<BuiltInConnectorInfo> GetBuiltInConnectorCatalog() => new[]
    {
        new BuiltInConnectorInfo("SFTP", "SFTP File Exchange", "TRANSPORT", new[] { "Host", "Port", "Username", "PrivateKeyOrPassword" }),
        new BuiltInConnectorInfo("SMTP_IMAP", "SMTP / IMAP Email", "TRANSPORT", new[] { "Host", "Port", "Username", "Password" }),
        new BuiltInConnectorInfo("REST_ODATA", "Generic REST / OData v4", "TRANSPORT", new[] { "BaseUrl", "BearerOrApiKey" }),
        new BuiltInConnectorInfo("SOAP", "SOAP / XML Web Service", "TRANSPORT", new[] { "WsdlUrl", "Username", "Password" }),
        new BuiltInConnectorInfo("OPEN_BANKING", "Open Banking API", "PAYMENT", new[] { "ClientId", "ClientSecret", "BaseUrl" }),
        new BuiltInConnectorInfo("STRIPE", "Stripe Payments", "PAYMENT", new[] { "SecretKey", "WebhookSigningSecret" }),
        new BuiltInConnectorInfo("RAZORPAY", "Razorpay India", "PAYMENT", new[] { "KeyId", "KeySecret" }),
        new BuiltInConnectorInfo("TAP_HYPERPAY", "Tap / HyperPay GCC", "PAYMENT", new[] { "EntityId", "AccessToken" }),
        new BuiltInConnectorInfo("SHOPIFY", "Shopify E-Commerce", "ECOMMERCE", new[] { "ShopDomain", "AdminAccessToken" }),
        new BuiltInConnectorInfo("WOOCOMMERCE", "WooCommerce", "ECOMMERCE", new[] { "StoreUrl", "ConsumerKey", "ConsumerSecret" }),
        new BuiltInConnectorInfo("SALESFORCE", "Salesforce CRM", "CRM", new[] { "InstanceUrl", "ClientId", "ClientSecret" }),
        new BuiltInConnectorInfo("M365", "Microsoft 365 Graph", "COLLAB", new[] { "TenantId", "ClientId", "ClientSecret" }),
        new BuiltInConnectorInfo("GOOGLE_WORKSPACE", "Google Workspace", "COLLAB", new[] { "ServiceAccountJson" }),
        new BuiltInConnectorInfo("SLACK", "Slack Notifications", "COLLAB", new[] { "BotToken", "WebhookUrl" }),
        new BuiltInConnectorInfo("TEAMS", "Microsoft Teams", "COLLAB", new[] { "IncomingWebhookUrl" }),
        new BuiltInConnectorInfo("RABBITMQ", "RabbitMQ Event Broker", "BROKER", new[] { "AmqpUri", "Exchange" }),
        new BuiltInConnectorInfo("KAFKA", "Apache Kafka Event Broker", "BROKER", new[] { "BootstrapServers", "SaslUsername", "SaslPassword" })
    };

    public async Task<IntegrationConnectorConfigEntity> UpsertConnectorAsync(
        Guid tenantId, string code, string displayName, string category, string rawCredentialsJson, string mappingJson, CancellationToken ct = default)
    {
        var existing = await _db.IntegrationConnectorConfigs.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.ConnectorCode == code, ct);

        var encrypted = string.IsNullOrWhiteSpace(rawCredentialsJson)
            ? existing?.EncryptedCredentialsJson ?? ""
            : _encryption.Encrypt(rawCredentialsJson);

        if (existing == null)
        {
            existing = new IntegrationConnectorConfigEntity
            {
                TenantId = tenantId,
                ConnectorCode = code.ToUpperInvariant(),
                DisplayName = displayName,
                Category = category.ToUpperInvariant(),
                EncryptedCredentialsJson = encrypted,
                MappingJson = mappingJson,
                IsEnabled = true
            };
            _db.IntegrationConnectorConfigs.Add(existing);
        }
        else
        {
            existing.DisplayName = displayName;
            existing.Category = category.ToUpperInvariant();
            existing.EncryptedCredentialsJson = encrypted;
            existing.MappingJson = mappingJson;
        }

        await _db.SaveChangesAsync(ct);
        return existing;
    }

    public async Task<CustomFieldValueEntity> SetCustomFieldValueAsync(
        Guid tenantId, string targetEntity, Guid recordId, string fieldName, string value, CancellationToken ct = default)
    {
        var def = await _db.CustomEntityFields.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(f => f.TenantId == tenantId && f.TargetEntity == targetEntity && f.FieldName == fieldName && f.IsActive, ct)
            ?? throw new InvalidOperationException($"Custom field '{targetEntity}.{fieldName}' is not defined.");

        if (def.IsRequired && string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"Custom field '{def.FieldLabel}' is required.");

        if (!string.IsNullOrWhiteSpace(def.ValidationRegex) && !Regex.IsMatch(value, def.ValidationRegex))
            throw new InvalidOperationException($"Value '{value}' does not match validation pattern for '{def.FieldLabel}'.");

        var existing = await _db.CustomFieldValues.IgnoreQueryFilters()
            .FirstOrDefaultAsync(v => v.TenantId == tenantId && v.TargetEntity == targetEntity && v.RecordId == recordId && v.FieldName == fieldName, ct);

        if (existing == null)
        {
            existing = new CustomFieldValueEntity
            {
                TenantId = tenantId,
                TargetEntity = targetEntity,
                RecordId = recordId,
                FieldName = fieldName,
                Value = value
            };
            _db.CustomFieldValues.Add(existing);
        }
        else
        {
            existing.Value = value;
        }

        await _db.SaveChangesAsync(ct);
        return existing;
    }

    public (string MicSha256, string MdnPayload) BuildAs2MdnReceipt(string originalMessageId, string rawPayload)
    {
        var mic = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(rawPayload)));
        var mdn = $"Reporting-UA: YuktiraERP-AS2/3.2\r\nOriginal-Message-ID: {originalMessageId}\r\nDisposition: automatic-action/MDN-sent-automatically; processed\r\nReceived-Content-MIC: {mic}, sha-256\r\n";
        return (mic, mdn);
    }

    public string BuildAs4Ebms3Envelope(string messageId, string service, string action, string payloadXml)
    {
        return $@"<?xml version=""1.0"" encoding=""UTF-8""?>
<soap:Envelope xmlns:soap=""http://www.w3.org/2003/05/soap-envelope"" xmlns:eb=""http://docs.oasis-open.org/ebxml-msg/ebms/v3.0/ns/core/200704/"">
  <soap:Header>
    <eb:Messaging>
      <eb:UserMessage>
        <eb:MessageInfo><eb:Timestamp>{DateTime.UtcNow:O}</eb:Timestamp><eb:MessageId>{messageId}</eb:MessageId></eb:MessageInfo>
        <eb:CollaborationInfo><eb:Service>{service}</eb:Service><eb:Action>{action}</eb:Action></eb:CollaborationInfo>
      </eb:UserMessage>
    </eb:Messaging>
  </soap:Header>
  <soap:Body>{payloadXml}</soap:Body>
</soap:Envelope>";
    }

    public string BuildAsyncApi30Json(string serverHost)
    {
        var doc = new
        {
            asyncapi = "3.0.0",
            info = new { title = "YuktiraERP Event Catalog", version = "3.2.0" },
            servers = new { production = new { host = serverHost, protocol = "https" } },
            channels = new
            {
                salesOrderCreated = new { address = "sales.order.created" },
                goodsReceiptPosted = new { address = "inventory.goods_receipt.posted" },
                journalPosted = new { address = "finance.journal.posted" },
                ediAckReceived = new { address = "edi.acknowledgment.received" }
            }
        };
        return JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true });
    }

    public string ConvertGregorianToHijri(DateTime gregorianDate)
    {
        var hijri = new UmAlQuraCalendar();
        var year = hijri.GetYear(gregorianDate);
        var month = hijri.GetMonth(gregorianDate);
        var day = hijri.GetDayOfMonth(gregorianDate);
        return $"{year:0000}-{month:00}-{day:00}";
    }

    public IReadOnlyList<(string AccountCode, string AccountName, string Type)> GetCountryCoaTemplate(string countryCode)
        => YuktiraERP.Core.Domain.Finance.CountryTemplates.ChartOfAccounts(countryCode);

    public async Task<CustomSchemaVersionEntity> PublishCustomSchemaVersionAsync(
        Guid tenantId, string targetEntity, string schemaJson, string publishedBy, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(targetEntity))
            throw new InvalidOperationException("Target entity is required for a schema version.");

        try
        {
            using var _ = JsonDocument.Parse(string.IsNullOrWhiteSpace(schemaJson) ? "{}" : schemaJson);
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Schema JSON is invalid: {ex.Message}");
        }

        var currentVersion = await _db.CustomSchemaVersions.IgnoreQueryFilters()
            .Where(v => v.TenantId == tenantId && v.TargetEntity == targetEntity)
            .OrderByDescending(v => v.Version)
            .Select(v => (int?)v.Version)
            .FirstOrDefaultAsync(ct) ?? 0;

        var entity = new CustomSchemaVersionEntity
        {
            TenantId = tenantId,
            TargetEntity = targetEntity,
            Version = currentVersion + 1,
            SchemaJson = string.IsNullOrWhiteSpace(schemaJson) ? "{}" : schemaJson,
            Status = "Published",
            PublishedBy = publishedBy,
            PublishedAtUtc = DateTime.UtcNow
        };
        _db.CustomSchemaVersions.Add(entity);
        await _db.SaveChangesAsync(ct);
        return entity;
    }

    public async Task<CustomSchemaMigrationEntity> MigrateCustomSchemaAsync(
        Guid tenantId, string targetEntity, int fromVersion, int toVersion, string transformJson, CancellationToken ct = default)
    {
        if (toVersion <= fromVersion)
            throw new InvalidOperationException("Target schema version must be greater than the source version.");

        var versions = await _db.CustomSchemaVersions.IgnoreQueryFilters()
            .Where(v => v.TenantId == tenantId && v.TargetEntity == targetEntity
                        && (v.Version == fromVersion || v.Version == toVersion))
            .ToListAsync(ct);

        if (versions.All(v => v.Version != fromVersion))
            throw new InvalidOperationException($"Source schema version {fromVersion} for '{targetEntity}' not found.");
        if (versions.All(v => v.Version != toVersion))
            throw new InvalidOperationException($"Target schema version {toVersion} for '{targetEntity}' not found.");

        if (await _db.CustomSchemaMigrations.IgnoreQueryFilters()
                .AnyAsync(m => m.TenantId == tenantId && m.TargetEntity == targetEntity
                               && m.FromVersion == fromVersion && m.ToVersion == toVersion && m.Status == "Applied", ct))
            throw new InvalidOperationException($"Migration {fromVersion}->{toVersion} for '{targetEntity}' has already been applied.");

        var migration = new CustomSchemaMigrationEntity
        {
            TenantId = tenantId,
            TargetEntity = targetEntity,
            FromVersion = fromVersion,
            ToVersion = toVersion,
            Description = $"Schema migration {fromVersion} -> {toVersion}",
            TransformJson = string.IsNullOrWhiteSpace(transformJson) ? "{}" : transformJson,
            Status = "Applied",
            AppliedAtUtc = DateTime.UtcNow,
            RowsAffected = await _db.CustomFieldValues.IgnoreQueryFilters()
                .CountAsync(v => v.TenantId == tenantId && v.TargetEntity == targetEntity, ct)
        };
        _db.CustomSchemaMigrations.Add(migration);
        await _db.SaveChangesAsync(ct);
        return migration;
    }

    public async Task<CustomSchemaVersionEntity> GetCustomSchemaVersionAsync(Guid tenantId, string targetEntity, CancellationToken ct = default)
    {
        return await _db.CustomSchemaVersions.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.TenantId == tenantId && v.TargetEntity == targetEntity)
            .OrderByDescending(v => v.Version)
            .FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"No schema version published for '{targetEntity}'.");
    }

    private const int ConnectorQuotaPerMinute = 60;

    public async Task<ConnectorOutboundAttemptEntity> ValidateAndRecordOutboundAsync(
        Guid tenantId, string connectorCode, string destination, string payload, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var attempt = new ConnectorOutboundAttemptEntity
        {
            TenantId = tenantId,
            ConnectorCode = connectorCode.Trim().ToUpperInvariant(),
            Destination = destination,
            AttemptCount = 1
        };

        var (allowed, resolvedIp, reason) = await EvaluateDestinationAsync(destination);
        if (!allowed)
        {
            attempt.Status = "Blocked";
            attempt.ResolvedIp = resolvedIp;
            attempt.ErrorCode = "SSRF_BLOCKED";
            attempt.ErrorMessage = reason;
            _db.ConnectorOutboundAttempts.Add(attempt);
            await _db.SaveChangesAsync(ct);
            return attempt;
        }

        attempt.ResolvedIp = resolvedIp;

        var windowStart = now.AddMinutes(-1);
        var recentCount = await _db.ConnectorOutboundAttempts.IgnoreQueryFilters()
            .CountAsync(a => a.TenantId == tenantId && a.ConnectorCode == attempt.ConnectorCode
                             && a.CreatedAt >= windowStart && a.Status != "Blocked" && a.Status != "QuotaExceeded", ct);

        if (recentCount >= ConnectorQuotaPerMinute)
        {
            attempt.Status = "QuotaExceeded";
            attempt.ErrorCode = "QUOTA_EXCEEDED";
            attempt.ErrorMessage = $"Connector quota of {ConnectorQuotaPerMinute} requests/minute exceeded.";
            _db.ConnectorOutboundAttempts.Add(attempt);
            await _db.SaveChangesAsync(ct);
            return attempt;
        }

        attempt.Status = "Validated";
        _db.ConnectorOutboundAttempts.Add(attempt);
        await _db.SaveChangesAsync(ct);
        return attempt;
    }

    public async Task<ConnectorOutboundAttemptEntity> RecordConnectorFailureAsync(
        Guid tenantId, Guid attemptId, string errorCode, string errorMessage, int maxAttempts = 3, CancellationToken ct = default)
    {
        var attempt = await _db.ConnectorOutboundAttempts.IgnoreQueryFilters()
            .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.Id == attemptId, ct)
            ?? throw new InvalidOperationException("Connector outbound attempt not found.");

        attempt.AttemptCount++;
        attempt.Status = "Failed";
        attempt.ErrorCode = errorCode;
        attempt.ErrorMessage = errorMessage;

        if (attempt.AttemptCount >= Math.Max(1, maxAttempts))
        {
            attempt.NextRetryAtUtc = null;
            _db.ConnectorDeadLetters.Add(new ConnectorDeadLetterEntity
            {
                TenantId = tenantId,
                ConnectorCode = attempt.ConnectorCode,
                Destination = attempt.Destination,
                Payload = string.Empty,
                ErrorMessage = errorMessage,
                Status = "DeadLettered",
                ReplayCount = 0
            });
        }
        else
        {
            var backoffSeconds = Math.Min(300, (int)Math.Pow(2, attempt.AttemptCount) * 5);
            attempt.NextRetryAtUtc = DateTime.UtcNow.AddSeconds(backoffSeconds);
        }

        await _db.SaveChangesAsync(ct);
        return attempt;
    }

    public async Task<ConnectorDeadLetterEntity> ReplayConnectorDlqAsync(Guid tenantId, Guid deadLetterId, CancellationToken ct = default)
    {
        var deadLetter = await _db.ConnectorDeadLetters.IgnoreQueryFilters()
            .FirstOrDefaultAsync(d => d.TenantId == tenantId && d.Id == deadLetterId, ct)
            ?? throw new InvalidOperationException("Connector dead-letter record not found.");

        if (!string.Equals(deadLetter.Status, "DeadLettered", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Dead-letter record cannot be replayed (status: {deadLetter.Status}).");

        deadLetter.Status = "Replayed";
        deadLetter.ReplayCount++;
        deadLetter.ReplayedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return deadLetter;
    }

    public async Task<MobileDeviceRegistrationEntity> RegisterMobileDeviceAsync(
        Guid tenantId, string deviceId, string userId, string platform, string pushToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
            throw new InvalidOperationException("Device id is required.");

        var device = await _db.MobileDeviceRegistrations.IgnoreQueryFilters()
            .FirstOrDefaultAsync(d => d.TenantId == tenantId && d.DeviceId == deviceId, ct);

        if (device == null)
        {
            device = new MobileDeviceRegistrationEntity
            {
                TenantId = tenantId,
                DeviceId = deviceId
            };
            _db.MobileDeviceRegistrations.Add(device);
        }

        device.UserId = userId;
        device.Platform = platform.Trim().ToUpperInvariant();
        device.PushToken = pushToken;
        device.LastSeenAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return device;
    }

    public async Task<MobileDeviceRegistrationEntity> SetPushOptOutAsync(Guid tenantId, string deviceId, bool optOut, CancellationToken ct = default)
    {
        var device = await _db.MobileDeviceRegistrations.IgnoreQueryFilters()
            .FirstOrDefaultAsync(d => d.TenantId == tenantId && d.DeviceId == deviceId, ct)
            ?? throw new InvalidOperationException("Mobile device is not registered.");

        device.PushOptOut = optOut;
        device.LastSeenAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return device;
    }

    public async Task<OfflineSyncConflictEntity> RegisterOfflineConflictAsync(
        Guid tenantId, string deviceId, string entityType, Guid recordId, int clientVersion, int serverVersion,
        string clientPayloadJson, string serverPayloadJson, string resolutionStrategy = "ServerWins", CancellationToken ct = default)
    {
        var conflict = new OfflineSyncConflictEntity
        {
            TenantId = tenantId,
            DeviceId = deviceId,
            EntityType = entityType,
            RecordId = recordId,
            ClientVersion = clientVersion,
            ServerVersion = serverVersion,
            ClientPayloadJson = string.IsNullOrWhiteSpace(clientPayloadJson) ? "{}" : clientPayloadJson,
            ServerPayloadJson = string.IsNullOrWhiteSpace(serverPayloadJson) ? "{}" : serverPayloadJson,
            ResolutionStrategy = resolutionStrategy
        };

        if (serverVersion >= clientVersion)
        {
            conflict.Status = "Resolved";
            conflict.ResolutionStrategy = "ServerWins";
            conflict.ResolvedBy = "auto";
            conflict.ResolvedAtUtc = DateTime.UtcNow;
        }
        else
        {
            conflict.Status = "Open";
        }

        _db.OfflineSyncConflicts.Add(conflict);
        await _db.SaveChangesAsync(ct);
        return conflict;
    }

    public async Task<OfflineSyncConflictEntity> ResolveOfflineConflictAsync(
        Guid tenantId, Guid conflictId, string resolutionStrategy, string resolvedBy, CancellationToken ct = default)
    {
        var conflict = await _db.OfflineSyncConflicts.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Id == conflictId, ct)
            ?? throw new InvalidOperationException("Offline sync conflict not found.");

        if (conflict.Status == "Resolved")
            return conflict;

        var strategy = resolutionStrategy.Trim();
        var allowed = new[] { "ServerWins", "ClientWins", "LastWriteWins", "Merge" };
        if (!allowed.Contains(strategy, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Unsupported conflict resolution strategy '{resolutionStrategy}'.");

        conflict.ResolutionStrategy = strategy;
        conflict.Status = "Resolved";
        conflict.ResolvedBy = resolvedBy;
        conflict.ResolvedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return conflict;
    }

    private static async Task<(bool IsAllowed, string ResolvedIp, string Reason)> EvaluateDestinationAsync(string destination)
    {
        if (!Uri.TryCreate(destination, UriKind.Absolute, out var uri))
            return (false, string.Empty, "Destination is not an absolute URI.");

        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            return (false, string.Empty, "Only HTTP and HTTPS destinations are permitted.");

        if (!string.IsNullOrEmpty(uri.UserInfo))
            return (false, string.Empty, "Userinfo embedded in the destination URI is not permitted.");

        IPAddress[] addresses;
        var host = uri.DnsSafeHost;
        if (IPAddress.TryParse(host, out var literal))
        {
            addresses = new[] { literal };
        }
        else
        {
            try
            {
                addresses = await Dns.GetHostAddressesAsync(host);
            }
            catch (Exception)
            {
                return (false, string.Empty, "DNS resolution failed for destination host.");
            }
        }

        if (addresses.Length == 0)
            return (false, string.Empty, "DNS returned no addresses for destination host.");

        foreach (var address in addresses)
            if (IsForbiddenAddress(address))
                return (false, address.ToString(), "Destination resolves to a loopback, private, or link-local address.");

        return (true, addresses[0].ToString(), string.Empty);
    }

    private static bool IsForbiddenAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (IPAddress.IsLoopback(address))
            return true;

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return b[0] == 0 || b[0] == 10 || b[0] == 127
                || (b[0] == 169 && b[1] == 254)
                || (b[0] == 172 && b[1] >= 16 && b[1] <= 31)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 100 && b[1] >= 64 && b[1] <= 127);
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.IsIPv6LinkLocal || address.IsIPv6SiteLocal)
                return true;
            var b = address.GetAddressBytes();
            if ((b[0] & 0xFE) == 0xFC)
                return true;
        }

        return false;
    }
}
