using System.ComponentModel.DataAnnotations;

namespace YuktiraERP.Infrastructure.Data.Entities;

public class ProductCostEstimateEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string MaterialCode { get; set; } = "";
    [MaxLength(20)] public string CostingVariant { get; set; } = "STD"; // STD, PLAN, ACTUAL
    public decimal MaterialCost { get; set; }
    public decimal LaborAndOverheadCost { get; set; }
    public decimal CoProductCredit { get; set; }
    public decimal StandardTotalCost { get; set; }
    public decimal ActualTotalCost { get; set; }
    public decimal PriceVariance { get; set; }
    public decimal UsageVariance { get; set; }
    public decimal LotSizeVariance { get; set; }
    public decimal ScrapVariance { get; set; }
    public decimal WipAmount { get; set; }
    public bool IsSettled { get; set; }
}

public class VariantClassEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string ClassCode { get; set; } = "";
    [MaxLength(150)] public string ClassName { get; set; } = "";
    public string CharacteristicsJson { get; set; } = "{}";
    public string DependenciesJson { get; set; } = "[]";
    public decimal BasePrice { get; set; }
    public decimal OptionSurcharge { get; set; }
}

public class EngineeringChangeOrderEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string ChangeNumber { get; set; } = "";
    [MaxLength(30)] public string Stage { get; set; } = "ECR_Draft"; // ECR_Draft, ECO_Approved, Released
    [MaxLength(60)] public string TargetMaterialCode { get; set; } = "";
    [MaxLength(40)] public string BomVersion { get; set; } = "V1";
    [MaxLength(40)] public string RoutingVersion { get; set; } = "R1";
    public DateTime EffectivityDate { get; set; }
    [MaxLength(300)] public string Description { get; set; } = "";
    [MaxLength(500)] public string AttachmentUrl { get; set; } = "";
}

public class KanbanControlCycleEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string CycleCode { get; set; } = "";
    [MaxLength(60)] public string MaterialCode { get; set; } = "";
    [MaxLength(60)] public string SupplyArea { get; set; } = "";
    public int NumberOfCards { get; set; } = 3;
    public decimal QuantityPerContainer { get; set; }
    [MaxLength(30)] public string SignalStatus { get; set; } = "Full"; // Empty, InTransit, Full
    public DateTime? LastTriggeredAt { get; set; }
}

public class SerializationEpcisEventEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string GtinOrMaterial { get; set; } = "";
    [MaxLength(80)] public string SerialNumber { get; set; } = "";
    [MaxLength(60)] public string BatchNumber { get; set; } = "";
    [MaxLength(30)] public string SsccCode { get; set; } = "";
    [MaxLength(40)] public string EventType { get; set; } = "ObjectEvent"; // ObjectEvent, AggregationEvent
    [MaxLength(60)] public string BizStep { get; set; } = "commissioning"; // commissioning, packing, shipping, receiving
    [MaxLength(60)] public string Disposition { get; set; } = "active";
    public string Epcis2JsonLd { get; set; } = "{}";
    public DateTime EventTimeUtc { get; set; } = DateTime.UtcNow;
}

public class FreightOrderEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string ShipmentNumber { get; set; } = "";
    [MaxLength(60)] public string CarrierCode { get; set; } = "";
    [MaxLength(100)] public string RouteName { get; set; } = "";
    [MaxLength(100)] public string Origin { get; set; } = "";
    [MaxLength(100)] public string Destination { get; set; } = "";
    public decimal FreightCost { get; set; }
    [MaxLength(40)] public string TrackingStatus { get; set; } = "Planned"; // Planned, InTransit, Delivered
    public bool IsSettled { get; set; }
}

public class DemandPlanEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(40)] public string ScenarioName { get; set; } = "BASE";
    [MaxLength(60)] public string MaterialCode { get; set; } = "";
    [MaxLength(10)] public string Period { get; set; } = "2026-12";
    public decimal StatisticalBaselineQty { get; set; }
    public decimal ManualOverrideQty { get; set; }
    public decimal ConsensusQty { get; set; }
    public decimal RequiredCapacityHours { get; set; }
    public bool IsPublishedToMrp { get; set; }
}

public class MesOutboxSyncEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(120)] public string IdempotencyKey { get; set; } = "";
    [MaxLength(40)] public string EventType { get; set; } = "CONFIRMATION"; // CONFIRMATION, GOODS_MOVEMENT, QUALITY_RESULT, GENEALOGY
    [MaxLength(60)] public string ReferenceNumber { get; set; } = "";
    public string PayloadJson { get; set; } = "{}";
    [MaxLength(30)] public string Status { get; set; } = "Processed";
    public DateTime ProcessedAtUtc { get; set; } = DateTime.UtcNow;
}
