using Microsoft.EntityFrameworkCore;
using Satchel.Models;

namespace Satchel.Data;

/// <summary>
/// Single entry point for database work. Operations run one at a time on a background thread,
/// each with a short-lived DbContext, so the UI never blocks on (slow) flash-drive I/O.
/// The file itself stays open between them for a while (DataStore.File.cs, 1.5.18).
/// </summary>
public sealed partial class DataStore
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public event Action<Exception>? Failed;

#if DEBUG
    /// <summary>Debug probes (1.5.0): while on, the store remembers who holds the database and since when.</summary>
    public static volatile bool TraceHolders;
    private volatile string? _holder;
    private long _holderSince;
    public (string? Who, double Ms) CurrentHolder =>
        _holder is { } who ? (who, (System.Diagnostics.Stopwatch.GetTimestamp() - Interlocked.Read(ref _holderSince)) * 1000.0 / System.Diagnostics.Stopwatch.Frequency) : (null, 0);
    private static string? Caller() => TraceHolders ? new System.Diagnostics.StackTrace(false).ToString() : null;
    private void Hold(string? who)
    {
        if (who == null) return;
        Interlocked.Exchange(ref _holderSince, System.Diagnostics.Stopwatch.GetTimestamp());
        _holder = who;
    }

    /// <summary>Every call while <see cref="TraceHolders"/> is on: who, when it asked, got the database and let it go.</summary>
    public sealed record DbCall(string Who, long Called, long Acquired, long Released);
    public static readonly System.Collections.Concurrent.ConcurrentQueue<DbCall> Calls = new();
    private static long Now() => System.Diagnostics.Stopwatch.GetTimestamp();
#endif

    public async Task<T> RunAsync<T>(Func<AppDbContext, T> work)
    {
#if DEBUG
        var who = Caller();
        long called = Now(), acquired = 0;
#endif
        // ConfigureAwait(false): the gate is released on the worker thread. If the release had to wait for the UI thread,
        // a synchronous Run() on the UI thread (settings saves) would deadlock against an operation in flight.
        // Callers still resume on their own (UI) context when they await this task.
        await _gate.WaitAsync().ConfigureAwait(false);
#if DEBUG
        Hold(who);
        acquired = Now();
#endif
        try
        {
            return await Task.Run(() => Work(work)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Failed?.Invoke(ex);
            throw;
        }
        finally
        {
#if DEBUG
            _holder = null;
            if (who != null) Calls.Enqueue(new DbCall(who, called, acquired, Now()));
#endif
            _gate.Release();
        }
    }

    public Task RunAsync(Action<AppDbContext> work) => RunAsync(db => { work(db); return true; });

    public T Run<T>(Func<AppDbContext, T> work)
    {
#if DEBUG
        var who = Caller();
        long called = Now(), acquired = 0;
#endif
        _gate.Wait();
#if DEBUG
        Hold(who);
        acquired = Now();
#endif
        try
        {
            return Work(work);
        }
        finally
        {
#if DEBUG
            _holder = null;
            if (who != null) Calls.Enqueue(new DbCall("(sync) " + who, called, acquired, Now()));
#endif
            _gate.Release();
        }
    }

    /// <summary>Waits until in-flight operations finish (used before locking).</summary>
    public async Task WaitIdleAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(true);
        _gate.Release();
    }

    public Task<List<T>> ListAsync<T>(Func<IQueryable<T>, IQueryable<T>>? query = null) where T : class =>
        RunAsync(db =>
        {
            IQueryable<T> q = db.Set<T>();
            return (query?.Invoke(q) ?? q).ToList();
        });

    public Task<T?> FindAsync<T>(int id) where T : Entity =>
        RunAsync(db => db.Set<T>().FirstOrDefault(e => e.Id == id));

    public Task<int> CountAsync<T>(Func<IQueryable<T>, IQueryable<T>>? query = null) where T : class =>
        RunAsync(db =>
        {
            IQueryable<T> q = db.Set<T>();
            return (query?.Invoke(q) ?? q).Count();
        });

    public Task AddAsync<T>(T entity) where T : class =>
        RunAsync(db => { db.Add(entity); db.SaveChanges(); });

    public Task AddRangeAsync<T>(IEnumerable<T> entities) where T : class
    {
        var list = entities.ToList();
        return RunAsync(db => { db.AddRange(list); db.SaveChanges(); });
    }

    public Task UpdateAsync<T>(T entity) where T : class =>
        RunAsync(db => { db.Update(entity); db.SaveChanges(); });

    public Task UpdateRangeAsync<T>(IEnumerable<T> entities) where T : class
    {
        var list = entities.ToList();
        if (list.Count == 0) return Task.CompletedTask;
        return RunAsync(db => { db.UpdateRange(list); db.SaveChanges(); });
    }

    /// <summary>Writes only these columns of an entity (1.5.7) — for a copy that didn't read everything (a list's), so what it
    /// lacks isn't written over what's stored. The context reads untracked, so the entity is attached and the columns marked.</summary>
    public Task SaveColumnsAsync<T>(T entity, IEnumerable<string> columns) where T : Entity
    {
        var names = columns.Distinct().ToList();
        if (entity.Id == 0 || names.Count == 0) return Task.CompletedTask;
        return RunAsync(db =>
        {
            db.Attach(entity);
            foreach (var name in names) db.Entry(entity).Property(name).IsModified = true;
            db.SaveChanges();
        });
    }

    /// <summary>
    /// Deletes it. 2.0.0: a kind of thing "Recently deleted" keeps (<see cref="BinKinds"/>) goes there for 30 days, with what goes
    /// with it; anything else is deleted for good, as before. <see cref="DeleteForGoodAsync"/> deletes for good whatever it is.
    /// </summary>
    public Task DeleteAsync<T>(T entity) where T : class =>
        entity is Entity thing && BinKinds.Of(thing.GetType()) != null
            ? BinAsync(thing, db => { db.Remove(entity); db.SaveChanges(); })
            : DeleteForGoodAsync(entity);

    /// <inheritdoc cref="DeleteAsync{T}(T)"/>
    public Task DeleteRangeAsync<T>(IEnumerable<T> entities) where T : class
    {
        var list = entities.ToList();
        if (list.Count == 0) return Task.CompletedTask;
        if (list[0] is Entity first && BinKinds.Of(first.GetType()) != null)
            return BinAsync(list.OfType<Entity>().ToList(), db => { db.RemoveRange(list); db.SaveChanges(); });
        return DeleteRangeForGoodAsync(list);
    }

    /// <summary>Updates only the SortOrder column for a set of entities (fast reorder persistence).</summary>
    public Task SaveOrderAsync<T>(IEnumerable<T> entities, Func<T, double> order) where T : Entity
    {
        var list = entities.Select(e => (e.Id, Order: order(e))).Where(x => x.Id != 0).ToList();
        if (list.Count == 0) return Task.CompletedTask;
        return RunAsync(db =>
        {
            foreach (var (id, value) in list)
                db.Set<T>().Where(e => e.Id == id).ExecuteUpdate(s => s.SetProperty(e => EF.Property<double>(e, "SortOrder"), value));
        });
    }

    // ----- encrypted small values (need the vault to be unlocked) -----

    public Task<string?> GetSecureAsync(string key) =>
        RunAsync(db => db.SecureValues.IgnoreQueryFilters().FirstOrDefault(v => v.Key == key)?.Value);

    public Task SetSecureAsync(string key, string? value) => RunAsync(db =>
    {
        var existing = db.SecureValues.IgnoreQueryFilters().AsTracking().FirstOrDefault(v => v.Key == key);
        if (value == null)
        {
            if (existing != null) db.SecureValues.Remove(existing);
        }
        else if (existing == null)
        {
            db.SecureValues.Add(new SecureValue { Key = key, Value = value });
        }
        else
        {
            existing.Value = value;
            existing.UpdatedAt = DateTime.Now;
        }
        db.SaveChanges();
    });

    // ----- key/value (plain text, usable while locked) -----

    public string? GetValue(string key) => Run(db => db.KeyValues.FirstOrDefault(k => k.Key == key)?.Value);

    public void SetValue(string key, string? value) => Run(db => WriteValue(db, key, value));

    /// <summary>Same as <see cref="SetValue"/> without blocking the calling (UI) thread.</summary>
    public Task SetValueAsync(string key, string? value) => RunAsync(db => WriteValue(db, key, value));

    private static bool WriteValue(AppDbContext db, string key, string? value)
    {
        var existing = db.KeyValues.AsTracking().FirstOrDefault(k => k.Key == key);
        if (value == null)
        {
            if (existing != null) db.KeyValues.Remove(existing);
        }
        else if (existing == null)
        {
            db.KeyValues.Add(new KeyValue { Key = key, Value = value });
        }
        else
        {
            existing.Value = value;
        }
        db.SaveChanges();
        return true;
    }
}
