using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class JobSchedulerService : IJobSchedulerService
{
    /// <summary>Failures at or above this count raise an alert.</summary>
    public const int AlertThreshold = 3;

    private readonly YuktiraDbContext _db;

    public JobSchedulerService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<Guid> RegisterAsync(Guid tenantId, string name, string jobType, int intervalSeconds,
        DateTime? startAtUtc = null)
    {
        if (intervalSeconds <= 0)
            throw new ArgumentException("Interval must be positive.", nameof(intervalSeconds));

        var existing = await _db.ScheduledJobs
            .FirstOrDefaultAsync(j => j.TenantId == tenantId && j.Name == name);
        if (existing != null)
        {
            existing.IntervalSeconds = intervalSeconds;
            existing.JobType = jobType;
            await _db.SaveChangesAsync();
            return existing.Id;
        }

        var job = new ScheduledJobEntity
        {
            TenantId = tenantId,
            Name = name,
            JobType = jobType,
            IntervalSeconds = intervalSeconds,
            NextDueAtUtc = startAtUtc ?? DateTime.UtcNow
        };
        _db.ScheduledJobs.Add(job);
        await _db.SaveChangesAsync();
        return job.Id;
    }

    public async Task<List<ScheduledJobInfo>> GetDueJobsAsync(Guid tenantId, DateTime? asOfUtc = null)
    {
        var asOf = asOfUtc ?? DateTime.UtcNow;
        return await _db.ScheduledJobs.AsNoTracking()
            .Where(j => j.TenantId == tenantId && j.IsActive && j.NextDueAtUtc <= asOf)
            .OrderBy(j => j.NextDueAtUtc)
            .Select(j => new ScheduledJobInfo(j.Id, j.Name, j.JobType, j.IntervalSeconds, j.IsActive,
                j.LastRunAtUtc, j.NextDueAtUtc, j.LastStatus, j.ConsecutiveFailures))
            .ToListAsync();
    }

    public async Task<List<ScheduledJobInfo>> ListJobsAsync(Guid tenantId)
    {
        return await _db.ScheduledJobs.AsNoTracking()
            .Where(j => j.TenantId == tenantId)
            .OrderBy(j => j.Name)
            .Select(j => new ScheduledJobInfo(j.Id, j.Name, j.JobType, j.IntervalSeconds, j.IsActive,
                j.LastRunAtUtc, j.NextDueAtUtc, j.LastStatus, j.ConsecutiveFailures))
            .ToListAsync();
    }

    public async Task<JobRunResult> RecordRunAsync(Guid tenantId, Guid jobId, string status, string? error,
        long durationMs, string triggeredBy = "Scheduler")
    {
        var job = await _db.ScheduledJobs.FirstOrDefaultAsync(j => j.TenantId == tenantId && j.Id == jobId);
        if (job == null)
            throw new InvalidOperationException($"Job {jobId} not found for tenant {tenantId}.");

        var now = DateTime.UtcNow;
        var success = string.Equals(status, "Success", StringComparison.OrdinalIgnoreCase);

        _db.JobRunHistories.Add(new JobRunHistoryEntity
        {
            TenantId = tenantId,
            JobId = job.Id,
            JobName = job.Name,
            StartedAtUtc = now.AddMilliseconds(-durationMs),
            FinishedAtUtc = now,
            Status = status,
            ErrorMessage = error ?? "",
            DurationMs = durationMs,
            TriggeredBy = triggeredBy
        });

        if (success)
        {
            job.ConsecutiveFailures = 0;
            job.NextDueAtUtc = now.AddSeconds(job.IntervalSeconds);
        }
        else
        {
            job.ConsecutiveFailures++;
            var factor = Math.Min(1 << Math.Min(job.ConsecutiveFailures, 3), 8); // 2x..8x backoff
            job.NextDueAtUtc = now.AddSeconds(job.IntervalSeconds * factor);
        }
        job.LastRunAtUtc = now;
        job.LastStatus = status;

        await _db.SaveChangesAsync();
        return new JobRunResult(success, job.NextDueAtUtc, job.ConsecutiveFailures,
            AlertRaised: job.ConsecutiveFailures >= AlertThreshold);
    }

    public async Task<List<JobRunInfo>> GetHistoryAsync(Guid tenantId, Guid? jobId = null, int take = 50)
    {
        var query = _db.JobRunHistories.AsNoTracking().Where(h => h.TenantId == tenantId);
        if (jobId.HasValue) query = query.Where(h => h.JobId == jobId.Value);

        return await query
            .OrderByDescending(h => h.StartedAtUtc)
            .Take(Math.Clamp(take, 1, 500))
            .Select(h => new JobRunInfo(h.Id, h.JobId, h.JobName, h.StartedAtUtc, h.FinishedAtUtc,
                h.Status, h.ErrorMessage, h.DurationMs, h.TriggeredBy))
            .ToListAsync();
    }

    public async Task<bool> SetActiveAsync(Guid tenantId, Guid jobId, bool active)
    {
        var job = await _db.ScheduledJobs.FirstOrDefaultAsync(j => j.TenantId == tenantId && j.Id == jobId);
        if (job == null) return false;
        job.IsActive = active;
        job.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }
}
