using System.Data;
using System.Diagnostics;
using System.IO;
using Microsoft.Data.Sqlite;
using Satchel.Core;
using Satchel.Security;
using SQLitePCL;

namespace Satchel.Data;

/// <summary>
/// The database file while it's in use (1.5.18). It used to be opened and closed for every single query, so that a flash drive
/// could be pulled out while Satchel sat idle — but closing a file that was opened for writing can take seconds while virus
/// protection looks through it, and the Dashboard alone asks fifty times. Now one connection stays open while there's
/// something to do and is closed a while after the last use, out of the way; at once when Satchel locks, the computer goes to
/// sleep, or something needs the file for itself.
/// <para>Every change still goes into the main file before it counts as done: between two pieces of work satchel.db is whole by
/// itself, and there's nothing in the file beside it.</para>
/// <para>All of it happens with the gate held, except the closing itself: nobody waits for that.</para>
/// </summary>
public sealed partial class DataStore
{
    /// <summary>
    /// How long the file stays open after the last use on a disk that stays in the computer. (The reminders look in every half
    /// minute, so while Satchel is unlocked that's all the time.)
    /// </summary>
    internal static TimeSpan KeepOpen { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>… on one that can be pulled out, and everywhere while Satchel is locked.</summary>
    internal static TimeSpan KeepOpenShort { get; set; } = TimeSpan.FromSeconds(3);

    private readonly Timer _idle;
    private readonly Lazy<bool> _fileCanGo = new(() => DriveKind.CanGo(AppPaths.DataDirectory));
    private SqliteConnection? _connection;
    /// <summary>The connection's count of changed rows when everything was in the main file.</summary>
    private int _changes;
    private long _usedAt;

    private readonly object _closingLock = new();
    private Task _closing = Task.CompletedTask;
    private long _lastClosing = -1;
    private int _openings;

    public DataStore() => _idle = new Timer(_ => OnIdle());

    /// <summary>The database is on a disk that can be pulled out, or on the network.</summary>
    public bool FileCanGo => _fileCanGo.Value;

    /// <summary>How long closing the file took the last time (null = not closed yet).</summary>
    public TimeSpan? LastClosing => Interlocked.Read(ref _lastClosing) is >= 0 and var ticks ? TimeSpan.FromTicks(ticks) : null;

    /// <summary>Whether the file is open just now, and how often it was opened so far.</summary>
    internal bool FileIsOpen => Volatile.Read(ref _connection) != null;
    internal int Openings => Volatile.Read(ref _openings);

#if DEBUG
    /// <summary>Tests: what virus protection does — every closing takes this long.</summary>
    internal static TimeSpan SlowClosing { get; set; }
    /// <summary>Tests: the drive was pulled out.</summary>
    internal static bool DriveGone { get; set; }
#endif

    private TimeSpan Keep => FileCanGo || !Crypto.IsUnlocked ? KeepOpenShort : KeepOpen;

    /// <summary>A piece of work on the open file.</summary>
    private T Work<T>(Func<AppDbContext, T> work)
    {
        if (_connection is { } kept && (kept.State != ConnectionState.Open || !StillThere())) Drop();
        _connection ??= Open();
        bool fine = false;
        try
        {
            T result;
            using (var db = new AppDbContext(_connection)) result = work(db);
            fine = true;
            return result;
        }
        finally
        {
            // After an error the connection isn't trusted any more: the next piece of work opens a new one.
            if (fine && IntoMainFile()) StayOpen();
            else Drop();
        }
    }

    /// <summary>A drive pulled out since the last use: what's open isn't worth anything any more.</summary>
    private bool StillThere()
    {
#if DEBUG
        if (DriveGone) return false;
#endif
        return Environment.TickCount64 - _usedAt < 400 || File.Exists(AppPaths.DatabasePath);
    }

    private SqliteConnection Open()
    {
#if DEBUG
        if (DriveGone) throw new SqliteException("unable to open database file (test)", raw.SQLITE_CANTOPEN);
#endif
        // what Satchel left beside the main file when it was ended in the middle of something
        bool left = LeftBeside();
        var connection = AppDbContext.OpenToKeep();
        try
        {
            // The last connection has the file to itself for a moment while it's closed: asked again after a millisecond or two
            // (the provider itself would wait 150). The first reading also shows that the file is all right.
            raw.sqlite3_busy_timeout(connection.Handle, 3000);
            using (var first = connection.CreateCommand())
            {
                first.CommandText = "PRAGMA schema_version";
                first.ExecuteScalar();
            }
            raw.sqlite3_busy_timeout(connection.Handle, 0);
            if (left) raw.sqlite3_wal_checkpoint_v2(connection.Handle, null!, raw.SQLITE_CHECKPOINT_TRUNCATE, out _, out _);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
        Interlocked.Increment(ref _openings);
        _changes = 0;
        return connection;
    }

    private static bool LeftBeside()
    {
        try { return new FileInfo(AppPaths.DatabasePath + "-wal") is { Exists: true, Length: > 0 }; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// What was just changed is safe on the disk, but in a file beside the main one (satchel.db-wal); this puts it into the main
    /// file, as closing it always did. False = the connection has had it.
    /// </summary>
    private bool IntoMainFile()
    {
        if (_connection is not { State: ConnectionState.Open } c) return false;
        // a transaction nobody finished: closing the connection undoes it
        if (raw.sqlite3_get_autocommit(c.Handle) == 0) return false;
        int changes = raw.sqlite3_total_changes(c.Handle);
        if (changes == _changes) return true;
        int result = raw.sqlite3_wal_checkpoint_v2(c.Handle, null!, raw.SQLITE_CHECKPOINT_TRUNCATE, out _, out _);
        // another program is reading: it's tried again after the next piece of work, and when the file is closed
        if (result == raw.SQLITE_BUSY) return true;
        _changes = changes;
        return result == raw.SQLITE_OK;
    }

    private void StayOpen()
    {
        _usedAt = Environment.TickCount64;
        _idle.Change(Keep, Timeout.InfiniteTimeSpan);
    }

    private void OnIdle()
    {
        // in use: that piece of work sets the time again when it's done
        if (!_gate.Wait(0)) return;
        try
        {
            // used again while this was on its way, or unlocked since (it stays open longer then)
            var left = Keep - TimeSpan.FromMilliseconds(Environment.TickCount64 - _usedAt);
            if (_connection != null && left > TimeSpan.FromMilliseconds(50)) _idle.Change(left, Timeout.InfiniteTimeSpan);
            else Drop();
        }
        catch (Exception ex) { App.Log("Letting go of the database", ex); }
        finally { _gate.Release(); }
    }

    /// <summary>Lets go of the open file; the closing runs out of the way.</summary>
    private void Drop()
    {
        if (_connection is not { } c) return;
        _connection = null;
        _idle.Change(Timeout.Infinite, Timeout.Infinite);
        lock (_closingLock) _closing = Task.WhenAll(_closing, Task.Run(() => Close(c)));
    }

    private void Close(SqliteConnection connection)
    {
        var clock = Stopwatch.StartNew();
        try { connection.Dispose(); }
        catch (Exception ex) { App.Log("Closing the database", ex); }
#if DEBUG
        if (SlowClosing > TimeSpan.Zero) Thread.Sleep(SlowClosing);
#endif
        Interlocked.Exchange(ref _lastClosing, clock.Elapsed.Ticks);
    }

    private Task Closing()
    {
        lock (_closingLock) return _closing;
    }

    /// <summary>Closes the file now (locking, the computer going to sleep). The next piece of work opens it again.</summary>
    public async Task LetGoAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try { Drop(); }
        finally { _gate.Release(); }
    }

    /// <summary>Something that needs the file for itself (a restore, compacting): it's closed first, all the way.</summary>
    public async Task RunAloneAsync(Action work)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            Drop();
            await Closing().ConfigureAwait(false);
            await Task.Run(work).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Failed?.Invoke(ex);
            throw;
        }
        finally { _gate.Release(); }
    }

    /// <summary>Satchel is closing: the file is closed, and that's waited for (not for ever).</summary>
    public void Close(TimeSpan wait)
    {
        if (!_gate.Wait(wait)) return;
        try { Drop(); }
        finally { _gate.Release(); }
        Closing().Wait(wait);
    }
}
