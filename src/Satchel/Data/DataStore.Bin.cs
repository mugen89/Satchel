using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Satchel.Models;

namespace Satchel.Data;

/// <summary>2.0.0: "Recently deleted" — deleting with what it takes kept for 30 days, and putting it back (<see cref="Bin"/>).</summary>
public sealed partial class DataStore
{
    /// <summary>
    /// Runs a delete and keeps what it took in "Recently deleted": <paramref name="main"/> is what's deleted (a thing, or a
    /// list of them) — its title, kind and tab are what the list shows. Everything the work deletes, changes or adds goes into
    /// the one entry (what goes with it, links set to nothing…), so putting it back puts all of it back. Gives the entry's id
    /// (null when nothing was deleted, or the thing isn't a kind the bin keeps: then it's deleted for good, as before).
    /// </summary>
    /// <param name="title">The entry's title, when the things' own don't say it (after 1.6.2: "Tidy-up: 1,234 videos").</param>
    public Task<int?> BinAsync(object main, Action<AppDbContext> work, string? title = null) =>
        RunAsync(db => BinCore(db, main, d => { work(d); return true; }, title).Entry);

    /// <inheritdoc cref="BinAsync(object, Action{AppDbContext})"/>
    public async Task<T> BinAsync<T>(object main, Func<AppDbContext, T> work) => (await RunAsync(db => BinCore(db, main, work))).Result;

    /// <summary>Deletes it, and that's it: nothing goes to "Recently deleted" (taking back what was just added, emptying a trash).</summary>
    public Task DeleteForGoodAsync<T>(T entity) where T : class =>
        RunAsync(db => { db.Remove(entity); db.SaveChanges(); });

    /// <inheritdoc cref="DeleteForGoodAsync{T}(T)"/>
    public Task DeleteRangeForGoodAsync<T>(IEnumerable<T> entities) where T : class
    {
        var list = entities.ToList();
        if (list.Count == 0) return Task.CompletedTask;
        return RunAsync(db => { db.RemoveRange(list); db.SaveChanges(); });
    }

    private static (T Result, int? Entry) BinCore<T>(AppDbContext db, object main, Func<AppDbContext, T> work, string? title = null)
    {
        List<Entity> things = main switch
        {
            Entity one => [one],
            IEnumerable<Entity> many => many.ToList(),
            _ => []
        };
        var kind = things.Count > 0 ? BinKinds.Of(things[0].GetType()) : null;
        if (kind == null) return (work(db), null);

        var connection = (SqliteConnection)db.Database.GetDbConnection();
        // what the list shows of it, while it's there to be read
        var titles = things.Select(t => (BinKinds.Of(t.GetType()) ?? kind).Title(t)).ToList();
        bool hidden = Hidden(connection, things);
        long bits = things.Select(t => (BinKinds.Of(t.GetType()) ?? kind).BitsFor(t)).Aggregate(0L, (a, b) => a | b);

        using var transaction = db.Database.BeginTransaction();
        var tx = (SqliteTransaction)transaction.GetDbTransaction();
        Bin.Arm(connection, tx);
        // (what the delete changes on the way — tasks left in no list — isn't anybody's edit: not in Recently changed)
        db.Binning = true;
        T result;
        try { result = work(db); }
        finally { db.Binning = false; }
        var (_, deleted, size) = Bin.Measure(connection, tx);
        int? id = null;
        if (deleted > 0)
        {
            var entry = new BinEntry
            {
                Tab = kind.TabFor(things[0]),
                TabBits = bits,
                ItemType = things[0].GetType().Name,
                ItemIds = "," + string.Join(",", things.Select(t => t.Id)) + ",",
                Count = things.Count,
                Title = title ?? titles.Count switch
                {
                    1 => titles[0],
                    2 => $"{titles[0]} and {titles[1]}",
                    _ => $"{titles[0]}, {titles[1]} and {titles.Count - 2} more"
                },
                Rows = deleted,
                Size = size,
                IsPrivate = hidden
            };
            db.BinEntries.Add(entry);
            db.SaveChanges();
            Bin.Keep(connection, tx, entry.Id);
            id = entry.Id;
        }
        Bin.Disarm(connection, tx);
        PurgeCore(db, connection, tx);
        transaction.Commit();
        if (id is int kept) BinTracker.Note(things, kept);
        return (result, id);
    }

    /// <summary>
    /// Whether it's private as things are shown with private items hidden: its own flag, or what it belongs to (a sticky
    /// note on a private board) — asked of the tables' own filters, with a context that sees what's there with private items
    /// hidden. (Its tab being private is the entry's <see cref="BinEntry.TabBits"/>: that's looked at as the list is read.)
    /// </summary>
    private static bool Hidden(SqliteConnection connection, IReadOnlyList<Entity> things)
    {
        if (things.Any(t => t.IsPrivate)) return true;
        using var strict = AppDbContext.Strict(connection);
        return things.Any(t => t.Id > 0 && BinKinds.Of(t.GetType()) is { } k && !k.Visible(strict, t.Id));
    }

    /// <summary>What's been in "Recently deleted" for 30 days goes for good.</summary>
    public Task<int> PurgeBinAsync() => RunAsync(db =>
    {
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        return PurgeCore(db, connection, null);
    });

    private static int PurgeCore(AppDbContext db, SqliteConnection connection, SqliteTransaction? tx)
    {
        var cutoff = DateTime.Now.AddDays(-Bin.Days);
        int gone = db.BinEntries.IgnoreQueryFilters().Where(e => e.DeletedAt < cutoff).ExecuteDelete();
        if (gone > 0) Bin.Tidy(connection, tx);
        return gone;
    }

    /// <summary>Takes things out of "Recently deleted" for good.</summary>
    public Task DeleteFromBinAsync(IReadOnlyCollection<int> ids) => RunAsync(db =>
    {
        if (ids.Count == 0) return;
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        db.BinEntries.IgnoreQueryFilters().Where(e => ids.Contains(e.Id)).ExecuteDelete();
        Bin.Tidy(connection, null);
    });

    /// <summary>What a table's rows are called in the list ("Boards" → "board").</summary>
    private static string? KindOfTable(AppDbContext db, string table) =>
        db.Model.GetEntityTypes().FirstOrDefault(t => string.Equals(t.GetTableName(), table, StringComparison.OrdinalIgnoreCase))?.ClrType is { } type
            ? BinKinds.Of(type)?.One
            : null;

    private static IReadOnlySet<string>? _sealed;

    /// <summary>The encrypted columns, as "Table.Column": what's marked [Encrypted] in the model.</summary>
    private static IReadOnlySet<string> SealedColumns(AppDbContext db)
    {
        if (_sealed is { } known) return known;
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var type in db.Model.GetEntityTypes())
        {
            if (type.GetTableName() is not { } table) continue;
            foreach (var p in type.GetProperties())
                if (p.PropertyInfo?.GetCustomAttribute<EncryptedAttribute>() != null)
                    set.Add(table + "." + p.GetColumnName());
        }
        return _sealed = set;
    }

    /// <summary>
    /// What putting something back did: the entry (its tab, what it was), the tables written (the pages that show them read
    /// again) — or why it couldn't come back (then nothing changed), with what it belongs to when that's gone ("board").
    /// </summary>
    public sealed record BinRestored(BinEntry? Entry, IReadOnlyCollection<string> Tables, string? Problem = null, string? Missing = null);

    /// <summary>Puts a deleted thing back as it was, with its own id, and takes it out of "Recently deleted".</summary>
    public Task<BinRestored> RestoreFromBinAsync(int entryId) => RunAsync(db =>
    {
        var entry = db.BinEntries.IgnoreQueryFilters().FirstOrDefault(e => e.Id == entryId);
        if (entry == null) return new BinRestored(null, [], "It isn't in Recently deleted any more.");
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        try
        {
            using var transaction = db.Database.BeginTransaction();
            var tx = (SqliteTransaction)transaction.GetDbTransaction();
            var tables = Bin.Restore(connection, tx, entryId, SealedColumns(db));
            // the entry goes (through EF, so other windows hear of it)
            db.BinEntries.IgnoreQueryFilters().Where(e => e.Id == entryId).ExecuteDelete();
            Bin.Forget(connection, tx, entryId);
            transaction.Commit();
            return new BinRestored(entry, tables);
        }
        catch (Bin.RestoreException ex)
        {
            // what it belonged to is gone: said as the list says it ("board"), when it's a kind the bin knows
            var word = ex.Missing is { } table ? KindOfTable(db, table) : null;
            return new BinRestored(entry, [], word != null ? $"Its {word} has been deleted since." : ex.Message, word ?? ex.Missing);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            // a rule of the database said no (checked as it was about to be saved): nothing changed
            App.Log("Putting back from Recently deleted", ex);
            return new BinRestored(entry, [], "It can't come back as it was.");
        }
    });
}

/// <summary>
/// 2.0.0: things just deleted into "Recently deleted". A tab's own Undo adds them again — the very object (its id set to 0
/// for a new one), or a copy with its own id: then it's back, and its entry goes (<see cref="BinInterceptor"/>), or the list
/// would offer it twice. (Ids aren't used again: a thing added with the id of one deleted is that one, back.)
/// </summary>
internal static class BinTracker
{
    private static readonly ConditionalWeakTable<object, StrongBox<int>> Binned = new();
    private static readonly ConcurrentDictionary<(Type Type, int Id), int> ById = new();
    private static volatile bool _any;

    public static void Note(IEnumerable<Entity> things, int entry)
    {
        foreach (var t in things)
        {
            Binned.AddOrUpdate(t, new StrongBox<int>(entry));
            if (t.Id > 0) ById[(t.GetType(), t.Id)] = entry;
        }
        _any = true;
    }

    /// <summary>The entries of things being added again, taken off the list.</summary>
    public static List<int>? Back(DbContext db)
    {
        if (!_any) return null;
        List<int>? back = null;
        foreach (var e in db.ChangeTracker.Entries())
        {
            if (e.State != EntityState.Added || e.Entity is not Entity thing) continue;
            if (Binned.TryGetValue(thing, out var box))
            {
                Binned.Remove(thing);
                (back ??= []).Add(box.Value);
            }
            else if (thing.Id > 0 && ById.TryRemove((thing.GetType(), thing.Id), out var entry))
                (back ??= []).Add(entry);
        }
        return back;
    }
}

/// <summary>2.0.0: something just deleted is added again by its tab's Undo: its entry leaves "Recently deleted".</summary>
internal sealed class BinInterceptor : SaveChangesInterceptor
{
    public static readonly BinInterceptor Instance = new();

    private static readonly ConditionalWeakTable<DbContext, List<int>> Pending = new();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Collect(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Drop(eventData.Context);
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Drop(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        if (eventData.Context != null) Pending.Remove(eventData.Context);
    }

    private static void Collect(DbContext? db)
    {
        if (db == null || BinTracker.Back(db) is not { Count: > 0 } back) return;
        Pending.AddOrUpdate(db, back);
    }

    private static void Drop(DbContext? db)
    {
        if (db == null || !Pending.TryGetValue(db, out var back)) return;
        Pending.Remove(db);
        if (db is not AppDbContext app) return;
        try
        {
            var ids = back.Distinct().ToList();
            // (through EF, so other windows hear of it; what they kept goes with them)
            app.BinEntries.IgnoreQueryFilters().Where(e => ids.Contains(e.Id)).ExecuteDelete();
            Bin.Tidy((SqliteConnection)db.Database.GetDbConnection(), db.Database.CurrentTransaction?.GetDbTransaction() as SqliteTransaction);
        }
        catch (Exception ex)
        {
            // what was added is saved: only its entry stays in the list (it can't be put back twice: it's there)
            App.Log("Recently deleted: an Undo", ex);
        }
    }
}
