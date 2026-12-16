using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Api.Controllers;

[ApiController]
[Authorize(Policy = "PowerUserOrAbove")]
[Route("api/v1/platform")]
public class PlatformIntegrationDepthController : ControllerBase
{
    private readonly YuktiraDbContext _db;
    private readonly IPhase8PlatformService _svc;

    public PlatformIntegrationDepthController(YuktiraDbContext db, IPhase8PlatformService svc)
    {
        _db = db;
        _svc = svc;
    }

    private Guid GetTenantId()
    {
        var claim = User.FindFirst("tenant_id")?.Value ?? User.FindFirst("TenantId")?.Value;
        return Guid.TryParse(claim, out var g) ? g : Guid.Parse("00000000-0000-0000-0000-000000000001");
    }

    // 1. Key-User Extensibility (Custom Fields & Values)
    public record DefineFieldRequest(string TargetEntity, string FieldName, string FieldLabel, string DataType = "TEXT", string ValidationRegex = "", string DerivationFormula = "", bool IsRequired = false);

    [HttpPost("extensibility/fields")]
    public async Task<IActionResult> DefineCustomField([FromBody] DefineFieldRequest req, CancellationToken ct)
    {
        var def = new CustomEntityFieldEntity
        {
            TenantId = GetTenantId(),
            TargetEntity = req.TargetEntity,
            FieldName = req.FieldName,
            FieldLabel = req.FieldLabel,
            DataType = req.DataType.ToUpperInvariant(),
            ValidationRegex = req.ValidationRegex,
            DerivationFormula = req.DerivationFormula,
            IsRequired = req.IsRequired
        };
        _db.CustomEntityFields.Add(def);
        await _db.SaveChangesAsync(ct);
        return Ok(def);
    }

    public record SetCustomValueRequest(string TargetEntity, Guid RecordId, string FieldName, string Value);

    [HttpPost("extensibility/values")]
    public async Task<IActionResult> SetCustomFieldValue([FromBody] SetCustomValueRequest req, CancellationToken ct)
        => Ok(await _svc.SetCustomFieldValueAsync(GetTenantId(), req.TargetEntity, req.RecordId, req.FieldName, req.Value, ct));

    // 2. Integration Hub Catalog & Credentials Vault
    [HttpGet("connectors/catalog")]
    public IActionResult GetConnectorCatalog() => Ok(_svc.GetBuiltInConnectorCatalog());

    public record UpsertConnectorRequest(string ConnectorCode, string DisplayName, string Category, string RawCredentialsJson, string MappingJson = "{}");

    [HttpPost("connectors")]
    public async Task<IActionResult> UpsertConnector([FromBody] UpsertConnectorRequest req, CancellationToken ct)
    {
        var cfg = await _svc.UpsertConnectorAsync(GetTenantId(), req.ConnectorCode, req.DisplayName, req.Category, req.RawCredentialsJson, req.MappingJson, ct);
        return Ok(new { cfg.Id, cfg.ConnectorCode, cfg.DisplayName, cfg.Category, cfg.IsEnabled });
    }

    // 3. EDI AS2 MDN, AS4 Envelope & 997/CONTRL Dashboard
    public record As2MdnRequest(string OriginalMessageId, string RawPayload);

    [HttpPost("edi/as2/mdn")]
    public IActionResult GenerateAs2Mdn([FromBody] As2MdnRequest req)
    {
        var (mic, mdn) = _svc.BuildAs2MdnReceipt(req.OriginalMessageId, req.RawPayload);
        return Ok(new { micSha256 = mic, mdnReceipt = mdn });
    }

    public record As4EnvelopeRequest(string MessageId, string Service, string Action, string PayloadXml);

    [HttpPost("edi/as4/envelope")]
    public IActionResult BuildAs4Envelope([FromBody] As4EnvelopeRequest req)
        => Content(_svc.BuildAs4Ebms3Envelope(req.MessageId, req.Service, req.Action, req.PayloadXml), "application/soap+xml");

    [HttpGet("edi/reconciliation")]
    public async Task<IActionResult> EdiAckReconciliation(CancellationToken ct)
    {
        var tenantId = GetTenantId();
        var summary = await _db.EdiAcknowledgmentLogs.AsNoTracking()
            .Where(a => a.TenantId == tenantId)
            .GroupBy(a => a.AckCode)
            .Select(g => new { ackCode = g.Key, count = g.Count() })
            .ToListAsync(ct);
        return Ok(new { tenantId, summary });
    }

    // 4. AsyncAPI 3.0 Event Catalog & Outbound Subscriptions
    [AllowAnonymous]
    [HttpGet("asyncapi.json")]
    public IActionResult GetAsyncApi() => Content(_svc.BuildAsyncApi30Json(Request.Host.Value ?? "localhost:5000"), "application/json");

    public record CreateSubscriptionRequest(string EventType, string TransportType, string EndpointOrTopic, string OrderingKeyField = "TenantId");

    [HttpPost("events/subscriptions")]
    public async Task<IActionResult> CreateEventSubscription([FromBody] CreateSubscriptionRequest req, CancellationToken ct)
    {
        var sub = new OutboundEventSubscriptionEntity
        {
            TenantId = GetTenantId(),
            EventType = req.EventType,
            TransportType = req.TransportType.ToUpperInvariant(),
            EndpointOrTopic = req.EndpointOrTopic,
            OrderingKeyField = req.OrderingKeyField
        };
        _db.OutboundEventSubscriptions.Add(sub);
        await _db.SaveChangesAsync(ct);
        return Ok(sub);
    }

    // 5. Localization (6 Languages, RTL, Hijri Calendar, Country COA Templates)
    [HttpGet("i18n/hijri")]
    public IActionResult ConvertToHijri([FromQuery] DateTime? date)
    {
        var g = date ?? DateTime.UtcNow;
        return Ok(new { gregorian = g.ToString("yyyy-MM-dd"), hijriUmAlQura = _svc.ConvertGregorianToHijri(g) });
    }

    [HttpGet("i18n/coa-template/{countryCode}")]
    public IActionResult GetCoaTemplate(string countryCode)
    {
        var rows = _svc.GetCountryCoaTemplate(countryCode)
            .Select(x => new { x.AccountCode, x.AccountName, x.Type });
        return Ok(new { countryCode = countryCode.ToUpperInvariant(), accounts = rows });
    }

    // ── Wave 2 depth: custom schema versioning and migrations ────────────
    public record PublishSchemaRequest(string TargetEntity, string SchemaJson, string PublishedBy = "system");

    [HttpPost("custom-schema/versions")]
    public async Task<IActionResult> PublishSchemaVersion([FromBody] PublishSchemaRequest req, CancellationToken ct)
        => Ok(await _svc.PublishCustomSchemaVersionAsync(GetTenantId(), req.TargetEntity, req.SchemaJson, req.PublishedBy, ct));

    [HttpGet("custom-schema/{targetEntity}/version")]
    public async Task<IActionResult> GetSchemaVersion(string targetEntity, CancellationToken ct)
        => Ok(await _svc.GetCustomSchemaVersionAsync(GetTenantId(), targetEntity, ct));

    public record MigrateSchemaRequest(string TargetEntity, int FromVersion, int ToVersion, string TransformJson = "{}");

    [HttpPost("custom-schema/migrations")]
    public async Task<IActionResult> MigrateSchema([FromBody] MigrateSchemaRequest req, CancellationToken ct)
        => Ok(await _svc.MigrateCustomSchemaAsync(GetTenantId(), req.TargetEntity, req.FromVersion, req.ToVersion, req.TransformJson, ct));

    // ── Wave 2 depth: outbound connector SSRF / quota / DLQ ──────────────
    public record OutboundValidationRequest(string ConnectorCode, string Destination, string Payload = "");

    [HttpPost("connectors/outbound/validate")]
    public async Task<IActionResult> ValidateOutbound([FromBody] OutboundValidationRequest req, CancellationToken ct)
        => Ok(await _svc.ValidateAndRecordOutboundAsync(GetTenantId(), req.ConnectorCode, req.Destination, req.Payload, ct));

    public record ConnectorFailureRequest(string ErrorCode, string ErrorMessage, int MaxAttempts = 3);

    [HttpPost("connectors/outbound/{attemptId:guid}/failure")]
    public async Task<IActionResult> RecordConnectorFailure(Guid attemptId, [FromBody] ConnectorFailureRequest req, CancellationToken ct)
        => Ok(await _svc.RecordConnectorFailureAsync(GetTenantId(), attemptId, req.ErrorCode, req.ErrorMessage, req.MaxAttempts, ct));

    [HttpPost("connectors/dlq/{deadLetterId:guid}/replay")]
    public async Task<IActionResult> ReplayDeadLetter(Guid deadLetterId, CancellationToken ct)
        => Ok(await _svc.ReplayConnectorDlqAsync(GetTenantId(), deadLetterId, ct));

    // ── Wave 2 depth: mobile offline and push opt-out ────────────────────
    public record RegisterDeviceRequest(string DeviceId, string UserId, string Platform, string PushToken = "");

    [HttpPost("mobile/devices")]
    public async Task<IActionResult> RegisterDevice([FromBody] RegisterDeviceRequest req, CancellationToken ct)
        => Ok(await _svc.RegisterMobileDeviceAsync(GetTenantId(), req.DeviceId, req.UserId, req.Platform, req.PushToken, ct));

    [HttpPost("mobile/devices/{deviceId}/push-opt-out")]
    public async Task<IActionResult> SetPushOptOut(string deviceId, [FromQuery] bool optOut, CancellationToken ct = default)
        => Ok(await _svc.SetPushOptOutAsync(GetTenantId(), deviceId, optOut, ct));

    public record OfflineConflictRequest(string DeviceId, string EntityType, Guid RecordId,
        int ClientVersion, int ServerVersion, string ClientPayloadJson = "{}", string ServerPayloadJson = "{}",
        string ResolutionStrategy = "ServerWins");

    [HttpPost("mobile/conflicts")]
    public async Task<IActionResult> RegisterOfflineConflict([FromBody] OfflineConflictRequest req, CancellationToken ct)
        => Ok(await _svc.RegisterOfflineConflictAsync(GetTenantId(), req.DeviceId, req.EntityType, req.RecordId,
            req.ClientVersion, req.ServerVersion, req.ClientPayloadJson, req.ServerPayloadJson, req.ResolutionStrategy, ct));

    [HttpPost("mobile/conflicts/{conflictId:guid}/resolve")]
    public async Task<IActionResult> ResolveOfflineConflict(Guid conflictId, [FromQuery] string strategy,
        [FromQuery] string resolvedBy, CancellationToken ct = default)
        => Ok(await _svc.ResolveOfflineConflictAsync(GetTenantId(), conflictId, strategy, resolvedBy, ct));
}
