using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Api.Controllers.Modules;

[ApiController]
[Authorize(Policy = "PowerUserOrAbove")]
[Route("api/v1/phase7")]
public class HrCrmAnalyticsDepthController : ControllerBase
{
    private readonly YuktiraDbContext _db;
    private readonly IPhase7HrCrmAnalyticsService _svc;

    public HrCrmAnalyticsDepthController(YuktiraDbContext db, IPhase7HrCrmAnalyticsService svc)
    {
        _db = db;
        _svc = svc;
    }

    private Guid GetTenantId()
    {
        var claim = User.FindFirst("tenant_id")?.Value ?? User.FindFirst("TenantId")?.Value;
        return Guid.TryParse(claim, out var g) ? g : Guid.Parse("00000000-0000-0000-0000-000000000001");
    }

    // 1. HR Shift & Time Evaluation
    public record EvalShiftRequest(string EmployeeCode, string ShiftName, DateTime StartUtc, DateTime EndUtc);

    [HttpPost("hr/shifts/evaluate")]
    public async Task<IActionResult> EvaluateShift([FromBody] EvalShiftRequest req, CancellationToken ct)
        => Ok(await _svc.EvaluateShiftAndOvertimeAsync(GetTenantId(), req.EmployeeCode, req.ShiftName, req.StartUtc, req.EndUtc, ct));

    // 2. Pluggable Country Payroll Packs (IN / SA / GENERIC)
    public record RunPayrollPackRequest(string CountryCode, string Period, string EmployeeCode, decimal BasicPay, decimal Allowances, bool IsCitizen = true, decimal RetroAdjustment = 0m);

    [HttpPost("payroll/run")]
    public async Task<IActionResult> RunPayroll([FromBody] RunPayrollPackRequest req, CancellationToken ct)
        => Ok(await _svc.RunCountryPayrollAsync(GetTenantId(), req.CountryCode, req.Period,
            new PayrollPackInput(req.EmployeeCode, req.BasicPay, req.Allowances, req.IsCitizen, req.RetroAdjustment), ct));

    [HttpGet("payroll/bank-file")]
    public async Task<IActionResult> ExportBankFile([FromQuery] string countryCode = "IN", [FromQuery] string period = "2026-12", CancellationToken ct = default)
    {
        var tenantId = GetTenantId();
        var runs = await _db.PayrollPackRuns.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.CountryCode == countryCode && r.Period == period)
            .Select(r => new PayrollPackOutput(r.CountryCode, r.EmployeeCode, r.GrossPay, r.EmployeeDeductions, r.EmployerContributions, r.NetPay, r.StatutoryBreakdownJson))
            .ToListAsync(ct);

        var fileText = _svc.ExportPayrollBankFile(countryCode, period, runs);
        return Content(fileText, "text/plain");
    }

    // 3. CRM Marketing Journeys & Omnichannel/E-Commerce Hooks
    public record CreateJourneyRequest(string JourneyName, string SegmentName, string Channel, int TargetAudienceCount);

    [HttpPost("crm/journeys")]
    public async Task<IActionResult> CreateJourney([FromBody] CreateJourneyRequest req, CancellationToken ct)
    {
        var journey = new MarketingJourneyEntity
        {
            TenantId = GetTenantId(),
            JourneyName = req.JourneyName,
            SegmentName = req.SegmentName,
            Channel = req.Channel.ToUpperInvariant(),
            TargetAudienceCount = req.TargetAudienceCount,
            SentCount = req.TargetAudienceCount
        };
        _db.MarketingJourneys.Add(journey);
        await _db.SaveChangesAsync(ct);
        return Ok(journey);
    }

    // 4. Semantic Layer, OData v4 Export & Forecast Model Registry
    [HttpGet("analytics/odata/sales")]
    public async Task<IActionResult> ODataSalesExport([FromQuery] int top = 50, CancellationToken ct = default)
    {
        top = Math.Clamp(top, 1, 200);
        var tenantId = GetTenantId();
        var rows = await _db.SalesOrders.AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .OrderByDescending(s => s.OrderDate)
            .Take(top)
            .Select(s => new { s.OrderNumber, s.CustomerName, s.Amount, s.Status, s.OrderDate })
            .ToListAsync(ct);

        return Ok(new
        {
            odataContext = $"{Request.Scheme}://{Request.Host}/api/v1/phase7/analytics/odata/$metadata#SalesOrders",
            value = rows
        });
    }

    public record TrainForecastRequest(string ModelName, List<decimal> HistoricalSeries, int Horizon = 3);

    [HttpPost("analytics/forecast/train")]
    public async Task<IActionResult> TrainForecast([FromBody] TrainForecastRequest req, CancellationToken ct)
    {
        var (model, forecast) = await _svc.TrainAndBacktestForecastAsync(GetTenantId(), req.ModelName, req.HistoricalSeries, req.Horizon, ct);
        return Ok(new { model, forecast });
    }

    // ── Wave 2 depth: recruiting and talent ──────────────────────────────
    public record CreateRequisitionRequest(string RequisitionNumber, string Title, string Department,
        int Openings, string HiringManager);

    [HttpPost("recruiting/requisitions")]
    public async Task<IActionResult> CreateRequisition([FromBody] CreateRequisitionRequest req, CancellationToken ct)
        => Ok(await _svc.CreateRequisitionAsync(GetTenantId(), req.RequisitionNumber, req.Title, req.Department,
            req.Openings, req.HiringManager, ct));

    public record AddCandidateRequest(Guid RequisitionId, string FullName, string Email,
        bool ConsentGranted, decimal Score = 0m);

    [HttpPost("recruiting/candidates")]
    public async Task<IActionResult> AddCandidate([FromBody] AddCandidateRequest req, CancellationToken ct)
        => Ok(await _svc.AddCandidateAsync(GetTenantId(), req.RequisitionId, req.FullName, req.Email,
            req.ConsentGranted, req.Score, ct));

    [HttpPost("recruiting/candidates/{candidateId:guid}/advance")]
    public async Task<IActionResult> AdvanceCandidate(Guid candidateId, [FromQuery] string newStage, CancellationToken ct = default)
        => Ok(await _svc.AdvanceCandidateAsync(GetTenantId(), candidateId, newStage, ct));

    public record StartOnboardingRequest(List<string> Tasks, DateTime DueDate);

    [HttpPost("recruiting/candidates/{candidateId:guid}/onboarding")]
    public async Task<IActionResult> StartOnboarding(Guid candidateId, [FromBody] StartOnboardingRequest req, CancellationToken ct)
        => Ok(await _svc.StartOnboardingAsync(GetTenantId(), candidateId, req.Tasks ?? new List<string>(), req.DueDate, ct));

    public record TalentReviewRequest(string EmployeeCode, string ReviewPeriod, string PerformanceBand,
        string PotentialBand, string SuccessorForRole = "");

    [HttpPost("talent/reviews")]
    public async Task<IActionResult> RecordTalentReview([FromBody] TalentReviewRequest req, CancellationToken ct)
        => Ok(await _svc.RecordTalentReviewAsync(GetTenantId(), req.EmployeeCode, req.ReviewPeriod,
            req.PerformanceBand, req.PotentialBand, req.SuccessorForRole, ct));

    // ── Wave 2 depth: expense replay controls ────────────────────────────
    public record SubmitExpenseRequest(string EmployeeCode, string Category, string PolicyCode,
        decimal Amount, string Currency, string OcrText);

    [HttpPost("expenses/submit")]
    public async Task<IActionResult> SubmitExpense([FromBody] SubmitExpenseRequest req, CancellationToken ct)
        => Ok(await _svc.SubmitExpenseClaimAsync(GetTenantId(), req.EmployeeCode, req.Category, req.PolicyCode,
            req.Amount, req.Currency, req.OcrText, ct));

    [HttpPost("expenses/{claimId:guid}/approve")]
    public async Task<IActionResult> ApproveExpense(Guid claimId, [FromQuery] string approvedBy, CancellationToken ct = default)
        => Ok(await _svc.ApproveExpenseClaimAsync(GetTenantId(), claimId, approvedBy, ct));

    // ── Wave 2 depth: travel approvals ───────────────────────────────────
    public record SubmitTravelRequest(string EmployeeCode, string Purpose, decimal EstimatedCost,
        string Currency, DateTime DepartureDate, DateTime ReturnDate);

    [HttpPost("travel/requests")]
    public async Task<IActionResult> SubmitTravel([FromBody] SubmitTravelRequest req, CancellationToken ct)
        => Ok(await _svc.SubmitTravelRequestAsync(GetTenantId(), req.EmployeeCode, req.Purpose, req.EstimatedCost,
            req.Currency, req.DepartureDate, req.ReturnDate, ct));

    [HttpPost("travel/requests/{requestId:guid}/approve")]
    public async Task<IActionResult> ApproveTravel(Guid requestId, [FromQuery] string approvedBy, CancellationToken ct = default)
        => Ok(await _svc.ApproveTravelRequestAsync(GetTenantId(), requestId, approvedBy, ct));

    // ── Wave 2 depth: CRM consent, suppression and journeys ──────────────
    public record CrmConsentRequest(string SubjectKey, string Channel, string Purpose, bool Granted,
        string ConsentVersion = "1.0");

    [HttpPost("crm/consents")]
    public async Task<IActionResult> UpsertConsent([FromBody] CrmConsentRequest req, CancellationToken ct)
        => Ok(await _svc.UpsertCrmConsentAsync(GetTenantId(), req.SubjectKey, req.Channel, req.Purpose,
            req.Granted, req.ConsentVersion, ct));

    public record CrmSuppressionRequest(string SubjectKey, string Channel, string Reason,
        DateTime? ExpiresAtUtc = null);

    [HttpPost("crm/suppressions")]
    public async Task<IActionResult> AddSuppression([FromBody] CrmSuppressionRequest req, CancellationToken ct)
        => Ok(await _svc.AddCrmSuppressionAsync(GetTenantId(), req.SubjectKey, req.Channel, req.Reason, req.ExpiresAtUtc, ct));

    public record SendJourneyRequest(List<string> SubjectKeys);

    [HttpPost("crm/journeys/{journeyId:guid}/send")]
    public async Task<IActionResult> SendJourney(Guid journeyId, [FromBody] SendJourneyRequest req, CancellationToken ct)
        => Ok(await _svc.SendJourneyAsync(GetTenantId(), journeyId, req.SubjectKeys ?? new List<string>(), ct));

    // ── Wave 2 depth: semantic metric execution ──────────────────────────
    [HttpPost("analytics/semantic/{metricCode}/execute")]
    public async Task<IActionResult> ExecuteSemanticMetric(string metricCode, [FromQuery] DateTime fromUtc,
        [FromQuery] DateTime toUtc, [FromQuery] string? groupBy = null, CancellationToken ct = default)
        => Ok(await _svc.ExecuteSemanticMetricAsync(GetTenantId(), metricCode, fromUtc, toUtc, groupBy, ct));

    // ── Wave 2 depth: ML drift and inference fallback ────────────────────
    public record EvaluateDriftRequest(Guid ModelId, decimal DriftScore, decimal QualityScore);

    [HttpPost("analytics/models/drift")]
    public async Task<IActionResult> EvaluateModelDrift([FromBody] EvaluateDriftRequest req, CancellationToken ct)
        => Ok(await _svc.EvaluateModelDriftAsync(GetTenantId(), req.ModelId, req.DriftScore, req.QualityScore, ct));

    [HttpPost("analytics/models/{modelName}/infer")]
    public async Task<IActionResult> InferWithFallback(string modelName, [FromQuery] string input, CancellationToken ct = default)
        => Ok(new { modelName, prediction = await _svc.InferWithFallbackAsync(GetTenantId(), modelName, input, ct) });
}
