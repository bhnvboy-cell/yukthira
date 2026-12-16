using System.ComponentModel.DataAnnotations;

namespace YuktiraERP.Infrastructure.Data.Entities;

// Wave 2 depth: variant constraint resolver
public class VariantSelectionSnapshotEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string ClassCode { get; set; } = "";
    [MaxLength(60)] public string ProductCode { get; set; } = "";
    public string ConfigurationJson { get; set; } = "{}";
    public decimal ResolvedPrice { get; set; }
    public bool IsSatisfiable { get; set; } = true;
    [MaxLength(500)] public string ResolutionNotes { get; set; } = "";
}

// Wave 2 depth: ECM revision/effectivity and supersession
public class EngineeringChangeRevisionEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string ChangeNumber { get; set; } = "";
    [MaxLength(20)] public string Revision { get; set; } = "A";
    [MaxLength(60)] public string TargetMaterialCode { get; set; } = "";
    [MaxLength(40)] public string BomVersion { get; set; } = "V1";
    [MaxLength(40)] public string RoutingVersion { get; set; } = "R1";
    public DateTime EffectivityFrom { get; set; }
    public DateTime? EffectivityTo { get; set; }
    [MaxLength(60)] public string SupersededBy { get; set; } = "";
    [MaxLength(30)] public string Status { get; set; } = "Draft"; // Draft, Released, Superseded, Obsolete
    [MaxLength(100)] public string CreatedBy { get; set; } = "";
}

// Wave 2 depth: warehouse HU/LPN parent tree, cross-dock and kitting
public class WarehouseHandlingUnitEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string HuNumber { get; set; } = "";
    public Guid? ParentHuId { get; set; }
    [MaxLength(60)] public string MaterialCode { get; set; } = "";
    [MaxLength(60)] public string BatchNumber { get; set; } = "";
    public decimal Quantity { get; set; }
    [MaxLength(60)] public string LocationCode { get; set; } = "";
    [MaxLength(20)] public string HuType { get; set; } = "LPN"; // LPN, PALLET, CASE, KIT
    [MaxLength(30)] public string Status { get; set; } = "Active"; // Active, Shipped, Consumed
}

public class WarehouseTaskEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string TaskNumber { get; set; } = "";
    [MaxLength(30)] public string TaskType { get; set; } = "CROSS_DOCK"; // CROSS_DOCK, KITTING, RECEIVING, PUTAWAY
    [MaxLength(60)] public string SourceHuNumber { get; set; } = "";
    [MaxLength(60)] public string TargetHuNumber { get; set; } = "";
    [MaxLength(60)] public string MaterialCode { get; set; } = "";
    public decimal Quantity { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Open"; // Open, InProgress, Completed, Cancelled
    [MaxLength(100)] public string AssignedTo { get; set; } = "";
    public DateTime? CompletedAtUtc { get; set; }
}

// Wave 2 depth: full lot-recall traversal
public class RecallTraversalEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string RecallNumber { get; set; } = "";
    [MaxLength(60)] public string SourceBatchNumber { get; set; } = "";
    public string AffectedBatchesJson { get; set; } = "[]";
    public string AffectedLocationsJson { get; set; } = "[]";
    public int Depth { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Computed";
}

// Wave 2 depth: TMS load/rate/tender/dangerous-goods quarantine
public class TransportLoadEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string LoadNumber { get; set; } = "";
    [MaxLength(60)] public string CarrierCode { get; set; } = "";
    [MaxLength(20)] public string Mode { get; set; } = "ROAD";
    [MaxLength(100)] public string Origin { get; set; } = "";
    [MaxLength(100)] public string Destination { get; set; } = "";
    public decimal WeightKg { get; set; }
    public decimal VolumeM3 { get; set; }
    public decimal FreightRate { get; set; }
    [MaxLength(10)] public string Currency { get; set; } = "USD";
    [MaxLength(30)] public string TenderStatus { get; set; } = "Draft"; // Draft, Tendered, Accepted, Rejected
    public bool IsDangerousGoods { get; set; }
    [MaxLength(40)] public string DangerousGoodsClass { get; set; } = "";
    public bool IsQuarantined { get; set; }
    [MaxLength(300)] public string QuarantineReason { get; set; } = "";
    [MaxLength(40)] public string TrackingStatus { get; set; } = "Planned";
}

public class FreightRateEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string CarrierCode { get; set; } = "";
    [MaxLength(100)] public string Origin { get; set; } = "";
    [MaxLength(100)] public string Destination { get; set; } = "";
    [MaxLength(20)] public string Mode { get; set; } = "ROAD";
    public decimal BaseRate { get; set; }
    public decimal PerKgRate { get; set; }
    [MaxLength(10)] public string Currency { get; set; } = "USD";
    public DateTime ValidFrom { get; set; }
    public DateTime ValidTo { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Active";
}
