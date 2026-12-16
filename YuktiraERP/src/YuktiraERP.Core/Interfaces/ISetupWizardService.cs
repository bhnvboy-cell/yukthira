namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Setup wizard (X7): applies a country template (chart of accounts, tax codes,
/// number ranges) idempotently and reports a go-live checklist.
/// </summary>
public interface ISetupWizardService
{
    Task<SetupApplyResult> ApplyCountryTemplateAsync(Guid tenantId, string countryCode,
        CancellationToken ct = default);

    Task<SetupChecklist> GetChecklistAsync(Guid tenantId, string countryCode = "",
        CancellationToken ct = default);
}

public record SetupApplyResult(string CountryCode, int AccountsCreated, int TaxCodesCreated,
    int NumberRangesCreated, List<string> Messages);

public record SetupChecklistItem(string Code, string Title, bool Done, string Detail);

public record SetupChecklist(Guid TenantId, string CountryCode, int Completed, int Total,
    List<SetupChecklistItem> Items);
