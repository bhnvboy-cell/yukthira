using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Security;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class UserPositionServiceTests
{
    private static YuktiraDbContext Db() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public async Task Assign_ThenHasAuthority_ReflectsMatrix()
    {
        using var db = Db(); var s = new UserPositionService(db); var t = Guid.NewGuid();
        Assert.True((await s.AssignAsync(t, "bob", "BUYER", "admin")).Success);
        Assert.True(await s.HasAuthorityAsync(t, "bob", "MM", Authority.Create));
        Assert.False(await s.HasAuthorityAsync(t, "bob", "MM", Authority.Approve));
        Assert.False(await s.HasAuthorityAsync(t, "bob", "QM", Authority.Change));
    }

    [Fact]
    public async Task ConflictingPosition_IsRejected_UnlessOverridden()
    {
        using var db = Db(); var s = new UserPositionService(db); var t = Guid.NewGuid();
        await s.AssignAsync(t, "bob", "BUYER", "admin");
        var r = await s.AssignAsync(t, "bob", "PURCHASING_MANAGER", "admin");
        Assert.False(r.Success);
        Assert.Contains(r.Conflicts, c => c.RuleId == "SOD-MM-01");
        Assert.Single(await s.GetPositionsAsync(t, "bob"));
        Assert.True((await s.AssignAsync(t, "bob", "PURCHASING_MANAGER", "admin", allowConflicts: true)).Success);
        Assert.Equal(2, (await s.GetPositionsAsync(t, "bob")).Count);
    }

    [Fact]
    public async Task NoPosition_IsLegacyAllowed_ButStrictDenies()
    {
        using var db = Db(); var s = new UserPositionService(db); var t = Guid.NewGuid();
        Assert.True(await s.HasAuthorityAsync(t, "carol", "FI", Authority.Post));
        Assert.False(await s.HasAuthorityAsync(t, "carol", "FI", Authority.Post, strict: true));
    }

    [Fact]
    public async Task Revoke_RemovesAuthority_AndIsTenantScoped()
    {
        using var db = Db(); var s = new UserPositionService(db); var t = Guid.NewGuid();
        await s.AssignAsync(t, "bob", "AUDITOR", "admin");
        Assert.Empty(await s.GetPositionsAsync(Guid.NewGuid(), "bob"));
        Assert.True(await s.RevokeAsync(t, "bob", "AUDITOR"));
        Assert.Empty(await s.GetPositionsAsync(t, "bob"));
    }

    [Fact]
    public async Task UnknownPosition_Fails()
    {
        using var db = Db(); var s = new UserPositionService(db);
        Assert.False((await s.AssignAsync(Guid.NewGuid(), "bob", "NOPE", "admin")).Success);
    }

    [Fact]
    public async Task ValidityDates_EnforceWindow_AndRejectInvalidRange()
    {
        using var db = Db(); var s = new UserPositionService(db); var t = Guid.NewGuid();
        var now = DateTime.UtcNow;

        Assert.False((await s.AssignAsync(t, "temp", "BUYER", "admin", validFromUtc: now.AddDays(5), validToUtc: now.AddDays(1))).Success);
        Assert.True((await s.AssignAsync(t, "temp", "BUYER", "admin", validFromUtc: now.AddDays(2), validToUtc: now.AddDays(10))).Success);

        // Before window -> not active
        Assert.Empty(await s.GetPositionsAsync(t, "temp", now));
        // Inside window -> active
        Assert.Single(await s.GetPositionsAsync(t, "temp", now.AddDays(5)));
        Assert.True(await s.HasAuthorityAsync(t, "temp", "MM", Authority.Create, strict: true, asOfUtc: now.AddDays(5)));
        // After window -> expired
        Assert.Empty(await s.GetPositionsAsync(t, "temp", now.AddDays(12)));
        Assert.False(await s.HasAuthorityAsync(t, "temp", "MM", Authority.Create, strict: true, asOfUtc: now.AddDays(12)));
    }

    [Fact]
    public async Task ReassignAfterRevoke_ReactivatesExistingRow()
    {
        using var db = Db(); var s = new UserPositionService(db); var t = Guid.NewGuid();
        Assert.True((await s.AssignAsync(t, "bob", "BUYER", "admin")).Success);
        Assert.True(await s.RevokeAsync(t, "bob", "BUYER"));
        Assert.True((await s.AssignAsync(t, "bob", "BUYER", "admin")).Success);
        Assert.Single(await s.GetPositionsAsync(t, "bob"));
        Assert.Equal(1, await db.UserRoleAssignments.CountAsync(a => a.TenantId == t && a.UserId == "bob"));
    }

    [Fact]
    public async Task AccessReview_FlagsExpiredAndUnreviewed_AndCertifyClearsFlag()
    {
        using var db = Db(); var s = new UserPositionService(db); var t = Guid.NewGuid();
        var now = DateTime.UtcNow;

        await s.AssignAsync(t, "alice", "BUYER", "admin", validFromUtc: now.AddDays(-20), validToUtc: now.AddDays(-1));
        await s.AssignAsync(t, "bob", "AUDITOR", "admin");

        var review = await s.GetAccessReviewAsync(t, staleAfterDays: 90, asOfUtc: now);
        Assert.Equal(2, review.Count);

        var aliceItem = review.Single(r => r.UserId == "alice");
        Assert.True(aliceItem.IsExpired);
        Assert.True(aliceItem.NeedsReview);

        var bobItem = review.Single(r => r.UserId == "bob");
        Assert.False(bobItem.IsExpired);
        Assert.True(bobItem.NeedsReview);

        Assert.True(await s.CertifyAsync(t, bobItem.AssignmentId, "auditor_admin", now.AddDays(90)));
        var after = await s.GetAccessReviewAsync(t, staleAfterDays: 90, asOfUtc: now);
        var bobAfter = after.Single(r => r.UserId == "bob");
        Assert.False(bobAfter.NeedsReview);
        Assert.Equal("auditor_admin", bobAfter.LastReviewedBy);
        Assert.NotNull(bobAfter.ValidToUtc);
    }
}
