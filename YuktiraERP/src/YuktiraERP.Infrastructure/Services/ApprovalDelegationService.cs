using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class ApprovalDelegationService : IApprovalDelegationService
{
    private readonly YuktiraDbContext _db;

    public ApprovalDelegationService(YuktiraDbContext db) => _db = db;

    public async Task<ApprovalDelegationResult> CreateAsync(
        Guid tenantId,
        Guid delegatorId,
        Guid substituteId,
        DateTime validFromUtc,
        DateTime validToUtc,
        string? module,
        string? reason,
        string createdBy)
    {
        if (delegatorId == Guid.Empty || substituteId == Guid.Empty)
            return new(false, "Both delegator and substitute user IDs are required.", null);
        if (delegatorId == substituteId)
            return new(false, "A user cannot delegate approvals to themselves.", null);
        if (validToUtc <= validFromUtc)
            return new(false, "Valid-to date must be after valid-from date.", null);

        var mod = (module ?? "").Trim().ToUpperInvariant();
        var from = DateTime.SpecifyKind(validFromUtc, DateTimeKind.Utc);
        var to = DateTime.SpecifyKind(validToUtc, DateTimeKind.Utc);

        // Guard against circular delegation (substitute actively delegating back to delegator in an overlapping window).
        var circular = await _db.ApprovalDelegations.AsNoTracking().AnyAsync(d =>
            d.TenantId == tenantId &&
            d.IsActive &&
            d.DelegatorId == substituteId &&
            d.SubstituteId == delegatorId &&
            d.ValidFromUtc < to &&
            d.ValidToUtc > from &&
            (d.Module == "" || mod == "" || d.Module == mod));
        if (circular)
            return new(false, "Circular delegation is not allowed during an overlapping period.", null);

        var entity = new ApprovalDelegationEntity
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            DelegatorId = delegatorId,
            SubstituteId = substituteId,
            Module = mod,
            ValidFromUtc = from,
            ValidToUtc = to,
            Reason = (reason ?? "").Trim(),
            IsActive = true,
            CreatedBy = createdBy
        };

        _db.ApprovalDelegations.Add(entity);
        await _db.SaveChangesAsync();
        return new(true, null, ToDto(entity));
    }

    public async Task<bool> RevokeAsync(Guid tenantId, Guid delegationId)
    {
        var entity = await _db.ApprovalDelegations
            .FirstOrDefaultAsync(d => d.TenantId == tenantId && d.Id == delegationId && d.IsActive);
        if (entity == null) return false;

        entity.IsActive = false;
        entity.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<IReadOnlyList<ApprovalDelegationDto>> GetActiveAsync(Guid tenantId, DateTime? asOfUtc = null)
    {
        var now = asOfUtc ?? DateTime.UtcNow;
        var rows = await _db.ApprovalDelegations.AsNoTracking()
            .Where(d => d.TenantId == tenantId && d.IsActive && d.ValidFromUtc <= now && d.ValidToUtc >= now)
            .OrderBy(d => d.ValidToUtc)
            .ToListAsync();
        return rows.Select(ToDto).ToList();
    }

    public async Task<IReadOnlyList<ApprovalDelegationDto>> GetForUserAsync(Guid tenantId, Guid userId)
    {
        var rows = await _db.ApprovalDelegations.AsNoTracking()
            .Where(d => d.TenantId == tenantId && d.IsActive && (d.DelegatorId == userId || d.SubstituteId == userId))
            .OrderByDescending(d => d.ValidFromUtc)
            .ToListAsync();
        return rows.Select(ToDto).ToList();
    }

    public async Task<Guid> ResolveEffectiveApproverAsync(Guid tenantId, Guid approverId, string? module = null, DateTime? asOfUtc = null)
    {
        var now = asOfUtc ?? DateTime.UtcNow;
        var mod = (module ?? "").Trim().ToUpperInvariant();

        var candidates = await _db.ApprovalDelegations.AsNoTracking()
            .Where(d => d.TenantId == tenantId &&
                        d.IsActive &&
                        d.DelegatorId == approverId &&
                        d.ValidFromUtc <= now &&
                        d.ValidToUtc >= now &&
                        (d.Module == "" || (mod != "" && d.Module == mod)))
            .ToListAsync();

        if (candidates.Count == 0) return approverId;

        // Prefer module-specific delegation over global delegation.
        var best = candidates
            .OrderByDescending(d => d.Module != "")
            .ThenByDescending(d => d.CreatedAt)
            .First();
        return best.SubstituteId;
    }

    private static ApprovalDelegationDto ToDto(ApprovalDelegationEntity e) =>
        new(e.Id, e.DelegatorId, e.SubstituteId, e.Module, e.ValidFromUtc, e.ValidToUtc, e.Reason, e.IsActive, e.CreatedBy);
}
