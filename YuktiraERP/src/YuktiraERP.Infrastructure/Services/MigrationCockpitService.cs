using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class MigrationCockpitService : IMigrationCockpitService
{
    private static readonly Dictionary<string, ObjectSpec> Supported = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MaterialMaster"] = new(new[] { "Code", "Name" },
            new[] { "Code", "Name", "UOM", "Price", "Type", "Status" }, "Price"),
        ["Customer"] = new(new[] { "Code", "Name" },
            new[] { "Code", "Name", "PaymentTerms", "CreditLimit", "Phone", "Status" }, "CreditLimit"),
        ["Vendor"] = new(new[] { "Code", "Name" },
            new[] { "Code", "Name", "PaymentTerms", "TaxId", "Phone", "Status" }, null)
    };

    private readonly YuktiraDbContext _db;
    private readonly IExcelPasteService _paste;

    public MigrationCockpitService(YuktiraDbContext db, IExcelPasteService paste)
    {
        _db = db;
        _paste = paste;
    }

    private sealed record ObjectSpec(string[] Required, string[] Allowed, string? ValueField);

    private sealed record StagedRow(int RowNumber, Dictionary<string, string> Values, List<string> Errors);

    public async Task<MigrationLoadInfo> StageAsync(Guid tenantId, string objectType, string sourceFileName,
        string csvText, Dictionary<string, string> mapping, string actor, CancellationToken ct = default)
    {
        if (!Supported.TryGetValue(objectType, out var spec))
            throw new ArgumentException($"Unsupported object type '{objectType}'.");
        foreach (var required in spec.Required)
        {
            if (!mapping.ContainsKey(required))
                throw new ArgumentException($"Mapping must map required field '{required}'.");
        }
        foreach (var target in mapping.Keys)
        {
            if (!spec.Allowed.Contains(target, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException($"Field '{target}' is not migratable for {objectType}.");
        }

        var parsed = _paste.ParseLineItemsFromCsv(csvText, mapping.Values.Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        if (parsed.FileErrors.Count > 0)
            throw new ArgumentException(string.Join("; ", parsed.FileErrors));

        var staged = new List<StagedRow>();
        foreach (var row in parsed.Rows)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var errors = new List<string>(row.Errors);
            foreach (var (target, sourceColumn) in mapping)
            {
                var value = row.Values.TryGetValue(sourceColumn, out var v) ? v : "";
                values[target] = value;
            }
            foreach (var required in spec.Required)
            {
                if (string.IsNullOrWhiteSpace(values.GetValueOrDefault(required)))
                    errors.Add($"Field '{required}' is required.");
            }
            if (spec.ValueField != null && !string.IsNullOrWhiteSpace(values.GetValueOrDefault(spec.ValueField)) &&
                !decimal.TryParse(values[spec.ValueField], NumberStyles.Any, CultureInfo.InvariantCulture, out _))
            {
                errors.Add($"Field '{spec.ValueField}' must be numeric.");
            }
            staged.Add(new StagedRow(row.RowNumber, values, errors));
        }

        var validRows = staged.Where(r => r.Errors.Count == 0).ToList();
        var load = new MigrationLoadEntity
        {
            TenantId = tenantId,
            ObjectType = objectType,
            SourceFileName = sourceFileName,
            MappingJson = JsonSerializer.Serialize(mapping),
            StagedJson = JsonSerializer.Serialize(staged),
            StagedRows = staged.Count,
            ValidRows = validRows.Count,
            ErrorRows = staged.Count - validRows.Count,
            TotalSourceValue = SumValue(spec, validRows.Select(r => r.Values)),
            Status = "Staged",
            Actor = actor
        };
        _db.MigrationLoads.Add(load);
        await _db.SaveChangesAsync(ct);
        return ToInfo(load);
    }

    public async Task<MigrationReconciliation> DryRunAsync(Guid tenantId, Guid loadId, CancellationToken ct = default)
    {
        var load = await GetLoadEntityAsync(tenantId, loadId, ct);
        var spec = Spec(load.ObjectType);
        var staged = Deserialize(load);

        var valid = staged.Where(r => r.Errors.Count == 0).ToList();
        var codes = valid.Select(r => r.Values.GetValueOrDefault("Code") ?? "").Where(c => c != "").ToList();

        var existing = await LoadExistingAsync(tenantId, load.ObjectType, codes, ct);
        var inserts = valid.Count(r => !existing.ContainsKey(r.Values.GetValueOrDefault("Code") ?? ""));
        var updates = valid.Count - inserts;

        var sourceValue = SumValue(spec, valid.Select(r => r.Values));
        var existingValue = existing.Values.Sum();
        var totalDbValue = await TotalValueAsync(tenantId, load.ObjectType, spec, ct);
        var projected = totalDbValue - existingValue + sourceValue;

        var messages = new List<string>();
        if (staged.Count(r => r.Errors.Count > 0) is var errorCount && errorCount > 0)
            messages.Add($"{errorCount} row(s) have validation errors and will be skipped.");
        messages.Add($"Inserts {inserts}, updates {updates}. Projected total {projected:F2} (current {totalDbValue:F2}).");

        return new MigrationReconciliation(inserts, updates,
            staged.Count(r => r.Errors.Count > 0), sourceValue, existingValue, projected,
            IsBalanced: staged.All(r => r.Errors.Count == 0), messages);
    }

    public async Task<MigrationCommitResult> CommitAsync(Guid tenantId, Guid loadId, string actor,
        CancellationToken ct = default)
    {
        var load = await GetLoadEntityAsync(tenantId, loadId, ct);
        if (load.Status == "Committed")
            return new MigrationCommitResult(true, load.Id, load.Status, await DryRunAsync(tenantId, loadId, ct));

        var spec = Spec(load.ObjectType);
        var staged = Deserialize(load).Where(r => r.Errors.Count == 0).ToList();
        var reconciliation = await DryRunAsync(tenantId, loadId, ct);

        var created = new List<Guid>();
        var updated = new List<object>();

        foreach (var row in staged)
        {
            var code = row.Values.GetValueOrDefault("Code") ?? "";
            var entity = await FindByCodeAsync(tenantId, load.ObjectType, code, ct);
            if (entity == null)
            {
                entity = CreateEntity(load.ObjectType);
                SetField(entity, "TenantId", tenantId);
                SetField(entity, "Code", code);
                ApplyFields(entity, spec, row.Values);
                _db.Add(entity);
                await _db.SaveChangesAsync(ct);
                created.Add((Guid)entity.GetType().GetProperty("Id")!.GetValue(entity)!);
            }
            else
            {
                var oldFields = new Dictionary<string, string?>();
                foreach (var field in spec.Allowed.Where(f => f != "Code"))
                    oldFields[field] = entity.GetType().GetProperty(field)?.GetValue(entity)?.ToString();
                updated.Add(new { id = entity.GetType().GetProperty("Id")!.GetValue(entity), fields = oldFields });
                ApplyFields(entity, spec, row.Values);
                entity.UpdatedAt = DateTime.UtcNow;
                await _db.SaveChangesAsync(ct);
            }
        }

        load.RollbackJson = JsonSerializer.Serialize(new { created, updated });
        load.TotalExistingValue = reconciliation.ExistingValue;
        load.Status = "Committed";
        await _db.SaveChangesAsync(ct);

        // Post-commit reconciliation: the actual total must equal the dry-run projection.
        var actual = await TotalValueAsync(tenantId, load.ObjectType, spec, ct);
        var balanced = Math.Abs(actual - reconciliation.ProjectedValue) < 0.01m;
        var final = reconciliation with
        {
            Messages = reconciliation.Messages.Append($"Post-commit total {actual:F2}; {(balanced ? "reconciled" : "MISMATCH")}.").ToList(),
            IsBalanced = reconciliation.IsBalanced && balanced
        };

        return new MigrationCommitResult(true, load.Id, load.Status, final);
    }

    public async Task<MigrationCommitResult> RollbackAsync(Guid tenantId, Guid loadId, string actor,
        CancellationToken ct = default)
    {
        var load = await GetLoadEntityAsync(tenantId, loadId, ct);
        if (load.Status != "Committed")
            throw new InvalidOperationException($"Load {loadId} is not committed (status {load.Status}).");

        using var doc = JsonDocument.Parse(load.RollbackJson);
        if (doc.RootElement.TryGetProperty("created", out var createdIds))
        {
            foreach (var idEl in createdIds.EnumerateArray())
            {
                var id = idEl.GetGuid();
                var entity = await FindByIdAsync(tenantId, load.ObjectType, id, ct);
                if (entity != null) _db.Remove(entity);
            }
            await _db.SaveChangesAsync(ct);
        }

        if (doc.RootElement.TryGetProperty("updated", out var updatedList))
        {
            foreach (var item in updatedList.EnumerateArray())
            {
                var id = item.GetProperty("id").GetGuid();
                var entity = await FindByIdAsync(tenantId, load.ObjectType, id, ct);
                if (entity == null) continue;
                foreach (var field in item.GetProperty("fields").EnumerateObject())
                    SetField(entity, field.Name, field.Value.ValueKind == JsonValueKind.Null ? null : field.Value.GetString());
                await _db.SaveChangesAsync(ct);
            }
        }

        load.Status = "RolledBack";
        await _db.SaveChangesAsync(ct);

        return new MigrationCommitResult(true, load.Id, load.Status,
            new MigrationReconciliation(0, 0, 0, 0, 0, 0, true, new List<string> { "Rolled back." }));
    }

    public async Task<MigrationLoadInfo?> GetLoadAsync(Guid tenantId, Guid loadId, CancellationToken ct = default)
    {
        var load = await _db.MigrationLoads.AsNoTracking()
            .FirstOrDefaultAsync(l => l.TenantId == tenantId && l.Id == loadId, ct);
        return load == null ? null : ToInfo(load);
    }

    private async Task<MigrationLoadEntity> GetLoadEntityAsync(Guid tenantId, Guid loadId, CancellationToken ct)
    {
        return await _db.MigrationLoads.FirstOrDefaultAsync(l => l.TenantId == tenantId && l.Id == loadId, ct)
               ?? throw new InvalidOperationException($"Migration load {loadId} not found.");
    }

    private static ObjectSpec Spec(string objectType) =>
        Supported.TryGetValue(objectType, out var spec) ? spec : throw new ArgumentException($"Unsupported object type '{objectType}'.");

    private static List<StagedRow> Deserialize(MigrationLoadEntity load) =>
        JsonSerializer.Deserialize<List<StagedRow>>(load.StagedJson) ?? new List<StagedRow>();

    private static decimal SumValue(ObjectSpec spec, IEnumerable<Dictionary<string, string>> rows)
    {
        if (spec.ValueField == null) return 0m;
        return rows.Sum(r =>
            decimal.TryParse(r.GetValueOrDefault(spec.ValueField), NumberStyles.Any, CultureInfo.InvariantCulture, out var v) ? v : 0m);
    }

    private async Task<Dictionary<string, decimal>> LoadExistingAsync(Guid tenantId, string objectType,
        List<string> codes, CancellationToken ct)
    {
        var spec = Spec(objectType);
        var result = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

        if (objectType.Equals("MaterialMaster", StringComparison.OrdinalIgnoreCase))
            foreach (var e in await _db.MaterialMasters.Where(x => x.TenantId == tenantId && codes.Contains(x.Code)).ToListAsync(ct))
                result[e.Code] = spec.ValueField == null ? 0m : e.Price;
        else if (objectType.Equals("Customer", StringComparison.OrdinalIgnoreCase))
            foreach (var e in await _db.Customers.Where(x => x.TenantId == tenantId && codes.Contains(x.Code)).ToListAsync(ct))
                result[e.Code] = e.CreditLimit;
        else if (objectType.Equals("Vendor", StringComparison.OrdinalIgnoreCase))
            foreach (var e in await _db.Vendors.Where(x => x.TenantId == tenantId && codes.Contains(x.Code)).ToListAsync(ct))
                result[e.Code] = 0m;

        return result;
    }

    private async Task<decimal> TotalValueAsync(Guid tenantId, string objectType, ObjectSpec spec, CancellationToken ct)
    {
        if (spec.ValueField == null) return 0m;
        return objectType switch
        {
            "MaterialMaster" => await _db.MaterialMasters.Where(x => x.TenantId == tenantId).SumAsync(x => x.Price, ct),
            "Customer" => await _db.Customers.Where(x => x.TenantId == tenantId).SumAsync(x => x.CreditLimit, ct),
            _ => 0m
        };
    }

    private async Task<EntityBase?> FindByCodeAsync(Guid tenantId, string objectType, string code, CancellationToken ct) =>
        objectType switch
        {
            "MaterialMaster" => await _db.MaterialMasters.FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Code == code, ct),
            "Customer" => await _db.Customers.FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Code == code, ct),
            "Vendor" => await _db.Vendors.FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Code == code, ct),
            _ => null
        };

    private async Task<EntityBase?> FindByIdAsync(Guid tenantId, string objectType, Guid id, CancellationToken ct) =>
        objectType switch
        {
            "MaterialMaster" => await _db.MaterialMasters.FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Id == id, ct),
            "Customer" => await _db.Customers.FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Id == id, ct),
            "Vendor" => await _db.Vendors.FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Id == id, ct),
            _ => null
        };

    private static EntityBase CreateEntity(string objectType) => objectType switch
    {
        "MaterialMaster" => new MaterialMasterEntity(),
        "Customer" => new CustomerEntity(),
        "Vendor" => new VendorEntity(),
        _ => throw new ArgumentException($"Unsupported object type '{objectType}'.")
    };

    private static void ApplyFields(EntityBase entity, ObjectSpec spec, Dictionary<string, string> values)
    {
        foreach (var field in spec.Allowed.Where(f => f != "Code"))
        {
            if (values.TryGetValue(field, out var value) && !string.IsNullOrWhiteSpace(value))
                SetField(entity, field, value);
        }
    }

    private static void SetField(EntityBase entity, string field, object? value)
    {
        var prop = entity.GetType().GetProperty(field);
        if (prop == null || !prop.CanWrite) return;
        if (value == null) { prop.SetValue(entity, null); return; }

        var text = value.ToString() ?? "";
        object? converted = prop.PropertyType == typeof(decimal)
            ? decimal.Parse(text, NumberStyles.Any, CultureInfo.InvariantCulture)
            : prop.PropertyType == typeof(Guid)
                ? Guid.Parse(text)
                : text;
        prop.SetValue(entity, converted);
    }

    private static MigrationLoadInfo ToInfo(MigrationLoadEntity load) => new(load.Id, load.ObjectType,
        load.StagedRows, load.ValidRows, load.ErrorRows, load.Status, load.TotalSourceValue);
}
