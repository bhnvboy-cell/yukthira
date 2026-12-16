namespace YuktiraERP.Core.Interfaces;

public sealed record SubjectDsarExport(
    Guid TenantId,
    string SubjectId,
    DateTime ExportedAtUtc,
    int UserMatches,
    int EmployeeMatches,
    int CustomerMatches,
    int ConsentAndRequestMatches,
    int AuditLogMatches,
    bool HasActiveLegalHold);

public sealed record RetentionSweepResult(
    Guid TenantId,
    DateTime AsOfUtc,
    int ProcessedRequests,
    int AnonymizedSubjects,
    int BlockedByLegalHold,
    int SkippedBeforeRetentionBoundary);

/// <summary>
/// Legal-hold-aware DSAR subject export and idempotent retention/anonymization sweep service.
/// </summary>
public interface IDataRetentionService
{
    Task<SubjectDsarExport> ExportSubjectDataAsync(Guid tenantId, string subjectId, CancellationToken ct = default);
    Task<RetentionSweepResult> ExecuteRetentionSweepAsync(Guid tenantId, DateTime asOfUtc, string actor, CancellationToken ct = default);
}
