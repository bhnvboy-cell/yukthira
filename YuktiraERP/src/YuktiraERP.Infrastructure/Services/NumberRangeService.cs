using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Caching;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;
using System.Text;

namespace YuktiraERP.Infrastructure.Services;

public class NumberRangeService : INumberRangeService
{
    private readonly YuktiraDbContext _db;
    private readonly IDistributedCacheService? _cache;
    private static readonly Dictionary<string, long> _localCache = new();
    private static readonly object _lock = new();

    // True when the underlying provider is PostgreSQL (supports advisory locks).
    private static bool? _isPostgreSql;

    public NumberRangeService(YuktiraDbContext db, IDistributedCacheService? cache = null)
    {
        _db = db;
        _cache = cache;
    }

    private bool IsPostgreSql()
    {
        if (_isPostgreSql.HasValue) return _isPostgreSql.Value;
        var provider = _db.Database.ProviderName ?? "";
        _isPostgreSql = provider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase);
        return _isPostgreSql.Value;
    }

    public async Task<string> GetNextNumberAsync(Guid tenantId, string module, string prefix, int? year = null)
    {
        var y = year ?? DateTime.UtcNow.Year;

        if (IsPostgreSql())
        {
            return await GetNextNumberAsyncPg(tenantId, module, prefix, y);
        }

        // Non-PostgreSQL (e.g. in-memory tests): fall back to in-process cache.
        var lockKey = $"{tenantId:N}:{module}:{prefix}:{y}";
        lock (_lock)
        {
            if (_localCache.TryGetValue(lockKey, out var next))
            {
                _localCache[lockKey] = next + 1;
                return $"{prefix}{y}{next:D6}";
            }
        }

        var def = await _db.NumberRangeDefinitions
            .FirstOrDefaultAsync(n =>
                n.TenantId == tenantId &&
                n.Module == module &&
                n.Prefix == prefix &&
                (n.FiscalYear == y || n.FiscalYear == null));
        if (def == null)
        {
            def = new NumberRangeDefinitionEntity
            {
                TenantId = tenantId,
                Module = module,
                Code = prefix,
                Name = $"{module} {prefix}",
                Prefix = prefix,
                NextNumber = 2,
                FiscalYear = y
            };
            _db.NumberRangeDefinitions.Add(def);
            await _db.SaveChangesAsync();
            lock (_lock) { _localCache[lockKey] = 2; }
            return $"{prefix}{y}{1:D6}";
        }

        long assigned;
        lock (_lock)
        {
            if (def.BlockAtExhaustion && def.MaxNumber.HasValue && def.NextNumber > def.MaxNumber.Value)
                throw new InvalidOperationException(
                    $"Number range {module}/{prefix} for {y} is exhausted (max {def.MaxNumber}).");

            assigned = def.NextNumber;
            def.NextNumber = assigned + 1;
            _localCache[lockKey] = assigned + 2;
        }
        await _db.SaveChangesAsync();
        return $"{prefix}{y}{assigned:D6}";
    }

    private async Task<string> GetNextNumberAsyncPg(Guid tenantId, string module, string prefix, int y)
    {
        var lockKey = $"{tenantId:N}:{module}:{prefix}:{y}";
        var lockHash = StableHash64(lockKey);

        // Gapless support: when the caller already has a transaction open (the
        // business document posting), the number is drawn inside that same
        // transaction. A rollback then returns the number (no gap). Otherwise
        // we own a short transaction and commit immediately (gaps possible on
        // later business rollback, which is the SAP non-gapless behaviour).
        var ownsTransaction = _db.Database.CurrentTransaction == null;
        var transaction = ownsTransaction ? await _db.Database.BeginTransactionAsync() : null;
        try
        {
            // Transaction-level advisory lock serializes concurrent callers
            // across app instances on the same number range object.
            await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({lockHash})");

            var def = await _db.NumberRangeDefinitions
                .FirstOrDefaultAsync(n =>
                    n.TenantId == tenantId &&
                    n.Module == module &&
                    n.Prefix == prefix &&
                    (n.FiscalYear == y || n.FiscalYear == null));

            long assigned;
            if (def == null)
            {
                def = new NumberRangeDefinitionEntity
                {
                    TenantId = tenantId,
                    Module = module,
                    Code = prefix,
                    Name = $"{module} {prefix}",
                    Prefix = prefix,
                    NextNumber = 1,
                    FiscalYear = y
                };
                _db.NumberRangeDefinitions.Add(def);
                await _db.SaveChangesAsync();
                assigned = 1;
            }
            else
            {
                if (def.BlockAtExhaustion && def.MaxNumber.HasValue && def.NextNumber > def.MaxNumber.Value)
                    throw new InvalidOperationException(
                        $"Number range {module}/{prefix} for {y} is exhausted (max {def.MaxNumber}).");

                assigned = def.NextNumber;
                def.NextNumber = assigned + 1;
                await _db.SaveChangesAsync();
            }

            if (transaction != null)
                await transaction.CommitAsync();

            // Sync distributed cache
            if (_cache != null && _cache.IsAvailable)
                await _cache.SetStringAsync($"numrange:{lockKey}", (assigned + 1).ToString());

            return $"{prefix}{y}{assigned:D6}";
        }
        catch
        {
            if (transaction != null)
                await transaction.RollbackAsync();
            throw;
        }
        finally
        {
            if (transaction != null)
                await transaction.DisposeAsync();
        }
    }

    public async Task<long> GetCurrentNumberAsync(Guid tenantId, string module, string prefix)
    {
        var y = DateTime.UtcNow.Year;
        var def = await _db.NumberRangeDefinitions
            .FirstOrDefaultAsync(n =>
                n.TenantId == tenantId &&
                n.Module == module &&
                n.Prefix == prefix &&
                (n.FiscalYear == y || n.FiscalYear == null));
        return def?.NextNumber - 1 ?? 0;
    }

    public async Task<NumberRangeStatus?> GetStatusAsync(Guid tenantId, string module, string prefix, int? year = null)
    {
        var y = year ?? DateTime.UtcNow.Year;
        var def = await _db.NumberRangeDefinitions.AsNoTracking()
            .FirstOrDefaultAsync(n =>
                n.TenantId == tenantId &&
                n.Module == module &&
                n.Prefix == prefix &&
                (n.FiscalYear == y || n.FiscalYear == null));
        if (def == null) return null;

        var threshold = def.WarningThresholdPercent ?? 80;
        var isExhausted = def.MaxNumber.HasValue && def.NextNumber > def.MaxNumber.Value;
        var isNearExhaustion = def.MaxNumber.HasValue && def.MaxNumber.Value > 0 &&
            def.NextNumber * 100m / def.MaxNumber.Value >= threshold;
        return new NumberRangeStatus(def.NextNumber, def.MaxNumber, threshold, isNearExhaustion, isExhausted);
    }

    public async Task ResetNumberAsync(Guid tenantId, string module, string prefix, long nextNumber)
    {
        var y = DateTime.UtcNow.Year;

        if (IsPostgreSql())
        {
            await ResetNumberAsyncPg(tenantId, module, prefix, y, nextNumber);
            return;
        }

        var lockKey = $"{tenantId:N}:{module}:{prefix}:{y}";
        var def = await _db.NumberRangeDefinitions
            .FirstOrDefaultAsync(n =>
                n.TenantId == tenantId &&
                n.Module == module &&
                n.Prefix == prefix &&
                (n.FiscalYear == y || n.FiscalYear == null));
        if (def != null)
        {
            def.NextNumber = nextNumber;
            await _db.SaveChangesAsync();
        }
        lock (_lock) { _localCache[lockKey] = nextNumber; }

        if (_cache != null && _cache.IsAvailable)
            await _cache.SetStringAsync($"numrange:{lockKey}", nextNumber.ToString());
    }

    private async Task ResetNumberAsyncPg(Guid tenantId, string module, string prefix, int y, long nextNumber)
    {
        var lockKey = $"{tenantId:N}:{module}:{prefix}:{y}";
        var lockHash = StableHash64(lockKey);

        await using var transaction = await _db.Database.BeginTransactionAsync();
        try
        {
            await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({lockHash})");

            var def = await _db.NumberRangeDefinitions
                .FirstOrDefaultAsync(n =>
                    n.TenantId == tenantId &&
                    n.Module == module &&
                    n.Prefix == prefix &&
                    (n.FiscalYear == y || n.FiscalYear == null));

            if (def != null)
            {
                def.NextNumber = nextNumber;
                await _db.SaveChangesAsync();
            }

            await transaction.CommitAsync();

            if (_cache != null && _cache.IsAvailable)
                await _cache.SetStringAsync($"numrange:{lockKey}", nextNumber.ToString());
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    /// <summary>
    /// Stable FNV-1a 64-bit hash. Same input always produces same output,
    /// which is required for pg_advisory_xact_lock to serialize correctly.
    /// </summary>
    private static long StableHash64(string input)
    {
        if (string.IsNullOrEmpty(input)) return 0;
        var bytes = Encoding.UTF8.GetBytes(input);
        unchecked
        {
            long hash = 1469598103934665603L; // FNV offset basis (int64)
            foreach (var b in bytes)
            {
                hash ^= b;
                hash *= 1099511628211L; // FNV prime (int64)
            }
            return hash;
        }
    }
}
