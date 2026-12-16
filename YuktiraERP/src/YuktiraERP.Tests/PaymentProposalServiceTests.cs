using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class PaymentProposalServiceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static PaymentProposalService CreateService(YuktiraDbContext db) =>
        new(db, new AccountingService(db), new AccountDeterminationService(db));

    private static async Task<Guid> SeedApAsync(YuktiraDbContext db, params (string Doc, decimal Amount, decimal Paid)[] items)
    {
        var tenantId = Guid.NewGuid();
        db.Accounts.AddRange(
            new AccountEntity { AccountCode = "2000", AccountName = "AP", Type = "Liability" },
            new AccountEntity { AccountCode = "1010", AccountName = "Bank", Type = "Asset" });
        var day = 1;
        foreach (var (doc, amount, paid) in items)
        {
            db.APEntries.Add(new APEntryEntity
            {
                TenantId = tenantId,
                DocumentNumber = doc,
                VendorName = "ACME",
                Amount = amount,
                PaidAmount = paid,
                Date = new DateTime(2026, 12, day++),
                Status = paid >= amount ? "Paid" : "Open"
            });
        }
        await db.SaveChangesAsync();
        return tenantId;
    }

    [Fact]
    public async Task Proposal_SelectsDueItems_WithinBudget_OldestFirst()
    {
        using var db = CreateDb();
        var tenantId = await SeedApAsync(db, ("AP-1", 100m, 0m), ("AP-2", 250m, 0m), ("AP-3", 50m, 0m));

        var proposal = await CreateService(db).BuildProposalAsync(tenantId, maxAmount: 200m);

        Assert.Equal(2, proposal.Count); // AP-1 (100) + AP-3 (50)? budget 200 → AP-1 then AP-2? oldest first: AP-1 100, AP-2 250 > remaining 100 → skip, AP-3 50 → total 150
        Assert.Equal(150m, proposal.TotalAmount);
        Assert.Equal(new[] { "AP-1", "AP-3" }, proposal.Items.Select(i => i.DocumentNumber));
    }

    [Fact]
    public async Task Proposal_SkipsPaidAndPartiallyPaidOverBudget()
    {
        using var db = CreateDb();
        var tenantId = await SeedApAsync(db, ("AP-1", 100m, 100m), ("AP-2", 100m, 40m));

        var proposal = await CreateService(db).BuildProposalAsync(tenantId, maxAmount: 100m);

        Assert.Single(proposal.Items);
        Assert.Equal("AP-2", proposal.Items[0].DocumentNumber);
        Assert.Equal(60m, proposal.Items[0].Amount);
    }

    [Fact]
    public async Task Proposal_DoesNotMutateAnything()
    {
        using var db = CreateDb();
        var tenantId = await SeedApAsync(db, ("AP-1", 100m, 0m));

        await CreateService(db).BuildProposalAsync(tenantId, maxAmount: 100m);

        Assert.Empty(await db.Payments.ToListAsync());
        Assert.Equal("Open", (await db.APEntries.SingleAsync()).Status);
    }

    [Fact]
    public async Task Execute_MarksPaid_CreatesPayments_AndPostsJournal()
    {
        using var db = CreateDb();
        var tenantId = await SeedApAsync(db, ("AP-1", 100m, 0m), ("AP-2", 50m, 0m));
        var svc = CreateService(db);
        var proposal = await svc.BuildProposalAsync(tenantId, maxAmount: 1000m);

        var result = await svc.ExecuteAsync(tenantId, proposal, "alice");

        Assert.Equal(2, result.PaidCount);
        Assert.Equal(150m, result.TotalPaid);
        Assert.False(string.IsNullOrEmpty(result.JournalDocument));
        Assert.All(await db.APEntries.ToListAsync(), a => Assert.Equal("Paid", a.Status));
        Assert.Equal(2, await db.Payments.CountAsync());
    }

    [Fact]
    public async Task Execute_IsReplaySafe_SecondRunPaysNothing()
    {
        using var db = CreateDb();
        var tenantId = await SeedApAsync(db, ("AP-1", 100m, 0m));
        var svc = CreateService(db);
        var proposal = await svc.BuildProposalAsync(tenantId, maxAmount: 100m);

        await svc.ExecuteAsync(tenantId, proposal, "alice");
        var replay = await svc.ExecuteAsync(tenantId, proposal, "alice");

        Assert.Equal(0, replay.PaidCount);
        Assert.Equal(1, await db.Payments.CountAsync());
    }

    [Fact]
    public async Task Execute_EmptyProposal_Throws()
    {
        using var db = CreateDb();
        var proposal = new PaymentProposal(0, 0m, "ACH", new List<ProposedPayment>());
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateService(db).ExecuteAsync(Guid.NewGuid(), proposal, "alice"));
    }

    [Fact]
    public async Task Proposal_IsTenantIsolated()
    {
        using var db = CreateDb();
        await SeedApAsync(db, ("AP-1", 100m, 0m));

        var proposal = await CreateService(db).BuildProposalAsync(Guid.NewGuid(), maxAmount: 1000m);

        Assert.Equal(0, proposal.Count);
    }
}
