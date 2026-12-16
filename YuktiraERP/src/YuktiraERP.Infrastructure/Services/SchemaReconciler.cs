using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;
using YuktiraERP.Infrastructure.Data;

namespace YuktiraERP.Infrastructure.Services;

public class SchemaReconciler : ISchemaReconciler
{
    private readonly YuktiraDbContext _db;

    public SchemaReconciler(YuktiraDbContext db)
    {
        _db = db;
    }

    public async Task<SchemaReconcileResult> ReconcileAsync(CancellationToken ct = default)
    {
        var added = new List<string>();
        var missingTables = new List<string>();
        var createdTables = new List<string>();
        var failures = new List<string>();
        var loosened = 0;
        var defaultsApplied = 0;
        if (!_db.Database.IsRelational() ||
            !(_db.Database.ProviderName ?? "").Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
        {
            return new SchemaReconcileResult(0, 0, added, missingTables, 0, 0);
        }

        var connection = _db.Database.GetDbConnection();
        var closeWhenDone = connection.State != System.Data.ConnectionState.Open;
        await _db.Database.OpenConnectionAsync(ct);
        int tablesChecked = 0;

        try
        {
            // Pass 1: find missing tables.
            foreach (var entityType in _db.Model.GetEntityTypes())
            {
                var table = entityType.GetTableName();
                var schema = entityType.GetSchema();
                if (table == null || schema == null) continue;

                tablesChecked++;
                if (!await TableExistsAsync(connection, schema, table, ct))
                    missingTables.Add($"{schema}.{table}");
            }

            // Pass 2: create the missing tables from the EF model (dependency-safe order).
            if (missingTables.Count > 0)
                createdTables = await CreateMissingTablesAsync(connection, missingTables, ct, failures);

            // Pass 3: align columns, defaults and nullability on every table that exists.
            missingTables = new List<string>();
            foreach (var entityType in _db.Model.GetEntityTypes())
            {
                var table = entityType.GetTableName();
                var schema = entityType.GetSchema();
                if (table == null || schema == null) continue;

                if (!await TableExistsAsync(connection, schema, table, ct))
                {
                    missingTables.Add($"{schema}.{table}");
                    continue;
                }

                var existing = await GetColumnsAsync(connection, schema, table, ct);
                foreach (var property in entityType.GetProperties())
                {
                    var column = property.GetColumnName();
                    if (existing.TryGetValue(column, out var dbColumn))
                    {
                        // Model allows nulls but the column is NOT NULL: loosen safely.
                        if (property.IsNullable && !dbColumn.IsNullable)
                        {
                            await ExecuteAsync(connection,
                                $"ALTER TABLE {Quote(schema)}.{Quote(table)} ALTER COLUMN {Quote(column)} DROP NOT NULL", ct);
                            loosened++;
                        }

                        // Model declares a default but the column has none: apply it, because
                        // EF omits such columns on insert and expects the database to supply it.
                        var modelDefault = AdaptDefaultToColumnType(ModelDefaultSql(property), dbColumn.DataType);
                        if (modelDefault != null && dbColumn.Default == null)
                        {
                            await ExecuteAsync(connection,
                                $"ALTER TABLE {Quote(schema)}.{Quote(table)} ALTER COLUMN {Quote(column)} SET DEFAULT {modelDefault}", ct);
                            defaultsApplied++;
                        }
                        continue;
                    }

                    var type = property.GetColumnType();
                    var sql = $"ALTER TABLE {Quote(schema)}.{Quote(table)} ADD COLUMN IF NOT EXISTS {Quote(column)} {type}";

                    if (!property.IsNullable)
                    {
                        var defaultValue = AdaptDefaultToColumnType(DefaultFor(property.ClrType), type);
                        if (defaultValue != null) sql += $" DEFAULT {defaultValue}";
                        if (defaultValue != null) sql += " NOT NULL";
                    }

                    await ExecuteAsync(connection, sql, ct);
                    added.Add($"{schema}.{table}.{column}");
                }
            }
        }
        finally
        {
            if (closeWhenDone) await _db.Database.CloseConnectionAsync();
        }

        return new SchemaReconcileResult(tablesChecked, added.Count, added, missingTables, loosened, defaultsApplied, createdTables, failures);
    }

    /// <summary>
    /// Creates only the missing tables from the EF create script, in script
    /// order, with their indexes and deferred constraints. Schemas are created
    /// on demand and failures never abort startup.
    /// </summary>
    private async Task<List<string>> CreateMissingTablesAsync(DbConnection connection,
        List<string> missingTables, CancellationToken ct, List<string> failures)
    {
        var created = new List<string>();
        var createdSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var missing = new HashSet<string>(missingTables, StringComparer.OrdinalIgnoreCase);
        var deferredAlters = new List<string>();
        var deferredForeignKeys = new List<string>();

        var script = _db.Database.GenerateCreateScript();
        foreach (var raw in SqlMigrationRunner.SplitStatements(script))
        {
            var statement = raw.Trim();
            if (statement.Length == 0) continue;

            if (TryParseQualified(statement, "CREATE TABLE", out var schema, out var table))
            {
                var key = $"{schema}.{table}";
                if (!missing.Contains(key)) continue;

                await ExecuteAsync(connection, $"CREATE SCHEMA IF NOT EXISTS {Quote(schema)}", ct);
                var (stripped, foreignKeys) = StripInlineForeignKeys(statement, schema, table);
                if (await TryExecuteAsync(connection, stripped, ct, failures))
                {
                    created.Add(key);
                    createdSet.Add(key);
                    deferredForeignKeys.AddRange(foreignKeys);
                }
                continue;
            }

            if (statement.StartsWith("CREATE", StringComparison.OrdinalIgnoreCase) &&
                statement.Contains("INDEX", StringComparison.OrdinalIgnoreCase))
            {
                if (TryParseIndexTarget(statement, out var indexSchema, out var indexTable) &&
                    createdSet.Contains($"{indexSchema}.{indexTable}"))
                {
                    await TryExecuteAsync(connection, statement, ct, failures);
                }
                continue;
            }

            if (TryParseQualified(statement, "ALTER TABLE", out var alterSchema, out var alterTable))
            {
                if (createdSet.Contains($"{alterSchema}.{alterTable}"))
                    deferredAlters.Add(statement);
                continue;
            }

            if (statement.StartsWith("CREATE SEQUENCE", StringComparison.OrdinalIgnoreCase))
            {
                var safe = Regex.Replace(statement, "^CREATE SEQUENCE", "CREATE SEQUENCE IF NOT EXISTS",
                    RegexOptions.IgnoreCase);
                await TryExecuteAsync(connection, safe, ct, failures);
            }
        }

        // Foreign keys and other constraints after every table exists.
        foreach (var alter in deferredAlters.Concat(deferredForeignKeys))
            await TryExecuteAsync(connection, alter, ct, failures);

        return created;
    }

    /// <summary>
    /// Removes inline FOREIGN KEY clauses (returned as ALTER TABLE statements) so a
    /// table can be created before the tables it references.
    /// </summary>
    private static (string Sql, List<string> ForeignKeys) StripInlineForeignKeys(string createTable,
        string schema, string table)
    {
        var foreignKeys = new List<string>();
        const string pattern =
            @",?\s*CONSTRAINT\s+""(?<name>[^""]+)""\s+FOREIGN KEY\s*\((?<cols>[^)]+)\)\s+REFERENCES\s+""(?<rschema>[^""]+)""\s*\.\s*""(?<rtable>[^""]+)""\s*\((?<rcols>[^)]+)\)(?<tail>\s+ON DELETE\s+[A-Za-z ]+)?";

        var stripped = Regex.Replace(createTable, pattern, match =>
        {
            foreignKeys.Add(
                $"ALTER TABLE \"{schema}\".\"{table}\" ADD CONSTRAINT \"{match.Groups["name"].Value}\" " +
                $"FOREIGN KEY ({match.Groups["cols"].Value}) REFERENCES \"{match.Groups["rschema"].Value}\".\"{match.Groups["rtable"].Value}\" " +
                $"({match.Groups["rcols"].Value}){match.Groups["tail"].Value};");
            return "";
        }, RegexOptions.IgnoreCase);

        return (stripped, foreignKeys);
    }

    private static bool TryParseQualified(string statement, string keyword, out string schema, out string table)
    {
        schema = table = "";
        if (!statement.StartsWith(keyword, StringComparison.OrdinalIgnoreCase)) return false;
        var match = Regex.Match(statement[keyword.Length..],
            "\\s*\"?([A-Za-z_][A-Za-z0-9_]*)\"?\\s*\\.\\s*\"?([A-Za-z_][A-Za-z0-9_]*)\"?");
        if (!match.Success) return false;
        schema = match.Groups[1].Value;
        table = match.Groups[2].Value;
        return true;
    }

    private static bool TryParseIndexTarget(string statement, out string schema, out string table)
    {
        schema = table = "";
        var match = Regex.Match(statement, "\\bON\\s+\"?([A-Za-z_][A-Za-z0-9_]*)\"?\\s*\\.\\s*\"?([A-Za-z_][A-Za-z0-9_]*)\"?");
        if (!match.Success) return false;
        schema = match.Groups[1].Value;
        table = match.Groups[2].Value;
        return true;
    }

    private static async Task<bool> TryExecuteAsync(DbConnection connection, string sql, CancellationToken ct,
        List<string>? failures = null)
    {
        try
        {
            await ExecuteAsync(connection, sql, ct);
            return true;
        }
        catch (Exception ex)
        {
            // Reconciliation is best-effort; uncreated objects stay reported as missing.
            failures?.Add($"{(sql.Length > 90 ? sql[..90] : sql).Replace('\n', ' ')} -> {ex.Message}");
            return false;
        }
    }

    private static string? ModelDefaultSql(Microsoft.EntityFrameworkCore.Metadata.IReadOnlyProperty property)
    {
        var sql = property.GetDefaultValueSql();
        if (sql != null) return sql;

        var value = property.FindAnnotation(
            Microsoft.EntityFrameworkCore.Metadata.RelationalAnnotationNames.DefaultValue)?.Value;
        if (value == null) return null;
        return value switch
        {
            string s => $"'{s.Replace("'", "''")}'",
            bool b => b ? "true" : "false",
            _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)
        };
    }

    /// <summary>
    /// JSON columns reject plain scalar defaults; an empty string becomes an
    /// empty JSON object. Other scalar/JSON combinations are skipped.
    /// </summary>
    private static string? AdaptDefaultToColumnType(string? sql, string? columnType)
    {
        if (sql == null) return null;
        var type = columnType ?? "";
        var isJson = type.Contains("json", StringComparison.OrdinalIgnoreCase);
        if (!isJson) return sql;

        return sql == "''" ? (type.Contains("jsonb", StringComparison.OrdinalIgnoreCase) ? "'{}'::jsonb" : "'{}'::json") : null;
    }

    private static string? DefaultFor(Type type)
    {
        if (type == typeof(string)) return "''";
        if (type == typeof(decimal)) return "0";
        if (type == typeof(int)) return "0";
        if (type == typeof(long)) return "0";
        if (type == typeof(bool)) return "false";
        if (type == typeof(DateTime)) return "CURRENT_TIMESTAMP";
        if (type == typeof(Guid)) return "'00000000-0000-0000-0000-000000000000'";
        return null;
    }

    private static async Task<bool> TableExistsAsync(DbConnection connection, string schema, string table, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT to_regclass(@name) IS NOT NULL";
        var p = cmd.CreateParameter();
        p.ParameterName = "name";
        p.Value = $"{Quote(schema)}.{Quote(table)}";
        cmd.Parameters.Add(p);
        return (await cmd.ExecuteScalarAsync(ct)) is true;
    }

    private static async Task<Dictionary<string, (bool IsNullable, string? Default, string DataType)>> GetColumnsAsync(DbConnection connection, string schema, string table, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT column_name, is_nullable, column_default, data_type FROM information_schema.columns WHERE table_schema = @s AND table_name = @t";
        var ps = cmd.CreateParameter(); ps.ParameterName = "s"; ps.Value = schema; cmd.Parameters.Add(ps);
        var pt = cmd.CreateParameter(); pt.ParameterName = "t"; pt.Value = table; cmd.Parameters.Add(pt);

        var columns = new Dictionary<string, (bool, string?, string)>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            columns[reader.GetString(0)] = (
                string.Equals(reader.GetString(1), "YES", StringComparison.OrdinalIgnoreCase),
                await reader.IsDBNullAsync(2) ? null : reader.GetString(2),
                await reader.IsDBNullAsync(3) ? "" : reader.GetString(3));
        return columns;
    }

    private static async Task ExecuteAsync(DbConnection connection, string sql, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static string Quote(string identifier) => $"\"{identifier.Replace("\"", "\"\"")}\"";
}
