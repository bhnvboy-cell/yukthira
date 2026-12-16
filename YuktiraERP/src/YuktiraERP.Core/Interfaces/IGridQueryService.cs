namespace YuktiraERP.Core.Interfaces;

/// <summary>
/// Server-side grid querying (U5): OData-style filtering, sorting and paging
/// composed over IQueryable so rows are never loaded just to be filtered in
/// memory. Supported operators: eq, neq, gt, gte, lt, lte, contains, startswith
/// (clauses joined by "and"). Sort: "Field", "Field desc", comma-separated.
/// </summary>
public interface IGridQueryService
{
    IQueryable<T> Apply<T>(IQueryable<T> source, GridQuery query) where T : class;
    Task<GridPage<T>> QueryAsync<T>(IQueryable<T> source, GridQuery query, CancellationToken ct = default) where T : class;
}

public class GridQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
    public string? Filter { get; set; }
    public string? Sort { get; set; }
}

public record GridPage<T>(int Total, int Page, int PageSize, List<T> Rows);
