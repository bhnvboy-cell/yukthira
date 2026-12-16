using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class PrivacyRetentionTests
{
    private static YuktiraDbContext CreateDb(Guid? tenantId = null) =>
        new(new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"privacy_{Guid.NewGuid():N}")
            .Options) { TenantId = tenantId };

    [Fact]
    public async Task DsarExport_CoversSubjectAcrossTables_AndRespectsTenantIsolation()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        await using var db = CreateDb();

        var userA = new AdminUserEntity { UserId = "alice", UserName = "alice", Email = "alice@example.com" };
        db.AdminUsers.Add(userA);
        db.Employees.Add(new EmployeeEntity { TenantId = tenantA, Code = "EMP-1", Email = "alice@example.com", Name = "Alice A" });
        db.Customers.Add(new CustomerEntity { TenantId = tenantA, Code = "alice@example.com", Name = "Alice A" });
        db.AuditLogs.Add(new AuditLogEntity { TenantId = tenantA, UserId = userA.Id, ModuleName = "HR", EntityName = "Employee", ActionType = "View" });
        db.GdprConsentAndRequests.Add(new GdprConsentAndRequestEntity { TenantId = tenantA, RecordType = "LEGAL_HOLD", SubjectId = "alice@example.com", IsGrantedOrHoldActive = true, Status = "Active" });

        // Another tenant's employee with same email must not leak into Tenant A export
        db.Employees.Add(new EmployeeEntity { TenantId = tenantB, Code = "EMP-B", Email = "alice@example.com", Name = "Alice B" });
        await db.SaveChangesAsync();

        var sut = new DataRetentionService(db);
        var export = await sut.ExportSubjectDataAsync(tenantA, "alice@example.com");

        Assert.Equal(1, export.UserMatches);
        Assert.Equal(1, export.EmployeeMatches);
        Assert.Equal(1, export.CustomerMatches);
        Assert.Equal(1, export.AuditLogMatches);
        Assert.True(export.HasActiveLegalHold);
    }

    [Fact]
    public async Task RetentionSweep_BlocksLegalHold_RespectsRetentionBoundary_AndAnonymizesIdempotently()
    {
        var tenant = Guid.NewGuid();
        var now = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
        await using var db = CreateDb();

        // Subject 1: active legal hold -> must NOT be erased
        db.Employees.Add(new EmployeeEntity { TenantId = tenant, Code = "E-HOLD", Email = "hold@example.com", Name = "Hold User" });
        db.GdprConsentAndRequests.Add(new GdprConsentAndRequestEntity { TenantId = tenant, RecordType = "LEGAL_HOLD", SubjectId = "hold@example.com", IsGrantedOrHoldActive = true, Status = "Active" });
        db.GdprConsentAndRequests.Add(new GdprConsentAndRequestEntity { TenantId = tenant, RecordType = "ERASURE_REQUEST", SubjectId = "hold@example.com", Status = "Pending" });

        // Subject 2: retention window not yet elapsed -> must be skipped
        db.Employees.Add(new EmployeeEntity { TenantId = tenant, Code = "E-KEEP", Email = "keep@example.com", Name = "Keep User" });
        db.GdprConsentAndRequests.Add(new GdprConsentAndRequestEntity { TenantId = tenant, RecordType = "ERASURE_REQUEST", SubjectId = "keep@example.com", Status = "Pending", RetainUntilUtc = now.AddDays(30) });

        // Subject 3: eligible for erasure -> must be anonymized
        db.Employees.Add(new EmployeeEntity { TenantId = tenant, Code = "E-ERASE", Email = "erase@example.com", Name = "Erase User", Mobile = "+966500000000" });
        db.GdprConsentAndRequests.Add(new GdprConsentAndRequestEntity { TenantId = tenant, RecordType = "ERASURE_REQUEST", SubjectId = "erase@example.com", Status = "Pending", RetainUntilUtc = now.AddDays(-1) });
        await db.SaveChangesAsync();

        var sut = new DataRetentionService(db);
        var sweep1 = await sut.ExecuteRetentionSweepAsync(tenant, now, "privacy-job");

        Assert.Equal(3, sweep1.ProcessedRequests);
        Assert.Equal(1, sweep1.BlockedByLegalHold);
        Assert.Equal(1, sweep1.SkippedBeforeRetentionBoundary);
        Assert.Equal(1, sweep1.AnonymizedSubjects);

        var held = await db.Employees.SingleAsync(e => e.Code == "E-HOLD");
        Assert.Equal("hold@example.com", held.Email);

        var kept = await db.Employees.SingleAsync(e => e.Code == "E-KEEP");
        Assert.Equal("keep@example.com", kept.Email);

        var erased = await db.Employees.SingleAsync(e => e.Code == "E-ERASE");
        Assert.Equal("REDACTED", erased.Name);
        Assert.EndsWith("@redacted.invalid", erased.Email);

        // Second sweep is idempotent (only the still-pending boundary-held request remains)
        var sweep2 = await sut.ExecuteRetentionSweepAsync(tenant, now, "privacy-job");
        Assert.Equal(0, sweep2.AnonymizedSubjects);
        Assert.Equal(1, sweep2.SkippedBeforeRetentionBoundary);
    }

    [Fact]
    public async Task RetentionSweep_AnonymizesPartnerMaster_ButNeverEditsPostedDocuments()
    {
        var tenant = Guid.NewGuid();
        var now = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
        await using var db = CreateDb();

        db.MasterBusinessPartners.Add(new YuktiraERP.Core.Domain.MasterData.BusinessPartner
        {
            TenantId = tenant,
            Code = "erase-partner@example.com",
            Name = "Erase Partner",
            TaxRegistrationNumber = "TRN-123"
        });
        var posted = new UniversalJournalEntity
        {
            TenantId = tenant,
            DocumentNumber = "J-1",
            AccountCode = "1400",
            DebitAmount = 100m,
            Description = "Posted before erasure",
            PostedAt = now.AddDays(-40)
        };
        db.UniversalJournals.Add(posted);
        db.GdprConsentAndRequests.Add(new GdprConsentAndRequestEntity
        {
            TenantId = tenant,
            RecordType = "ERASURE_REQUEST",
            SubjectId = "erase-partner@example.com",
            Status = "Pending",
            RetainUntilUtc = now.AddDays(-1)
        });
        await db.SaveChangesAsync();

        var sut = new DataRetentionService(db);
        var sweep = await sut.ExecuteRetentionSweepAsync(tenant, now, "privacy-job");

        Assert.Equal(1, sweep.AnonymizedSubjects);

        var partner = await db.MasterBusinessPartners.SingleAsync();
        Assert.Equal("REDACTED", partner.Name);
        Assert.Equal("", partner.TaxRegistrationNumber);

        // Insert-only: the posted document is untouched.
        var journal = await db.UniversalJournals.SingleAsync();
        Assert.Equal("Posted before erasure", journal.Description);
        Assert.Equal(100m, journal.DebitAmount);
        Assert.Equal("1400", journal.AccountCode);
    }
}
