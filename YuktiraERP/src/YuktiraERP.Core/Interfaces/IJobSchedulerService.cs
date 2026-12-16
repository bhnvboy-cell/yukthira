namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Job scheduler and monitor (A7): recurring and event-driven jobs with run
/// history, retries with backoff, and alerts on repeated failure.
/// </summary>
public interface IJobSchedulerService
{
    Task<Guid> RegisterAsync(Guid tenantId, string name, string jobType, int intervalSeconds,
        DateTime? startAtUtc = null);

    /// <summary>Active jobs whose NextDueAtUtc is at or before asOf (default: now).</summary>
    Task<List<ScheduledJobInfo>> GetDueJobsAsync(Guid tenantId, DateTime? asOfUtc = null);

    /// <summary>
    /// Records a run outcome. Success advances NextDue by the interval and clears
    /// failures; failure increments ConsecutiveFailures and backs off
    /// (interval * 2^failures, capped at 8x).
    /// </summary>
    Task<JobRunResult> RecordRunAsync(Guid tenantId, Guid jobId, string status, string? error,
        long durationMs, string triggeredBy = "Scheduler");

    Task<List<JobRunInfo>> GetHistoryAsync(Guid tenantId, Guid? jobId = null, int take = 50);
    Task<bool> SetActiveAsync(Guid tenantId, Guid jobId, bool active);
    Task<List<ScheduledJobInfo>> ListJobsAsync(Guid tenantId);
}

public record ScheduledJobInfo(Guid Id, string Name, string JobType, int IntervalSeconds, bool IsActive,
    DateTime? LastRunAtUtc, DateTime NextDueAtUtc, string LastStatus, int ConsecutiveFailures);

public record JobRunResult(bool Success, DateTime NextDueAtUtc, int ConsecutiveFailures, bool AlertRaised);

public record JobRunInfo(Guid Id, Guid JobId, string JobName, DateTime StartedAtUtc, DateTime? FinishedAtUtc,
    string Status, string ErrorMessage, long DurationMs, string TriggeredBy);
