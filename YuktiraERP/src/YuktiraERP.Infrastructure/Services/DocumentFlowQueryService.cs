using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Services;

public class DocumentFlowQueryService : IDocumentFlowQueryService
{
    private readonly YuktiraDbContext _db;

    public DocumentFlowQueryService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<DocumentFlowGraph> GetFlowAsync(string documentType, Guid documentId,
        CancellationToken ct = default)
    {
        var root = new DocumentFlowNode(documentType, documentId);

        // Downstream: follow Source → Target.
        var successors = await WalkAsync(documentType, documentId, downstream: true, ct);
        // Upstream: follow Target → Source.
        var predecessors = await WalkAsync(documentType, documentId, downstream: false, ct);

        return new DocumentFlowGraph(root, predecessors, successors);
    }

    private async Task<List<DocumentFlowNode>> WalkAsync(string documentType, Guid documentId,
        bool downstream, CancellationToken ct)
    {
        var visited = new HashSet<(string, Guid)> { (documentType, documentId) };
        var result = new List<DocumentFlowNode>();
        var frontier = new Queue<(string Type, Guid Id)>();
        frontier.Enqueue((documentType, documentId));

        while (frontier.Count > 0)
        {
            var (type, id) = frontier.Dequeue();
            var refs = downstream
                ? await _db.DocumentReferences.AsNoTracking()
                    .Where(r => r.SourceDocType == type && r.SourceDocId == id).ToListAsync(ct)
                : await _db.DocumentReferences.AsNoTracking()
                    .Where(r => r.TargetDocType == type && r.TargetDocId == id).ToListAsync(ct);

            foreach (var r in refs)
            {
                var next = downstream
                    ? (r.TargetDocType, r.TargetDocId)
                    : (r.SourceDocType, r.SourceDocId);
                if (visited.Add(next))
                {
                    result.Add(new DocumentFlowNode(next.Item1, next.Item2));
                    frontier.Enqueue(next);
                }
            }
        }

        return result;
    }
}
