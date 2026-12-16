using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Domain.Transaction;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Security;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class TransactionCodeService : ITransactionCodeService
{
    private readonly YuktiraDbContext _db;
    private readonly IModuleCatalog _catalog;
    private static readonly Dictionary<string, string> RouteMap = new()
    {
        // MM - Materials Management
        ["MM01"] = "/MM/Material/Create", ["MM02"] = "/MM/Material/Edit", ["MM03"] = "/MM/Material/Display",
        ["MMBE"] = "/MM/StockOverview", ["ME11"] = "/MM/Vendor/Create", ["ME12"] = "/MM/Vendor/Edit",
        ["ME13"] = "/MM/Vendor/Display", ["ME21N"] = "/MM/PO/Create", ["ME22N"] = "/MM/PO/Edit",
        ["ME23N"] = "/MM/PO/Display", ["MIGO"] = "/MM/Migo", ["ME51N"] = "/MM/PR/Create",
        ["ME28"] = "/Transactions/Engine/ME28", ["MIRO"] = "/MM/InvoiceVerification/Create",
        ["MB52"] = "/MM/StockList", ["MB1A"] = "/MM/GoodsIssue", ["MB1C"] = "/MM/GoodsReceiptOther",
        // SD - Sales & Distribution
        ["VA01"] = "/SD/SalesOrder/Create", ["VA02"] = "/SD/SalesOrder/Edit", ["VA03"] = "/SD/SalesOrder/Display",
        ["VA05"] = "/SD/SalesOrder/List", ["VL01N"] = "/SD/Delivery/Create", ["VL02N"] = "/SD/Delivery/Edit",
        ["VF01"] = "/SD/Billing/Create", ["VD01"] = "/SD/Customer/Create", ["VD02"] = "/SD/Customer/Edit", ["VD03"] = "/SD/Customer/Display",
        ["VKD1"] = "/SD/Customer/List",
        // PP - Production Planning
        ["CS01"] = "/PP/BOM/Create", ["CS02"] = "/PP/BOM/Edit", ["CS03"] = "/PP/BOM/Display",
        ["CO01"] = "/PP/ProductionOrder/Create", ["CO02"] = "/PP/ProductionOrder/Edit", ["CO03"] = "/PP/ProductionOrder/Display",
        ["CO11N"] = "/PP/Confirmation/Create", ["MD61"] = "/PP/Plan/Create",
        ["MD02"] = "/PP/Mrp", ["MD01"] = "/PP/MrpRun", ["MD04"] = "/PP/MrpStock", ["CR01"] = "/PP/WorkCenter/Create",
        // QM - Quality Management
        ["QE01"] = "/QM/InspectionResult/Create", ["QE02"] = "/QM/InspectionLot/Edit", ["QE03"] = "/QM/InspectionLot/Display",
        ["QE51N"] = "/QM/InspectionResult/List", ["QS01"] = "/QM/InspectionPlan/Create", ["QS02"] = "/QM/InspectionPlan/Edit",
        ["QA01"] = "/QM/InspectionLot/Create", ["QA32"] = "/QM/InspectionLot/Select",
        ["QA33"] = "/QM/InspectionLot/Display", ["QUD"] = "/QM/UsageDecision/Create",
        ["QM01"] = "/QM/Notification/Create", ["QM02"] = "/QM/Notification/Edit", ["QM03"] = "/QM/Notification/Display",
        ["QM11"] = "/Transactions/Engine/QM11", ["QM12"] = "/Transactions/Engine/QM12",
        ["ZQM1"] = "/Transactions/Engine/ZQM1", ["1FM"] = "/Transactions/Engine/1FM",
        ["ZQM01"] = "/QM/ZqmSuite/AutoLotGenerator", ["ZQM02"] = "/QM/ZqmSuite/ResultsWorkbench",
        ["ZQM03"] = "/QM/ZqmSuite/UsageDecision", ["ZQM04"] = "/QM/ZqmSuite/HandlingUnit",
        ["ZQM05"] = "/QM/ZqmSuite/QaWorklist", ["ZQM06"] = "/QM/ZqmSuite/NonConformanceCapa",
        ["ZQM07"] = "/QM/ZqmSuite/LabCalculator", ["ZQM08"] = "/QM/ZqmSuite/CertificateOfAnalysis",
        ["ZQM09"] = "/QM/ZqmSuite/PipelineDiagnostic", ["ZQM10"] = "/Transactions/Engine/ZQM10",
        ["2F9"] = "/Transactions/Engine/2F9", ["1E1"] = "/Transactions/Engine/1E1",
        ["2QP"] = "/Transactions/Engine/2QP", ["2QN"] = "/Transactions/Engine/2QN",
        ["QMM"] = "/Transactions/Engine/QMM", ["1MP"] = "/Transactions/Engine/1MP",
        ["BKR"] = "/Transactions/Engine/BKR", ["2FA"] = "/Transactions/Engine/2FA",
        ["CALIB"] = "/Transactions/Engine/CALIB", ["QP01"] = "/QM/InspectionPlan/Create",
        ["QN01"] = "/QM/Notification/Create", ["QA11"] = "/QM/UsageDecision/Create",
        ["QC21"] = "/QM/COA/Create",
        // WM - Warehouse
        ["LT01"] = "/WM/Transfer/Create", ["LT02"] = "/WM/Transfer/Edit", ["LT03"] = "/WM/Transfer/Display",
        ["LS01"] = "/WM/StorageLocation/Create", ["LS02"] = "/WM/StorageLocation/Edit",
        // FI - Finance
        ["FB50"] = "/FI/Ledger/Create", ["FB60"] = "/FI/AP/InvoiceCreate", ["FB70"] = "/FI/AR/InvoiceCreate",
        ["FBL1N"] = "/FI/AP/List", ["FBL5N"] = "/FI/AR/List", ["FS10N"] = "/FI/GL/Display",
        ["FAGLL03"] = "/FI/GL/LineItems", ["F.01"] = "/FI/Reports/BalanceSheet",
        ["F.02"] = "/FI/Reports/ProfitLoss", ["F-03"] = "/FI/AP/Payment", ["F-28"] = "/FI/AR/Payment",
        ["F-53"] = "/FI/AP/Payment", ["ABZN"] = "/FI/FixedAsset/Create",
        // CO - Controlling
        ["KA01"] = "/CO/CostCenter/Create", ["KA02"] = "/CO/CostCenter/Edit", ["KA03"] = "/CO/CostCenter/Display",
        ["KOB1"] = "/CO/CostCenterReport", ["KB11N"] = "/Transactions/Engine/KB11N",
        // HR - Human Resources
        ["PA30"] = "/HR/Employee/Edit", ["PA20"] = "/HR/Employee/Display",
        ["PA40"] = "/HR/EmployeeList", ["PT60"] = "/HR/AttendanceReport",
        ["PR01"] = "/HR/PayrollRun", ["PR05"] = "/HR/PayrollHistory",
        // CRM
        ["CRM01"] = "/CRM/Lead/Create", ["CRM02"] = "/CRM/Lead/Edit", ["CRM03"] = "/CRM/Lead/Display",
        ["CRM04"] = "/CRM/Opportunity/Create", ["CRM05"] = "/CRM/Opportunity/Edit",
        ["CRM06"] = "/CRM/PipelineReport",
        // LIMS
        ["LM01"] = "/LIMS/Sample/Create", ["LM02"] = "/LIMS/Sample/Edit", ["LM03"] = "/LIMS/Sample/Display",
        ["LM04"] = "/LIMS/TestResult/Create", ["LM05"] = "/LIMS/Instrument/Create",
        // BI - Business Intelligence
        ["BI01"] = "/BI/Report/Create", ["BI02"] = "/BI/ReportRun", ["BI03"] = "/BI/DashboardDisplay",
        ["BI04"] = "/BI/KpiMonitor",
        // System
        ["SU01"] = "/Admin/Users", ["SU02"] = "/Admin/Tenants", ["SU03"] = "/Admin/SystemConfig",
        ["AL01"] = "/Audit", ["AL02"] = "/Audit/Suspicious",
        ["WF01"] = "/Workflow/Designer", ["WF02"] = "/Workflow/Instances",
        ["AP01"] = "/Approval/Pending", ["AP02"] = "/Approval/History",
        ["NO01"] = "/Notifications/Inbox",
        ["TC01"] = "/Transactions/Launcher", ["TC02"] = "/Transactions/Manage",
        ["PL01"] = "/Plugins/Manage",
        // PS - Project System
        ["PS01"] = "/PS/Project/Create", ["PS02"] = "/PS/Project/Display",
        ["PS03"] = "/PS/ProjTask/Create", ["PS04"] = "/PS/Timesheet/Create",
        // PM - Plant Maintenance
        ["PM01"] = "/PM/Equipment/Create", ["PM02"] = "/PM/Equipment/Display",
        ["PM03"] = "/PM/Plan/Create", ["PM04"] = "/PM/Order/Create",
        ["IE01"] = "/PM/Equipment/Create", ["IW21"] = "/PM/Notification/Create",
        ["IW31"] = "/PM/Order/Create", ["IW41"] = "/Transactions/Engine/IW41",
        ["IW32"] = "/PM/Order/Edit", ["IL01"] = "/PM/Location/Create",
        // CO - Controlling (additional)
        ["KO88"] = "/Transactions/Engine/KO88", ["KS01"] = "/CO/CostCenter/Create",
        // MM - BP (Business Partner)
        ["BP"] = "/Transactions/Engine/BP",
        // Enterprise Phase 1-3
        ["UNIJRN"] = "/Transactions/Engine/UNIJRN", ["SOXADM"] = "/Transactions/Engine/SOXADM",
        ["RFSCAN"] = "/Transactions/Engine/RFSCAN", ["RFPICK"] = "/Transactions/Engine/RFPICK",
        ["WAVEPK"] = "/Transactions/Engine/WAVEPK", ["VSLOTT"] = "/Transactions/Engine/VSLOTT",
        ["PPDS"] = "/Transactions/Engine/PPDS", ["MRPEVT"] = "/Transactions/Engine/MRPEVT",
        ["CONSOL"] = "/Transactions/Engine/CONSOL", ["TAXRET"] = "/Transactions/Engine/TAXRET",
        ["AIOCR"] = "/Transactions/Engine/AIOCR",
        // Customer Complaint & Return
        ["CRRETURN"] = "/Transactions/Engine/CRRETURN", ["CRINSPECT"] = "/Transactions/Engine/CRINSPECT",
        ["CRUDPOST"] = "/Transactions/Engine/CRUDPOST", ["CRCREDIT"] = "/Transactions/Engine/CRCREDIT",
        ["CRSUPPLY"] = "/Transactions/Engine/CRSUPPLY", ["CRSRET"] = "/Transactions/Engine/CRSRET",
        ["CRDEBIT"] = "/Transactions/Engine/CRDEBIT",
        // SAP GRC / Cloud IAG (access.<root-domain>)
        ["GRC_ARQ"] = "/Access/RequestWizard", ["SU01R"] = "/Access/RequestWizard",
        ["GRC_TRK"] = "/Access/RequestTracker", ["SU01T"] = "/Access/RequestTracker",
        ["GRC_INB"] = "/Access/ApprovalInbox", ["SU01A"] = "/Access/ApprovalInbox",
        ["GRC_SOD"] = "/Access/SodRules",
        ["GRC_EAM"] = "/Access/FirefighterConsole",
        ["GRC_UAR"] = "/Access/UarCampaigns",
        ["GRC_BRM"] = "/Access/BusinessRoles",
        // SAP SuccessFactors (talent.<root-domain>)
        ["SF_EC"] = "/Talent/PeopleProfile",
        ["SF_RBP"] = "/Talent/PeopleProfile?tab=rbp",
        ["SF_GM"] = "/Talent/GoalBoard", ["PA46"] = "/Talent/GoalBoard",
        ["SF_PM"] = "/Talent/AppraisalCalibration", ["PA48"] = "/Talent/AppraisalCalibration",
        ["SF_CDP"] = "/Talent/DevelopmentPlan", ["PA45"] = "/Talent/DevelopmentPlan",
        ["SF_LMS"] = "/Talent/LearningTracker", ["PA49"] = "/Talent/LearningTracker",
        ["SF_SCM"] = "/Talent/AppraisalCalibration?tab=succession", ["PA50"] = "/Talent/AppraisalCalibration?tab=succession"
    };

    public TransactionCodeService(YuktiraDbContext db, IModuleCatalog catalog)
    {
        _db = db;
        _catalog = catalog;
    }

    public async Task<List<TransactionCodeDto>> GetAllAsync(string? module = null, TransactionGroup? group = null, string? search = null)
    {
        await EnsureSeedAsync();
        var query = _db.TransactionCodes.AsQueryable();
        if (!string.IsNullOrEmpty(module)) query = query.Where(t => t.Module == module);
        if (group.HasValue) query = query.Where(t => t.GroupName == group.ToString());
        if (!string.IsNullOrEmpty(search)) query = query.Where(t => t.Code.Contains(search) || t.Name.Contains(search) || t.Description.Contains(search));
        return (await query.OrderBy(t => t.SortOrder).ToListAsync()).Select(ToDto).ToList();
    }

    public async Task<TransactionCodeDto?> GetByIdAsync(Guid id)
    {
        await EnsureSeedAsync();
        var entity = await _db.TransactionCodes.FindAsync(id);
        return entity is null ? null : ToDto(entity);
    }

    public async Task<TransactionCodeDto?> GetByCodeAsync(string code)
    {
        await EnsureSeedAsync();
        var entity = await _db.TransactionCodes.FirstOrDefaultAsync(t => t.Code == code);
        return entity is null ? null : ToDto(entity);
    }

    public async Task<TransactionCodeDto> CreateAsync(TransactionCodeDto dto)
    {
        var entity = new TransactionCodeEntity
        {
            Code = dto.Code.ToUpperInvariant(),
            Name = dto.Name,
            Description = dto.Description,
            Module = dto.Module,
            GroupName = dto.Group.ToString(),
            Route = dto.Route,
            Icon = dto.Icon,
            SortOrder = dto.SortOrder,
            Status = dto.Status.ToString(),
            IsSystem = dto.IsSystem,
            RequiredRole = dto.RequiredRole,
            Params = dto.Params,
            PageType = dto.PageType
        };
        _db.TransactionCodes.Add(entity);
        await _db.SaveChangesAsync();
        dto.Id = entity.Id;
        dto.CreatedAt = entity.CreatedAt;
        return dto;
    }

    public async Task<TransactionCodeDto?> UpdateAsync(Guid id, TransactionCodeDto dto)
    {
        var entity = await _db.TransactionCodes.FindAsync(id);
        if (entity is null) return null;
        entity.Code = dto.Code.ToUpperInvariant();
        entity.Name = dto.Name;
        entity.Description = dto.Description;
        entity.Module = dto.Module;
        entity.GroupName = dto.Group.ToString();
        entity.Route = dto.Route;
        entity.Icon = dto.Icon;
        entity.SortOrder = dto.SortOrder;
        entity.Status = dto.Status.ToString();
        entity.RequiredRole = dto.RequiredRole;
        entity.Params = dto.Params;
        entity.PageType = dto.PageType;
        entity.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return ToDto(entity);
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        var entity = await _db.TransactionCodes.FindAsync(id);
        if (entity is null || entity.IsSystem) return false;
        _db.TransactionCodes.Remove(entity);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<List<TransactionCodeDto>> SearchAsync(string query)
    {
        await EnsureSeedAsync();
        var q = query.ToUpperInvariant();
        return (await _db.TransactionCodes
            .Where(t => t.Code.Contains(q) || t.Name.Contains(q))
            .OrderBy(t => t.SortOrder)
            .Take(20)
            .ToListAsync()).Select(ToDto).ToList();
    }

    public async Task<ExecuteTransactionResult> ExecuteAsync(string code, Guid? userId, Guid? tenantId, string? ipAddress, Dictionary<string, object>? parameters = null)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            await EnsureSeedAsync();
            var entity = await _db.TransactionCodes.FirstOrDefaultAsync(t => t.Code == code.ToUpperInvariant());
            if (entity is null)
            {
                sw.Stop();
                await LogExecutionAsync(code, userId, tenantId, ipAddress, ExecutionStatus.NotFound, sw.ElapsedMilliseconds, error: $"Transaction code '{code}' not found");
                return new ExecuteTransactionResult { Status = ExecutionStatus.NotFound, Message = $"Transaction code '{code}' not found", DurationMs = sw.ElapsedMilliseconds };
            }

            if (entity.Status != "Active")
            {
                sw.Stop();
                await LogExecutionAsync(code, userId, tenantId, ipAddress, ExecutionStatus.Failed, sw.ElapsedMilliseconds, error: "Transaction is inactive", transactionCodeId: entity.Id);
                return new ExecuteTransactionResult { Status = ExecutionStatus.Failed, Message = "Transaction is inactive", DurationMs = sw.ElapsedMilliseconds };
            }

            var route = entity.Route;
            if (!string.IsNullOrEmpty(route) && parameters?.ContainsKey("id") == true)
            {
                route = $"{route}/{parameters["id"]}";
            }

            sw.Stop();
            await LogExecutionAsync(code, userId, tenantId, ipAddress, ExecutionStatus.Success, sw.ElapsedMilliseconds, requestData: parameters?.ToString(), transactionCodeId: entity.Id);
            return new ExecuteTransactionResult
            {
                Status = ExecutionStatus.Success,
                RedirectUrl = route,
                Message = $"Transaction '{entity.Name}' executed successfully",
                DurationMs = sw.ElapsedMilliseconds,
                Data = new { entity.Code, entity.Name, entity.Module }
            };
        }
        catch (Exception ex)
        {
            sw.Stop();
            await LogExecutionAsync(code, userId, tenantId, ipAddress, ExecutionStatus.Failed, sw.ElapsedMilliseconds, error: ex.Message);
            return new ExecuteTransactionResult { Status = ExecutionStatus.Failed, Message = ex.Message, DurationMs = sw.ElapsedMilliseconds };
        }
    }

    public async Task<List<TransactionCodeDto>> GetFavoritesAsync(Guid userId)
    {
        await EnsureSeedAsync();
        var favCodes = await _db.TransactionPermissions
            .Where(p => p.PrincipalType == "User" && p.PrincipalValue == userId.ToString() && p.IsFavorite)
            .Select(p => p.TransactionCodeId)
            .ToListAsync();
        return (await _db.TransactionCodes
            .Where(t => favCodes.Contains(t.Id))
            .OrderBy(t => t.Code)
            .ToListAsync()).Select(ToDto).ToList();
    }

    public async Task ToggleFavoriteAsync(Guid userId, Guid transactionCodeId)
    {
        var existing = await _db.TransactionPermissions
            .FirstOrDefaultAsync(p => p.PrincipalType == "User" && p.PrincipalValue == userId.ToString() && p.TransactionCodeId == transactionCodeId);
        if (existing is not null)
        {
            existing.IsFavorite = !existing.IsFavorite;
        }
        else
        {
            _db.TransactionPermissions.Add(new TransactionPermissionEntity
            {
                TransactionCodeId = transactionCodeId,
                PrincipalType = "User",
                PrincipalValue = userId.ToString(),
                CanAccess = true,
                IsFavorite = true
            });
        }
        await _db.SaveChangesAsync();
    }

    public async Task<List<TransactionCodeDto>> GetRecentAsync(Guid userId, int count = 10)
    {
        await EnsureSeedAsync();
        var recentCodes = await _db.TransactionLogs
            .Where(l => l.UserId == userId)
            .OrderByDescending(l => l.CreatedAt)
            .Select(l => l.TransactionCode)
            .Distinct()
            .Take(count)
            .ToListAsync();
        return (await _db.TransactionCodes
            .Where(t => recentCodes.Contains(t.Code))
            .ToListAsync()).Select(ToDto).ToList();
    }

    public async Task<List<TransactionCodeDto>> GetPermittedCodesAsync(Guid? userId, string? role)
    {
        await EnsureSeedAsync();
        var effectiveRole = await ResolveRoleAsync(userId, role);
        var codes = await _db.TransactionCodes
            .Where(t => t.Status == "Active")
            .OrderBy(t => t.SortOrder)
            .ToListAsync();
        if (SecurityRoleRank.IsSuperUser(effectiveRole)) return codes.Select(ToDto).ToList();

        var userValue = userId.HasValue ? userId.Value.ToString().ToLowerInvariant() : "";
        var roleValue = (effectiveRole ?? "").ToLowerInvariant();
        var deniedIds = await _db.TransactionPermissions
            .Where(p => !p.CanAccess &&
                ((p.PrincipalType == "Role" && p.PrincipalValue.ToLower() == roleValue) ||
                 (p.PrincipalType == "User" && p.PrincipalValue.ToLower() == userValue && userValue != "")))
            .Select(p => p.TransactionCodeId)
            .ToListAsync();
        var checkRoles = await GetEnforcedCheckRolesAsync();
        return codes
            .Where(t => !deniedIds.Contains(t.Id))
            .Where(t => SecurityRoleRank.Meets(effectiveRole, t.RequiredRole))
            .Where(t => !checkRoles.TryGetValue(t.Code, out var required) || SecurityRoleRank.Meets(effectiveRole, required))
            .Select(ToDto)
            .ToList();
    }

    public async Task<bool> ValidateAccessAsync(string code, Guid? userId, string? role)
    {
        var result = await CheckAccessDetailedAsync(code, userId, role);
        return result.Allowed;
    }

    public async Task<AccessCheckResult> CheckAccessDetailedAsync(string code, Guid? userId, string? role)
    {
        await EnsureSeedAsync();
        var upper = (code ?? "").Trim().ToUpperInvariant();
        var effectiveRole = await ResolveRoleAsync(userId, role);
        var entity = await _db.TransactionCodes.FirstOrDefaultAsync(t => t.Code == upper);
        if (entity is null)
        {
            return new AccessCheckResult
            {
                Allowed = false,
                RuleSource = "UnknownTCode",
                Reason = $"Transaction code '{upper}' does not exist",
                EffectiveRole = SecurityRoleRank.Describe(effectiveRole)
            };
        }
        if (SecurityRoleRank.IsSuperUser(effectiveRole))
        {
            return new AccessCheckResult
            {
                Allowed = true,
                RuleSource = "SuperUserBypass",
                Reason = "SUPER_USER bypasses transaction authorization checks",
                EffectiveRole = SecurityRoleRank.Describe(effectiveRole),
                RequiredRole = entity.RequiredRole
            };
        }

        var userValue = userId.HasValue ? userId.Value.ToString().ToLowerInvariant() : "";
        var roleValue = (effectiveRole ?? "").ToLowerInvariant();
        var denied = await _db.TransactionPermissions.AnyAsync(p =>
            p.TransactionCodeId == entity.Id && !p.CanAccess &&
            ((p.PrincipalType == "Role" && p.PrincipalValue.ToLower() == roleValue) ||
             (p.PrincipalType == "User" && p.PrincipalValue.ToLower() == userValue && userValue != "")));
        if (denied)
        {
            return new AccessCheckResult
            {
                Allowed = false,
                RuleSource = "DenyList",
                Reason = $"An explicit deny rule applies to {SecurityRoleRank.Describe(effectiveRole)} on {upper}",
                EffectiveRole = SecurityRoleRank.Describe(effectiveRole),
                RequiredRole = entity.RequiredRole
            };
        }

        if (!SecurityRoleRank.Meets(effectiveRole, entity.RequiredRole))
        {
            return new AccessCheckResult
            {
                Allowed = false,
                RuleSource = "RequiredRole",
                Reason = $"Role rank {SecurityRoleRank.Describe(effectiveRole)} does not meet required role {entity.RequiredRole}",
                EffectiveRole = SecurityRoleRank.Describe(effectiveRole),
                RequiredRole = entity.RequiredRole
            };
        }

        var checkRoles = await GetEnforcedCheckRolesAsync();
        if (checkRoles.TryGetValue(upper, out var checkRole) && !SecurityRoleRank.Meets(effectiveRole, checkRole))
        {
            return new AccessCheckResult
            {
                Allowed = false,
                RuleSource = "AuthCheck",
                Reason = $"An enforced authorization check on {upper} requires {checkRole}",
                EffectiveRole = SecurityRoleRank.Describe(effectiveRole),
                RequiredRole = entity.RequiredRole
            };
        }

        return new AccessCheckResult
        {
            Allowed = true,
            RuleSource = "Granted",
            Reason = $"Role {SecurityRoleRank.Describe(effectiveRole)} satisfies all checks for {upper}",
            EffectiveRole = SecurityRoleRank.Describe(effectiveRole),
            RequiredRole = entity.RequiredRole
        };
    }

    private async Task<string?> ResolveRoleAsync(Guid? userId, string? role)
    {
        if (!string.IsNullOrWhiteSpace(role)) return role.Trim();
        if (userId.HasValue)
        {
            var user = await _db.AdminUsers.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == userId.Value);
            if (user is not null) return user.Role;
        }
        return null;
    }

    private async Task<Dictionary<string, string>> GetEnforcedCheckRolesAsync()
    {
        var checks = await _db.TCodeAuthChecks.AsNoTracking()
            .Where(c => c.IsActive && c.Enforcement == "Enforced")
            .ToListAsync();
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var check in checks)
        {
            if (!result.TryGetValue(check.TCode, out var current) ||
                SecurityRoleRank.GetRank(check.RequiredRole) > SecurityRoleRank.GetRank(current))
            {
                result[check.TCode] = check.RequiredRole;
            }
        }
        return result;
    }

    public async Task<TransactionPermissionDto?> SetPermissionAsync(TransactionPermissionDto dto)
    {
        var existing = await _db.TransactionPermissions
            .FirstOrDefaultAsync(p => p.TransactionCodeId == dto.TransactionCodeId && p.PrincipalType == dto.PrincipalType && p.PrincipalValue == dto.PrincipalValue);
        if (existing is not null)
        {
            existing.CanAccess = dto.CanAccess;
        }
        else
        {
            var entity = new TransactionPermissionEntity
            {
                TransactionCodeId = dto.TransactionCodeId,
                PrincipalType = dto.PrincipalType,
                PrincipalValue = dto.PrincipalValue,
                CanAccess = dto.CanAccess
            };
            _db.TransactionPermissions.Add(entity);
            dto.Id = entity.Id;
        }
        await _db.SaveChangesAsync();
        return dto;
    }

    public async Task<List<TransactionPermissionDto>> GetPermissionsAsync(Guid transactionCodeId)
    {
        return await _db.TransactionPermissions
            .Where(p => p.TransactionCodeId == transactionCodeId)
            .Select(p => new TransactionPermissionDto
            {
                Id = p.Id,
                TransactionCodeId = p.TransactionCodeId,
                PrincipalType = p.PrincipalType,
                PrincipalValue = p.PrincipalValue,
                CanAccess = p.CanAccess
            })
            .ToListAsync();
    }

    public async Task<List<TransactionLogDto>> GetLogAsync(Guid? userId = null, string? code = null, DateTime? from = null, DateTime? to = null, int page = 1, int pageSize = 50)
    {
        var query = _db.TransactionLogs.AsQueryable();
        if (userId.HasValue) query = query.Where(l => l.UserId == userId);
        if (!string.IsNullOrEmpty(code)) query = query.Where(l => l.TransactionCode == code);
        if (from.HasValue) query = query.Where(l => l.CreatedAt >= from.Value);
        if (to.HasValue) query = query.Where(l => l.CreatedAt <= to.Value);
        var raw = await query
            .OrderByDescending(l => l.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();
        return raw.Select(l => new TransactionLogDto
        {
            Id = l.Id,
            TransactionCode = l.TransactionCode,
            UserName = l.UserName,
            Status = Enum.TryParse<ExecutionStatus>(l.Status, out var s) ? s : ExecutionStatus.Failed,
            IpAddress = l.IpAddress,
            DurationMs = l.DurationMs,
            ErrorMessage = l.ErrorMessage,
            Timestamp = l.CreatedAt
        }).ToList();
    }

    private async Task LogExecutionAsync(string code, Guid? userId, Guid? tenantId, string? ipAddress, ExecutionStatus status, long durationMs, string? error = null, string? requestData = null, Guid? transactionCodeId = null)
    {
        _db.TransactionLogs.Add(new TransactionLogEntity
        {
            TransactionCodeId = transactionCodeId ?? Guid.Empty,
            TransactionCode = code,
            UserId = userId,
            UserName = userId.HasValue ? (await _db.AdminUsers.FindAsync(userId.Value))?.UserName ?? "" : "",
            TenantId = tenantId,
            Status = status.ToString(),
            IpAddress = ipAddress ?? "",
            DurationMs = durationMs,
            ErrorMessage = error,
            RequestData = requestData
        });
        await _db.SaveChangesAsync();
    }

    private static TransactionCodeDto ToDto(TransactionCodeEntity e) => new()
    {
        Id = e.Id, Code = e.Code, Name = e.Name, Description = e.Description,
        Module = e.Module,
        Group = Enum.TryParse<TransactionGroup>(e.GroupName, out var g) ? g : TransactionGroup.Transactions,
        Route = e.Route, Icon = e.Icon, SortOrder = e.SortOrder,
        Status = Enum.TryParse<TransactionStatus>(e.Status, out var s) ? s : TransactionStatus.Active,
        IsSystem = e.IsSystem, RequiredRole = e.RequiredRole, Params = e.Params, PageType = e.PageType, CreatedAt = e.CreatedAt
    };

    private static readonly Func<TransactionCodeEntity, TransactionCodeDto> ToDtoFunc = ToDto;

    // Per-instance: multiple databases in one process (tests) must each seed.
    // The seed itself is idempotent against the database.
    private bool _seeded;
    private readonly SemaphoreSlim _seedLock = new(1, 1);

    private async Task EnsureSeedAsync()
    {
        if (_seeded) return;
        await _seedLock.WaitAsync();
        try
        {
            if (_seeded) return;
            var codes = new List<TransactionCodeEntity>();
            var sort = 0;
            foreach (var kvp in RouteMap)
            {
                var module = GetModuleForRoute(kvp.Value, _catalog);
                var name = kvp.Key switch
                {
                    "MM01" => "Create Material", "MM02" => "Change Material", "MM03" => "Display Material",
                    "MMBE" => "Stock Overview", "ME11" => "Create Vendor", "ME12" => "Change Vendor",
                    "ME13" => "Display Vendor", "ME21N" => "Create Purchase Order",
                    "ME22N" => "Change Purchase Order", "ME23N" => "Display Purchase Order",
                    "MIGO" => "Goods Receipt",                     "MIRO" => "Invoice Verification (LIV)",
                    "MB52" => "Stock List", "MB1A" => "Goods Issue", "MB1C" => "Goods Receipt (Other)",
                    "VA01" => "Create Sales Order", "VA02" => "Change Sales Order", "VA03" => "Display Sales Order",
                    "VA05" => "Sales Order List", "VL01N" => "Create Outbound Delivery",
                    "VL02N" => "Change Outbound Delivery",
                    "VF01" => "Create Billing Document", "VD01" => "Create Customer",
                    "VD02" => "Change Customer", "VD03" => "Display Customer", "VKD1" => "Customer List",
                    "CS01" => "Create BOM", "CS02" => "Change BOM", "CS03" => "Display BOM",
                    "CO01" => "Create Production Order", "CO02" => "Change Production Order",
                    "CO03" => "Display Production Order", "CO11N" => "Production Order Confirmation",
                    "MD01" => "MRP Run", "MD02" => "MRP Run (Single-Item)", "MD61" => "Planned Independent Requirements",
                    "MD04" => "Stock Requirements List", "CR01" => "Create Work Center",
                    "QE01" => "Create Inspection Lot", "QE02" => "Change Inspection Lot",
                    "QE03" => "Display Inspection Lot", "QS01" => "Create Inspection Plan",
                    "QS02" => "Change Inspection Plan",                     "QA01" => "Create Inspection Lot",
                    "QA32" => "Inspection Lot Selection", "QA33" => "Display Inspection Lot",
                    "QUD" => "Usage Decision", "LT01" => "Create Transfer", "LT02" => "Change Transfer",
                    "LT03" => "Display Transfer", "LS01" => "Create Storage Location",
                    "LS02" => "Change Storage Location",
                    "FB50" => "Journal Entry", "FB60" => "Vendor Invoice Entry", "FB70" => "AR Invoice",
                    "FBL1N" => "Vendor Line Items", "FBL5N" => "Customer Line Items",
                    "FS10N" => "G/L Account Balance", "FAGLL03" => "G/L Line Items",
                    "F.01" => "Balance Sheet", "F.02" => "Profit & Loss", "F-03" => "AP Payment",
                    "F-28" => "Customer Incoming Payment", "KA01" => "Create Cost Center", "KA02" => "Change Cost Center",
                    "KA03" => "Display Cost Center", "KOB1" => "Cost Center Report",
                    "PA30" => "Maintain Employee", "PA20" => "Display Employee", "PA40" => "Employee List",
                    "PT60" => "Attendance Report", "PR01" => "Run Payroll", "PR05" => "Payroll History",
                    "CRM01" => "Create Lead", "CRM02" => "Edit Lead", "CRM03" => "Display Lead",
                    "CRM04" => "Create Opportunity", "CRM05" => "Edit Opportunity",
                    "CRM06" => "Pipeline Report", "LM01" => "Create Sample", "LM02" => "Edit Sample",
                    "LM03" => "Display Sample", "LM04" => "Record Test Result",
                    "LM05" => "Maintain Instrument", "BI01" => "Create Report", "BI02" => "Run Report",
                    "BI03" => "Display Dashboard", "BI04" => "Monitor KPI",
                    "SU01" => "User Management", "SU02" => "Tenant Management", "SU03" => "System Config",
                    "AL01" => "Audit Log", "AL02" => "Suspicious Activity",
                    "WF01" => "Workflow Designer", "WF02" => "Workflow Instances",
                    "AP01" => "Pending Approvals", "AP02" => "Approval History",
                    "NO01" => "Notifications", "TC01" => "Transaction Launcher",
                    "TC02" => "Transaction Management", "PL01" => "Plugin Management",
                    "PS01" => "Create Project", "PS02" => "Display Project",
                    "PS03" => "Create Project Task", "PS04" => "Create Timesheet",
                    "PM01" => "Create Equipment", "PM02" => "Display Equipment",
                    "PM03" => "Create Maintenance Plan", "PM04" => "Create Maintenance Order",
                    "QE51N" => "Record Results: Overview",
                    "QM01" => "Create Quality Notification", "QM02" => "Change Quality Notification",
                    "QM03" => "Quality Notification Tasks", "QM11" => "Record Results: Overview",
                    "QM12" => "Usage Decision",
                    "ZQM1" => "QM Master Data Setup", "1FM" => "QM in Procurement",
                    "ZQM01" => "Auto Inspection Lot Generator", "ZQM02" => "Results Recording Workbench",
                    "ZQM03" => "Usage Decision Engine", "ZQM04" => "UD Reversal Engine",
                    "ZQM05" => "Handling Unit & Packaging Release", "ZQM06" => "QA Inspection Selection Worklist",
                    "ZQM07" => "Non-Conformance & CAPA Engine", "ZQM08" => "Lab Calculator",
                    "ZQM09" => "Certificate of Analysis Generator", "ZQM10" => "Pipeline Diagnostic",
                    "2F9" => "Supplier Complaints", "1E1" => "QM in Production",
                    "2QP" => "Internal Problem Notification", "2QN" => "Manual Inspection",
                    "QMM" => "Recurring Batch Inspection", "1MP" => "Outbound Delivery Inspection",
                    "BKR" => "Customer Return Inspection", "2FA" => "Customer Complaints",
                    "CALIB" => "Calibration Inspection",
                    "ME51N" => "Create Purchase Requisition",
                    "ME28" => "PO Release / Approval",
                    "F-53" => "Vendor Outgoing Payment",
                    "ABZN" => "Asset Acquisition", "KB11N" => "Cost Center Allocation",
                    "IE01" => "Equipment Master Creation", "IW21" => "Create Maintenance Notification",
                    "IW31" => "Create Maintenance Order", "IW41" => "PM Order Confirmation",
                    "IW32" => "Change Maintenance Order",                     "QP01" => "Create Inspection Plan",
                    "QN01" => "Create Quality Notification (Defect)", "QA11" => "Usage Decision & Stock Posting",
                    "QC21" => "Quality Certificate (COA)",
                    "KO88" => "Settle Production / PM Order", "KS01" => "Create Cost Center",
                    "BP" => "Create Business Partner",
                    "IL01" => "Create Functional Location",
                    // Enterprise Phase 1-3
                    "UNIJRN" => "Universal Journal Entry", "SOXADM" => "SOX Compliance Admin",
                    "RFSCAN" => "RF Scanner Menu", "RFPICK" => "RF Pick Task",
                    "WAVEPK" => "Wave Pick Management", "VSLOTT" => "Velocity Slotting",
                    "PPDS" => "PP/DS Finite Scheduling", "MRPEVT" => "MRP Event Monitor",
                    "CONSOL" => "Consolidation Workbench", "TAXRET" => "Tax Return Filing",
                    "AIOCR" => "Document OCR Processing",
                    // Customer Complaint & Return
                    "CRRETURN" => "Customer Complaint & Return", "CRINSPECT" => "QM Return Inspection",
                    "CRUDPOST" => "Post Usage Decision - Return", "CRCREDIT" => "Customer Credit Memo",
                    "CRSUPPLY" => "Supplier Complaint & Claim", "CRSRET" => "Supplier Return Delivery",
                    "CRDEBIT" => "Supplier Debit Memo",
                    _ => kvp.Key
                };
                codes.Add(new TransactionCodeEntity
                {
                    Code = kvp.Key,
                    Name = name,
                    Description = $"{name} ({kvp.Key})",
                    Module = module,
                    GroupName = GetGroupForCode(kvp.Key),
                    Route = kvp.Value,
                    Icon = GetIconForModule(module),
                    SortOrder = sort++,
                    Status = "Active",
                    IsSystem = true,
                    RequiredRole = GetRequiredRole(module),
                    PageType = GetPageTypeForRoute(kvp.Value)
                });
            }
            var existing = await _db.TransactionCodes.ToListAsync();
            var existingByCode = existing.GroupBy(t => t.Code).ToDictionary(g => g.Key, g => g.First());
            var missing = new List<TransactionCodeEntity>();
            foreach (var c in codes)
            {
                if (existingByCode.TryGetValue(c.Code, out var row))
                {
                    if (row.IsSystem &&
                        (row.Route != c.Route || row.Module != c.Module || row.GroupName != c.GroupName ||
                         row.Icon != c.Icon || row.Name != c.Name || row.RequiredRole != c.RequiredRole ||
                         row.PageType != c.PageType))
                    {
                        row.Route = c.Route;
                        row.Module = c.Module;
                        row.GroupName = c.GroupName;
                        row.Icon = c.Icon;
                        row.Name = c.Name;
                        row.Description = c.Description;
                        row.RequiredRole = c.RequiredRole;
                        row.SortOrder = c.SortOrder;
                        row.PageType = c.PageType;
                    }
                }
                else
                {
                    missing.Add(c);
                }
            }
            if (missing.Count > 0) _db.TransactionCodes.AddRange(missing);
            await _db.SaveChangesAsync();
            _seeded = true;
        }
        finally
        {
            _seedLock.Release();
        }
    }

    private static string GetModuleForRoute(string route, IModuleCatalog catalog)
    {
        var def = catalog.ResolveByRoute(route);
        if (def != null) return def.Code;
        // Module override for TransactionEngine routes
        var code = route.Split('/').LastOrDefault() ?? "";
        return code switch
        {
            "UNIJRN" or "TAXRET" or "CONSOL" or "CRUDPOST" or "CRDEBIT" => "FI",
            "SOXADM" => "GRC",
            "RFSCAN" or "RFPICK" or "WAVEPK" or "VSLOTT" => "WM",
            "PPDS" => "PP",
            "MRPEVT" => "MM",
            "AIOCR" => "AI",
            "CRRETURN" or "CRCREDIT" => "SD",
            "CRINSPECT" or "CRSUPPLY" or "CRSRET" => "QM",
            _ => route.TrimStart('/').Split('/')[0]
        };
    }

    /// <summary>
    /// Declares the page type for a T-code route (T1). The page type drives the
    /// required button set in the conformance report (S7).
    /// </summary>
    public static string GetPageTypeForRoute(string route)
    {
        var r = route ?? "";
        if (r.Contains("/Migo", StringComparison.OrdinalIgnoreCase) ||
            r.Contains("/Create", StringComparison.OrdinalIgnoreCase))
            return "CreateChange";
        if (r.Contains("/Edit", StringComparison.OrdinalIgnoreCase))
            return "CreateChange";
        if (r.Contains("/Display", StringComparison.OrdinalIgnoreCase))
            return "Display";
        if (r.Contains("/StockOverview", StringComparison.OrdinalIgnoreCase) ||
            r.Contains("/Dashboard", StringComparison.OrdinalIgnoreCase))
            return "Overview";
        if (r.Contains("/MrpRun", StringComparison.OrdinalIgnoreCase) ||
            r.Contains("/Mrp", StringComparison.OrdinalIgnoreCase))
            return "Run";
        if (r.Contains("/MrpStock", StringComparison.OrdinalIgnoreCase))
            return "ResultList";
        if (r.Contains("/Select", StringComparison.OrdinalIgnoreCase) ||
            r.Contains("/Launcher", StringComparison.OrdinalIgnoreCase))
            return "SelectionList";
        if (r.Contains("/List", StringComparison.OrdinalIgnoreCase) ||
            r.Contains("/Reports/", StringComparison.OrdinalIgnoreCase) ||
            r.Contains("/History", StringComparison.OrdinalIgnoreCase))
            return "ResultList";
        if (r.Contains("/Manage", StringComparison.OrdinalIgnoreCase) ||
            r.Contains("/SystemConfig", StringComparison.OrdinalIgnoreCase) ||
            r.Contains("/Customization", StringComparison.OrdinalIgnoreCase) ||
            r.Contains("/Admin", StringComparison.OrdinalIgnoreCase))
            return "Configuration";
        if (r.Contains("/Pending", StringComparison.OrdinalIgnoreCase))
            return "Worklist";
        if (r.Contains("/RFSCAN", StringComparison.OrdinalIgnoreCase) ||
            r.Contains("/Kiosk", StringComparison.OrdinalIgnoreCase))
            return "Kiosk";
        if (r.Contains("/Transactions/Engine/", StringComparison.OrdinalIgnoreCase))
            return "Overview";
        return "CreateChange";
    }

    private static string GetGroupForCode(string code) => code switch
    {
        // Master Data
        "MM01" or "MM02" or "MM03" or "ME11" or "ME12" or "ME13" or
        "VD01" or "VD02" or "VD03" or "VKD1" or
        "CS01" or "CS02" or "CS03" or "CR01" or
        "QS01" or "QS02" or
        "LS01" or "LS02" or
        "KA01" or "KA02" or "KA03" or
        "PA30" or "PA20" or
        "CRM01" or "CRM02" or "CRM03" or
        "LM01" or "LM02" or "LM03" or "LM05" or
        "PS01" or "PS02" or
        "PM01" or "PM02" or "PM03" or "IE01" or "IL01" or "KS01" or "BP"
            => "MasterData",
        // Transactions
        "ME21N" or "ME22N" or "ME23N" or "MIGO" or "MIRO" or "MB1A" or "MB1C" or
        "VA01" or "VA02" or "VA03" or "VL01N" or "VL02N" or "VF01" or
        "CO01" or "CO02" or "CO03" or "CO11N" or
        "QE01" or "QE02" or "QE03" or "QA01" or "QA32" or "QA33" or "QUD" or
        "LT01" or "LT02" or "LT03" or
        "FB50" or "FB60" or "FB70" or "F-03" or "F-28" or "F-53" or
        "PR01" or
        "CRM04" or "CRM05" or
        "LM04" or
        "PS03" or "PS04" or
        "PM04" or "IW21" or "IW31" or "IW41" or "IW32" or
        "QM01" or "QM02" or "QM03" or "QM11" or "QM12" or "QE51N" or
        "ZQM1" or "1FM" or "2F9" or "1E1" or "2QP" or "2QN" or "QMM" or
        "ZQM01" or "ZQM02" or "ZQM03" or "ZQM04" or "ZQM05" or "ZQM06" or
        "ZQM07" or "ZQM08" or "ZQM09" or "ZQM10" or
        "1MP" or "BKR" or "2FA" or "CALIB" or
        "ME51N" or "ME28" or "MD61" or
        "ABZN" or "KB11N" or "QP01" or "QN01" or "QA11" or "QC21" or
        "KO88" or
        // Enterprise Phase 1-3
        "UNIJRN" or "SOXADM" or "RFSCAN" or "RFPICK" or "WAVEPK" or "VSLOTT" or
        "PPDS" or "MRPEVT" or "CONSOL" or "TAXRET" or "AIOCR" or
        // Customer Complaint & Return
        "CRRETURN" or "CRINSPECT" or "CRUDPOST" or "CRCREDIT" or "CRSUPPLY" or "CRSRET" or "CRDEBIT"
            => "Transactions",
        // Process (MRP run, payroll run, workflow-driven)
        "MD01" or "MD02" => "Process",
        // Reports
        "MMBE" or "MB52" or
        "VA05" or
        "MD04" or
        "FBL1N" or "FBL5N" or "FS10N" or "FAGLL03" or "F.01" or "F.02" or "KOB1" or
        "PT60" or "PR05" or "PA40" or
        "CRM06" or
        "AL01" or "AL02"
            => "Reports",
        // Configuration
        "BI01" or "SU03" or "TC01" or "TC02" or "WF01" or "WF02" or "PL01"
            => "Configuration",
        // Administration
        "SU01" or "SU02" or "AP01" or "AP02" or "NO01" or "AL03"
            => "Administration",
        // Analytics
        "BI02" or "BI03" or "BI04"
            => "Analytics",
        _ => "Utilities"
    };

    private static string GetIconForModule(string module) => module switch
    {
        "MM" => "bi-boxes", "SD" => "bi-cart3", "PP" => "bi-gear", "QM" => "bi-clipboard-check",
        "WM" => "bi-house-door", "FI" => "bi-calculator", "CO" => "bi-pie-chart",
        "HR" => "bi-people", "CRM" => "bi-person-lines-fill", "LIMS" => "bi-clipboard2-pulse",
        "BI" => "bi-graph-up", "PLG" => "bi-puzzle", "WF" => "bi-arrow-repeat",
        "APP" => "bi-check2-square", "NOT" => "bi-bell", "TCD" => "bi-keyboard",
        "AUD" => "bi-journal-text", "ADM" => "bi-gear-wide", "CST" => "bi-sliders",
        "INT" => "bi-hdd-rack", "PS" => "bi-diagram-3", "PM" => "bi-tools",
        "AI" => "bi-cpu",
        _ => "bi-asterisk"
    };

    private static string GetRequiredRole(string module) => module switch
    {
        "ADM" or "AUD" or "PLG" or "TCG" => "ADMIN",
        "CO" or "FI" => "POWER_USER",
        _ => "NORMAL_USER"
    };
}
