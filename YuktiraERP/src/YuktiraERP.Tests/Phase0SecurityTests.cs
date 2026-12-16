using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class Phase0SecurityTests
{
    private static YuktiraDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new YuktiraDbContext(options);
    }

    [Fact]
    public void WebhookHmacSignature_ValidatesAndRejectsTamperOrReplay()
    {
        const string secret = "whsec_test_secret_12345";
        const string payload = "{\"event_type\":\"po.approved\",\"entity_id\":\"PO-1001\"}";
        var now = new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        WebhookService.ApplySignatureHeaders(content, secret, payload, now);

        Assert.False(content.Headers.Contains("X-Webhook-Secret"));
        Assert.True(content.Headers.TryGetValues("X-Yuktira-Signature", out var sigVals));
        Assert.True(content.Headers.TryGetValues("X-Yuktira-Timestamp", out var tsVals));

        var sig = string.Join("", sigVals);
        var ts = string.Join("", tsVals);

        Assert.StartsWith("sha256=", sig);
        Assert.True(WebhookService.VerifySignature(secret, ts, payload, sig, 300, now.AddSeconds(60)));
        Assert.False(WebhookService.VerifySignature(secret, ts, payload + " ", sig, 300, now.AddSeconds(60)));
        Assert.False(WebhookService.VerifySignature(secret, ts, payload, sig, 300, now.AddSeconds(301)));
    }

    [Fact]
    public async Task AuthService_FirstLoginMustChangePassword_AndClearsOnUpdate()
    {
        var db = CreateDb();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = "UnitTestJwtSecretKeyMinimum32CharactersLong!",
                ["Jwt:Issuer"] = "YuktiraERP",
                ["Jwt:Audience"] = "YuktiraERPUsers"
            })
            .Build();

        var tenant = new TenantEntity { Code = "1000", Name = "Demo", Status = "ACTIVE" };
        db.Tenants.Add(tenant);

        var hasher = new PasswordHasher<AdminUserEntity>();
        var user = new AdminUserEntity
        {
            UserId = "superadmin",
            UserName = "superadmin",
            Email = "superadmin@yuktira.com",
            Role = "SUPER_USER",
            IsActive = true,
            IsSuperUser = true,
            MustChangePassword = true
        };
        user.PasswordHash = hasher.HashPassword(user, "yuktira123");
        db.AdminUsers.Add(user);
        await db.SaveChangesAsync();

        var auth = new AuthService(db, config);
        var login1 = await auth.LoginAsync(new LoginRequest
        {
            ClientNumber = "1000",
            UserId = "superadmin",
            Password = "yuktira123"
        }, "127.0.0.1", "xunit");

        Assert.True(login1.MustChangePassword);

        await auth.ChangePasswordAsync(user.Id, "yuktira123", "NewStrongPass!99");

        var login2 = await auth.LoginAsync(new LoginRequest
        {
            ClientNumber = "1000",
            UserId = "superadmin",
            Password = "NewStrongPass!99"
        }, "127.0.0.1", "xunit");

        Assert.False(login2.MustChangePassword);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => auth.LoginAsync(new LoginRequest
        {
            ClientNumber = "1000",
            UserId = "superadmin",
            Password = "yuktira123"
        }, "127.0.0.1", "xunit"));
    }
}
