using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using YuktiraERP.Core.Contracts.Qm;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.PluginSdk;

namespace YuktiraERP.Infrastructure.Services;

/// <summary>
/// QA32 worklist, QE51N results recording and QA11 usage decision engine on the
/// existing yuktira_qm schema. Cross-module integration is event-driven via the
/// transactional outbox + in-process event bus.
/// </summary>
public class QmDepthService : IQmDepthService, IQmQueryService
{
    private readonly YuktiraDbContext _db;
    private readonly IPmCalibrationContract _calibration;
    private readonly IQmVendorRatingContract _vendorRatings;
    private readonly IOutboxService _outbox;
    private readonly IEventBusRegistry _eventBus;
    private readonly ILogger<QmDepthService>? _logger;

    public QmDepthService(
        YuktiraDbContext db,
        IPmCalibrationContract calibration,
        IQmVendorRatingContract vendorRatings,
        IOutboxService outbox,
        IEventBusRegistry eventBus,
        ILogger<QmDepthService>? logger = null)
    {
        _db = db;
        _calibration = calibration;
        _vendorRatings = vendorRatings;
        _outbox = outbox;
        _eventBus = eventBus;
        _logger = logger;
    }

    public async Task<List<QmWorklistRow>> GetWorklistAsync(QmWorklistFilter filter, Guid tenantId, CancellationToken ct = default)
    {
        var query = _db.InspectionLots
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(l => l.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(filter.OriginCode))
            query = query.Where(l => l.OriginCode == filter.OriginCode);
        if (!string.IsNullOrWhiteSpace(filter.Plant))
            query = query.Where(l => l.Plant == filter.Plant);
        if (!string.IsNullOrWhiteSpace(filter.MaterialCode))
            query = query.Where(l => l.MaterialCode == filter.MaterialCode);
        if (!string.IsNullOrWhiteSpace(filter.BatchNumber))
            query = query.Where(l => l.BatchNumber == filter.BatchNumber);
        if (!string.IsNullOrWhiteSpace(filter.TrafficLight))
            query = query.Where(l => l.TrafficLight == filter.TrafficLight.ToUpper());
        if (!string.IsNullOrWhiteSpace(filter.SystemStatus))
            query = query.Where(l => l.SystemStatus == filter.SystemStatus);
        if (!string.IsNullOrWhiteSpace(filter.SourceReference))
            query = query.Where(l => l.SourceReferenceNumber == filter.SourceReference);

        var max = filter.MaxHits <= 0 ? 100 : Math.Min(filter.MaxHits, 500);

        var lots = await query
            .OrderByDescending(l => l.CreatedAt)
            .Take(max)
            .ToListAsync(ct);

        return lots.Select(l => new QmWorklistRow
        {
            Id = l.Id,
            LotNumber = l.LotNumber,
            OriginCode = l.OriginCode,
            OriginDescription = QmOrigins.Describe(l.OriginCode),
            SourceModule = l.SourceModule,
            SourceReferenceId = l.SourceReferenceId,
            SourceReferenceNumber = l.SourceReferenceNumber,
            MaterialCode = l.MaterialCode,
            MaterialName = l.MaterialName,
            BatchNumber = l.BatchNumber,
            Plant = l.Plant,
            LotQty = l.LotQty,
            Uom = l.BaseUOM,
            SystemStatus = l.SystemStatus,
            TrafficLight = l.TrafficLight,
            StartDate = l.StartDate,
            EndDate = l.EndDate
        }).ToList();
    }

    public async Task<QmLotResultsView?> GetLotResultsAsync(Guid lotId, Guid tenantId, CancellationToken ct = default)
    {
        var lot = await _db.InspectionLots
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(l => l.Id == lotId && l.TenantId == tenantId, ct);
        if (lot == null) return null;

        var planId = ResolvePlanId(lot);
        var characteristics = planId.HasValue
            ? await _db.QmInspectionPlanMics
                .IgnoreQueryFilters()
                .Where(m => m.TenantId == tenantId && m.PlanHeaderId == planId.Value)
                .OrderBy(m => m.CharacteristicNo)
                .ToListAsync(ct)
            : new List<QmInspectionPlanMicEntity>();

        var results = await _db.InspectionResults
            .IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && (r.LotId == lotId || r.LotNumber == lot.LotNumber))
            .ToListAsync(ct);

        var views = new List<QmCharacteristicView>();
        foreach (var mic in characteristics)
        {
            var result = results.FirstOrDefault(r => r.PlanCharId == mic.Id)
                ?? results.FirstOrDefault(r => r.Characteristic == mic.MicCode);

            string? calStatus = null;
            bool? calValid = null;
            if (!string.IsNullOrWhiteSpace(mic.RequiredEquipmentId))
            {
                var status = await _calibration.GetStatusAsync(mic.RequiredEquipmentId, DateTime.UtcNow, ct);
                calStatus = status?.Status;
                calValid = status?.IsValid;
            }

            views.Add(new QmCharacteristicView
            {
                PlanCharId = mic.Id,
                SequenceNo = mic.CharacteristicNo,
                MicCode = mic.MicCode,
                ShortText = mic.ShortText,
                CharType = mic.CharType,
                Uom = mic.Uom,
                LowerSpec = mic.LowerSpec,
                UpperSpec = mic.UpperSpec,
                TargetValue = mic.TargetValue,
                AllowedValuesJson = mic.AllowedValuesJson,
                IsMandatory = mic.IsMandatory,
                RequiredEquipmentId = mic.RequiredEquipmentId,
                EquipmentCalibrationValid = calValid,
                EquipmentCalibrationStatus = calStatus,
                ResultId = result?.Id,
                NumericValue = result?.NumericValue,
                QualitativeValue = result?.QualitativeValue,
                Valuation = result?.Valuation ?? "PENDING",
                DefectCode = result?.DefectCode ?? "",
                InspectorUserId = result?.InspectorUserId ?? result?.InspectorID ?? "",
                RecordedAt = result?.RecordedAt,
                Remarks = result?.InspectorNotes ?? ""
            });
        }

        return new QmLotResultsView
        {
            LotId = lot.Id,
            LotNumber = lot.LotNumber,
            MaterialCode = lot.MaterialCode,
            MaterialName = lot.MaterialName,
            BatchNumber = lot.BatchNumber,
            Plant = lot.Plant,
            LotQty = lot.LotQty,
            Uom = lot.BaseUOM,
            SystemStatus = lot.SystemStatus,
            TrafficLight = lot.TrafficLight,
            InspectionPlanId = planId,
            Characteristics = views,
            DefectCodes = results.Where(r => !string.IsNullOrWhiteSpace(r.DefectCode))
                .Select(r => r.DefectCode).Distinct().ToList(),
            AllMandatoryRecorded = views.Where(v => v.IsMandatory).All(v => v.Valuation != "PENDING")
        };
    }

    public async Task<QmResultRecordResponse> RecordResultAsync(Guid lotId, QmResultRecordRequest request, Guid tenantId, CancellationToken ct = default)
    {
        var response = new QmResultRecordResponse();

        var lot = await _db.InspectionLots
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(l => l.Id == lotId && l.TenantId == tenantId, ct);
        if (lot == null)
        {
            response.Errors.Add("Inspection lot not found.");
            return response;
        }

        if (lot.SystemStatus == "UD")
        {
            response.Errors.Add("Results cannot be recorded after the usage decision.");
            return response;
        }

        QmInspectionPlanMicEntity? mic = null;
        if (request.PlanCharId.HasValue)
        {
            mic = await _db.QmInspectionPlanMics
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(m => m.Id == request.PlanCharId.Value && m.TenantId == tenantId, ct);

            if (mic == null)
            {
                response.Errors.Add("Inspection plan characteristic not found.");
                return response;
            }
        }

        var equipmentId = mic?.RequiredEquipmentId;
        if (string.IsNullOrWhiteSpace(equipmentId)) equipmentId = request.EquipmentIdUsed;

        if (!string.IsNullOrWhiteSpace(equipmentId))
        {
            var calibration = await _calibration.GetStatusAsync(equipmentId, DateTime.UtcNow, ct);
            response.CalibrationValid = calibration?.IsValid == true;
            if (!response.CalibrationValid)
            {
                response.Errors.Add(
                    $"ALCOA+ compliance block: test equipment '{equipmentId}' is {calibration?.Status ?? "UNKNOWN"} " +
                    "(out of calibration or overdue). Result entry is not permitted.");
                return response;
            }
        }

        var numeric = request.NumericValue;
        var qualitative = request.QualitativeValue;
        var hasDefect = !string.IsNullOrWhiteSpace(request.DefectCode);

        bool passed;
        if (mic != null && mic.IsQuantitative || numeric.HasValue)
        {
            var value = numeric ?? 0m;
            passed = (mic?.LowerSpec == null || value >= mic.LowerSpec)
                && (mic?.UpperSpec == null || value <= mic.UpperSpec);
        }
        else
        {
            passed = string.IsNullOrWhiteSpace(qualitative)
                || IsAllowedValue(mic?.AllowedValuesJson, qualitative);
        }

        if (hasDefect) passed = false;

        var valuation = passed ? "ACCEPTED" : "REJECTED";

        var result = await _db.InspectionResults
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId
                && (r.LotId == lotId || r.LotNumber == lot.LotNumber)
                && ((request.PlanCharId.HasValue && r.PlanCharId == request.PlanCharId)
                    || (!request.PlanCharId.HasValue && r.Characteristic == (mic != null ? mic.ShortText : ""))), ct);

        var isNew = result == null;
        result ??= new InspectionResultEntity
        {
            TenantId = tenantId,
            LotId = lotId,
            LotNumber = lot.LotNumber,
            PlanCharId = request.PlanCharId,
            BatchNumber = lot.BatchNumber,
            Characteristic = mic?.ShortText ?? "Manual characteristic"
        };

        result.LotId = lotId;
        result.PlanCharId = request.PlanCharId;
        result.NumericValue = numeric;
        result.QualitativeValue = qualitative;
        result.MeasuredValue = numeric ?? 0m;
        result.Result = numeric?.ToString("0.######") ?? qualitative ?? "";
        result.TargetMin = mic?.LowerSpec ?? 0m;
        result.TargetMax = mic?.UpperSpec ?? 0m;
        result.Specification = mic != null ? $"{mic.LowerSpec} .. {mic.UpperSpec} {mic.Uom}" : "";
        result.Unit = mic?.Uom ?? "";
        result.Valuation = valuation;
        result.Evaluation = passed ? "Pass" : "Fail";
        result.Status = passed ? "Recorded" : "Rejected";
        result.DefectCode = request.DefectCode ?? "";
        result.EquipmentIdUsed = equipmentId ?? "";
        result.InspectorID = request.InspectorUserId;
        result.InspectorUserId = request.InspectorUserId;
        result.InspectorNotes = request.Remarks ?? "";
        result.RecordedAt = DateTime.UtcNow;
        result.UpdatedAt = DateTime.UtcNow;

        if (isNew)
        {
            _db.InspectionResults.Add(result);
            lot.Inspected++;
        }

        if (passed) lot.Passed++;
        else lot.Failed++;

        var allResults = await _db.InspectionResults
            .IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && (r.LotId == lotId || r.LotNumber == lot.LotNumber))
            .ToListAsync(ct);

        if (isNew) allResults.Add(result);

        var planId = ResolvePlanId(lot);
        var mandatoryMicIds = planId.HasValue
            ? await _db.QmInspectionPlanMics
                .IgnoreQueryFilters()
                .Where(m => m.TenantId == tenantId && m.PlanHeaderId == planId.Value && m.IsMandatory)
                .Select(m => m.Id)
                .ToListAsync(ct)
            : new List<Guid>();

        var recordedMandatory = mandatoryMicIds.Count(id => allResults.Any(r => r.PlanCharId == id));
        var allMandatoryRecorded = mandatoryMicIds.Count > 0 && recordedMandatory >= mandatoryMicIds.Count;

        var hasRejected = allResults.Any(r => r.Valuation == "REJECTED") || !passed;

        lot.TrafficLight = hasRejected ? "RED" : (allMandatoryRecorded ? "GREEN" : "YELLOW");
        lot.SystemStatus = allMandatoryRecorded ? "CALC" : "INSP";
        lot.UpdatedAt = DateTime.UtcNow;

        AddAudit(tenantId, "InspectionResult", result.Id, passed ? "RESULT_ACCEPTED" : "RESULT_REJECTED",
            request.InspectorUserId, new { result.Characteristic, result.NumericValue, result.QualitativeValue, result.DefectCode });

        await _db.SaveChangesAsync(ct);

        response.Success = true;
        response.ResultId = result.Id;
        response.Valuation = valuation;
        response.TrafficLight = lot.TrafficLight;

        if (!passed)
        {
            var evt = new QualityDefectDetectedEvent(
                lot.Id, lot.LotNumber, lot.Plant, lot.MaterialCode, lot.BatchNumber,
                request.DefectCode ?? mic?.MicCode ?? "UNSPECIFIED",
                "MAJOR", lot.SourceReferenceNumber,
                lot.OriginCode is QmOrigins.InProcess or QmOrigins.AfterProduction ? lot.SourceReferenceId : null);

            await PublishAsync(evt, lot.Id, tenantId, new List<string>());
        }

        return response;
    }

    public async Task<QmUsageDecisionPreview?> GetUsageDecisionPreviewAsync(Guid lotId, Guid tenantId, CancellationToken ct = default)
    {
        var lot = await _db.InspectionLots
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(l => l.Id == lotId && l.TenantId == tenantId, ct);
        if (lot == null) return null;

        var results = await _db.InspectionResults
            .IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && (r.LotId == lotId || r.LotNumber == lot.LotNumber))
            .ToListAsync(ct);

        var rejected = results.Any(r => r.Valuation == "REJECTED");
        var score = results.Count == 0 ? 0m : Math.Round(results.Count(r => r.Valuation == "ACCEPTED") * 100m / results.Count, 2);
        var totalQty = lot.LotQty > 0 ? lot.LotQty : ParseQuantity(lot.Quantity);
        var unrestricted = rejected ? 0m : totalQty;
        var blocked = rejected ? totalQty : 0m;
        var testCount = results.Count;
        var hours = Math.Round(testCount * 0.25m, 2);
        var appraisal = Math.Round((testCount * 5m) + (hours * 50m), 2);

        return new QmUsageDecisionPreview
        {
            LotId = lot.Id,
            LotNumber = lot.LotNumber,
            LotQty = totalQty,
            Uom = lot.BaseUOM,
            AllMandatoryRecorded = results.Count > 0 && results.All(r => r.Valuation != "PENDING"),
            HasRejectedCharacteristics = rejected,
            SuggestedQualityScore = score,
            StockMovements = new List<QmStockMovementPreview>
            {
                new() { MovementType = "321", FromStockType = "QualityInspection", ToStockType = "Unrestricted", Quantity = unrestricted },
                new() { MovementType = "343", FromStockType = "QualityInspection", ToStockType = "Blocked", Quantity = blocked },
                new() { MovementType = "551", FromStockType = "QualityInspection", ToStockType = "Scrapped", Quantity = 0m }
            },
            FinancialPostings = appraisal > 0
                ? new List<QmFinancialPostingPreview>
                {
                    new() { AccountCode = "591000", AccountName = "Quality Appraisal Cost", Debit = appraisal, Credit = 0m },
                    new() { AccountCode = "610000", AccountName = "Cost Center Allocation", Debit = 0m, Credit = appraisal }
                }
                : new List<QmFinancialPostingPreview>()
        };
    }

    public async Task<QmUsageDecisionResponse> PostUsageDecisionAsync(Guid lotId, QmUsageDecisionRequest request, Guid tenantId, CancellationToken ct = default)
    {
        var response = new QmUsageDecisionResponse();

        var lot = await _db.InspectionLots
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(l => l.Id == lotId && l.TenantId == tenantId, ct);
        if (lot == null)
        {
            response.Errors.Add("Inspection lot not found.");
            return response;
        }

        var existingUd = await _db.UsageDecisions
            .IgnoreQueryFilters()
            .AnyAsync(u => u.TenantId == tenantId && (u.LotId == lotId || u.LotNumber == lot.LotNumber), ct);
        if (existingUd || lot.SystemStatus == "UD")
        {
            response.Errors.Add("A usage decision has already been posted for this lot.");
            return response;
        }

        var udCode = NormalizeUdCode(request.UdCode);
        if (udCode == null)
        {
            response.Errors.Add("UD code must be ACCEPT, REJECT or CONDITIONAL.");
            return response;
        }

        var totalQty = lot.LotQty > 0 ? lot.LotQty : ParseQuantity(lot.Quantity);
        var split = request.UnrestrictedQty + request.BlockedQty + request.ScrapQty + request.SampleQty;

        if (totalQty > 0 && Math.Abs(split - totalQty) > 0.0001m)
        {
            response.Errors.Add($"Stock split ({split:0.####}) must equal lot quantity ({totalQty:0.####}).");
            return response;
        }

        if (totalQty <= 0 && split <= 0)
        {
            response.Errors.Add("Stock split must be greater than zero.");
            return response;
        }

        if (totalQty <= 0 && split > 0) lot.LotQty = split;

        var results = await _db.InspectionResults
            .IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && (r.LotId == lotId || r.LotNumber == lot.LotNumber))
            .ToListAsync(ct);

        var anyRejected = results.Any(r => r.Valuation == "REJECTED");
        var qualityScore = request.QualityScore;
        if (qualityScore <= 0)
        {
            qualityScore = results.Count == 0
                ? 0m
                : Math.Round(results.Count(r => r.Valuation == "ACCEPTED") * 100m / results.Count, 2);
        }

        var user = string.IsNullOrWhiteSpace(request.DecidedByUserId) ? "system" : request.DecidedByUserId;
        var trafficLight = anyRejected || udCode == "REJECT"
            ? "RED"
            : (udCode == "ACCEPT" ? "GREEN" : "YELLOW");

        var ud = new UsageDecisionEntity
        {
            TenantId = tenantId,
            LotId = lotId,
            LotNumber = lot.LotNumber,
            MaterialName = lot.MaterialName,
            UDCode = udCode,
            Decision = udCode,
            QualityScore = qualityScore,
            InspectorID = user,
            DecidedByUserId = user,
            UnrestrictedStock = request.UnrestrictedQty,
            BlockedStock = request.BlockedQty,
            ScrapQuantity = request.ScrapQty,
            SampleQty = request.SampleQty,
            SledBbdDate = request.SledBbdDate,
            DecidedAt = DateTime.UtcNow,
            DecisionDate = DateTime.UtcNow,
            Notes = request.Notes ?? ""
        };

        _db.UsageDecisions.Add(ud);

        lot.Status = "UsageDecisionCompleted";
        lot.SystemStatus = "UD";
        lot.TrafficLight = trafficLight;
        lot.EndDate = DateTime.UtcNow;
        lot.UpdatedAt = DateTime.UtcNow;

        AddAudit(tenantId, "UsageDecision", ud.Id, "UD_POSTED", user, new
        {
            udCode,
            request.UnrestrictedQty,
            request.BlockedQty,
            request.ScrapQty,
            request.SampleQty,
            trafficLight
        });

        await _db.SaveChangesAsync(ct);

        var unitCost = await _db.StockBalances
            .IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId
                && s.MaterialCode == lot.MaterialCode
                && s.BatchNumber == lot.BatchNumber
                && s.Plant == lot.Plant
                && s.StockType == "QualityInspection")
            .Select(s => s.UnitPrice)
            .FirstOrDefaultAsync(ct);

        var evt = new UsageDecisionPostedEvent(
            lot.Id,
            lot.LotNumber,
            lot.MaterialId ?? Guid.Empty,
            lot.MaterialCode,
            lot.BatchNumber,
            lot.Plant,
            request.UnrestrictedQty,
            request.BlockedQty,
            request.ScrapQty,
            request.SampleQty,
            request.SledBbdDate,
            udCode,
            qualityScore,
            unitCost,
            string.IsNullOrWhiteSpace(request.CostCenter) ? "QM-CC" : request.CostCenter!,
            request.TestCount > 0 ? request.TestCount : results.Count,
            request.InspectionHours > 0 ? request.InspectionHours : Math.Round(results.Count * 0.25m, 2));

        await PublishAsync(evt, lot.Id, tenantId, response.Warnings);

        if (lot.OriginCode == QmOrigins.GoodsReceipt && lot.VendorOrCustomerId.HasValue)
        {
            try
            {
                await _vendorRatings.ApplyInspectionOutcomeAsync(
                    lot.VendorOrCustomerId.Value, tenantId, udCode != "REJECT" && !anyRejected, qualityScore, ct);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Failed to update vendor quality rating for lot {LotNumber}", lot.LotNumber);
                response.Warnings.Add("Vendor quality rating could not be updated.");
            }
        }

        response.Success = true;
        response.LotStatus = lot.Status;
        response.TrafficLight = trafficLight;
        response.EventId = evt.EventId;
        return response;
    }

    public async Task<QmPlanView> CreatePlanAsync(QmPlanCreateRequest request, Guid tenantId, CancellationToken ct = default)
    {
        var groupKey = string.IsNullOrWhiteSpace(request.MaterialCode) ? request.MaterialId : request.MaterialCode;
        var existingCounters = await _db.QmInspectionPlanHeaders
            .IgnoreQueryFilters()
            .Where(p => p.TenantId == tenantId && p.GroupKey == groupKey)
            .Select(p => p.GroupCounter)
            .ToListAsync(ct);

        var header = new QmInspectionPlanHeaderEntity
        {
            TenantId = tenantId,
            GroupKey = groupKey,
            GroupCounter = existingCounters.Count == 0 ? 1 : existingCounters.Max() + 1,
            PlantId = request.PlantCode,
            MaterialId = string.IsNullOrWhiteSpace(request.MaterialId) ? request.MaterialCode : request.MaterialId,
            Usage = request.InspectionOrigin,
            OverallStatus = "4",
            Description = request.Description ?? $"Plan {request.Revision} for {groupKey}",
            ValidFrom = DateTime.UtcNow
        };

        _db.QmInspectionPlanHeaders.Add(header);

        var operation = new QmInspectionPlanOperationEntity
        {
            TenantId = tenantId,
            PlanHeaderId = header.Id,
            OperationNo = "0010",
            OperationDescription = "QM Inspection",
            BaseQuantity = 1
        };

        _db.QmInspectionPlanOperations.Add(operation);

        foreach (var c in request.Characteristics.OrderBy(c => c.SequenceNo))
        {
            _db.QmInspectionPlanMics.Add(new QmInspectionPlanMicEntity
            {
                TenantId = tenantId,
                PlanHeaderId = header.Id,
                OperationId = operation.Id,
                CharacteristicNo = c.SequenceNo,
                MicCode = c.MicCode,
                MicPlantId = request.PlantCode,
                MicVersion = 1,
                IsQuantitative = c.CharType.Contains("QUANT", StringComparison.OrdinalIgnoreCase),
                ShortText = c.ShortText,
                CharType = c.CharType,
                Uom = c.Uom,
                LowerSpec = c.LowerSpec,
                UpperSpec = c.UpperSpec,
                TargetValue = c.TargetValue,
                AllowedValuesJson = c.AllowedValuesJson,
                RequiredEquipmentId = c.RequiredEquipmentId,
                IsMandatory = c.IsMandatory
            });
        }

        await _db.SaveChangesAsync(ct);
        return await BuildPlanViewAsync(header.Id, tenantId, ct);
    }

    public async Task<List<QmPlanView>> GetPlansAsync(Guid tenantId, string? plant, string? materialCode, CancellationToken ct = default)
    {
        var query = _db.QmInspectionPlanHeaders
            .IgnoreQueryFilters()
            .Where(p => p.TenantId == tenantId);

        if (!string.IsNullOrWhiteSpace(plant))
            query = query.Where(p => p.PlantId == plant);
        if (!string.IsNullOrWhiteSpace(materialCode))
            query = query.Where(p => p.MaterialId == materialCode);

        var ids = await query.OrderByDescending(p => p.ValidFrom).Select(p => p.Id).Take(200).ToListAsync(ct);

        var plans = new List<QmPlanView>();
        foreach (var id in ids)
            plans.Add(await BuildPlanViewAsync(id, tenantId, ct));

        return plans;
    }

    public async Task<QmCoaView?> GenerateCertificateOfAnalysisAsync(Guid lotId, Guid tenantId, CancellationToken ct = default)
    {
        var view = await GetLotResultsAsync(lotId, tenantId, ct);
        if (view == null) return null;

        var overallRejected = view.Characteristics.Any(c => c.Valuation == "REJECTED");

        return new QmCoaView
        {
            LotId = view.LotId,
            LotNumber = view.LotNumber,
            MaterialCode = view.MaterialCode,
            MaterialName = view.MaterialName,
            BatchNumber = view.BatchNumber,
            Plant = view.Plant,
            OverallResult = overallRejected ? "REJECTED" : "PASSED",
            Lines = view.Characteristics.Select(c => new QmCoaLine
            {
                MicCode = c.MicCode,
                ShortText = c.ShortText,
                Uom = c.Uom,
                LowerSpec = c.LowerSpec,
                UpperSpec = c.UpperSpec,
                NumericValue = c.NumericValue,
                QualitativeValue = c.QualitativeValue,
                Valuation = c.Valuation
            }).ToList()
        };
    }

    public async Task<QmNotificationView> CreateNotificationAsync(QmNotificationCreateRequest request, Guid tenantId, CancellationToken ct = default)
    {
        var notification = new QualityNotificationEntity
        {
            TenantId = tenantId,
            NotificationNumber = $"QN-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(1000, 9999)}",
            NotificationType = request.DefectCategory switch
            {
                "VENDOR" => "Q1",
                "CUSTOMER" => "Q3",
                _ => "Q2"
            },
            DefectCategory = request.DefectCategory,
            LotId = request.LotId,
            ReferenceEntityId = request.ReferenceEntityId,
            MaterialCode = request.MaterialCode,
            BatchNumber = request.BatchNumber,
            Batch = request.BatchNumber,
            Plant = request.Plant,
            DefectCode = request.DefectCode,
            Description = request.Description,
            RootCause = request.RootCause ?? "",
            CorrectiveAction = request.CorrectiveAction ?? "",
            Priority = request.Priority,
            Status = "NEW",
            CreatedBy = request.CreatedBy
        };

        _db.QualityNotifications.Add(notification);
        AddAudit(tenantId, "QualityNotification", notification.Id, "NOTIFICATION_CREATED",
            request.CreatedBy, new { notification.DefectCategory, notification.DefectCode, request.LotId });
        await _db.SaveChangesAsync(ct);

        return new QmNotificationView
        {
            Id = notification.Id,
            NotificationNumber = notification.NotificationNumber,
            LotId = notification.LotId,
            DefectCategory = notification.DefectCategory,
            ReferenceEntityId = notification.ReferenceEntityId,
            Status = notification.Status,
            DefectCode = notification.DefectCode,
            Description = notification.Description,
            RootCause = notification.RootCause,
            CorrectiveAction = notification.CorrectiveAction
        };
    }

    public Task<QmVendorRatingView?> GetVendorRatingAsync(Guid vendorId, Guid tenantId, CancellationToken ct = default)
        => _vendorRatings.GetVendorRatingAsync(vendorId, tenantId, ct);

    public async Task<bool> IsBatchReleasedAsync(string batchNumber, string plantCode, Guid tenantId, CancellationToken ct = default)
    {
        var lot = await _db.InspectionLots
            .IgnoreQueryFilters()
            .Where(l => l.TenantId == tenantId && l.BatchNumber == batchNumber && l.Plant == plantCode)
            .OrderByDescending(l => l.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (lot == null) return false;

        var ud = await _db.UsageDecisions
            .IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && (u.LotId == lot.Id || u.LotNumber == lot.LotNumber))
            .OrderByDescending(u => u.DecisionDate)
            .FirstOrDefaultAsync(ct);

        return ud != null
            && ud.UDCode.StartsWith("ACCEPT", StringComparison.OrdinalIgnoreCase)
            && lot.TrafficLight != "RED";
    }

    private async Task<QmPlanView> BuildPlanViewAsync(Guid planId, Guid tenantId, CancellationToken ct)
    {
        var header = await _db.QmInspectionPlanHeaders
            .IgnoreQueryFilters()
            .FirstAsync(p => p.Id == planId && p.TenantId == tenantId, ct);

        var mics = await _db.QmInspectionPlanMics
            .IgnoreQueryFilters()
            .Where(m => m.TenantId == tenantId && m.PlanHeaderId == planId)
            .OrderBy(m => m.CharacteristicNo)
            .ToListAsync(ct);

        return new QmPlanView
        {
            Id = header.Id,
            TenantId = header.TenantId,
            GroupKey = header.GroupKey,
            GroupCounter = header.GroupCounter,
            PlantId = header.PlantId,
            MaterialId = header.MaterialId,
            MaterialCode = header.MaterialId,
            InspectionOrigin = header.Usage,
            Revision = header.GroupCounter.ToString(),
            OverallStatus = header.OverallStatus,
            Description = header.Description,
            ValidFrom = header.ValidFrom,
            ValidTo = header.ValidTo,
            Characteristics = mics.Select(m => new QmPlanCharacteristicView
            {
                Id = m.Id,
                SequenceNo = m.CharacteristicNo,
                MicCode = m.MicCode,
                ShortText = m.ShortText,
                CharType = m.CharType,
                Uom = m.Uom,
                LowerSpec = m.LowerSpec,
                UpperSpec = m.UpperSpec,
                TargetValue = m.TargetValue,
                AllowedValuesJson = m.AllowedValuesJson,
                RequiredEquipmentId = m.RequiredEquipmentId,
                IsMandatory = m.IsMandatory
            }).ToList()
        };
    }

    private async Task PublishAsync<TEvent>(TEvent evt, Guid aggregateId, Guid tenantId, List<string> warnings)
        where TEvent : YuktiraERP.Core.Domain.Common.IDomainEvent
    {
        try
        {
            await _outbox.EnqueueAsync(evt, aggregateId.ToString(), tenantId);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Failed to enqueue QM outbox event {EventType}", evt.EventType);
            warnings.Add("Event could not be persisted to the outbox.");
        }

        try
        {
            await _eventBus.PublishAsync(evt);
        }
        catch (Exception ex)
        {
            _logger?.LogError(ex, "Downstream QM integration failed for {EventType}", evt.EventType);
            warnings.Add($"Downstream integration failed: {ex.Message}");
        }
    }

    private void AddAudit(Guid tenantId, string entityType, Guid entityId, string action, string userId, object details)
    {
        _db.QmAuditLogs.Add(new QmAuditLogEntity
        {
            TenantId = tenantId,
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            UserId = string.IsNullOrWhiteSpace(userId) ? "system" : userId,
            DetailsJson = JsonSerializer.Serialize(details),
            OccurredAtUtc = DateTime.UtcNow
        });
    }

    private static Guid? ResolvePlanId(InspectionLotEntity lot)
    {
        if (lot.InspectionPlanId.HasValue) return lot.InspectionPlanId;
        return Guid.TryParse(lot.InspectionPlanID, out var parsed) ? parsed : null;
    }

    private static decimal ParseQuantity(string? quantity)
        => decimal.TryParse(quantity, out var value) ? value : 0m;

    private static string? NormalizeUdCode(string? value)
    {
        var code = (value ?? "").Trim().ToUpperInvariant();
        return code switch
        {
            "ACCEPT" or "ACCEPTED" or "A" => "ACCEPT",
            "REJECT" or "REJECTED" or "R" => "REJECT",
            "CONDITIONAL" or "C" => "CONDITIONAL",
            _ => null
        };
    }

    private static bool IsAllowedValue(string? allowedValuesJson, string value)
    {
        if (string.IsNullOrWhiteSpace(allowedValuesJson)) return true;

        try
        {
            using var doc = JsonDocument.Parse(allowedValuesJson);
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                return doc.RootElement.EnumerateArray()
                    .Any(e => string.Equals(e.GetString(), value, StringComparison.OrdinalIgnoreCase));
            }
        }
        catch (JsonException)
        {
            // Fall through to a simple contains check for non-JSON catalogs.
        }

        return allowedValuesJson.Contains(value, StringComparison.OrdinalIgnoreCase);
    }
}
