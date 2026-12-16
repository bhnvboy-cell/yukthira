using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

/// <summary>
/// SCIM 2.0 provisioning with an idempotent externalId ledger.
/// Repeated create/replace calls for the same (tenant, resourceType, externalId) reuse the
/// existing local user; deactivation revokes refresh tokens and durably marks the mapping deleted.
/// Resource versions back SCIM ETag / If-Match concurrency for both User and Group mutations.
/// </summary>
public class ScimProvisioner : IScimProvisioner
{
    private static readonly string[] KnownRoles =
    {
        "SUPER_ADMIN", "ADMIN", "POWER_USER", "FINANCE_USER", "MM_USER", "SD_USER", "HR_USER", "READ_ONLY"
    };

    private readonly YuktiraDbContext _db;

    public ScimProvisioner(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<ScimUserResult> UpsertUserAsync(ScimUserUpsert request, CancellationToken ct = default)
    {
        var externalId = NormalizeExternalId(request.ExternalId);
        var resource = externalId == null ? null : await FindByExternalIdAsync(request.TenantId, externalId, ct);
        AdminUserEntity? user = null;

        if (resource?.UserId is Guid linkedId)
            user = await _db.AdminUsers.FirstOrDefaultAsync(u => u.Id == linkedId, ct);

        user ??= await _db.AdminUsers.FirstOrDefaultAsync(
            u => u.UserName == request.UserName || u.Email == request.Email, ct);

        var created = user == null;
        if (user == null)
        {
            user = new AdminUserEntity
            {
                UserId = request.UserName,
                UserName = request.UserName,
                Email = request.Email,
                Role = string.IsNullOrWhiteSpace(request.Role) ? "USER" : request.Role,
                IsActive = request.Active,
                IsSuperUser = string.Equals(request.Role, "SUPER_ADMIN", StringComparison.OrdinalIgnoreCase),
                PasswordHash = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            };
            _db.AdminUsers.Add(user);
        }
        else
        {
            user.UserName = request.UserName;
            user.Email = request.Email;
            if (!string.IsNullOrWhiteSpace(request.Role))
            {
                user.Role = request.Role;
                user.IsSuperUser = string.Equals(request.Role, "SUPER_ADMIN", StringComparison.OrdinalIgnoreCase);
            }
            user.IsActive = request.Active;
        }

        resource = await EnsureResourceAsync(
            request.TenantId, user, externalId, request.Actor, request.Source, ct, resource);

        await _db.SaveChangesAsync(ct);
        return BuildResult(user, resource, created);
    }

    public async Task<ScimUserResult?> GetUserAsync(
        Guid tenantId, Guid userId, CancellationToken ct = default)
    {
        var user = await _db.AdminUsers.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user == null) return null;

        var resource = await _db.ScimResources.AsNoTracking().FirstOrDefaultAsync(
            r => r.TenantId == tenantId && r.ResourceType == "User"
                 && r.UserId == userId && r.DeletedAtUtc == null, ct);

        return BuildResult(user, resource, false);
    }

    public async Task<ScimUserResult?> ReplaceUserAsync(
        Guid tenantId, Guid userId, ScimUserUpsert request, int? expectedVersion, CancellationToken ct = default)
    {
        var user = await _db.AdminUsers.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user == null) return null;

        var externalId = NormalizeExternalId(request.ExternalId);
        var resource = await FindForWriteAsync(tenantId, userId, externalId, ct);
        EnsureVersion(resource, expectedVersion);

        user.UserName = request.UserName;
        user.Email = request.Email;
        user.Role = string.IsNullOrWhiteSpace(request.Role) ? "USER" : request.Role;
        user.IsSuperUser = string.Equals(user.Role, "SUPER_ADMIN", StringComparison.OrdinalIgnoreCase);
        user.IsActive = request.Active;

        resource = await EnsureResourceAsync(
            tenantId, user, externalId, request.Actor, request.Source, ct, resource);

        await _db.SaveChangesAsync(ct);
        return BuildResult(user, resource, false);
    }

    public async Task<ScimUserResult?> PatchUserAsync(
        Guid tenantId, Guid userId, ScimUserPatch patch, int? expectedVersion, CancellationToken ct = default)
    {
        var user = await _db.AdminUsers.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user == null) return null;

        var externalId = NormalizeExternalId(patch.ExternalId);
        var resource = await FindForWriteAsync(tenantId, userId, externalId, ct);
        EnsureVersion(resource, expectedVersion);

        if (patch.UserName != null) user.UserName = patch.UserName;
        if (patch.Email != null) user.Email = patch.Email;
        if (patch.Role != null)
        {
            user.Role = string.IsNullOrWhiteSpace(patch.Role) ? "USER" : patch.Role;
            user.IsSuperUser = string.Equals(user.Role, "SUPER_ADMIN", StringComparison.OrdinalIgnoreCase);
        }
        if (patch.Active.HasValue) user.IsActive = patch.Active.Value;

        var effectiveExternalId = patch.ClearExternalId ? null : externalId ?? resource?.ExternalId;
        resource = await EnsureResourceAsync(
            tenantId, user, effectiveExternalId, patch.Actor, patch.Source, ct, resource);

        await _db.SaveChangesAsync(ct);
        return BuildResult(user, resource, false);
    }

    public async Task<bool> DeactivateUserAsync(
        Guid tenantId, Guid userId, string actor, string source, CancellationToken ct = default)
    {
        var user = await _db.AdminUsers.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user == null) return false;

        user.IsActive = false;

        var activeTokens = await _db.RefreshTokens
            .Where(t => t.UserId == userId && !t.IsRevoked)
            .ToListAsync(ct);
        foreach (var token in activeTokens)
            token.IsRevoked = true;

        var now = DateTime.UtcNow;
        var resources = await _db.ScimResources
            .Where(r => r.TenantId == tenantId && r.ResourceType == "User"
                        && r.UserId == userId && r.DeletedAtUtc == null)
            .ToListAsync(ct);
        foreach (var resource in resources)
        {
            resource.DeletedAtUtc = now;
            resource.Version += 1;
            resource.LastActor = actor;
            resource.LastSource = source;
        }

        await _db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<ScimUserResult>> ListUsersAsync(
        Guid tenantId, int startIndex, int count, CancellationToken ct = default)
    {
        startIndex = Math.Max(1, startIndex);
        count = Math.Clamp(count, 1, 200);

        var users = await _db.AdminUsers.AsNoTracking()
            .OrderBy(u => u.UserName)
            .Skip(startIndex - 1)
            .Take(count)
            .ToListAsync(ct);

        var userIds = users.Select(u => u.Id).ToList();
        var resources = await _db.ScimResources.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.ResourceType == "User"
                        && r.UserId != null && userIds.Contains(r.UserId.Value)
                        && r.DeletedAtUtc == null)
            .ToListAsync(ct);
        var byUser = resources
            .Where(r => r.UserId != null)
            .GroupBy(r => r.UserId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Version).First());

        return users.Select(u =>
            BuildResult(u, byUser.TryGetValue(u.Id, out var res) ? res : null, false)).ToList();
    }

    public async Task<IReadOnlyList<ScimGroupResult>> ListGroupsAsync(
        Guid tenantId, CancellationToken ct = default)
    {
        var members = await LoadTenantMembersAsync(tenantId, ct);
        var roleIds = KnownRoles
            .Concat(members.Values.Select(m => m.User.Role))
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(r => r, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return roleIds.Select(role => BuildGroup(role, members.Values)).ToList();
    }

    public async Task<ScimGroupResult?> GetGroupAsync(
        Guid tenantId, string groupId, CancellationToken ct = default)
    {
        if (!IsKnownRole(groupId)) return null;
        var members = await LoadTenantMembersAsync(tenantId, ct);
        return BuildGroup(groupId, members.Values);
    }

    public async Task<ScimGroupResult?> PatchGroupMembersAsync(
        Guid tenantId, string groupId,
        IReadOnlyCollection<Guid> addUserIds, IReadOnlyCollection<Guid> removeUserIds,
        string actor, string source, int? expectedVersion, CancellationToken ct = default)
    {
        if (!IsKnownRole(groupId)) return null;

        var current = await GetGroupAsync(tenantId, groupId, ct);
        if (current == null) return null;
        if (expectedVersion.HasValue && expectedVersion.Value != current.Version)
            throw new ScimPreconditionFailedException(
                $"Group '{groupId}' version {current.Version} does not match If-Match {expectedVersion.Value}.");

        var ids = addUserIds.Concat(removeUserIds).Distinct().ToList();
        if (ids.Count > 0)
        {
            var users = await _db.AdminUsers
                .Where(u => ids.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, ct);

            foreach (var addId in addUserIds.Distinct())
            {
                if (!users.TryGetValue(addId, out var user)) continue;
                if (string.Equals(user.Role, groupId, StringComparison.OrdinalIgnoreCase)) continue;
                user.Role = groupId;
                user.IsSuperUser = string.Equals(groupId, "SUPER_ADMIN", StringComparison.OrdinalIgnoreCase);
                var resource = await FindForWriteAsync(tenantId, user.Id, null, ct);
                await EnsureResourceAsync(tenantId, user, resource?.ExternalId, actor, source, ct, resource);
            }

            foreach (var removeId in removeUserIds.Distinct())
            {
                if (!users.TryGetValue(removeId, out var user)) continue;
                if (!string.Equals(user.Role, groupId, StringComparison.OrdinalIgnoreCase)) continue;
                user.Role = "USER";
                user.IsSuperUser = false;
                var resource = await FindForWriteAsync(tenantId, user.Id, null, ct);
                await EnsureResourceAsync(tenantId, user, resource?.ExternalId, actor, source, ct, resource);
            }

            await _db.SaveChangesAsync(ct);
        }

        return await GetGroupAsync(tenantId, groupId, ct);
    }

    private async Task<Dictionary<Guid, (AdminUserEntity User, ScimResourceEntity? Resource)>> LoadTenantMembersAsync(
        Guid tenantId, CancellationToken ct)
    {
        var links = await _db.ScimResources.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.ResourceType == "User"
                        && r.UserId != null && r.DeletedAtUtc == null)
            .ToListAsync(ct);

        var ids = links.Where(r => r.UserId != null).Select(r => r.UserId!.Value).Distinct().ToList();
        var users = await _db.AdminUsers.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, ct);

        var result = new Dictionary<Guid, (AdminUserEntity User, ScimResourceEntity? Resource)>();
        foreach (var link in links.Where(r => r.UserId != null))
        {
            var id = link.UserId!.Value;
            if (!users.TryGetValue(id, out var user)) continue;
            if (result.TryGetValue(id, out var existing) &&
                existing.Resource != null && existing.Resource.Version >= link.Version)
                continue;
            result[id] = (user, link);
        }
        return result;
    }

    private static ScimGroupResult BuildGroup(
        string role, IEnumerable<(AdminUserEntity User, ScimResourceEntity? Resource)> members)
    {
        var list = members
            .Where(m => string.Equals(m.User.Role, role, StringComparison.OrdinalIgnoreCase))
            .OrderBy(m => m.User.UserName)
            .Select(m => new ScimGroupMember(m.User.Id, m.User.UserName))
            .ToList();

        var version = members
            .Where(m => string.Equals(m.User.Role, role, StringComparison.OrdinalIgnoreCase))
            .Sum(m => m.Resource?.Version ?? 0);

        return new ScimGroupResult(role, role, list) { Version = version };
    }

    private static bool IsKnownRole(string groupId)
        => KnownRoles.Any(r => string.Equals(r, groupId, StringComparison.OrdinalIgnoreCase));

    private static string? NormalizeExternalId(string? externalId)
        => string.IsNullOrWhiteSpace(externalId) ? null : externalId.Trim();

    private async Task<ScimResourceEntity?> FindByExternalIdAsync(
        Guid tenantId, string externalId, CancellationToken ct)
        => await _db.ScimResources.FirstOrDefaultAsync(
            r => r.TenantId == tenantId && r.ResourceType == "User" && r.ExternalId == externalId, ct);

    private async Task<ScimResourceEntity?> FindForWriteAsync(
        Guid tenantId, Guid userId, string? externalId, CancellationToken ct)
    {
        ScimResourceEntity? resource = null;

        if (externalId != null)
        {
            resource = await FindByExternalIdAsync(tenantId, externalId, ct);
            if (resource?.UserId is Guid owner && owner != userId)
                throw new InvalidOperationException(
                    $"externalId '{externalId}' is already linked to another user.");
        }

        resource ??= await _db.ScimResources.FirstOrDefaultAsync(
            r => r.TenantId == tenantId && r.ResourceType == "User" && r.UserId == userId, ct);

        return resource;
    }

    private async Task<ScimResourceEntity> EnsureResourceAsync(
        Guid tenantId, AdminUserEntity user, string? externalId,
        string actor, string source, CancellationToken ct, ScimResourceEntity? existing = null)
    {
        var resource = existing ?? await FindForWriteAsync(tenantId, user.Id, externalId, ct);

        if (resource == null)
        {
            resource = new ScimResourceEntity
            {
                TenantId = tenantId,
                ResourceType = "User",
                ScimVersion = "2.0",
                UserId = user.Id,
                Version = 0
            };
            _db.ScimResources.Add(resource);
        }

        resource.ExternalId = externalId;
        resource.UserId = user.Id;
        resource.DeletedAtUtc = null;
        resource.LastActor = actor;
        resource.LastSource = source;
        resource.Version += 1;
        resource.ResourceJson = JsonSerializer.Serialize(new
        {
            user.UserName, user.Email, user.Role, user.IsActive, externalId
        });

        return resource;
    }

    private static void EnsureVersion(ScimResourceEntity? resource, int? expectedVersion)
    {
        if (!expectedVersion.HasValue) return;
        var current = resource?.Version ?? 0;
        if (current != expectedVersion.Value)
            throw new ScimPreconditionFailedException(
                $"Resource version {current} does not match If-Match {expectedVersion.Value}.");
    }

    private static ScimUserResult BuildResult(
        AdminUserEntity user, ScimResourceEntity? resource, bool created)
        => new(user.Id, user.UserName, user.Email, user.Role, user.IsActive, resource?.ExternalId, created)
        {
            Version = resource?.Version ?? 0
        };
}
