using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Api.Controllers.Modules;

[ApiController]
[Authorize(Policy = "PowerUserOrAbove")]
[Route("api/v1")]
public class EnterpriseReadinessController : ControllerBase
{
    private readonly IConditionPricingService _pricing;
    private readonly ICostingCloseService _costing;
    private readonly IPayrollRuleSetService _payroll;
    private readonly IEnterpriseAuthorizationService _authz;
    private readonly IFieldPolicy _fieldPolicy;
    private readonly IStepUpChallengeService _stepUp;

    public EnterpriseReadinessController(
        IConditionPricingService pricing,
        ICostingCloseService costing,
        IPayrollRuleSetService payroll,
        IEnterpriseAuthorizationService authz,
        IFieldPolicy fieldPolicy,
        IStepUpChallengeService stepUp)
    {
        _pricing = pricing;
        _costing = costing;
        _payroll = payroll;
        _authz = authz;
        _fieldPolicy = fieldPolicy;
        _stepUp = stepUp;
    }

    private Guid GetTenantId()
    {
        var claim = User.FindFirst("tenant_id")?.Value ?? User.FindFirst("TenantId")?.Value;
        return Guid.TryParse(claim, out var g) ? g : Guid.Parse("00000000-0000-0000-0000-000000000001");
    }

    private Actor GetActor()
    {
        var userIdClaim = User.FindFirst("sub")?.Value
            ?? User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        var userId = Guid.TryParse(userIdClaim, out var uid) ? uid : Guid.Empty;
        var username = User.Identity?.Name ?? "anonymous";
        var roles = User.FindAll(System.Security.Claims.ClaimTypes.Role)
            .Select(c => c.Value)
            .Concat(User.FindAll("role").Select(c => c.Value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return new Actor(GetTenantId(), userId, username, roles);
    }

    // ── Pricing ────────────────────────────────────────────────────────────
    public record SimulatePricingBody(PriceContext Context, DateTime? AsOf = null, string? IdempotencyKey = null);

    [HttpPost("pricing/simulate")]
    public async Task<IActionResult> SimulatePricing([FromBody] SimulatePricingBody body, CancellationToken ct)
        => Ok(await _pricing.SimulateAsync(
            GetTenantId(), body.Context, body.AsOf ?? DateTime.UtcNow, body.IdempotencyKey, persistTrace: true, ct));

    [HttpPost("pricing/conditions/records")]
    public async Task<IActionResult> CreateConditionRecord([FromBody] CreateConditionRecordRequest request, CancellationToken ct)
    {
        var id = await _pricing.CreateConditionRecordAsync(GetTenantId(), request, ct);
        return Ok(new { id });
    }

    // ── Costing ────────────────────────────────────────────────────────────
    [HttpPost("costing/rollup")]
    public async Task<IActionResult> CostRollup([FromBody] CostRollupRequest request, CancellationToken ct)
        => Ok(await _costing.RollUpAsync(GetTenantId(), request, ct));

    [HttpPost("costing/settle")]
    public async Task<IActionResult> CostSettle([FromBody] CostSettlementRequest request, CancellationToken ct)
        => Ok(await _costing.SettleAsync(GetTenantId(), request, ct));

    // ── Payroll ────────────────────────────────────────────────────────────
    [HttpPost("payroll/rule-sets")]
    public async Task<IActionResult> RegisterRuleSet([FromBody] RegisterRuleSetRequest request, CancellationToken ct)
        => Ok(await _payroll.RegisterRuleSetAsync(GetTenantId(), request, ct));

    [HttpGet("payroll/rule-sets/effective")]
    public async Task<IActionResult> EffectiveRuleSet([FromQuery] string country, [FromQuery] DateTime? asOf, CancellationToken ct)
        => Ok(await _payroll.GetEffectiveRuleSetAsync(GetTenantId(), country, asOf ?? DateTime.UtcNow, ct));

    [HttpPost("payroll/run")]
    public async Task<IActionResult> RunPayroll([FromBody] PayrollRunRequest request, CancellationToken ct)
        => Ok(await _payroll.RunPayrollAsync(GetTenantId(), request, ct));

    [HttpPost("payroll/eosb")]
    public async Task<IActionResult> CalculateEosb([FromBody] EosbRequest request, CancellationToken ct)
        => Ok(await _payroll.CalculateEosbAsync(GetTenantId(), request, ct));

    [HttpPost("payroll/runs/{runId:guid}/wps")]
    public async Task<IActionResult> GenerateWps(Guid runId, [FromQuery] string formatVersion = "SIF", CancellationToken ct = default)
        => Ok(await _payroll.GenerateWpsBatchAsync(GetTenantId(), runId, formatVersion, ct));

    // ── Identity policy ────────────────────────────────────────────────────
    public record AuthorizeBody(string PermissionKey, ResourceScope Scope);

    [HttpPost("identity/authorize")]
    public async Task<IActionResult> Authorize([FromBody] AuthorizeBody body, CancellationToken ct)
        => Ok(await _authz.AuthorizeAsync(GetActor(), body.PermissionKey, body.Scope, ct));

    public record FieldPolicyBody(string Purpose, Dictionary<string, object?> Payload);

    [HttpPost("identity/field-policy")]
    public async Task<IActionResult> ApplyFieldPolicy([FromBody] FieldPolicyBody body, CancellationToken ct)
        => Ok(await _fieldPolicy.ApplyAsync(GetActor(), body.Purpose, body.Payload, ct));

    public record StepUpBody(string Action, string Audience);

    [HttpPost("identity/step-up")]
    public async Task<IActionResult> IssueStepUp([FromBody] StepUpBody body, CancellationToken ct)
        => Ok(await _stepUp.IssueAsync(GetActor(), body.Action, body.Audience, null, ct));

    public record StepUpConsumeBody(string Action, string ChallengeId, string Nonce);

    [HttpPost("identity/step-up/consume")]
    public async Task<IActionResult> ConsumeStepUp([FromBody] StepUpConsumeBody body, CancellationToken ct)
        => Ok(new { consumed = await _stepUp.ConsumeAsync(GetActor(), body.Action, body.ChallengeId, body.Nonce, ct) });
}
