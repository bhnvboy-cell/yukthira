using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Domain.UI;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Web.Pages.Admin;

/// <summary>Phase 10: Tenant Custom Fields designer & server-side validation workbench.</summary>
[Authorize(Policy = "AdminOrAbove")]
public class CustomFieldsModel : YuktiraPageModel
{
    private readonly ICustomFieldService _fields;
    private readonly ITenantContext _tenant;

    public CustomFieldsModel(ICustomFieldService fields, ITenantContext tenant)
    {
        _fields = fields;
        _tenant = tenant;
    }

    public TCodePageType PageType => TCodePageType.Configuration;
    public static readonly string[] DataTypes = { "TEXT", "NUMBER", "DECIMAL", "DATE", "BOOLEAN" };

    [BindProperty] public string TargetEntity { get; set; } = "PurchaseOrder";
    [BindProperty] public string FieldName { get; set; } = "";
    [BindProperty] public string FieldLabel { get; set; } = "";
    [BindProperty] public string DataType { get; set; } = "TEXT";
    [BindProperty] public bool IsRequired { get; set; }
    [BindProperty] public string ValidationRegex { get; set; } = "";

    public List<CustomFieldDefinition> Definitions { get; set; } = new();
    [TempData] public string? Message { get; set; }
    [TempData] public bool IsError { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
        => Definitions = await _fields.ListDefinitionsAsync(_tenant.TenantId, null, ct);

    public async Task<IActionResult> OnPostDefineAsync(CancellationToken ct)
    {
        try
        {
            await _fields.DefineFieldAsync(_tenant.TenantId, TargetEntity, FieldName, FieldLabel, DataType, IsRequired, ValidationRegex ?? "", ct);
            IsError = false;
            Message = $"Custom field '{FieldName}' saved on {TargetEntity}.";
        }
        catch (Exception ex)
        {
            IsError = true;
            Message = ex.Message;
        }
        return RedirectToPage();
    }
}
