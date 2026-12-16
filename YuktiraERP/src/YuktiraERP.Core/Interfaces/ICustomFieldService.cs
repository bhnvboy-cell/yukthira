namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Customization tooling (Phase 10): define tenant custom fields and set values
/// with server-side validation (data type, required, regex). Definitions are
/// versioned by the platform schema service; values are tenant-scoped.
/// </summary>
public interface ICustomFieldService
{
    /// <summary>Creates or updates a field definition. Validates type and regex.</summary>
    Task<CustomFieldDefinition> DefineFieldAsync(Guid tenantId, string targetEntity, string fieldName,
        string fieldLabel, string dataType, bool isRequired = false, string validationRegex = "",
        CancellationToken ct = default);

    Task<List<CustomFieldDefinition>> ListDefinitionsAsync(Guid tenantId, string? targetEntity = null,
        CancellationToken ct = default);

    /// <summary>Sets a value after validating it against the definition. Upserts per record+field.</summary>
    Task<CustomFieldValue> SetValueAsync(Guid tenantId, string targetEntity, Guid recordId, string fieldName,
        string value, CancellationToken ct = default);

    /// <summary>Validates a whole payload against the active definitions (E12 issues).</summary>
    Task<List<ValidationIssue>> ValidateAsync(Guid tenantId, string targetEntity,
        IReadOnlyDictionary<string, string> values, CancellationToken ct = default);

    Task<List<CustomFieldValue>> GetValuesAsync(Guid tenantId, string targetEntity, Guid recordId,
        CancellationToken ct = default);
}

public record CustomFieldDefinition(Guid Id, string TargetEntity, string FieldName, string FieldLabel,
    string DataType, bool IsRequired, string ValidationRegex, bool IsActive);

public record CustomFieldValue(string FieldName, string Value);
