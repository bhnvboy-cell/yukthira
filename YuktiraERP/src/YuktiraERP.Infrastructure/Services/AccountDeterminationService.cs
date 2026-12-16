using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class AccountDeterminationService : IAccountDeterminationService
{
    private readonly YuktiraDbContext _db;

    public AccountDeterminationService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<string> ResolveAccountAsync(Guid tenantId, string transactionKey, string valuationClass, string fallbackAccount)
    {
        var match = await ResolveAccountWithTraceAsync(tenantId, transactionKey, valuationClass);
        return match?.AccountCode ?? fallbackAccount;
    }

    public async Task<AccountDeterminationRuleMatch?> ResolveAccountWithTraceAsync(Guid tenantId, string transactionKey, string valuationClass)
    {
        var key = transactionKey.Trim().ToUpperInvariant();
        var valClass = string.IsNullOrWhiteSpace(valuationClass) ? "*" : valuationClass.Trim().ToUpperInvariant();

        var rule = await _db.AccountDeterminationRules.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.TransactionKey == key && r.IsActive &&
                (r.ValuationClass == valClass || r.ValuationClass == "*"))
            .OrderByDescending(r => r.ValuationClass == valClass)
            .FirstOrDefaultAsync();

        if (rule == null) return null;

        return new AccountDeterminationRuleMatch(
            rule.TransactionKey,
            rule.ValuationClass,
            rule.AccountCode,
            rule.ValuationClass == "*");
    }
}
