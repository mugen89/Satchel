#if DEBUG
using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;
using Satchel.Data;
using Satchel.Services;

namespace Satchel;

internal static partial class DebugAutomation
{
    /// <summary>
    /// How long the steps of a database call take here (<c>--debug-io-probe &lt;dir&gt;</c>): opening and closing the file,
    /// reading, writing with the ways SQLite can keep its journal — on a made-up file. Virus protection that watches a program
    /// can make some of them many times slower.
    /// </summary>
    private static async Task IoProbeAsync(string dir)
    {
        Directory.CreateDirectory(dir);
        var log = new StringBuilder();
        var path = Path.Combine(dir, "probe.db");
        string Cs() => new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();
        void Exec(SqliteConnection c, string sql)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
        long One(SqliteConnection c, string sql)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToInt64(cmd.ExecuteScalar());
        }
        double Time(int times, Action<int> act)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < times; i++) act(i);
            return clock.Elapsed.TotalMilliseconds / times;
        }
        void Say(string what, double ms) => log.AppendLine($"  {ms,8:0.00} ms  {what}");
        await Task.Run(() =>
        {
            using (var c = new SqliteConnection(Cs()))
            {
                c.Open();
                Exec(c, "CREATE TABLE T (Id INTEGER PRIMARY KEY, A TEXT, B BLOB)");
                var rnd = new Random(1);
                using var tx = c.BeginTransaction();
                for (int i = 0; i < 3000; i++)
                {
                    using var cmd = c.CreateCommand();
                    cmd.Transaction = tx;
                    cmd.CommandText = "INSERT INTO T (A, B) VALUES ($a, $b)";
                    var b = new byte[900];
                    rnd.NextBytes(b);
                    cmd.Parameters.AddWithValue("$a", Convert.ToBase64String(b[..60]));
                    cmd.Parameters.AddWithValue("$b", b);
                    cmd.ExecuteNonQuery();
                }
                tx.Commit();
            }
            log.AppendLine($"{AppContext.BaseDirectory}  ({new FileInfo(path).Length / 1048576.0:0.0} MB)");
            Say("open, read a row, close", Time(30, i => { using var c = new SqliteConnection(Cs()); c.Open(); One(c, $"SELECT Id FROM T WHERE Id = {i + 1}"); }));
            Say("open, read all the rows' ids, close", Time(10, _ => { using var c = new SqliteConnection(Cs()); c.Open(); One(c, "SELECT SUM(LENGTH(B)) FROM T"); }));
            Say("open, write a row, close", Time(20, i => { using var c = new SqliteConnection(Cs()); c.Open(); Exec(c, $"UPDATE T SET A = 'x{i}' WHERE Id = {i + 1}"); }));
            foreach (var mode in new[] { "DELETE", "TRUNCATE", "PERSIST", "MEMORY", "WAL" })
            {
                using var c = new SqliteConnection(Cs());
                c.Open();
                One(c, $"SELECT 1");
                Exec(c, $"PRAGMA journal_mode={mode}");
                Say($"kept open, journal {mode}: read a row", Time(60, i => One(c, $"SELECT Id FROM T WHERE Id = {i + 1}")));
                Say($"kept open, journal {mode}: write a row", Time(20, i => Exec(c, $"UPDATE T SET A = '{mode}{i}' WHERE Id = {i + 5}")));
                Exec(c, "PRAGMA journal_mode=DELETE");
            }
            foreach (var mode in new[] { "TRUNCATE", "PERSIST" })
                Say($"open, journal {mode}, write a row, close", Time(20, i => { using var c = new SqliteConnection(Cs()); c.Open(); Exec(c, $"PRAGMA journal_mode={mode}"); Exec(c, $"UPDATE T SET A = 'y{i}' WHERE Id = {i + 1}"); }));
            // plain files, for comparison
            Say("a 4 KB file made, written, deleted", Time(30, i => { var f = Path.Combine(dir, $"f{i}.tmp"); File.WriteAllBytes(f, new byte[4096]); File.Delete(f); }));
            Say("the database file opened and closed (no reading)", Time(60, _ => { using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); }));
            Say("the database file opened for writing and closed", Time(30, _ => { using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite); }));
        });
        // through Satchel's own store
        var store = Svc<DataStore>();
        await store.WaitIdleAsync();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) await store.RunAsync(db => db.MusicPlaylists.Count());
        Say("Satchel: a small query", clock.Elapsed.TotalMilliseconds / 20);
        File.WriteAllText(Path.Combine(dir, "io-probe.txt"), log.ToString());
    }
}
#endif
