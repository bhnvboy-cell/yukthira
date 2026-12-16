using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Domain.Common;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;
using Xunit;

namespace YuktiraERP.Tests;

public class AuditLogFieldPolicyTests
{
    private static YuktiraDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"audit_policy_{Guid.NewGuid():N}")
            .Options;
        return new YuktiraDbContext(opts);
    }

    private sealed class StubFieldPolicy : IFieldPolicy
    {
        public Task<FieldPolicyResult> ApplyAsync(
            Actor actor,
            string purpose,
            IReadOnlyDictionary<string, object?> payload,
            CancellationToken ct = default)
        {
            var result = new Dictionary<string, object?>();
            var masked = new List<string>();
            var omitted = new List<string>();

            foreach (var (field, value) in payload)
            {
                if (string.Equals(field, "NationalId", StringComparison.OrdinalIgnoreCase))
                {
                    omitted.Add(field);
                    continue;
                }

                if (string.Equals(field, "Salary", StringComparison.OrdinalIgnoreCase))
                {
                    result[field] = "***MASKED***";
                    masked.Add(field);
                    continue;
                }

                result[field] = value;
            }

            return Task.FromResult(new FieldPolicyResult(result, masked, omitted));
        }
    }

    [Fact]
    public async Task LogAsync_AppliesTenantFieldPolicyBeforePersistingStructuredPayload()
    {
        await using var db = CreateInMemoryDb();
        var service = new AuditService(db, new StubFieldPolicy());
        var tenantId = Guid.NewGuid();

        await service.LogAsync(new AuditEntryDto
        {
            TenantId = tenantId,
            UserId = Guid.NewGuid(),
            ModuleName = "HR",
            EntityName = "Employee",
            ActionType = ActionType.Update,
            OldValue = "{\"Salary\":1000,\"NationalId\":\"1234567890\",\"Name\":\"Ada\"}",
            NewValue = "{\"Salary\":1200,\"NationalId\":\"1234567890\",\"Name\":\"Ada\"}"
        });

        var log = await db.AuditLogs.IgnoreQueryFilters().SingleAsync(l => l.TenantId == tenantId);

        Assert.DoesNotContain("1000", log.OldValues);
        Assert.DoesNotContain("1200", log.NewValues);
        Assert.DoesNotContain("1234567890", log.NewValues);
        Assert.Contains("***MASKED***", log.OldValues);
        Assert.Contains("***MASKED***", log.NewValues);
        Assert.Contains("Ada", log.NewValues);
    }

    [Fact]
    public async Task LogAsync_LeavesNonJsonPayloadUntouched()
    {
        await using var db = CreateInMemoryDb();
        var service = new AuditService(db, new StubFieldPolicy());
        var tenantId = Guid.NewGuid();

        await service.LogAsync(new AuditEntryDto
        {
            TenantId = tenantId,
            ModuleName = "Ops",
            EntityName = "Job",
            ActionType = ActionType.ApiCall,
            OldValue = "plain text before",
            NewValue = "plain text after"
        });

        var log = await db.AuditLogs.IgnoreQueryFilters().SingleAsync(l => l.TenantId == tenantId);
        Assert.Equal("plain text before", log.OldValues);
        Assert.Equal("plain text after", log.NewValues);
    }

    [Fact]
    public async Task LogAsync_PropagatesActorRolesToFieldPolicyAtAuditBoundary()
    {
        await using var db = CreateInMemoryDb();
        IReadOnlyCollection<string>? capturedRoles = null;
        var policy = new RoleCapturingFieldPolicy(r => capturedRoles = r);
        var service = new AuditService(db, policy);
        var tenantId = Guid.NewGuid();

        await service.LogAsync(new AuditEntryDto
        {
            TenantId = tenantId,
            UserId = Guid.NewGuid(),
            ModuleName = "FI",
            EntityName = "Vendor",
            ActionType = ActionType.Update,
            ActorRoles = ["FIN_CLERK"],
            NewValue = "{\"TaxId\":\"300123456700003\",\"Name\":\"Acme\"}"
        });

        Assert.NotNull(capturedRoles);
        Assert.Contains("FIN_CLERK", capturedRoles!);
        var log = await db.AuditLogs.IgnoreQueryFilters().SingleAsync(l => l.TenantId == tenantId);
        Assert.Contains("***ROLE-MASKED***", log.NewValues);
        Assert.DoesNotContain("300123456700003", log.NewValues);
    }

    private sealed class RoleCapturingFieldPolicy : IFieldPolicy
    {
        private readonly Action<IReadOnlyCollection<string>> _capture;
        public RoleCapturingFieldPolicy(Action<IReadOnlyCollection<string>> capture) => _capture = capture;

        public Task<FieldPolicyResult> ApplyAsync(Actor actor, string purpose, IReadOnlyDictionary<string, object?> payload, CancellationToken ct = default)
        {
            _capture(actor.Roles);
            var copy = new Dictionary<string, object?>(payload);
            var masked = new List<string>();
            if (actor.Roles.Contains("FIN_CLERK") && copy.ContainsKey("TaxId"))
            {
                copy["TaxId"] = "***ROLE-MASKED***";
                masked.Add("TaxId");
            }
            return Task.FromResult(new FieldPolicyResult(copy, masked, Array.Empty<string>()));
        }
    }
}
