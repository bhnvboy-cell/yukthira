using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Security;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class FirefighterAccessService : IFirefighterAccessService
{
    public const int MaxDurationHours = 8;
    private readonly YuktiraDbContext _db;

    public FirefighterAccessService(YuktiraDbContext db) => _db = db;

    public async Task<FirefighterStartResult> StartSessionAsync(
        Guid tenantId,
        string userId,
        string ticketReference,
        string reason,
        string grantedBy,
        string elevatedPosition = "ADMIN",
        int durationHours = 4)
    {
        var uid = (userId ?? "").Trim();
        var granter = (grantedBy ?? "").Trim();
        var ticket = (ticketReference ?? "").Trim();
        var why = (reason ?? "").Trim();

        if (uid.Length == 0) return new(false, "User ID is required.", null);
        if (ticket.Length == 0) return new(false, "Incident or change ticket reference is required.", null);
        if (why.Length == 0) return new(false, "Reason for emergency access is required.", null);
        if (durationHours < 1 || durationHours > MaxDurationHours)
            return new(false, $"Duration must be between 1 and {MaxDurationHours} hours.", null);
        if (string.Equals(uid, granter, StringComparison.OrdinalIgnoreCase))
            return new(false, "Maker-checker: an administrator cannot grant firefighter access to themselves.", null);

        var pos = PositionAuthorityCatalog.Find(elevatedPosition);
        if (pos == null) return new(false, $"Unknown elevated position '{elevatedPosition}'.", null);

        var now = DateTime.UtcNow;
        var entity = new FirefighterSessionEntity
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            UserId = uid,
            ElevatedPosition = pos.Code,
            TicketReference = ticket,
            Reason = why,
            GrantedBy = granter,
            StartedAtUtc = now,
            ExpiresAtUtc = now.AddHours(durationHours),
            Status = "Active",
            ActionLogJson = "[]"
        };

        _db.FirefighterSessions.Add(entity);
        await _db.SaveChangesAsync();
        return new(true, null, ToDto(entity, now));
    }

    public async Task<bool> EndSessionAsync(Guid tenantId, Guid sessionId, string endedBy)
    {
        var session = await _db.FirefighterSessions
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == sessionId && s.Status == "Active");
        if (session == null) return false;

        session.Status = "Ended";
        session.EndedAtUtc = DateTime.UtcNow;
        session.EndedBy = endedBy;
        session.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<FirefighterSessionDto?> GetActiveSessionAsync(Guid tenantId, string userId, DateTime? asOfUtc = null)
    {
        var now = asOfUtc ?? DateTime.UtcNow;
        var uid = (userId ?? "").Trim();
        if (uid.Length == 0) return null;

        var session = await _db.FirefighterSessions.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.UserId == uid && s.Status == "Active" && s.ExpiresAtUtc > now)
            .OrderByDescending(s => s.ExpiresAtUtc)
            .FirstOrDefaultAsync();
        return session == null ? null : ToDto(session, now);
    }

    public async Task<IReadOnlyList<FirefighterSessionDto>> GetSessionsAsync(Guid tenantId, bool activeOnly = false, DateTime? asOfUtc = null)
    {
        var now = asOfUtc ?? DateTime.UtcNow;
        var q = _db.FirefighterSessions.AsNoTracking().Where(s => s.TenantId == tenantId);
        if (activeOnly) q = q.Where(s => s.Status == "Active" && s.ExpiresAtUtc > now);

        var rows = await q.OrderByDescending(s => s.StartedAtUtc).Take(100).ToListAsync();
        return rows.Select(r => ToDto(r, now)).ToList();
    }

    public async Task LogActionAsync(Guid tenantId, Guid sessionId, string module, string activity, string path)
    {
        var session = await _db.FirefighterSessions
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Id == sessionId);
        if (session == null) return;

        var log = ParseActions(session.ActionLogJson);
        log.Add(new FirefighterActionEntry(DateTime.UtcNow, module, activity, path));
        session.ActionLogJson = JsonSerializer.Serialize(log);
        session.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    private static List<FirefighterActionEntry> ParseActions(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try { return JsonSerializer.Deserialize<List<FirefighterActionEntry>>(json) ?? new(); }
        catch { return new(); }
    }

    private static FirefighterSessionDto ToDto(FirefighterSessionEntity e, DateTime now)
    {
        var effectiveStatus = e.Status == "Active" && e.ExpiresAtUtc <= now ? "Expired" : e.Status;
        return new(
            e.Id, e.UserId, e.ElevatedPosition, e.TicketReference, e.Reason,
            e.GrantedBy, e.StartedAtUtc, e.ExpiresAtUtc, e.EndedAtUtc, e.EndedBy,
            effectiveStatus, ParseActions(e.ActionLogJson));
    }
}
