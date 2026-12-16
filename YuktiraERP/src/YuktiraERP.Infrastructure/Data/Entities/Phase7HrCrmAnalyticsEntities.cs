using System.ComponentModel.DataAnnotations;

namespace YuktiraERP.Infrastructure.Data.Entities;

public class ShiftRosterEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string EmployeeCode { get; set; } = "";
    [MaxLength(40)] public string ShiftName { get; set; } = "DAY";
    public DateTime ShiftStartUtc { get; set; }
    public DateTime ShiftEndUtc { get; set; }
    public decimal RegularHours { get; set; }
    public decimal OvertimeHours { get; set; }
    [MaxLength(30)] public string EvalStatus { get; set; } = "Evaluated";
}

public class ExpenseClaimEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string EmployeeCode { get; set; } = "";
    [MaxLength(60)] public string PolicyCode { get; set; } = "TRAVEL_STD";
    [MaxLength(60)] public string Category { get; set; } = "Travel";
    public decimal Amount { get; set; }
    [MaxLength(10)] public string Currency { get; set; } = "USD";
    public string OcrExtractedText { get; set; } = "";
    [MaxLength(80)] public string ReceiptHash { get; set; } = "";
    [MaxLength(100)] public string ReplayKey { get; set; } = "";
    [MaxLength(100)] public string ApprovedBy { get; set; } = "";
    public DateTime? ApprovedAtUtc { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Submitted"; // Submitted, Approved, Reimbursed
}

public class OnboardingChecklistEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string EmployeeCode { get; set; } = "";
    [MaxLength(150)] public string TaskName { get; set; } = "";
    [MaxLength(60)] public string OwnerRole { get; set; } = "HR";
    public DateTime DueDate { get; set; }
    public bool IsCompleted { get; set; }
}

public class LearningRecordEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string EmployeeCode { get; set; } = "";
    [MaxLength(60)] public string CourseCode { get; set; } = "";
    [MaxLength(150)] public string CourseTitle { get; set; } = "";
    public decimal Score { get; set; }
    public DateTime CompletedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ExpiresAt { get; set; }
}

public class PayrollPackRunEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(20)] public string CountryCode { get; set; } = "IN"; // IN, SA, GENERIC
    [MaxLength(10)] public string Period { get; set; } = "2026-12";
    [MaxLength(60)] public string EmployeeCode { get; set; } = "";
    public decimal GrossPay { get; set; }
    public decimal EmployeeDeductions { get; set; }
    public decimal EmployerContributions { get; set; }
    public decimal NetPay { get; set; }
    public decimal RetroAdjustment { get; set; }
    public string StatutoryBreakdownJson { get; set; } = "{}";
}

public class MarketingJourneyEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(100)] public string JourneyName { get; set; } = "";
    [MaxLength(100)] public string SegmentName { get; set; } = "";
    [MaxLength(30)] public string Channel { get; set; } = "EMAIL"; // EMAIL, OMNICHANNEL, ECOMMERCE_SYNC
    public int TargetAudienceCount { get; set; }
    public int SentCount { get; set; }
    public int OpenedCount { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Active";
}

public class SemanticMetricDefinitionEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string MetricCode { get; set; } = "";
    [MaxLength(150)] public string DisplayName { get; set; } = "";
    [MaxLength(80)] public string SourceObject { get; set; } = "SalesOrders";
    [MaxLength(20)] public string Aggregation { get; set; } = "SUM";
    [MaxLength(300)] public string DimensionsCsv { get; set; } = "TenantId,Status,CustomerCode";
    [MaxLength(200)] public string RlsRoleScope { get; set; } = "*";
}

public class ForecastModelRegistryEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(80)] public string ModelName { get; set; } = "";
    [MaxLength(60)] public string Algorithm { get; set; } = "GradientBoostedTrend";
    [MaxLength(20)] public string ModelVersion { get; set; } = "1.0.0";
    public decimal BacktestMae { get; set; }
    public decimal BacktestMape { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime TrainedAtUtc { get; set; } = DateTime.UtcNow;
}
