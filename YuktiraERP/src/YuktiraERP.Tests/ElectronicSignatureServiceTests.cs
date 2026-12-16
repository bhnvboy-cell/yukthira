using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class ElectronicSignatureServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    [Fact]
    public async Task Sign_WithoutReauthentication_IsRejected()
    {
        using var db = CreateDb();
        var svc = new ElectronicSignatureService(db);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            svc.SignAsync(Guid.NewGuid(), "UsageDecision", "UD-1", "alice", "Approved", "QA01",
                "payload", reauthenticated: false));
        Assert.Empty(await db.ElectronicSignatures.ToListAsync());
    }

    [Fact]
    public async Task Sign_StoresTamperEvidentHash()
    {
        using var db = CreateDb();
        var svc = new ElectronicSignatureService(db);
        var tenantId = Guid.NewGuid();

        var sig = await svc.SignAsync(tenantId, "UsageDecision", "UD-1", "alice",
            "Approved inspection lot usage decision", "QA01", "IL-1|Accepted|10", reauthenticated: true);

        Assert.Equal(64, sig.PayloadHash.Length);
        Assert.All(sig.PayloadHash, c => Assert.True(char.IsAsciiHexDigitLower(c) || char.IsDigit(c)));
        var stored = await db.ElectronicSignatures.SingleAsync();
        Assert.Equal("alice", stored.Signer);
        Assert.Equal("QA01", stored.ReasonCode);
    }

    [Fact]
    public async Task Sign_SamePayloadTwice_ProducesDifferentHashes_DueToTimestamp()
    {
        using var db = CreateDb();
        var svc = new ElectronicSignatureService(db);
        var tenantId = Guid.NewGuid();

        var first = await svc.SignAsync(tenantId, "UsageDecision", "UD-1", "alice", "Approved", "QA01", "p", true);
        await Task.Delay(5);
        var second = await svc.SignAsync(tenantId, "UsageDecision", "UD-1", "alice", "Approved", "QA01", "p", true);

        Assert.NotEqual(first.PayloadHash, second.PayloadHash);
    }

    [Fact]
    public async Task GetSignatures_IsTenantAndDocumentIsolated()
    {
        using var db = CreateDb();
        var svc = new ElectronicSignatureService(db);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        await svc.SignAsync(tenantA, "UsageDecision", "UD-1", "alice", "Approved", "QA01", "p", true);
        await svc.SignAsync(tenantB, "UsageDecision", "UD-1", "bob", "Approved", "QA01", "p", true);
        await svc.SignAsync(tenantA, "UsageDecision", "UD-2", "alice", "Approved", "QA01", "p", true);

        var a = await svc.GetSignaturesAsync(tenantA, "UsageDecision", "UD-1");
        Assert.Single(a);
        Assert.Equal("alice", a[0].Signer);
        Assert.Equal(2, (await svc.GetSignaturesAsync(tenantA, "UsageDecision", "UD-1")).Count + 1);
    }

    [Fact]
    public async Task Sign_MissingSignerOrMeaning_Throws()
    {
        using var db = CreateDb();
        var svc = new ElectronicSignatureService(db);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            svc.SignAsync(Guid.NewGuid(), "UsageDecision", "UD-1", "", "Approved", "QA01", "p", true));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            svc.SignAsync(Guid.NewGuid(), "UsageDecision", "UD-1", "alice", "", "QA01", "p", true));
    }
}
