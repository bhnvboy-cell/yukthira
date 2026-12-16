using System.ComponentModel.DataAnnotations;

namespace YuktiraERP.Infrastructure.Data.Entities;

// Wave 2 depth: recruiting, onboarding, learning and talent
public class RecruitmentRequisitionEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string RequisitionNumber { get; set; } = "";
    [MaxLength(150)] public string Title { get; set; } = "";
    [MaxLength(80)] public string Department { get; set; } = "";
    public int Openings { get; set; } = 1;
    [MaxLength(30)] public string Status { get; set; } = "Open"; // Open, Filled, Closed
    [MaxLength(100)] public string HiringManager { get; set; } = "";
}

public class CandidateEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid RequisitionId { get; set; }
    [MaxLength(150)] public string FullName { get; set; } = "";
    [MaxLength(150)] public string Email { get; set; } = "";
    [MaxLength(30)] public string Stage { get; set; } = "Applied"; // Applied, Screening, Interview, Offer, Hired, Rejected
    public bool ConsentGranted { get; set; }
    public decimal Score { get; set; }
    public DateTime AppliedAtUtc { get; set; } = DateTime.UtcNow;
}

public class TalentReviewEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string EmployeeCode { get; set; } = "";
    [MaxLength(20)] public string ReviewPeriod { get; set; } = "";
    [MaxLength(20)] public string PerformanceBand { get; set; } = "Meets"; // Below, Meets, Exceeds
    [MaxLength(20)] public string PotentialBand { get; set; } = "Medium"; // Low, Medium, High
    [MaxLength(100)] public string SuccessorForRole { get; set; } = "";
    [MaxLength(30)] public string Status { get; set; } = "Draft";
}

// Wave 2 depth: travel approvals
public class TravelRequestEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string EmployeeCode { get; set; } = "";
    [MaxLength(200)] public string Purpose { get; set; } = "";
    public decimal EstimatedCost { get; set; }
    [MaxLength(10)] public string Currency { get; set; } = "USD";
    public DateTime DepartureDate { get; set; }
    public DateTime ReturnDate { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Submitted"; // Submitted, Approved, Rejected, Travelled
    [MaxLength(100)] public string ApprovedBy { get; set; } = "";
    public DateTime? ApprovedAtUtc { get; set; }
}

// Wave 2 depth: CRM consent and suppression journeys
public class CrmConsentEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(150)] public string SubjectKey { get; set; } = ""; // email / phone / customer code
    [MaxLength(20)] public string Channel { get; set; } = "EMAIL";
    [MaxLength(40)] public string Purpose { get; set; } = "MARKETING";
    public bool Granted { get; set; }
    [MaxLength(20)] public string ConsentVersion { get; set; } = "1.0";
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class CrmSuppressionEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(150)] public string SubjectKey { get; set; } = "";
    [MaxLength(20)] public string Channel { get; set; } = "*";
    [MaxLength(200)] public string Reason { get; set; } = "";
    public DateTime? ExpiresAtUtc { get; set; }
    [MaxLength(30)] public string Status { get; set; } = "Active";
}

public class CampaignSendLogEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid JourneyId { get; set; }
    [MaxLength(150)] public string SubjectKey { get; set; } = "";
    [MaxLength(20)] public string Channel { get; set; } = "EMAIL";
    [MaxLength(30)] public string Result { get; set; } = "Sent"; // Sent, Suppressed, NoConsent
    [MaxLength(200)] public string Reason { get; set; } = "";
    public DateTime SentAtUtc { get; set; } = DateTime.UtcNow;
}

// Wave 2 depth: semantic metric query budgets
public class SemanticQueryBudgetEntity : EntityBase
{
    public Guid TenantId { get; set; }
    [MaxLength(60)] public string MetricCode { get; set; } = "";
    public int WindowMinutes { get; set; } = 1;
    public int MaxExecutionsPerWindow { get; set; } = 60;
    public int UsedInWindow { get; set; }
    public DateTime WindowStartUtc { get; set; } = DateTime.UtcNow;
    public int MaxRows { get; set; } = 5000;
}

// Wave 2 depth: ML champion/drift fallback
public class ModelLifecycleEntity : EntityBase
{
    public Guid TenantId { get; set; }
    public Guid ModelId { get; set; }
    [MaxLength(80)] public string ModelName { get; set; } = "";
    public bool IsChampion { get; set; }
    public decimal DriftScore { get; set; }
    public decimal DriftThreshold { get; set; } = 0.25m;
    public decimal QualityScore { get; set; } = 1m;
    public decimal QualityThreshold { get; set; } = 0.6m;
    [MaxLength(30)] public string Status { get; set; } = "Candidate"; // Candidate, Champion, Retired
    public DateTime EvaluatedAtUtc { get; set; } = DateTime.UtcNow;
}
