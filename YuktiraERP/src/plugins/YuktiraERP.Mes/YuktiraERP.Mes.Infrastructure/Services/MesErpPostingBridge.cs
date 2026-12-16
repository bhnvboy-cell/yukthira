using Microsoft.EntityFrameworkCore;
using YuktiraERP.Mes.Core.Domain.Entities;
using YuktiraERP.Mes.Core.Domain.Enums;
using YuktiraERP.Mes.Infrastructure.Data;

namespace YuktiraERP.Mes.Infrastructure.Services;

/// <summary>
/// Manages MES-to-ERP posting logs and the Exception Cockpit retry/reconciliation queue (Section 13.1 & 13.2).
/// </summary>
public class MesErpPostingBridge
{
    private readonly MesDbContext _db;

    public MesErpPostingBridge(MesDbContext db) => _db = db;

    public async Task<IReadOnlyList<MesErpPostingLog>> GetExceptionsAsync(Guid tenantId, CancellationToken ct = default)
        => await _db.ErpPostingLogs
            .Where(l => l.TenantId == tenantId && l.PostingStatus != PostingStatus.POSTED)
            .OrderByDescending(l => l.CreatedAt)
            .Take(100)
            .ToListAsync(ct);

    public async Task<MesErpPostingLog> MarkPostedAsync(Guid tenantId, Guid postingLogId, string erpDocNo, CancellationToken ct = default)
    {
        var log = await _db.ErpPostingLogs.FirstOrDefaultAsync(l => l.Id == postingLogId && l.TenantId == tenantId, ct)
            ?? throw new KeyNotFoundException($"Posting log {postingLogId} not found.");

        log.PostingStatus = PostingStatus.POSTED;
        log.ErpDocNo = erpDocNo;
        log.PostedAt = DateTime.UtcNow;
        log.LastError = null;
        await _db.SaveChangesAsync(ct);
        return log;
    }

    public async Task<MesErpPostingLog> RetryPostingAsync(Guid tenantId, Guid postingLogId, CancellationToken ct = default)
    {
        var log = await _db.ErpPostingLogs.FirstOrDefaultAsync(l => l.Id == postingLogId && l.TenantId == tenantId, ct)
            ?? throw new KeyNotFoundException($"Posting log {postingLogId} not found.");

        log.PostingStatus = PostingStatus.PENDING;
        log.AttemptCount++;
        await _db.SaveChangesAsync(ct);
        return log;
    }

    /// <summary>
    /// Phase 7 MES→ERP bridge: dispatches pending posting logs into the canonical ERP outbox
    /// using the event types handled by MesErpOutboxAdapter (mes.erp.confirmation / consumption / scrap).
    /// </summary>
    public async Task<int> DispatchPendingToOutboxAsync(
        Guid tenantId,
        Func<string, string, Guid, CancellationToken, Task> publishToOutbox,
        CancellationToken ct = default)
    {
        var pending = await _db.ErpPostingLogs
            .Where(l => l.TenantId == tenantId && l.PostingStatus == PostingStatus.PENDING)
            .OrderBy(l => l.CreatedAt)
            .Take(100)
            .ToListAsync(ct);

        var dispatched = 0;
        foreach (var log in pending)
        {
            var pt = (log.PostingType ?? "").Trim().ToUpperInvariant();
            var eventType = pt switch
            {
                "PRODUCTION_CONFIRMATION" or "CONFIRMATION" or "GOODS_RECEIPT" => "mes.erp.confirmation",
                "MATERIAL_CONSUMPTION" or "CONSUMPTION" or "GOODS_ISSUE" => "mes.erp.consumption",
                "SCRAP" => "mes.erp.scrap",
                _ => "mes.erp.consumption"
            };

            var payloadJson = System.Text.Json.JsonSerializer.Serialize(new
            {
                sourceEntityId = log.SourceEntityId,
                targetModule = log.TargetModule,
                postingType = log.PostingType,
                idempotencyKey = log.IdempotencyKey
            });

            try
            {
                await publishToOutbox(eventType, payloadJson, log.IdempotencyKey, ct);
                log.PostingStatus = PostingStatus.POSTED;
                log.ErpDocNo = $"OUTBOX-{log.Id:N}"[..20];
                log.PostedAt = DateTime.UtcNow;
                log.LastError = null;
                dispatched++;
            }
            catch (Exception ex)
            {
                log.PostingStatus = PostingStatus.FAILED;
                log.AttemptCount++;
                log.LastError = ex.Message;
            }
        }

        if (pending.Count > 0)
            await _db.SaveChangesAsync(ct);

        return dispatched;
    }
}
