using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class ApprovalService : IApprovalService
{
    private readonly YuktiraDbContext _db;

    public ApprovalService(YuktiraDbContext db) { _db = db; }

    public async Task<Guid> CreateApprovalRequestAsync(Guid tenantId, string module, string documentType, string documentId, string documentNumber, decimal amount, Guid requestedBy)
    {
        var entity = new ApprovalRequestEntity
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            RequestId = $"APPROVAL-{DateTime.Now:yyyyMMdd}-{Guid.NewGuid():N}"[..22],
            Type = documentType,
            Subject = $"{module} {documentType} {documentNumber}",
            Requestor = requestedBy.ToString(),
            RequestDate = DateTime.UtcNow,
            Amount = amount,
            Status = "Pending"
        };
        _db.ApprovalRequests.Add(entity);
        await _db.SaveChangesAsync();
        return entity.Id;
    }

    public async Task<bool> ApproveAsync(Guid approvalRequestId, Guid approverId, string? comments = null)
    {
        var req = await _db.ApprovalRequests.FindAsync(approvalRequestId);
        if (req == null) return false;
        if (req.Status == "Approved" || req.Status == "Rejected") return false;

        // Maker-checker (Rule 6): the requestor can never approve their own request.
        if (string.Equals(req.Requestor, approverId.ToString(), StringComparison.OrdinalIgnoreCase))
            return false;

        // The same approver cannot clear two levels of the same request.
        var approverAlreadyActed = await _db.ApprovalSteps.AnyAsync(s =>
            s.ApprovalRequestId == req.Id &&
            s.ApproverName == approverId.ToString() &&
            s.Status == "Approved");
        if (approverAlreadyActed) return false;

        var level = (await _db.ApprovalSteps.CountAsync(s => s.ApprovalRequestId == req.Id)) + 1;
        _db.ApprovalSteps.Add(new ApprovalStepEntity
        {
            TenantId = req.TenantId,
            ApprovalRequestId = req.Id,
            Level = level,
            ApproverName = approverId.ToString(),
            Status = "Approved",
            Comments = comments ?? "",
            ActionedAt = DateTime.UtcNow
        });

        req.Status = level >= 3 ? "Approved" : "Pending";
        req.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> RejectAsync(Guid approvalRequestId, Guid approverId, string reason)
    {
        var req = await _db.ApprovalRequests.FindAsync(approvalRequestId);
        if (req == null) return false;

        // Maker-checker: the requestor cannot reject on their own behalf either.
        if (string.Equals(req.Requestor, approverId.ToString(), StringComparison.OrdinalIgnoreCase))
            return false;

        req.Status = "Rejected";
        req.UpdatedAt = DateTime.UtcNow;
        _db.ApprovalSteps.Add(new ApprovalStepEntity
        {
            TenantId = req.TenantId,
            ApprovalRequestId = req.Id,
            Level = (await _db.ApprovalSteps.CountAsync(s => s.ApprovalRequestId == req.Id)) + 1,
            ApproverName = approverId.ToString(),
            Status = "Rejected",
            Comments = reason,
            ActionedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> EscalateAsync(Guid approvalRequestId)
    {
        var req = await _db.ApprovalRequests.FindAsync(approvalRequestId);
        if (req == null) return false;

        req.Status = "Escalated";
        req.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<List<ApprovalRequestDto>> GetPendingApprovalsAsync(Guid tenantId, Guid userId)
    {
        var requests = await _db.ApprovalRequests
            .Where(a => a.TenantId == tenantId && a.Status == "Pending")
            .OrderByDescending(a => a.RequestDate)
            .ToListAsync();

        return requests.Select(a => new ApprovalRequestDto
        {
            Id = a.Id,
            Module = a.Subject.Split(' ').FirstOrDefault() ?? "",
            DocumentType = a.Type,
            DocumentNumber = a.Subject,
            Amount = a.Amount ?? 0,
            RequestedByName = a.Requestor,
            CurrentLevel = _db.ApprovalSteps.Count(s => s.ApprovalRequestId == a.Id) + 1,
            MaxLevel = 3,
            Status = a.Status,
            CreatedAt = a.RequestDate
        }).ToList();
    }

    public async Task<ApprovalRequestDto?> GetApprovalByIdAsync(Guid id)
    {
        var a = await _db.ApprovalRequests.FindAsync(id);
        if (a == null) return null;

        return new ApprovalRequestDto
        {
            Id = a.Id,
            Module = a.Subject.Split(' ').FirstOrDefault() ?? "",
            DocumentType = a.Type,
            DocumentNumber = a.Subject,
            Amount = a.Amount ?? 0,
            RequestedByName = a.Requestor,
            CurrentLevel = await _db.ApprovalSteps.CountAsync(s => s.ApprovalRequestId == a.Id) + 1,
            MaxLevel = 3,
            Status = a.Status,
            CreatedAt = a.RequestDate
        };
    }

    public async Task<Guid?> GetNextApproverAsync(Guid approvalRequestId)
    {
        var request = await _db.ApprovalRequests.FindAsync(approvalRequestId);
        if (request == null || request.Status != "Pending") return null;

        // The latest step may be a pending assignment made by an admin.
        var latest = await _db.ApprovalSteps
            .Where(s => s.ApprovalRequestId == approvalRequestId)
            .OrderByDescending(s => s.Level).ThenByDescending(s => s.CreatedAt)
            .FirstOrDefaultAsync();
        if (latest != null && latest.Status == "Assigned" && Guid.TryParse(latest.ApproverName, out var assigned))
        {
            // Resolve active out-of-office substitute if one is configured for this approver/module.
            var now = DateTime.UtcNow;
            var mod = (request.Subject.Split(' ').FirstOrDefault() ?? "").Trim().ToUpperInvariant();
            var candidates = await _db.ApprovalDelegations.AsNoTracking()
                .Where(d => d.TenantId == request.TenantId &&
                            d.IsActive &&
                            d.DelegatorId == assigned &&
                            d.ValidFromUtc <= now &&
                            d.ValidToUtc >= now &&
                            (d.Module == "" || (mod != "" && d.Module == mod)))
                .ToListAsync();
            if (candidates.Count > 0)
            {
                var best = candidates
                    .OrderByDescending(d => d.Module != "")
                    .ThenByDescending(d => d.CreatedAt)
                    .First();
                return best.SubstituteId;
            }
            return assigned;
        }

        return null; // no approver configured for the next level
    }

    public async Task<bool> AssignApproverAsync(Guid approvalRequestId, Guid approverId, Guid assignedBy, bool isAdmin)
    {
        if (!isAdmin)
            throw new UnauthorizedAccessException("Only an administrator may assign an approver.");

        var request = await _db.ApprovalRequests.FindAsync(approvalRequestId);
        if (request == null || request.Status != "Pending") return false;

        // Do not overwrite an already assigned next approver.
        if (await GetNextApproverAsync(approvalRequestId) != null) return false;

        var level = (await _db.ApprovalSteps.CountAsync(s => s.ApprovalRequestId == approvalRequestId)) + 1;
        _db.ApprovalSteps.Add(new ApprovalStepEntity
        {
            TenantId = request.TenantId,
            ApprovalRequestId = approvalRequestId,
            Level = level,
            ApproverName = approverId.ToString(),
            Status = "Assigned",
            Comments = $"Assigned by admin {assignedBy}",
            ActionedAt = DateTime.UtcNow
        });
        request.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }
}