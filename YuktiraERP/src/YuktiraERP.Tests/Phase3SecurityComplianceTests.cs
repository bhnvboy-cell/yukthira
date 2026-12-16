using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Security;
using Xunit;

namespace YuktiraERP.Tests;

public class Phase3SecurityComplianceTests
{
    private static YuktiraDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"phase3_{Guid.NewGuid():N}")
            .Options;
        return new YuktiraDbContext(opts);
    }

    [Fact]
    public void AesGcmEncryption_SupportsRoundTripAndKeyRotation()
    {
        var keyV1 = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray());
        var keyV2 = Enumerable.Range(100, 32).Select(i => (byte)i).ToArray();
        var provider = new ConfigurableKeyProvider(keyV1, "v1");
        var enc = new AesEncryptionService(provider);

        var cipherV1 = enc.Encrypt("Sensitive-Bank-IBAN-12345");
        Assert.StartsWith("gcm:v1:", cipherV1);
        Assert.Equal("Sensitive-Bank-IBAN-12345", enc.Decrypt(cipherV1));

        provider.RegisterKey("v2", keyV2);
        var cipherV2 = enc.RotateReEncrypt(cipherV1);
        Assert.StartsWith("gcm:v2:", cipherV2);
        Assert.Equal("Sensitive-Bank-IBAN-12345", enc.Decrypt(cipherV2));
    }

    [Fact]
    public async Task MfaHardening_RecoveryCodesSingleUse_AndStepUpTokenValidates()
    {
        using var db = CreateInMemoryDb();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Secret"] = "test-secret-for-phase3-unit-tests-only-32chars" })
            .Build();
        var svc = new MfaHardeningService(db, config);
        var tenantId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        var codes = await svc.GenerateRecoveryCodesAsync(tenantId, userId, 4);
        Assert.Equal(4, codes.Count);

        Assert.True(await svc.VerifyAndConsumeRecoveryCodeAsync(tenantId, userId, codes[0]));
        Assert.False(await svc.VerifyAndConsumeRecoveryCodeAsync(tenantId, userId, codes[0]));

        var token = svc.IssueStepUpToken(tenantId, userId, "payment-run");
        Assert.True(svc.ValidateStepUpToken(token, tenantId, userId, "payment-run"));
        Assert.False(svc.ValidateStepUpToken(token, tenantId, userId, "different-action"));
    }

    [Fact]
    public async Task OrgAuthorization_EnforcesOrgDimensionsAndMasksFields()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        db.OrgAuthorizationRules.Add(new OrgAuthorizationRuleEntity
        {
            TenantId = tenantId,
            RoleName = "PLANT_MANAGER",
            CompanyCode = "1000",
            Plant = "P01",
            Warehouse = "*",
            CostCenter = "CC10",
            SalesOrg = "*",
            MaskedFieldsCsv = "Salary,BankAccount",
            IsActive = true
        });
        await db.SaveChangesAsync();

        var auth = new OrgAuthorizationService(db);
        Assert.True(await auth.IsAuthorizedAsync(tenantId, "PLANT_MANAGER", null, "1000", "P01", "WH9", "CC10"));
        Assert.False(await auth.IsAuthorizedAsync(tenantId, "PLANT_MANAGER", null, "1000", "P02", "WH9", "CC10"));

        var masked = await auth.GetMaskedFieldsAsync(tenantId, "PLANT_MANAGER", null);
        var row = new Dictionary<string, object?> { ["Name"] = "Alice", ["Salary"] = 120000m, ["BankAccount"] = "DE89..." };
        var sanitized = auth.ApplyFieldMasking(row, masked);
        Assert.Equal("Alice", sanitized["Name"]);
        Assert.Equal("***MASKED***", sanitized["Salary"]);
        Assert.Equal("***MASKED***", sanitized["BankAccount"]);
    }
}
