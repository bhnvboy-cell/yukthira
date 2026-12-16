using System.ComponentModel.DataAnnotations;

namespace YuktiraERP.Infrastructure.Data.Entities;

// Wave 2 depth: atomic ATP reservations
public class AtpReservationEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string ReservationNumber { get; set; } = "";
    [MaxLength(60)] public string MaterialCode { get; set; } = "";
    [MaxLength(60)] public string CustomerGroup { get; set; } = "*";
    [MaxLength(10)] public string Period { get; set; } = "";
    public decimal Quantity { get; set; }
    public decimal ConfirmedQuantity { get; set; }
    public decimal BackorderQuantity { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Reserved"; // Reserved, Confirmed, Released, Expired
    public DateTime ExpiresAtUtc { get; set; }
    [MaxLength(100)] public string CreatedBy { get; set; } = "";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

// Wave 2 depth: CPQ constraint/rule engine and quote snapshots
public class CpQRuleEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string ProductCode { get; set; } = "";
    [MaxLength(60)] public string RuleCode { get; set; } = "";
    [MaxLength(20)] public string RuleType { get; set; } = "REQUIRES"; // REQUIRES, EXCLUDES, MIN, MAX, PRICE
    [MaxLength(60)] public string Characteristic { get; set; } = "";
    public string ConstraintJson { get; set; } = "{}";
    public decimal PriceAdjustment { get; set; }
    public int RuleVersion { get; set; } = 1;
    public bool IsActive { get; set; } = true;
}

public class CpQQuoteSnapshotEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string QuoteNumber { get; set; } = "";
    [MaxLength(60)] public string ProductCode { get; set; } = "";
    public string ConfigurationJson { get; set; } = "{}";
    public decimal PricedTotal { get; set; }
    public int RuleVersion { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Snapshotted";
    [MaxLength(100)] public string CreatedBy { get; set; } = "";
}

// Wave 2 depth: drop-ship / consignment ownership separation
public class InventoryOwnershipEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string DocumentNumber { get; set; } = "";
    [MaxLength(60)] public string MaterialCode { get; set; } = "";
    [MaxLength(60)] public string BatchNumber { get; set; } = "";
    public decimal Quantity { get; set; }
    [MaxLength(20)] public string OwnerType { get; set; } = "COMPANY"; // COMPANY, CUSTOMER, SUPPLIER
    [MaxLength(60)] public string OwnerCode { get; set; } = "";
    [MaxLength(60)] public string LocationCode { get; set; } = "";
    [MaxLength(30)] public string OwnershipType { get; set; } = "STANDARD"; // STANDARD, DROP_SHIP, CONSIGNMENT_IN, CONSIGNMENT_OUT
    [MaxLength(30)] public string Status { get; set; } = "Active";
    [ConcurrencyCheck] public int Version { get; set; } = 1;
}

// Wave 2 depth: contract release ceilings
public class ContractReleaseEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid ContractId { get; set; }
    [MaxLength(60)] public string ReleaseNumber { get; set; } = "";
    public decimal AmountOrQty { get; set; }
    [MaxLength(100)] public string ReleasedBy { get; set; } = "";
    public DateTime ReleasedAtUtc { get; set; } = DateTime.UtcNow;
    [MaxLength(30)] public string Status { get; set; } = "Released";
}

// Wave 2 depth: subcontracted component genealogy
public class SubcontractComponentEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string ParentMaterialCode { get; set; } = "";
    [MaxLength(60)] public string ComponentMaterialCode { get; set; } = "";
    [MaxLength(60)] public string BatchNumber { get; set; } = "";
    [MaxLength(60)] public string SupplierCode { get; set; } = "";
    [MaxLength(60)] public string WorkOrderNumber { get; set; } = "";
    public decimal QuantityConsumed { get; set; }
    public decimal QuantityReceived { get; set; }
    public string GenealogyJson { get; set; } = "[]";
    [MaxLength(30)] public string Status { get; set; } = "Consumed";
}
