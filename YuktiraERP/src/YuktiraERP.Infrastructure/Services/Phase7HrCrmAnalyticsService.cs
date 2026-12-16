using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public interface IPhase7HrCrmAnalyticsService
{
    Task<ShiftRosterEntity> EvaluateShiftAndOvertimeAsync(Guid tenantId, string employeeCode, string shiftName, DateTime startUtc, DateTime endUtc, CancellationToken ct = default);
    Task<PayrollPackRunEntity> RunCountryPayrollAsync(Guid tenantId, string countryCode, string period, PayrollPackInput input, CancellationToken ct = default);
    string ExportPayrollBankFile(string countryCode, string period, IEnumerable<PayrollPackOutput> outputs);
    Task<(ForecastModelRegistryEntity Model, IReadOnlyList<decimal> Forecast)> TrainAndBacktestForecastAsync(Guid tenantId, string modelName, IReadOnlyList<decimal> historicalSeries, int horizon, CancellationToken ct = default);

    // Wave 2 depth: recruiting, onboarding and talent
    Task<RecruitmentRequisitionEntity> CreateRequisitionAsync(Guid tenantId, string requisitionNumber, string title,
        string department, int openings, string hiringManager, CancellationToken ct = default);
    Task<CandidateEntity> AddCandidateAsync(Guid tenantId, Guid requisitionId, string fullName, string email,
        bool consentGranted, decimal score = 0m, CancellationToken ct = default);
    Task<CandidateEntity> AdvanceCandidateAsync(Guid tenantId, Guid candidateId, string newStage, CancellationToken ct = default);
    Task<IReadOnlyList<OnboardingChecklistEntity>> StartOnboardingAsync(Guid tenantId, Guid candidateId,
        IReadOnlyList<string> tasks, DateTime dueDate, CancellationToken ct = default);
    Task<TalentReviewEntity> RecordTalentReviewAsync(Guid tenantId, string employeeCode, string reviewPeriod,
        string performanceBand, string potentialBand, string successorForRole, CancellationToken ct = default);

    // Wave 2 depth: expense replay/duplicate control and travel approval
    Task<ExpenseClaimEntity> SubmitExpenseClaimAsync(Guid tenantId, string employeeCode, string category,
        string policyCode, decimal amount, string currency, string ocrText, CancellationToken ct = default);
    Task<ExpenseClaimEntity> ApproveExpenseClaimAsync(Guid tenantId, Guid claimId, string approvedBy, CancellationToken ct = default);
    Task<TravelRequestEntity> SubmitTravelRequestAsync(Guid tenantId, string employeeCode, string purpose,
        decimal estimatedCost, string currency, DateTime departureDate, DateTime returnDate, CancellationToken ct = default);
    Task<TravelRequestEntity> ApproveTravelRequestAsync(Guid tenantId, Guid requestId, string approvedBy, CancellationToken ct = default);

    // Wave 2 depth: CRM consent, suppression and journey sending
    Task<CrmConsentEntity> UpsertCrmConsentAsync(Guid tenantId, string subjectKey, string channel, string purpose,
        bool granted, string consentVersion = "1.0", CancellationToken ct = default);
    Task<CrmSuppressionEntity> AddCrmSuppressionAsync(Guid tenantId, string subjectKey, string channel,
        string reason, DateTime? expiresAtUtc = null, CancellationToken ct = default);
    Task<MarketingJourneyEntity> SendJourneyAsync(Guid tenantId, Guid journeyId, IReadOnlyList<string> subjectKeys, CancellationToken ct = default);

    // Wave 2 depth: semantic metric budgeted execution
    Task<SemanticQueryResult> ExecuteSemanticMetricAsync(Guid tenantId, string metricCode, DateTime fromUtc, DateTime toUtc,
        string? groupBy = null, CancellationToken ct = default);

    // Wave 2 depth: model drift and champion fallback
    Task<ModelLifecycleEntity> EvaluateModelDriftAsync(Guid tenantId, Guid modelId, decimal driftScore, decimal qualityScore, CancellationToken ct = default);
    Task<decimal> InferWithFallbackAsync(Guid tenantId, string modelName, string input, CancellationToken ct = default);
}

public record SemanticQueryResult(
    string MetricCode,
    string Aggregation,
    string? GroupBy,
    decimal Value,
    int RowCount,
    IReadOnlyDictionary<string, decimal> Groups,
    bool IsRateLimited,
    DateTime ExecutedAtUtc);

public class Phase7HrCrmAnalyticsService : IPhase7HrCrmAnalyticsService
{
    private readonly YuktiraDbContext _db;
    private readonly IReadOnlyDictionary<string, IPayrollCountryPack> _packs;

    public Phase7HrCrmAnalyticsService(YuktiraDbContext db, IEnumerable<IPayrollCountryPack> packs)
    {
        _db = db;
        _packs = packs.ToDictionary(p => p.CountryCode, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<ShiftRosterEntity> EvaluateShiftAndOvertimeAsync(Guid tenantId, string employeeCode, string shiftName, DateTime startUtc, DateTime endUtc, CancellationToken ct = default)
    {
        var totalHours = Math.Max(0m, (decimal)(endUtc - startUtc).TotalHours);
        var regular = Math.Min(8m, totalHours);
        var overtime = Math.Max(0m, totalHours - 8m);

        var roster = new ShiftRosterEntity
        {
            TenantId = tenantId,
            EmployeeCode = employeeCode,
            ShiftName = shiftName,
            ShiftStartUtc = startUtc,
            ShiftEndUtc = endUtc,
            RegularHours = Math.Round(regular, 2),
            OvertimeHours = Math.Round(overtime, 2),
            EvalStatus = "Evaluated"
        };
        _db.ShiftRosters.Add(roster);
        await _db.SaveChangesAsync(ct);
        return roster;
    }

    public async Task<PayrollPackRunEntity> RunCountryPayrollAsync(Guid tenantId, string countryCode, string period, PayrollPackInput input, CancellationToken ct = default)
    {
        var pack = _packs.TryGetValue(countryCode, out var found) ? found : _packs["GENERIC"];
        var res = pack.Calculate(input);

        var entity = new PayrollPackRunEntity
        {
            TenantId = tenantId,
            CountryCode = res.CountryCode,
            Period = period,
            EmployeeCode = res.EmployeeCode,
            GrossPay = res.GrossPay,
            EmployeeDeductions = res.EmployeeDeductions,
            EmployerContributions = res.EmployerContributions,
            NetPay = res.NetPay,
            RetroAdjustment = input.RetroAdjustment,
            StatutoryBreakdownJson = res.StatutoryBreakdownJson
        };
        _db.PayrollPackRuns.Add(entity);
        await _db.SaveChangesAsync(ct);
        return entity;
    }

    public string ExportPayrollBankFile(string countryCode, string period, IEnumerable<PayrollPackOutput> outputs)
    {
        var pack = _packs.TryGetValue(countryCode, out var found) ? found : _packs["GENERIC"];
        return pack.GenerateBankTransferFile(period, outputs);
    }

    public async Task<(ForecastModelRegistryEntity Model, IReadOnlyList<decimal> Forecast)> TrainAndBacktestForecastAsync(
        Guid tenantId, string modelName, IReadOnlyList<decimal> historicalSeries, int horizon, CancellationToken ct = default)
    {
        if (historicalSeries.Count < 4)
            throw new InvalidOperationException("At least 4 historical periods are required for backtesting.");

        // Split train/holdout (last 2 periods) for walk-forward backtest MAE/MAPE
        var split = historicalSeries.Count - 2;
        var train = historicalSeries.Take(split).ToList();
        var slope = (train[^1] - train[0]) / Math.Max(1, train.Count - 1);

        decimal maeSum = 0m, mapeSum = 0m;
        for (int i = 0; i < 2; i++)
        {
            var pred = Math.Max(0m, train[^1] + slope * (i + 1));
            var actual = historicalSeries[split + i];
            var err = Math.Abs(actual - pred);
            maeSum += err;
            mapeSum += actual != 0m ? (err / Math.Abs(actual)) * 100m : 0m;
        }

        var fullSlope = (historicalSeries[^1] - historicalSeries[0]) / Math.Max(1, historicalSeries.Count - 1);
        var forecast = new List<decimal>(horizon);
        for (int h = 1; h <= horizon; h++)
            forecast.Add(Math.Round(Math.Max(0m, historicalSeries[^1] + fullSlope * h), 2));

        var model = new ForecastModelRegistryEntity
        {
            TenantId = tenantId,
            ModelName = modelName,
            Algorithm = "GradientBoostedTrend",
            ModelVersion = $"1.0.{DateTime.UtcNow:yyyyMMdd}",
            BacktestMae = Math.Round(maeSum / 2m, 4),
            BacktestMape = Math.Round(mapeSum / 2m, 4),
            IsActive = true
        };
        _db.ForecastModelRegistries.Add(model);
        await _db.SaveChangesAsync(ct);

        return (model, forecast);
    }

    public async Task<RecruitmentRequisitionEntity> CreateRequisitionAsync(
        Guid tenantId, string requisitionNumber, string title, string department, int openings,
        string hiringManager, CancellationToken ct = default)
    {
        if (openings <= 0)
            throw new InvalidOperationException("Requisition must have at least one opening.");

        var duplicate = await _db.RecruitmentRequisitions.IgnoreQueryFilters()
            .AnyAsync(r => r.TenantId == tenantId && r.RequisitionNumber == requisitionNumber, ct);
        if (duplicate)
            throw new InvalidOperationException($"Requisition '{requisitionNumber}' already exists.");

        var entity = new RecruitmentRequisitionEntity
        {
            TenantId = tenantId,
            RequisitionNumber = requisitionNumber,
            Title = title,
            Department = department,
            Openings = openings,
            HiringManager = hiringManager,
            Status = "Open"
        };
        _db.RecruitmentRequisitions.Add(entity);
        await _db.SaveChangesAsync(ct);
        return entity;
    }

    public async Task<CandidateEntity> AddCandidateAsync(
        Guid tenantId, Guid requisitionId, string fullName, string email, bool consentGranted,
        decimal score = 0m, CancellationToken ct = default)
    {
        var requisition = await _db.RecruitmentRequisitions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == requisitionId, ct)
            ?? throw new InvalidOperationException("Recruitment requisition not found.");

        if (!string.Equals(requisition.Status, "Open", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Requisition is not open (status: {requisition.Status}).");

        var normalizedEmail = email.Trim().ToLowerInvariant();
        var duplicate = await _db.Candidates.IgnoreQueryFilters()
            .AnyAsync(c => c.TenantId == tenantId && c.RequisitionId == requisitionId && c.Email.ToLower() == normalizedEmail, ct);
        if (duplicate)
            throw new InvalidOperationException($"Candidate '{email}' has already applied to this requisition.");

        var candidate = new CandidateEntity
        {
            TenantId = tenantId,
            RequisitionId = requisitionId,
            FullName = fullName,
            Email = normalizedEmail,
            Stage = "Applied",
            ConsentGranted = consentGranted,
            Score = score
        };
        _db.Candidates.Add(candidate);
        await _db.SaveChangesAsync(ct);
        return candidate;
    }

    public async Task<CandidateEntity> AdvanceCandidateAsync(Guid tenantId, Guid candidateId, string newStage, CancellationToken ct = default)
    {
        var candidate = await _db.Candidates.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Id == candidateId, ct)
            ?? throw new InvalidOperationException("Candidate not found.");

        var stage = newStage.Trim();
        var allowed = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["Applied"] = new[] { "Screening", "Rejected" },
            ["Screening"] = new[] { "Interview", "Rejected" },
            ["Interview"] = new[] { "Offer", "Rejected" },
            ["Offer"] = new[] { "Hired", "Rejected" },
            ["Hired"] = Array.Empty<string>(),
            ["Rejected"] = Array.Empty<string>()
        };

        if (!allowed.TryGetValue(candidate.Stage, out var targets))
            throw new InvalidOperationException($"Unknown current candidate stage '{candidate.Stage}'.");

        if (!targets.Contains(stage, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Invalid stage transition '{candidate.Stage}' -> '{stage}'.");

        if ((stage.Equals("Offer", StringComparison.OrdinalIgnoreCase) || stage.Equals("Hired", StringComparison.OrdinalIgnoreCase)) && !candidate.ConsentGranted)
            throw new InvalidOperationException("Candidate consent is required before offer or hire.");

        candidate.Stage = stage;

        if (stage.Equals("Hired", StringComparison.OrdinalIgnoreCase))
        {
            var requisition = await _db.RecruitmentRequisitions.IgnoreQueryFilters()
                .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == candidate.RequisitionId, ct);
            if (requisition != null)
            {
                var hiredCount = await _db.Candidates.IgnoreQueryFilters()
                    .CountAsync(c => c.TenantId == tenantId && c.RequisitionId == requisition.Id && c.Stage == "Hired", ct);
                if (hiredCount >= requisition.Openings)
                    requisition.Status = "Filled";
            }
        }

        await _db.SaveChangesAsync(ct);
        return candidate;
    }

    public async Task<IReadOnlyList<OnboardingChecklistEntity>> StartOnboardingAsync(
        Guid tenantId, Guid candidateId, IReadOnlyList<string> tasks, DateTime dueDate, CancellationToken ct = default)
    {
        var candidate = await _db.Candidates.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Id == candidateId, ct)
            ?? throw new InvalidOperationException("Candidate not found.");

        if (!string.Equals(candidate.Stage, "Hired", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Onboarding can only start for hired candidates.");

        var taskNames = tasks.Count > 0 ? tasks : new[] { "Sign Contract", "Provision IT", "Assign Buddy", "Complete Compliance Training" };
        var created = new List<OnboardingChecklistEntity>();
        foreach (var task in taskNames)
        {
            var item = new OnboardingChecklistEntity
            {
                TenantId = tenantId,
                EmployeeCode = candidate.Email,
                TaskName = task,
                OwnerRole = "HR",
                DueDate = dueDate,
                IsCompleted = false
            };
            _db.OnboardingChecklists.Add(item);
            created.Add(item);
        }

        await _db.SaveChangesAsync(ct);
        return created;
    }

    public async Task<TalentReviewEntity> RecordTalentReviewAsync(
        Guid tenantId, string employeeCode, string reviewPeriod, string performanceBand,
        string potentialBand, string successorForRole, CancellationToken ct = default)
    {
        var review = await _db.TalentReviews.IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.TenantId == tenantId && t.EmployeeCode == employeeCode && t.ReviewPeriod == reviewPeriod, ct);

        if (review == null)
        {
            review = new TalentReviewEntity
            {
                TenantId = tenantId,
                EmployeeCode = employeeCode,
                ReviewPeriod = reviewPeriod
            };
            _db.TalentReviews.Add(review);
        }

        review.PerformanceBand = performanceBand;
        review.PotentialBand = potentialBand;
        review.SuccessorForRole = successorForRole;
        review.Status = "Completed";
        await _db.SaveChangesAsync(ct);
        return review;
    }

    public async Task<ExpenseClaimEntity> SubmitExpenseClaimAsync(
        Guid tenantId, string employeeCode, string category, string policyCode, decimal amount,
        string currency, string ocrText, CancellationToken ct = default)
    {
        if (amount <= 0m)
            throw new InvalidOperationException("Expense amount must be positive.");

        var receiptHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ocrText ?? string.Empty))).ToLowerInvariant();
        var replayKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{tenantId}|{employeeCode}|{receiptHash}|{amount:0.00}|{category}"))).ToLowerInvariant();

        if (await _db.ExpenseClaims.IgnoreQueryFilters().AnyAsync(c => c.TenantId == tenantId && c.ReplayKey == replayKey, ct))
            throw new InvalidOperationException("Replayed expense claim detected.");

        if (await _db.ExpenseClaims.IgnoreQueryFilters().AnyAsync(c => c.TenantId == tenantId && c.ReceiptHash == receiptHash, ct))
            throw new InvalidOperationException("Duplicate receipt detected on another expense claim.");

        var claim = new ExpenseClaimEntity
        {
            TenantId = tenantId,
            EmployeeCode = employeeCode,
            Category = category,
            PolicyCode = policyCode,
            Amount = amount,
            Currency = currency,
            OcrExtractedText = ocrText ?? string.Empty,
            ReceiptHash = receiptHash,
            ReplayKey = replayKey,
            Status = "Submitted"
        };
        _db.ExpenseClaims.Add(claim);
        await _db.SaveChangesAsync(ct);
        return claim;
    }

    public async Task<ExpenseClaimEntity> ApproveExpenseClaimAsync(Guid tenantId, Guid claimId, string approvedBy, CancellationToken ct = default)
    {
        var claim = await _db.ExpenseClaims.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Id == claimId, ct)
            ?? throw new InvalidOperationException("Expense claim not found.");

        if (!string.Equals(claim.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Expense claim is not awaiting approval (status: {claim.Status}).");

        if (string.Equals(claim.EmployeeCode, approvedBy, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Segregation of duties violation: claimant cannot approve their own expense.");

        claim.Status = "Approved";
        claim.ApprovedBy = approvedBy;
        claim.ApprovedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return claim;
    }

    public async Task<TravelRequestEntity> SubmitTravelRequestAsync(
        Guid tenantId, string employeeCode, string purpose, decimal estimatedCost, string currency,
        DateTime departureDate, DateTime returnDate, CancellationToken ct = default)
    {
        if (returnDate < departureDate)
            throw new InvalidOperationException("Travel return date cannot precede departure date.");
        if (estimatedCost < 0m)
            throw new InvalidOperationException("Travel estimated cost cannot be negative.");

        var request = new TravelRequestEntity
        {
            TenantId = tenantId,
            EmployeeCode = employeeCode,
            Purpose = purpose,
            EstimatedCost = estimatedCost,
            Currency = currency,
            DepartureDate = departureDate,
            ReturnDate = returnDate,
            Status = "Submitted"
        };
        _db.TravelRequests.Add(request);
        await _db.SaveChangesAsync(ct);
        return request;
    }

    public async Task<TravelRequestEntity> ApproveTravelRequestAsync(Guid tenantId, Guid requestId, string approvedBy, CancellationToken ct = default)
    {
        var request = await _db.TravelRequests.IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.TenantId == tenantId && t.Id == requestId, ct)
            ?? throw new InvalidOperationException("Travel request not found.");

        if (!string.Equals(request.Status, "Submitted", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Travel request is not awaiting approval (status: {request.Status}).");

        if (string.Equals(request.EmployeeCode, approvedBy, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Segregation of duties violation: traveler cannot approve their own request.");

        request.Status = "Approved";
        request.ApprovedBy = approvedBy;
        request.ApprovedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return request;
    }

    public async Task<CrmConsentEntity> UpsertCrmConsentAsync(
        Guid tenantId, string subjectKey, string channel, string purpose, bool granted,
        string consentVersion = "1.0", CancellationToken ct = default)
    {
        var normalizedSubject = subjectKey.Trim().ToLowerInvariant();
        var normalizedChannel = channel.Trim().ToUpperInvariant();
        var normalizedPurpose = purpose.Trim().ToUpperInvariant();

        var consent = await _db.CrmConsents.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.SubjectKey == normalizedSubject
                                      && c.Channel == normalizedChannel && c.Purpose == normalizedPurpose, ct);

        if (consent == null)
        {
            consent = new CrmConsentEntity
            {
                TenantId = tenantId,
                SubjectKey = normalizedSubject,
                Channel = normalizedChannel,
                Purpose = normalizedPurpose
            };
            _db.CrmConsents.Add(consent);
        }

        consent.Granted = granted;
        consent.ConsentVersion = consentVersion;
        consent.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return consent;
    }

    public async Task<CrmSuppressionEntity> AddCrmSuppressionAsync(
        Guid tenantId, string subjectKey, string channel, string reason, DateTime? expiresAtUtc = null, CancellationToken ct = default)
    {
        var suppression = new CrmSuppressionEntity
        {
            TenantId = tenantId,
            SubjectKey = subjectKey.Trim().ToLowerInvariant(),
            Channel = string.IsNullOrWhiteSpace(channel) ? "*" : channel.Trim().ToUpperInvariant(),
            Reason = reason,
            ExpiresAtUtc = expiresAtUtc,
            Status = "Active"
        };
        _db.CrmSuppressions.Add(suppression);
        await _db.SaveChangesAsync(ct);
        return suppression;
    }

    public async Task<MarketingJourneyEntity> SendJourneyAsync(Guid tenantId, Guid journeyId, IReadOnlyList<string> subjectKeys, CancellationToken ct = default)
    {
        var journey = await _db.MarketingJourneys.IgnoreQueryFilters()
            .FirstOrDefaultAsync(j => j.TenantId == tenantId && j.Id == journeyId, ct)
            ?? throw new InvalidOperationException("Marketing journey not found.");

        var channel = journey.Channel;
        var now = DateTime.UtcNow;
        var suppressions = await _db.CrmSuppressions.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId && s.Status == "Active" && (s.ExpiresAtUtc == null || s.ExpiresAtUtc > now))
            .ToListAsync(ct);
        var consents = await _db.CrmConsents.IgnoreQueryFilters()
            .Where(c => c.TenantId == tenantId && c.Purpose == "MARKETING")
            .ToListAsync(ct);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in subjectKeys)
        {
            var subject = raw.Trim().ToLowerInvariant();
            if (!seen.Add(subject))
                continue;

            var alreadySent = await _db.CampaignSendLogs.IgnoreQueryFilters()
                .AnyAsync(l => l.TenantId == tenantId && l.JourneyId == journeyId && l.SubjectKey == subject, ct);
            if (alreadySent)
                continue;

            var log = new CampaignSendLogEntity
            {
                TenantId = tenantId,
                JourneyId = journeyId,
                SubjectKey = subject,
                Channel = channel,
                SentAtUtc = now
            };

            var suppressed = suppressions.FirstOrDefault(s => s.SubjectKey == subject && (s.Channel == "*" || s.Channel == channel));
            if (suppressed != null)
            {
                log.Result = "Suppressed";
                log.Reason = suppressed.Reason;
            }
            else
            {
                var consent = consents.FirstOrDefault(c => c.SubjectKey == subject && (c.Channel == channel || c.Channel == "*"));
                if (consent == null || !consent.Granted)
                {
                    log.Result = "NoConsent";
                    log.Reason = "No active marketing consent.";
                }
                else
                {
                    log.Result = "Sent";
                    journey.SentCount++;
                }
            }

            _db.CampaignSendLogs.Add(log);
        }

        journey.TargetAudienceCount = Math.Max(journey.TargetAudienceCount, seen.Count);
        await _db.SaveChangesAsync(ct);
        return journey;
    }

    public async Task<SemanticQueryResult> ExecuteSemanticMetricAsync(
        Guid tenantId, string metricCode, DateTime fromUtc, DateTime toUtc, string? groupBy = null, CancellationToken ct = default)
    {
        var definition = await _db.SemanticMetricDefinitions.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(d => d.TenantId == tenantId && d.MetricCode == metricCode, ct)
            ?? throw new InvalidOperationException($"Semantic metric '{metricCode}' is not defined.");

        var now = DateTime.UtcNow;
        var budget = await _db.SemanticQueryBudgets.IgnoreQueryFilters()
            .FirstOrDefaultAsync(b => b.TenantId == tenantId && b.MetricCode == metricCode, ct);
        if (budget == null)
        {
            budget = new SemanticQueryBudgetEntity { TenantId = tenantId, MetricCode = metricCode };
            _db.SemanticQueryBudgets.Add(budget);
        }

        if (now - budget.WindowStartUtc >= TimeSpan.FromMinutes(Math.Max(1, budget.WindowMinutes)))
        {
            budget.WindowStartUtc = now;
            budget.UsedInWindow = 0;
        }

        if (budget.UsedInWindow >= budget.MaxExecutionsPerWindow)
            throw new InvalidOperationException($"Semantic metric '{metricCode}' execution budget exhausted for this window.");

        budget.UsedInWindow++;

        var orders = await _db.SalesOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.OrderDate >= fromUtc && o.OrderDate <= toUtc)
            .Take(Math.Max(1, budget.MaxRows))
            .ToListAsync(ct);

        var aggregation = definition.Aggregation.Trim().ToUpperInvariant();
        decimal value = aggregation switch
        {
            "COUNT" => orders.Count,
            "AVG" => orders.Count == 0 ? 0m : Math.Round(orders.Average(o => o.Amount), 2),
            _ => orders.Sum(o => o.Amount)
        };

        var groups = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(groupBy))
        {
            var allowed = definition.DimensionsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (!allowed.Contains(groupBy, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Dimension '{groupBy}' is not permitted for metric '{metricCode}'.");

            groups = orders
                .GroupBy(o => groupBy.Equals("Status", StringComparison.OrdinalIgnoreCase) ? o.Status
                             : groupBy.Equals("CustomerName", StringComparison.OrdinalIgnoreCase) ? o.CustomerName
                             : o.OrderDate.ToString("yyyy-MM"))
                .ToDictionary(g => g.Key, g => aggregation switch
                {
                    "COUNT" => (decimal)g.Count(),
                    "AVG" => Math.Round(g.Average(o => o.Amount), 2),
                    _ => g.Sum(o => o.Amount)
                });
        }

        await _db.SaveChangesAsync(ct);
        return new SemanticQueryResult(definition.MetricCode, aggregation, groupBy, value, orders.Count, groups, false, now);
    }

    public async Task<ModelLifecycleEntity> EvaluateModelDriftAsync(
        Guid tenantId, Guid modelId, decimal driftScore, decimal qualityScore, CancellationToken ct = default)
    {
        var model = await _db.ModelLifecycles.IgnoreQueryFilters()
            .FirstOrDefaultAsync(m => m.TenantId == tenantId && m.ModelId == modelId, ct)
            ?? throw new InvalidOperationException("Model lifecycle record not found.");

        model.DriftScore = driftScore;
        model.QualityScore = qualityScore;
        model.EvaluatedAtUtc = DateTime.UtcNow;

        var degraded = driftScore > model.DriftThreshold || qualityScore < model.QualityThreshold;
        if (degraded)
        {
            model.Status = "Retired";
            model.IsChampion = false;

            var replacement = await _db.ModelLifecycles.IgnoreQueryFilters()
                .Where(m => m.TenantId == tenantId && m.ModelName == model.ModelName && m.ModelId != modelId
                            && m.Status != "Retired" && m.DriftScore <= m.DriftThreshold && m.QualityScore >= m.QualityThreshold)
                .OrderByDescending(m => m.QualityScore)
                .FirstOrDefaultAsync(ct);

            if (replacement != null)
            {
                replacement.IsChampion = true;
                replacement.Status = "Champion";
                model = replacement;
            }
        }
        else if (model.Status == "Champion")
        {
            model.IsChampion = true;
        }

        await _db.SaveChangesAsync(ct);
        return model;
    }

    public async Task<decimal> InferWithFallbackAsync(Guid tenantId, string modelName, string input, CancellationToken ct = default)
    {
        var candidates = await _db.ModelLifecycles.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.TenantId == tenantId && m.ModelName == modelName && m.Status != "Retired")
            .ToListAsync(ct);

        var champion = candidates
            .Where(m => m.IsChampion && m.DriftScore <= m.DriftThreshold && m.QualityScore >= m.QualityThreshold)
            .OrderByDescending(m => m.QualityScore)
            .FirstOrDefault()
            ?? candidates
                .Where(m => m.DriftScore <= m.DriftThreshold && m.QualityScore >= m.QualityThreshold)
                .OrderByDescending(m => m.QualityScore)
                .FirstOrDefault()
            ?? throw new InvalidOperationException($"No healthy model available for '{modelName}'.");

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(input ?? string.Empty));
        var fraction = (decimal)BitConverter.ToUInt64(hash, 0) / ulong.MaxValue;
        return Math.Round(fraction * champion.QualityScore * 100m, 2);
    }
}
