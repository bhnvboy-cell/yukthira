using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Tests;

public sealed class Wave1SchemaPostgresTests : IAsyncLifetime
{
    private string? _baseConnection;

    public async Task InitializeAsync()
        => _baseConnection = await PostgresTestHarness.GetConnectionStringAsync();

    public async Task DisposeAsync() => await PostgresTestHarness.DisposeAsync();

    [Fact]
    public async Task Wave1SchemasApplyRlsPoliciesAndIsolateTenants()
    {
        if (_baseConnection == null)
            return; // Not configured; harness opted out.

        var adminBuilder = new NpgsqlConnectionStringBuilder(_baseConnection)
        {
            Database = "postgres",
            Pooling = false
        };
        var databaseName = $"yuktira_wave1_{Guid.NewGuid():N}";
        var roleName = $"rls_{Guid.NewGuid():N}"[..20];
        const string rolePassword = "rls_test_pw";

        await using var adminConnection = new NpgsqlConnection(adminBuilder.ConnectionString);
        await adminConnection.OpenAsync();
        await ExecAsync(adminConnection, $"CREATE DATABASE \"{databaseName}\"");

        var dbBuilder = new NpgsqlConnectionStringBuilder(_baseConnection)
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
                .UseNpgsql(dbBuilder.ConnectionString)
                .Options;

            await using var db = new YuktiraDbContext(options);
            var runner = new SqlMigrationRunner(db, configuration, NullLogger<SqlMigrationRunner>.Instance);
            await db.Database.EnsureCreatedAsync(); // fresh-install precondition: EF schema first
            await runner.ApplyPendingMigrationsAsync();
            await runner.ApplyPendingMigrationsAsync(); // idempotent

            var schemas = new[] { "pricing", "costing", "people", "tax", "identity" };
            var schemaList = string.Join(",", schemas.Select(s => $"'{s}'"));

            var tableCount = await ScalarIntAsync(db,
                $"SELECT count(*) FROM pg_tables WHERE schemaname IN ({schemaList})");
            Assert.True(tableCount >= 25, $"Expected at least 25 Wave 1 tables but found {tableCount}.");

            var tablesWithoutPolicy = await ScalarStringsAsync(db, $"""
                SELECT t.schemaname || '.' || t.tablename FROM pg_tables t
                WHERE t.schemaname IN ({schemaList})
                  AND EXISTS (
                      SELECT 1 FROM information_schema.columns c
                      WHERE c.table_schema = t.schemaname AND c.table_name = t.tablename
                        AND c.column_name = 'TenantId')
                  AND NOT EXISTS (
                      SELECT 1 FROM pg_policies p
                      WHERE p.schemaname = t.schemaname AND p.tablename = t.tablename)
                ORDER BY 1
                """);
            Assert.True(tablesWithoutPolicy.Count == 0,
                "Tenant-scoped tables without RLS policy: " + string.Join(", ", tablesWithoutPolicy));

            var tenantScopedTables = await ScalarIntAsync(db, $"""
                SELECT count(*) FROM pg_tables t
                WHERE t.schemaname IN ({schemaList})
                  AND EXISTS (
                      SELECT 1 FROM information_schema.columns c
                      WHERE c.table_schema = t.schemaname AND c.table_name = t.tablename
                        AND c.column_name = 'TenantId')
                """);
            var forced = await ScalarIntAsync(db, $"""
                SELECT count(*) FROM pg_class c
                JOIN pg_namespace n ON n.oid = c.relnamespace
                WHERE n.nspname IN ({schemaList}) AND c.relrowsecurity AND c.relforcerowsecurity
                """);
            Assert.Equal(tenantScopedTables, forced);

            var tenantA = Guid.NewGuid();
            var tenantB = Guid.NewGuid();
            await ExecAsync(db.Database.GetDbConnection(), $"""
                INSERT INTO pricing."ConditionTypes" ("Id","TenantId","Code","Description")
                VALUES (gen_random_uuid(), '{tenantA}', 'TA', 'tenant A'),
                       (gen_random_uuid(), '{tenantB}', 'TB', 'tenant B');
                """);

            await ExecAsync(adminConnection, $"CREATE ROLE \"{roleName}\" LOGIN PASSWORD '{rolePassword}' NOSUPERUSER");
            // Schema/table grants are per-database: run them on the test database, not on "postgres".
            await ExecAsync(db.Database.GetDbConnection(), $"GRANT USAGE ON SCHEMA pricing TO \"{roleName}\"");
            await ExecAsync(db.Database.GetDbConnection(), $"GRANT SELECT ON pricing.\"ConditionTypes\" TO \"{roleName}\"");

            var roleBuilder = new NpgsqlConnectionStringBuilder(dbBuilder.ConnectionString)
            {
                Username = roleName,
                Password = rolePassword,
                Pooling = false
            };
            await using var roleConnection = new NpgsqlConnection(roleBuilder.ConnectionString);
            await roleConnection.OpenAsync();

            var allVisible = await ScalarIntAsync(roleConnection, """
                SELECT count(*) FROM pricing."ConditionTypes" WHERE "Code" IN ('TA','TB')
                """);
            Assert.Equal(2, allVisible);

            // Transaction-local setting resets after commit, so set and read inside one transaction.
            await using (var tx = await roleConnection.BeginTransactionAsync())
            {
                await using var setCmd = roleConnection.CreateCommand();
                setCmd.Transaction = tx;
                setCmd.CommandText = $"SELECT public.set_tenant_context('{tenantA}')";
                await setCmd.ExecuteNonQueryAsync();

                await using var countCmd = roleConnection.CreateCommand();
                countCmd.Transaction = tx;
                countCmd.CommandText = "SELECT count(*) FROM pricing.\"ConditionTypes\" WHERE \"Code\" IN ('TA','TB')";
                var isolated = Convert.ToInt32(await countCmd.ExecuteScalarAsync());
                Assert.Equal(1, isolated);

                await tx.CommitAsync();
            }
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await ExecAsync(adminConnection, $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)");
            await ExecAsync(adminConnection, $"DROP ROLE IF EXISTS \"{roleName}\"");
        }
    }

    [Fact]
    public async Task UpgradeFromPreviousVersionAppliesNewMigrationsWithoutDataLoss()
    {
        if (_baseConnection == null)
            return; // Not configured; harness opted out.

        static bool IsNewerThanPreviousRelease(string name)
            => int.TryParse(name.AsSpan(0, 3), out var number) && number >= 72;

        var adminBuilder = new NpgsqlConnectionStringBuilder(_baseConnection)
        {
            Database = "postgres",
            Pooling = false
        };
        var databaseName = $"yuktira_upgrade_{Guid.NewGuid():N}";
        var sourceDirectory = ResolveScriptsDirectory();
        var stagingDirectory = Path.Combine(Path.GetTempPath(), $"yuktira_scripts_{Guid.NewGuid():N}");
        Directory.CreateDirectory(stagingDirectory);

        await using var adminConnection = new NpgsqlConnection(adminBuilder.ConnectionString);
        await adminConnection.OpenAsync();
        await ExecAsync(adminConnection, $"CREATE DATABASE \"{databaseName}\"");

        var dbBuilder = new NpgsqlConnectionStringBuilder(_baseConnection)
        {
            Database = databaseName,
            Pooling = false
        };

        try
        {
            // Stage everything up to the previous released version (all scripts before 072).
            foreach (var file in Directory.GetFiles(sourceDirectory, "*.sql").OrderBy(f => f, StringComparer.Ordinal))
            {
                var name = Path.GetFileName(file);
                if (IsNewerThanPreviousRelease(name))
                    continue;
                File.Copy(file, Path.Combine(stagingDirectory, name));
            }

            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Database:MigrationsPath"] = stagingDirectory
                })
                .Build();
            var options = new DbContextOptionsBuilder<YuktiraDbContext>()
                .UseNpgsql(dbBuilder.ConnectionString)
                .Options;

            await using var db = new YuktiraDbContext(options);
            var runner = new SqlMigrationRunner(db, configuration, NullLogger<SqlMigrationRunner>.Instance);
            await db.Database.EnsureCreatedAsync(); // fresh-install precondition: EF schema first
            await runner.ApplyPendingMigrationsAsync();

            var tenantId = Guid.NewGuid();
            await ExecAsync(db.Database.GetDbConnection(), $"""
                INSERT INTO pricing."ConditionTypes" ("Id","TenantId","Code","Description")
                VALUES (gen_random_uuid(), '{tenantId}', 'UPG', 'pre-upgrade row');
                """);

            Assert.Equal(1, await ScalarIntAsync(db,
                """SELECT count(*) FROM pricing."ConditionTypes" WHERE "Code" = 'UPG'"""));
            Assert.Equal(0, await ScalarIntAsync(db,
                "SELECT count(*) FROM public.schema_migrations WHERE name = '072_row_level_security'"));
            Assert.Equal(0, await ScalarIntAsync(db,
                "SELECT count(*) FROM public.schema_migrations WHERE name = '073_ksa_einvoice_submissions'"));

            // Roll the new forward migrations into the staged release and re-run.
            foreach (var file in Directory.GetFiles(sourceDirectory, "*.sql").OrderBy(f => f, StringComparer.Ordinal))
            {
                var name = Path.GetFileName(file);
                if (IsNewerThanPreviousRelease(name))
                    File.Copy(file, Path.Combine(stagingDirectory, name));
            }
            await runner.ApplyPendingMigrationsAsync();

            Assert.Equal(1, await ScalarIntAsync(db,
                "SELECT count(*) FROM public.schema_migrations WHERE name = '072_row_level_security'"));
            Assert.Equal(1, await ScalarIntAsync(db,
                "SELECT count(*) FROM public.schema_migrations WHERE name = '073_ksa_einvoice_submissions'"));
            Assert.Equal(1, await ScalarIntAsync(db,
                """SELECT count(*) FROM pricing."ConditionTypes" WHERE "Code" = 'UPG'"""));
            Assert.True(await ScalarIntAsync(db, """
                SELECT count(*) FROM pg_policies
                WHERE schemaname = 'pricing' AND tablename = 'ConditionTypes'
                  AND policyname LIKE 'tenant_isolation_%'
                """) >= 1);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await ExecAsync(adminConnection, $"DROP DATABASE IF EXISTS \"{databaseName}\" WITH (FORCE)");
            try { Directory.Delete(stagingDirectory, true); } catch { /* best effort */ }
        }
    }

    private static async Task ExecAsync(System.Data.Common.DbConnection connection, string sql)
    {
        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<int> ScalarIntAsync(YuktiraDbContext db, string sql)
        => await ScalarIntAsync(db.Database.GetDbConnection(), sql);

    private static async Task<List<string>> ScalarStringsAsync(YuktiraDbContext db, string sql)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var result = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            if (!await reader.IsDBNullAsync(0)) result.Add(reader.GetString(0));
        }
        return result;
    }

    private static async Task<int> ScalarIntAsync(System.Data.Common.DbConnection connection, string sql)
    {
        if (connection.State != System.Data.ConnectionState.Open)
            await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var result = await command.ExecuteScalarAsync();
        return result == null || result is DBNull ? 0 : Convert.ToInt32(result);
    }

    private static string ResolveScriptsDirectory()
    {
        var configured = Environment.GetEnvironmentVariable("YUKTIRA_MIGRATION_SCRIPTS");
        if (!string.IsNullOrWhiteSpace(configured) && Directory.Exists(configured))
            return Path.GetFullPath(configured);

        var candidates = new[]
        {
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "database", "scripts")),
            Path.Combine(Directory.GetCurrentDirectory(), "database", "scripts"),
            Path.Combine(Directory.GetCurrentDirectory(), "YuktiraERP", "database", "scripts")
        };

        return candidates.FirstOrDefault(Directory.Exists)
            ?? throw new DirectoryNotFoundException("Wave 1 PostgreSQL integration tests cannot find database/scripts.");
    }
}
