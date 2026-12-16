using YuktiraERP.Core.Domain.MasterData;

namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Business partner master with roles (H5). One partner record per tenant+code,
/// with customer/vendor/employee/lead/contact roles. Legacy module masters
/// (vendors, customers) keep working through this compatibility layer.
/// </summary>
public interface IBusinessPartnerService
{
    /// <summary>
    /// Creates the partner if missing and ensures the role exists. Idempotent on
    /// (tenant, code, role). Returns the partner.
    /// </summary>
    Task<BusinessPartner> EnsurePartnerAsync(Guid tenantId, string code, string name, PartnerRole role,
        string? legacySource = null, decimal creditLimit = 0m, string paymentTerms = "NET30");

    Task<BusinessPartner?> GetPartnerAsync(Guid tenantId, string code);
    Task<List<PartnerRole>> GetRolesAsync(Guid tenantId, string code);
    Task<List<BusinessPartner>> ListByRoleAsync(Guid tenantId, PartnerRole role);
}
