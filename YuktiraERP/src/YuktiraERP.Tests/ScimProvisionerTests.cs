using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;
using Xunit;

namespace YuktiraERP.Tests;

public class ScimProvisionerTests
{
    private static YuktiraDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"scim_{Guid.NewGuid():N}")
            .Options;
        return new YuktiraDbContext(opts);
    }

    private static ScimUserUpsert Req(
        Guid tenantId, string userName, string? externalId,
        bool active = true, string? email = null, string actor = "actor-1")
        => new(tenantId, actor, "SCIM", userName, email ?? $"{userName}@example.com", "USER", active, externalId);

    [Fact]
    public async Task Create_IsIdempotent_ByExternalId()
    {
        using var db = CreateInMemoryDb();
        var svc = new ScimProvisioner(db);
        var tenantId = Guid.NewGuid();

        var first = await svc.UpsertUserAsync(Req(tenantId, "alice", "ext-1"));
        var second = await svc.UpsertUserAsync(Req(tenantId, "alice", "ext-1"));

        Assert.True(first.Created);
        Assert.False(second.Created);
        Assert.Equal(first.UserId, second.UserId);
        Assert.Equal(1, await db.AdminUsers.CountAsync());
        Assert.Equal(1, await db.ScimResources.CountAsync());

        var resource = await db.ScimResources.SingleAsync();
        Assert.Equal("SCIM", resource.LastSource);
        Assert.Equal("actor-1", resource.LastActor);
        Assert.Null(resource.DeletedAtUtc);
    }

    [Fact]
    public async Task Create_ReusesExistingUser_ByUserName_WhenExternalIdAbsent()
    {
        using var db = CreateInMemoryDb();
        var svc = new ScimProvisioner(db);
        var tenantId = Guid.NewGuid();

        var first = await svc.UpsertUserAsync(Req(tenantId, "bob", "ext-1", email: "bob@example.com"));
        var second = await svc.UpsertUserAsync(Req(tenantId, "bob", null, email: "bob@example.com"));

        Assert.Equal(first.UserId, second.UserId);
        Assert.False(second.Created);
        Assert.Equal(1, await db.AdminUsers.CountAsync());
    }

    [Fact]
    public async Task Deactivate_RevokesRefreshTokens_AndMarksResourceDeleted()
    {
        using var db = CreateInMemoryDb();
        var svc = new ScimProvisioner(db);
        var tenantId = Guid.NewGuid();
        var created = await svc.UpsertUserAsync(Req(tenantId, "carol", "ext-2"));

        db.RefreshTokens.AddRange(
            new RefreshTokenEntity { UserId = created.UserId, Token = "h1", ExpiresAt = DateTime.UtcNow.AddDays(1) },
            new RefreshTokenEntity { UserId = created.UserId, Token = "h2", ExpiresAt = DateTime.UtcNow.AddDays(1), IsRevoked = true });
        await db.SaveChangesAsync();

        var ok = await svc.DeactivateUserAsync(tenantId, created.UserId, "admin-9", "SCIM");

        Assert.True(ok);
        Assert.False((await db.AdminUsers.SingleAsync(u => u.Id == created.UserId)).IsActive);
        Assert.True((await db.RefreshTokens.SingleAsync(r => r.Token == "h1")).IsRevoked);
        Assert.True((await db.RefreshTokens.SingleAsync(r => r.Token == "h2")).IsRevoked);

        var resource = await db.ScimResources.SingleAsync(r => r.ExternalId == "ext-2");
        Assert.NotNull(resource.DeletedAtUtc);
        Assert.Equal("admin-9", resource.LastActor);
    }

    [Fact]
    public async Task Deactivate_ReturnsFalse_ForUnknownUser()
    {
        using var db = CreateInMemoryDb();
        var svc = new ScimProvisioner(db);

        Assert.False(await svc.DeactivateUserAsync(Guid.NewGuid(), Guid.NewGuid(), "admin", "SCIM"));
    }

    [Fact]
    public async Task Upsert_AfterDeactivate_Reactivates_AndClearsDeletedMarker()
    {
        using var db = CreateInMemoryDb();
        var svc = new ScimProvisioner(db);
        var tenantId = Guid.NewGuid();

        var created = await svc.UpsertUserAsync(Req(tenantId, "dave", "ext-3"));
        await svc.DeactivateUserAsync(tenantId, created.UserId, "admin", "SCIM");

        var revived = await svc.UpsertUserAsync(Req(tenantId, "dave", "ext-3", active: true));

        Assert.False(revived.Created);
        Assert.True(revived.Active);
        Assert.Equal(created.UserId, revived.UserId);
        var resource = await db.ScimResources.SingleAsync(r => r.ExternalId == "ext-3");
        Assert.Null(resource.DeletedAtUtc);
        Assert.True((await db.AdminUsers.SingleAsync(u => u.Id == created.UserId)).IsActive);
    }

    [Fact]
    public async Task ExternalId_IsTenantScoped()
    {
        using var db = CreateInMemoryDb();
        var svc = new ScimProvisioner(db);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        var a = await svc.UpsertUserAsync(Req(tenantA, "erin", "shared-ext"));
        var b = await svc.UpsertUserAsync(Req(tenantB, "frank", "shared-ext"));

        Assert.NotEqual(a.UserId, b.UserId);
        Assert.Equal(2, await db.AdminUsers.CountAsync());
        Assert.Equal(2, await db.ScimResources.CountAsync());
        Assert.Equal(1, await db.ScimResources.CountAsync(r => r.TenantId == tenantA));
        Assert.Equal(1, await db.ScimResources.CountAsync(r => r.TenantId == tenantB));
    }

    [Fact]
    public async Task ListUsers_ReturnsExternalId_ForTenantOnly()
    {
        using var db = CreateInMemoryDb();
        var svc = new ScimProvisioner(db);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        await svc.UpsertUserAsync(Req(tenantA, "grace", "ext-a"));
        await svc.UpsertUserAsync(Req(tenantB, "heidi", "ext-b"));

        var listed = await svc.ListUsersAsync(tenantA, 1, 50);

        var grace = Assert.Single(listed, u => u.UserName == "grace");
        Assert.Equal("ext-a", grace.ExternalId);
        var heidi = Assert.Single(listed, u => u.UserName == "heidi");
        Assert.Null(heidi.ExternalId);
    }

    [Fact]
    public async Task Replace_AppliesFullReplacement_AndBumpsVersion()
    {
        using var db = CreateInMemoryDb();
        var svc = new ScimProvisioner(db);
        var tenantId = Guid.NewGuid();
        var created = await svc.UpsertUserAsync(Req(tenantId, "ivan", "ext-v"));

        var replaced = await svc.ReplaceUserAsync(
            tenantId, created.UserId,
            new ScimUserUpsert(tenantId, "admin", "SCIM", "ivan2", "ivan2@example.com", "ADMIN", true, "ext-v"),
            created.Version);

        Assert.NotNull(replaced);
        Assert.Equal("ivan2", replaced!.UserName);
        Assert.Equal("ADMIN", replaced.Role);
        Assert.True(replaced.Version > created.Version);

        var user = await db.AdminUsers.SingleAsync(u => u.Id == created.UserId);
        Assert.Equal("ivan2", user.UserName);
        Assert.Equal("ADMIN", user.Role);
    }

    [Fact]
    public async Task Replace_WithStaleIfMatch_ThrowsPreconditionFailed()
    {
        using var db = CreateInMemoryDb();
        var svc = new ScimProvisioner(db);
        var tenantId = Guid.NewGuid();
        var created = await svc.UpsertUserAsync(Req(tenantId, "jane", "ext-v2"));

        await Assert.ThrowsAsync<ScimPreconditionFailedException>(() => svc.ReplaceUserAsync(
            tenantId, created.UserId,
            new ScimUserUpsert(tenantId, "admin", "SCIM", "jane2", "jane2@example.com", "USER", true, "ext-v2"),
            created.Version + 50));
    }

    [Fact]
    public async Task Patch_UpdatesOnlyProvidedFields_AndCanClearExternalId()
    {
        using var db = CreateInMemoryDb();
        var svc = new ScimProvisioner(db);
        var tenantId = Guid.NewGuid();
        var created = await svc.UpsertUserAsync(Req(tenantId, "judy", "ext-p"));

        var patched = await svc.PatchUserAsync(
            tenantId, created.UserId, new ScimUserPatch(Active: false), created.Version);

        Assert.NotNull(patched);
        Assert.False(patched!.Active);
        Assert.Equal("judy", patched.UserName);
        Assert.Equal("USER", patched.Role);
        Assert.Equal("ext-p", patched.ExternalId);
        Assert.True(patched.Version > created.Version);

        var cleared = await svc.PatchUserAsync(
            tenantId, created.UserId, new ScimUserPatch(ClearExternalId: true), patched.Version);

        Assert.NotNull(cleared);
        Assert.Null(cleared!.ExternalId);
        Assert.Equal("judy", cleared.UserName);
    }

    [Fact]
    public async Task GetUser_ReturnsVersionFromLedger()
    {
        using var db = CreateInMemoryDb();
        var svc = new ScimProvisioner(db);
        var tenantId = Guid.NewGuid();
        var created = await svc.UpsertUserAsync(Req(tenantId, "kim", "ext-g"));

        var fetched = await svc.GetUserAsync(tenantId, created.UserId);

        Assert.NotNull(fetched);
        Assert.Equal(created.Version, fetched!.Version);
        Assert.Equal("ext-g", fetched.ExternalId);
    }

    [Fact]
    public async Task GroupMembership_AddAndRemove_MutatesRole_AndEnforcesVersion()
    {
        using var db = CreateInMemoryDb();
        var svc = new ScimProvisioner(db);
        var tenantId = Guid.NewGuid();
        var user = await svc.UpsertUserAsync(Req(tenantId, "leo", "ext-m"));

        var added = await svc.PatchGroupMembersAsync(
            tenantId, "FINANCE_USER", new[] { user.UserId }, Array.Empty<Guid>(), "admin", "SCIM", null);

        Assert.NotNull(added);
        Assert.Contains(added!.Members, m => m.UserId == user.UserId);
        Assert.Equal("FINANCE_USER", (await db.AdminUsers.SingleAsync(u => u.Id == user.UserId)).Role);

        await Assert.ThrowsAsync<ScimPreconditionFailedException>(() => svc.PatchGroupMembersAsync(
            tenantId, "FINANCE_USER", new[] { user.UserId }, Array.Empty<Guid>(),
            "admin", "SCIM", added.Version + 99));

        var removed = await svc.PatchGroupMembersAsync(
            tenantId, "FINANCE_USER", Array.Empty<Guid>(), new[] { user.UserId }, "admin", "SCIM", added.Version);

        Assert.NotNull(removed);
        Assert.DoesNotContain(removed!.Members, m => m.UserId == user.UserId);
        Assert.Equal("USER", (await db.AdminUsers.SingleAsync(u => u.Id == user.UserId)).Role);
    }

    [Fact]
    public async Task Groups_AreTenantScoped()
    {
        using var db = CreateInMemoryDb();
        var svc = new ScimProvisioner(db);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        var a = await svc.UpsertUserAsync(Req(tenantA, "mia", "ext-ta"));
        var b = await svc.UpsertUserAsync(Req(tenantB, "noah", "ext-tb"));
        await svc.PatchGroupMembersAsync(tenantA, "FINANCE_USER", new[] { a.UserId }, Array.Empty<Guid>(), "admin", "SCIM", null);
        await svc.PatchGroupMembersAsync(tenantB, "FINANCE_USER", new[] { b.UserId }, Array.Empty<Guid>(), "admin", "SCIM", null);

        var groupA = await svc.GetGroupAsync(tenantA, "FINANCE_USER");
        var groupB = await svc.GetGroupAsync(tenantB, "FINANCE_USER");

        Assert.Contains(groupA!.Members, m => m.UserId == a.UserId);
        Assert.DoesNotContain(groupA.Members, m => m.UserId == b.UserId);
        Assert.Contains(groupB!.Members, m => m.UserId == b.UserId);
        Assert.DoesNotContain(groupB.Members, m => m.UserId == a.UserId);
    }

    [Fact]
    public async Task UnknownGroup_ReturnsNull()
    {
        using var db = CreateInMemoryDb();
        var svc = new ScimProvisioner(db);

        Assert.Null(await svc.GetGroupAsync(Guid.NewGuid(), "NOT_A_ROLE"));
        Assert.Null(await svc.PatchGroupMembersAsync(
            Guid.NewGuid(), "NOT_A_ROLE", Array.Empty<Guid>(), Array.Empty<Guid>(), "admin", "SCIM", null));
    }
}
