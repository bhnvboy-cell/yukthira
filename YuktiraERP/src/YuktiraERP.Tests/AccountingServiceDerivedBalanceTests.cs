using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

/// <summary>H4: no stored totals. Account balances are derived from the GL.</summary>
public class AccountingServiceDerivedBalanceTests
{
    private YuktiraDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static async Task SeedAccountsAsync(YuktiraDbContext db)
    {
        db.Accounts.AddRange(
            new AccountEntity { AccountCode = "1400", AccountName = "AR", Type = "Asset", IsActive = true },
            new AccountEntity { AccountCode = "4000", AccountName = "Revenue", Type = "Income", IsActive = true });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task PostingJournal_DoesNotWriteStoredAccountBalance()
    {
        using var db = CreateDb();
        await SeedAccountsAsync(db);
        var svc = new AccountingService(db);

        await svc.PostJournalEntryAsync(new JournalPostingRequest
        {
            DocumentNumber = "J-1",
            EntryDate = DateTime.UtcNow,
            Lines = new()
            {
                new() { AccountCode = "1400", Debit = 100m },
                new() { AccountCode = "4000", Credit = 100m }
            }
        });

        var ar = await db.Accounts.SingleAsync(a => a.AccountCode == "1400");
        Assert.Equal(0m, ar.Balance); // stored total untouched

        var trial = await svc.GetTrialBalanceAsync(Guid.Empty);
        Assert.Equal(100m, trial.Single(t => t.AccountCode == "1400").DebitBalance);
        Assert.Equal(100m, trial.Single(t => t.AccountCode == "4000").CreditBalance);
    }

    [Fact]
    public async Task TrialBalance_ReflectsMultiplePostings_WithoutStoredTotals()
    {
        using var db = CreateDb();
        await SeedAccountsAsync(db);
        var svc = new AccountingService(db);

        for (var i = 1; i <= 3; i++)
        {
            await svc.PostJournalEntryAsync(new JournalPostingRequest
            {
                DocumentNumber = $"J-{i}",
                EntryDate = DateTime.UtcNow,
                Lines = new()
                {
                    new() { AccountCode = "1400", Debit = 10m * i },
                    new() { AccountCode = "4000", Credit = 10m * i }
                }
            });
        }

        var trial = await svc.GetTrialBalanceAsync(Guid.Empty);
        Assert.Equal(60m, trial.Single(t => t.AccountCode == "1400").DebitBalance);
        Assert.All(await db.Accounts.ToListAsync(), a => Assert.Equal(0m, a.Balance));
    }

    [Fact]
    public async Task UnbalancedJournal_IsStillRejected()
    {
        using var db = CreateDb();
        await SeedAccountsAsync(db);
        var svc = new AccountingService(db);

        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.PostJournalEntryAsync(new JournalPostingRequest
        {
            EntryDate = DateTime.UtcNow,
            Lines = new()
            {
                new() { AccountCode = "1400", Debit = 100m },
                new() { AccountCode = "4000", Credit = 90m }
            }
        }));
    }
}
