using System.ComponentModel.DataAnnotations;

namespace YuktiraERP.Infrastructure.Data.Entities;

public class CustomEntityFieldEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(80)] public string TargetEntity { get; set; } = "SalesOrder";
    [MaxLength(80)] public string FieldName { get; set; } = "";
    [MaxLength(120)] public string FieldLabel { get; set; } = "";
    [MaxLength(20)] public string DataType { get; set; } = "TEXT"; // TEXT, NUMBER, DATE, BOOLEAN
    [MaxLength(300)] public string ValidationRegex { get; set; } = "";
    [MaxLength(300)] public string DerivationFormula { get; set; } = "";
    public bool IsRequired { get; set; }
    public bool IsActive { get; set; } = true;
}

public class CustomFieldValueEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(80)] public string TargetEntity { get; set; } = "";
    public Guid RecordId { get; set; }
    [MaxLength(80)] public string FieldName { get; set; } = "";
    public string Value { get; set; } = "";
}

public class IntegrationConnectorConfigEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string ConnectorCode { get; set; } = ""; // SFTP, STRIPE, SHOPIFY, etc.
    [MaxLength(120)] public string DisplayName { get; set; } = "";
    [MaxLength(40)] public string Category { get; set; } = "ERP"; // TRANSPORT, PAYMENT, ECOMMERCE, COLLAB, BROKER
    public string EncryptedCredentialsJson { get; set; } = "";
    public string MappingJson { get; set; } = "{}";
    public bool IsEnabled { get; set; } = true;
    public int DeadLetterCount { get; set; }
    public DateTime? LastSyncAtUtc { get; set; }
}

public class OutboundEventSubscriptionEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(100)] public string EventType { get; set; } = "sales.order.created";
    [MaxLength(30)] public string TransportType { get; set; } = "WEBHOOK"; // WEBHOOK, RABBITMQ, KAFKA
    [MaxLength(500)] public string EndpointOrTopic { get; set; } = "";
    [MaxLength(80)] public string OrderingKeyField { get; set; } = "TenantId";
    public bool IsActive { get; set; } = true;
}

public class TenantTranslationOverrideEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(10)] public string LanguageCode { get; set; } = "en"; // en, ar, hi, ml, de, es
    [MaxLength(150)] public string ResourceKey { get; set; } = "";
    public string TranslatedValue { get; set; } = "";
    public bool IsRtl { get; set; }
}
