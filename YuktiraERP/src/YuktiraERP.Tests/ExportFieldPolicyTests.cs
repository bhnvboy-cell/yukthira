using System.Text;
using Xunit;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.ExportEngine;

namespace YuktiraERP.Tests;

public class ExportFieldPolicyTests
{
    private static readonly Actor Clerk = new(
        Guid.Parse("00000000-0000-0000-0000-000000000001"),
        Guid.NewGuid(),
        "clerk",
        new[] { "CLERK" });

    private sealed class PolicyStub : IFieldPolicy
    {
        private readonly IReadOnlyDictionary<string, string> _effects;
        public string? LastPurpose { get; private set; }

        public PolicyStub(IReadOnlyDictionary<string, string> effects) => _effects = effects;

        public Task<FieldPolicyResult> ApplyAsync(
            Actor actor,
            string purpose,
            IReadOnlyDictionary<string, object?> payload,
            CancellationToken ct = default)
        {
            LastPurpose = purpose;
            var result = new Dictionary<string, object?>();
            var masked = new List<string>();
            var omitted = new List<string>();

            foreach (var (field, value) in payload)
            {
                if (_effects.TryGetValue(field, out var effect) &&
                    string.Equals(effect, "OMIT", StringComparison.OrdinalIgnoreCase))
                {
                    omitted.Add(field);
                    continue;
                }
                if (_effects.TryGetValue(field, out effect) &&
                    string.Equals(effect, "MASK", StringComparison.OrdinalIgnoreCase))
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
    public async Task CsvExport_OmitsAndMasksPerFieldPolicy()
    {
        var policy = new PolicyStub(new Dictionary<string, string>
        {
            ["salary"] = "OMIT",
            ["nationalId"] = "MASK"
        });
        var service = new ExportService(policy);
        var rows = new List<Dictionary<string, object>>
        {
            new() { ["name"] = "Ada", ["salary"] = 100, ["nationalId"] = "1234567890" }
        };

        var bytes = await service.ExportGridAsync(rows, ExportFormat.Csv, null, Clerk, "payroll-export");
        var text = Encoding.UTF8.GetString(bytes);

        Assert.Equal("payroll-export", policy.LastPurpose);
        Assert.Contains("name", text);
        Assert.Contains("Ada", text);
        Assert.Contains("***MASKED***", text);
        Assert.DoesNotContain("salary", text);
        Assert.DoesNotContain("100", text);
        Assert.DoesNotContain("1234567890", text);
    }

    [Fact]
    public async Task TxtExport_AppliesMaskingPolicy()
    {
        var policy = new PolicyStub(new Dictionary<string, string> { ["nationalId"] = "MASK" });
        var service = new ExportService(policy);
        var rows = new List<Dictionary<string, object>>
        {
            new() { ["name"] = "Ada", ["nationalId"] = "1234567890" }
        };

        var bytes = await service.ExportGridAsync(rows, ExportFormat.Txt, null, Clerk);
        var text = Encoding.UTF8.GetString(bytes);

        Assert.Contains("***MASKED***", text);
        Assert.DoesNotContain("1234567890", text);
    }

    [Fact]
    public async Task WithoutActor_FieldPolicyIsSkipped()
    {
        var policy = new PolicyStub(new Dictionary<string, string> { ["salary"] = "OMIT" });
        var service = new ExportService(policy);
        var rows = new List<Dictionary<string, object>> { new() { ["salary"] = 100 } };

        var bytes = await service.ExportGridAsync(rows, ExportFormat.Csv);
        var text = Encoding.UTF8.GetString(bytes);

        Assert.Null(policy.LastPurpose);
        Assert.Contains("salary", text);
        Assert.Contains("100", text);
    }
}
