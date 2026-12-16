using Microsoft.EntityFrameworkCore;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Security;
using YuktiraERP.Infrastructure.Services;
using Xunit;

namespace YuktiraERP.Tests;

public class Phase8PlatformTests
{
    private static YuktiraDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"phase8_{Guid.NewGuid():N}")
            .Options;
        return new YuktiraDbContext(opts);
    }

    [Fact]
    public async Task CustomFields_ValidateRegexAndPersistValues()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        db.CustomEntityFields.Add(new CustomEntityFieldEntity
        {
            TenantId = tenantId,
            TargetEntity = "SalesOrder",
            FieldName = "PoRef",
            FieldLabel = "Customer PO Reference",
            ValidationRegex = "^PO-[0-9]{4}$",
            IsRequired = true
        });
        await db.SaveChangesAsync();

        var enc = new AesEncryptionService(Convert.ToBase64String(new byte[32]));
        var svc = new Phase8PlatformService(db, enc);
        var recordId = Guid.NewGuid();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.SetCustomFieldValueAsync(tenantId, "SalesOrder", recordId, "PoRef", "INVALID"));

        var saved = await svc.SetCustomFieldValueAsync(tenantId, "SalesOrder", recordId, "PoRef", "PO-1234");
        Assert.Equal("PO-1234", saved.Value);
    }

    [Fact]
    public async Task IntegrationVault_EdiMdn_AsyncApi_AndHijriI18n_WorkCorrectly()
    {
        using var db = CreateInMemoryDb();
        var enc = new AesEncryptionService(Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)i).ToArray()));
        var svc = new Phase8PlatformService(db, enc);
        var tenantId = Guid.NewGuid();

        Assert.True(svc.GetBuiltInConnectorCatalog().Count >= 17);
        var cfg = await svc.UpsertConnectorAsync(tenantId, "STRIPE", "Stripe Payments", "PAYMENT", "{\"SecretKey\":\"sk_test_123\"}", "{}");
        Assert.StartsWith("gcm:", cfg.EncryptedCredentialsJson);

        var (mic, mdn) = svc.BuildAs2MdnReceipt("<msg-1@partner>", "UNB+UNOA:3+...");
        Assert.NotEmpty(mic);
        Assert.Contains("Received-Content-MIC", mdn);

        var as4 = svc.BuildAs4Ebms3Envelope("msg-as4-1", "OrderService", "SubmitOrder", "<Order/>");
        Assert.Contains("ebms/v3.0", as4);

        var asyncApi = svc.BuildAsyncApi30Json("api.yuktira.local");
        Assert.Contains("\"asyncapi\": \"3.0.0\"", asyncApi);

        var hijri = svc.ConvertGregorianToHijri(new DateTime(2026, 12, 9));
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", hijri);
        Assert.NotEmpty(svc.GetCountryCoaTemplate("SA"));
    }
}
