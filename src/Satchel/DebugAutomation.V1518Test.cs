#if DEBUG
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>
/// Version 1.5.18 checks, the database kept open: <c>--debug-v1518-test &lt;dir&gt;</c> (<c>--debug-v1518-only part,part</c>); data from
/// 1.5.17: <c>--debug-v1518-before &lt;dir&gt;</c>, then <c>--debug-v1518-upgrade &lt;dir&gt;</c> on the same folder. Opened once, every
/// save in the main file at once, closed after a while and when Satchel locks, after errors, a drive pulled out, backups,
/// restoring, compacting, a closing that takes long. Made-up content.
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task V1518TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        Calm1517();
        window.WindowState = WindowState.Normal;
        window.Width = 1500;
        window.Height = 950;
        await Task.Delay(700);
        foreach (var (name, part) in new (string, Func<Task>)[]
                 {
                     ("Disks", () => { Disks1518(log); return Task.CompletedTask; }),
                     ("Opened once", () => Once1518Async(vm, log)),
                     ("Saved at once", () => Saved1518Async(dir, log)),
                     ("Closed after a while", () => Idle1518Async(log)),
                     ("Locked", () => Locked1518Async(vm, log)),
                     ("Errors", () => Errors1518Async(dir, log)),
                     ("A drive pulled out", () => Gone1518Async(log)),
                     ("Backups", () => Backups1518Async(dir, log)),
                     ("Alone", () => Alone1518Async(dir, log)),
                     ("A slow closing", () => Slow1518Async(vm, log)),
                     ("Settings", () => Settings1518Async(window, vm, dir, log)),
                     ("Speed", () => Speed1518Async(vm, log)),
                 })
        {
            if (Arg1517("--debug-v1518-only") is { } only && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
            log.AppendLine($"== {name} ==");
            try { await part(); }
            catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
            finally
            {
                DataStore.KeepOpen = TimeSpan.FromSeconds(60);
                DataStore.KeepOpenShort = TimeSpan.FromSeconds(3);
                DataStore.SlowClosing = TimeSpan.Zero;
                DataStore.DriveGone = false;
            }
            await Task.Delay(300);
            File.WriteAllText(Path.Combine(dir, "v1518.txt"), log.ToString());
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1518.txt"), log.ToString());
    }

    private static DataStore Store1518 => Svc<DataStore>();

    /// <summary>The main file alone, copied as it lies there and opened by itself.</summary>
    private static T MainFile1518<T>(string dir, string sql, Func<object?, T> read)
    {
        var copy = Path.Combine(dir, "alone.db");
        foreach (var f in new[] { copy, copy + "-wal", copy + "-shm" }) File.Delete(f);
        File.Copy(AppPaths.DatabasePath, copy);
        using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = copy, Pooling = false }.ToString());
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return read(cmd.ExecuteScalar());
    }

    private static long MainCount1518(string dir, string sql) => MainFile1518(dir, sql, v => Convert.ToInt64(v ?? 0));
    private static long Wal1518() => new FileInfo(AppPaths.DatabasePath + "-wal") is { Exists: true } f ? f.Length : -1;

    /// <summary>Nobody has the file open: it can be opened by one program alone.</summary>
    private static bool Free1518()
    {
        try { using var fs = new FileStream(AppPaths.DatabasePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None); return true; }
        catch (IOException) { return false; }
    }

    private static string Integrity1518(string file)
    {
        using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false, Mode = SqliteOpenMode.ReadOnly }.ToString());
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA integrity_check";
        return cmd.ExecuteScalar()?.ToString() ?? "";
    }

    // ===== disks =====

    private static void Disks1518(StringBuilder log)
    {
        var system = Path.GetPathRoot(Environment.SystemDirectory)!;
        Check(log, !DriveKind.CanGo(system) && !DriveKind.CanGo(Environment.SystemDirectory), $"Windows' own disk stays ({system})");
        Check(log, !DriveKind.CanGo(AppContext.BaseDirectory), $"the disk with this build too ({Path.GetPathRoot(AppContext.BaseDirectory)})");
        Check(log, DriveKind.CanGo(@"\\nowhere\share\Data"), "a network folder can go");
        var free = Enumerable.Range('F', 20).Select(c => (char)c).First(c => !Directory.Exists(c + ":\\"));
        Check(log, DriveKind.CanGo(free + ":\\Data"), $"a drive that isn't there can go ({free}:)");
        Check(log, !Store1518.FileCanGo, "the database's disk stays");
        foreach (var d in DriveInfo.GetDrives().Where(d => d.IsReady)) log.AppendLine($"       {d.Name} {d.DriveType}: {(DriveKind.CanGo(d.Name) ? "can go" : "stays")}");
    }

    // ===== opened once =====

    private static async Task Once1518Async(MainWindowViewModel vm, StringBuilder log)
    {
        var store = Store1518;
        log.AppendLine($"       opened {store.Openings} times since the start");
        Check(log, store.Openings <= 3, $"the start and unlocking opened it {store.Openings} time(s)");
        var (version, journal) = store.Run(db => (db.Database.SqlQueryRaw<int>("PRAGMA user_version").AsEnumerable().First(), db.Database.SqlQueryRaw<string>("PRAGMA journal_mode").AsEnumerable().First()));
        Check(log, version == DatabaseInitializer.CurrentVersion && journal == "wal", $"a new database: version {version}, {journal}");
        // the reminders look in every half minute: it isn't closed in between
        int opened = store.Openings;
        var waited = Stopwatch.StartNew();
        while (waited.Elapsed.TotalSeconds < 35) { await Task.Delay(500); if (!store.FileIsOpen) break; }
        Check(log, store.FileIsOpen && store.Openings == opened, $"left alone for {waited.Elapsed.TotalSeconds:0} s while unlocked: still open, not opened again ({store.Openings - opened})");
        await store.CountAsync<Note>();
        int before = store.Openings;
        for (int i = 0; i < 200; i++) await store.CountAsync<Note>();
        for (int i = 0; i < 40; i++) await store.SetValueAsync("t1518.once", i.ToString());
        for (int i = 0; i < 20; i++) { store.SetValue("t1518.sync", i.ToString()); _ = store.GetValue("t1518.sync"); }
        Check(log, store.Openings == before && store.FileIsOpen, $"280 pieces of work: not opened again ({store.Openings - before})");
        foreach (var page in new[] { "Dashboard", "Today", "Calendar", "Money", "Music", "Cheats", "Library", "Videos", "Insights", "Board" })
        {
            vm.Shell!.NavigateTo(page);
            await Task.Delay(900);
        }
        Check(log, store.Openings == before, $"ten tabs: not opened again ({store.Openings - before})");
        await vm.Shell!.RefreshAllAsync();
        await Task.Delay(600);
        Check(log, store.Openings == before, $"F5: not opened again ({store.Openings - before})");
        var work = Enumerable.Range(0, 60).Select(i => i % 3 == 0 ? store.SetValueAsync("t1518.many" + i, "x") : (Task)store.CountAsync<Note>()).ToArray();
        await Task.WhenAll(work);
        Check(log, store.Openings == before, "sixty asked for at the same time: not opened again");
    }

    // ===== saved at once =====

    private static async Task Saved1518Async(string dir, StringBuilder log)
    {
        var store = Store1518;
        await store.SetValueAsync("t1518.a", "lantern");
        Check(log, MainFile1518(dir, "SELECT Value FROM KeyValues WHERE Key = 't1518.a'", v => v?.ToString()) == "lantern" && Wal1518() == 0, $"a value: in the main file at once, nothing beside it ({Wal1518()} bytes)");
        store.SetValue("t1518.a", "pier");
        Check(log, MainFile1518(dir, "SELECT Value FROM KeyValues WHERE Key = 't1518.a'", v => v?.ToString()) == "pier" && Wal1518() == 0, "one saved without a thread of its own too");
        var s = new Snippet { Title = "Harbour lights", Body = new string('b', 9000), UseCount = 15181 };
        await store.AddAsync(s);
        Check(log, s.Id > 0 && MainCount1518(dir, "SELECT COUNT(*) FROM Snippets WHERE UseCount = 15181") == 1 && Wal1518() == 0, "a new row");
        s.UseCount = 15182;
        await store.UpdateAsync(s);
        Check(log, MainCount1518(dir, "SELECT COUNT(*) FROM Snippets WHERE UseCount = 15182") == 1, "a changed one");
        s.IsFavorite = true;
        await store.SaveColumnsAsync(s, ["IsFavorite"]);
        Check(log, MainCount1518(dir, "SELECT COUNT(*) FROM Snippets WHERE UseCount = 15182 AND IsFavorite = 1") == 1, "single columns");
        await store.RunAsync(db => { db.Snippets.IgnoreQueryFilters().Where(x => x.UseCount == 15182).ExecuteUpdate(u => u.SetProperty(x => x.UseCount, 15183)); });
        Check(log, MainCount1518(dir, "SELECT COUNT(*) FROM Snippets WHERE UseCount = 15183") == 1, "a change made in the database itself");
        await store.RunAsync(db =>
        {
            using var tx = db.Database.BeginTransaction();
            for (int i = 0; i < 5; i++) { db.Countdowns.Add(new Countdown { Title = "tide " + i, SortOrder = 1518 }); db.SaveChanges(); }
            tx.Commit();
        });
        Check(log, MainCount1518(dir, "SELECT COUNT(*) FROM Countdowns WHERE SortOrder = 1518") == 5 && Wal1518() == 0, "several together");
        await store.SetValueAsync("t1518.big", new string('m', 9_000_000));
        Check(log, MainCount1518(dir, "SELECT LENGTH(Value) FROM KeyValues WHERE Key = 't1518.big'") == 9_000_000 && Wal1518() == 0, "nine megabytes");
        await store.RunAsync(db => { db.Snippets.IgnoreQueryFilters().Where(x => x.UseCount == 15183).ExecuteDelete(); db.Countdowns.IgnoreQueryFilters().Where(c => c.SortOrder == 1518).ExecuteDelete(); });
        await store.SetValueAsync("t1518.big", null);
        Check(log, MainCount1518(dir, "SELECT COUNT(*) FROM Snippets WHERE UseCount = 15183") == 0 && MainCount1518(dir, "SELECT COUNT(*) FROM KeyValues WHERE Key = 't1518.big'") == 0, "deleted ones are gone");
        Check(log, Integrity1518(Path.Combine(dir, "alone.db")) == "ok", "and the main file by itself is whole");
        Check(log, !Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(dir, "alone.db"))).Contains("Harbour lights", StringComparison.Ordinal), "what's encrypted isn't readable in it");
        // another program looking in at the same time: it isn't waited for, and it's made up for afterwards
        using (var other = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = AppPaths.DatabasePath, Pooling = false, Mode = SqliteOpenMode.ReadOnly }.ToString()))
        {
            other.Open();
            using var cmd = other.CreateCommand();
            cmd.CommandText = "BEGIN; SELECT COUNT(*) FROM KeyValues;";
            cmd.ExecuteScalar();
            var clock = Stopwatch.StartNew();
            await store.SetValueAsync("t1518.a", "while someone reads");
            long took = clock.ElapsedMilliseconds;
            Check(log, took < 1000 && store.GetValue("t1518.a") == "while someone reads", $"saved while another program is reading ({took} ms)");
            cmd.CommandText = "COMMIT;";
            cmd.ExecuteNonQuery();
        }
        await store.CountAsync<Note>();
        Check(log, MainFile1518(dir, "SELECT Value FROM KeyValues WHERE Key = 't1518.a'", v => v?.ToString()) == "while someone reads" && Wal1518() == 0, "and in the main file with the next piece of work");
    }

    // ===== closed after a while =====

    private static async Task Idle1518Async(StringBuilder log)
    {
        var store = Store1518;
        DataStore.KeepOpen = TimeSpan.FromMilliseconds(700);
        await store.CountAsync<Note>();
        int before = store.Openings;
        for (int i = 0; i < 14; i++) { await Task.Delay(150); await store.CountAsync<Note>(); }
        Check(log, store.Openings == before && store.FileIsOpen, $"used all the time: stays open ({store.Openings - before})");
        var clock = Stopwatch.StartNew();
        await Until(() => !store.FileIsOpen, 40);
        Check(log, !store.FileIsOpen && clock.ElapsedMilliseconds is > 350 and < 2500, $"nothing for a while: let go of ({clock.ElapsedMilliseconds} ms)");
        await Until(() => Wal1518() < 0 && Free1518(), 30);
        Check(log, Wal1518() < 0 && !File.Exists(AppPaths.DatabasePath + "-shm") && Free1518(), "closed: nothing beside it, and nobody has it");
        Check(log, store.LastClosing is { } took && took < TimeSpan.FromSeconds(30), $"how long that took is known ({store.LastClosing?.TotalMilliseconds:0.0} ms)");
        Check(log, await store.CountAsync<Note>() >= 0 && store.FileIsOpen && store.Openings == before + 1, "the next piece of work opens it again");
        // the time counts from the last use, not from the first
        DataStore.KeepOpen = TimeSpan.FromSeconds(60);
        await store.CountAsync<Note>();
        await Task.Delay(1200);
        Check(log, store.FileIsOpen, "with a minute it's still open after a second");
        await store.LetGoAsync();
        Check(log, !store.FileIsOpen, "let go of now: it's let go of");
        await Until(Free1518, 30);
        Check(log, Free1518(), "and closed");
        await store.LetGoAsync();
        Check(log, !store.FileIsOpen, "twice does nothing");
    }

    // ===== locked =====

    private static async Task Locked1518Async(MainWindowViewModel vm, StringBuilder log)
    {
        var store = Store1518;
        await store.CountAsync<Note>();
        Check(log, store.FileIsOpen, "open");
        var clock = Stopwatch.StartNew();
        await vm.LockAsync();
        Check(log, !Crypto.IsUnlocked, $"locked ({clock.ElapsedMilliseconds} ms)");
        await Until(() => !store.FileIsOpen && Free1518(), 60);
        Check(log, !store.FileIsOpen && Free1518() && Wal1518() < 0, $"the file is closed ({clock.ElapsedMilliseconds} ms after)");
        DataStore.KeepOpenShort = TimeSpan.FromMilliseconds(400);
        _ = store.GetValue("t1518.a");
        Check(log, store.FileIsOpen, "used while locked: open");
        clock.Restart();
        await Until(() => !store.FileIsOpen, 40);
        Check(log, !store.FileIsOpen && clock.ElapsedMilliseconds < 2500, $"but only for the short while ({clock.ElapsedMilliseconds} ms)");
        // unlocked in the short while: it stays open for the long one
        _ = store.GetValue("t1518.a");
        var lockVm = (LockViewModel)vm.CurrentView!;
        lockVm.Password = Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-password").Skip(1).First();
        await lockVm.UnlockCommand.ExecuteAsync(null);
        await Until(() => vm.Shell != null, 50);
        await Task.Delay(1500);
        Check(log, Crypto.IsUnlocked && store.FileIsOpen, "unlocked: it stays open");
        int before = store.Openings;
        await Task.Delay(1200);
        await store.CountAsync<Note>();
        Check(log, store.Openings == before, "and isn't opened again");
    }

    // ===== errors =====

    private static async Task Errors1518Async(string dir, StringBuilder log)
    {
        var store = Store1518;
        async Task<Exception?> Try(Action<AppDbContext> work)
        {
            try { await store.RunAsync(work); return null; }
            catch (Exception ex) { return ex; }
        }
        await store.SetValueAsync("t1518.e", "before");
        int before = store.Openings;
        var error = await Try(db =>
        {
            db.KeyValues.Add(new KeyValue { Key = "t1518.never", Value = "x" });
            db.SaveChanges();
            db.KeyValues.Add(new KeyValue { Key = "t1518.never", Value = "y" });
            db.SaveChanges();
        });
        Check(log, error is InvalidOperationException or DbUpdateException, $"a save that can't be done is said ({error?.GetType().Name})");
        Check(log, store.GetValue("t1518.e") == "before" && store.Openings == before + 1, "the next piece of work has a fresh file");
        await store.SetValueAsync("t1518.never", null);
        // undone: something thrown in the middle of a transaction
        error = await Try(db =>
        {
            using var tx = db.Database.BeginTransaction();
            db.KeyValues.Add(new KeyValue { Key = "t1518.half", Value = "x" });
            db.SaveChanges();
            throw new InvalidDataException("on purpose");
        });
        Check(log, error is InvalidDataException && store.GetValue("t1518.half") == null, "thrown in the middle of a transaction: undone");
        // a transaction that's never finished
        error = await Try(db =>
        {
            _ = db.Database.BeginTransaction();
            db.KeyValues.Add(new KeyValue { Key = "t1518.forgotten", Value = "x" });
            db.SaveChanges();
        });
        Check(log, error == null && store.GetValue("t1518.forgotten") == null, "a transaction nobody finished: undone");
        // one begun behind the framework's back
        before = store.Openings;
        error = await Try(db =>
        {
            db.Database.ExecuteSqlRaw("BEGIN");
            db.Database.ExecuteSqlRaw("INSERT INTO KeyValues (Key, Value) VALUES ('t1518.raw', 'x')");
        });
        Check(log, error == null && store.GetValue("t1518.raw") == null && store.Openings == before + 1, $"one begun by hand: undone, with a fresh file ({error?.Message})");
        await store.SetValueAsync("t1518.e", "after");
        Check(log, MainFile1518(dir, "SELECT Value FROM KeyValues WHERE Key = 't1518.e'", v => v?.ToString()) == "after", "saving goes on");
        // a reading left half-way
        IEnumerator<KeyValue>? left = null;
        await store.RunAsync(db =>
        {
            left = db.KeyValues.AsEnumerable().GetEnumerator();
            left.MoveNext();
        });
        var clock = Stopwatch.StartNew();
        Check(log, store.GetValue("t1518.e") == "after", "a reading left half-way: the next one works");
        await store.SetValueAsync("t1518.e", "later");
        Check(log, store.GetValue("t1518.e") == "later" && clock.ElapsedMilliseconds < 3000, $"and so does saving ({clock.ElapsedMilliseconds} ms)");
        Check(log, MainFile1518(dir, "SELECT Value FROM KeyValues WHERE Key = 't1518.e'", v => v?.ToString()) == "later" || Wal1518() != 0, "it's saved");
        try { left?.Dispose(); } catch (Exception ex) { log.AppendLine($"       (letting go of it: {ex.GetType().Name})"); }
        await store.SetValueAsync("t1518.e", "last");
        Check(log, MainFile1518(dir, "SELECT Value FROM KeyValues WHERE Key = 't1518.e'", v => v?.ToString()) == "last" && Wal1518() == 0, "once it's gone everything is in the main file again");
        // the same while it's closed under it
        await store.RunAsync(db => db.Database.GetDbConnection().Close());
        Check(log, store.GetValue("t1518.e") == "last", "closed by a piece of work itself: opened again");
        await store.RunAsync(db => db.Database.GetDbConnection().Dispose());
        Check(log, store.GetValue("t1518.e") == "last", "thrown away by one: opened again");
        Check(log, Integrity1518(AppPaths.DatabasePath) == "ok", "the database is whole");
    }

    // ===== a drive pulled out =====

    private static async Task Gone1518Async(StringBuilder log)
    {
        var store = Store1518;
        await store.SetValueAsync("t1518.g", "here");
        DataStore.DriveGone = true;
        var clock = Stopwatch.StartNew();
        Exception? error = null;
        try { await store.SetValueAsync("t1518.g", "gone"); } catch (Exception ex) { error = ex; }
        Check(log, error is SqliteException && clock.ElapsedMilliseconds < 2000, $"gone: said at once ({error?.GetType().Name}, {clock.ElapsedMilliseconds} ms)");
        error = null;
        try { store.GetValue("t1518.g"); } catch (Exception ex) { error = ex; }
        Check(log, error is SqliteException && !store.FileIsOpen, "reading too; nothing is kept open");
        DataStore.DriveGone = false;
        Check(log, store.GetValue("t1518.g") == "here", "back again: it works, with what was saved before");
        await store.SetValueAsync("t1518.g", "back");
        Check(log, store.GetValue("t1518.g") == "back", "and saves");
    }

    // ===== backups =====

    private static async Task Backups1518Async(string dir, StringBuilder log)
    {
        var store = Store1518;
        var backups = Svc<BackupService>();
        await store.SetValueAsync("t1518.b", "in the backup");
        int before = store.Openings;
        var path = await backups.CreateBackupAsync("t1518");
        Check(log, File.Exists(path) && Integrity1518(path) == "ok" && store.Openings == before, $"a backup, with the file that's open ({new FileInfo(path).Length:N0} bytes)");
        using (var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, Mode = SqliteOpenMode.ReadOnly }.ToString()))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT Value FROM KeyValues WHERE Key = 't1518.b'";
            Check(log, cmd.ExecuteScalar()?.ToString() == "in the backup", "what was saved a moment before is in it");
        }
        try { using var fs = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); Check(log, true, "and it's closed"); }
        catch (IOException ex) { Check(log, false, "it's still open: " + ex.Message); }
        // a backup that can't be written leaves nothing behind
        int had = backups.ListBackups().Count;
        var folder = AppPaths.BackupDirectory;
        DataStore.DriveGone = true;
        Exception? error = null;
        try { await backups.CreateBackupAsync("t1518x"); } catch (Exception ex) { error = ex; }
        DataStore.DriveGone = false;
        Check(log, error != null && backups.ListBackups().Count == had && !Directory.EnumerateFiles(folder, "*t1518x*").Any(), $"one that fails leaves nothing ({error?.GetType().Name})");
        // many backups while work goes on
        var saving = Task.Run(async () => { for (int i = 0; i < 60; i++) await store.SetValueAsync("t1518.c", i.ToString()); });
        for (int i = 0; i < 3; i++) { await backups.CreateBackupAsync("t1518-" + i); }
        await saving;
        Check(log, store.GetValue("t1518.c") == "59" && Directory.EnumerateFiles(folder, "*t1518-*").All(f => Integrity1518(f) == "ok"), "three while sixty saves go on: all whole");
        // put one back
        await store.SetValueAsync("t1518.b", "changed since");
        await backups.PutBackAsync(path);
        Check(log, store.GetValue("t1518.b") == "in the backup", "put back: it's as it was");
        await store.SetValueAsync("t1518.b", "goes on");
        Check(log, store.GetValue("t1518.b") == "goes on" && Integrity1518(AppPaths.DatabasePath) == "ok" && MainFile1518(dir, "PRAGMA journal_mode", v => v?.ToString()) == "wal", "and goes on, the same kind of file");
        foreach (var f in Directory.EnumerateFiles(folder, "*t1518*").ToList()) File.Delete(f);
    }

    // ===== alone =====

    private static async Task Alone1518Async(string dir, StringBuilder log)
    {
        var store = Store1518;
        await store.SetValueAsync("t1518.huge", new string('q', 6_000_000));
        await store.SetValueAsync("t1518.huge", null);
        long big = new FileInfo(AppPaths.DatabasePath).Length;
        bool free = false;
        await store.RunAloneAsync(() => free = Free1518());
        Check(log, free, "nobody else has the file then");
        await store.RunAloneAsync(DatabaseInitializer.Compact);
        long small = new FileInfo(AppPaths.DatabasePath).Length;
        Check(log, small < big - 4_000_000 && Wal1518() < 0, $"compacted ({big:N0} → {small:N0} bytes)");
        Check(log, store.GetValue("t1518.b") != null && Integrity1518(AppPaths.DatabasePath) == "ok", "and whole");
        Exception? error = null;
        try { await store.RunAloneAsync(() => throw new InvalidDataException("on purpose")); } catch (Exception ex) { error = ex; }
        Check(log, error is InvalidDataException && await store.CountAsync<Note>() >= 0, "an error in it: work goes on afterwards");
        // asked for in the middle of other work
        var work = Enumerable.Range(0, 40).Select(_ => (Task)store.CountAsync<Note>()).ToList();
        work.Insert(20, store.RunAloneAsync(() => free = Free1518()));
        await Task.WhenAll(work);
        Check(log, free, "in the middle of other work too");
        _ = dir;
    }

    // ===== a closing that takes long =====

    private static async Task Slow1518Async(MainWindowViewModel vm, StringBuilder log)
    {
        var store = Store1518;
        DataStore.SlowClosing = TimeSpan.FromMilliseconds(1500);
        await store.CountAsync<Note>();
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < 60; i++) await store.CountAsync<Note>();
        Check(log, clock.ElapsedMilliseconds < 1200, $"sixty pieces of work while a closing takes 1.5 s: {clock.ElapsedMilliseconds} ms");
        clock.Restart();
        await store.LetGoAsync();
        Check(log, clock.ElapsedMilliseconds < 400, $"letting go doesn't wait for it ({clock.ElapsedMilliseconds} ms)");
        clock.Restart();
        await store.SetValueAsync("t1518.s", "x");
        Check(log, clock.ElapsedMilliseconds < 1200, $"nor does the next piece of work ({clock.ElapsedMilliseconds} ms)");
        clock.Restart();
        await store.RunAloneAsync(() => { });
        Check(log, clock.ElapsedMilliseconds >= 1300, $"something that needs the file alone does ({clock.ElapsedMilliseconds} ms)");
        Check(log, store.LastClosing is { TotalMilliseconds: >= 1450 and < 6000 }, $"and how long it took is known ({store.LastClosing?.TotalMilliseconds:0} ms)");
        await store.CountAsync<Note>();
        clock.Restart();
        store.Close(TimeSpan.FromSeconds(10));
        Check(log, clock.ElapsedMilliseconds is >= 1300 and < 6000 && !store.FileIsOpen && Free1518(), $"when Satchel ends it's waited for ({clock.ElapsedMilliseconds} ms)");
        clock.Restart();
        await store.CountAsync<Note>();
        store.Close(TimeSpan.FromMilliseconds(300));
        Check(log, clock.ElapsedMilliseconds < 1300, $"but not for ever ({clock.ElapsedMilliseconds} ms)");
        await store.CountAsync<Note>();
        clock.Restart();
        await vm.LockAsync();
        Check(log, clock.ElapsedMilliseconds < 1400, $"locking doesn't wait for it ({clock.ElapsedMilliseconds} ms)");
        DataStore.SlowClosing = TimeSpan.Zero;
        var lockVm = (LockViewModel)vm.CurrentView!;
        lockVm.Password = Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-password").Skip(1).First();
        await lockVm.UnlockCommand.ExecuteAsync(null);
        await Until(() => vm.Shell != null, 50);
        await Task.Delay(900);
        Check(log, store.GetValue("t1518.s") == "x", "and everything is there");
    }

    // ===== settings =====

    private static async Task Settings1518Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Store1518;
        await store.RunAloneAsync(() => { });
        vm.Shell!.NavigateTo("Settings", "Data");
        await Until(() => vm.Shell.GetPage<SettingsViewModel>("Settings") != null, 30);
        await Task.Delay(900);
        var page = vm.Shell.GetPage<SettingsViewModel>("Settings")!;
        // (virus protection can make this one slow for real)
        bool slowNow = store.LastClosing is { TotalMilliseconds: >= 100 };
        Check(log, page.DatabaseOpenNote.StartsWith("The file stays open while Satchel is unlocked, and is closed when it locks.", StringComparison.Ordinal) && page.DatabaseOpenNote.Contains("The last closing took", StringComparison.Ordinal)
                   && page.DatabaseOpenNote.EndsWith(slowNow ? "Satchel doesn't wait for it." : "ms.", StringComparison.Ordinal),
            $"Settings say: {page.DatabaseOpenNote}");
        Check(log, FindVisuals<TextBlock>(window).Any(t => t.IsVisible && t.Text == page.DatabaseOpenNote), "and show it");
        Capture(window, Path.Combine(dir, "settings-data.png"));
        DataStore.SlowClosing = TimeSpan.FromMilliseconds(1800);
        await store.CountAsync<Note>();
        await store.RunAloneAsync(() => { });
        DataStore.SlowClosing = TimeSpan.Zero;
        await page.OnNavigatedToAsync("Data");
        await Task.Delay(500);
        Check(log, page.DatabaseOpenNote.Contains($"took {store.LastClosing!.Value.TotalSeconds:0.0} s: something on this computer, usually its virus protection, is slow to let go of files. Satchel doesn't wait for it.", StringComparison.Ordinal)
                   && store.LastClosing.Value.TotalSeconds >= 1.8, $"a slow one: {page.DatabaseOpenNote}");
        Check(log, FindVisuals<TextBlock>(window).Any(t => t.IsVisible && t.Text == page.DatabaseOpenNote), "shown");
        Capture(window, Path.Combine(dir, "settings-data-slow.png"));
    }

    // ===== speed =====

    private static async Task Speed1518Async(MainWindowViewModel vm, StringBuilder log)
    {
        var store = Store1518;
        async Task<double> Middle(int n, Func<int, Task> act)
        {
            var all = new List<double>();
            for (int i = 0; i < n; i++)
            {
                var clock = Stopwatch.StartNew();
                await act(i);
                all.Add(clock.Elapsed.TotalMilliseconds);
            }
            all.Sort();
            return all[all.Count / 2];
        }
        await store.CountAsync<Note>();
        double read = await Middle(100, _ => store.CountAsync<Note>()), save = await Middle(60, i => store.SetValueAsync("t1518.speed", i.ToString()));
        double again = await Middle(30, async _ => { await store.LetGoAsync(); await store.CountAsync<Note>(); });
        // as it was until 1.5.17
        await store.LetGoAsync();
        await Task.Delay(300);
        double oldRead = await Middle(40, _ => Task.Run(() => { using var db = new AppDbContext(); return db.Notes.Count(); }));
        double oldSave = await Middle(30, i => Task.Run(() => { using var db = new AppDbContext(); var k = db.KeyValues.AsTracking().First(x => x.Key == "t1518.speed"); k.Value = "o" + i; db.SaveChanges(); }));
        Check(log, read < oldRead && save < oldSave, $"a small read {read:0.00} ms (before {oldRead:0.00}), a small save {save:0.00} ms (before {oldSave:0.00}), opened again {again:0.00} ms");
        Check(log, read < 5 && save < 40, "both quick");
        _ = vm;
    }

    // ===== data from 1.5.17 =====

    private static async Task V1518BeforeAsync(string dir)
    {
        Directory.CreateDirectory(dir);
        Calm1517();
        var store = Store1518;
        await store.SetValueAsync("t1518.old", "from 1.5.17");
        for (int i = 0; i < 25; i++) await store.AddAsync(new Snippet { Title = "Old " + i, UseCount = 1517 });
        await store.WaitIdleAsync();
        await store.RunAsync(db => { db.Database.ExecuteSqlRaw("PRAGMA user_version = 2"); });
        await store.RunAloneAsync(() => { });
        foreach (var f in Directory.Exists(AppPaths.BackupDirectory) ? Directory.GetFiles(AppPaths.BackupDirectory) : []) File.Delete(f);
        // a backup from a while ago doesn't count, one made just now does
        if (Environment.GetCommandLineArgs().Contains("--debug-v1518-backup-now") || Environment.GetCommandLineArgs().Contains("--debug-v1518-backup-old"))
        {
            Directory.CreateDirectory(AppPaths.BackupDirectory);
            var made = Path.Combine(AppPaths.BackupDirectory, "satchel-20261125-120000-before-update.db");
            File.Copy(AppPaths.DatabasePath, made);
            if (Environment.GetCommandLineArgs().Contains("--debug-v1518-backup-old")) File.SetLastWriteTimeUtc(made, DateTime.UtcNow.AddHours(-3));
        }
        File.WriteAllText(Path.Combine(dir, "before.txt"), "made");
        Environment.Exit(0);
    }

    private static async Task V1518UpgradeAsync(string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        Calm1517();
        var store = Store1518;
        bool now = Environment.GetCommandLineArgs().Contains("--debug-v1518-backup-now");
        await Task.Delay(800);
        Check(log, DatabaseInitializer.AppliedChanges.Count == 0, $"nothing in the database changes ({string.Join(" | ", DatabaseInitializer.AppliedChanges)})");
        var version = store.Run(db => db.Database.SqlQueryRaw<int>("PRAGMA user_version").AsEnumerable().First());
        Check(log, version == 3, $"its version is 3 ({version})");
        var copies = Directory.Exists(AppPaths.BackupDirectory) ? Directory.GetFiles(AppPaths.BackupDirectory, "*-before-upgrade.db") : [];
        Check(log, copies.Length == (now ? 0 : 1), now ? "a backup was just made: no second one" : $"a copy was made first ({copies.Length})");
        if (copies.Length == 1)
        {
            await Task.Delay(500);
            Check(log, Integrity1518(copies[0]) == "ok", "it's whole");
            using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = copies[0], Pooling = false, Mode = SqliteOpenMode.ReadOnly }.ToString());
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM Snippets WHERE UseCount = 1517";
            Check(log, Convert.ToInt32(cmd.ExecuteScalar()) == 25, "with everything");
            cmd.CommandText = "PRAGMA user_version";
            Check(log, Convert.ToInt32(cmd.ExecuteScalar()) == 2, "as it was before");
        }
        Check(log, store.GetValue("t1518.old") == "from 1.5.17" && await store.CountAsync<Snippet>(q => q.Where(s => s.UseCount == 1517)) == 25, "everything is there");
        Check(log, Wal1518() == 0, $"and in the main file ({Wal1518()})");
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1518-upgrade.txt"), log.ToString());
    }
}
#endif
