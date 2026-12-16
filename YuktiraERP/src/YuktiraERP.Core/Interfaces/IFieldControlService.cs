namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Field control (E5): per tenant, role and document type a field is Required,
/// Optional, ReadOnly or Hidden. Enforced server-side, not just in the UI
/// (Rule: hiding a button/field is not security).
/// </summary>
public interface IFieldControlService
{
    /// <summary>Returns the effective state per field (defaults to Optional).</summary>
    Task<FieldControlSet> GetStatesAsync(Guid tenantId, string role, string documentType,
        CancellationToken ct = default);

    /// <summary>
    /// Validates a submitted payload against the field states: required fields
    /// must be present and non-empty; hidden/read-only fields must not change.
    /// Returns field-level, actionable issues (E12).
    /// </summary>
    Task<List<ValidationIssue>> ValidateAsync(Guid tenantId, string role, string documentType,
        IReadOnlyDictionary<string, string?> submitted,
        IReadOnlyDictionary<string, string?>? original = null,
        CancellationToken ct = default);

    /// <summary>Throws a <see cref="FieldControlViolationException"/> on the first blocking issue.</summary>
    Task EnsureValidAsync(Guid tenantId, string role, string documentType,
        IReadOnlyDictionary<string, string?> submitted,
        IReadOnlyDictionary<string, string?>? original = null,
        CancellationToken ct = default);
}

public enum FieldState
{
    Optional,
    Required,
    ReadOnly,
    Hidden
}

public class FieldControlSet
{
    public Dictionary<string, FieldState> Fields { get; } = new(StringComparer.OrdinalIgnoreCase);

    public FieldState Get(string field) =>
        Fields.TryGetValue(field, out var state) ? state : FieldState.Optional;
}

/// <summary>One validation message: field-level, actionable, linked to its rule (E12).</summary>
public record ValidationIssue(string Code, string Field, string Message, string RuleSource,
    string Severity = "Error");

public class FieldControlViolationException : Exception
{
    public IReadOnlyList<ValidationIssue> Issues { get; }

    public FieldControlViolationException(IReadOnlyList<ValidationIssue> issues)
        : base(issues.Count > 0 ? issues[0].Message : "Field control violation.")
    {
        Issues = issues;
    }
}
