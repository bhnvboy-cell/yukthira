using System.Diagnostics;
using Npgsql;
using NpgsqlTypes;

var connStr = GetArg("--conn", Environment.GetEnvironmentVariable("YUKTIRA_DB")
    ?? "Host=127.0.0.1;Port=5432;Database=yuktira_erp;Username=postgres;Password=postgres");
var tenants = int.Parse(GetArg("--tenants", "500"));
var materials = int.Parse(GetArg("--materials", "1000000"));
var movements = int.Parse(GetArg("--movements", "5000000"));
var journals = int.Parse(GetArg("--journals", "20000000"));

Console.WriteLine($"YuktiraERP Large Dataset Generator (PostgreSQL COPY)");
Console.WriteLine($"  Tenants   : {tenants:N0}");
Console.WriteLine($"  Materials : {materials:N0}");
Console.WriteLine($"  Movements : {movements:N0}");
Console.WriteLine($"  Journals  : {journals:N0}");

await using var conn = new NpgsqlConnection(connStr);
await conn.OpenAsync();

var sw = Stopwatch.StartNew();
var tenantIds = await SeedTenantsAsync(conn, tenants);
await SeedMaterialsAsync(conn, tenantIds, materials);
await SeedStockMovementsAsync(conn, tenantIds, movements);
await SeedJournalLinesAsync(conn, tenantIds, journals);
sw.Stop();

Console.WriteLine($"Completed in {sw.Elapsed.TotalSeconds:F1}s");

static async Task<Guid[]> SeedTenantsAsync(NpgsqlConnection conn, int count)
{
    var ids = new Guid[count];
    await using var writer = await conn.BeginBinaryImportAsync(
        "COPY \"Tenants\" (\"Id\", \"CreatedAt\", \"Code\", \"Name\", \"Status\", \"MaxUsers\") FROM STDIN (FORMAT BINARY)");
    for (var i = 0; i < count; i++)
    {
        ids[i] = Guid.NewGuid();
        await writer.StartRowAsync();
        await writer.WriteAsync(ids[i], NpgsqlDbType.Uuid);
        await writer.WriteAsync(DateTime.UtcNow, NpgsqlDbType.TimestampTz);
        await writer.WriteAsync($"T{i + 1:D4}", NpgsqlDbType.Text);
        await writer.WriteAsync($"Tenant {i + 1}", NpgsqlDbType.Text);
        await writer.WriteAsync("ACTIVE", NpgsqlDbType.Text);
        await writer.WriteAsync(100, NpgsqlDbType.Integer);
    }
    await writer.CompleteAsync();
    return ids;
}

static async Task SeedMaterialsAsync(NpgsqlConnection conn, Guid[] tenants, int count)
{
    await using var writer = await conn.BeginBinaryImportAsync(
        "COPY \"MaterialMasters\" (\"Id\", \"CreatedAt\", \"TenantId\", \"Code\", \"Name\", \"Type\", \"UOM\", \"Stock\", \"Price\", \"Status\") FROM STDIN (FORMAT BINARY)");
    for (var i = 0; i < count; i++)
    {
        var tid = tenants[i % tenants.Length];
        await writer.StartRowAsync();
        await writer.WriteAsync(Guid.NewGuid(), NpgsqlDbType.Uuid);
        await writer.WriteAsync(DateTime.UtcNow, NpgsqlDbType.TimestampTz);
        await writer.WriteAsync(tid, NpgsqlDbType.Uuid);
        await writer.WriteAsync($"MAT-{i + 1:D7}", NpgsqlDbType.Text);
        await writer.WriteAsync($"Material {i + 1}", NpgsqlDbType.Text);
        await writer.WriteAsync(i % 2 == 0 ? "RAW" : "FINISHED", NpgsqlDbType.Text);
        await writer.WriteAsync("EA", NpgsqlDbType.Text);
        await writer.WriteAsync(100m, NpgsqlDbType.Numeric);
        await writer.WriteAsync(15.50m, NpgsqlDbType.Numeric);
        await writer.WriteAsync("Active", NpgsqlDbType.Text);
    }
    await writer.CompleteAsync();
}

static async Task SeedStockMovementsAsync(NpgsqlConnection conn, Guid[] tenants, int count)
{
    await using var writer = await conn.BeginBinaryImportAsync(
        "COPY \"StockMovements\" (\"Id\", \"CreatedAt\", \"TenantId\", \"DocumentNumber\", \"MovementType\", \"MaterialCode\", \"Quantity\", \"UOM\", \"PostingDate\") FROM STDIN (FORMAT BINARY)");
    for (var i = 0; i < count; i++)
    {
        var tid = tenants[i % tenants.Length];
        await writer.StartRowAsync();
        await writer.WriteAsync(Guid.NewGuid(), NpgsqlDbType.Uuid);
        await writer.WriteAsync(DateTime.UtcNow, NpgsqlDbType.TimestampTz);
        await writer.WriteAsync(tid, NpgsqlDbType.Uuid);
        await writer.WriteAsync($"SM-{i + 1:D8}", NpgsqlDbType.Text);
        await writer.WriteAsync("101", NpgsqlDbType.Text);
        await writer.WriteAsync($"MAT-{(i % 1000) + 1:D7}", NpgsqlDbType.Text);
        await writer.WriteAsync(10m, NpgsqlDbType.Numeric);
        await writer.WriteAsync("EA", NpgsqlDbType.Text);
        await writer.WriteAsync(DateTime.UtcNow.AddDays(-(i % 365)), NpgsqlDbType.TimestampTz);
    }
    await writer.CompleteAsync();
}

static async Task SeedJournalLinesAsync(NpgsqlConnection conn, Guid[] tenants, int count)
{
    await using var writer = await conn.BeginBinaryImportAsync(
        "COPY \"GeneralLedgerEntries\" (\"Id\", \"CreatedAt\", \"TenantId\", \"DocumentNumber\", \"EntryDate\", \"AccountCode\", \"AccountName\", \"Debit\", \"Credit\", \"Reference\", \"Description\", \"Period\", \"IsPosted\") FROM STDIN (FORMAT BINARY)");
    for (var i = 0; i < count; i++)
    {
        var tid = tenants[i % tenants.Length];
        var isDebit = i % 2 == 0;
        var dt = DateTime.UtcNow.AddDays(-(i % 365));
        await writer.StartRowAsync();
        await writer.WriteAsync(Guid.NewGuid(), NpgsqlDbType.Uuid);
        await writer.WriteAsync(DateTime.UtcNow, NpgsqlDbType.TimestampTz);
        await writer.WriteAsync(tid, NpgsqlDbType.Uuid);
        await writer.WriteAsync($"GL-{(i / 2) + 1:D9}", NpgsqlDbType.Text);
        await writer.WriteAsync(dt, NpgsqlDbType.TimestampTz);
        await writer.WriteAsync(isDebit ? "1200" : "2000", NpgsqlDbType.Text);
        await writer.WriteAsync(isDebit ? "Inventory" : "Accounts Payable", NpgsqlDbType.Text);
        await writer.WriteAsync(isDebit ? 100m : 0m, NpgsqlDbType.Numeric);
        await writer.WriteAsync(isDebit ? 0m : 100m, NpgsqlDbType.Numeric);
        await writer.WriteAsync("BENCH", NpgsqlDbType.Text);
        await writer.WriteAsync("Benchmark line", NpgsqlDbType.Text);
        await writer.WriteAsync($"{dt:yyyy-MM}", NpgsqlDbType.Text);
        await writer.WriteAsync(true, NpgsqlDbType.Boolean);
    }
    await writer.CompleteAsync();
}

string GetArg(string name, string fallback)
{
    var idx = Array.IndexOf(args, name);
    return idx >= 0 && idx + 1 < args.Length ? args[idx + 1] : fallback;
}
