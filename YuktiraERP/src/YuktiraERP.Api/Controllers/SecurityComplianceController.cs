using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Security;

namespace YuktiraERP.Api.Controllers;

[ApiController]
public class SecurityComplianceController : ControllerBase
{
    private readonly YuktiraDbContext _db;
    private readonly IConfiguration _config;
    private readonly IOrgAuthorizationService _orgAuth;

    public SecurityComplianceController(YuktiraDbContext db, IConfiguration config, IOrgAuthorizationService orgAuth)
    {
        _db = db;
        _config = config;
        _orgAuth = orgAuth;
    }

    private Guid GetTenantId()
    {
        var claim = User.FindFirst("tenant_id")?.Value ?? User.FindFirst("TenantId")?.Value;
        return Guid.TryParse(claim, out var g) ? g : Guid.Parse("00000000-0000-0000-0000-000000000001");
    }

    // =========================================================================
    // 1. SAP-Style Org-Level Authorization & Field Masking Rules
    // =========================================================================
    [Authorize(Policy = "AdminOrAbove")]
    [HttpGet("api/v1/security/org-rules")]
    public async Task<IActionResult> ListOrgRules([FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var tenantId = GetTenantId();
        var data = await _db.OrgAuthorizationRules
            .AsNoTracking()
            .Where(r => r.TenantId == tenantId)
            .OrderBy(r => r.RoleName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);
        return Ok(new { page, pageSize, data });
    }

    public record CreateOrgRuleRequest(
        string RoleName,
        string? Username,
        string CompanyCode = "*",
        string Plant = "*",
        string Warehouse = "*",
        string CostCenter = "*",
        string SalesOrg = "*",
        string MaskedFieldsCsv = "");

    [Authorize(Policy = "AdminOrAbove")]
    [HttpPost("api/v1/security/org-rules")]
    public async Task<IActionResult> CreateOrgRule([FromBody] CreateOrgRuleRequest req, CancellationToken ct)
    {
        var entity = new OrgAuthorizationRuleEntity
        {
            TenantId = GetTenantId(),
            RoleName = req.RoleName,
            Username = req.Username,
            CompanyCode = req.CompanyCode,
            Plant = req.Plant,
            Warehouse = req.Warehouse,
            CostCenter = req.CostCenter,
            SalesOrg = req.SalesOrg,
            MaskedFieldsCsv = req.MaskedFieldsCsv,
            IsActive = true
        };
        _db.OrgAuthorizationRules.Add(entity);
        await _db.SaveChangesAsync(ct);
        return Created($"/api/v1/security/org-rules/{entity.Id}", entity);
    }

    [Authorize]
    [HttpGet("api/v1/security/org-check")]
    public async Task<IActionResult> CheckOrgAccess(
        [FromQuery] string? companyCode,
        [FromQuery] string? plant,
        [FromQuery] string? warehouse,
        [FromQuery] string? costCenter,
        [FromQuery] string? salesOrg,
        CancellationToken ct)
    {
        var role = User.FindFirst(ClaimTypes.Role)?.Value ?? "USER";
        var username = User.Identity?.Name;
        var tenantId = GetTenantId();
        var allowed = await _orgAuth.IsAuthorizedAsync(tenantId, role, username, companyCode, plant, warehouse, costCenter, salesOrg, ct);
        var masked = await _orgAuth.GetMaskedFieldsAsync(tenantId, role, username, ct);
        return Ok(new { allowed, maskedFields = masked.OrderBy(x => x).ToArray() });
    }

    // =========================================================================
    // 2. Scoped OAuth2 Client-Credentials Management & Token Endpoint
    // =========================================================================
    public record CreateOAuthClientRequest(string ClientId, string ClientName, string ScopesCsv, string AllowedIpCidrsCsv = "", int RateLimitPerMinute = 120);

    [Authorize(Policy = "AdminOrAbove")]
    [HttpPost("api/v1/security/oauth-clients")]
    public async Task<IActionResult> CreateOAuthClient([FromBody] CreateOAuthClientRequest req, CancellationToken ct)
    {
        var rawSecret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var hash = HashSha256(rawSecret);

        var entity = new OAuthClientScopeEntity
        {
            TenantId = GetTenantId(),
            ClientId = req.ClientId,
            ClientName = req.ClientName,
            SecretHash = hash,
            ScopesCsv = req.ScopesCsv,
            AllowedIpCidrsCsv = req.AllowedIpCidrsCsv,
            RateLimitPerMinute = req.RateLimitPerMinute,
            IsActive = true
        };
        _db.OAuthClientScopes.Add(entity);
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            entity.Id,
            entity.ClientId,
            clientSecret = rawSecret,
            entity.ScopesCsv,
            warning = "Store clientSecret securely; only its SHA-256 hash is persisted."
        });
    }

    public record OAuthTokenRequest(Guid TenantId, string GrantType, string ClientId, string ClientSecret, string? Scope);

    [AllowAnonymous]
    [HttpPost("oauth/token")]
    public async Task<IActionResult> IssueClientCredentialsToken([FromBody] OAuthTokenRequest req, CancellationToken ct)
    {
        if (!string.Equals(req.GrantType, "client_credentials", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "unsupported_grant_type" });

        var client = await _db.OAuthClientScopes
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == req.TenantId && c.ClientId == req.ClientId && c.IsActive, ct);

        if (client == null || !string.Equals(client.SecretHash, HashSha256(req.ClientSecret), StringComparison.Ordinal))
            return Unauthorized(new { error = "invalid_client" });

        var allowedScopes = client.ScopesCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var requestedScopes = string.IsNullOrWhiteSpace(req.Scope)
            ? allowedScopes
            : req.Scope.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (requestedScopes.Any(s => !allowedScopes.Contains(s, StringComparer.OrdinalIgnoreCase)))
            return BadRequest(new { error = "invalid_scope" });

        var secret = _config["Jwt:Secret"];
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 32)
            secret = "YuktiraERP-DevFallback-Jwt-Secret-Change-Before-Production-2026!";

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, client.ClientId),
            new("client_id", client.ClientId),
            new("tenant_id", req.TenantId.ToString()),
            new("scope", string.Join(' ', requestedScopes)),
            new(ClaimTypes.Role, "API_CLIENT")
        };

        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"] ?? "YuktiraERP",
            audience: _config["Jwt:Audience"] ?? "YuktiraERP-Users",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(1),
            signingCredentials: creds);

        return Ok(new
        {
            access_token = new JwtSecurityTokenHandler().WriteToken(token),
            token_type = "Bearer",
            expires_in = 3600,
            scope = string.Join(' ', requestedScopes)
        });
    }

    // =========================================================================
    // 3. GDPR Tooling: Export, Erasure with Legal Hold, Consent & RoPA
    // =========================================================================
    public record GdprRecordRequest(string SubjectId, string PurposeOrReason, bool IsGrantedOrHoldActive = true, DateTime? RetainUntilUtc = null);

    [Authorize(Policy = "AdminOrAbove")]
    [HttpPost("api/v1/gdpr/consents")]
    public async Task<IActionResult> RecordConsent([FromBody] GdprRecordRequest req, CancellationToken ct)
    {
        var rec = new GdprConsentAndRequestEntity
        {
            TenantId = GetTenantId(),
            RecordType = "CONSENT",
            SubjectId = req.SubjectId,
            PurposeOrReason = req.PurposeOrReason,
            IsGrantedOrHoldActive = req.IsGrantedOrHoldActive,
            Status = req.IsGrantedOrHoldActive ? "Granted" : "Withdrawn",
            RetainUntilUtc = req.RetainUntilUtc,
            ProcessedBy = User.Identity?.Name
        };
        _db.GdprConsentAndRequests.Add(rec);
        await _db.SaveChangesAsync(ct);
        return Ok(rec);
    }

    [Authorize(Policy = "AdminOrAbove")]
    [HttpPost("api/v1/gdpr/legal-holds")]
    public async Task<IActionResult> SetLegalHold([FromBody] GdprRecordRequest req, CancellationToken ct)
    {
        var rec = new GdprConsentAndRequestEntity
        {
            TenantId = GetTenantId(),
            RecordType = "LEGAL_HOLD",
            SubjectId = req.SubjectId,
            PurposeOrReason = req.PurposeOrReason,
            IsGrantedOrHoldActive = req.IsGrantedOrHoldActive,
            Status = req.IsGrantedOrHoldActive ? "Active" : "Released",
            RetainUntilUtc = req.RetainUntilUtc,
            ProcessedBy = User.Identity?.Name
        };
        _db.GdprConsentAndRequests.Add(rec);
        await _db.SaveChangesAsync(ct);
        return Ok(rec);
    }

    [Authorize(Policy = "AdminOrAbove")]
    [HttpGet("api/v1/gdpr/export/{subjectId}")]
    public async Task<IActionResult> ExportDataSubject(string subjectId, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        var records = await _db.GdprConsentAndRequests
            .AsNoTracking()
            .Where(x => x.TenantId == tenantId && x.SubjectId == subjectId)
            .ToListAsync(ct);

        var users = await _db.AdminUsers
            .AsNoTracking()
            .Where(u => u.Email == subjectId || u.UserName == subjectId || u.UserId == subjectId)
            .Select(u => new { u.Id, u.UserId, u.UserName, u.Email, u.Role, u.CreatedAt })
            .ToListAsync(ct);

        _db.GdprConsentAndRequests.Add(new GdprConsentAndRequestEntity
        {
            TenantId = tenantId,
            RecordType = "EXPORT_REQUEST",
            SubjectId = subjectId,
            PurposeOrReason = "DSAR Export",
            Status = "Completed",
            ProcessedBy = User.Identity?.Name
        });
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            exportedAtUtc = DateTime.UtcNow,
            tenantId,
            subjectId,
            users,
            gdprHistory = records
        });
    }

    [Authorize(Policy = "AdminOrAbove")]
    [HttpPost("api/v1/gdpr/erase/{subjectId}")]
    public async Task<IActionResult> EraseDataSubject(string subjectId, CancellationToken ct)
    {
        var tenantId = GetTenantId();
        var hasLegalHold = await _db.GdprConsentAndRequests
            .AsNoTracking()
            .AnyAsync(x => x.TenantId == tenantId && x.SubjectId == subjectId && x.RecordType == "LEGAL_HOLD" && x.IsGrantedOrHoldActive, ct);

        if (hasLegalHold)
        {
            _db.GdprConsentAndRequests.Add(new GdprConsentAndRequestEntity
            {
                TenantId = tenantId,
                RecordType = "ERASURE_REQUEST",
                SubjectId = subjectId,
                PurposeOrReason = "Blocked by active Legal Hold",
                Status = "BlockedByLegalHold",
                ProcessedBy = User.Identity?.Name
            });
            await _db.SaveChangesAsync(ct);
            return Conflict(new { error = "Data subject is under an active legal hold and cannot be erased." });
        }

        var users = await _db.AdminUsers
            .Where(u => u.Email == subjectId || u.UserName == subjectId || u.UserId == subjectId)
            .ToListAsync(ct);

        foreach (var u in users)
        {
            var anon = $"anonymized-{u.Id:N}";
            u.UserName = anon;
            u.Email = $"{anon}@redacted.local";
            u.IsActive = false;
        }

        _db.GdprConsentAndRequests.Add(new GdprConsentAndRequestEntity
        {
            TenantId = tenantId,
            RecordType = "ERASURE_REQUEST",
            SubjectId = subjectId,
            PurposeOrReason = "GDPR Right to Erasure",
            Status = "Completed",
            ProcessedBy = User.Identity?.Name
        });
        await _db.SaveChangesAsync(ct);

        return Ok(new { subjectId, anonymizedUsers = users.Count, status = "Completed" });
    }

    [Authorize(Policy = "AdminOrAbove")]
    [HttpGet("api/v1/gdpr/ropa")]
    public IActionResult ExportProcessingActivitiesRegister()
    {
        var activities = new[]
        {
            new { activity = "Employee Payroll & HR", legalBasis = "Contract & Legal Obligation", retentionYears = 7, piiCategories = new[] { "Name", "Email", "BankAccount", "TaxId", "Salary" } },
            new { activity = "Customer Order-to-Cash", legalBasis = "Contract", retentionYears = 7, piiCategories = new[] { "Name", "Address", "Email", "TaxId" } },
            new { activity = "Security & Audit Logging", legalBasis = "Legitimate Interest & Compliance", retentionYears = 3, piiCategories = new[] { "UserId", "IpAddress" } }
        };
        return Ok(new { generatedAtUtc = DateTime.UtcNow, tenantId = GetTenantId(), activities });
    }

    private static string HashSha256(string input)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant();
    }
}
