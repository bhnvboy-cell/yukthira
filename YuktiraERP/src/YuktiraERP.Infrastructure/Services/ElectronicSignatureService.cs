using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Services;

public class ElectronicSignatureService : IElectronicSignatureService
{
    private readonly YuktiraDbContext _db;

    public ElectronicSignatureService(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<ElectronicSignature> SignAsync(Guid tenantId, string documentType, string documentId,
        string signer, string meaning, string reasonCode, string payload, bool reauthenticated,
        CancellationToken ct = default)
    {
        if (!reauthenticated)
            throw new UnauthorizedAccessException(
                "Electronic signature requires re-authentication (21 CFR Part 11).");

        if (string.IsNullOrWhiteSpace(signer) || string.IsNullOrWhiteSpace(meaning))
            throw new ArgumentException("Signer and signature meaning are required.");

        var signedAt = DateTime.UtcNow;
        var hashInput = string.Join("|", documentType, documentId, signer, meaning, reasonCode,
            payload, signedAt.ToString("O"));
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(hashInput))).ToLowerInvariant();

        var entity = new ElectronicSignatureEntity
        {
            TenantId = tenantId,
            DocumentType = documentType,
            DocumentId = documentId,
            Signer = signer,
            Meaning = meaning,
            ReasonCode = reasonCode,
            SignedAtUtc = signedAt,
            PayloadHash = hash,
            PayloadSummary = payload.Length > 500 ? payload[..500] : payload
        };
        _db.ElectronicSignatures.Add(entity);
        await _db.SaveChangesAsync(ct);

        return new ElectronicSignature(entity.Id, entity.DocumentType, entity.DocumentId, entity.Signer,
            entity.Meaning, entity.ReasonCode, entity.SignedAtUtc, entity.PayloadHash);
    }

    public async Task<List<ElectronicSignature>> GetSignaturesAsync(Guid tenantId, string documentType,
        string documentId, CancellationToken ct = default)
    {
        return await _db.ElectronicSignatures.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.DocumentType == documentType && s.DocumentId == documentId)
            .OrderBy(s => s.SignedAtUtc)
            .Select(s => new ElectronicSignature(s.Id, s.DocumentType, s.DocumentId, s.Signer,
                s.Meaning, s.ReasonCode, s.SignedAtUtc, s.PayloadHash))
            .ToListAsync(ct);
    }
}
