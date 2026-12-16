using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class MassChangeService : IMassChangeService
{
    private const int DefaultApprovalThreshold = 10;

    private static readonly Dictionary<string, HashSet<string>> AllowedFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MaterialMaster"] = new(StringComparer.OrdinalIgnoreCase) { "Name", "UOM", "Type", "Status" },
        ["Customer"] = new(StringComparer.OrdinalIgnoreCase) { "Name", "PaymentTerms", "Status" },
        ["Vendor"] = new(StringComparer.OrdinalIgnoreCase) { "Name", "PaymentTerms", "Status" }
    };

    private readonly YuktiraDbContext _db;

    public MassChangeService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<MassChangePreview> PreviewAsync(Guid tenantId, MassChangeRequest request,
        CancellationToken ct = default)
    {
        Validate(request);
        var rows = new List<MassChangeDiffRow>();

        foreach (var record in await LoadRecordsAsync(tenantId, request, ct))
        {
            var fields = new List<MassChangeFieldDiff>();
            foreach (var (field, after) in request.Changes)
            {
                var before = GetField(record.Entity, field);
                if (!string.Equals(before, after, StringComparison.Ordinal))
                    fields.Add(new MassChangeFieldDiff(field, before, after));
            }
            if (fields.Count > 0)
                rows.Add(new MassChangeDiffRow(record.Id, record.Reference, fields));
        }

        return new MassChangePreview(rows.Count, rows);
    }

    public async Task<MassChangeRunResult> ExecuteAsync(Guid tenantId, MassChangeRequest request,
        string actor, CancellationToken ct = default)
    {
        var preview = await PreviewAsync(tenantId, request, ct);
        var threshold = await GetThresholdAsync(ct);
        var requiresApproval = preview.Affected > threshold;

        var run = new MassChangeRunEntity
        {
            TenantId = tenantId,
            EntityType = request.EntityType,
            IdsJson = JsonSerializer.Serialize(request.Ids),
            ChangesJson = JsonSerializer.Serialize(request.Changes),
            AffectedCount = preview.Affected,
            Actor = actor,
            Status = requiresApproval ? "PendingApproval" : "Applied"
        };

        if (!requiresApproval)
        {
            run.RollbackJson = await ApplyAsync(tenantId, request, ct);
            run.AppliedAtUtc = DateTime.UtcNow;
        }

        _db.MassChangeRuns.Add(run);
        await _db.SaveChangesAsync(ct);

        return new MassChangeRunResult(run.Id, preview.Affected, requiresApproval, run.Status,
            requiresApproval
                ? $"Affected {preview.Affected} > threshold {threshold}; approval required."
                : $"Applied to {preview.Affected} record(s).");
    }

    public async Task<MassChangeRunResult> ApproveAsync(Guid tenantId, Guid runId, string actor,
        CancellationToken ct = default)
    {
        var run = await _db.MassChangeRuns.FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == runId, ct)
                  ?? throw new InvalidOperationException("Mass change run not found.");
        if (run.Status != "PendingApproval")
            return new MassChangeRunResult(run.Id, run.AffectedCount, false, run.Status, "Nothing to approve.");

        var request = new MassChangeRequest
        {
            EntityType = run.EntityType,
            Ids = JsonSerializer.Deserialize<List<Guid>>(run.IdsJson) ?? new(),
            Changes = JsonSerializer.Deserialize<Dictionary<string, string>>(run.ChangesJson) ?? new()
        };

        run.RollbackJson = await ApplyAsync(tenantId, request, ct);
        run.Status = "Applied";
        run.AppliedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return new MassChangeRunResult(run.Id, run.AffectedCount, false, run.Status,
            $"Approved by {actor}; applied to {run.AffectedCount} record(s).");
    }

    public async Task<MassChangeRunResult> RollbackAsync(Guid tenantId, Guid runId, string actor,
        CancellationToken ct = default)
    {
        var run = await _db.MassChangeRuns.FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == runId, ct)
                  ?? throw new InvalidOperationException("Mass change run not found.");
        if (run.Status != "Applied" || string.IsNullOrEmpty(run.RollbackJson) || run.RollbackJson == "{}")
            return new MassChangeRunResult(run.Id, 0, false, run.Status, "Nothing to roll back.");

        var rollback = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string?>>>(run.RollbackJson) ?? new();
        foreach (var (idText, fields) in rollback)
        {
            if (!Guid.TryParse(idText, out var id)) continue;
            var entity = await FindEntityAsync(tenantId, run.EntityType, id, ct);
            if (entity == null) continue;
            foreach (var (field, oldValue) in fields)
                SetField(entity, field, oldValue ?? "");
        }

        run.Status = "RolledBack";
        await _db.SaveChangesAsync(ct);

        return new MassChangeRunResult(run.Id, rollback.Count, false, run.Status,
            $"Rolled back by {actor}.");
    }

    public async Task<MassChangeRunInfo?> GetRunAsync(Guid tenantId, Guid runId, CancellationToken ct = default)
    {
        var run = await _db.MassChangeRuns.AsNoTracking()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == runId, ct);
        return run == null ? null : new MassChangeRunInfo(run.Id, run.EntityType, run.AffectedCount,
            run.Status, run.Actor, run.CreatedAt);
    }

    private async Task<string> ApplyAsync(Guid tenantId, MassChangeRequest request, CancellationToken ct)
    {
        var rollback = new Dictionary<string, Dictionary<string, string?>>();

        foreach (var record in await LoadRecordsAsync(tenantId, request, ct))
        {
            var fieldOld = new Dictionary<string, string?>();
            foreach (var (field, after) in request.Changes)
            {
                var before = GetField(record.Entity, field);
                if (string.Equals(before, after, StringComparison.Ordinal)) continue;
                fieldOld[field] = before;
                SetField(record.Entity, field, after);
                record.Entity.UpdatedAt = DateTime.UtcNow;
            }
            if (fieldOld.Count > 0)
                rollback[record.Id.ToString()] = fieldOld;
        }

        await _db.SaveChangesAsync(ct);
        return JsonSerializer.Serialize(rollback);
    }

    private async Task<List<(Guid Id, string Reference, EntityBase Entity)>> LoadRecordsAsync(
        Guid tenantId, MassChangeRequest request, CancellationToken ct)
    {
        var result = new List<(Guid, string, EntityBase)>();
        if (request.Ids.Count == 0) return result;

        switch (request.EntityType)
        {
            case "MaterialMaster":
                foreach (var e in await _db.MaterialMasters.Where(x => x.TenantId == tenantId && request.Ids.Contains(x.Id)).ToListAsync(ct))
                    result.Add((e.Id, e.Code, e));
                break;
            case "Customer":
                foreach (var e in await _db.Customers.Where(x => x.TenantId == tenantId && request.Ids.Contains(x.Id)).ToListAsync(ct))
                    result.Add((e.Id, e.Code, e));
                break;
            case "Vendor":
                foreach (var e in await _db.Vendors.Where(x => x.TenantId == tenantId && request.Ids.Contains(x.Id)).ToListAsync(ct))
                    result.Add((e.Id, e.Code, e));
                break;
        }
        return result;
    }

    private async Task<EntityBase?> FindEntityAsync(Guid tenantId, string entityType, Guid id, CancellationToken ct)
    {
        return entityType switch
        {
            "MaterialMaster" => await _db.MaterialMasters.FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Id == id, ct),
            "Customer" => await _db.Customers.FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Id == id, ct),
            "Vendor" => await _db.Vendors.FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Id == id, ct),
            _ => null
        };
    }

    private async Task<int> GetThresholdAsync(CancellationToken ct)
    {
        var value = await _db.SystemConfigs.AsNoTracking()
            .Where(c => c.Key == "masschange.approval_threshold")
            .Select(c => c.Value)
            .FirstOrDefaultAsync(ct);
        return int.TryParse(value, out var parsed) ? parsed : DefaultApprovalThreshold;
    }

    private static void Validate(MassChangeRequest request)
    {
        if (!AllowedFields.TryGetValue(request.EntityType ?? "", out var fields))
            throw new ArgumentException($"Unsupported entity type '{request.EntityType}'.");
        foreach (var field in request.Changes.Keys)
        {
            if (!fields.Contains(field))
                throw new ArgumentException($"Field '{field}' is not mass-changeable for {request.EntityType}.");
        }
    }

    private static string? GetField(EntityBase entity, string field) => entity.GetType().GetProperty(field)?.GetValue(entity)?.ToString();

    private static void SetField(EntityBase entity, string field, string value)
    {
        var prop = entity.GetType().GetProperty(field);
        if (prop == null || !prop.CanWrite) return;
        object? converted = prop.PropertyType == typeof(decimal)
            ? decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)
            : value;
        prop.SetValue(entity, converted);
    }
}
