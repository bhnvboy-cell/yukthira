namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Exception worklist (A9): items that need a human, such as a goods receipt
/// without an inspection plan, an overdue lot, a number range near exhaustion,
/// or a failed automatic step. Each item has an owner, age, status and retry.
/// </summary>
public interface IExceptionWorklistService
{
    /// <summary>
    /// Raises an exception. Idempotent on (tenant, exceptionKey) while the item is
    /// Open or InProgress: the existing item is returned instead of a duplicate.
    /// </summary>
    Task<ExceptionItem> RaiseAsync(Guid tenantId, string exceptionKey, string exceptionType,
        string severity, string sourceModule, string documentType, string documentId,
        string description, string owner = "");

    Task<List<ExceptionItem>> ListAsync(Guid tenantId, string? status = null, string? module = null);

    Task<bool> ResolveAsync(Guid tenantId, Guid itemId, string resolution, string actor);

    /// <summary>Records an automated retry attempt (bumps RetryCount and timestamp).</summary>
    Task<bool> RecordRetryAsync(Guid tenantId, Guid itemId, string actor);
}

public record ExceptionItem(Guid Id, string ExceptionKey, string ExceptionType, string Severity,
    string SourceModule, string DocumentType, string DocumentId, string Description, string Owner,
    string Status, int RetryCount, DateTime? LastRetriedAtUtc, string Resolution, DateTime CreatedAt);
