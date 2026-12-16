using System.ComponentModel.DataAnnotations;

namespace YuktiraERP.Infrastructure.Data.Entities;

// Wave 2 depth: dynamic schema versioning and migrations
public class CustomSchemaVersionEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(80)] public string TargetEntity { get; set; } = "";
    public int Version { get; set; } = 1;
    public string SchemaJson { get; set; } = "{}";
    [MaxLength(30)] public string Status { get; set; } = "Published"; // Draft, Published, Migrating
    [MaxLength(100)] public string PublishedBy { get; set; } = "";
    public DateTime PublishedAtUtc { get; set; } = DateTime.UtcNow;
}

public class CustomSchemaMigrationEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(80)] public string TargetEntity { get; set; } = "";
    public int FromVersion { get; set; }
    public int ToVersion { get; set; }
    [MaxLength(200)] public string Description { get; set; } = "";
    public string TransformJson { get; set; } = "{}";
    [MaxLength(30)] public string Status { get; set; } = "Pending"; // Pending, Applied, Failed
    public DateTime? AppliedAtUtc { get; set; }
    public int RowsAffected { get; set; }
}

// Wave 2 depth: outbound connector SSRF/DNS/quota/DLQ
public class ConnectorOutboundAttemptEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string ConnectorCode { get; set; } = "";
    [MaxLength(500)] public string Destination { get; set; } = "";
    [MaxLength(60)] public string ResolvedIp { get; set; } = "";
    [MaxLength(30)] public string Status { get; set; } = "Pending"; // Validated, Sent, Failed, Blocked, QuotaExceeded
    public int AttemptCount { get; set; }
    [MaxLength(60)] public string ErrorCode { get; set; } = "";
    [MaxLength(300)] public string ErrorMessage { get; set; } = "";
    public DateTime? NextRetryAtUtc { get; set; }
}

public class ConnectorDeadLetterEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string ConnectorCode { get; set; } = "";
    [MaxLength(500)] public string Destination { get; set; } = "";
    public string Payload { get; set; } = "";
    [MaxLength(300)] public string ErrorMessage { get; set; } = "";
    [MaxLength(30)] public string Status { get; set; } = "DeadLettered"; // DeadLettered, Replayed, Discarded
    public int ReplayCount { get; set; }
    public DateTime? ReplayedAtUtc { get; set; }
}

// Wave 2 depth: offline mobile conflict resolution and push opt-out
public class MobileDeviceRegistrationEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(100)] public string DeviceId { get; set; } = "";
    [MaxLength(100)] public string UserId { get; set; } = "";
    [MaxLength(20)] public string Platform { get; set; } = "ANDROID";
    [MaxLength(300)] public string PushToken { get; set; } = "";
    public bool PushOptOut { get; set; }
    public DateTime LastSeenAtUtc { get; set; } = DateTime.UtcNow;
}

public class OfflineSyncConflictEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(100)] public string DeviceId { get; set; } = "";
    [MaxLength(80)] public string EntityType { get; set; } = "";
    public Guid RecordId { get; set; }
    public int ClientVersion { get; set; }
    public int ServerVersion { get; set; }
    public string ClientPayloadJson { get; set; } = "{}";
    public string ServerPayloadJson { get; set; } = "{}";
    [MaxLength(30)] public string ResolutionStrategy { get; set; } = "ServerWins"; // ServerWins, ClientWins, LastWriteWins, Merge
    [MaxLength(30)] public string Status { get; set; } = "Open"; // Open, Resolved
    [MaxLength(100)] public string ResolvedBy { get; set; } = "";
    public DateTime? ResolvedAtUtc { get; set; }
}
