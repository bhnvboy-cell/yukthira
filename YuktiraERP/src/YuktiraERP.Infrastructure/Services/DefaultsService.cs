using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Services;

public class DefaultsService : IDefaultsService
{
    private readonly YuktiraDbContext _db;

    public DefaultsService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<List<DefaultValue>> GetDefaultsAsync(Guid tenantId, string documentType,
        string partnerCode, string? materialCode = null, CancellationToken ct = default)
    {
        var defaults = new List<DefaultValue>();
        var type = (documentType ?? "").Trim().ToLowerInvariant();

        if (type is "purchaseorder" or "po" or "purchase_requisition" or "pr")
        {
            var vendor = await _db.Vendors.AsNoTracking()
                .FirstOrDefaultAsync(v => v.TenantId == tenantId && v.Code == partnerCode, ct);
            if (vendor != null)
            {
                defaults.Add(new("VendorName", vendor.Name, $"Vendor {vendor.Code} (vendor_masters)"));
                defaults.Add(new("PaymentTerms", vendor.PaymentTerms, $"Payment terms from vendor {vendor.Code}"));
            }
        }
        else if (type is "salesorder" or "so" or "invoice")
        {
            var customer = await _db.Customers.AsNoTracking()
                .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Code == partnerCode, ct);
            if (customer != null)
            {
                defaults.Add(new("CustomerName", customer.Name, $"Customer {customer.Code} (customer_masters)"));
                defaults.Add(new("PaymentTerms", customer.PaymentTerms, $"Payment terms from customer {customer.Code}"));
                if (customer.CreditLimit > 0)
                    defaults.Add(new("CreditLimit", customer.CreditLimit.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        $"Credit limit from customer {customer.Code}"));
            }
        }

        // One partner master with roles (H5): enrich from the partner master when present.
        var partner = await _db.MasterBusinessPartners.AsNoTracking()
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Code == partnerCode, ct);
        if (partner != null)
        {
            defaults.Add(new("Currency", partner.CurrencyCode, $"Currency from business partner {partner.Code}"));
            if (!defaults.Any(d => d.Field == "PaymentTerms"))
                defaults.Add(new("PaymentTerms", partner.PaymentTermsCode,
                    $"Payment terms from business partner {partner.Code}"));
        }

        if (!string.IsNullOrWhiteSpace(materialCode))
        {
            var material = await _db.MaterialMasters.AsNoTracking()
                .FirstOrDefaultAsync(m => m.TenantId == tenantId && m.Code == materialCode, ct);
            if (material != null)
            {
                defaults.Add(new("UOM", material.UOM, $"Base unit from material {material.Code}"));
                if (material.Price > 0)
                    defaults.Add(new("UnitPrice", material.Price.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        $"Price from material {material.Code}"));
            }
        }

        return defaults;
    }
}
