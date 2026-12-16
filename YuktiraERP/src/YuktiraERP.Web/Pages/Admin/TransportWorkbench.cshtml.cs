using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Domain.UI;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Web.Pages.Admin;

/// <summary>Phase 10: Versioned Configuration Transport Workbench (DEV → QA → PROD).</summary>
[Authorize(Policy = "AdminOrAbove")]
public class TransportWorkbenchModel : YuktiraPageModel
{
    private readonly YuktiraDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly IConfiguration _config;

    public TransportWorkbenchModel(YuktiraDbContext db, ITenantContext tenant, IConfiguration config)
    {
        _db = db;
        _tenant = tenant;
        _config = config;
    }

    public TCodePageType PageType => TCodePageType.Configuration;

    [BindProperty] public string Version { get; set; } = "1.0.0";
    [BindProperty] public string SourceEnvironment { get; set; } = "DEV";
    [BindProperty] public string TargetEnvironment { get; set; } = "QA";

    public List<TransportPackageEntity> Packages { get; set; } = new();
    [TempData] public string? Message { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Packages = await _db.TransportPackages.AsNoTracking()
            .Where(p => p.TenantId == _tenant.TenantId)
            .OrderByDescending(p => p.CreatedAt)
            .Take(50)
            .ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostExportAsync(CancellationToken ct)
    {
        var tid = _tenant.TenantId;
        var payload = new
        {
            NumberRanges = await _db.NumberRangeDefinitions.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync(ct),
            AccountRules = await _db.AccountDeterminationRules.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync(ct),
            CustomFields = await _db.CustomizationTCodeFields.AsNoTracking().Where(x => x.TenantId == tid).ToListAsync(ct)
        };
        var json = JsonSerializer.Serialize(payload);
        var secret = _config["Security:TransportSigningKey"] ?? "yuktira-transport-default-key";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var sig = Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(json)));

        var pkg = new TransportPackageEntity
        {
            TenantId = tid,
            PackageNumber = $"TR-{DateTime.UtcNow:yyyyMMddHHmmss}",
            Version = string.IsNullOrWhiteSpace(Version) ? "1.0.0" : Version.Trim(),
            SourceEnvironment = SourceEnvironment,
            TargetEnvironment = TargetEnvironment,
            PayloadJson = json,
            Signature = sig,
            Status = "Exported"
        };
        _db.TransportPackages.Add(pkg);
        await _db.SaveChangesAsync(ct);
        Message = $"Exported signed transport package {pkg.PackageNumber} ({pkg.SourceEnvironment} → {pkg.TargetEnvironment}).";
        return RedirectToPage();
    }
}
