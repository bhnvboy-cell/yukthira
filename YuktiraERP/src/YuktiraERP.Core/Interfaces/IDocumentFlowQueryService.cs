namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Document flow for the object page (U6): walks common.document_references
/// upstream (predecessors) and downstream (successors), cycle-safe.
/// </summary>
public interface IDocumentFlowQueryService
{
    Task<DocumentFlowGraph> GetFlowAsync(string documentType, Guid documentId, CancellationToken ct = default);
}

public record DocumentFlowNode(string DocumentType, Guid DocumentId);

public record DocumentFlowGraph(DocumentFlowNode Root, List<DocumentFlowNode> Predecessors,
    List<DocumentFlowNode> Successors);
