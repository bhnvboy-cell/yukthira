namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Account determination engine (OBYC/VKOA). Resolves GL accounts from configurable
/// rule tables keyed by transaction key, valuation class, and optional condition
/// fields. No hardcoded account numbers anywhere in posting paths.
/// </summary>
public interface IAccountDeterminationService
{
    /// <summary>
    /// Resolves the GL account code for a given transaction key and valuation class.
    /// Specific valuation class match takes precedence over wildcard "*".
    /// Returns the fallback account when no active rule matches.
    /// </summary>
    Task<string> ResolveAccountAsync(Guid tenantId, string transactionKey, string valuationClass, string fallbackAccount);

    /// <summary>
    /// Returns the matched rule (if any) for trace/explain purposes.
    /// </summary>
    Task<AccountDeterminationRuleMatch?> ResolveAccountWithTraceAsync(Guid tenantId, string transactionKey, string valuationClass);
}

public record AccountDeterminationRuleMatch(string TransactionKey, string ValuationClass, string AccountCode, bool IsWildcardMatch);
