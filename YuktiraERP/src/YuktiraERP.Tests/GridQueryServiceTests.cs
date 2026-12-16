using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class GridQueryServiceTests
{
    private static IQueryable<MaterialMasterEntity> Materials() => new List<MaterialMasterEntity>
    {
        new() { Code = "MAT-1", Name = "Widget", UOM = "EA", Status = "Active", Price = 10m },
        new() { Code = "MAT-2", Name = "Gadget", UOM = "KG", Status = "Active", Price = 250m },
        new() { Code = "MAT-3", Name = "Gizmo", UOM = "EA", Status = "Blocked", Price = 5m },
        new() { Code = "MAT-4", Name = "Widget Pro", UOM = "EA", Status = "Active", Price = 90m }
    }.AsQueryable();

    private static List<MaterialMasterEntity> Run(GridQuery query) =>
        new GridQueryService().Apply(Materials(), query).ToList();

    [Fact]
    public void NoQuery_ReturnsAll()
    {
        Assert.Equal(4, Run(new GridQuery()).Count);
    }

    [Fact]
    public void Eq_FiltersStrings()
    {
        var rows = Run(new GridQuery { Filter = "Status eq 'Active'" });
        Assert.Equal(3, rows.Count);
        Assert.All(rows, r => Assert.Equal("Active", r.Status));
    }

    [Fact]
    public void Gt_FiltersDecimals()
    {
        var rows = Run(new GridQuery { Filter = "Price gt 50" });
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.True(r.Price > 50));
    }

    [Fact]
    public void Contains_And_Startswith()
    {
        Assert.Equal(2, Run(new GridQuery { Filter = "Name contains 'Widget'" }).Count);
        Assert.Single(Run(new GridQuery { Filter = "Code startswith 'MAT-3'" }));
    }

    [Fact]
    public void MultipleClauses_AreAnded()
    {
        var rows = Run(new GridQuery { Filter = "Status eq 'Active' and UOM eq 'EA'" });
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal("EA", r.UOM));
    }

    [Fact]
    public void Sort_AscendingAndDescending()
    {
        var asc = Run(new GridQuery { Sort = "Price" });
        Assert.Equal(new[] { 5m, 10m, 90m, 250m }, asc.Select(r => r.Price));

        var desc = Run(new GridQuery { Sort = "Price desc" });
        Assert.Equal(new[] { 250m, 90m, 10m, 5m }, desc.Select(r => r.Price));
    }

    [Fact]
    public void Sort_MultipleFields()
    {
        var rows = Run(new GridQuery { Sort = "UOM, Price desc" });
        Assert.Equal("EA", rows[0].UOM);
        Assert.True(rows[0].Price >= rows[1].Price);
    }

    [Fact]
    public void Paging_AppliesAfterSort()
    {
        var page2 = Run(new GridQuery { Sort = "Price", Page = 2, PageSize = 2 });
        Assert.Equal(new[] { 90m, 250m }, page2.Select(r => r.Price));
    }

    [Fact]
    public async Task QueryAsync_ReturnsTotalBeforePaging()
    {
        await using var db = new YuktiraDbContext(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        db.MaterialMasters.AddRange(Materials().ToList());
        await db.SaveChangesAsync();

        var page = await new GridQueryService().QueryAsync(db.MaterialMasters, new GridQuery { Page = 1, PageSize = 2 });

        Assert.Equal(4, page.Total);
        Assert.Equal(2, page.Rows.Count);
    }

    [Fact]
    public void UnknownField_ThrowsActionableError()
    {
        var ex = Assert.Throws<ArgumentException>(() => Run(new GridQuery { Filter = "Bogus eq 'x'" }));
        Assert.Contains("Bogus", ex.Message);
    }

    [Fact]
    public void InvalidOperator_Throws()
    {
        Assert.Throws<ArgumentException>(() => Run(new GridQuery { Filter = "Status like 'A'" }));
    }

    [Fact]
    public void Contains_OnNonString_Throws()
    {
        Assert.Throws<ArgumentException>(() => Run(new GridQuery { Filter = "Price contains '1'" }));
    }
}
