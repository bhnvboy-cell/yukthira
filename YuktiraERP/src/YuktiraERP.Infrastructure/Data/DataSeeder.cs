using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Data;
public class DataSeeder
{
    private readonly YuktiraDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly ILogger<DataSeeder>? _logger;
    private readonly ISqlMigrationRunner _migrationRunner;
    private readonly YuktiraERP.Core.Interfaces.ISchemaReconciler? _schemaReconciler;

    public DataSeeder(
        YuktiraDbContext db,
        IConfiguration configuration,
        ISqlMigrationRunner migrationRunner,
        ILogger<DataSeeder>? logger = null,
        YuktiraERP.Core.Interfaces.ISchemaReconciler? schemaReconciler = null)
    {
        _db = db;
        _configuration = configuration;
        _migrationRunner = migrationRunner;
        _logger = logger;
        _schemaReconciler = schemaReconciler;
    }

    public async Task SeedAsync()
    {
        var connStr = _configuration.GetConnectionString("YuktiraDb");
        var isPgSql = !string.IsNullOrEmpty(connStr);

        if (isPgSql)
        {
            // Fresh installs have no EF schema yet. Ensure it exists first so legacy
            // scripts that target EF-created tables (e.g. 022_movement_types) can run.
            await _db.Database.EnsureCreatedAsync();
            await _migrationRunner.ApplyPendingMigrationsAsync();

            // Opt-in: align an existing database with the current EF model by adding
            // missing columns (never drops/alters). For DB copies and go-live.
            if (_schemaReconciler != null && _configuration.GetValue<bool>("Database:ReconcileSchema"))
            {
                var reconciled = await _schemaReconciler.ReconcileAsync();
                _logger?.LogInformation(
                    "Schema reconciliation: {Tables} table(s) checked, {Created} table(s) created, {Columns} column(s) added, {Loosened} constraint(s) loosened, {Defaults} default(s) applied, {Missing} table(s) still missing.",
                    reconciled.TablesChecked, reconciled.CreatedTables?.Count ?? 0, reconciled.ColumnsAdded,
                    reconciled.ConstraintsLoosened, reconciled.DefaultsApplied, reconciled.MissingTables.Count);
                if (reconciled.FailedStatements is { Count: > 0 } failed)
                {
                    _logger?.LogWarning("Schema reconciliation had {Count} failed statement(s): {First}",
                        failed.Count, string.Join(" | ", failed.Take(5)));
                }
            }
        }
        else
        {
            await _db.Database.EnsureCreatedAsync();
        }

        await SeedCoreUsersAsync();
        await SeedBetaTestersAsync();
        await SeedChartOfAccountsAsync();
        await SeedMasterDataAsync();
        await SeedSalesDataAsync();
        await SeedTaxCodesAsync();
        await SeedCurrenciesAsync();
        await SeedSystemConfigsAsync();
    }

    private async Task SeedSystemConfigsAsync()
    {
        if (await _db.Set<SystemConfigEntity>().AnyAsync()) return;

        var configs = new List<SystemConfigEntity>
        {
            new() { Key = "app.name", Value = "Yuktira ERP Suite", Description = "Application Name", Module = "Global" },
            new() { Key = "app.version", Value = "1.0.0", Description = "Application Version", Module = "Global" },
            new() { Key = "auth.max_login_attempts", Value = "5", Description = "Max login attempts before lockout", Module = "Auth" },
            new() { Key = "auth.password_min_length", Value = "8", Description = "Minimum password length", Module = "Auth" },
            new() { Key = "email.smtp_host", Value = "smtp.yuktira.com", Description = "SMTP Server Host", Module = "Email" },
            new() { Key = "email.smtp_port", Value = "587", Description = "SMTP Server Port", Module = "Email" },
            new() { Key = "features.enable_mfa", Value = "true", Description = "Enable Multi-Factor Authentication", Module = "Features" },
            new() { Key = "features.enable_audit", Value = "true", Description = "Enable Audit Logging", Module = "Features" },
        };
        await _db.Set<SystemConfigEntity>().AddRangeAsync(configs);
        await _db.SaveChangesAsync();
    }

    private async Task SeedCoreUsersAsync()
    {
        if (await _db.Set<AdminUserEntity>().AnyAsync()) return;

        var tenant = new TenantEntity { Id = Guid.Parse("00000000-0000-0000-0000-000000000001"), Code = "1000", Name = "Demo Company", Status = "ACTIVE", MaxUsers = 100 };
        await _db.Set<TenantEntity>().AddAsync(tenant);

        var hasher = new PasswordHasher<AdminUserEntity>();

        var envName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
            ?? "Production";
        var isDev = envName.Equals("Development", StringComparison.OrdinalIgnoreCase);
        var demoMode = string.Equals(Environment.GetEnvironmentVariable("YUKTIRA_DEMO_MODE"), "true", StringComparison.OrdinalIgnoreCase);
        var forceChangeOnFirstLogin = !demoMode;
        var initialPassword = isDev || demoMode
            ? "yuktira123"
            : Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(15))
                .Replace("+", "A").Replace("/", "B").TrimEnd('=');

        var users = new List<AdminUserEntity>
        {
            new() { UserId = "superadmin", UserName = "superadmin", Email = "superadmin@yuktira.com", Role = "SUPER_USER", IsActive = true, IsSuperUser = true, MustChangePassword = forceChangeOnFirstLogin, PasswordHash = "" },
            new() { UserId = "admin", UserName = "admin", Email = "admin@yuktira.com", Role = "ADMIN", IsActive = true, IsSuperUser = false, MustChangePassword = forceChangeOnFirstLogin, PasswordHash = "" },
            new() { UserId = "manager", UserName = "manager", Email = "manager@yuktira.com", Role = "POWER_USER", IsActive = true, IsSuperUser = false, MustChangePassword = forceChangeOnFirstLogin, PasswordHash = "" },
            new() { UserId = "user", UserName = "user", Email = "user@yuktira.com", Role = "NORMAL_USER", IsActive = true, IsSuperUser = false, MustChangePassword = forceChangeOnFirstLogin, PasswordHash = "" },
            new() { UserId = "readonly", UserName = "readonly", Email = "readonly@yuktira.com", Role = "READ_ONLY", IsActive = true, IsSuperUser = false, MustChangePassword = forceChangeOnFirstLogin, PasswordHash = "" },
        };

        foreach (var user in users)
            user.PasswordHash = hasher.HashPassword(user, initialPassword);

        if (!isDev && !demoMode)
        {
            Console.WriteLine($"[YuktiraERP Seed] Generated one-time initial password for seeded accounts (superadmin/admin/manager/user/readonly): {initialPassword}");
            Console.WriteLine("[YuktiraERP Seed] You will be required to change this password on first login.");
        }

        await _db.Set<AdminUserEntity>().AddRangeAsync(users);
        await _db.SaveChangesAsync();
    }

    private async Task SeedMasterDataAsync()
    {
        var tenant = await _db.Set<TenantEntity>().FirstOrDefaultAsync();
        var seedTenantId = tenant?.Id ?? Guid.NewGuid();

        if (!await _db.Set<MaterialMasterEntity>().AnyAsync())
        {
            var materials = new List<MaterialMasterEntity>
            {
                new() { TenantId = seedTenantId, Code = "FG-001", Name = "Finished Product A", Type = "FINISHED", UOM = "EA", Stock = 500, Price = 25.00m, Status = "Active" },
                new() { TenantId = seedTenantId, Code = "RM-001", Name = "Raw Material X", Type = "RAW", UOM = "KG", Stock = 1200, Price = 5.50m, Status = "Active" },
                new() { TenantId = seedTenantId, Code = "RM-002", Name = "Raw Material Y", Type = "RAW", UOM = "KG", Stock = 300, Price = 8.20m, Status = "Low Stock" },
                new() { TenantId = seedTenantId, Code = "PK-001", Name = "Packaging Box", Type = "PACKAGING", UOM = "EA", Stock = 5000, Price = 0.50m, Status = "Active" },
            };
            await _db.Set<MaterialMasterEntity>().AddRangeAsync(materials);
            await _db.SaveChangesAsync();
        }

        if (!await _db.Set<VendorEntity>().AnyAsync())
        {
            var vendors = new List<VendorEntity>
            {
                new() { TenantId = seedTenantId, Code = "VEN-001", Name = "ABC Supplies Ltd.", TaxId = "TX-12345", PaymentTerms = "Net 30", Phone = "+1-555-0201", Status = "Active" },
                new() { TenantId = seedTenantId, Code = "VEN-002", Name = "GlobalChem Industries", TaxId = "TX-12346", PaymentTerms = "Net 45", Phone = "+1-555-0202", Status = "Active" },
                new() { TenantId = seedTenantId, Code = "VEN-003", Name = "PackRight Corp.", TaxId = "TX-12347", PaymentTerms = "Net 30", Phone = "+1-555-0203", Status = "On Hold" },
            };
            await _db.Set<VendorEntity>().AddRangeAsync(vendors);
            await _db.SaveChangesAsync();
        }

        if (!await _db.Set<CustomerEntity>().AnyAsync())
        {
            var customers = new List<CustomerEntity>
            {
                new() { TenantId = seedTenantId, Code = "CUST-001", Name = "Acme Corporation", CreditLimit = 100000, PaymentTerms = "Net 30", Phone = "+1-555-0301", Status = "Active" },
                new() { TenantId = seedTenantId, Code = "CUST-002", Name = "Globex Industries", CreditLimit = 250000, PaymentTerms = "Net 45", Phone = "+1-555-0302", Status = "Active" },
                new() { TenantId = seedTenantId, Code = "CUST-003", Name = "Innotech Solutions", CreditLimit = 50000, PaymentTerms = "Net 30", Phone = "+1-555-0303", Status = "Credit Hold" },
            };
            await _db.Set<CustomerEntity>().AddRangeAsync(customers);
            await _db.SaveChangesAsync();
        }

        if (!await _db.Set<EmployeeEntity>().AnyAsync())
        {
            var employees = new List<EmployeeEntity>
            {
                new() { TenantId = seedTenantId, Code = "EMP-001", Name = "John Doe", Department = "Production", Designation = "Plant Manager", Mobile = "+1-555-0101", Status = "Active" },
                new() { TenantId = seedTenantId, Code = "EMP-002", Name = "Jane Smith", Department = "Quality", Designation = "QC Supervisor", Mobile = "+1-555-0102", Status = "Active" },
            };
            await _db.Set<EmployeeEntity>().AddRangeAsync(employees);
            await _db.SaveChangesAsync();
        }

        if (!await _db.Set<BillOfMaterialEntity>().AnyAsync())
        {
            var boms = new List<BillOfMaterialEntity>
            {
                new() { TenantId = seedTenantId, BomId = "BOM-001", ProductName = "Finished Product A", ComponentName = "Raw Material X", Quantity = 2, UOM = "KG", Status = "Active" },
                new() { TenantId = seedTenantId, BomId = "BOM-002", ProductName = "Finished Product A", ComponentName = "Raw Material Y", Quantity = 0.5m, UOM = "KG", Status = "Active" },
                new() { TenantId = seedTenantId, BomId = "BOM-003", ProductName = "Finished Product A", ComponentName = "Packaging Box", Quantity = 1, UOM = "EA", Status = "Active" },
            };
            await _db.Set<BillOfMaterialEntity>().AddRangeAsync(boms);
            await _db.SaveChangesAsync();
        }

        if (!await _db.Set<StorageLocationEntity>().AnyAsync())
        {
            await _db.Set<StorageLocationEntity>().AddRangeAsync(new List<StorageLocationEntity>
            {
                new() { Code = "0001", Name = "Main Warehouse", Type = "General", Capacity = 10000, Status = "Active" },
                new() { Code = "SL01", Name = "Raw Material Store", Type = "Raw Materials", Capacity = 5000, Status = "Active" },
                new() { Code = "SL02", Name = "Quality Inspection Store", Type = "QI Stock", Capacity = 2000, Status = "Active" },
                new() { Code = "SL03", Name = "Finished Goods Store", Type = "Finished Goods", Capacity = 8000, Status = "Active" },
                new() { Code = "SL04", Name = "Quarantine / Blocked Store", Type = "Quarantine", Capacity = 1000, Status = "Active" },
            });
            await _db.SaveChangesAsync();
        }

        if (!await _db.Set<StockItemEntity>().AnyAsync())
        {
            var stock = new List<StockItemEntity>
            {
                new() { TenantId = seedTenantId, Bin = "A-01", MaterialName = "Raw Material X", Lot = "LOT-001", Quantity = 1200, UOM = "KG", Value = 6600, MinStock = 500, MaxStock = 2000 },
                new() { TenantId = seedTenantId, Bin = "A-02", MaterialName = "Raw Material Y", Lot = "LOT-002", Quantity = 300, UOM = "KG", Value = 2460, MinStock = 200, MaxStock = 800 },
                new() { TenantId = seedTenantId, Bin = "B-01", MaterialName = "Packaging Box", Lot = "LOT-003", Quantity = 5000, UOM = "EA", Value = 2500, MinStock = 1000, MaxStock = 10000 },
                new() { TenantId = seedTenantId, Bin = "C-01", MaterialName = "Finished Product A", Lot = "LOT-004", Quantity = 500, UOM = "EA", Value = 12500, MinStock = 100, MaxStock = 1000 },
            };
            await _db.Set<StockItemEntity>().AddRangeAsync(stock);
            await _db.SaveChangesAsync();
        }
        if (!await _db.Set<JournalEntryEntity>().AnyAsync())
        {
            await _db.Set<JournalEntryEntity>().AddRangeAsync(new List<JournalEntryEntity>
            {
                new() { DocumentNumber = "JE-2026-001", EntryDate = DateTime.UtcNow.AddDays(-15), Account = "1010 - Bank Account", Debit = 250000m, Credit = null, Reference = "OPENING-CAP" },
                new() { DocumentNumber = "JE-2026-001", EntryDate = DateTime.UtcNow.AddDays(-15), Account = "3000 - Owner's Equity", Debit = null, Credit = 250000m, Reference = "OPENING-CAP" },
                new() { DocumentNumber = "JE-2026-002", EntryDate = DateTime.UtcNow.AddDays(-7), Account = "1200 - Inventory", Debit = 24060m, Credit = null, Reference = "GRN-INIT" },
                new() { DocumentNumber = "JE-2026-002", EntryDate = DateTime.UtcNow.AddDays(-7), Account = "2000 - Accounts Payable", Debit = null, Credit = 24060m, Reference = "GRN-INIT" },
            });
            await _db.SaveChangesAsync();
        }

        if (!await _db.Set<FixedAssetEntity>().AnyAsync())
        {
            await _db.Set<FixedAssetEntity>().AddRangeAsync(new List<FixedAssetEntity>
            {
                new() { AssetCode = "FA-1001", AssetName = "CNC Milling Center", Category = "Machinery", PurchaseDate = DateTime.UtcNow.AddMonths(-6), Cost = 120000m, SalvageValue = 12000m, UsefulLifeYears = 10, Status = "Active" },
                new() { AssetCode = "FA-1002", AssetName = "Automated Packaging Line", Category = "Equipment", PurchaseDate = DateTime.UtcNow.AddMonths(-3), Cost = 65000m, SalvageValue = 5000m, UsefulLifeYears = 8, Status = "Active" },
            });
            await _db.SaveChangesAsync();
        }

        if (!await _db.Set<AccountDeterminationRuleEntity>().AnyAsync())
        {
            await _db.Set<AccountDeterminationRuleEntity>().AddRangeAsync(new List<AccountDeterminationRuleEntity>
            {
                new() { TenantId = seedTenantId, TransactionKey = "BSX", ValuationClass = "*", AccountCode = "1200", Description = "Inventory Posting (Default)" },
                new() { TenantId = seedTenantId, TransactionKey = "WRX", ValuationClass = "*", AccountCode = "2000", Description = "GR/IR & Accounts Payable Clearing" },
                new() { TenantId = seedTenantId, TransactionKey = "BANK", ValuationClass = "*", AccountCode = "1010", Description = "Main Bank Clearing Account" },
                new() { TenantId = seedTenantId, TransactionKey = "AR", ValuationClass = "*", AccountCode = "1100", Description = "Accounts Receivable Reconciliation" },
                new() { TenantId = seedTenantId, TransactionKey = "IC", ValuationClass = "*", AccountCode = "2000", Description = "Intercompany Clearing (OBYA)" }
            });
            await _db.SaveChangesAsync();
        }

        if (!await _db.Set<OrgStructureEntity>().AnyAsync())
        {
            await _db.Set<OrgStructureEntity>().AddRangeAsync(new List<OrgStructureEntity>
            {
                new() { TenantId = seedTenantId, CompanyCode = "1000", CompanyName = "Yuktira Manufacturing HQ", PlantCode = "PL01", StorageLocation = "0001", SalesOrg = "SO01", PurchasingOrg = "PO01", Currency = "USD" },
                new() { TenantId = seedTenantId, CompanyCode = "2000", CompanyName = "Yuktira Distribution Corp", PlantCode = "PL02", StorageLocation = "0001", SalesOrg = "SO02", PurchasingOrg = "PO02", Currency = "USD" }
            });
            await _db.SaveChangesAsync();
        }
    }

    private async Task SeedSalesDataAsync()
    {
        if (await _db.Set<SalesOrderEntity>().AnyAsync()) return;

        var tenant = await _db.Set<TenantEntity>().FirstOrDefaultAsync();
        var seedTenantId = tenant?.Id ?? Guid.NewGuid();

        var so1 = new SalesOrderEntity { TenantId = seedTenantId, OrderNumber = "SO-001", CustomerName = "Acme Corporation", OrderDate = DateTime.UtcNow.AddDays(-30), ItemCount = 2, Amount = 15000, Status = "Confirmed" };
        var so2 = new SalesOrderEntity { TenantId = seedTenantId, OrderNumber = "SO-002", CustomerName = "Globex Industries", OrderDate = DateTime.UtcNow.AddDays(-20), ItemCount = 1, Amount = 8500, Status = "Confirmed" };
        var so3 = new SalesOrderEntity { TenantId = seedTenantId, OrderNumber = "SO-003", CustomerName = "Acme Corporation", OrderDate = DateTime.UtcNow.AddDays(-10), ItemCount = 3, Amount = 22000, Status = "Confirmed" };
        var so4 = new SalesOrderEntity { TenantId = seedTenantId, OrderNumber = "SO-004", CustomerName = "Innotech Solutions", OrderDate = DateTime.UtcNow.AddDays(-5), ItemCount = 1, Amount = 5000, Status = "Pending" };
        await _db.Set<SalesOrderEntity>().AddRangeAsync(so1, so2, so3, so4);

        var solines = new List<SalesOrderLineEntity>
        {
            new() { SalesOrderId = so1.Id, MaterialName = "Finished Product A", Quantity = 200, UOM = "EA", UnitPrice = 25.00m, TotalPrice = 5000 },
            new() { SalesOrderId = so1.Id, MaterialName = "Raw Material X", Quantity = 500, UOM = "KG", UnitPrice = 5.50m, TotalPrice = 2750 },
            new() { SalesOrderId = so2.Id, MaterialName = "Finished Product A", Quantity = 150, UOM = "EA", UnitPrice = 25.00m, TotalPrice = 3750 },
            new() { SalesOrderId = so3.Id, MaterialName = "Finished Product A", Quantity = 300, UOM = "EA", UnitPrice = 25.00m, TotalPrice = 7500 },
            new() { SalesOrderId = so3.Id, MaterialName = "Raw Material X", Quantity = 400, UOM = "KG", UnitPrice = 5.50m, TotalPrice = 2200 },
            new() { SalesOrderId = so3.Id, MaterialName = "Packaging Box", Quantity = 1000, UOM = "EA", UnitPrice = 0.50m, TotalPrice = 500 },
            new() { SalesOrderId = so4.Id, MaterialName = "Finished Product A", Quantity = 100, UOM = "EA", UnitPrice = 25.00m, TotalPrice = 2500 },
        };
        await _db.Set<SalesOrderLineEntity>().AddRangeAsync(solines);
        await _db.SaveChangesAsync();
    }

    private async Task SeedChartOfAccountsAsync()
    {
        if (await _db.Set<AccountEntity>().AnyAsync()) return;

        var accounts = new List<AccountEntity>
        {
            new() { AccountCode = "1000", AccountName = "Cash", Type = "Asset", Category = "Current" },
            new() { AccountCode = "1010", AccountName = "Bank Account", Type = "Asset", Category = "Current" },
            new() { AccountCode = "1100", AccountName = "Accounts Receivable", Type = "Asset", Category = "Current" },
            new() { AccountCode = "1200", AccountName = "Inventory", Type = "Asset", Category = "Current" },
            new() { AccountCode = "1300", AccountName = "Fixed Assets", Type = "Asset", Category = "Non-Current" },
            new() { AccountCode = "1400", AccountName = "Accumulated Depreciation", Type = "Asset", Category = "Non-Current" },
            new() { AccountCode = "2000", AccountName = "Accounts Payable", Type = "Liability", Category = "Current" },
            new() { AccountCode = "2100", AccountName = "PF Payable", Type = "Liability", Category = "Current" },
            new() { AccountCode = "2200", AccountName = "ESI Payable", Type = "Liability", Category = "Current" },
            new() { AccountCode = "2300", AccountName = "Tax Payable", Type = "Liability", Category = "Current" },
            new() { AccountCode = "3000", AccountName = "Owner's Equity", Type = "Equity", Category = "Capital" },
            new() { AccountCode = "4000", AccountName = "Sales Revenue", Type = "Income", Category = "Revenue" },
            new() { AccountCode = "4100", AccountName = "Other Income", Type = "Income", Category = "Revenue" },
            new() { AccountCode = "5000", AccountName = "Cost of Goods Sold", Type = "Expense", Category = "Operating" },
            new() { AccountCode = "5100", AccountName = "Salaries & Wages", Type = "Expense", Category = "Operating" },
            new() { AccountCode = "5200", AccountName = "Rent & Utilities", Type = "Expense", Category = "Operating" },
            new() { AccountCode = "5300", AccountName = "Depreciation", Type = "Expense", Category = "Operating" },
            new() { AccountCode = "5400", AccountName = "Miscellaneous Expenses", Type = "Expense", Category = "Operating" },
        };
        await _db.Set<AccountEntity>().AddRangeAsync(accounts);
        await _db.SaveChangesAsync();
    }

    private async Task SeedTaxCodesAsync()
    {
        var tenant = await _db.Set<TenantEntity>().FirstOrDefaultAsync();
        if (tenant == null) return;

        if (!await _db.Set<TaxCodeEntity>().AnyAsync(t => t.TenantId == tenant.Id))
        {
            var taxCodes = new List<TaxCodeEntity>
            {
                new() { TenantId = tenant.Id, Code = "GST0", Name = "GST Exempt", Rate = 0, TaxType = "GST", TaxAccountCode = "2300", IsCompound = false, IsActive = true },
                new() { TenantId = tenant.Id, Code = "GST5", Name = "GST 5%", Rate = 5, TaxType = "GST", TaxAccountCode = "2300", IsCompound = false, IsActive = true },
                new() { TenantId = tenant.Id, Code = "GST12", Name = "GST 12%", Rate = 12, TaxType = "GST", TaxAccountCode = "2300", IsCompound = false, IsActive = true },
                new() { TenantId = tenant.Id, Code = "GST18", Name = "GST 18%", Rate = 18, TaxType = "GST", TaxAccountCode = "2300", IsCompound = false, IsActive = true },
                new() { TenantId = tenant.Id, Code = "GST28", Name = "GST 28%", Rate = 28, TaxType = "GST", TaxAccountCode = "2300", IsCompound = false, IsActive = true },
                new() { TenantId = tenant.Id, Code = "VAT10", Name = "VAT 10%", Rate = 10, TaxType = "VAT", TaxAccountCode = "2300", IsCompound = false, IsActive = true },
                new() { TenantId = tenant.Id, Code = "TDS2", Name = "TDS 2%", Rate = 2, TaxType = "TDS", TaxAccountCode = "2300", IsCompound = false, IsActive = true },
            };
            await _db.Set<TaxCodeEntity>().AddRangeAsync(taxCodes);
            await _db.SaveChangesAsync();
        }
    }

    private async Task SeedCurrenciesAsync()
    {
        var tenant = await _db.Set<TenantEntity>().FirstOrDefaultAsync();
        if (tenant == null) return;

        var existing = await _db.Set<CurrencyEntity>()
            .Where(c => c.TenantId == tenant.Id)
            .Select(c => c.Code)
            .ToListAsync();
        var existingSet = new HashSet<string>(existing);

        var allCurrencies = new List<(string Code, string Name, string Symbol, bool IsBase, int Decimals)>
        {
            ("USD", "US Dollar",                  "$",    true,  2),
            ("EUR", "Euro",                        "\u20AC", false, 2),
            ("GBP", "British Pound",              "\u00A3", false, 2),
            ("JPY", "Japanese Yen",               "\u00A5", false, 0),
            ("CHF", "Swiss Franc",                "CHF",    false, 2),
            ("CAD", "Canadian Dollar",            "CA$",    false, 2),
            ("AUD", "Australian Dollar",          "A$",     false, 2),
            ("NZD", "New Zealand Dollar",         "NZ$",    false, 2),
            ("SGD", "Singapore Dollar",           "S$",     false, 2),
            ("HKD", "Hong Kong Dollar",           "HK$",    false, 2),
            ("INR", "Indian Rupee",               "\u20B9", false, 2),
            ("CNY", "Chinese Yuan",               "\u00A5", false, 2),
            ("KRW", "South Korean Won",           "\u20A9", false, 0),
            ("SEK", "Swedish Krona",              "kr",     false, 2),
            ("NOK", "Norwegian Krone",            "kr",     false, 2),
            ("DKK", "Danish Krone",               "kr",     false, 2),
            ("PLN", "Polish Zloty",               "z\u0142", false, 2),
            ("CZK", "Czech Koruna",               "K\u010D", false, 2),
            ("HUF", "Hungarian Forint",           "Ft",     false, 0),
            ("RUB", "Russian Ruble",              "\u20BD", false, 2),
            ("BRL", "Brazilian Real",             "R$",     false, 2),
            ("MXN", "Mexican Peso",               "MX$",    false, 2),
            ("ZAR", "South African Rand",         "R",      false, 2),
            ("TRY", "Turkish Lira",               "\u20BA", false, 2),
            ("AED", "UAE Dirham",                 "AED",    false, 2),
            ("SAR", "Saudi Riyal",                "SAR",    false, 2),
            ("THB", "Thai Baht",                  "\u0E3F", false, 2),
            ("MYR", "Malaysian Ringgit",          "RM",     false, 2),
            ("PHP", "Philippine Peso",            "\u20B1", false, 2),
            ("IDR", "Indonesian Rupiah",          "Rp",     false, 0),
            ("VND", "Vietnamese Dong",            "\u20AB", false, 0),
            ("PKR", "Pakistani Rupee",            "\u20A8", false, 2),
            ("BDT", "Bangladeshi Taka",           "\u09F3", false, 2),
            ("LKR", "Sri Lankan Rupee",           "Rs",     false, 2),
            ("NGN", "Nigerian Naira",             "\u20A6", false, 2),
            ("EGP", "Egyptian Pound",             "E\u00A3", false, 2),
            ("KES", "Kenyan Shilling",            "KSh",    false, 2),
            ("GHS", "Ghanaian Cedi",              "GH\u20B5", false, 2),
            ("MAD", "Moroccan Dirham",            "MAD",    false, 2),
            ("ILS", "Israeli Shekel",             "\u20AA", false, 2),
            ("CLP", "Chilean Peso",               "CL$",    false, 0),
            ("COP", "Colombian Peso",             "COL$",   false, 2),
            ("PEN", "Peruvian Sol",               "S/",     false, 2),
            ("ARS", "Argentine Peso",             "AR$",    false, 2),
            ("UAH", "Ukrainian Hryvnia",          "\u20B4", false, 2),
            ("RON", "Romanian Leu",               "lei",    false, 2),
            ("BGN", "Bulgarian Lev",              "lev",    false, 2),
            ("HRK", "Croatian Kuna",              "kn",     false, 2),
            ("ISK", "Icelandic Krona",            "kr",     false, 0),
        };

        var toAdd = new List<CurrencyEntity>();
        foreach (var (code, name, symbol, isBase, decimals) in allCurrencies)
        {
            if (existingSet.Contains(code)) continue;
            toAdd.Add(new CurrencyEntity
            {
                TenantId = tenant.Id, Code = code, Name = name,
                Symbol = symbol, IsBase = isBase,
                DecimalPlaces = decimals, IsActive = true
            });
        }

        if (toAdd.Count > 0)
        {
            await _db.Set<CurrencyEntity>().AddRangeAsync(toAdd);
            await _db.SaveChangesAsync();
        }
    }

    private async Task SeedBetaTestersAsync()
    {
        var enabled = _configuration.GetValue("Seed:BetaTesters", false);
        if (!enabled) return;

        var count = _configuration.GetValue("Seed:BetaTesterCount", 100);
        if (count <= 0) return;

        var existing = await _db.Set<AdminUserEntity>()
            .Where(u => u.UserName.StartsWith("tester"))
            .Select(u => u.UserName)
            .ToListAsync();
        var existingSet = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);

        var hasher = new PasswordHasher<AdminUserEntity>();
        var testers = new List<AdminUserEntity>();

        for (var i = 1; i <= count; i++)
        {
            var userName = $"tester{i:D3}";
            if (existingSet.Contains(userName)) continue;

            testers.Add(new AdminUserEntity
            {
                UserId = userName,
                UserName = userName,
                Email = $"{userName}@yuktira.com",
                PasswordHash = hasher.HashPassword(new AdminUserEntity(), $"Test@123-{i:D3}"),
                Role = "READ_ONLY",
                IsActive = true,
                IsSuperUser = false
            });
        }

        if (testers.Count == 0) return;

        await _db.Set<AdminUserEntity>().AddRangeAsync(testers);
        await _db.SaveChangesAsync();
    }

}
