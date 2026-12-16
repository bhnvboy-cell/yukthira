using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using YuktiraERP.Infrastructure.Data.Entities;

namespace YuktiraERP.Infrastructure.Data;

public interface ISqlMigrationRunner
{
    Task ApplyPendingMigrationsAsync(CancellationToken cancellationToken = default);
}

public sealed class SqlMigrationRunner : ISqlMigrationRunner
{
    private const long AdvisoryLockKey = 713052440001L;
    private const string LedgerTable = "public.schema_migrations";

    private static readonly string[] CoreSchemaTables =
    [
        "yuktira_core.tenants",
        "yuktira_core.users",
        "yuktira_mm.material_masters",
        "yuktira_sd.customer_masters",
        "yuktira_sd.sales_orders",
        "yuktira_fi.fi_documents"
    ];

    private readonly YuktiraDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly ILogger<SqlMigrationRunner> _logger;

    public SqlMigrationRunner(
        YuktiraDbContext db,
        IConfiguration configuration,
        ILogger<SqlMigrationRunner> logger)
    {
        _db = db;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task ApplyPendingMigrationsAsync(CancellationToken cancellationToken = default)
    {
        if (!string.Equals(
                _db.Database.ProviderName,
                "Npgsql.EntityFrameworkCore.PostgreSQL",
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException("SQL migrations require the PostgreSQL provider.");
        }

        var scriptsDirectory = ResolveScriptsDirectory();
        var files = Directory.GetFiles(scriptsDirectory, "*.sql")
            .OrderBy(Path.GetFileName, StringComparer.Ordinal)
            .ToArray();

        if (files.Length == 0)
        {
            throw new InvalidOperationException($"No SQL migrations were found in '{scriptsDirectory}'.");
        }

        var connection = _db.Database.GetDbConnection();
        var closeConnectionWhenDone = connection.State != ConnectionState.Open;
        await _db.Database.OpenConnectionAsync(cancellationToken);

        var lockAcquired = false;
        try
        {
            await ExecuteScalarAsync(
                connection,
                null,
                "SELECT pg_advisory_lock(@lock_key)",
                cancellationToken,
                ("lock_key", AdvisoryLockKey));
            lockAcquired = true;

            await ExecuteNonQueryAsync(
                connection,
                null,
                """
                CREATE SCHEMA IF NOT EXISTS public;
                CREATE TABLE IF NOT EXISTS public.schema_migrations (
                    name text PRIMARY KEY,
                    sha256 char(64) NULL,
                    applied_at_utc timestamptz NOT NULL DEFAULT now(),
                    duration_ms bigint NOT NULL DEFAULT 0,
                    app_version text NOT NULL DEFAULT '',
                    legacy boolean NOT NULL DEFAULT false
                );
                ALTER TABLE public.schema_migrations
                    ADD COLUMN IF NOT EXISTS duration_ms bigint NOT NULL DEFAULT 0;
                ALTER TABLE public.schema_migrations
                    ADD COLUMN IF NOT EXISTS app_version text NOT NULL DEFAULT '';
                ALTER TABLE public.schema_migrations
                    ADD COLUMN IF NOT EXISTS legacy boolean NOT NULL DEFAULT false;
                """,
                cancellationToken);

            var legacyTable = GetLegacyMigrationTable();
            await EnsureLegacyHistoryTableAsync(connection, legacyTable, cancellationToken);
            await ImportLegacyHistoryAsync(connection, legacyTable, cancellationToken);
            await RecordExistingCoreSchemaAsync(connection, cancellationToken);
            var applied = await ReadMigrationLedgerAsync(connection, cancellationToken);

            foreach (var file in files)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var name = Path.GetFileNameWithoutExtension(file);
                var bytes = await File.ReadAllBytesAsync(file, cancellationToken);
                var sql = await File.ReadAllTextAsync(file, cancellationToken);
                if (string.IsNullOrWhiteSpace(sql))
                {
                    throw new InvalidDataException($"Migration '{name}' is empty.");
                }

                var checksum = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
                if (applied.TryGetValue(name, out var existing))
                {
                    if (!existing.Legacy &&
                        !string.Equals(existing.Sha256, checksum, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException(
                            $"Applied migration '{name}' has changed. Add a new forward migration instead.");
                    }

                    continue;
                }

                var isLegacySuperseded =
                    string.Compare(name[..Math.Min(3, name.Length)], "021", StringComparison.Ordinal) <= 0 ||
                    name == "055_phase1_performance_partitioning";
                try
                {
                    await ApplyMigrationAsync(connection, name, sql, checksum, cancellationToken);
                    applied.Add(name, new MigrationRecord(checksum, false));
                    _logger.LogInformation("Applied SQL migration {MigrationName} ({Sha256})", name, checksum);
                }
                catch (Exception ex) when (isLegacySuperseded)
                {
                    _logger.LogWarning(ex, "Skipping legacy superseded SQL migration {MigrationName}", name);
                }
            }
        }
        finally
        {
            try
            {
                if (lockAcquired)
                {
                    var unlocked = await ExecuteScalarAsync(
                        connection,
                        null,
                        "SELECT pg_advisory_unlock(@lock_key)",
                        CancellationToken.None,
                        ("lock_key", AdvisoryLockKey));

                    if (unlocked is not true)
                    {
                        throw new InvalidOperationException("The PostgreSQL migration advisory lock was not released.");
                    }
                }
            }
            finally
            {
                if (closeConnectionWhenDone)
                {
                    await _db.Database.CloseConnectionAsync();
                }
            }
        }
    }

    private async Task ApplyMigrationAsync(
        DbConnection connection,
        string name,
        string sql,
        string checksum,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var applicationVersion = _configuration["Application:Version"]
            ?? Assembly.GetEntryAssembly()?.GetName().Version?.ToString()
            ?? throw new InvalidOperationException("Set Application:Version to identify migration execution.");

        if (RequiresNonTransactionalExecution(sql))
        {
            await ApplyNonTransactionalMigrationAsync(connection, name, sql, checksum, applicationVersion, stopwatch, cancellationToken);
            return;
        }

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var dbTransaction = transaction.GetDbTransaction();

        try
        {
            await ExecuteNonQueryAsync(connection, dbTransaction, sql, cancellationToken);
            await ExecuteNonQueryAsync(
                connection,
                dbTransaction,
                "SET search_path TO public",
                cancellationToken);
            await ExecuteNonQueryAsync(
                connection,
                dbTransaction,
                """
                INSERT INTO public.schema_migrations
                    (name, sha256, duration_ms, app_version, legacy)
                VALUES (@name, @sha256, @duration_ms, @app_version, false)
                """,
                cancellationToken,
                ("name", name),
                ("sha256", checksum),
                ("duration_ms", stopwatch.ElapsedMilliseconds),
                ("app_version", applicationVersion));
            await InsertLegacyMigrationRecordAsync(
                connection,
                dbTransaction,
                GetLegacyMigrationTable(),
                name,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (Exception rollbackException)
            {
                _logger.LogCritical(
                    rollbackException,
                    "Rollback failed for SQL migration {MigrationName}",
                    name);
            }

            _logger.LogError(
                exception,
                "SQL migration {MigrationName} failed and was rolled back; application startup must stop",
                name);
            throw new InvalidOperationException(
                $"SQL migration '{name}' failed. Startup was aborted; no later migrations were run.",
                exception);
        }
    }

    /// <summary>
    /// Detects migrations that must run outside a PostgreSQL transaction block (such as
    /// <c>CREATE [UNIQUE] INDEX CONCURRENTLY</c> or scripts marked with <c>-- migration: non-transactional</c>).
    /// </summary>
    public static bool RequiresNonTransactionalExecution(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql)) return false;
        if (sql.Contains("-- migration: non-transactional", StringComparison.OrdinalIgnoreCase))
            return true;

        var normalized = System.Text.RegularExpressions.Regex.Replace(sql, @"\s+", " ");
        return normalized.Contains("CREATE INDEX CONCURRENTLY", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("CREATE UNIQUE INDEX CONCURRENTLY", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("DROP INDEX CONCURRENTLY", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Splits a non-transactional SQL migration into individual executable statements while respecting
    /// single-quoted literals and line comments.
    /// </summary>
    public static IReadOnlyList<string> SplitStatements(string sql)
    {
        var statements = new List<string>();
        var current = new System.Text.StringBuilder();
        var inSingleQuote = false;
        var inLineComment = false;

        for (var i = 0; i < sql.Length; i++)
        {
            var c = sql[i];
            var next = i + 1 < sql.Length ? sql[i + 1] : '\0';

            if (inLineComment)
            {
                current.Append(c);
                if (c == '\n') inLineComment = false;
                continue;
            }

            if (!inSingleQuote && c == '-' && next == '-')
            {
                inLineComment = true;
                current.Append(c);
                continue;
            }

            if (c == '\'')
            {
                inSingleQuote = !inSingleQuote;
                current.Append(c);
                continue;
            }

            if (!inSingleQuote && c == ';')
            {
                var stmt = current.ToString().Trim();
                if (!string.IsNullOrWhiteSpace(stmt))
                    statements.Add(stmt);
                current.Clear();
                continue;
            }

            current.Append(c);
        }

        var tail = current.ToString().Trim();
        if (!string.IsNullOrWhiteSpace(tail))
            statements.Add(tail);

        return statements;
    }

    private async Task ApplyNonTransactionalMigrationAsync(
        DbConnection connection,
        string name,
        string sql,
        string checksum,
        string applicationVersion,
        Stopwatch stopwatch,
        CancellationToken cancellationToken)
    {
        try
        {
            foreach (var statement in SplitStatements(sql))
            {
                await ExecuteNonQueryAsync(connection, null, statement, cancellationToken);
            }

            await ExecuteNonQueryAsync(connection, null, "SET search_path TO public", cancellationToken);
            await ExecuteNonQueryAsync(
                connection,
                null,
                """
                INSERT INTO public.schema_migrations
                    (name, sha256, duration_ms, app_version, legacy)
                VALUES (@name, @sha256, @duration_ms, @app_version, false)
                """,
                cancellationToken,
                ("name", name),
                ("sha256", checksum),
                ("duration_ms", stopwatch.ElapsedMilliseconds),
                ("app_version", applicationVersion));
            await InsertLegacyMigrationRecordAsync(
                connection,
                null,
                GetLegacyMigrationTable(),
                name,
                cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Non-transactional SQL migration {MigrationName} failed; ledger was not updated so the migration can be safely resumed after remediation",
                name);
            throw new InvalidOperationException(
                $"Non-transactional SQL migration '{name}' failed and was not recorded as applied; fix and re-run to resume.",
                exception);
        }
    }

    private async Task ImportLegacyHistoryAsync(
        DbConnection connection,
        LegacyMigrationTable legacyTable,
        CancellationToken cancellationToken)
    {
        if (await RelationExistsAsync(connection, legacyTable.RelationName, cancellationToken))
        {
            await ImportNamesAsync(
                connection,
                $"SELECT {legacyTable.NameColumn} FROM {legacyTable.QualifiedName}",
                legacyTable,
                cancellationToken);
        }

        const string legacySqlMigrations = "yuktira_core.migrations";
        if (await RelationExistsAsync(connection, legacySqlMigrations, cancellationToken))
        {
            await ImportNamesAsync(
                connection,
                "SELECT name FROM yuktira_core.migrations",
                legacyTable,
                cancellationToken);
        }
    }

    private async Task EnsureLegacyHistoryTableAsync(
        DbConnection connection,
        LegacyMigrationTable table,
        CancellationToken cancellationToken)
    {
        await ExecuteNonQueryAsync(
            connection,
            null,
            $"""
            CREATE SCHEMA IF NOT EXISTS {QuoteIdentifier(table.Schema)};
            CREATE TABLE IF NOT EXISTS {table.QualifiedName} (
                {table.IdColumn} uuid PRIMARY KEY,
                {table.CreatedAtColumn} timestamptz NOT NULL DEFAULT now(),
                {table.UpdatedAtColumn} timestamptz NULL,
                {table.NameColumn} text NOT NULL,
                {table.AppliedAtColumn} timestamptz NOT NULL DEFAULT now()
            )
            """,
            cancellationToken);
    }

    private async Task ImportNamesAsync(
        DbConnection connection,
        string selectSql,
        LegacyMigrationTable legacyTable,
        CancellationToken cancellationToken)
    {
        await using var command = CreateCommand(connection, null, selectSql);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var names = new List<string>();
        while (await reader.ReadAsync(cancellationToken))
        {
            if (!reader.IsDBNull(0))
            {
                names.Add(reader.GetString(0));
            }
        }

        await reader.DisposeAsync();
        foreach (var name in names.Distinct(StringComparer.Ordinal))
        {
            await ExecuteNonQueryAsync(
                connection,
                null,
                $"""
                INSERT INTO {LedgerTable} (name, sha256, legacy)
                VALUES (@name, NULL, true)
                ON CONFLICT (name) DO NOTHING
                """,
                cancellationToken,
                ("name", name));
            await InsertLegacyMigrationRecordAsync(
                connection,
                null,
                legacyTable,
                name,
                cancellationToken);
        }
    }

    private async Task RecordExistingCoreSchemaAsync(
        DbConnection connection,
        CancellationToken cancellationToken)
    {
        var existingCount = 0;
        foreach (var table in CoreSchemaTables)
        {
            if (await RelationExistsAsync(connection, table, cancellationToken))
            {
                existingCount++;
            }
        }

        if (existingCount == 0)
        {
            return;
        }

        if (existingCount != CoreSchemaTables.Length)
        {
            throw new InvalidOperationException(
                "A partial legacy core schema was found. Refusing to replay the non-idempotent core migration; reconcile the schema before startup.");
        }

        await ExecuteNonQueryAsync(
            connection,
            null,
            $"""
            INSERT INTO {LedgerTable} (name, sha256, legacy)
            VALUES (@name, NULL, true)
            ON CONFLICT (name) DO NOTHING
            """,
            cancellationToken,
            ("name", "001_core_schema"));
        await InsertLegacyMigrationRecordAsync(
            connection,
            null,
            GetLegacyMigrationTable(),
            "001_core_schema",
            cancellationToken);
    }

    private async Task InsertLegacyMigrationRecordAsync(
        DbConnection connection,
        DbTransaction? transaction,
        LegacyMigrationTable table,
        string name,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        await ExecuteNonQueryAsync(
            connection,
            transaction,
            $"""
            INSERT INTO {table.QualifiedName}
                ({table.IdColumn}, {table.CreatedAtColumn}, {table.UpdatedAtColumn}, {table.NameColumn}, {table.AppliedAtColumn})
            SELECT @id, @created_at, @updated_at, @name, @applied_at
            WHERE NOT EXISTS (
                SELECT 1 FROM {table.QualifiedName} WHERE {table.NameColumn} = @name
            )
            """,
            cancellationToken,
            ("id", Guid.NewGuid()),
            ("created_at", now),
            ("updated_at", null),
            ("name", name),
            ("applied_at", now));
    }

    private LegacyMigrationTable GetLegacyMigrationTable()
    {
        var entityType = _db.Model.FindEntityType(typeof(MigrationEntity))
            ?? throw new InvalidOperationException("MigrationEntity is missing from the EF model.");
        var tableName = entityType.GetTableName()
            ?? throw new InvalidOperationException("MigrationEntity has no relational table mapping.");
        var schema = entityType.GetSchema() ?? "public";
        var storeObject = StoreObjectIdentifier.Table(tableName, schema);

        string GetColumnName(string propertyName) =>
            QuoteIdentifier(entityType.FindProperty(propertyName)?.GetColumnName(storeObject)
                ?? entityType.FindProperty(propertyName)?.GetColumnName()
                ?? propertyName);

        return new LegacyMigrationTable(
            schema,
            tableName,
            GetColumnName(nameof(MigrationEntity.Id)),
            GetColumnName(nameof(MigrationEntity.CreatedAt)),
            GetColumnName(nameof(MigrationEntity.UpdatedAt)),
            GetColumnName(nameof(MigrationEntity.Name)),
            GetColumnName(nameof(MigrationEntity.AppliedAt)));
    }

    private async Task<Dictionary<string, MigrationRecord>> ReadMigrationLedgerAsync(
        DbConnection connection,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, MigrationRecord>(StringComparer.Ordinal);
        await using var command = CreateCommand(
            connection,
            null,
            $"SELECT name, sha256, legacy FROM {LedgerTable}");
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            var sha256 = reader.IsDBNull(1) ? null : reader.GetString(1).Trim();
            result.Add(reader.GetString(0), new MigrationRecord(sha256, reader.GetBoolean(2) || sha256 is null));
        }

        return result;
    }

    private async Task<bool> RelationExistsAsync(
        DbConnection connection,
        string relationName,
        CancellationToken cancellationToken)
    {
        var result = await ExecuteScalarAsync(
            connection,
            null,
            "SELECT to_regclass(@relation_name) IS NOT NULL",
            cancellationToken,
            ("relation_name", relationName));
        return result is true;
    }

    private string ResolveScriptsDirectory()
    {
        var configuredPath = _configuration["Database:MigrationsPath"];
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            var fullPath = Path.GetFullPath(configuredPath);
            if (!Directory.Exists(fullPath))
            {
                throw new DirectoryNotFoundException(
                    $"Configured SQL migration path does not exist: '{fullPath}'.");
            }

            return fullPath;
        }

        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "database", "scripts"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "database", "scripts")),
            Path.Combine(Directory.GetCurrentDirectory(), "database", "scripts"),
            Path.Combine(Directory.GetCurrentDirectory(), "YuktiraERP", "database", "scripts")
        };

        return candidates.FirstOrDefault(Directory.Exists)
            ?? throw new DirectoryNotFoundException(
                "SQL migration scripts were not found. Set Database:MigrationsPath or package database/scripts with the application.");
    }

    private static async Task ExecuteNonQueryAsync(
        DbConnection connection,
        DbTransaction? transaction,
        string sql,
        CancellationToken cancellationToken,
        params (string Name, object? Value)[] parameters)
    {
        await using var command = CreateCommand(connection, transaction, sql, parameters);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<object?> ExecuteScalarAsync(
        DbConnection connection,
        DbTransaction? transaction,
        string sql,
        CancellationToken cancellationToken,
        params (string Name, object? Value)[] parameters)
    {
        await using var command = CreateCommand(connection, transaction, sql, parameters);
        return await command.ExecuteScalarAsync(cancellationToken);
    }

    private static DbCommand CreateCommand(
        DbConnection connection,
        DbTransaction? transaction,
        string sql,
        params (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;

        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }

        return command;
    }

    private static string QuoteIdentifier(string value) => $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    private sealed record MigrationRecord(string? Sha256, bool Legacy);

    private sealed record LegacyMigrationTable(
        string Schema,
        string Table,
        string IdColumn,
        string CreatedAtColumn,
        string UpdatedAtColumn,
        string NameColumn,
        string AppliedAtColumn)
    {
        public string QualifiedName => $"{QuoteIdentifier(Schema)}.{QuoteIdentifier(Table)}";
        public string RelationName => QualifiedName;
    }
}
