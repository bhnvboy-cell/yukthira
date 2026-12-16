namespace YuktiraERP.Core.Security;

/// <summary>Activity types, in the style of SAP authorization object field ACTVT.</summary>
[Flags]
public enum Authority
{
    None = 0,
    Display = 1,
    Create = 2,
    Change = 4,
    Delete = 8,
    Approve = 16,
    Post = 32,
    Configure = 64,
    All = Display | Create | Change | Delete | Approve | Post | Configure
}

public record PositionDefinition(string Code, string Name, string Description,
    IReadOnlyDictionary<string, Authority> Grants);

/// <summary>A segregation-of-duties rule: one person must not hold both activities in the given areas.</summary>
public record SodRule(string Id, string ModuleA, Authority ActivityA, string ModuleB, Authority ActivityB, string Reason);

public record SodConflict(string RuleId, string Reason, IReadOnlyList<string> Positions);

/// <summary>
/// Standard business positions and the authority each holds per module. This is a template catalog
/// (like SAP PFCG single/composite role templates); a tenant admin applies and adjusts it.
/// </summary>
public static class PositionAuthorityCatalog
{
    private const Authority D = Authority.Display;
    private const Authority Cr = Authority.Create | Authority.Change | Authority.Display;
    private const Authority Op = Authority.Display | Authority.Create | Authority.Change | Authority.Post;
    private const Authority Mgr = Authority.Display | Authority.Create | Authority.Change | Authority.Approve | Authority.Post;

    public static readonly IReadOnlyList<string> Modules = new[]
    {
        "FI", "CO", "MM", "SD", "PP", "QM", "PM", "WM", "HR", "MD", "CRM", "BASIS"
    };

    private static PositionDefinition P(string code, string name, string desc, params (string Module, Authority A)[] g)
        => new(code, name, desc, g.ToDictionary(x => x.Module, x => x.A));

    public static readonly IReadOnlyList<PositionDefinition> Positions = new[]
    {
        P("ADMIN", "System Administrator", "Full authority in every module, including configuration and user administration.",
            Modules.Select(m => (m, Authority.All)).ToArray()),
        P("GENERAL_MANAGER", "General / Plant Manager", "Read everything, approve at top level.",
            Modules.Where(m => m != "BASIS").Select(m => (m, Authority.Display | Authority.Approve)).ToArray()),
        P("FINANCE_MANAGER", "Finance Manager / Controller", "Owns accounting; approves postings and payments.",
            ("FI", Mgr | Authority.Delete), ("CO", Mgr), ("MM", D), ("SD", D), ("HR", D)),
        P("ACCOUNTANT", "General Ledger Accountant", "Journal entries, period close.",
            ("FI", Op), ("CO", Op), ("MM", D), ("SD", D)),
        P("AP_CLERK", "Accounts Payable Clerk", "Vendor invoices and payments.",
            ("FI", Op), ("MM", D), ("MD", D)),
        P("AR_CLERK", "Accounts Receivable Clerk", "Customer invoices, receipts, dunning.",
            ("FI", Op), ("SD", D), ("MD", D)),
        P("TREASURY", "Treasury / Bank Officer", "Bank accounts, payment runs.",
            ("FI", D | Authority.Post | Authority.Approve), ("CO", D)),
        P("PURCHASING_MANAGER", "Purchasing Manager", "Approves purchase orders and contracts.",
            ("MM", Mgr), ("MD", D), ("FI", D), ("QM", D)),
        P("BUYER", "Buyer / Purchaser", "Creates requisitions and purchase orders; cannot approve them.",
            ("MM", Cr), ("MD", D), ("FI", D)),
        P("WAREHOUSE_MANAGER", "Warehouse Manager", "Stock, transfers, inventory counts.",
            ("MM", Mgr), ("WM", Mgr), ("QM", D)),
        P("WAREHOUSE_OPERATOR", "Warehouse Operator", "Goods receipt, goods issue, picking.",
            ("MM", Op & ~Authority.Change), ("WM", Op)),
        P("SALES_MANAGER", "Sales Manager", "Approves discounts and orders; reads margins.",
            ("SD", Mgr), ("CRM", Mgr), ("FI", D), ("MD", D)),
        P("SALES_REP", "Sales Representative", "Quotes and sales orders.",
            ("SD", Cr), ("CRM", Cr), ("MD", D)),
        P("PRODUCTION_PLANNER", "Production Planner", "MRP, planned and production orders.",
            ("PP", Cr), ("MM", D), ("WM", D)),
        P("PRODUCTION_SUPERVISOR", "Production Supervisor", "Releases and confirms production orders.",
            ("PP", Mgr), ("MM", D), ("QM", D)),
        P("QA_MANAGER", "Quality Manager", "Usage decisions, CAPA, inspection plans.",
            ("QM", Mgr | Authority.Delete), ("PP", D), ("MM", D)),
        P("QA_INSPECTOR", "Quality Inspector", "Records inspection results; cannot make the usage decision.",
            ("QM", Authority.Display | Authority.Create | Authority.Change), ("MM", D)),
        P("MAINTENANCE_TECH", "Maintenance Technician", "Maintenance orders and notifications.",
            ("PM", Cr), ("MM", D)),
        P("HR_MANAGER", "HR Manager", "Approves payroll and personnel actions.",
            ("HR", Mgr), ("FI", D)),
        P("HR_OFFICER", "HR Officer", "Maintains employee master data.",
            ("HR", Cr)),
        P("MASTER_DATA_STEWARD", "Master Data Steward", "Maintains material, vendor, customer masters; no postings.",
            ("MD", Cr | Authority.Delete)),
        P("AUDITOR", "Internal Auditor", "Display-only across the system.",
            Modules.Select(m => (m, D)).ToArray()),
    };

    public static readonly IReadOnlyList<SodRule> SodRules = new[]
    {
        new SodRule("SOD-MM-01", "MM", Authority.Create, "MM", Authority.Approve, "The person who creates a purchase order must not approve it."),
        new SodRule("SOD-MM-02", "MM", Authority.Post, "FI", Authority.Post, "Goods receipt and invoice posting must be split (three-way match)."),
        new SodRule("SOD-MD-01", "MD", Authority.Create, "FI", Authority.Post, "Whoever creates vendors must not post payments."),
        new SodRule("SOD-FI-01", "FI", Authority.Create, "FI", Authority.Approve, "Entering and approving a journal or payment must be separate."),
        new SodRule("SOD-SD-01", "SD", Authority.Create, "SD", Authority.Approve, "Sales orders and their discount approval must be separate."),
        new SodRule("SOD-QM-01", "QM", Authority.Create, "QM", Authority.Approve, "Inspection results and the usage decision must be separate."),
        new SodRule("SOD-HR-01", "HR", Authority.Create, "HR", Authority.Approve, "Maintaining personnel data and approving payroll must be separate."),
        new SodRule("SOD-SYS-01", "BASIS", Authority.Configure, "FI", Authority.Post, "System administration must not be combined with financial posting."),
    };

    public static PositionDefinition? Find(string code) =>
        Positions.FirstOrDefault(p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase));

    public static Authority AuthorityOf(IEnumerable<string> positionCodes, string module)
    {
        var a = Authority.None;
        foreach (var c in positionCodes)
            if (Find(c)?.Grants.TryGetValue(module, out var g) == true) a |= g;
        return a;
    }

    /// <summary>
    /// Segregation-of-duties check for a person who holds the given positions at once.
    /// The ADMIN position is exempt from SoD by design and is reported only when combined with others.
    /// </summary>
    public static IReadOnlyList<SodConflict> CheckConflicts(IEnumerable<string> positionCodes)
    {
        var codes = positionCodes.Where(c => Find(c) != null).Select(c => Find(c)!.Code).Distinct().ToList();
        var result = new List<SodConflict>();
        foreach (var rule in SodRules)
        {
            bool Has(string m, Authority a) => (AuthorityOf(codes, m) & a) == a;
            if (Has(rule.ModuleA, rule.ActivityA) && Has(rule.ModuleB, rule.ActivityB))
            {
                var culprits = codes.Where(c =>
                    (AuthorityOf(new[] { c }, rule.ModuleA) & rule.ActivityA) == rule.ActivityA ||
                    (AuthorityOf(new[] { c }, rule.ModuleB) & rule.ActivityB) == rule.ActivityB).ToList();
                result.Add(new SodConflict(rule.Id, rule.Reason, culprits));
            }
        }
        return result;
    }
}