using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public interface IPhase6MfgLogisticsService
{
    Task<ProductCostEstimateEntity> RollupAndSettleCostAsync(
        Guid tenantId, string materialCode, decimal materialCost, decimal laborOverhead, decimal coProductCredit,
        decimal actualTotalCost, decimal wipAmount, decimal priceVariance, decimal usageVariance, decimal lotSizeVariance,
        bool settleToFi = true, CancellationToken ct = default);

    string GenerateSscc18(string companyPrefix, string serialRef);
    Task<SerializationEpcisEventEntity> RecordEpcis2EventAsync(
        Guid tenantId, string gtinOrMaterial, string serialNumber, string batchNumber, string bizStep, string disposition, CancellationToken ct = default);

    Task<KanbanControlCycleEntity> TriggerKanbanSignalAsync(Guid tenantId, Guid cycleId, string newStatus, CancellationToken ct = default);
    Task<DemandPlanEntity> SaveAndPublishDemandPlanAsync(Guid tenantId, string scenario, string materialCode, string period, decimal baseline, decimal manualOverride, decimal capacityHours, bool publishToMrp, CancellationToken ct = default);
    Task<(MesOutboxSyncEntity Record, bool WasDuplicate)> IngestMesOutboxAsync(Guid tenantId, string idempotencyKey, string eventType, string referenceNumber, string payloadJson, CancellationToken ct = default);

    // Wave 2 depth: variant constraint resolver
    Task<VariantSelectionSnapshotEntity> ResolveVariantAsync(Guid tenantId, string classCode, string productCode,
        IReadOnlyDictionary<string, string> selections, CancellationToken ct = default);

    // Wave 2 depth: ECM revision/effectivity and supersession
    Task<EngineeringChangeRevisionEntity> CreateEngineeringChangeRevisionAsync(Guid tenantId, string changeNumber,
        string revision, string materialCode, string bomVersion, string routingVersion,
        DateTime effectivityFrom, DateTime? effectivityTo, string createdBy, CancellationToken ct = default);
    Task<EngineeringChangeRevisionEntity> GetEffectiveRevisionAsync(Guid tenantId, string materialCode, DateTime asOfUtc, CancellationToken ct = default);
    Task<EngineeringChangeRevisionEntity> SupersedeEngineeringRevisionAsync(Guid tenantId, Guid revisionId, string supersededBy, CancellationToken ct = default);

    // Wave 2 depth: warehouse HU/LPN tree, cross-dock and kitting tasks
    Task<WarehouseHandlingUnitEntity> CreateHandlingUnitAsync(Guid tenantId, string huNumber, Guid? parentHuId,
        string materialCode, decimal quantity, string locationCode, string huType = "LPN", CancellationToken ct = default);
    Task<WarehouseTaskEntity> CreateWarehouseTaskAsync(Guid tenantId, string taskNumber, string taskType,
        string sourceHuNumber, string targetHuNumber, string materialCode, decimal quantity, CancellationToken ct = default);
    Task<WarehouseTaskEntity> CompleteWarehouseTaskAsync(Guid tenantId, Guid taskId, string completedBy, CancellationToken ct = default);

    // Wave 2 depth: full lot-recall traversal
    Task<RecallTraversalEntity> TraverseLotRecallAsync(Guid tenantId, string recallNumber, string sourceBatchNumber, CancellationToken ct = default);

    // Wave 2 depth: TMS load/rate/tender/dangerous-goods quarantine
    Task<TransportLoadEntity> CreateTransportLoadAsync(Guid tenantId, string loadNumber, string carrierCode, string mode,
        string origin, string destination, decimal weightKg, decimal volumeM3,
        bool isDangerousGoods, string dangerousGoodsClass, CancellationToken ct = default);
    Task<TransportLoadEntity> RateAndTenderTransportLoadAsync(Guid tenantId, Guid loadId, CancellationToken ct = default);
    Task<TransportLoadEntity> QuarantineTransportLoadAsync(Guid tenantId, Guid loadId, string reason, CancellationToken ct = default);
}

public class Phase6MfgLogisticsService : IPhase6MfgLogisticsService
{
    private readonly YuktiraDbContext _db;
    private readonly IPhase4FinanceService _fi;

    public Phase6MfgLogisticsService(YuktiraDbContext db, IPhase4FinanceService fi)
    {
        _db = db;
        _fi = fi;
    }

    public async Task<ProductCostEstimateEntity> RollupAndSettleCostAsync(
        Guid tenantId, string materialCode, decimal materialCost, decimal laborOverhead, decimal coProductCredit,
        decimal actualTotalCost, decimal wipAmount, decimal priceVariance, decimal usageVariance, decimal lotSizeVariance,
        bool settleToFi = true, CancellationToken ct = default)
    {
        var stdTotal = Math.Max(0m, materialCost + laborOverhead - coProductCredit);
        var totalVariance = actualTotalCost - stdTotal;
        var priceVar = Math.Round(priceVariance, 2, MidpointRounding.AwayFromZero);
        var usageVar = Math.Round(usageVariance, 2, MidpointRounding.AwayFromZero);
        var lotVar = Math.Round(lotSizeVariance, 2, MidpointRounding.AwayFromZero);
        var scrapVar = totalVariance - priceVar - usageVar - lotVar;

        var est = new ProductCostEstimateEntity
        {
            TenantId = tenantId,
            MaterialCode = materialCode,
            CostingVariant = "STD",
            MaterialCost = materialCost,
            LaborAndOverheadCost = laborOverhead,
            CoProductCredit = coProductCredit,
            StandardTotalCost = stdTotal,
            ActualTotalCost = actualTotalCost,
            PriceVariance = priceVar,
            UsageVariance = usageVar,
            LotSizeVariance = lotVar,
            ScrapVariance = scrapVar,
            WipAmount = wipAmount,
            IsSettled = settleToFi
        };
        _db.ProductCostEstimates.Add(est);
        await _db.SaveChangesAsync(ct);

        if (settleToFi && stdTotal > 0)
        {
            var lines = new List<LedgerLineInput>
            {
                new("1300", stdTotal, 0m, $"Finished Goods Std Cost {materialCode}"),
                new("5000", 0m, stdTotal, $"Factory Output Settlement {materialCode}")
            };
            if (totalVariance > 0)
            {
                lines.Add(new("5200", totalVariance, 0m, $"Production Variance Unfavorable {materialCode}"));
                lines.Add(new("5000", 0m, totalVariance, $"Variance Absorption {materialCode}"));
            }
            else if (totalVariance < 0)
            {
                var fav = Math.Abs(totalVariance);
                lines.Add(new("5000", fav, 0m, $"Variance Absorption {materialCode}"));
                lines.Add(new("5200", 0m, fav, $"Production Variance Favorable {materialCode}"));
            }

            await _fi.PostBalancedEntryAsync(tenantId, "0L", $"CO-SET-{materialCode}-{DateTime.UtcNow:yyyyMMddHHmmss}", DateTime.UtcNow, lines, ct: ct);
        }

        return est;
    }

    public string GenerateSscc18(string companyPrefix, string serialRef)
    {
        var digitsOnly = new string(("0" + companyPrefix + serialRef).Where(char.IsDigit).ToArray());
        var body17 = digitsOnly.Length >= 17 ? digitsOnly[..17] : digitsOnly.PadRight(17, '0');
        int sum = 0;
        for (int i = 0; i < 17; i++)
        {
            int d = body17[16 - i] - '0';
            sum += (i % 2 == 0) ? d * 3 : d;
        }
        int checkDigit = (10 - (sum % 10)) % 10;
        return body17 + checkDigit;
    }

    public async Task<SerializationEpcisEventEntity> RecordEpcis2EventAsync(
        Guid tenantId, string gtinOrMaterial, string serialNumber, string batchNumber, string bizStep, string disposition, CancellationToken ct = default)
    {
        var sscc = GenerateSscc18("0614141", serialNumber);
        var jsonLd = JsonSerializer.Serialize(new
        {
            context = "https://ref.gs1.org/standards/epcis/2.0.0/epcis-context.jsonld",
            type = "EPCISDocument",
            schemaVersion = "2.0",
            creationDate = DateTime.UtcNow.ToString("O"),
            epcisBody = new
            {
                eventList = new[]
                {
                    new
                    {
                        type = "ObjectEvent",
                        eventTime = DateTime.UtcNow.ToString("O"),
                        epcList = new[] { $"urn:epc:id:sgtin:{gtinOrMaterial}.{serialNumber}" },
                        action = "OBSERVE",
                        bizStep = $"https://ref.gs1.org/cbv/BizStep-{bizStep}",
                        disposition = $"https://ref.gs1.org/cbv/Disp-{disposition}"
                    }
                }
            }
        });

        var ev = new SerializationEpcisEventEntity
        {
            TenantId = tenantId,
            GtinOrMaterial = gtinOrMaterial,
            SerialNumber = serialNumber,
            BatchNumber = batchNumber,
            SsccCode = sscc,
            EventType = "ObjectEvent",
            BizStep = bizStep,
            Disposition = disposition,
            Epcis2JsonLd = jsonLd
        };
        _db.SerializationEpcisEvents.Add(ev);
        await _db.SaveChangesAsync(ct);
        return ev;
    }

    public async Task<KanbanControlCycleEntity> TriggerKanbanSignalAsync(Guid tenantId, Guid cycleId, string newStatus, CancellationToken ct = default)
    {
        var cycle = await _db.KanbanControlCycles.IgnoreQueryFilters()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Id == cycleId, ct)
            ?? throw new InvalidOperationException("Kanban cycle not found.");
        cycle.SignalStatus = newStatus;
        cycle.LastTriggeredAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return cycle;
    }

    public async Task<DemandPlanEntity> SaveAndPublishDemandPlanAsync(
        Guid tenantId, string scenario, string materialCode, string period, decimal baseline, decimal manualOverride, decimal capacityHours, bool publishToMrp, CancellationToken ct = default)
    {
        var consensus = manualOverride > 0 ? manualOverride : baseline;
        var plan = new DemandPlanEntity
        {
            TenantId = tenantId,
            ScenarioName = scenario,
            MaterialCode = materialCode,
            Period = period,
            StatisticalBaselineQty = baseline,
            ManualOverrideQty = manualOverride,
            ConsensusQty = consensus,
            RequiredCapacityHours = capacityHours,
            IsPublishedToMrp = publishToMrp
        };
        _db.DemandPlans.Add(plan);
        await _db.SaveChangesAsync(ct);
        return plan;
    }

    public async Task<(MesOutboxSyncEntity Record, bool WasDuplicate)> IngestMesOutboxAsync(
        Guid tenantId, string idempotencyKey, string eventType, string referenceNumber, string payloadJson, CancellationToken ct = default)
    {
        var existing = await _db.MesOutboxSyncs.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(x => x.TenantId == tenantId && x.IdempotencyKey == idempotencyKey, ct);
        if (existing != null)
            return (existing, true);

        var rec = new MesOutboxSyncEntity
        {
            TenantId = tenantId,
            IdempotencyKey = idempotencyKey,
            EventType = eventType.ToUpperInvariant(),
            ReferenceNumber = referenceNumber,
            PayloadJson = payloadJson,
            Status = "Processed"
        };
        _db.MesOutboxSyncs.Add(rec);
        await _db.SaveChangesAsync(ct);
        return (rec, false);
    }

    public async Task<VariantSelectionSnapshotEntity> ResolveVariantAsync(
        Guid tenantId, string classCode, string productCode,
        IReadOnlyDictionary<string, string> selections, CancellationToken ct = default)
    {
        var variantClass = await _db.VariantClasses.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(v => v.TenantId == tenantId && v.ClassCode == classCode, ct)
            ?? throw new InvalidOperationException($"Variant class '{classCode}' not found.");

        var violations = new List<string>();
        var surcharge = 0m;

        using var charsDoc = JsonDocument.Parse(string.IsNullOrWhiteSpace(variantClass.CharacteristicsJson) ? "{}" : variantClass.CharacteristicsJson);
        if (charsDoc.RootElement.ValueKind == JsonValueKind.Object)
        {
            foreach (var characteristic in charsDoc.RootElement.EnumerateObject())
            {
                var required = false;
                var charSurcharge = variantClass.OptionSurcharge;
                var options = new List<string>();

                if (characteristic.Value.ValueKind == JsonValueKind.Array)
                {
                    options.AddRange(characteristic.Value.EnumerateArray().Select(o => o.ToString()));
                }
                else if (characteristic.Value.ValueKind == JsonValueKind.Object)
                {
                    required = characteristic.Value.TryGetProperty("required", out var req) && req.ValueKind == JsonValueKind.True;
                    if (characteristic.Value.TryGetProperty("surcharge", out var sc) && sc.TryGetDecimal(out var scd))
                        charSurcharge = scd;
                    if (characteristic.Value.TryGetProperty("options", out var opts) && opts.ValueKind == JsonValueKind.Array)
                        options.AddRange(opts.EnumerateArray().Select(o => o.ToString()));
                }

                if (!selections.TryGetValue(characteristic.Name, out var selected) || string.IsNullOrWhiteSpace(selected))
                {
                    if (required)
                        violations.Add($"Required characteristic '{characteristic.Name}' is missing.");
                    continue;
                }

                if (options.Count > 0 && !options.Any(o => string.Equals(o, selected, StringComparison.OrdinalIgnoreCase)))
                {
                    violations.Add($"Value '{selected}' is not allowed for '{characteristic.Name}'.");
                    continue;
                }

                surcharge += charSurcharge;
            }
        }

        using var depsDoc = JsonDocument.Parse(string.IsNullOrWhiteSpace(variantClass.DependenciesJson) ? "[]" : variantClass.DependenciesJson);
        if (depsDoc.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var dependency in depsDoc.RootElement.EnumerateArray())
            {
                var conditionMet = true;
                if (dependency.TryGetProperty("if", out var ifClause) && ifClause.ValueKind == JsonValueKind.Object)
                {
                    foreach (var cond in ifClause.EnumerateObject())
                    {
                        if (!selections.TryGetValue(cond.Name, out var actual) || !string.Equals(actual, cond.Value.ToString(), StringComparison.OrdinalIgnoreCase))
                        {
                            conditionMet = false;
                            break;
                        }
                    }
                }

                if (conditionMet && dependency.TryGetProperty("exclude", out var excludeClause) && excludeClause.ValueKind == JsonValueKind.Object)
                {
                    foreach (var excl in excludeClause.EnumerateObject())
                        if (selections.TryGetValue(excl.Name, out var actual) && string.Equals(actual, excl.Value.ToString(), StringComparison.OrdinalIgnoreCase))
                            violations.Add($"Selection '{excl.Name}={actual}' conflicts with a variant dependency.");
                }
            }
        }

        var snapshot = new VariantSelectionSnapshotEntity
        {
            TenantId = tenantId,
            ClassCode = classCode,
            ProductCode = productCode,
            ConfigurationJson = JsonSerializer.Serialize(selections),
            ResolvedPrice = Math.Round(variantClass.BasePrice + surcharge, 2, MidpointRounding.AwayFromZero),
            IsSatisfiable = violations.Count == 0,
            ResolutionNotes = violations.Count == 0 ? "Satisfiable" : string.Join("; ", violations)
        };
        _db.VariantSelectionSnapshots.Add(snapshot);
        await _db.SaveChangesAsync(ct);
        return snapshot;
    }

    public async Task<EngineeringChangeRevisionEntity> CreateEngineeringChangeRevisionAsync(
        Guid tenantId, string changeNumber, string revision, string materialCode, string bomVersion,
        string routingVersion, DateTime effectivityFrom, DateTime? effectivityTo, string createdBy, CancellationToken ct = default)
    {
        if (effectivityTo.HasValue && effectivityTo.Value <= effectivityFrom)
            throw new InvalidOperationException("Effectivity end must be after effectivity start.");

        var overlapping = await _db.EngineeringChangeRevisions.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && r.TargetMaterialCode == materialCode && r.Status == "Released")
            .ToListAsync(ct);

        var conflict = overlapping.FirstOrDefault(r =>
            r.EffectivityFrom < (effectivityTo ?? DateTime.MaxValue) &&
            (r.EffectivityTo ?? DateTime.MaxValue) > effectivityFrom);
        if (conflict != null)
            throw new InvalidOperationException($"Effectivity overlaps released revision '{conflict.Revision}' ({conflict.EffectivityFrom:O} - {conflict.EffectivityTo:O}).");

        var entity = new EngineeringChangeRevisionEntity
        {
            TenantId = tenantId,
            ChangeNumber = changeNumber,
            Revision = revision,
            TargetMaterialCode = materialCode,
            BomVersion = bomVersion,
            RoutingVersion = routingVersion,
            EffectivityFrom = effectivityFrom,
            EffectivityTo = effectivityTo,
            Status = "Released",
            CreatedBy = createdBy
        };
        _db.EngineeringChangeRevisions.Add(entity);
        await _db.SaveChangesAsync(ct);
        return entity;
    }

    public async Task<EngineeringChangeRevisionEntity> GetEffectiveRevisionAsync(Guid tenantId, string materialCode, DateTime asOfUtc, CancellationToken ct = default)
    {
        var revision = await _db.EngineeringChangeRevisions.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.TargetMaterialCode == materialCode
                        && r.Status == "Released"
                        && r.EffectivityFrom <= asOfUtc
                        && (r.EffectivityTo == null || r.EffectivityTo >= asOfUtc))
            .OrderByDescending(r => r.EffectivityFrom)
            .FirstOrDefaultAsync(ct)
            ?? throw new InvalidOperationException($"No effective released revision for material '{materialCode}' at {asOfUtc:O}.");

        return revision;
    }

    public async Task<EngineeringChangeRevisionEntity> SupersedeEngineeringRevisionAsync(Guid tenantId, Guid revisionId, string supersededBy, CancellationToken ct = default)
    {
        var revision = await _db.EngineeringChangeRevisions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == revisionId, ct)
            ?? throw new InvalidOperationException("Engineering change revision not found.");

        if (revision.Status == "Superseded")
            return revision;

        var successor = await _db.EngineeringChangeRevisions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.TargetMaterialCode == revision.TargetMaterialCode
                                      && (r.Revision == supersededBy || r.ChangeNumber == supersededBy), ct)
            ?? throw new InvalidOperationException($"Successor revision '{supersededBy}' not found for material '{revision.TargetMaterialCode}'.");

        if (successor.EffectivityFrom < revision.EffectivityFrom)
            throw new InvalidOperationException("A revision cannot be superseded by one with earlier effectivity.");

        revision.Status = "Superseded";
        revision.SupersededBy = supersededBy;
        revision.EffectivityTo ??= successor.EffectivityFrom;
        if (revision.EffectivityTo < revision.EffectivityFrom)
            revision.EffectivityTo = revision.EffectivityFrom;

        await _db.SaveChangesAsync(ct);
        return revision;
    }

    public async Task<WarehouseHandlingUnitEntity> CreateHandlingUnitAsync(
        Guid tenantId, string huNumber, Guid? parentHuId, string materialCode, decimal quantity,
        string locationCode, string huType = "LPN", CancellationToken ct = default)
    {
        if (quantity < 0m)
            throw new InvalidOperationException("Handling unit quantity cannot be negative.");

        var duplicate = await _db.WarehouseHandlingUnits.IgnoreQueryFilters()
            .AnyAsync(h => h.TenantId == tenantId && h.HuNumber == huNumber, ct);
        if (duplicate)
            throw new InvalidOperationException($"Handling unit '{huNumber}' already exists.");

        if (parentHuId.HasValue)
            await EnsureNoHandlingUnitCycleAsync(tenantId, parentHuId.Value, null, ct);

        var hu = new WarehouseHandlingUnitEntity
        {
            TenantId = tenantId,
            HuNumber = huNumber,
            ParentHuId = parentHuId,
            MaterialCode = materialCode,
            Quantity = quantity,
            LocationCode = locationCode,
            HuType = huType.Trim().ToUpperInvariant(),
            Status = "Active"
        };
        _db.WarehouseHandlingUnits.Add(hu);
        await _db.SaveChangesAsync(ct);
        return hu;
    }

    public async Task<WarehouseTaskEntity> CreateWarehouseTaskAsync(
        Guid tenantId, string taskNumber, string taskType, string sourceHuNumber, string targetHuNumber,
        string materialCode, decimal quantity, CancellationToken ct = default)
    {
        if (quantity <= 0m)
            throw new InvalidOperationException("Warehouse task quantity must be positive.");

        var type = taskType.Trim().ToUpperInvariant();
        if (type != "CROSS_DOCK" && type != "KITTING" && type != "RECEIVING" && type != "PUTAWAY")
            throw new InvalidOperationException($"Unsupported warehouse task type '{taskType}'.");

        if (type == "CROSS_DOCK")
        {
            var source = await _db.WarehouseHandlingUnits.IgnoreQueryFilters()
                .FirstOrDefaultAsync(h => h.TenantId == tenantId && h.HuNumber == sourceHuNumber, ct)
                ?? throw new InvalidOperationException($"Source handling unit '{sourceHuNumber}' not found.");
            if (source.Quantity < quantity)
                throw new InvalidOperationException($"Source handling unit quantity {source.Quantity} is less than requested {quantity}.");
        }

        if (type == "KITTING" && string.IsNullOrWhiteSpace(targetHuNumber))
            throw new InvalidOperationException("Kitting tasks require a target handling unit.");

        var task = new WarehouseTaskEntity
        {
            TenantId = tenantId,
            TaskNumber = taskNumber,
            TaskType = type,
            SourceHuNumber = sourceHuNumber,
            TargetHuNumber = targetHuNumber,
            MaterialCode = materialCode,
            Quantity = quantity,
            Status = "Open"
        };
        _db.WarehouseTasks.Add(task);
        await _db.SaveChangesAsync(ct);
        return task;
    }

    public async Task<WarehouseTaskEntity> CompleteWarehouseTaskAsync(Guid tenantId, Guid taskId, string completedBy, CancellationToken ct = default)
    {
        var task = await _db.WarehouseTasks.IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.TenantId == tenantId && t.Id == taskId, ct)
            ?? throw new InvalidOperationException("Warehouse task not found.");

        if (task.Status == "Completed")
            return task;

        var source = await _db.WarehouseHandlingUnits.IgnoreQueryFilters()
            .FirstOrDefaultAsync(h => h.TenantId == tenantId && h.HuNumber == task.SourceHuNumber, ct);

        if (task.TaskType == "CROSS_DOCK" || task.TaskType == "KITTING")
        {
            if (source == null)
                throw new InvalidOperationException($"Source handling unit '{task.SourceHuNumber}' not found.");
            if (source.Quantity < task.Quantity)
                throw new InvalidOperationException($"Source handling unit quantity {source.Quantity} is less than task quantity {task.Quantity}.");

            source.Quantity -= task.Quantity;

            var target = await _db.WarehouseHandlingUnits.IgnoreQueryFilters()
                .FirstOrDefaultAsync(h => h.TenantId == tenantId && h.HuNumber == task.TargetHuNumber, ct);
            if (target == null)
            {
                target = new WarehouseHandlingUnitEntity
                {
                    TenantId = tenantId,
                    HuNumber = task.TargetHuNumber,
                    MaterialCode = task.MaterialCode,
                    Quantity = task.Quantity,
                    LocationCode = source.LocationCode,
                    HuType = task.TaskType == "KITTING" ? "KIT" : "LPN",
                    Status = "Active"
                };
                _db.WarehouseHandlingUnits.Add(target);
            }
            else
            {
                target.Quantity += task.Quantity;
            }

            if (source.Quantity <= 0m)
                source.Status = "Consumed";
        }

        task.Status = "Completed";
        task.AssignedTo = completedBy;
        task.CompletedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return task;
    }

    public async Task<RecallTraversalEntity> TraverseLotRecallAsync(Guid tenantId, string recallNumber, string sourceBatchNumber, CancellationToken ct = default)
    {
        var movements = await _db.BatchMovements.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.TenantId == tenantId)
            .ToListAsync(ct);

        var batchesByDocument = movements
            .Where(m => !string.IsNullOrWhiteSpace(m.DocumentNumber))
            .GroupBy(m => m.DocumentNumber)
            .ToDictionary(g => g.Key, g => g.Select(m => m.BatchNumber).Where(b => !string.IsNullOrWhiteSpace(b)).Distinct().ToList());

        var movementsByBatch = movements
            .GroupBy(m => m.BatchNumber)
            .ToDictionary(g => g.Key, g => g.ToList());

        var affectedBatches = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { sourceBatchNumber };
        var affectedLocations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<(string Batch, int Depth)>();
        queue.Enqueue((sourceBatchNumber, 0));
        var maxDepth = 0;

        while (queue.Count > 0)
        {
            var (batch, depth) = queue.Dequeue();
            maxDepth = Math.Max(maxDepth, depth);

            if (!movementsByBatch.TryGetValue(batch, out var batchMovements))
                continue;

            foreach (var movement in batchMovements)
            {
                if (!string.IsNullOrWhiteSpace(movement.ToLocation))
                    affectedLocations.Add(movement.ToLocation);
                if (!string.IsNullOrWhiteSpace(movement.FromLocation))
                    affectedLocations.Add(movement.FromLocation);

                if (string.IsNullOrWhiteSpace(movement.DocumentNumber) || !batchesByDocument.TryGetValue(movement.DocumentNumber, out var related))
                    continue;

                foreach (var relatedBatch in related)
                    if (affectedBatches.Add(relatedBatch))
                        queue.Enqueue((relatedBatch, depth + 1));
            }
        }

        var traversal = new RecallTraversalEntity
        {
            TenantId = tenantId,
            RecallNumber = recallNumber,
            SourceBatchNumber = sourceBatchNumber,
            AffectedBatchesJson = JsonSerializer.Serialize(affectedBatches),
            AffectedLocationsJson = JsonSerializer.Serialize(affectedLocations),
            Depth = maxDepth,
            Status = "Computed"
        };
        _db.RecallTraversals.Add(traversal);
        await _db.SaveChangesAsync(ct);
        return traversal;
    }

    public async Task<TransportLoadEntity> CreateTransportLoadAsync(
        Guid tenantId, string loadNumber, string carrierCode, string mode, string origin, string destination,
        decimal weightKg, decimal volumeM3, bool isDangerousGoods, string dangerousGoodsClass, CancellationToken ct = default)
    {
        var load = new TransportLoadEntity
        {
            TenantId = tenantId,
            LoadNumber = loadNumber,
            CarrierCode = carrierCode,
            Mode = mode.Trim().ToUpperInvariant(),
            Origin = origin,
            Destination = destination,
            WeightKg = weightKg,
            VolumeM3 = volumeM3,
            IsDangerousGoods = isDangerousGoods,
            DangerousGoodsClass = dangerousGoodsClass
        };

        if (isDangerousGoods && string.IsNullOrWhiteSpace(dangerousGoodsClass))
        {
            load.IsQuarantined = true;
            load.QuarantineReason = "Dangerous goods class is required before tendering.";
            load.TenderStatus = "Draft";
        }

        _db.TransportLoads.Add(load);
        await _db.SaveChangesAsync(ct);
        return load;
    }

    public async Task<TransportLoadEntity> RateAndTenderTransportLoadAsync(Guid tenantId, Guid loadId, CancellationToken ct = default)
    {
        var load = await _db.TransportLoads.IgnoreQueryFilters()
            .FirstOrDefaultAsync(l => l.TenantId == tenantId && l.Id == loadId, ct)
            ?? throw new InvalidOperationException("Transport load not found.");

        if (load.IsQuarantined)
            throw new InvalidOperationException($"Load is quarantined: {load.QuarantineReason}");

        var now = DateTime.UtcNow;
        var rates = await _db.FreightRates.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.Status == "Active" && r.CarrierCode == load.CarrierCode && r.Mode == load.Mode)
            .ToListAsync(ct);

        var rate = rates.FirstOrDefault(r =>
            r.ValidFrom <= now && r.ValidTo >= now &&
            string.Equals(r.Origin, load.Origin, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(r.Destination, load.Destination, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"No active freight rate for {load.CarrierCode} {load.Origin}->{load.Destination} ({load.Mode}).");

        load.FreightRate = Math.Round(rate.BaseRate + rate.PerKgRate * load.WeightKg, 2, MidpointRounding.AwayFromZero);
        load.Currency = rate.Currency;
        load.TenderStatus = "Tendered";
        load.TrackingStatus = "Tendered";
        await _db.SaveChangesAsync(ct);
        return load;
    }

    public async Task<TransportLoadEntity> QuarantineTransportLoadAsync(Guid tenantId, Guid loadId, string reason, CancellationToken ct = default)
    {
        var load = await _db.TransportLoads.IgnoreQueryFilters()
            .FirstOrDefaultAsync(l => l.TenantId == tenantId && l.Id == loadId, ct)
            ?? throw new InvalidOperationException("Transport load not found.");

        load.IsQuarantined = true;
        load.QuarantineReason = reason;
        load.TenderStatus = "Draft";
        await _db.SaveChangesAsync(ct);
        return load;
    }

    private async Task EnsureNoHandlingUnitCycleAsync(Guid tenantId, Guid startHuId, Guid? candidateHuId, CancellationToken ct)
    {
        var visited = new HashSet<Guid>();
        var current = (Guid?)startHuId;

        while (current.HasValue)
        {
            if (!visited.Add(current.Value))
                throw new InvalidOperationException("Handling unit parent tree contains a cycle.");
            if (candidateHuId.HasValue && current.Value == candidateHuId.Value)
                throw new InvalidOperationException("Handling unit parent tree would contain a cycle.");

            var parent = await _db.WarehouseHandlingUnits.IgnoreQueryFilters().AsNoTracking()
                .Where(h => h.TenantId == tenantId && h.Id == current.Value)
                .Select(h => h.ParentHuId)
                .FirstOrDefaultAsync(ct);
            current = parent;
        }
    }
}
