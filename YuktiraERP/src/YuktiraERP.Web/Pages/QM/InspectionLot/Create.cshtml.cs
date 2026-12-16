using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Web.Pages.QM.InspectionLot;

[Authorize]
public class CreateModel : PageModel
{
    private readonly IRepository<InspectionLotEntity, Guid> _repo;
    private readonly IRepository<MaterialMasterEntity, Guid> _materialRepo;
    private readonly INumberRangeService _numberRange;
    private readonly YuktiraDbContext _db;

    public CreateModel(
        IRepository<InspectionLotEntity, Guid> repo,
        IRepository<MaterialMasterEntity, Guid> materialRepo,
        INumberRangeService numberRange,
        YuktiraDbContext db)
    {
        _repo = repo;
        _materialRepo = materialRepo;
        _numberRange = numberRange;
        _db = db;
    }

    [BindProperty] public InspectionLotEntity Lot { get; set; } = new();
    [BindProperty] public string AutoLotNumber { get; set; } = "";
    public List<MaterialMasterEntity> Materials { get; set; } = new();
    public List<StorageLocationEntity> StorageLocations { get; set; } = new();

    public async Task<IActionResult> OnGetAsync()
    {
        await LoadLookupsAsync();
        var tenantId = _db.TenantId ?? Guid.Empty;
        var current = await _numberRange.GetCurrentNumberAsync(tenantId, "QM", "IL");
        AutoLotNumber = $"IL{DateTime.UtcNow.Year}{(current + 1):D6}";
        if (string.IsNullOrWhiteSpace(Lot.LotNumber))
        {
            Lot.LotNumber = AutoLotNumber;
        }
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var tenantId = _db.TenantId ?? Guid.Empty;

        if (string.IsNullOrWhiteSpace(Lot.LotNumber) || Lot.LotNumber == AutoLotNumber)
        {
            Lot.LotNumber = await _numberRange.GetNextNumberAsync(tenantId, "QM", "IL");
            ModelState.Remove("Lot.LotNumber");
        }

        if (!ModelState.IsValid)
        {
            await LoadLookupsAsync();
            return Page();
        }

        Lot.TenantId = tenantId;

        if (!string.IsNullOrWhiteSpace(Lot.MaterialCode))
        {
            var materials = await _materialRepo.GetAllAsync();
            var matched = materials.FirstOrDefault(m =>
                string.Equals(m.Code, Lot.MaterialCode, StringComparison.OrdinalIgnoreCase));
            if (matched != null)
            {
                Lot.MaterialId = matched.Id;
                if (string.IsNullOrWhiteSpace(Lot.MaterialName))
                    Lot.MaterialName = matched.Name;
                if (string.IsNullOrWhiteSpace(Lot.BaseUOM))
                    Lot.BaseUOM = matched.UOM;
            }
        }

        if (decimal.TryParse(Lot.Quantity, out var parsedQty))
        {
            Lot.LotQty = parsedQty;
        }

        await _repo.AddAsync(Lot);
        return RedirectToPage("/QM/Index");
    }

    private async Task LoadLookupsAsync()
    {
        var all = await _materialRepo.GetAllAsync();
        if (all.Count == 0)
        {
            var defaultTenant = Guid.Parse("00000000-0000-0000-0000-000000000001");
            all = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.IgnoreQueryFilters(_db.MaterialMasters)
                    .Where(m => m.TenantId == Guid.Empty || m.TenantId == defaultTenant));
        }
        Materials = all
            .OrderBy(m => m.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();

        StorageLocations = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
            _db.StorageLocations.OrderBy(s => s.Code));
        if (StorageLocations.Count == 0)
        {
            StorageLocations = new List<StorageLocationEntity>
            {
                new() { Code = "0001", Name = "Main Warehouse", Type = "General" },
                new() { Code = "SL01", Name = "Raw Material Store", Type = "Raw Materials" },
                new() { Code = "SL02", Name = "Quality Inspection Store", Type = "QI Stock" },
                new() { Code = "SL03", Name = "Finished Goods Store", Type = "Finished Goods" },
                new() { Code = "SL04", Name = "Quarantine / Blocked Store", Type = "Quarantine" }
            };
        }
    }
}
