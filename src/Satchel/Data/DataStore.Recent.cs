using System.Runtime.CompilerServices;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.Data;

/// <summary>2.0.0: "Recently changed" — what you added and changed in any tab lately (noted by <see cref="RecentInterceptor"/>).</summary>
public sealed partial class DataStore
{
    /// <summary>
    /// What was changed since then, newest first: only what's still there, out of any trash, and to be seen as things are shown
    /// just now (private items, private tabs).
    /// </summary>
    public Task<List<RecentChange>> RecentAsync(DateTime since) => RunAsync(db =>
    {
        var rows = db.RecentChanges.AsNoTracking().Where(r => r.ChangedAt >= since)
            .OrderByDescending(r => r.ChangedAt).ThenByDescending(r => r.Id).ToList();
        var live = new HashSet<(string, int)>();
        foreach (var group in rows.GroupBy(r => r.ItemType))
        {
            if (BinKinds.Listed(group.Key) is not { } kind) continue;
            foreach (var id in kind.Live(db, group.Select(r => r.ItemId).Distinct().ToList())) live.Add((group.Key, id));
        }
        return rows.Where(r => live.Contains((r.ItemType, r.ItemId))).ToList();
    });

    /// <summary>What's been on the list for 30 days goes, and the oldest past the most it keeps.</summary>
    public Task<int> PurgeRecentAsync() => RunAsync(db =>
    {
        var before = DateTime.Now.AddDays(-RecentInterceptor.Days);
        int gone = db.RecentChanges.IgnoreQueryFilters().Where(r => r.ChangedAt < before).ExecuteDelete();
        if (db.RecentChanges.IgnoreQueryFilters().Count() > RecentInterceptor.Most)
        {
            var last = db.RecentChanges.IgnoreQueryFilters().OrderByDescending(r => r.ChangedAt).ThenByDescending(r => r.Id)
                .Skip(RecentInterceptor.Most - 1).Select(r => r.Id).First();
            var cut = db.RecentChanges.IgnoreQueryFilters().Where(r => r.Id == last).Select(r => r.ChangedAt).First();
            gone += db.RecentChanges.IgnoreQueryFilters().Where(r => r.ChangedAt < cut || (r.ChangedAt == cut && r.Id < last)).ExecuteDelete();
        }
        return gone;
    });

    /// <summary>Clears the list (the things themselves stay as they are).</summary>
    public Task<int> ClearRecentAsync() => RunAsync(db => db.RecentChanges.IgnoreQueryFilters().ExecuteDelete());
}

/// <summary>
/// 2.0.0: notes what you add and change as it's saved, for "Recently changed": one row per thing, with the time of its last
/// change and its title then. Not noted: what isn't anybody's edit (a refresh, a sync, a page tidying up as it loads, quiet
/// writes: <see cref="DataChanges.IsUpkeep"/>); what a delete into Recently deleted changes on the way; and a save that changes
/// nothing — or nothing but where a thing sits in its list, how often it was used, when it was last opened. Only what the list
/// can show is looked at (<see cref="BinKinds.Listed(Type)"/>). A save goes ahead whatever happens here.
/// </summary>
internal sealed class RecentInterceptor : SaveChangesInterceptor
{
    public static readonly RecentInterceptor Instance = new();

    /// <summary>How long a change stays on the list.</summary>
    public const int Days = 30;

    /// <summary>The most the list keeps (the oldest go first).</summary>
    public const int Most = 5000;

    private sealed record Noted(Entity Thing, BinKind Kind, bool Added);

    private static readonly ConditionalWeakTable<DbContext, List<Noted>> Pending = new();

    /// <summary>What says nothing about the thing itself: a save that changes only these isn't an edit.</summary>
    internal static readonly HashSet<string> Bookkeeping = new(StringComparer.Ordinal)
    {
        nameof(Entity.CreatedAt), nameof(Entity.UpdatedAt), "SortOrder", "ZIndex",
        "LastUsedAt", "UseCount", "LastOpenedAt", "OpenedAt", "OpenCount", "LastVisitedAt", "Visits", "Views", "Streak", "BestStreak",
        "LastPlayedAt", "PlayCount", "LastCheckedAt", "LastSyncAt", "SyncedAt", "LastPull", "LastError", "IsChecking", "IsSyncing",
        "UnreadCount", "NewCount", "IsExpanded", "IsCollapsed", "IsFolded", "Thumb", "Thumbnail", "CoverThumb",
        "WordCount", "NoteCount", "PhotoCount", "ImageCount", "TrackCount", "SheetCount", "IssueCount",
        "QuoteJson", "QuotedAt", "QuoteError", "LastPriceText",
        // into a trash and out of it: it's listed with its last edit again once it's back
        "IsTrashed", "TrashedAt"
    };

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
        Write(eventData.Context);
        return result;
    }

    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Write(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        if (eventData.Context != null) Pending.Remove(eventData.Context);
    }

    private static void Collect(DbContext? context)
    {
        if (context is not AppDbContext db || db.Binning || DataChanges.IsUpkeep) return;
        try
        {
            List<Noted>? noted = null;
            List<EntityEntry>? changed = null;
            var lately = DateTime.Now.AddDays(-1);
            foreach (var e in db.ChangeTracker.Entries())
            {
                if (e.State is not (EntityState.Added or EntityState.Modified) || e.Entity is not Entity thing
                    || BinKinds.Listed(thing.GetType()) is not { } kind) continue;
                // (added again by a tab's Undo: it's been there before, it isn't new)
                if (e.State == EntityState.Added) (noted ??= []).Add(new Noted(thing, kind, thing.CreatedAt >= lately));
                else if (e.Properties.Any(p => p.IsModified && !Bookkeeping.Contains(p.Metadata.Name))) (changed ??= []).Add(e);
            }
            if (changed != null)
                foreach (var e in Edited(db, changed)) (noted ??= []).Add(new Noted((Entity)e.Entity, BinKinds.Listed(e.Entity.GetType())!, false));
            if (noted != null) Pending.AddOrUpdate(db, noted);
        }
        catch (Exception ex)
        {
            App.Log("Recently changed: looking at a save", ex);
        }
    }

    /// <summary>
    /// Those of these with a value that really differs from what's stored (a page saving all it shows as it was changes
    /// nothing). Read with a context of its own, on the same connection and transaction: encrypted values come back as what
    /// they hide, so they compare as they read.
    /// </summary>
    private static List<EntityEntry> Edited(AppDbContext db, List<EntityEntry> changed)
    {
        var edited = new List<EntityEntry>();
        using var side = Side(db);
        foreach (var group in changed.GroupBy(e => e.Entity.GetType()))
        {
            var kind = BinKinds.Listed(group.Key)!;
            var stored = kind.Stored(side, group.Select(e => ((Entity)e.Entity).Id).Distinct().ToList()).ToDictionary(x => x.Id);
            foreach (var e in group)
            {
                if (!stored.TryGetValue(((Entity)e.Entity).Id, out var before))
                {
                    edited.Add(e);
                    continue;
                }
                var was = side.Entry(before);
                if (e.Properties.Any(p => p.IsModified && !Bookkeeping.Contains(p.Metadata.Name)
                                          && !Same(p.CurrentValue, was.Property(p.Metadata.Name).CurrentValue)))
                    edited.Add(e);
            }
        }
        return edited;
    }

    private static bool Same(object? a, object? b) => a is byte[] x && b is byte[] y ? x.AsSpan().SequenceEqual(y) : Equals(a, b);

    private static AppDbContext Side(AppDbContext db)
    {
        var side = new AppDbContext((SqliteConnection)db.Database.GetDbConnection());
        if (db.Database.CurrentTransaction?.GetDbTransaction() is { } tx) side.Database.UseTransaction(tx);
        return side;
    }

    /// <summary>What was saved goes on the list (things just added have their ids now).</summary>
    private static void Write(DbContext? context)
    {
        if (context is not AppDbContext db || !Pending.TryGetValue(db, out var noted)) return;
        Pending.Remove(db);
        try
        {
            var things = noted.Where(n => n.Thing.Id > 0)
                .GroupBy(n => (Type: n.Thing.GetType().Name, n.Thing.Id))
                .Select(g => (g.Key.Type, g.Key.Id, g.Last().Thing, g.Last().Kind, Added: g.Any(n => n.Added)))
                .ToList();
            if (things.Count == 0) return;
            var now = DateTime.Now;
            using var side = Side(db);
            var types = things.Select(t => t.Type).Distinct().ToList();
            var ids = things.Select(t => t.Id).Distinct().ToList();
            var kept = side.RecentChanges.IgnoreQueryFilters().AsTracking().Where(r => types.Contains(r.ItemType) && ids.Contains(r.ItemId)).ToList()
                .GroupBy(r => (r.ItemType, r.ItemId)).ToDictionary(g => g.Key, g => g.First());
            foreach (var t in things)
            {
                var title = t.Kind.Title(t.Thing);
                if (kept.TryGetValue((t.Type, t.Id), out var row))
                {
                    row.ChangedAt = now;
                    row.UpdatedAt = now;
                    row.Title = title;
                    row.Tab = t.Kind.TabFor(t.Thing);
                    row.Added |= t.Added;
                }
                else
                {
                    side.RecentChanges.Add(new RecentChange
                    {
                        ItemType = t.Type, ItemId = t.Id, Tab = t.Kind.TabFor(t.Thing), Title = title, Added = t.Added,
                        ChangedAt = now, CreatedAt = now, UpdatedAt = now
                    });
                }
            }
            side.SaveChanges();
        }
        catch (Exception ex)
        {
            App.Log("Recently changed: keeping a change", ex);
        }
    }
}
