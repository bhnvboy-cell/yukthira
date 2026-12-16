using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Domain.Common;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class DocumentFlowQueryServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static DocumentReference Link(string sourceType, Guid sourceId, string targetType, Guid targetId) => new()
    {
        SourceDocType = sourceType,
        SourceDocId = sourceId,
        TargetDocType = targetType,
        TargetDocId = targetId,
        LinkType = DocumentFlowType.Successor
    };

    [Fact]
    public async Task Flow_FromMiddleDocument_ReturnsTransitivePredecessorsAndSuccessors()
    {
        using var db = CreateDb();
        var pr = Guid.NewGuid();
        var po = Guid.NewGuid();
        var gr = Guid.NewGuid();
        var lot = Guid.NewGuid();
        var ud = Guid.NewGuid();

        db.DocumentReferences.AddRange(
            Link("PR", pr, "PO", po),
            Link("PO", po, "GR", gr),
            Link("GR", gr, "InspectionLot", lot),
            Link("InspectionLot", lot, "UsageDecision", ud));
        await db.SaveChangesAsync();

        var graph = await new DocumentFlowQueryService(db).GetFlowAsync("GR", gr);

        Assert.Equal("GR", graph.Root.DocumentType);
        var preds = graph.Predecessors.Select(p => p.DocumentType).ToList();
        Assert.Equal(2, preds.Count);
        Assert.Contains("PO", preds);
        Assert.Contains("PR", preds);

        var succs = graph.Successors.Select(s => s.DocumentType).ToList();
        Assert.Equal(2, succs.Count);
        Assert.Contains("InspectionLot", succs);
        Assert.Contains("UsageDecision", succs);
    }

    [Fact]
    public async Task Flow_IsCycleSafe()
    {
        using var db = CreateDb();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        db.DocumentReferences.AddRange(Link("A", a, "B", b), Link("B", b, "A", a));
        await db.SaveChangesAsync();

        var graph = await new DocumentFlowQueryService(db).GetFlowAsync("A", a);

        Assert.Single(graph.Successors);
        Assert.Single(graph.Predecessors);
    }

    [Fact]
    public async Task Flow_UnknownDocument_ReturnsEmptyGraph()
    {
        using var db = CreateDb();
        var graph = await new DocumentFlowQueryService(db).GetFlowAsync("Nothing", Guid.NewGuid());

        Assert.Empty(graph.Predecessors);
        Assert.Empty(graph.Successors);
    }

    [Fact]
    public async Task Flow_DoesNotLeakAcrossUnrelatedDocuments()
    {
        using var db = CreateDb();
        var po = Guid.NewGuid();
        var gr = Guid.NewGuid();
        var other = Guid.NewGuid();
        db.DocumentReferences.AddRange(
            Link("PO", po, "GR", gr),
            Link("PO", other, "GR", Guid.NewGuid()));
        await db.SaveChangesAsync();

        var graph = await new DocumentFlowQueryService(db).GetFlowAsync("PO", po);

        Assert.Single(graph.Successors);
        Assert.Equal(gr, graph.Successors[0].DocumentId);
    }
}
