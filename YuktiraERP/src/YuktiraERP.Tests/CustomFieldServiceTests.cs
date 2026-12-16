using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class CustomFieldServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task DefineField_ThenSetValidValue_RoundTrips()
    {
        using var db = CreateDb();
        var svc = new CustomFieldService(db);
        var tenantId = Guid.NewGuid();
        var recordId = Guid.NewGuid();

        await svc.DefineFieldAsync(tenantId, "SalesOrder", "ProjectRef", "Project", "TEXT");
        await svc.SetValueAsync(tenantId, "SalesOrder", recordId, "ProjectRef", "PRJ-1");

        var values = await svc.GetValuesAsync(tenantId, "SalesOrder", recordId);
        Assert.Single(values);
        Assert.Equal("PRJ-1", values[0].Value);
    }

    [Fact]
    public async Task DefineField_UpsertByIdentity()
    {
        using var db = CreateDb();
        var svc = new CustomFieldService(db);
        var tenantId = Guid.NewGuid();

        await svc.DefineFieldAsync(tenantId, "SalesOrder", "F1", "Label A", "TEXT");
        await svc.DefineFieldAsync(tenantId, "SalesOrder", "F1", "Label B", "NUMBER", isRequired: true);

        var defs = await svc.ListDefinitionsAsync(tenantId);
        Assert.Single(defs);
        Assert.Equal("Label B", defs[0].FieldLabel);
        Assert.Equal("NUMBER", defs[0].DataType);
        Assert.True(defs[0].IsRequired);
    }

    [Fact]
    public async Task UnsupportedDataType_IsRejected()
    {
        using var db = CreateDb();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            new CustomFieldService(db).DefineFieldAsync(Guid.NewGuid(), "SO", "F", "F", "JSONB"));
    }

    [Fact]
    public async Task InvalidRegex_IsRejected()
    {
        using var db = CreateDb();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            new CustomFieldService(db).DefineFieldAsync(Guid.NewGuid(), "SO", "F", "F", "TEXT", validationRegex: "[("));
    }

    [Fact]
    public async Task SetValue_TypeMismatch_IsRejected()
    {
        using var db = CreateDb();
        var svc = new CustomFieldService(db);
        var tenantId = Guid.NewGuid();
        await svc.DefineFieldAsync(tenantId, "SO", "Amount", "Amount", "NUMBER");

        var ex = await Assert.ThrowsAsync<FieldControlViolationException>(() =>
            svc.SetValueAsync(tenantId, "SO", Guid.NewGuid(), "Amount", "not-a-number"));
        Assert.Equal("CF002", ex.Issues[0].Code);
    }

    [Fact]
    public async Task SetValue_RequiredMissing_IsRejected()
    {
        using var db = CreateDb();
        var svc = new CustomFieldService(db);
        var tenantId = Guid.NewGuid();
        await svc.DefineFieldAsync(tenantId, "SO", "Must", "Must", "TEXT", isRequired: true);

        var ex = await Assert.ThrowsAsync<FieldControlViolationException>(() =>
            svc.SetValueAsync(tenantId, "SO", Guid.NewGuid(), "Must", " "));
        Assert.Equal("CF001", ex.Issues[0].Code);
    }

    [Fact]
    public async Task SetValue_RegexViolation_IsRejected()
    {
        using var db = CreateDb();
        var svc = new CustomFieldService(db);
        var tenantId = Guid.NewGuid();
        await svc.DefineFieldAsync(tenantId, "SO", "GST", "GST No", "TEXT", validationRegex: @"^\d{2}[A-Z]{5}\d{4}[A-Z]\d[ZX]\d$");

        await Assert.ThrowsAsync<FieldControlViolationException>(() =>
            svc.SetValueAsync(tenantId, "SO", Guid.NewGuid(), "GST", "bad"));
    }

    [Fact]
    public async Task ValidatePayload_ReturnsAllIssues()
    {
        using var db = CreateDb();
        var svc = new CustomFieldService(db);
        var tenantId = Guid.NewGuid();
        await svc.DefineFieldAsync(tenantId, "SO", "Req", "Required field", "TEXT", isRequired: true);
        await svc.DefineFieldAsync(tenantId, "SO", "Num", "Number field", "NUMBER");

        var issues = await svc.ValidateAsync(tenantId, "SO", new Dictionary<string, string> { ["Num"] = "abc" });

        Assert.Equal(2, issues.Count);
        Assert.Contains(issues, i => i.Code == "CF001" && i.Field == "Req");
        Assert.Contains(issues, i => i.Code == "CF002" && i.Field == "Num");
    }

    [Fact]
    public async Task Values_AreTenantAndRecordIsolated()
    {
        using var db = CreateDb();
        var svc = new CustomFieldService(db);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var record = Guid.NewGuid();
        await svc.DefineFieldAsync(tenantA, "SO", "F", "F", "TEXT");
        await svc.SetValueAsync(tenantA, "SO", record, "F", "A");

        Assert.Empty(await svc.GetValuesAsync(tenantB, "SO", record));
        Assert.Empty(await svc.GetValuesAsync(tenantA, "SO", Guid.NewGuid()));
    }

    [Fact]
    public async Task SetValue_Twice_UpdatesInsteadOfDuplicating()
    {
        using var db = CreateDb();
        var svc = new CustomFieldService(db);
        var tenantId = Guid.NewGuid();
        var record = Guid.NewGuid();
        await svc.DefineFieldAsync(tenantId, "SO", "F", "F", "TEXT");

        await svc.SetValueAsync(tenantId, "SO", record, "F", "one");
        await svc.SetValueAsync(tenantId, "SO", record, "F", "two");

        var values = await svc.GetValuesAsync(tenantId, "SO", record);
        Assert.Single(values);
        Assert.Equal("two", values[0].Value);
    }
}
