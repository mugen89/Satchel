using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Satchel.Data;

/// <summary>
/// 2.0.0: "Recently deleted". While a delete runs (<see cref="DataStore.BinAsync"/>), temporary triggers note every row it
/// deletes, changes or adds — what goes with it (cascades) and the links set to nothing included — value by value as it is
/// stored: encrypted values stay encrypted, pictures stay bytes, numbers stay exact. The notes are kept in BinCells under a
/// <see cref="Models.BinEntry"/> with SQL alone, so nothing big passes through memory. Putting it back undoes them in reverse:
/// deleted rows come back with their own ids (an id is never handed out twice: the tables are AUTOINCREMENT, so nothing
/// else has taken it), rows the delete added go, and changed values go back — each only where nothing changed it since.
/// The triggers live only while the delete runs, in its transaction: nothing else is slowed or seen by them.
/// </summary>
internal static class Bin
{
    /// <summary>How long deleted things are kept.</summary>
    public const int Days = 30;

    /// <summary>Not noted: the bin itself, settings and secrets (a delete never takes those back), SQLite's own.</summary>
    private static readonly HashSet<string> Skipped = new(StringComparer.OrdinalIgnoreCase)
    {
        "BinEntries", "BinCells", "KeyValues", "SecureValues", "__EFMigrationsHistory"
    };

    private sealed record Table(string Name, string[] Columns, string[] Keys);

    private sealed record Schema(long Version, Dictionary<string, Table> Tables, List<string> Arm, string Disarm);

    private static readonly object Gate = new();
    private static Schema? _schema;

    private const string Cells = """
        CREATE TABLE IF NOT EXISTS "BinCells" (
            "EntryId" INTEGER NOT NULL CONSTRAINT "FK_BinCells_BinEntries_EntryId" REFERENCES "BinEntries" ("Id") ON DELETE CASCADE,
            "Seq" INTEGER NOT NULL,
            "Tbl" TEXT NOT NULL,
            "Op" TEXT NOT NULL,
            "Col" TEXT NOT NULL,
            "Old",
            "New");
        CREATE INDEX IF NOT EXISTS "IX_BinCells_EntryId_Seq" ON "BinCells" ("EntryId", "Seq");
        """;

    // ----- noting what a delete does -----

    /// <summary>The triggers go on (in the delete's transaction).</summary>
    public static void Arm(SqliteConnection c, SqliteTransaction tx)
    {
        Exec(c, tx, Cells);
        var schema = SchemaOf(c, tx);
        foreach (var part in schema.Arm) Exec(c, tx, part);
    }

    /// <summary>The triggers go again (before the transaction ends, whatever happened).</summary>
    public static void Disarm(SqliteConnection c, SqliteTransaction tx)
    {
        var schema = _schema;
        Exec(c, tx, schema?.Disarm ?? "");
        // in case the database changed under the cache: whatever is left
        foreach (var name in Strings(c, tx, "SELECT name FROM temp.sqlite_master WHERE type = 'trigger' AND name LIKE 'bin\\_%' ESCAPE '\\';"))
            Exec(c, tx, $"DROP TRIGGER IF EXISTS temp.{Q(name)};");
        Exec(c, tx, """DROP TABLE IF EXISTS temp."bin_rows"; DROP TABLE IF EXISTS temp."bin_cells";""");
    }

    /// <summary>What the delete did: rows deleted, changed or added, and about how many bytes they hold.</summary>
    public static (int Rows, int Deleted, long Size) Measure(SqliteConnection c, SqliteTransaction tx)
    {
        int rows = (int)Scalar(c, tx, """SELECT count(*) FROM "bin_rows";""");
        int deleted = (int)Scalar(c, tx, """SELECT count(*) FROM "bin_rows" WHERE "Op" = 'D';""");
        long size = Scalar(c, tx, """SELECT coalesce(sum(coalesce(length("Old"), 0) + coalesce(length("New"), 0)), 0) FROM "bin_cells";""");
        return (rows, deleted, size);
    }

    /// <summary>The notes are kept under the entry.</summary>
    public static void Keep(SqliteConnection c, SqliteTransaction tx, int entry) => Exec(c, tx, """
        INSERT INTO "BinCells" ("EntryId", "Seq", "Tbl", "Op", "Col", "Old", "New")
        SELECT $entry, r."Seq", r."Tbl", r."Op", x."Col", x."Old", x."New" FROM "bin_rows" r JOIN "bin_cells" x ON x."Seq" = r."Seq";
        """, ("$entry", entry));

    // ----- putting it back -----

    /// <summary>It can't come back as it was: something it belongs to is gone too, or one like it is there already.</summary>
    public sealed class RestoreException(string message, string? missing = null) : Exception(message)
    {
        /// <summary>The table of what it belongs to, when that's gone.</summary>
        public string? Missing { get; } = missing;
    }

    /// <summary>Undoes what was noted, newest first (in the caller's transaction; the entry stays: the caller lets it go). Gives the tables written.</summary>
    public static HashSet<string> Restore(SqliteConnection c, SqliteTransaction tx, int entry, IReadOnlySet<string>? sealedColumns = null)
    {
        Exec(c, tx, Cells);
        var tables = SchemaOf(c, tx).Tables;
        // what a row belongs to may come back after it (it was deleted before it): checked at the end
        Exec(c, tx, "PRAGMA defer_foreign_keys = ON;");
        var touched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // the rows put back, by table: only theirs is checked (older rows missing what they belong to aren't this one's business)
        var added = new Dictionary<string, HashSet<long>>(StringComparer.OrdinalIgnoreCase);
        using (var read = Command(c, tx, """
            SELECT "Seq", "Tbl", "Op", "Col", "Old", "New" FROM "BinCells" WHERE "EntryId" = $entry ORDER BY "Seq" DESC;
            """, ("$entry", entry)))
        using (var r = read.ExecuteReader())
        {
            long seq = -1;
            string table = "", op = "";
            var cells = new List<(string Col, object Old, object New)>();
            while (true)
            {
                bool more = r.Read();
                if (!more || r.GetInt64(0) != seq)
                {
                    if (seq >= 0 && tables.TryGetValue(table, out var t) && Undo(c, tx, t, op, cells, added, sealedColumns))
                        touched.Add(t.Name);
                    if (!more) break;
                    seq = r.GetInt64(0);
                    table = r.GetString(1);
                    op = r.GetString(2);
                    cells.Clear();
                }
                cells.Add((r.GetString(3), r.GetValue(4), r.GetValue(5)));
            }
        }
        // everything that came back belongs to something that's there
        foreach (var (name, rows) in added)
        {
            using var check = Command(c, tx, $"PRAGMA foreign_key_check({Q(name)});");
            using var r = check.ExecuteReader();
            while (r.Read())
                if (!r.IsDBNull(1) && rows.Contains(r.GetInt64(1)))
                    throw new RestoreException("What it belongs to has been deleted since.", r.GetString(2));
        }
        return touched;
    }

    /// <summary>One noted row undone. False when there was nothing to do.</summary>
    private static bool Undo(SqliteConnection c, SqliteTransaction tx, Table t, string op, List<(string Col, object Old, object New)> cells,
        Dictionary<string, HashSet<long>> added, IReadOnlySet<string>? sealedColumns)
    {
        // an encrypted value is sealed afresh at every save: whether it changed since is what it hides
        bool Sealed(string column) => sealedColumns?.Contains(t.Name + "." + column) == true;
        var known = cells.Where(x => t.Columns.Contains(x.Col, StringComparer.OrdinalIgnoreCase)).ToList();
        var keys = new List<(string Col, object Old, object New)>();
        foreach (var k in t.Keys)
        {
            var cell = known.FirstOrDefault(x => x.Col.Equals(k, StringComparison.OrdinalIgnoreCase));
            if (cell.Col == null) return false;
            keys.Add(cell);
        }
        switch (op)
        {
            case "D":
            {
                // a deleted row comes back with its own id — unless it's there already (put back another way)
                using (var find = Command(c, tx, $"SELECT 1 FROM {Q(t.Name)} WHERE {Where(keys, "k")} LIMIT 1;", Args(keys, "k", old: true)))
                    if (find.ExecuteScalar() != null) return false;
                var sql = $"INSERT INTO {Q(t.Name)} ({string.Join(", ", known.Select(x => Q(x.Col)))}) VALUES ({string.Join(", ", known.Select((_, i) => "$v" + i))});";
                try
                {
                    Exec(c, tx, sql, known.Select((x, i) => ("$v" + i, (object?)x.Old)).ToArray());
                }
                catch (SqliteException ex) when (ex.SqliteExtendedErrorCode is 2067 or 1555)
                {
                    throw new RestoreException("One like it is there already.");
                }
                if (!added.TryGetValue(t.Name, out var rows)) added[t.Name] = rows = [];
                rows.Add(Scalar(c, tx, "SELECT last_insert_rowid();"));
                return true;
            }
            case "I":
            {
                // a row the delete added goes, as long as nothing has changed it since
                var plain = known.Where(x => !Sealed(x.Col)).ToList();
                var hidden = known.Where(x => Sealed(x.Col)).ToList();
                if (hidden.Count > 0)
                {
                    using var read = Command(c, tx, $"SELECT {string.Join(", ", hidden.Select(x => Q(x.Col)))} FROM {Q(t.Name)} WHERE {Where(keys, "k")};",
                        Args(keys, "k", old: false));
                    using var r = read.ExecuteReader();
                    if (!r.Read()) return false;
                    for (int i = 0; i < hidden.Count; i++)
                        if (!SameSealed(r.GetValue(i), hidden[i].New)) return false;
                }
                return Exec(c, tx, $"DELETE FROM {Q(t.Name)} WHERE {Where(plain, "n")};", Args(plain, "n", old: false)) > 0;
            }
            case "U":
            {
                // each changed value goes back, where nothing has changed it since
                bool any = false;
                foreach (var x in known)
                {
                    if (t.Keys.Contains(x.Col, StringComparer.OrdinalIgnoreCase) || Same(x.Old, x.New)) continue;
                    if (Sealed(x.Col))
                    {
                        // saved again with the same text: nothing to put back
                        if (SameSealed(x.Old, x.New)) continue;
                        using (var read = Command(c, tx, $"SELECT {Q(x.Col)} FROM {Q(t.Name)} WHERE {Where(keys, "k")};", Args(keys, "k", old: true)))
                        using (var r = read.ExecuteReader())
                            if (!r.Read() || !SameSealed(r.GetValue(0), x.New)) continue;
                        var put = Args(keys, "k", old: true).Append(("$old", x.Old)).ToArray();
                        any |= Exec(c, tx, $"UPDATE {Q(t.Name)} SET {Q(x.Col)} = $old WHERE {Where(keys, "k")};", put) > 0;
                        continue;
                    }
                    var args = Args(keys, "k", old: true).Append(("$old", x.Old)).Append(("$new", x.New)).ToArray();
                    any |= Exec(c, tx, $"UPDATE {Q(t.Name)} SET {Q(x.Col)} = $old WHERE {Where(keys, "k")} AND {Q(x.Col)} IS $new;", args) > 0;
                }
                return any;
            }
        }
        return false;
    }

    /// <summary>An entry and its notes go (put back, deleted for good, or too old).</summary>
    public static void Forget(SqliteConnection c, SqliteTransaction? tx, int entry) => Exec(c, tx, """
        DELETE FROM "BinCells" WHERE "EntryId" = $entry;
        DELETE FROM "BinEntries" WHERE "Id" = $entry;
        """, ("$entry", entry));

    /// <summary>Notes whose entry is gone (deleted another way) go too.</summary>
    public static void Tidy(SqliteConnection c, SqliteTransaction? tx)
    {
        Exec(c, tx, Cells);
        Exec(c, tx, """DELETE FROM "BinCells" WHERE "EntryId" NOT IN (SELECT "Id" FROM "BinEntries");""");
    }

    // ----- the triggers, made from the database as it is -----

    private static Schema SchemaOf(SqliteConnection c, SqliteTransaction tx)
    {
        long version = Scalar(c, tx, "PRAGMA schema_version;");
        lock (Gate)
            if (_schema is { } known && known.Version == version) return known;
        var tables = new Dictionary<string, Table>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in Strings(c, tx, "SELECT name FROM main.sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\';"))
        {
            if (Skipped.Contains(name)) continue;
            var columns = new List<string>();
            var keys = new List<(int Order, string Name)>();
            using (var info = Command(c, tx, $"PRAGMA main.table_info({Q(name)});"))
            using (var r = info.ExecuteReader())
            {
                while (r.Read())
                {
                    var column = r.GetString(1);
                    columns.Add(column);
                    if (r.GetInt64(5) > 0) keys.Add(((int)r.GetInt64(5), column));
                }
            }
            // a table without a key can't be put back row by row (Satchel has none)
            if (columns.Count == 0 || keys.Count == 0) continue;
            tables[name] = new Table(name, [.. columns], [.. keys.OrderBy(k => k.Order).Select(k => k.Name)]);
        }

        var arm = new List<string>
        {
            """
            CREATE TEMP TABLE IF NOT EXISTS "bin_rows" ("Seq" INTEGER PRIMARY KEY, "Tbl" TEXT NOT NULL, "Op" TEXT NOT NULL);
            CREATE TEMP TABLE IF NOT EXISTS "bin_cells" ("Seq" INTEGER NOT NULL, "Col" TEXT NOT NULL, "Old", "New");
            """
        };
        var disarm = new StringBuilder();
        int n = 0;
        foreach (var t in tables.Values)
        {
            n++;
            var sb = new StringBuilder();
            sb.Append(Trigger($"bin_d{n}", "DELETE", t, "D", col => "OLD." + Q(col), _ => "NULL", changed: false));
            sb.Append(Trigger($"bin_i{n}", "INSERT", t, "I", _ => "NULL", col => "NEW." + Q(col), changed: false));
            sb.Append(Trigger($"bin_u{n}", "UPDATE", t, "U", col => "OLD." + Q(col), col => "NEW." + Q(col), changed: true));
            arm.Add(sb.ToString());
            disarm.Append($"DROP TRIGGER IF EXISTS temp.\"bin_d{n}\"; DROP TRIGGER IF EXISTS temp.\"bin_i{n}\"; DROP TRIGGER IF EXISTS temp.\"bin_u{n}\";\n");
        }
        var schema = new Schema(version, tables, arm, disarm.ToString());
        lock (Gate) _schema = schema;
        return schema;
    }

    /// <summary>
    /// One trigger: a row in bin_rows, and its values in bin_cells (for a change, only the key and what changed; a change that
    /// changes nothing isn't noted). Inside a trigger the target of an INSERT can't name its schema: bin_rows and bin_cells are
    /// found in temp, being the only tables of those names.
    /// </summary>
    private static string Trigger(string name, string evt, Table t, string op, Func<string, string> old, Func<string, string> @new, bool changed)
    {
        var watched = t.Columns.Where(col => !t.Keys.Contains(col)).ToList();
        if (changed && watched.Count == 0) return "";
        var sb = new StringBuilder();
        sb.Append($"CREATE TEMP TRIGGER {Q(name)} AFTER {evt} ON main.{Q(t.Name)}");
        if (changed) sb.Append(" WHEN ").Append(string.Join(" OR ", watched.Select(col => $"OLD.{Q(col)} IS NOT NEW.{Q(col)}")));
        sb.Append($" BEGIN INSERT INTO \"bin_rows\" (\"Tbl\", \"Op\") VALUES ({Lit(t.Name)}, '{op}'); ");
        sb.Append("INSERT INTO \"bin_cells\" (\"Seq\", \"Col\", \"Old\", \"New\") SELECT (SELECT max(\"Seq\") FROM \"bin_rows\"), v.c, v.o, v.n FROM (");
        for (int i = 0; i < t.Columns.Length; i++)
        {
            var col = t.Columns[i];
            sb.Append(i == 0 ? $"SELECT {Lit(col)} AS c, {old(col)} AS o, {@new(col)} AS n" : $" UNION ALL SELECT {Lit(col)}, {old(col)}, {@new(col)}");
        }
        sb.Append(") AS v");
        if (changed) sb.Append($" WHERE v.c IN ({string.Join(", ", t.Keys.Select(Lit))}) OR v.o IS NOT v.n");
        sb.Append("; END;\n");
        return sb.ToString();
    }

    // ----- SQL -----

    private static string Q(string name) => "\"" + name.Replace("\"", "\"\"") + "\"";

    private static string Lit(string text) => "'" + text.Replace("'", "''") + "'";

    private static string Where(IReadOnlyList<(string Col, object Old, object New)> cells, string prefix) =>
        cells.Count == 0 ? "0" : string.Join(" AND ", cells.Select((x, i) => $"{Q(x.Col)} IS ${prefix}{i}"));

    private static (string Name, object? Value)[] Args(IReadOnlyList<(string Col, object Old, object New)> cells, string prefix, bool old) =>
        cells.Select((x, i) => ("$" + prefix + i, (object?)(old ? x.Old : x.New))).ToArray();

    private static bool Same(object a, object b) => (a, b) switch
    {
        (DBNull, DBNull) => true,
        (byte[] x, byte[] y) => x.AsSpan().SequenceEqual(y),
        _ => Equals(a, b)
    };

    /// <summary>Two stored values of an encrypted column: the same when what they hide is (every save seals afresh).</summary>
    private static bool SameSealed(object a, object b)
    {
        if (Same(a, b)) return true;
        try
        {
            return Plain(a) is { } x && Plain(b) is { } y && x.AsSpan().SequenceEqual(y);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or InvalidOperationException)
        {
            return false;
        }
    }

    private static byte[]? Plain(object value) => value switch
    {
        string s => s.Length == 0 ? [] : Satchel.Security.Crypto.DecryptBytes(Convert.FromBase64String(s)),
        byte[] b => Satchel.Security.Crypto.DecryptBytes(b),
        _ => null
    };

    private static SqliteCommand Command(SqliteConnection c, SqliteTransaction? tx, string sql, params (string Name, object? Value)[] args)
    {
        var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    private static int Exec(SqliteConnection c, SqliteTransaction? tx, string sql, params (string Name, object? Value)[] args)
    {
        if (string.IsNullOrWhiteSpace(sql)) return 0;
        using var cmd = Command(c, tx, sql, args);
        return cmd.ExecuteNonQuery();
    }

    private static long Scalar(SqliteConnection c, SqliteTransaction? tx, string sql)
    {
        using var cmd = Command(c, tx, sql);
        return cmd.ExecuteScalar() is long n ? n : 0;
    }

    private static List<string> Strings(SqliteConnection c, SqliteTransaction? tx, string sql)
    {
        using var cmd = Command(c, tx, sql);
        using var r = cmd.ExecuteReader();
        var list = new List<string>();
        while (r.Read()) list.Add(r.GetString(0));
        return list;
    }
}
