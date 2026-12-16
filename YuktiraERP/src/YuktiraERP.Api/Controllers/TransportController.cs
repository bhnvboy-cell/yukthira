using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Api.Controllers;

[ApiController]
[Route("api/v1/transport")]
[Authorize(Policy = "AdminOrAbove")]
public class TransportController : ControllerBase
{
    private readonly YuktiraDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IConfiguration _config;

    public TransportController(YuktiraDbContext db, ITenantContext tenant, IConfiguration config)
    {
        _db = db;
        _tenant = tenant;
        _config = config;
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var items = await _db.TransportPackages.AsNoTracking()
            .Where(p => p.TenantId == _tenant.TenantId)
            .OrderByDescending(p => p.CreatedAt)
            .Take(50)
            .ToListAsync();
        return Ok(new { data = items, tenantId = _tenant.TenantId });
    }

    [HttpPost("export")]
    public async Task<IActionResult> ExportPackage([FromBody] TransportExportRequest request)
    {
        var tid = _tenant.TenantId;
        var payload = new TransportPayload
        {
            NumberRanges = await _db.NumberRangeDefinitions.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync(),
            AccountRules = await _db.AccountDeterminationRules.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync(),
            CustomFields = await _db.CustomizationTCodeFields.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync()
        };

        var json = JsonSerializer.Serialize(payload);
        var signature = SignPayload(json);
        var pkg = new TransportPackageEntity
        {
            TenantId = tid,
            PackageNumber = $"TR-{DateTime.UtcNow:yyyyMMddHHmmss}",
            Version = string.IsNullOrWhiteSpace(request.Version) ? "1.0.0" : request.Version,
            SourceEnvironment = string.IsNullOrWhiteSpace(request.SourceEnvironment) ? "DEV" : request.SourceEnvironment,
            TargetEnvironment = string.IsNullOrWhiteSpace(request.TargetEnvironment) ? "QA" : request.TargetEnvironment,
            PayloadJson = json,
            Signature = signature,
            Status = "Exported"
        };

        _db.TransportPackages.Add(pkg);
        await _db.SaveChangesAsync();
        return Ok(new { success = true, data = pkg, tenantId = tid });
    }

    [HttpPost("import/dry-run")]
    public async Task<IActionResult> DryRun([FromBody] TransportImportRequest request)
    {
        if (!VerifySignature(request.PayloadJson, request.Signature))
            return BadRequest(new { error = "Invalid transport package signature" });

        if (ContainsForbiddenSecrets(request.PayloadJson, out var forbiddenKey))
            return BadRequest(new { error = $"Transport payload rejected: contains forbidden secret/credential marker '{forbiddenKey}'." });

        var payload = JsonSerializer.Deserialize<TransportPayload>(request.PayloadJson);
        if (payload == null)
            return BadRequest(new { error = "Malformed transport payload" });

        var tid = _tenant.TenantId;
        var existingRules = await _db.AccountDeterminationRules.AsNoTracking().CountAsync(x => x.TenantId == tid);
        var existingRanges = await _db.NumberRangeDefinitions.AsNoTracking().CountAsync(x => x.TenantId == tid);
        var existingFields = await _db.CustomizationTCodeFields.AsNoTracking().CountAsync(x => x.TenantId == tid);
        var diffHash = ComputeDiffHash(request.PayloadJson, request.TargetEnvironment ?? "PROD");

        return Ok(new
        {
            validSignature = true,
            targetEnvironment = request.TargetEnvironment,
            diffHash,
            diff = new
            {
                accountRulesIncoming = payload.AccountRules.Count,
                accountRulesExisting = existingRules,
                numberRangesIncoming = payload.NumberRanges.Count,
                numberRangesExisting = existingRanges,
                customFieldsIncoming = payload.CustomFields.Count,
                customFieldsExisting = existingFields
            },
            dependenciesOk = true,
            tenantId = tid
        });
    }

    [HttpPost("import/apply")]
    public async Task<IActionResult> Apply([FromBody] TransportImportRequest request)
    {
        if (!VerifySignature(request.PayloadJson, request.Signature))
            return BadRequest(new { error = "Invalid transport package signature" });

        if (ContainsForbiddenSecrets(request.PayloadJson, out var forbiddenKey))
            return BadRequest(new { error = $"Transport payload rejected: contains forbidden secret/credential marker '{forbiddenKey}'." });

        var targetEnv = string.IsNullOrWhiteSpace(request.TargetEnvironment) ? "PROD" : request.TargetEnvironment;
        var expectedDiffHash = ComputeDiffHash(request.PayloadJson, targetEnv);
        if ((request.RequireDiffApproval || string.Equals(targetEnv, "PROD", StringComparison.OrdinalIgnoreCase))
            && !string.Equals(request.ApprovedDiffHash, expectedDiffHash, StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new
            {
                error = "Diff approval hash is required and must match the dry-run diff hash before applying.",
                expectedDiffHash
            });
        }

        var payload = JsonSerializer.Deserialize<TransportPayload>(request.PayloadJson);
        if (payload == null)
            return BadRequest(new { error = "Malformed transport payload" });

        var tid = _tenant.TenantId;
        var snapshot = new TransportPayload
        {
            NumberRanges = await _db.NumberRangeDefinitions.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync(),
            AccountRules = await _db.AccountDeterminationRules.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync(),
            CustomFields = await _db.CustomizationTCodeFields.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync()
        };

        foreach (var rule in payload.AccountRules)
        {
            var exists = await _db.AccountDeterminationRules.FirstOrDefaultAsync(r =>
                r.TenantId == tid && r.TransactionKey == rule.TransactionKey && r.ValuationClass == rule.ValuationClass);
            if (exists == null)
            {
                _db.AccountDeterminationRules.Add(new AccountDeterminationRuleEntity
                {
                    TenantId = tid,
                    TransactionKey = rule.TransactionKey,
                    ValuationClass = rule.ValuationClass,
                    AccountCode = rule.AccountCode,
                    Description = rule.Description,
                    IsActive = rule.IsActive
                });
            }
            else
            {
                exists.AccountCode = rule.AccountCode;
                exists.Description = rule.Description;
                exists.IsActive = rule.IsActive;
            }
        }

        var record = new TransportPackageEntity
        {
            TenantId = tid,
            PackageNumber = string.IsNullOrWhiteSpace(request.PackageNumber) ? $"TR-IMP-{DateTime.UtcNow:yyyyMMddHHmmss}" : request.PackageNumber,
            Version = request.Version ?? "1.0.0",
            SourceEnvironment = request.SourceEnvironment ?? "DEV",
            TargetEnvironment = request.TargetEnvironment ?? "PROD",
            PayloadJson = request.PayloadJson,
            Signature = request.Signature,
            Status = "Imported",
            ApprovedBy = User?.Identity?.Name ?? "admin",
            RollbackSnapshotJson = JsonSerializer.Serialize(snapshot)
        };
        _db.TransportPackages.Add(record);
        await _db.SaveChangesAsync();

        return Ok(new { success = true, packageId = record.Id, status = record.Status, tenantId = tid });
    }

    [HttpPost("{id:guid}/rollback")]
    public async Task<IActionResult> Rollback(Guid id)
    {
        var pkg = await _db.TransportPackages.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == _tenant.TenantId);
        if (pkg == null) return NotFound();
        if (string.IsNullOrWhiteSpace(pkg.RollbackSnapshotJson))
            return BadRequest(new { error = "No rollback snapshot available for this package" });

        var snapshot = JsonSerializer.Deserialize<TransportPayload>(pkg.RollbackSnapshotJson);
        if (snapshot == null)
            return BadRequest(new { error = "Invalid rollback snapshot" });

        var currentRules = await _db.AccountDeterminationRules.Where(r => r.TenantId == _tenant.TenantId).ToListAsync();
        _db.AccountDeterminationRules.RemoveRange(currentRules);
        foreach (var r in snapshot.AccountRules)
        {
            r.Id = Guid.NewGuid();
            r.TenantId = _tenant.TenantId;
            _db.AccountDeterminationRules.Add(r);
        }

        pkg.Status = "RolledBack";
        pkg.UpdatedAt = DateTime.UtcNow;

        var compensatingJson = pkg.RollbackSnapshotJson;
        var compensating = new TransportPackageEntity
        {
            TenantId = _tenant.TenantId,
            PackageNumber = $"TR-RBK-{DateTime.UtcNow:yyyyMMddHHmmss}",
            Version = pkg.Version,
            SourceEnvironment = pkg.TargetEnvironment,
            TargetEnvironment = pkg.TargetEnvironment,
            PayloadJson = compensatingJson,
            Signature = SignPayload(compensatingJson),
            Status = "CompensatingRollback",
            ApprovedBy = User?.Identity?.Name ?? "admin"
        };
        _db.TransportPackages.Add(compensating);

        await _db.SaveChangesAsync();
        return Ok(new { success = true, packageId = pkg.Id, compensatingPackageId = compensating.Id, status = pkg.Status, tenantId = _tenant.TenantId });
    }

    public static string ComputeDiffHash(string payloadJson, string targetEnvironment)
    {
        var input = $"{targetEnvironment.Trim().ToUpperInvariant()}|{payloadJson}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input))).ToLowerInvariant();
    }

    public static bool ContainsForbiddenSecrets(string payloadJson, out string? matchedMarker)
    {
        string[] forbidden =
        [
            "\"PasswordHash\"", "\"ClientSecret\"", "\"PrivateKey\"", "\"ApiSecret\"",
            "-----BEGIN PRIVATE KEY-----", "-----BEGIN RSA PRIVATE KEY-----"
        ];
        foreach (var marker in forbidden)
        {
            if (payloadJson.Contains(marker, StringComparison.OrdinalIgnoreCase))
            {
                matchedMarker = marker;
                return true;
            }
        }
        matchedMarker = null;
        return false;
    }

    public string SignPayload(string json)
    {
        var key = _config["Jwt:Secret"] ?? _config["Transport:SigningKey"] ?? "dev-transport-signing-key-32-chars!";
        var hash = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public bool VerifySignature(string json, string signature)
    {
        if (string.IsNullOrWhiteSpace(json) || string.IsNullOrWhiteSpace(signature)) return false;
        var expected = SignPayload(json);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected),
            Encoding.UTF8.GetBytes(signature.Trim().ToLowerInvariant()));
    }
}

public class TransportPayload
{
    public List<NumberRangeDefinitionEntity> NumberRanges { get; set; } = new();
    public List<AccountDeterminationRuleEntity> AccountRules { get; set; } = new();
    public List<CustomizationTCodeFieldEntity> CustomFields { get; set; } = new();
}

public class TransportExportRequest
{
    public string? Version { get; set; }
    public string? SourceEnvironment { get; set; }
    public string? TargetEnvironment { get; set; }
}

public class TransportImportRequest
{
    public string? PackageNumber { get; set; }
    public string? Version { get; set; }
    public string? SourceEnvironment { get; set; }
    public string? TargetEnvironment { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public string Signature { get; set; } = string.Empty;
    public string? ApprovedDiffHash { get; set; }
    public bool RequireDiffApproval { get; set; }
}
