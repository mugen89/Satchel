using System.IO;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;

namespace Satchel.Data;

/// <summary>
/// Creates the database on first run and upgrades older databases in place (see <see cref="SchemaUpgrader"/>).
/// A copy of the database is saved to Backups before any schema change.
/// </summary>
public static class DatabaseInitializer
{
    /// <summary>3 (1.5.18): nothing in it changed — the first start that keeps the file open makes a copy of it first.</summary>
    public const int CurrentVersion = 3;

    /// <summary>Schema changes applied during this start (for diagnostics/tests).</summary>
    public static IReadOnlyList<string> AppliedChanges { get; private set; } = [];

    public static void Initialize(DataStore store)
    {
        Directory.CreateDirectory(AppPaths.DataDirectory);
        bool created = false;
        if (!File.Exists(AppPaths.DatabasePath))
            using (var fresh = new AppDbContext()) created = fresh.Database.EnsureCreated();
        store.Run(db =>
        {
            Upgrade(db, created);
            return true;
        });
    }

    private static void Upgrade(AppDbContext db, bool created)
    {
        var conn = (SqliteConnection)db.Database.GetDbConnection();
        // (a file with nothing in it counts as a new database too)
        created |= db.Database.EnsureCreated();
        var version = Convert.ToInt32(Scalar(conn, "PRAGMA user_version;") ?? 0);
        var plan = created ? [] : SchemaUpgrader.Plan(db, conn);
        if (plan.Count > 0 || (!created && version < CurrentVersion && !JustBackedUp())) BackupBeforeUpgrade(conn);
        if (plan.Count > 0)
        {
            using var tx = conn.BeginTransaction();
            foreach (var sql in plan) Execute(conn, sql, tx);
            tx.Commit();
            AppliedChanges = plan;
        }
        if (version < CurrentVersion) Execute(conn, $"PRAGMA user_version = {CurrentVersion};");
        // into the main file: new columns and the version don't count as changed rows (DataStore.File.cs)
        Execute(conn, "PRAGMA wal_checkpoint(TRUNCATE);");
    }

    /// <summary>An update installed from inside the app makes a backup right before this start.</summary>
    private static bool JustBackedUp()
    {
        try
        {
            return new DirectoryInfo(AppPaths.BackupDirectory) is { Exists: true } folder
                   && folder.EnumerateFiles("*.db").Any(f => DateTime.UtcNow - f.LastWriteTimeUtc < TimeSpan.FromHours(1));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void BackupBeforeUpgrade(SqliteConnection conn)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.BackupDirectory);
            var target = Path.Combine(AppPaths.BackupDirectory, $"satchel-{DateTime.Now:yyyyMMdd-HHmmss}-before-upgrade.db");
            var copy = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = target, Pooling = false }.ToString());
            try
            {
                copy.Open();
                conn.BackupDatabase(copy);
            }
            finally
            {
                // closing a file just written can take a while (virus protection); the start doesn't wait for it
                Task.Run(copy.Dispose);
            }
        }
        catch (Exception ex)
        {
            // Never block the app on a failed safety copy, but leave a trace.
            App.Log("Pre-upgrade backup failed", ex);
        }
    }

    /// <summary>The database must be closed (<see cref="DataStore.RunAloneAsync"/>).</summary>
    public static void Compact()
    {
        using var conn = new SqliteConnection(AppDbContext.ConnectionString);
        conn.Open();
        Execute(conn, "VACUUM;");
    }

    private static void Execute(SqliteConnection conn, string sql, SqliteTransaction? tx = null)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = tx;
        cmd.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }
}
