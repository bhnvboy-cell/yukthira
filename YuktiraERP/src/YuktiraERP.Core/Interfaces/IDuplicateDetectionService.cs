namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Duplicate detection on entry (E8) for invoices, partners and materials.
/// Policy per entity type is WARN or BLOCK (system config
/// <c>dup.policy.{entityType}</c>, default WARN). Overrides are audited.
/// </summary>
public interface IDuplicateDetectionService
{
    Task<DuplicateCheckResult> CheckInvoiceAsync(Guid tenantId, string invoiceNumber, string vendorName,
        decimal amount, CancellationToken ct = default);

    Task<DuplicateCheckResult> CheckPartnerAsync(Guid tenantId, string name, string? taxId = null,
        CancellationToken ct = default);

    Task<DuplicateCheckResult> CheckMaterialAsync(Guid tenantId, string name, CancellationToken ct = default);

    /// <summary>Records an audited override of a duplicate warning; returns the audit id.</summary>
    Task<Guid> RecordOverrideAsync(Guid tenantId, string entityType, string businessKey, string reason,
        string actor, CancellationToken ct = default);
}

public record DuplicateMatch(string EntityType, Guid Id, string Reference, string Reason);

public record DuplicateCheckResult(bool IsDuplicate, string Policy, List<DuplicateMatch> Matches);
