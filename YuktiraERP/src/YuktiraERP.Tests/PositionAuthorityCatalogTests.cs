using System.Linq;
using Xunit;
using YuktiraERP.Core.Security;

namespace YuktiraERP.Tests;

public class PositionAuthorityCatalogTests
{
    [Fact]
    public void Admin_HasAllAuthorityInEveryModule()
    {
        foreach (var m in PositionAuthorityCatalog.Modules)
            Assert.Equal(Authority.All, PositionAuthorityCatalog.AuthorityOf(new[] { "ADMIN" }, m));
    }

    [Fact]
    public void Auditor_IsDisplayOnlyEverywhere()
    {
        foreach (var m in PositionAuthorityCatalog.Modules)
            Assert.Equal(Authority.Display, PositionAuthorityCatalog.AuthorityOf(new[] { "AUDITOR" }, m));
    }

    [Fact]
    public void Buyer_CannotApprovePurchaseOrders_ButManagerCan()
    {
        Assert.False(PositionAuthorityCatalog.AuthorityOf(new[] { "BUYER" }, "MM").HasFlag(Authority.Approve));
        Assert.True(PositionAuthorityCatalog.AuthorityOf(new[] { "PURCHASING_MANAGER" }, "MM").HasFlag(Authority.Approve));
    }

    [Fact]
    public void SinglePositions_HaveNoSodConflicts_ExceptAdminAndManagersByDesign()
    {
        foreach (var p in PositionAuthorityCatalog.Positions.Where(p => p.Code is "BUYER" or "AP_CLERK" or "QA_INSPECTOR" or "AUDITOR" or "SALES_REP"))
            Assert.Empty(PositionAuthorityCatalog.CheckConflicts(new[] { p.Code }));
    }

    [Fact]
    public void Buyer_Plus_PurchasingManager_ConflictsOnPoApproval()
    {
        var c = PositionAuthorityCatalog.CheckConflicts(new[] { "BUYER", "PURCHASING_MANAGER" });
        Assert.Contains(c, x => x.RuleId == "SOD-MM-01");
    }

    [Fact]
    public void WarehouseOperator_Plus_ApClerk_ConflictsOnThreeWayMatch()
    {
        var c = PositionAuthorityCatalog.CheckConflicts(new[] { "WAREHOUSE_OPERATOR", "AP_CLERK" });
        Assert.Contains(c, x => x.RuleId == "SOD-MM-02");
    }

    [Fact]
    public void QaInspector_Plus_QaManager_ConflictsOnUsageDecision()
    {
        Assert.Contains(PositionAuthorityCatalog.CheckConflicts(new[] { "QA_INSPECTOR", "QA_MANAGER" }), x => x.RuleId == "SOD-QM-01");
    }

    [Fact]
    public void UnknownPosition_IsIgnored() =>
        Assert.Empty(PositionAuthorityCatalog.CheckConflicts(new[] { "NOPE" }));
}
