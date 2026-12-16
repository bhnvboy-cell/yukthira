using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Domain.UI;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Web.Pages.Transactions;

/// <summary>
/// Object page with document flow (U6): header facts for one document and its
/// predecessor/successor chain from common.document_references.
/// </summary>
[Authorize]
public class DocumentFlowModel : YuktiraPageModel
{
    private readonly IDocumentFlowQueryService _flow;
    private readonly IDocumentHistoryService _history;
    private readonly ITenantContext _tenant;

    public DocumentFlowModel(IDocumentFlowQueryService flow, IDocumentHistoryService history, ITenantContext tenant)
    {
        _flow = flow;
        _history = history;
        _tenant = tenant;
    }

    [BindProperty(SupportsGet = true)]
    public string Type { get; set; } = "";

    [BindProperty(SupportsGet = true)]
    public Guid Id { get; set; }

    public DocumentFlowGraph? Graph { get; set; }
    public List<DocumentHistoryEntry> History { get; set; } = new();
    public string? Error { get; set; }
    public TCodePageType PageType => TCodePageType.Overview;

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(Type) || Id == Guid.Empty)
        {
            Error = "Provide a document type and id, e.g. /Transactions/DocumentFlow?type=InspectionLot&id=<guid>.";
            return;
        }

        Graph = await _flow.GetFlowAsync(Type, Id, ct);
        History = await _history.GetHistoryAsync(_tenant.TenantId, Type, Id, 100, ct);
    }
}
