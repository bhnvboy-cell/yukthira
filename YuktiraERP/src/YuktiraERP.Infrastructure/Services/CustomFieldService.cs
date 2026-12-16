using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class CustomFieldService : ICustomFieldService
{
    private static readonly HashSet<string> SupportedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "TEXT", "NUMBER", "DATE", "BOOLEAN"
    };

    private readonly YuktiraDbContext _db;

    public CustomFieldService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<CustomFieldDefinition> DefineFieldAsync(Guid tenantId, string targetEntity,
        string fieldName, string fieldLabel, string dataType, bool isRequired = false,
        string validationRegex = "", CancellationToken ct = default)
    {
        if (!SupportedTypes.Contains(dataType))
            throw new ArgumentException($"Unsupported data type '{dataType}'. Use TEXT, NUMBER, DATE or BOOLEAN.");
        if (!string.IsNullOrWhiteSpace(validationRegex))
        {
            try { _ = new Regex(validationRegex); }
            catch (ArgumentException ex) { throw new ArgumentException($"Invalid validation regex: {ex.Message}", ex); }
        }

        var entity = await _db.CustomEntityFields
            .FirstOrDefaultAsync(f => f.TenantId == tenantId && f.TargetEntity == targetEntity && f.FieldName == fieldName, ct);
        if (entity == null)
        {
            entity = new CustomEntityFieldEntity
            {
                TenantId = tenantId,
                TargetEntity = targetEntity,
                FieldName = fieldName
            };
            _db.CustomEntityFields.Add(entity);
        }

        entity.FieldLabel = fieldLabel;
        entity.DataType = dataType.ToUpperInvariant();
        entity.IsRequired = isRequired;
        entity.ValidationRegex = validationRegex;
        entity.IsActive = true;
        await _db.SaveChangesAsync(ct);

        return ToDefinition(entity);
    }

    public async Task<List<CustomFieldDefinition>> ListDefinitionsAsync(Guid tenantId, string? targetEntity = null,
        CancellationToken ct = default)
    {
        var query = _db.CustomEntityFields.AsNoTracking()
            .Where(f => f.TenantId == tenantId && f.IsActive);
        if (!string.IsNullOrWhiteSpace(targetEntity))
            query = query.Where(f => f.TargetEntity == targetEntity);

        return (await query.OrderBy(f => f.TargetEntity).ThenBy(f => f.FieldName).ToListAsync(ct))
            .Select(ToDefinition).ToList();
    }

    public async Task<CustomFieldValue> SetValueAsync(Guid tenantId, string targetEntity, Guid recordId,
        string fieldName, string value, CancellationToken ct = default)
    {
        var issues = await ValidateAsync(tenantId, targetEntity, new Dictionary<string, string> { [fieldName] = value }, ct);
        if (issues.Count > 0)
            throw new FieldControlViolationException(issues);

        var entity = await _db.CustomFieldValues
            .FirstOrDefaultAsync(v => v.TenantId == tenantId && v.TargetEntity == targetEntity &&
                                      v.RecordId == recordId && v.FieldName == fieldName, ct);
        if (entity == null)
        {
            entity = new CustomFieldValueEntity
            {
                TenantId = tenantId,
                TargetEntity = targetEntity,
                RecordId = recordId,
                FieldName = fieldName,
                Value = value
            };
            _db.CustomFieldValues.Add(entity);
        }
        else
        {
            entity.Value = value;
            entity.UpdatedAt = DateTime.UtcNow;
        }

        await _db.SaveChangesAsync(ct);
        return new CustomFieldValue(entity.FieldName, entity.Value);
    }

    public async Task<List<ValidationIssue>> ValidateAsync(Guid tenantId, string targetEntity,
        IReadOnlyDictionary<string, string> values, CancellationToken ct = default)
    {
        var definitions = await _db.CustomEntityFields.AsNoTracking()
            .Where(f => f.TenantId == tenantId && f.TargetEntity == targetEntity && f.IsActive)
            .ToListAsync(ct);

        var issues = new List<ValidationIssue>();
        foreach (var def in definitions)
        {
            values.TryGetValue(def.FieldName, out var value);

            if (def.IsRequired && string.IsNullOrWhiteSpace(value))
            {
                issues.Add(new ValidationIssue("CF001", def.FieldName,
                    $"Custom field '{def.FieldLabel}' is required.", "custom_fields.required"));
                continue;
            }
            if (string.IsNullOrWhiteSpace(value)) continue;

            var typeValid = def.DataType.ToUpperInvariant() switch
            {
                "NUMBER" => decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out _),
                "DATE" => DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
                "BOOLEAN" => bool.TryParse(value, out _),
                _ => true
            };
            if (!typeValid)
            {
                issues.Add(new ValidationIssue("CF002", def.FieldName,
                    $"Custom field '{def.FieldLabel}' expects {def.DataType.ToLowerInvariant()} but got '{value}'.",
                    "custom_fields.type"));
                continue;
            }

            if (!string.IsNullOrWhiteSpace(def.ValidationRegex) &&
                !Regex.IsMatch(value, def.ValidationRegex))
            {
                issues.Add(new ValidationIssue("CF003", def.FieldName,
                    $"Custom field '{def.FieldLabel}' does not match the required format.",
                    "custom_fields.regex"));
            }
        }

        return issues;
    }

    public async Task<List<CustomFieldValue>> GetValuesAsync(Guid tenantId, string targetEntity, Guid recordId,
        CancellationToken ct = default)
    {
        return await _db.CustomFieldValues.AsNoTracking()
            .Where(v => v.TenantId == tenantId && v.TargetEntity == targetEntity && v.RecordId == recordId)
            .OrderBy(v => v.FieldName)
            .Select(v => new CustomFieldValue(v.FieldName, v.Value))
            .ToListAsync(ct);
    }

    private static CustomFieldDefinition ToDefinition(CustomEntityFieldEntity e) => new(e.Id, e.TargetEntity,
        e.FieldName, e.FieldLabel, e.DataType, e.IsRequired, e.ValidationRegex, e.IsActive);
}
