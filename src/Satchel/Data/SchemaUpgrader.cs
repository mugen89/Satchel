using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Satchel.Data;

/// <summary>
/// Brings an existing database up to the current model without migrations tooling:
/// missing tables are created with exactly the SQL EF would use for a fresh database, and missing
/// columns are added with safe defaults. It is idempotent and cheap, so it runs on every start.
/// </summary>
public static partial class SchemaUpgrader
{
    /// <summary>Returns the SQL statements needed to upgrade (empty when the schema is current).</summary>
    public static List<string> Plan(AppDbContext db, SqliteConnection conn)
    {
        var plan = new List<string>();
        var statements = SplitStatements(db.Database.GenerateCreateScript());
        var tables = Query(conn, "SELECT name FROM sqlite_master WHERE type = 'table';").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var indexes = Query(conn, "SELECT name FROM sqlite_master WHERE type = 'index';").ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var entity in db.Model.GetEntityTypes())
        {
            var table = entity.GetTableName();
            if (table == null) continue;

            if (!tables.Contains(table))
            {
                plan.AddRange(statements.Where(s => TableOf(s) == table));
                continue;
            }

            var columns = Query(conn, $"PRAGMA table_info(\"{table}\");", column: 1).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var store = StoreObjectIdentifier.Table(table, entity.GetSchema());
            foreach (var property in entity.GetProperties())
            {
                var column = property.GetColumnName(store);
                if (column == null || columns.Contains(column)) continue;
                var type = property.GetColumnType(store) ?? "TEXT";
                var sql = $"ALTER TABLE \"{table}\" ADD COLUMN \"{column}\" {type}";
                if (property.IsColumnNullable(store) == false) sql += " NOT NULL DEFAULT " + DefaultLiteral(property, type);
                plan.Add(sql + ";");
            }

            // Indexes added to existing tables later on.
            foreach (var s in statements)
            {
                var m = IndexRegex().Match(s);
                if (m.Success && m.Groups[3].Value == table && !indexes.Contains(m.Groups[2].Value)) plan.Add(s);
            }
        }
        return plan;
    }

    private static string DefaultLiteral(IProperty property, string type)
    {
        var clr = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        if (clr == typeof(DateTime)) return "'0001-01-01 00:00:00'";
        return type.ToUpperInvariant() switch
        {
            "INTEGER" => "0",
            "REAL" => "0.0",
            "BLOB" => "X''",
            _ => "''"
        };
    }

    private static string? TableOf(string statement)
    {
        var t = TableRegex().Match(statement);
        if (t.Success) return t.Groups[1].Value;
        var i = IndexRegex().Match(statement);
        return i.Success ? i.Groups[3].Value : null;
    }

    private static List<string> SplitStatements(string script) =>
        StatementSplit().Split(script)
            .Select(s => s.Trim())
            .Where(s => s.StartsWith("CREATE", StringComparison.OrdinalIgnoreCase))
            .Select(s => s + ";")
            .ToList();

    private static IEnumerable<string> Query(SqliteConnection conn, string sql, int column = 0)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        using var reader = cmd.ExecuteReader();
        var result = new List<string>();
        while (reader.Read()) result.Add(reader.GetString(column));
        return result;
    }

    [GeneratedRegex(@";\s*(?:\r?\n|$)")]
    private static partial Regex StatementSplit();

    [GeneratedRegex(@"^CREATE TABLE ""([^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex TableRegex();

    [GeneratedRegex(@"^CREATE (UNIQUE )?INDEX ""([^""]+)"" ON ""([^""]+)""", RegexOptions.IgnoreCase)]
    private static partial Regex IndexRegex();
}
