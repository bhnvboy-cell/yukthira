using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public sealed class PayrollRuleSetService : IPayrollRuleSetService
{
    private readonly YuktiraDbContext _db;

    public PayrollRuleSetService(YuktiraDbContext db) => _db = db;

    private static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    private static string Sha256(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static CountryRuleSetDto ToDto(CountryRuleSetEntity e) =>
        new(e.Id, e.Country, e.RuleVersion, e.EffectiveFrom, e.EffectiveTo, e.ApprovalStatus, e.SourceReference, e.Checksum);

    public async Task<CountryRuleSetDto> RegisterRuleSetAsync(Guid tenantId, RegisterRuleSetRequest request, CancellationToken ct = default)
    {
        if (request.EffectiveTo < request.EffectiveFrom)
            throw new ArgumentException("EffectiveTo must be on or after EffectiveFrom.");
        if (string.IsNullOrWhiteSpace(request.RuleJson))
            throw new ArgumentException("RuleJson is required.");

        var checksum = Sha256(request.RuleJson);
        var existing = await _db.CountryRuleSets
            .FirstOrDefaultAsync(r => r.TenantId == tenantId
                                      && r.Country == request.Country
                                      && r.RuleVersion == request.Version, ct);
        if (existing != null)
        {
            existing.EffectiveFrom = request.EffectiveFrom;
            existing.EffectiveTo = request.EffectiveTo;
            existing.SourceReference = request.SourceReference;
            existing.RuleJson = request.RuleJson;
            existing.Checksum = checksum;
            existing.ApprovalStatus = request.ApprovalStatus;
        }
        else
        {
            existing = new CountryRuleSetEntity
            {
                TenantId = tenantId,
                Country = request.Country,
                RuleVersion = request.Version,
                EffectiveFrom = request.EffectiveFrom,
                EffectiveTo = request.EffectiveTo,
                SourceReference = request.SourceReference,
                RuleJson = request.RuleJson,
                Checksum = checksum,
                ApprovalStatus = request.ApprovalStatus
            };
            _db.CountryRuleSets.Add(existing);
        }
        await _db.SaveChangesAsync(ct);
        return ToDto(existing);
    }

    public async Task<CountryRuleSetDto?> GetEffectiveRuleSetAsync(Guid tenantId, string country, DateTime asOf, CancellationToken ct = default)
    {
        var rule = await _db.CountryRuleSets.AsNoTracking()
            .Where(r => r.TenantId == tenantId
                        && r.Country == country
                        && r.ApprovalStatus == "Approved"
                        && r.EffectiveFrom <= asOf
                        && r.EffectiveTo >= asOf)
            .OrderByDescending(r => r.EffectiveFrom)
            .ThenByDescending(r => r.RuleVersion)
            .FirstOrDefaultAsync(ct);
        return rule == null ? null : ToDto(rule);
    }

    public async Task<PayrollRunResult> RunPayrollAsync(Guid tenantId, PayrollRunRequest request, CancellationToken ct = default)
    {
        var asOf = request.AsOf;
        CountryRuleSetEntity? rule;
        if (!string.IsNullOrWhiteSpace(request.RuleSetVersion))
        {
            rule = await _db.CountryRuleSets.AsNoTracking()
                .FirstOrDefaultAsync(r => r.TenantId == tenantId
                                          && r.Country == request.Country
                                          && r.RuleVersion == request.RuleSetVersion
                                          && r.ApprovalStatus == "Approved"
                                          && r.EffectiveFrom <= asOf
                                          && r.EffectiveTo >= asOf, ct);
        }
        else
        {
            var dto = await GetEffectiveRuleSetAsync(tenantId, request.Country, asOf, ct);
            rule = dto == null ? null : await _db.CountryRuleSets.AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == dto.Id, ct);
        }
        if (rule == null)
            return new PayrollRunResult(false, null, request.Country, request.Period,
                request.RuleSetVersion, Array.Empty<PayrollRunLineDto>(),
                $"No approved {request.Country} payroll rule set is effective on {asOf:yyyy-MM-dd}.");

        var rates = ReadRates(rule.RuleJson);
        var inputHash = Sha256($"{request.Country}|{request.Period}|{rule.RuleVersion}|" +
            string.Join(";", request.Employees.OrderBy(e => e.EmployeeId).Select(e =>
                $"{e.EmployeeId}:{e.BasicPay}:{e.Allowances}:{e.IsCitizen}:{e.RetroAdjustment}")));

        var existing = await _db.PayrollRuns.AsNoTracking()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.InputHash == inputHash, ct);
        if (existing != null)
        {
            var existingLines = await _db.PayrollRunLines.AsNoTracking()
                .Where(l => l.TenantId == tenantId && l.RunId == existing.Id)
                .OrderBy(l => l.EmployeeId).ThenBy(l => l.LineCode)
                .Select(l => new PayrollRunLineDto(l.EmployeeId, l.LineCode, l.Basis, l.Rate, l.Amount, l.EmployeeOrEmployer, l.Currency))
                .ToListAsync(ct);
            return new PayrollRunResult(true, existing.Id, existing.Country, existing.Period, existing.RuleSetVersion, existingLines, null);
        }

        var run = new PayrollRunEntity
        {
            TenantId = tenantId,
            Country = request.Country,
            Period = request.Period,
            RuleSetVersion = rule.RuleVersion,
            InputHash = inputHash,
            Status = "Released"
        };
        var lines = new List<PayrollRunLineEntity>();
        var grossTotal = 0m;
        var deductionTotal = 0m;
        var netTotal = 0m;
        var currency = rates.Currency;

        foreach (var emp in request.Employees)
        {
            var gross = Round(emp.BasicPay + emp.Allowances + emp.RetroAdjustment);
            var gosiBasis = rates.GosiCap > 0 ? Math.Min(gross, rates.GosiCap) : gross;
            var employeeRate = emp.IsCitizen ? rates.GosiEmployeeRate : 0m;
            var employerRate = emp.IsCitizen ? rates.GosiEmployerRate : rates.GosiExpatEmployerRate;
            var gosiEmployee = Round(gosiBasis * employeeRate);
            var gosiEmployer = Round(gosiBasis * employerRate);
            var net = Round(gross - gosiEmployee);

            lines.Add(new PayrollRunLineEntity { TenantId = tenantId, RunId = run.Id, EmployeeId = emp.EmployeeId, LineCode = "BASIC", Basis = gross, Rate = 1m, Amount = gross, EmployeeOrEmployer = "EMPLOYEE", Currency = currency });
            if (gosiEmployee != 0)
                lines.Add(new PayrollRunLineEntity { TenantId = tenantId, RunId = run.Id, EmployeeId = emp.EmployeeId, LineCode = "GOSI_EE", Basis = gosiBasis, Rate = employeeRate, Amount = gosiEmployee, EmployeeOrEmployer = "EMPLOYEE", Currency = currency });
            if (gosiEmployer != 0)
                lines.Add(new PayrollRunLineEntity { TenantId = tenantId, RunId = run.Id, EmployeeId = emp.EmployeeId, LineCode = "GOSI_ER", Basis = gosiBasis, Rate = employerRate, Amount = gosiEmployer, EmployeeOrEmployer = "EMPLOYER", Currency = currency });
            lines.Add(new PayrollRunLineEntity { TenantId = tenantId, RunId = run.Id, EmployeeId = emp.EmployeeId, LineCode = "NET", Basis = gross, Rate = 1m, Amount = net, EmployeeOrEmployer = "EMPLOYEE", Currency = currency });

            grossTotal += gross;
            deductionTotal += gosiEmployee;
            netTotal += net;
        }

        run.GrossTotal = Round(grossTotal);
        run.DeductionTotal = Round(deductionTotal);
        run.NetTotal = Round(netTotal);
        _db.PayrollRuns.Add(run);
        _db.PayrollRunLines.AddRange(lines);
        await _db.SaveChangesAsync(ct);

        var result = lines
            .OrderBy(l => l.EmployeeId).ThenBy(l => l.LineCode)
            .Select(l => new PayrollRunLineDto(l.EmployeeId, l.LineCode, l.Basis, l.Rate, l.Amount, l.EmployeeOrEmployer, l.Currency))
            .ToList();
        return new PayrollRunResult(true, run.Id, run.Country, run.Period, run.RuleSetVersion, result, null);
    }

    public async Task<EosbAccrualResult> CalculateEosbAsync(Guid tenantId, EosbRequest request, CancellationToken ct = default)
    {
        if (request.ServiceTo < request.ServiceFrom)
            return new EosbAccrualResult(false, null, 0m, 0m, request.Currency, "ServiceTo must be on or after ServiceFrom.");
        if (request.LastWage <= 0)
            return new EosbAccrualResult(false, null, 0m, 0m, request.Currency, "Last wage must be greater than zero.");

        var months = (request.ServiceTo.Year - request.ServiceFrom.Year) * 12
                     + (request.ServiceTo.Month - request.ServiceFrom.Month);
        var dayFraction = (request.ServiceTo.Day - request.ServiceFrom.Day) / 30.4375m;
        var years = Round((months + dayFraction) / 12m);
        var first5 = Math.Min(years, 5m);
        var after5 = Math.Max(0m, years - 5m);
        var entitlementMonths = first5 * 0.5m + after5 * 1.0m;

        var factor = request.TerminationType.ToUpperInvariant() switch
        {
            "TERMINATION" or "EMPLOYER" => 1m,
            _ => years < 2m ? 0m : years < 5m ? 1m / 3m : years < 10m ? 2m / 3m : 1m
        };

        var accrual = Round(request.LastWage * entitlementMonths * factor);
        var entity = new EosbAccrualEntity
        {
            TenantId = tenantId,
            EmployeeId = request.EmployeeId,
            ServiceFrom = request.ServiceFrom,
            ServiceTo = request.ServiceTo,
            YearsOfService = Round(years),
            LastWage = request.LastWage,
            AccrualAmount = accrual,
            Currency = request.Currency,
            TerminationType = request.TerminationType.ToUpperInvariant()
        };
        _db.EosbAccruals.Add(entity);
        await _db.SaveChangesAsync(ct);
        return new EosbAccrualResult(true, entity.Id, entity.YearsOfService, accrual, request.Currency, null);
    }

    public async Task<WpsBatchResult> GenerateWpsBatchAsync(Guid tenantId, Guid runId, string formatVersion, CancellationToken ct = default)
    {
        var run = await _db.PayrollRuns.AsNoTracking()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == runId, ct);
        if (run == null)
            return new WpsBatchResult(false, null, 0, "", "Rejected", "", "Payroll run not found.");

        var lines = await _db.PayrollRunLines.AsNoTracking()
            .Where(l => l.TenantId == tenantId && l.RunId == runId && l.LineCode == "NET")
            .OrderBy(l => l.EmployeeId)
            .ToListAsync(ct);

        var sb = new StringBuilder();
        sb.AppendLine($"EDR_HEADER|SA_WPS|{run.Period}|{DateTime.UtcNow:yyyyMMdd}");
        foreach (var l in lines)
            sb.AppendLine($"EDR|{l.EmployeeId}|SAR|{l.Amount:0.00}|0.00|{l.Amount:0.00}");
        var payload = sb.ToString();
        var hash = Sha256(payload);

        var batch = await _db.WpsBatches
            .FirstOrDefaultAsync(b => b.TenantId == tenantId && b.RunId == runId && b.FormatVersion == formatVersion, ct);
        if (batch == null)
        {
            batch = new WpsBatchEntity
            {
                TenantId = tenantId,
                RunId = runId,
                FormatVersion = formatVersion
            };
            _db.WpsBatches.Add(batch);
        }
        batch.RecordCount = lines.Count;
        batch.FileHash = hash;
        batch.BankFilePayload = payload;
        batch.Status = "Generated";
        await _db.SaveChangesAsync(ct);

        return new WpsBatchResult(true, batch.Id, lines.Count, hash, batch.Status, payload, null);
    }

    private sealed record PayrollRates(
        decimal GosiEmployeeRate, decimal GosiEmployerRate, decimal GosiExpatEmployerRate,
        decimal GosiCap, string Currency);

    private static PayrollRates ReadRates(string ruleJson)
    {
        decimal Get(JsonDocument doc, string name, decimal fallback) =>
            doc.RootElement.TryGetProperty(name, out var p) && p.TryGetDecimal(out var v) ? v : fallback;
        string GetString(JsonDocument doc, string name, string fallback) =>
            doc.RootElement.TryGetProperty(name, out var p) && p.ValueKind == JsonValueKind.String ? (p.GetString() ?? fallback) : fallback;

        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(ruleJson) ? "{}" : ruleJson);
            return new PayrollRates(
                Get(doc, "gosiEmployeeRate", 0.0975m),
                Get(doc, "gosiEmployerRate", 0.1175m),
                Get(doc, "gosiExpatEmployerRate", 0.02m),
                Get(doc, "gosiCap", 45000m),
                GetString(doc, "currency", "SAR"));
        }
        catch (JsonException)
        {
            return new PayrollRates(0.0975m, 0.1175m, 0.02m, 45000m, "SAR");
        }
    }
}
