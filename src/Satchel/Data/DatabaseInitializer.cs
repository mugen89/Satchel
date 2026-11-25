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
    public const int CurrentVersion = 2;

    /// <summary>Schema changes applied during this start (for diagnostics/tests).</summary>
    public static IReadOnlyList<string> AppliedChanges { get; private set; } = [];

    public static void Initialize()
    {
        Directory.CreateDirectory(AppPaths.DataDirectory);
        using var db = new AppDbContext();
        var created = db.Database.EnsureCreated();

        using var conn = new SqliteConnection(AppDbContext.ConnectionString);
        conn.Open();
        if (created)
        {
            Execute(conn, $"PRAGMA user_version = {CurrentVersion};");
            return;
        }

        var plan = SchemaUpgrader.Plan(db, conn);
        if (plan.Count > 0)
        {
            conn.Close();
            BackupBeforeUpgrade();
            conn.Open();
            using var tx = conn.BeginTransaction();
            foreach (var sql in plan) Execute(conn, sql, tx);
            tx.Commit();
            AppliedChanges = plan;
        }

        var version = Convert.ToInt32(Scalar(conn, "PRAGMA user_version;") ?? 0);
        if (version < CurrentVersion) Execute(conn, $"PRAGMA user_version = {CurrentVersion};");
    }

    private static void BackupBeforeUpgrade()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.BackupDirectory);
            var target = Path.Combine(AppPaths.BackupDirectory, $"satchel-{DateTime.Now:yyyyMMdd-HHmmss}-before-upgrade.db");
            File.Copy(AppPaths.DatabasePath, target, overwrite: false);
        }
        catch (Exception ex)
        {
            // Never block the app on a failed safety copy, but leave a trace.
            App.Log("Pre-upgrade backup failed", ex);
        }
    }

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
