using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Domain.Finance;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class SetupWizardService : ISetupWizardService
{
    private readonly YuktiraDbContext _db;

    public SetupWizardService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<SetupApplyResult> ApplyCountryTemplateAsync(Guid tenantId, string countryCode,
        CancellationToken ct = default)
    {
        var country = string.IsNullOrWhiteSpace(countryCode) ? "GENERIC" : countryCode.Trim().ToUpperInvariant();
        var messages = new List<string>();
        int accounts = 0, taxCodes = 0, ranges = 0;

        foreach (var (code, name, type) in CountryTemplates.ChartOfAccounts(country))
        {
            if (await _db.Accounts.AnyAsync(a => a.AccountCode == code, ct)) continue;
            _db.Accounts.Add(new AccountEntity { AccountCode = code, AccountName = name, Type = type });
            accounts++;
        }
        messages.Add($"{accounts} GL account(s) added.");

        foreach (var (code, name, rate, taxType) in CountryTemplates.TaxCodes(country))
        {
            if (await _db.TaxCodes.AnyAsync(t => t.TenantId == tenantId && t.Code == code, ct)) continue;
            _db.TaxCodes.Add(new TaxCodeEntity
            {
                TenantId = tenantId,
                Code = code,
                Name = name,
                Rate = rate,
                TaxType = taxType,
                TaxAccountCode = "2300",
                IsActive = true
            });
            taxCodes++;
        }
        messages.Add($"{taxCodes} tax code(s) added.");

        foreach (var (module, prefix, name) in CountryTemplates.NumberRanges())
        {
            if (await _db.NumberRangeDefinitions.AnyAsync(n =>
                    n.TenantId == tenantId && n.Module == module && n.Prefix == prefix, ct))
                continue;
            _db.NumberRangeDefinitions.Add(new NumberRangeDefinitionEntity
            {
                TenantId = tenantId,
                Module = module,
                Prefix = prefix,
                Code = prefix,
                Name = name,
                NextNumber = 1
            });
            ranges++;
        }
        messages.Add($"{ranges} number range(s) added.");

        await _db.SaveChangesAsync(ct);
        return new SetupApplyResult(country, accounts, taxCodes, ranges, messages);
    }

    public async Task<SetupChecklist> GetChecklistAsync(Guid tenantId, string countryCode = "",
        CancellationToken ct = default)
    {
        var accountCount = await _db.Accounts.CountAsync(ct);
        var taxCount = await _db.TaxCodes.CountAsync(t => t.TenantId == tenantId, ct);
        var rangeCount = await _db.NumberRangeDefinitions.CountAsync(n => n.TenantId == tenantId, ct);
        var userCount = await _db.AdminUsers.CountAsync(ct);
        var orgCount = await _db.OrgStructures.CountAsync(o => o.TenantId == tenantId, ct);
        var determCount = await _db.AccountDeterminationRules.CountAsync(r => r.TenantId == tenantId, ct);

        var items = new List<SetupChecklistItem>
        {
            new("coa", "Chart of accounts loaded", accountCount >= 4, $"{accountCount} account(s)"),
            new("tax", "Tax codes configured", taxCount > 0, $"{taxCount} tax code(s)"),
            new("numrange", "Number ranges configured", rangeCount > 0, $"{rangeCount} number range(s)"),
            new("users", "Users created", userCount > 0, $"{userCount} user(s)"),
            new("org", "Org structure maintained", orgCount > 0, $"{orgCount} org assignment(s)"),
            new("determination", "Account determination rules", determCount > 0, $"{determCount} rule(s)")
        };

        return new SetupChecklist(tenantId, countryCode ?? "",
            items.Count(i => i.Done), items.Count, items);
    }
}
