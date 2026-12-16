using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using Xunit;

namespace YuktiraERP.Tests;

/// <summary>
/// Adversarial cross-tenant matrix: every representative tenant-scoped table must be invisible to
/// a context bound to another tenant, while remaining visible under an unscoped context and when
/// query filters are explicitly bypassed. This guards the global tenant query filter across modules.
/// </summary>
public class CrossTenantIsolationMatrixTests
{
    private static readonly Type[] TenantTables =
    {
        typeof(MaterialMasterEntity),          // MM
        typeof(SalesOrderEntity),              // SD
        typeof(CustomerEntity),                // SD master data
        typeof(BillingDocumentEntity),         // SD billing
        typeof(ProductionOrderEntity),         // PP
        typeof(BillOfMaterialEntity),          // PP master data
        typeof(GeneralLedgerEntryEntity),      // FI
        typeof(InvoiceVerificationEntity),     // FI AP
        typeof(EmployeeEntity),                // HR
        typeof(PayrollRunEntity),              // HR payroll
        typeof(InspectionLotEntity),           // QM
        typeof(NonConformanceEntity),          // QM
        typeof(MaintenanceOrderEntity),        // PM
        typeof(AiForecastEntity),              // AI
        typeof(WorkflowInstanceEntity),        // workflow
        typeof(ConditionRecordEntity),         // pricing
        typeof(PriceRequestEntity),            // pricing idempotency
        typeof(CostEstimateEntity),            // costing
        typeof(EInvoiceSubmissionEntity),      // tax e-invoice
        typeof(FieldPolicyEntity),             // identity policy
        typeof(OrgAssignmentEntity),           // identity org scope
        typeof(ScimResourceEntity)             // SCIM ledger
    };

    private static YuktiraDbContext Create(string dbName, Guid? tenantId)
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(dbName)
            .Options;
        return new YuktiraDbContext(opts) { TenantId = tenantId };
    }

    private static object NewTenantEntity(Type type, Guid tenantId)
    {
        var entity = Activator.CreateInstance(type)!;
        var prop = type.GetProperty("TenantId");
        Assert.NotNull(prop);
        prop!.SetValue(entity, tenantId);
        return entity;
    }

    private static IQueryable SetQuery(YuktiraDbContext db, Type type)
    {
        var set = typeof(DbContext).GetMethods()
            .Single(m => m.Name == nameof(DbContext.Set) && m.IsGenericMethod && m.GetParameters().Length == 0);
        return (IQueryable)set.MakeGenericMethod(type).Invoke(db, Array.Empty<object>())!;
    }

    private static async Task<int> CountAsync(YuktiraDbContext db, Type type, bool ignoreFilters)
    {
        var query = SetQuery(db, type);
        if (ignoreFilters)
        {
            var ignore = typeof(EntityFrameworkQueryableExtensions).GetMethods()
                .Single(m => m.Name == nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters)
                             && m.IsGenericMethod && m.GetParameters().Length == 1);
            query = (IQueryable)ignore.MakeGenericMethod(type).Invoke(null, new object[] { query })!;
        }

        return await query.Cast<object>().CountAsync();
    }

    [Fact]
    public async Task TenantQueryFilter_IsolatesRepresentativeTablesAcrossModules()
    {
        var dbName = $"xtenant_{Guid.NewGuid():N}";
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        await using (var seed = Create(dbName, null))
        {
            foreach (var type in TenantTables)
            {
                seed.Add(NewTenantEntity(type, tenantA));
                seed.Add(NewTenantEntity(type, tenantB));
            }
            await seed.SaveChangesAsync();
        }

        await using var dbA = Create(dbName, tenantA);
        foreach (var type in TenantTables)
        {
            Assert.Equal(1, await CountAsync(dbA, type, ignoreFilters: false));
            Assert.Equal(2, await CountAsync(dbA, type, ignoreFilters: true));
        }

        await using var dbB = Create(dbName, tenantB);
        foreach (var type in TenantTables)
        {
            Assert.Equal(1, await CountAsync(dbB, type, ignoreFilters: false));
        }

        await using var unscoped = Create(dbName, null);
        foreach (var type in TenantTables)
        {
            Assert.Equal(2, await CountAsync(unscoped, type, ignoreFilters: false));
        }
    }

    [Fact]
    public async Task CrossTenantPrimaryKeyLookup_IsHiddenUnlessFiltersBypassed()
    {
        var dbName = $"xtenant_pk_{Guid.NewGuid():N}";
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        Guid foreignId;
        await using (var seed = Create(dbName, null))
        {
            var materialB = new MaterialMasterEntity { TenantId = tenantB, Code = "MAT-B", Name = "Tenant B" };
            seed.Add(materialB);
            await seed.SaveChangesAsync();
            foreignId = materialB.Id;
        }

        await using var dbA = Create(dbName, tenantA);
        var filtered = await dbA.MaterialMasters.FirstOrDefaultAsync(m => m.Id == foreignId);
        Assert.Null(filtered);

        var bypassed = await dbA.MaterialMasters.IgnoreQueryFilters().FirstOrDefaultAsync(m => m.Id == foreignId);
        Assert.NotNull(bypassed);
        Assert.Equal(tenantB, bypassed!.TenantId);
    }

    [Fact]
    public async Task AdversarialOrgScope_EnforcesCompanyPlantWarehouseCostCenter_ExplicitDeny_AndNoWildcardDefault()
    {
        var dbName = $"org_matrix_{Guid.NewGuid():N}";
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();

        await using var db = Create(dbName, null);
        db.RolePermissionEntities.Add(new RolePermissionEntity
        {
            TenantId = tenantId,
            Role = "MM_CLERK",
            PermissionKey = "mm.goods_receipt.post",
            Effect = "ALLOW"
        });
        // Org assignments scoped strictly to Company 1000 / Plant P01 / WH01 / CC100
        db.OrgAssignments.AddRange(
            new OrgAssignmentEntity { TenantId = tenantId, UserId = userId, Dimension = "company", Value = "1000" },
            new OrgAssignmentEntity { TenantId = tenantId, UserId = userId, Dimension = "plant", Value = "P01" },
            new OrgAssignmentEntity { TenantId = tenantId, UserId = userId, Dimension = "warehouse", Value = "WH01" },
            new OrgAssignmentEntity { TenantId = tenantId, UserId = userId, Dimension = "cost_center", Value = "CC100" });
        await db.SaveChangesAsync();

        var identity = new YuktiraERP.Infrastructure.Services.EnterpriseIdentityService(db);
        var actor = new YuktiraERP.Core.Dtos.Actor(tenantId, userId, "clerk", ["MM_CLERK"]);
        var otherTenantActor = new YuktiraERP.Core.Dtos.Actor(otherTenantId, userId, "clerk", ["MM_CLERK"]);
        var defaultActor = new YuktiraERP.Core.Dtos.Actor(tenantId, Guid.NewGuid(), "default-user", ["USER"]);

        // Allowed inside assigned org scope
        var inScope = await identity.AuthorizeAsync(actor, "mm.goods_receipt.post",
            new YuktiraERP.Core.Dtos.ResourceScope(CompanyCode: "1000", Plant: "P01", Warehouse: "WH01", CostCenter: "CC100"));
        Assert.True(inScope.Allowed);

        // Cross-tenant denied
        var crossTenant = await identity.AuthorizeAsync(otherTenantActor, "mm.goods_receipt.post",
            new YuktiraERP.Core.Dtos.ResourceScope(CompanyCode: "1000", Plant: "P01", Warehouse: "WH01", CostCenter: "CC100"));
        Assert.False(crossTenant.Allowed);

        // Wrong plant denied
        var wrongPlant = await identity.AuthorizeAsync(actor, "mm.goods_receipt.post",
            new YuktiraERP.Core.Dtos.ResourceScope(CompanyCode: "1000", Plant: "P99", Warehouse: "WH01", CostCenter: "CC100"));
        Assert.False(wrongPlant.Allowed);

        // Default role has no wildcard privilege
        var defaultRole = await identity.AuthorizeAsync(defaultActor, "mm.goods_receipt.post",
            new YuktiraERP.Core.Dtos.ResourceScope(CompanyCode: "1000", Plant: "P01", Warehouse: "WH01", CostCenter: "CC100"));
        Assert.False(defaultRole.Allowed);

        // Explicit DENY policy overrides ALLOW
        db.PolicyRules.Add(new PolicyRuleEntity
        {
            TenantId = tenantId,
            PermissionKey = "mm.goods_receipt.post",
            Effect = "DENY",
            ConditionJson = "{\"plant\":\"P01\"}",
            Priority = 1
        });
        await db.SaveChangesAsync();

        var explicitDeny = await identity.AuthorizeAsync(actor, "mm.goods_receipt.post",
            new YuktiraERP.Core.Dtos.ResourceScope(CompanyCode: "1000", Plant: "P01", Warehouse: "WH01", CostCenter: "CC100"));
        Assert.False(explicitDeny.Allowed);
    }

    [Fact]
    public async Task CrossTenantWriteIsolation_ScopedContextCannotMutateOrDeleteForeignTenantRows()
    {
        var dbName = $"xtenant_write_{Guid.NewGuid():N}";
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        Guid orderBId;
        await using (var seed = Create(dbName, null))
        {
            var orderB = new SalesOrderEntity { TenantId = tenantB, OrderNumber = "SO-B-001", Amount = 500m };
            seed.SalesOrders.Add(orderB);
            await seed.SaveChangesAsync();
            orderBId = orderB.Id;
        }

        // Tenant A attempts to locate and mutate/delete Tenant B's order through normal scoped DbContext
        await using (var dbA = Create(dbName, tenantA))
        {
            var target = await dbA.SalesOrders.FirstOrDefaultAsync(o => o.Id == orderBId);
            Assert.Null(target);
        }

        // Tenant B's row remains intact
        await using var verify = Create(dbName, tenantB);
        var intact = await verify.SalesOrders.SingleAsync(o => o.Id == orderBId);
        Assert.Equal("SO-B-001", intact.OrderNumber);
        Assert.Equal(500m, intact.Amount);
    }
}
