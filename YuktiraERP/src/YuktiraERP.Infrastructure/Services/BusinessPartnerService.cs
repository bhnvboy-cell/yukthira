using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Domain.MasterData;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Services;

public class BusinessPartnerService : IBusinessPartnerService
{
    private readonly YuktiraDbContext _db;

    public BusinessPartnerService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<BusinessPartner> EnsurePartnerAsync(Guid tenantId, string code, string name, PartnerRole role,
        string? legacySource = null, decimal creditLimit = 0m, string paymentTerms = "NET30")
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Partner code is required.", nameof(code));

        var partner = await _db.MasterBusinessPartners
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Code == code);

        if (partner == null)
        {
            partner = new BusinessPartner
            {
                TenantId = tenantId,
                Code = code,
                Name = name,
                CurrencyCode = "USD",
                CreditLimit = creditLimit,
                PaymentTermsCode = paymentTerms
            };
            _db.MasterBusinessPartners.Add(partner);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(name)) partner.Name = name;
            if (creditLimit > 0) partner.CreditLimit = creditLimit;
            if (!string.IsNullOrWhiteSpace(paymentTerms)) partner.PaymentTermsCode = paymentTerms;
        }

        // Keep the legacy Type flag consistent with the role set.
        var roles = await _db.MasterBusinessPartnerRoles
            .Where(r => r.TenantId == tenantId && r.BusinessPartnerId == partner.Id && r.IsActive)
            .Select(r => r.Role)
            .ToListAsync();
        roles.Add(role);
        partner.Type = roles.Contains(PartnerRole.Customer) && roles.Contains(PartnerRole.Vendor)
            ? PartnerType.Both
            : roles.Contains(PartnerRole.Vendor) ? PartnerType.Vendor : PartnerType.Customer;

        var existingRole = await _db.MasterBusinessPartnerRoles
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.BusinessPartnerId == partner.Id && r.Role == role);
        if (existingRole == null)
        {
            _db.MasterBusinessPartnerRoles.Add(new BusinessPartnerRole
            {
                TenantId = tenantId,
                BusinessPartnerId = partner.Id,
                Role = role,
                LegacySource = legacySource,
                IsActive = true
            });
        }
        else if (!existingRole.IsActive)
        {
            existingRole.IsActive = true;
        }

        await _db.SaveChangesAsync();
        return partner;
    }

    public Task<BusinessPartner?> GetPartnerAsync(Guid tenantId, string code) =>
        _db.MasterBusinessPartners.FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Code == code);

    public async Task<List<PartnerRole>> GetRolesAsync(Guid tenantId, string code)
    {
        var partner = await GetPartnerAsync(tenantId, code);
        if (partner == null) return new List<PartnerRole>();
        return await _db.MasterBusinessPartnerRoles
            .Where(r => r.TenantId == tenantId && r.BusinessPartnerId == partner.Id && r.IsActive)
            .OrderBy(r => r.Role)
            .Select(r => r.Role)
            .ToListAsync();
    }

    public async Task<List<BusinessPartner>> ListByRoleAsync(Guid tenantId, PartnerRole role)
    {
        var partnerIds = _db.MasterBusinessPartnerRoles
            .Where(r => r.TenantId == tenantId && r.Role == role && r.IsActive)
            .Select(r => r.BusinessPartnerId);
        return await _db.MasterBusinessPartners
            .Where(p => p.TenantId == tenantId && partnerIds.Contains(p.Id))
            .OrderBy(p => p.Code)
            .ToListAsync();
    }
}
