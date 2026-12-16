using Microsoft.EntityFrameworkCore;
using Xunit;
using YuktiraERP.Core.Dtos;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Core.Tax;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Services;

namespace YuktiraERP.Tests;

public class EInvoiceSubmissionTests
{
    private static YuktiraDbContext CreateInMemoryDb()
    {
        var opts = new DbContextOptionsBuilder<YuktiraDbContext>()
            .UseInMemoryDatabase($"einvoice_{Guid.NewGuid():N}")
            .Options;
        return new YuktiraDbContext(opts);
    }

    private static EInvoiceSubmissionService CreateService(
        YuktiraDbContext db,
        IZatcaClearanceClient? clearance = null)
        => new(
            db,
            new HmacZatcaCryptoStamp("test-stamp-key", "test-key"),
            clearance ?? new SimulatedZatcaClearanceClient());

    private static EInvoiceSubmissionRequest Request(
        string invoiceNumber = "INV-100",
        decimal net = 100m,
        bool submit = true) => new(
        invoiceNumber,
        "SA",
        "Yuktira",
        "300000000000003",
        null,
        null,
        "SAR",
        net,
        15m,
        submit);

    private sealed class FakeClearanceClient : IZatcaClearanceClient
    {
        private readonly Queue<ZatcaClearanceResult> _results;

        public FakeClearanceClient(params ZatcaClearanceResult[] results)
            => _results = new Queue<ZatcaClearanceResult>(results);

        public Task<ZatcaClearanceResult> ClearAsync(ZatcaClearanceRequest request, CancellationToken ct = default)
            => Task.FromResult(_results.Count > 0
                ? _results.Dequeue()
                : new ZatcaClearanceResult(true, "CLEARED", "AUTH-X", "{}"));
    }

    [Fact]
    public void ZatcaQr_MatchesGoldenFixture()
    {
        var issuedAt = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var qr = ZatcaEInvoice.EncodeQrBase64("Yuktira", "300000000000003", issuedAt, 115m, 15m);

        Assert.Equal(
            "AQdZdWt0aXJhAg8zMDAwMDAwMDAwMDAwMDMDHDIwMjUtMDEtMDFUMDA6MDA6MDAuMDAwMDAwMFoEBjExNS4wMAUFMTUuMDA=",
            qr);
    }

    [Fact]
    public void SubmissionHash_MatchesGoldenFixture()
    {
        var issuedAt = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var hash = ZatcaEInvoice.ComputeSubmissionHash("300000000000003", "INV-100", issuedAt, 100m, 15m, 115m);

        Assert.Equal("1843b0833c5efa405616861f885b4b5da0362af7d7a9787d9a1da34fea71311c", hash);
    }

    [Fact]
    public async Task Submit_IsIdempotentAndReplaysExisting()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var service = CreateService(db);

        var first = await service.SubmitAsync(tenantId, Request());
        Assert.True(first.Success);
        Assert.False(first.Replayed);
        Assert.Equal("ACCEPTED", first.Submission!.Status);
        Assert.Equal(15m, first.Submission.TaxAmount);
        Assert.Equal(115m, first.Submission.TotalAmount);

        var second = await service.SubmitAsync(tenantId, Request());
        Assert.True(second.Success);
        Assert.True(second.Replayed);
        Assert.Equal(first.Submission.Id, second.Submission!.Id);
        Assert.Equal(first.Submission.InvoiceHash, second.Submission.InvoiceHash);
        Assert.Equal("ACCEPTED", second.Submission.Status);
    }

    [Fact]
    public async Task Submit_PersistsUblHashStampAndClearance()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var service = CreateService(db);

        var result = await service.SubmitAsync(tenantId, Request());
        Assert.True(result.Success);
        var submission = result.Submission!;

        Assert.Equal(ZatcaUbl.Standard, submission.Standard);
        Assert.False(string.IsNullOrWhiteSpace(submission.UblHash));
        Assert.Matches("^[A-Za-z0-9+/=]{40,}$", submission.UblHash);
        Assert.False(string.IsNullOrWhiteSpace(submission.CryptoStamp));
        Assert.Equal("CLEARED", submission.ClearanceStatus);
        Assert.StartsWith("SIM-", submission.AuthorityRef);

        var entity = await db.EInvoiceSubmissions.SingleAsync();
        Assert.Contains("INV-100", entity.UblXml);
        Assert.Equal(ZatcaUbl.ComputeUblHash(entity.UblXml), entity.UblHash);
        Assert.Equal(entity.CryptoStamp, new HmacZatcaCryptoStamp("test-stamp-key", "test-key").Stamp(entity.UblHash));
    }

    [Fact]
    public async Task Submit_UsesProvidedInvoiceLinesInUbl()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var service = CreateService(db);

        var request = Request() with
        {
            Lines = new[]
            {
                new EInvoiceLineRequest("Consulting hours", 2m, 50m)
            }
        };

        var result = await service.SubmitAsync(tenantId, request);
        Assert.True(result.Success);

        var entity = await db.EInvoiceSubmissions.SingleAsync();
        Assert.Contains("Consulting hours", entity.UblXml);
    }

    [Fact]
    public async Task Submit_MarksRejectedWhenClearanceFails()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var service = CreateService(
            db,
            new FakeClearanceClient(new ZatcaClearanceResult(false, "REJECTED", "", "{\"errors\":[]}")));

        var result = await service.SubmitAsync(tenantId, Request());

        Assert.True(result.Success);
        Assert.Equal("REJECTED", result.Submission!.Status);
        Assert.Equal("REJECTED", result.Submission.ClearanceStatus);
    }

    [Fact]
    public async Task Submit_RetriesClearanceAfterTransportError()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var service = CreateService(
            db,
            new FakeClearanceClient(
                new ZatcaClearanceResult(false, "ERROR", "", "{\"error\":\"timeout\"}"),
                new ZatcaClearanceResult(true, "CLEARED", "AUTH-1", "{}")));

        var first = await service.SubmitAsync(tenantId, Request());
        Assert.Equal("SUBMITTED", first.Submission!.Status);
        Assert.Equal("ERROR", first.Submission.ClearanceStatus);

        var retried = await service.SubmitAsync(tenantId, Request());
        Assert.False(retried.Replayed);
        Assert.Equal("ACCEPTED", retried.Submission!.Status);
        Assert.Equal("CLEARED", retried.Submission.ClearanceStatus);
        Assert.Equal("AUTH-1", retried.Submission.AuthorityRef);
    }

    [Fact]
    public async Task Submit_RejectsConflictingPayloadForSameInvoiceNumber()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var service = CreateService(db);

        Assert.True((await service.SubmitAsync(tenantId, Request())).Success);

        var conflict = await service.SubmitAsync(tenantId, Request(net: 200m));
        Assert.False(conflict.Success);
        Assert.Contains("different", conflict.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Submit_PromotesDraftOnReplayWhenRequested()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var service = CreateService(db);

        var draft = await service.SubmitAsync(tenantId, Request(submit: false));
        Assert.True(draft.Success);
        Assert.Equal("DRAFT", draft.Submission!.Status);
        Assert.Equal("NOT_SUBMITTED", draft.Submission.ClearanceStatus);
        Assert.Null(draft.Submission.SubmittedAtUtc);

        var submitted = await service.SubmitAsync(tenantId, Request(submit: true));
        Assert.True(submitted.Success);
        Assert.Equal("ACCEPTED", submitted.Submission!.Status);
        Assert.NotNull(submitted.Submission.SubmittedAtUtc);
    }

    [Fact]
    public async Task Submit_RejectsNonKsaCountry()
    {
        using var db = CreateInMemoryDb();
        var service = CreateService(db);

        var request = Request() with { CountryCode = "IN" };
        var result = await service.SubmitAsync(Guid.NewGuid(), request);

        Assert.False(result.Success);
        Assert.Contains("KSA", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Transition_UpdatesStatusAndRejectsUnknownStatus()
    {
        using var db = CreateInMemoryDb();
        var tenantId = Guid.NewGuid();
        var service = CreateService(db);
        Assert.True((await service.SubmitAsync(tenantId, Request())).Success);

        var accepted = await service.TransitionAsync(
            tenantId, "INV-100", "ACCEPTED", "{\"clearanceStatus\":\"CLEARED\"}");
        Assert.True(accepted.Success);
        Assert.Equal("ACCEPTED", accepted.Submission!.Status);

        var invalid = await service.TransitionAsync(tenantId, "INV-100", "CANCELLED");
        Assert.False(invalid.Success);
        Assert.Contains("Status", invalid.Error);
    }
}
