using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Security;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

/// <summary>Stores position assignments in UserRoleAssignments using the "POS:" CompositeRoleId prefix.</summary>
public class UserPositionService : IUserPositionService
{
    public const string Prefix = "POS:";
    private readonly YuktiraDbContext _db;
    public UserPositionService(YuktiraDbContext db) => _db = db;

    public async Task<IReadOnlyList<string>> GetPositionsAsync(Guid tenantId, string userId, DateTime? asOfUtc = null)
    {
        var now = asOfUtc ?? DateTime.UtcNow;
        var ids = await _db.UserRoleAssignments.AsNoTracking()
            .Where(a => a.TenantId == tenantId &&
                        a.UserId == userId &&
                        a.Status == "Active" &&
                        a.CompositeRoleId.StartsWith(Prefix) &&
                        (a.ValidFromUtc == null || a.ValidFromUtc <= now) &&
                        (a.ValidToUtc == null || a.ValidToUtc >= now))
            .Select(a => a.CompositeRoleId).ToListAsync();
        return ids.Select(i => i.Substring(Prefix.Length)).ToList();
    }

    public async Task<PositionAssignResult> AssignAsync(
        Guid tenantId,
        string userId,
        string positionCode,
        string assignedBy,
        bool allowConflicts = false,
        DateTime? validFromUtc = null,
        DateTime? validToUtc = null,
        string? allowedPlants = null,
        string? allowedCompanyCodes = null,
        decimal? maxAmount = null)
    {
        var pos = PositionAuthorityCatalog.Find(positionCode);
        if (pos == null) return new(false, $"Unknown position {positionCode}.", Array.Empty<SodConflict>());
        if (string.IsNullOrWhiteSpace(userId)) return new(false, "User is required.", Array.Empty<SodConflict>());
        if (validFromUtc.HasValue && validToUtc.HasValue && validToUtc.Value <= validFromUtc.Value)
            return new(false, "Valid-to date must be after valid-from date.", Array.Empty<SodConflict>());
        if (maxAmount.HasValue && maxAmount.Value < 0)
            return new(false, "Max amount cannot be negative.", Array.Empty<SodConflict>());

        var from = validFromUtc.HasValue ? DateTime.SpecifyKind(validFromUtc.Value, DateTimeKind.Utc) : (DateTime?)null;
        var to = validToUtc.HasValue ? DateTime.SpecifyKind(validToUtc.Value, DateTimeKind.Utc) : (DateTime?)null;
        var plants = string.IsNullOrWhiteSpace(allowedPlants) ? null : allowedPlants.Trim();
        var companies = string.IsNullOrWhiteSpace(allowedCompanyCodes) ? null : allowedCompanyCodes.Trim();

        var current = await GetPositionsAsync(tenantId, userId);
        var combined = current.Contains(pos.Code, StringComparer.OrdinalIgnoreCase)
            ? current
            : current.Append(pos.Code).ToList();

        var conflicts = PositionAuthorityCatalog.CheckConflicts(combined);
        if (conflicts.Count > 0 && !allowConflicts)
            return new(false, "Segregation-of-duties conflict.", conflicts);

        var roleId = Prefix + pos.Code;
        var existing = await _db.UserRoleAssignments
            .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.UserId == userId && a.CompositeRoleId == roleId);

        if (existing != null)
        {
            existing.Status = "Active";
            existing.AssignedBy = assignedBy;
            existing.AssignedAt = DateTime.UtcNow;
            existing.ValidFromUtc = from;
            existing.ValidToUtc = to;
            existing.AllowedPlants = plants;
            existing.AllowedCompanyCodes = companies;
            existing.MaxAmount = maxAmount;
            existing.UpdatedAt = DateTime.UtcNow;
        }
        else
        {
            _db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                Id = Guid.NewGuid(),
                TenantId = tenantId,
                UserId = userId,
                CompositeRoleId = roleId,
                AssignedBy = assignedBy,
                AssignedAt = DateTime.UtcNow,
                Status = "Active",
                ValidFromUtc = from,
                ValidToUtc = to,
                AllowedPlants = plants,
                AllowedCompanyCodes = companies,
                MaxAmount = maxAmount
            });
        }

        await _db.SaveChangesAsync();
        return new(true, null, conflicts);
    }

    public async Task<bool> RevokeAsync(Guid tenantId, string userId, string positionCode)
    {
        var id = Prefix + positionCode.ToUpperInvariant();
        var rows = await _db.UserRoleAssignments
            .Where(a => a.TenantId == tenantId && a.UserId == userId && a.CompositeRoleId == id && a.Status == "Active").ToListAsync();
        if (rows.Count == 0) return false;
        foreach (var r in rows)
        {
            r.Status = "Revoked";
            r.UpdatedAt = DateTime.UtcNow;
        }
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> HasAuthorityAsync(Guid tenantId, string userId, string module, Authority activity, bool strict = false, DateTime? asOfUtc = null)
    {
        var positions = await GetPositionsAsync(tenantId, userId, asOfUtc);
        if (positions.Count == 0) return !strict;
        return (PositionAuthorityCatalog.AuthorityOf(positions, module) & activity) == activity;
    }

    public async Task<bool> HasOrgAuthorityAsync(
        Guid tenantId,
        string userId,
        string module,
        Authority activity,
        string? plant = null,
        string? companyCode = null,
        decimal? amount = null,
        bool strict = false,
        DateTime? asOfUtc = null)
    {
        var now = asOfUtc ?? DateTime.UtcNow;
        var rows = await _db.UserRoleAssignments.AsNoTracking()
            .Where(a => a.TenantId == tenantId &&
                        a.UserId == userId &&
                        a.Status == "Active" &&
                        a.CompositeRoleId.StartsWith(Prefix) &&
                        (a.ValidFromUtc == null || a.ValidFromUtc <= now) &&
                        (a.ValidToUtc == null || a.ValidToUtc >= now))
            .ToListAsync();

        if (rows.Count == 0) return !strict;

        foreach (var row in rows)
        {
            var code = row.CompositeRoleId.Substring(Prefix.Length);
            if ((PositionAuthorityCatalog.AuthorityOf(new[] { code }, module) & activity) != activity)
                continue;
            if (!MatchesCsvScope(row.AllowedPlants, plant))
                continue;
            if (!MatchesCsvScope(row.AllowedCompanyCodes, companyCode))
                continue;
            if (amount.HasValue && row.MaxAmount.HasValue && amount.Value > row.MaxAmount.Value)
                continue;
            return true;
        }

        return false;
    }

    private static bool MatchesCsvScope(string? allowedCsv, string? requested)
    {
        if (string.IsNullOrWhiteSpace(allowedCsv) || string.IsNullOrWhiteSpace(requested))
            return true;
        var target = requested.Trim();
        return allowedCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(v => v == "*" || string.Equals(v, target, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<IReadOnlyList<AccessReviewItemDto>> GetAccessReviewAsync(Guid tenantId, int staleAfterDays = 90, DateTime? asOfUtc = null)
    {
        var now = asOfUtc ?? DateTime.UtcNow;
        var cutoff = now.AddDays(-Math.Max(1, staleAfterDays));

        var rows = await _db.UserRoleAssignments.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.Status == "Active" && a.CompositeRoleId.StartsWith(Prefix))
            .OrderBy(a => a.UserId).ThenBy(a => a.CompositeRoleId)
            .ToListAsync();

        var conflictsByUser = rows
            .GroupBy(r => r.UserId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                g => g.Key,
                g => PositionAuthorityCatalog.CheckConflicts(
                    g.Where(r => (r.ValidFromUtc == null || r.ValidFromUtc <= now) && (r.ValidToUtc == null || r.ValidToUtc >= now))
                     .Select(r => r.CompositeRoleId.Substring(Prefix.Length))),
                StringComparer.OrdinalIgnoreCase);

        return rows.Select(r =>
        {
            var isExpired = r.ValidToUtc.HasValue && r.ValidToUtc.Value < now;
            var isNotYetActive = r.ValidFromUtc.HasValue && r.ValidFromUtc.Value > now;
            var lastCheck = r.LastReviewedAtUtc ?? r.AssignedAt;
            var needsReview = isExpired || r.LastReviewedAtUtc == null || lastCheck < cutoff;
            var conflicts = conflictsByUser.TryGetValue(r.UserId, out var c) ? c : Array.Empty<SodConflict>();

            return new AccessReviewItemDto(
                r.Id,
                r.UserId,
                r.CompositeRoleId.Substring(Prefix.Length),
                r.AssignedBy,
                r.AssignedAt,
                r.ValidFromUtc,
                r.ValidToUtc,
                isExpired,
                isNotYetActive,
                r.LastReviewedAtUtc,
                r.LastReviewedBy,
                needsReview,
                conflicts);
        }).ToList();
    }

    public async Task<bool> CertifyAsync(Guid tenantId, Guid assignmentId, string reviewer, DateTime? newValidToUtc = null)
    {
        var row = await _db.UserRoleAssignments
            .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.Id == assignmentId && a.Status == "Active");
        if (row == null) return false;

        row.LastReviewedAtUtc = DateTime.UtcNow;
        row.LastReviewedBy = reviewer;
        if (newValidToUtc.HasValue)
            row.ValidToUtc = DateTime.SpecifyKind(newValidToUtc.Value, DateTimeKind.Utc);
        row.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }
}
