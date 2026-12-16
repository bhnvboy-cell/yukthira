using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;
using YuktiraERP.Api.Controllers;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Tests;

public class TransportHardeningTests
{
    private sealed class FixedTenantContext : ITenantContext
    {
        public Guid TenantId { get; init; }
        public string TenantCode => "T1";
        public string TenantName => "Tenant One";
        public string SchemaPrefix => "t1";
        public bool IsResolved => true;
    }

    private static (TransportController controller, YuktiraDbContext db, Guid tenantId) CreateSut()
    {
        var tenantId = Guid.NewGuid();
        var db = new YuktiraDbContext(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"transport_{Guid.NewGuid():N}")
            .Options) { TenantId = tenantId };
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Transport:SigningKey"] = "unit-test-transport-signing-key-32-chars!!"
            })
            .Build();
        var controller = new TransportController(db, new FixedTenantContext { TenantId = tenantId }, config);
        return (controller, db, tenantId);
    }

    [Fact]
    public async Task Transport_RejectsTamperedSignature_AndSecretPayloads()
    {
        var (sut, db, _) = CreateSut();
        await using var _ = db;

        var payloadJson = "{\"AccountRules\":[],\"NumberRanges\":[],\"CustomFields\":[]}";
        var badSig = await sut.DryRun(new TransportImportRequest
        {
            PayloadJson = payloadJson,
            Signature = "0000000000000000000000000000000000000000000000000000000000000000",
            TargetEnvironment = "PROD"
        });
        Assert.IsType<BadRequestObjectResult>(badSig);

        var secretJson = "{\"AccountRules\":[],\"PasswordHash\":\"$2a$11$secret\"}";
        var secretSig = sut.SignPayload(secretJson);
        var secretResult = await sut.DryRun(new TransportImportRequest
        {
            PayloadJson = secretJson,
            Signature = secretSig,
            TargetEnvironment = "QA"
        });
        Assert.IsType<BadRequestObjectResult>(secretResult);
    }

    [Fact]
    public async Task Transport_RequiresDiffApprovalForProd_AppliesAtomically_AndCreatesCompensatingRollback()
    {
        var (sut, db, tenantId) = CreateSut();
        await using var _ = db;

        db.AccountDeterminationRules.Add(new AccountDeterminationRuleEntity
        {
            TenantId = tenantId,
            TransactionKey = "BSX",
            ValuationClass = "3000",
            AccountCode = "140000",
            Description = "Original Inventory",
            IsActive = true
        });
        await db.SaveChangesAsync();

        var incoming = new TransportPayload
        {
            AccountRules =
            [
                new AccountDeterminationRuleEntity
                {
                    TenantId = tenantId,
                    TransactionKey = "BSX",
                    ValuationClass = "3000",
                    AccountCode = "140999",
                    Description = "Updated Inventory",
                    IsActive = true
                }
            ]
        };
        var payloadJson = System.Text.Json.JsonSerializer.Serialize(incoming);
        var sig = sut.SignPayload(payloadJson);

        // PROD apply without approved diff hash must fail
        var unapproved = await sut.Apply(new TransportImportRequest
        {
            PayloadJson = payloadJson,
            Signature = sig,
            TargetEnvironment = "PROD"
        });
        Assert.IsType<BadRequestObjectResult>(unapproved);

        // Apply with matching diff hash succeeds
        var diffHash = TransportController.ComputeDiffHash(payloadJson, "PROD");
        var applied = await sut.Apply(new TransportImportRequest
        {
            PayloadJson = payloadJson,
            Signature = sig,
            TargetEnvironment = "PROD",
            ApprovedDiffHash = diffHash
        });
        Assert.IsType<OkObjectResult>(applied);
        var ruleAfterApply = await db.AccountDeterminationRules.SingleAsync(r => r.TenantId == tenantId && r.TransactionKey == "BSX");
        Assert.Equal("140999", ruleAfterApply.AccountCode);

        // Rollback restores prior state AND creates a signed compensating rollback package
        var importedPkg = await db.TransportPackages.SingleAsync(p => p.TenantId == tenantId && p.Status == "Imported");
        var rollback = await sut.Rollback(importedPkg.Id);
        Assert.IsType<OkObjectResult>(rollback);

        var ruleAfterRollback = await db.AccountDeterminationRules.SingleAsync(r => r.TenantId == tenantId && r.TransactionKey == "BSX");
        Assert.Equal("140000", ruleAfterRollback.AccountCode);
        var compensating = await db.TransportPackages.SingleAsync(p => p.TenantId == tenantId && p.Status == "CompensatingRollback");
        Assert.True(sut.VerifySignature(compensating.PayloadJson, compensating.Signature));
    }

    [Fact]
    public void SqlMigrationRunner_DetectsConcurrentIndexScripts_AndSplitsStatementsSafely()
    {
        var concurrentSql = """
            -- migration: non-transactional
            CREATE INDEX CONCURRENTLY IF NOT EXISTS idx_gl_tenant_date
                ON yuktira_fi.fi_documents (tenant_id, posting_date);
            CREATE UNIQUE INDEX CONCURRENTLY IF NOT EXISTS idx_mat_code
                ON yuktira_mm.material_masters (tenant_id, material_code) WHERE note <> 'a;b';
            """;

        Assert.True(SqlMigrationRunner.RequiresNonTransactionalExecution(concurrentSql));
        var stmts = SqlMigrationRunner.SplitStatements(concurrentSql);
        Assert.Equal(2, stmts.Count);
        Assert.Contains("idx_gl_tenant_date", stmts[0]);
        Assert.Contains("'a;b'", stmts[1]);

        Assert.False(SqlMigrationRunner.RequiresNonTransactionalExecution("ALTER TABLE foo ADD COLUMN bar text;"));
    }
}
