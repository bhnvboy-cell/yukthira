using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Security;

namespace YuktiraERP.Api.Controllers;

[ApiController]
public class SsoScimController : ControllerBase
{
    private readonly YuktiraDbContext _db;
    private readonly IConfiguration _config;
    private readonly IEncryptionService _encryption;
    private readonly IMfaHardeningService _mfaHardening;
    private readonly IScimProvisioner _scimProvisioner;

    public SsoScimController(
        YuktiraDbContext db,
        IConfiguration config,
        IEncryptionService encryption,
        IMfaHardeningService mfaHardening,
        IScimProvisioner scimProvisioner)
    {
        _db = db;
        _config = config;
        _encryption = encryption;
        _mfaHardening = mfaHardening;
        _scimProvisioner = scimProvisioner;
    }

    private Guid GetTenantId()
    {
        var claim = User.FindFirst("tenant_id")?.Value ?? User.FindFirst("TenantId")?.Value;
        return Guid.TryParse(claim, out var g) ? g : Guid.Parse("00000000-0000-0000-0000-000000000001");
    }

    private Guid GetUserId()
    {
        var claim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
        return Guid.TryParse(claim, out var g) ? g : Guid.Empty;
    }

    // =========================================================================
    // 1. Per-Tenant IdP Configuration (OIDC / SAML 2.0 / LDAP)
    // =========================================================================
    [Authorize(Policy = "AdminOrAbove")]
    [HttpGet("api/v1/sso/providers")]
    public async Task<IActionResult> ListProviders([FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var tenantId = GetTenantId();
        var items = await _db.TenantIdentityProviders
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId)
            .OrderBy(x => x.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.ProviderType,
                x.Name,
                x.IssuerOrEntityId,
                x.ClientIdOrSsoUrl,
                x.JitProvisioningEnabled,
                x.EnforceMfa,
                x.EnforcedRolesCsv,
                x.IsEnabled,
                x.RateLimitPerMinute
            })
            .ToListAsync(ct);
        return Ok(new { page, pageSize, data = items });
    }

    public record UpsertIdpRequest(
        string ProviderType,
        string Name,
        string IssuerOrEntityId,
        string ClientIdOrSsoUrl,
        string? ClientSecretOrCert,
        Dictionary<string, string>? GroupRoleMapping,
        bool JitProvisioningEnabled = true,
        bool EnforceMfa = false,
        string EnforcedRolesCsv = "SUPER_ADMIN,ADMIN",
        string AllowedCorsOriginsCsv = "",
        string AllowedIpCidrsCsv = "",
        int RateLimitPerMinute = 300);

    [Authorize(Policy = "AdminOrAbove")]
    [HttpPost("api/v1/sso/providers")]
    public async Task<IActionResult> UpsertProvider([FromBody] UpsertIdpRequest req, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        var existing = await _db.TenantIdentityProviders
            .FirstOrDefaultAsync(x => x.TenantId == tenantId && x.Name == req.Name, ct);

        var encryptedSecret = string.IsNullOrWhiteSpace(req.ClientSecretOrCert)
            ? existing?.EncryptedClientSecretOrCert ?? ""
            : _encryption.Encrypt(req.ClientSecretOrCert);

        var mappingJson = JsonSerializer.Serialize(req.GroupRoleMapping ?? new Dictionary<string, string>());

        if (existing == null)
        {
            existing = new TenantIdentityProviderEntity
            {
                TenantId = tenantId,
                ProviderType = req.ProviderType.ToUpperInvariant(),
                Name = req.Name,
                IssuerOrEntityId = req.IssuerOrEntityId,
                ClientIdOrSsoUrl = req.ClientIdOrSsoUrl,
                EncryptedClientSecretOrCert = encryptedSecret,
                GroupRoleMappingJson = mappingJson,
                JitProvisioningEnabled = req.JitProvisioningEnabled,
                EnforceMfa = req.EnforceMfa,
                EnforcedRolesCsv = req.EnforcedRolesCsv,
                AllowedCorsOriginsCsv = req.AllowedCorsOriginsCsv,
                AllowedIpCidrsCsv = req.AllowedIpCidrsCsv,
                RateLimitPerMinute = req.RateLimitPerMinute,
                IsEnabled = true
            };
            _db.TenantIdentityProviders.Add(existing);
        }
        else
        {
            existing.ProviderType = req.ProviderType.ToUpperInvariant();
            existing.IssuerOrEntityId = req.IssuerOrEntityId;
            existing.ClientIdOrSsoUrl = req.ClientIdOrSsoUrl;
            existing.EncryptedClientSecretOrCert = encryptedSecret;
            existing.GroupRoleMappingJson = mappingJson;
            existing.JitProvisioningEnabled = req.JitProvisioningEnabled;
            existing.EnforceMfa = req.EnforceMfa;
            existing.EnforcedRolesCsv = req.EnforcedRolesCsv;
            existing.AllowedCorsOriginsCsv = req.AllowedCorsOriginsCsv;
            existing.AllowedIpCidrsCsv = req.AllowedIpCidrsCsv;
            existing.RateLimitPerMinute = req.RateLimitPerMinute;
        }

        await _db.SaveChangesAsync(ct);
        return Ok(new { existing.Id, existing.Name, existing.ProviderType, existing.IsEnabled });
    }

    // =========================================================================
    // 2. OIDC / SAML / LDAP Callbacks + JIT Provisioning + Group->Role Mapping
    // =========================================================================
    public record SsoLoginCallbackRequest(
        Guid TenantId,
        string ProviderName,
        string Subject,
        string Email,
        string? DisplayName,
        List<string>? Groups);

    [AllowAnonymous]
    [HttpPost("api/v1/sso/oidc/callback")]
    public Task<IActionResult> OidcCallback([FromBody] SsoLoginCallbackRequest req, CancellationToken ct)
        => ProcessFederatedLoginAsync("OIDC", req, ct);

    [AllowAnonymous]
    [HttpPost("api/v1/sso/saml/acs")]
    public Task<IActionResult> SamlAssertionConsumer([FromBody] SsoLoginCallbackRequest req, CancellationToken ct)
        => ProcessFederatedLoginAsync("SAML", req, ct);

    [AllowAnonymous]
    [HttpPost("api/v1/sso/ldap/bind")]
    public Task<IActionResult> LdapBind([FromBody] SsoLoginCallbackRequest req, CancellationToken ct)
        => ProcessFederatedLoginAsync("LDAP", req, ct);

    private async Task<IActionResult> ProcessFederatedLoginAsync(string expectedType, SsoLoginCallbackRequest req, CancellationToken ct)
    {
        var idp = await _db.TenantIdentityProviders
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TenantId == req.TenantId && x.Name == req.ProviderName && x.IsEnabled, ct);

        if (idp == null || !string.Equals(idp.ProviderType, expectedType, StringComparison.OrdinalIgnoreCase))
            return Unauthorized(new { error = $"Enabled {expectedType} provider '{req.ProviderName}' not found for tenant." });

        var role = ResolveMappedRole(idp.GroupRoleMappingJson, req.Groups);
        var user = await _db.AdminUsers.FirstOrDefaultAsync(u => u.Email == req.Email || u.UserName == req.Subject, ct);

        if (user == null)
        {
            if (!idp.JitProvisioningEnabled)
                return Forbid();

            user = new AdminUserEntity
            {
                UserId = req.Subject,
                UserName = req.DisplayName ?? req.Email,
                Email = req.Email,
                PasswordHash = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                Role = role,
                IsActive = true,
                IsSuperUser = string.Equals(role, "SUPER_ADMIN", StringComparison.OrdinalIgnoreCase),
                MustChangePassword = false
            };
            _db.AdminUsers.Add(user);
            await _db.SaveChangesAsync(ct);
        }
        else if (!user.IsActive)
        {
            return Forbid();
        }
        else if (!string.Equals(user.Role, role, StringComparison.OrdinalIgnoreCase))
        {
            user.Role = role;
            await _db.SaveChangesAsync(ct);
        }

        var jwt = IssueJwtForUser(user, req.TenantId);
        return Ok(new
        {
            accessToken = jwt,
            provider = idp.Name,
            providerType = idp.ProviderType,
            user = new { user.Id, user.UserName, user.Email, user.Role }
        });
    }

    private static string ResolveMappedRole(string mappingJson, List<string>? groups)
    {
        if (groups == null || groups.Count == 0) return "USER";
        try
        {
            var map = JsonSerializer.Deserialize<Dictionary<string, string>>(mappingJson) ?? new();
            foreach (var g in groups)
            {
                if (map.TryGetValue(g, out var mapped) && !string.IsNullOrWhiteSpace(mapped))
                    return mapped;
            }
        }
        catch { /* fallback */ }
        return "USER";
    }

    private string IssueJwtForUser(AdminUserEntity user, Guid tenantId)
    {
        var secret = _config["Jwt:Secret"];
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 32)
            secret = "YuktiraERP-DevFallback-Jwt-Secret-Change-Before-Production-2026!";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.UserName),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role),
            new Claim("tenant_id", tenantId.ToString())
        };

        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"] ?? "YuktiraERP",
            audience: _config["Jwt:Audience"] ?? "YuktiraERP-Users",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(8),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    // =========================================================================
    // 3. SCIM 2.0 Provisioning Endpoints (/scim/v2/Users, /scim/v2/Groups)
    // =========================================================================
    [Authorize(Policy = "AdminOrAbove")]
    [HttpGet("scim/v2/Users")]
    public async Task<IActionResult> ScimListUsers([FromQuery] int startIndex = 1, [FromQuery] int count = 50, CancellationToken ct = default)
    {
        startIndex = Math.Max(1, startIndex);
        count = Math.Clamp(count, 1, 200);
        var total = await _db.AdminUsers.CountAsync(ct);
        var users = await _scimProvisioner.ListUsersAsync(GetTenantId(), startIndex, count, ct);

        return Ok(new
        {
            schemas = new[] { "urn:ietf:params:scim:api:messages:2.0:ListResponse" },
            totalResults = total,
            startIndex,
            itemsPerPage = users.Count,
            Resources = users.Select(ScimUserPayload).ToList()
        });
    }

    public record ScimCreateUserRequest(string UserName, string Email, string? Role, bool Active = true, string? ExternalId = null);

    [Authorize(Policy = "AdminOrAbove")]
    [HttpPost("scim/v2/Users")]
    public async Task<IActionResult> ScimCreateUser([FromBody] ScimCreateUserRequest req, CancellationToken ct)
    {
        var result = await _scimProvisioner.UpsertUserAsync(new ScimUserUpsert(
            GetTenantId(),
            ScimActor(),
            "SCIM",
            req.UserName,
            req.Email,
            req.Role,
            req.Active,
            req.ExternalId), ct);

        var payload = ScimUserPayload(result);
        return result.Created
            ? Created($"/scim/v2/Users/{result.UserId}", payload)
            : Ok(payload);
    }

    [Authorize(Policy = "AdminOrAbove")]
    [HttpDelete("scim/v2/Users/{id:guid}")]
    public async Task<IActionResult> ScimDeprovisionUser(Guid id, CancellationToken ct)
    {
        var ok = await _scimProvisioner.DeactivateUserAsync(
            GetTenantId(), id, ScimActor(), "SCIM", ct);
        return ok ? NoContent() : NotFound();
    }

    [Authorize(Policy = "AdminOrAbove")]
    [HttpGet("scim/v2/Users/{id:guid}")]
    public async Task<IActionResult> ScimGetUser(Guid id, CancellationToken ct)
    {
        var user = await _scimProvisioner.GetUserAsync(GetTenantId(), id, ct);
        if (user == null) return NotFound();
        SetUserETag(user);
        return Ok(ScimUserPayload(user));
    }

    public record ScimReplaceUserRequest(
        string UserName, string Email, string? Role = null, bool Active = true, string? ExternalId = null);

    [Authorize(Policy = "AdminOrAbove")]
    [HttpPut("scim/v2/Users/{id:guid}")]
    public async Task<IActionResult> ScimReplaceUser(
        Guid id, [FromBody] ScimReplaceUserRequest req, CancellationToken ct)
    {
        try
        {
            var result = await _scimProvisioner.ReplaceUserAsync(
                GetTenantId(), id,
                new ScimUserUpsert(
                    GetTenantId(), ScimActor(), "SCIM",
                    req.UserName, req.Email, req.Role, req.Active, req.ExternalId),
                ParseIfMatch(), ct);
            if (result == null) return NotFound();
            SetUserETag(result);
            return Ok(ScimUserPayload(result));
        }
        catch (ScimPreconditionFailedException ex)
        {
            return StatusCode(StatusCodes.Status412PreconditionFailed, new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    [Authorize(Policy = "AdminOrAbove")]
    [HttpPatch("scim/v2/Users/{id:guid}")]
    public async Task<IActionResult> ScimPatchUser(
        Guid id, [FromBody] ScimPatchRequest request, CancellationToken ct)
    {
        ScimUserPatch patch;
        try
        {
            patch = ParseUserPatch(request);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }

        patch = patch with { Actor = ScimActor(), Source = "SCIM" };

        try
        {
            var result = await _scimProvisioner.PatchUserAsync(
                GetTenantId(), id, patch, ParseIfMatch(), ct);
            if (result == null) return NotFound();
            SetUserETag(result);
            return Ok(ScimUserPayload(result));
        }
        catch (ScimPreconditionFailedException ex)
        {
            return StatusCode(StatusCodes.Status412PreconditionFailed, new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    private static ScimUserPatch ParseUserPatch(ScimPatchRequest request)
    {
        string? userName = null, email = null, role = null, externalId = null;
        bool? active = null;
        var clearExternalId = false;

        void Apply(string path, string? verb, JsonElement value)
        {
            var field = path.Contains(':') ? path[(path.LastIndexOf(':') + 1)..] : path;
            field = field.Trim().ToLowerInvariant();

            switch (field)
            {
                case "username":
                case "name":
                    userName = ReadString(value) ?? throw new ArgumentException("userName requires a string value.");
                    break;
                case "emails":
                case "email":
                    email = ReadEmail(value) ?? throw new ArgumentException("emails requires a value.");
                    break;
                case "roles":
                case "role":
                    if (verb == "remove")
                    {
                        role = "USER";
                    }
                    else
                    {
                        role = ReadRole(value) ?? throw new ArgumentException("roles requires a value.");
                    }
                    break;
                case "active":
                    active = ReadBool(value) ?? throw new ArgumentException("active requires a boolean value.");
                    break;
                case "externalid":
                    if (verb == "remove")
                    {
                        clearExternalId = true;
                        externalId = null;
                    }
                    else
                    {
                        externalId = ReadString(value) ?? throw new ArgumentException("externalId requires a string value.");
                    }
                    break;
                default:
                    throw new ArgumentException($"Unsupported SCIM user path '{path}'.");
            }
        }

        foreach (var op in request.Operations ?? Array.Empty<ScimPatchOperation>())
        {
            var verb = op.Op?.Trim().ToLowerInvariant();
            if (verb is not ("add" or "replace" or "remove"))
                throw new ArgumentException($"Unsupported SCIM op '{op.Op}'.");

            if (string.IsNullOrWhiteSpace(op.Path) && op.Value.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in op.Value.EnumerateObject())
                    Apply(prop.Name, verb, prop.Value);
                continue;
            }

            if (string.IsNullOrWhiteSpace(op.Path))
                throw new ArgumentException("SCIM patch operation requires a path.");

            Apply(op.Path.Trim(), verb, op.Value);
        }

        return new ScimUserPatch(userName, email, role, active, externalId, clearExternalId);
    }

    private static string? ReadString(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Array => value.EnumerateArray()
            .Select(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("value", out var v) ? v.GetString() : null)
            .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)),
        JsonValueKind.Object when value.TryGetProperty("value", out var inner) => inner.GetString(),
        _ => null
    };

    private static string? ReadEmail(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Array => value.EnumerateArray()
            .Select(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("value", out var v) ? v.GetString() : null)
            .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)),
        JsonValueKind.Object when value.TryGetProperty("value", out var inner) => inner.GetString(),
        _ => null
    };

    private static string? ReadRole(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Array => value.EnumerateArray()
            .Select(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("value", out var v) ? v.GetString() : null)
            .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)),
        JsonValueKind.Object when value.TryGetProperty("value", out var inner) => inner.GetString(),
        _ => null
    };

    private static bool? ReadBool(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String when bool.TryParse(value.GetString(), out var b) => b,
        _ => null
    };

    private int? ParseIfMatch()
    {
        var raw = Request.Headers.IfMatch.ToString();
        if (string.IsNullOrWhiteSpace(raw) || raw.Trim() == "*") return null;
        raw = raw.Trim();
        if (raw.StartsWith("W/", StringComparison.OrdinalIgnoreCase)) raw = raw[2..];
        raw = raw.Trim('"');
        return int.TryParse(raw, out var v) ? v : null;
    }

    private void SetUserETag(ScimUserResult user)
        => Response.Headers.ETag = $"\"{user.Version}\"";

    private void SetGroupETag(ScimGroupResult group)
        => Response.Headers.ETag = $"\"{group.Version}\"";

    private static object ScimUserPayload(ScimUserResult user) => new
    {
        schemas = new[] { "urn:ietf:params:scim:schemas:core:2.0:User" },
        id = user.UserId.ToString(),
        externalId = user.ExternalId,
        userName = user.UserName,
        emails = new[] { new { value = user.Email, primary = true } },
        active = user.Active,
        roles = new[] { new { value = user.Role } },
        meta = new { version = $"W/\"{user.Version}\"" }
    };

    private static object ScimGroupPayload(ScimGroupResult group) => new
    {
        schemas = new[] { "urn:ietf:params:scim:schemas:core:2.0:Group" },
        id = group.Id,
        displayName = group.DisplayName,
        members = group.Members.Select(m => new { value = m.UserId.ToString(), display = m.UserName }).ToList(),
        meta = new { version = $"W/\"{group.Version}\"" }
    };

    private string ScimActor()
    {
        var userId = GetUserId();
        if (userId != Guid.Empty) return userId.ToString();
        return User.Identity?.Name ?? "scim";
    }

    [Authorize(Policy = "AdminOrAbove")]
    [HttpGet("scim/v2/Groups")]
    public async Task<IActionResult> ScimListGroups(CancellationToken ct)
    {
        var groups = await _scimProvisioner.ListGroupsAsync(GetTenantId(), ct);
        return Ok(new
        {
            schemas = new[] { "urn:ietf:params:scim:api:messages:2.0:ListResponse" },
            totalResults = groups.Count,
            itemsPerPage = groups.Count,
            Resources = groups.Select(ScimGroupPayload).ToList()
        });
    }

    [Authorize(Policy = "AdminOrAbove")]
    [HttpGet("scim/v2/Groups/{id}")]
    public async Task<IActionResult> ScimGetGroup(string id, CancellationToken ct)
    {
        var group = await _scimProvisioner.GetGroupAsync(GetTenantId(), id, ct);
        if (group == null) return NotFound(new { error = $"Unknown SCIM group '{id}'." });
        SetGroupETag(group);
        return Ok(ScimGroupPayload(group));
    }

    public record ScimPatchOperation(string? Op, string? Path, JsonElement Value);

    public record ScimPatchRequest(
        IReadOnlyList<string>? Schemas,
        IReadOnlyList<ScimPatchOperation>? Operations);

    [Authorize(Policy = "AdminOrAbove")]
    [HttpPatch("scim/v2/Groups/{id}")]
    public async Task<IActionResult> ScimPatchGroup(string id, [FromBody] ScimPatchRequest request, CancellationToken ct)
    {
        var add = new List<Guid>();
        var remove = new List<Guid>();

        foreach (var op in request.Operations ?? Array.Empty<ScimPatchOperation>())
        {
            var verb = op.Op?.Trim().ToLowerInvariant();
            var path = op.Path?.Trim();
            if (!string.IsNullOrEmpty(path) && !path.EndsWith("members", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { error = $"Unsupported SCIM group path '{path}'." });
            if (verb is not ("add" or "remove" or "replace"))
                return BadRequest(new { error = $"Unsupported SCIM op '{op.Op}'." });

            if (op.Value.ValueKind != JsonValueKind.Array)
                return BadRequest(new { error = "SCIM group members op requires an array value." });

            foreach (var member in op.Value.EnumerateArray())
            {
                var raw = member.ValueKind switch
                {
                    JsonValueKind.String => member.GetString(),
                    JsonValueKind.Object when member.TryGetProperty("value", out var v) => v.GetString(),
                    _ => null
                };
                if (!Guid.TryParse(raw, out var userId))
                    return BadRequest(new { error = $"Invalid SCIM member value '{raw}'." });

                if (verb == "remove") remove.Add(userId);
                else add.Add(userId);
            }
        }

        try
        {
            var group = await _scimProvisioner.PatchGroupMembersAsync(
                GetTenantId(), id, add, remove, ScimActor(), "SCIM", ParseIfMatch(), ct);
            if (group == null) return NotFound(new { error = $"Unknown SCIM group '{id}'." });
            SetGroupETag(group);
            return Ok(ScimGroupPayload(group));
        }
        catch (ScimPreconditionFailedException ex)
        {
            return StatusCode(StatusCodes.Status412PreconditionFailed, new { error = ex.Message });
        }
    }

    [Authorize(Policy = "AdminOrAbove")]
    [HttpDelete("scim/v2/Groups/{id}")]
    public async Task<IActionResult> ScimDeleteGroup(string id, CancellationToken ct)
    {
        var current = await _scimProvisioner.GetGroupAsync(GetTenantId(), id, ct);
        if (current == null) return NotFound(new { error = $"Unknown SCIM group '{id}'." });

        var memberIds = current.Members.Select(m => m.UserId).ToList();
        try
        {
            await _scimProvisioner.PatchGroupMembersAsync(
                GetTenantId(), id, Array.Empty<Guid>(), memberIds, ScimActor(), "SCIM", ParseIfMatch(), ct);
            return NoContent();
        }
        catch (ScimPreconditionFailedException ex)
        {
            return StatusCode(StatusCodes.Status412PreconditionFailed, new { error = ex.Message });
        }
    }

    // =========================================================================
    // 4. MFA Hardening: Recovery Codes, WebAuthn Passkeys, Step-Up Auth
    // =========================================================================
    [Authorize]
    [HttpPost("api/v1/auth/mfa/recovery-codes")]
    public async Task<IActionResult> GenerateRecoveryCodes(CancellationToken ct)
    {
        var codes = await _mfaHardening.GenerateRecoveryCodesAsync(GetTenantId(), GetUserId(), 8, ct);
        return Ok(new { recoveryCodes = codes, note = "Store these single-use recovery codes securely; they will not be shown again." });
    }

    public record VerifyCodeRequest(string Code, string Action = "sensitive-action");

    [Authorize]
    [HttpPost("api/v1/auth/mfa/recovery-codes/verify")]
    public async Task<IActionResult> VerifyRecoveryCode([FromBody] VerifyCodeRequest req, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        var userId = GetUserId();
        var ok = await _mfaHardening.VerifyAndConsumeRecoveryCodeAsync(tenantId, userId, req.Code, ct);
        if (!ok) return Unauthorized(new { error = "Invalid or already used recovery code." });
        var stepUpToken = _mfaHardening.IssueStepUpToken(tenantId, userId, req.Action);
        return Ok(new { verified = true, stepUpToken });
    }

    [Authorize]
    [HttpPost("api/v1/auth/webauthn/challenge")]
    public IActionResult WebAuthnChallenge()
    {
        var challenge = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        return Ok(new { challenge, rpId = Request.Host.Host, timeoutMs = 60000 });
    }

    public record RegisterPasskeyRequest(string CredentialId, string PublicKeyBase64, string DeviceName);

    [Authorize]
    [HttpPost("api/v1/auth/webauthn/register")]
    public async Task<IActionResult> RegisterPasskey([FromBody] RegisterPasskeyRequest req, CancellationToken ct)
    {
        try
        {
            var cred = await _mfaHardening.RegisterPasskeyAsync(GetTenantId(), GetUserId(), req.CredentialId, req.PublicKeyBase64, req.DeviceName, ct);
            return Ok(new { cred.Id, cred.DeviceName, cred.CredentialId });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { error = ex.Message });
        }
    }

    public record WebAuthnAssertionRequest(string CredentialId, long SignCount);

    [Authorize]
    [HttpPost("api/v1/auth/webauthn/assert")]
    public async Task<IActionResult> VerifyPasskeyAssertion([FromBody] WebAuthnAssertionRequest req, CancellationToken ct)
    {
        var ok = await _mfaHardening.VerifyAssertionAsync(
            GetTenantId(), GetUserId(), req.CredentialId, req.SignCount, ct);
        if (!ok)
            return Unauthorized(new { error = "Passkey assertion rejected (unknown, revoked, or replayed counter)." });
        return Ok(new { verified = true });
    }

    [Authorize]
    [HttpPost("api/v1/auth/webauthn/revoke")]
    public async Task<IActionResult> RevokePasskey([FromBody] WebAuthnAssertionRequest req, CancellationToken ct)
    {
        var ok = await _mfaHardening.RevokePasskeyAsync(
            GetTenantId(), GetUserId(), req.CredentialId, ct);
        return ok ? NoContent() : NotFound(new { error = "Passkey not found." });
    }

    [Authorize]
    [HttpPost("api/v1/auth/step-up")]
    public async Task<IActionResult> StepUp([FromBody] VerifyCodeRequest req, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        var userId = GetUserId();
        var ok = await _mfaHardening.VerifyAndConsumeRecoveryCodeAsync(tenantId, userId, req.Code, ct);
        if (!ok) return Unauthorized(new { error = "Step-up verification failed." });
        var token = _mfaHardening.IssueStepUpToken(tenantId, userId, req.Action);
        return Ok(new { stepUpToken = token, expiresInSeconds = 300, action = req.Action });
    }
}
