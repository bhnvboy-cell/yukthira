using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;
using YuktiraERP.Infrastructure.Data;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Tests;

public sealed class PostgreSqlMigrationFactAttribute : FactAttribute
{
    public PostgreSqlMigrationFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(
                Environment.GetEnvironmentVariable("YUKTIRA_MIGRATION_TEST_CONNECTION")))
        {
            Skip = "Set YUKTIRA_MIGRATION_TEST_CONNECTION to run PostgreSQL 18 migration integration tests.";
        }
    }
}

public sealed class SqlMigrationRunnerPostgresTests
{
    [PostgreSqlMigrationFact]
    public async Task AppliesChecksumsAndRollsBackAFailingMigration()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("YUKTIRA_MIGRATION_TEST_CONNECTION")!;
        var adminBuilder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = "postgres",
            Pooling = false
        };
        var databaseName = $"yuktira_migration_{Guid.NewGuid():N}";

        await using var adminConnection = new NpgsqlConnection(adminBuilder.ConnectionString);
        await adminConnection.OpenAsync();
        await using (var createDatabase = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\"", adminConnection))
        {
            await createDatabase.ExecuteNonQueryAsync();
        }

        var databaseBuilder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = databaseName,
            Pooling = false
        };

        try
        {
            var scriptsDirectory = ResolveScriptsDirectory();
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Database:MigrationsPath"] = scriptsDirectory
                })
                .Build();
            var options = new DbContextOptionsBuilder<YuktiraDbContext>()
                .UseNpgsql(databaseBuilder.ConnectionString)
                .Options;

            await using var db = new YuktiraDbContext(options);
            var runner = new SqlMigrationRunner(db, configuration, NullLogger<SqlMigrationRunner>.Instance);
            Assert.Equal(
                18,
                await ScalarIntAsync(
                    db,
                    "SELECT current_setting('server_version_num')::integer / 10000"));
            await db.Database.EnsureCreatedAsync();
            await runner.ApplyPendingMigrationsAsync();
            await runner.ApplyPendingMigrationsAsync();

            var scriptCount = Directory.GetFiles(scriptsDirectory, "*.sql").Length;
            var appliedNames = (await ScalarStringsAsync(db, "SELECT name FROM public.schema_migrations"))
                .ToHashSet(StringComparer.Ordinal);
            var allNames = Directory.GetFiles(scriptsDirectory, "*.sql")
                .Select(Path.GetFileNameWithoutExtension)
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToList();
            var missing = allNames.Where(n => !appliedNames.Contains(n!)).ToList();

            // Documented as permanently superseded by the EF Core model: the nine
            // pre-1.0 scripts plus the PG18 partitioning script (see CHANGELOG 2.3.0).
            var expectedLegacySkipped = new[]
            {
                "002_refresh_tokens", "004_mrp_extensions", "006_integration_queue",
                "008_tenantid_columns", "015_pp_tenant_scoping", "018_inventory_atp",
                "019_bank_import", "020_production_planning", "021_procure_to_pay",
                "055_phase1_performance_partitioning"
            };
            var unexpected = missing.Except(expectedLegacySkipped, StringComparer.Ordinal).ToList();
            Assert.True(unexpected.Count == 0, $"Missing migrations: {string.Join(", ", unexpected)}");

            // Everything else is recorded with a real checksum (001 is recorded
            // legacy because the EF-created core schema already exists).
            Assert.Equal(
                scriptCount - expectedLegacySkipped.Length - 1,
                await ScalarIntAsync(
                    db,
                    "SELECT count(*) FROM public.schema_migrations WHERE legacy = false AND length(trim(sha256)) = 64"));
            var migrationEntity = db.Model.FindEntityType(typeof(MigrationEntity))!;
            var migrationTable = migrationEntity.GetTableName()!;
            var migrationSchema = migrationEntity.GetSchema() ?? "public";
            Assert.Equal(
                scriptCount - expectedLegacySkipped.Length,
                await ScalarIntAsync(
                    db,
                    $"SELECT count(*) FROM \"{migrationSchema}\".\"{migrationTable}\""));

            var failingDirectory = Path.Combine(Path.GetTempPath(), $"yuktira-migration-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(failingDirectory);
            try
            {
                var failingScript = Path.Combine(failingDirectory, "999_test_failure.sql");
                await File.WriteAllTextAsync(
                    failingScript,
                    "CREATE TABLE public.migration_rollback_probe (id integer PRIMARY KEY); SELECT 1 / 0;");

                var failingConfiguration = new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Database:MigrationsPath"] = failingDirectory
                    })
                    .Build();
                var failingRunner = new SqlMigrationRunner(
                    db,
                    failingConfiguration,
                    NullLogger<SqlMigrationRunner>.Instance);

                await Assert.ThrowsAsync<InvalidOperationException>(
                    () => failingRunner.ApplyPendingMigrationsAsync());
                Assert.Equal(
                    0,
                    await ScalarIntAsync(
                        db,
                        "SELECT count(*) FROM pg_class WHERE relname = 'migration_rollback_probe'"));
                Assert.Equal(
                    0,
                    await ScalarIntAsync(
                        db,
                        "SELECT count(*) FROM public.schema_migrations WHERE name = '999_test_failure'"));

                await File.WriteAllTextAsync(
                    failingScript,
                    "CREATE TABLE public.migration_rollback_probe (id integer PRIMARY KEY);");
                await failingRunner.ApplyPendingMigrationsAsync();
                Assert.Equal(
                    1,
                    await ScalarIntAsync(
                        db,
                        "SELECT count(*) FROM pg_class WHERE relname = 'migration_rollback_probe'"));
            }
            finally
            {
                Directory.Delete(failingDirectory, recursive: true);
            }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var dropDatabase = new NpgsqlCommand(
                $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)",
                adminConnection);
            await dropDatabase.ExecuteNonQueryAsync();
        }
    }

    private static async Task<int> ScalarIntAsync(YuktiraDbContext db, string sql)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        await db.Database.OpenConnectionAsync();
        try
        {
            return Convert.ToInt32(await command.ExecuteScalarAsync());
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static async Task<List<string>> ScalarStringsAsync(YuktiraDbContext db, string sql)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        await db.Database.OpenConnectionAsync();
        try
        {
            var result = new List<string>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                if (!await reader.IsDBNullAsync(0)) result.Add(reader.GetString(0));
            }
            return result;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static string ResolveScriptsDirectory()
    {
        var configured = Environment.GetEnvironmentVariable("YUKTIRA_MIGRATION_SCRIPTS");
        if (!string.IsNullOrWhiteSpace(configured) && Directory.Exists(configured))
        {
            return Path.GetFullPath(configured);
        }

        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "database", "scripts")),
            Path.Combine(Directory.GetCurrentDirectory(), "database", "scripts"),
            Path.Combine(Directory.GetCurrentDirectory(), "YuktiraERP", "database", "scripts")
        };

        return candidates.FirstOrDefault(Directory.Exists)
            ?? throw new DirectoryNotFoundException("PostgreSQL migration integration tests cannot find database/scripts.");
    }
}
