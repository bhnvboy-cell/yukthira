using System.Security.Claims;
using Xunit;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Security;

namespace YuktiraERP.Tests;

public class GraphQlFieldPolicyTests
{
    private static ClaimsPrincipal Principal(string? tenantId = null)
    {
        var claims = new List<Claim>
        {
            new("sub", Guid.Parse("11111111-1111-1111-1111-111111111111").ToString()),
            new(ClaimTypes.Role, "viewer"),
            new("role", "auditor")
        };
        if (tenantId is not null)
            claims.Add(new Claim("tenant_id", tenantId));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    [Fact]
    public void BuildActor_MapsTenantUserAndRoles()
    {
        var tenantId = Guid.NewGuid();
        var actor = GraphQlFieldPolicy.BuildActor(Principal(tenantId.ToString()));

        Assert.Equal(tenantId, actor.TenantId);
        Assert.Equal(Guid.Parse("11111111-1111-1111-1111-111111111111"), actor.UserId);
        Assert.Contains("viewer", actor.Roles);
        Assert.Contains("auditor", actor.Roles);
    }

    [Fact]
    public async Task EvaluateAsync_ReturnsMaskAndOmitFromPolicy()
    {
        var tenantId = Guid.NewGuid();
        var stub = new StubFieldPolicy();

        var masked = await GraphQlFieldPolicy.EvaluateAsync(
            stub, Principal(tenantId.ToString()), "TaxId", "300000000000003");
        Assert.Equal(FieldPolicyDecision.Mask, masked);

        var omitted = await GraphQlFieldPolicy.EvaluateAsync(
            stub, Principal(tenantId.ToString()), "CreditLimit", 5000m);
        Assert.Equal(FieldPolicyDecision.Omit, omitted);

        var allowed = await GraphQlFieldPolicy.EvaluateAsync(
            stub, Principal(tenantId.ToString()), "Name", "Acme");
        Assert.Equal(FieldPolicyDecision.Allow, allowed);
    }

    [Fact]
    public async Task EvaluateAsync_WithoutTenantClaimSkipsPolicy()
    {
        var stub = new StubFieldPolicy();

        var decision = await GraphQlFieldPolicy.EvaluateAsync(
            stub, Principal(), "TaxId", "300000000000003");

        Assert.Equal(FieldPolicyDecision.Allow, decision);
        Assert.Equal(0, stub.Calls);
    }

    private sealed class StubFieldPolicy : IFieldPolicy
    {
        public int Calls { get; private set; }

        public Task<FieldPolicyResult> ApplyAsync(
            Actor actor,
            string purpose,
            IReadOnlyDictionary<string, object?> payload,
            CancellationToken ct = default)
        {
            Calls++;
            var field = payload.Keys.Single();
            var payloadResult = payload.ToDictionary(pair => pair.Key, pair => pair.Value);
            return field switch
            {
                "TaxId" => Task.FromResult(new FieldPolicyResult(
                    payloadResult, new[] { field }, Array.Empty<string>())),
                "CreditLimit" => Task.FromResult(new FieldPolicyResult(
                    payloadResult, Array.Empty<string>(), new[] { field })),
                _ => Task.FromResult(new FieldPolicyResult(
                    payloadResult, Array.Empty<string>(), Array.Empty<string>()))
            };
        }
    }
}
