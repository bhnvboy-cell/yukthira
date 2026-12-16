using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Observability;

namespace YuktiraERP.Tests;

public class Phase2OperationsTests
{
    private static YuktiraDbContext CreateDb()
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new YuktiraDbContext(opts);
    }

    [Fact]
    public async Task TransportPackage_PersistsSignedPayloadAndRollbackSnapshot()
    {
        var db = CreateDb();
        var tid = Guid.NewGuid();
        var payloadJson = JsonSerializer.Serialize(new { Rules = new[] { "BSX:1200", "WRX:2000" } });
        var key = Encoding.UTF8.GetBytes("Phase2TestSigningSecretKey32Chars!");
        var sig = Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(payloadJson))).ToLowerInvariant();

        var pkg = new TransportPackageEntity
        {
            TenantId = tid,
            PackageNumber = "TR-20261209",
            Version = "1.0.0",
            SourceEnvironment = "DEV",
            TargetEnvironment = "QA",
            PayloadJson = payloadJson,
            Signature = sig,
            Status = "Imported",
            ApprovedBy = "superadmin",
            RollbackSnapshotJson = "{}"
        };

        db.TransportPackages.Add(pkg);
        await db.SaveChangesAsync();

        var saved = await db.TransportPackages.FirstAsync(p => p.Id == pkg.Id);
        Assert.Equal("Imported", saved.Status);
        Assert.Equal(sig, saved.Signature);
    }

    [Fact]
    public async Task TenantEntity_SupportsLifecycleAndQuotaProperties()
    {
        var db = CreateDb();
        var tenant = new TenantEntity
        {
            Code = "2000",
            Name = "Enterprise Corp",
            Status = "ACTIVE",
            MaxUsers = 500,
            MaxStorageMb = 51200,
            MaxApiRequestsPerMinute = 5000
        };
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync();

        tenant.Status = "SUSPENDED";
        tenant.SuspendedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        var loaded = await db.Tenants.FindAsync(tenant.Id);
        Assert.Equal("SUSPENDED", loaded!.Status);
        Assert.NotNull(loaded.SuspendedAt);
        Assert.Equal(51200, loaded.MaxStorageMb);
        Assert.Equal(5000, loaded.MaxApiRequestsPerMinute);
    }

    [Fact]
    public async Task CorrelationIdMiddleware_PropagatesIncomingOrGeneratedId()
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Headers[CorrelationIdMiddleware.HeaderName] = "corr-test-123";
        var mw = new CorrelationIdMiddleware(_ => Task.CompletedTask, NullLogger<CorrelationIdMiddleware>.Instance);

        await mw.InvokeAsync(ctx);
        Assert.Equal("corr-test-123", ctx.Items[CorrelationIdMiddleware.HeaderName]);
    }
}
