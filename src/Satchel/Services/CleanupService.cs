using System.Globalization;
using System.Windows.Threading;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.ViewModels;

namespace Satchel.Services;

/// <summary>2.0.0: the kinds of things the clean-up pass looks at, in the order it shows them.</summary>
public enum StaleKind { Task, Feed, Channel, Bookmark, Note }

/// <summary>2.0.0: one thing that went stale — what it is, and why it's on the list.</summary>
public sealed class StaleThing
{
    public required StaleKind Kind { get; init; }
    public required int Id { get; init; }
    public required string Title { get; init; }
    /// <summary>Why it's here: "Overdue since 3 Oct — 9 weeks".</summary>
    public required string Why { get; init; }
    /// <summary>Where it is: a task's list, a bookmark's group, "Podcast".</summary>
    public string Where { get; init; } = "";
    /// <summary>How long it's been like this (the longest first).</summary>
    public DateTime Since { get; init; }
    /// <summary>A task that repeats: putting it away moves it to its next date from today, rather than taking the date off.</summary>
    public bool Repeats { get; init; }
}

/// <summary>
/// 2.0.0: "A clean-up pass" — what went stale: tasks overdue for weeks, feeds you don't read (or that went quiet), channels
/// you stopped watching, bookmarks never opened and notes untouched for a year. Each can be kept (it isn't asked about again
/// for half a year) or put away the way its tab puts things away. Once a month a note in the bell says how many there are.
/// </summary>
public sealed class CleanupService
{
    /// <summary>A task overdue this long is stale.</summary>
    public static readonly TimeSpan TaskOverdue = TimeSpan.FromDays(21);
    /// <summary>A feed with posts in this time and none of them read is stale.</summary>
    public static readonly TimeSpan FeedUnread = TimeSpan.FromDays(60);
    /// <summary>... and one with nothing new in this time (it went quiet, or stopped working).</summary>
    public static readonly TimeSpan FeedQuiet = TimeSpan.FromDays(180);
    /// <summary>A channel with videos in this time and none of them watched is stale.</summary>
    public static readonly TimeSpan ChannelUnwatched = TimeSpan.FromDays(90);
    /// <summary>A bookmark saved this long ago and never opened is stale.</summary>
    public static readonly TimeSpan BookmarkUnopened = TimeSpan.FromDays(180);
    /// <summary>A note untouched this long is stale.</summary>
    public static readonly TimeSpan NoteUntouched = TimeSpan.FromDays(365);
    /// <summary>Kept things aren't asked about again for this long.</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromDays(182);
    /// <summary>The monthly note comes this long after the last pass.</summary>
    public static readonly TimeSpan Monthly = TimeSpan.FromDays(30);

    /// <summary>The fewest posts (videos) in the time above for a feed (channel) to count as not read (watched).</summary>
    private const int FewestPosts = 5, FewestVideos = 3;

    private readonly DataStore _store;
    private readonly SettingsService _settings;
    private readonly NotificationService _notifications;
    private DispatcherTimer? _timer;

    public CleanupService(DataStore store, SettingsService settings, NotificationService notifications)
    {
        _store = store;
        _settings = settings;
        _notifications = notifications;
    }

    /// <summary>The word for a kind, as kept in <see cref="CleanupMark.Kind"/>.</summary>
    public static string Word(StaleKind kind) => kind switch
    {
        StaleKind.Task => "task",
        StaleKind.Feed => "feed",
        StaleKind.Channel => "channel",
        StaleKind.Bookmark => "bookmark",
        _ => "note"
    };

    /// <summary>The tab a kind lives in (its key).</summary>
    public static string TabOf(StaleKind kind) => kind switch
    {
        StaleKind.Task => "Tasks",
        StaleKind.Feed => "Feeds",
        StaleKind.Channel => "Videos",
        StaleKind.Bookmark => "Bookmarks",
        _ => "Notes"
    };

    /// <summary>The tables a change to a kind writes (for the pages that show them).</summary>
    public static IReadOnlyList<string> TablesOf(StaleKind kind) => kind switch
    {
        StaleKind.Task => ["Tasks"],
        StaleKind.Feed => ["Feeds", "FeedItems"],
        StaleKind.Channel => ["VideoChannels", "Videos", "VideoNotes"],
        StaleKind.Bookmark => ["Bookmarks"],
        _ => ["Notes"]
    };

    // ----- what went stale -----

    /// <summary>
    /// Everything stale just now, as things are shown (private ones hidden as everywhere), the longest stale first in each kind.
    /// A tab taken off the sidebar isn't asked about.
    /// </summary>
    public async Task<List<StaleThing>> ScanAsync(DateTime? now = null)
    {
        var off = ShellViewModel.HiddenKeys(_settings.Current.HiddenTabs);
        var list = await _store.RunAsync(db => Scan(db, now ?? DateTime.Now));
        list.RemoveAll(t => off.Contains(TabOf(t.Kind)) || PrivacyState.IsTabHidden(TabOf(t.Kind)));
        return list;
    }

    private static List<StaleThing> Scan(AppDbContext db, DateTime now)
    {
        var keptSince = now - KeepFor;
        var kept = db.CleanupMarks.AsNoTracking().Where(m => m.KeptAt >= keptSince).Select(m => new { m.Kind, m.ItemId }).ToList()
            .Select(m => (m.Kind, m.ItemId)).ToHashSet();
        bool Kept(StaleKind kind, int id) => kept.Contains((Word(kind), id));
        var list = new List<StaleThing>();

        // tasks overdue for weeks (not done)
        var overdue = now.Date - TaskOverdue;
        var lists = db.TaskLists.AsNoTracking().Select(l => new { l.Id, l.Name }).ToList().ToDictionary(l => l.Id, l => l.Name);
        foreach (var t in db.Tasks.AsNoTracking().Where(t => t.State != TaskState.Done && t.DueDate != null && t.DueDate < overdue)
                     .Select(t => new { t.Id, t.Title, t.DueDate, t.ListId, t.Repeat }).ToList().OrderBy(t => t.DueDate))
        {
            if (Kept(StaleKind.Task, t.Id)) continue;
            var due = t.DueDate!.Value;
            bool repeats = !string.IsNullOrWhiteSpace(t.Repeat);
            var where = t.ListId is int l && lists.TryGetValue(l, out var name) ? name.Trim() : "";
            if (repeats) where = where.Length > 0 ? $"{where} · {TaskRepeat.Describe(t.Repeat)}" : TaskRepeat.Describe(t.Repeat);
            list.Add(new StaleThing
            {
                Kind = StaleKind.Task, Id = t.Id, Title = Name(t.Title, "Untitled task"), Since = due, Repeats = repeats,
                Why = $"Overdue since {Format.Date(due)} — {Weeks(now.Date - due.Date)}", Where = where
            });
        }

        // feeds: posts lately and none read, or nothing new for half a year
        var unreadSince = now - FeedUnread;
        var quietSince = now - FeedQuiet;
        var feeds = db.Feeds.AsNoTracking().Select(f => new { f.Id, f.Title, f.Kind, f.CreatedAt }).ToList();
        var posts = db.FeedItems.AsNoTracking()
            .Select(i => new { i.FeedId, i.PublishedAt, i.CreatedAt, Opened = i.IsRead || i.IsPlayed || i.IsStarred || i.Position > 0 })
            .ToList().GroupBy(i => i.FeedId).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var f in feeds)
        {
            if (Kept(StaleKind.Feed, f.Id) || f.CreatedAt > unreadSince) continue;
            var items = posts.TryGetValue(f.Id, out var found) ? found : [];
            bool podcast = f.Kind == FeedKind.Podcast;
            var recent = items.Where(i => (i.PublishedAt ?? i.CreatedAt) >= unreadSince).ToList();
            DateTime? newest = items.Count == 0 ? null : items.Max(i => i.PublishedAt ?? i.CreatedAt);
            if (recent.Count >= FewestPosts && !recent.Any(i => i.Opened))
            {
                var lastOpened = items.Where(i => i.Opened).Select(i => (DateTime?)(i.PublishedAt ?? i.CreatedAt)).Max();
                list.Add(new StaleThing
                {
                    Kind = StaleKind.Feed, Id = f.Id, Title = Name(f.Title, "Untitled feed"), Since = lastOpened ?? f.CreatedAt,
                    Why = $"{recent.Count} {(podcast ? "episodes" : "posts")} in two months, none {(podcast ? "played" : "read")}",
                    Where = podcast ? "Podcast" : "Feed"
                });
            }
            else if (f.CreatedAt <= quietSince && (newest == null || newest < quietSince))
            {
                list.Add(new StaleThing
                {
                    Kind = StaleKind.Feed, Id = f.Id, Title = Name(f.Title, "Untitled feed"), Since = newest ?? f.CreatedAt,
                    Why = newest is { } n ? $"Nothing new since {Format.Date(n)}" : "Nothing in it yet, after half a year",
                    Where = podcast ? "Podcast" : "Feed"
                });
            }
        }

        // channels: videos lately and none watched
        var watchedSince = now - ChannelUnwatched;
        var channels = db.VideoChannels.AsNoTracking().Select(c => new { c.Id, c.Title, c.CreatedAt }).ToList();
        var videos = db.Videos.AsNoTracking().Where(v => v.ChannelId != null)
            .Select(v => new { ChannelId = v.ChannelId!.Value, v.PublishedAt, v.CreatedAt, v.WatchedAt })
            .ToList().GroupBy(v => v.ChannelId).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var c in channels)
        {
            if (Kept(StaleKind.Channel, c.Id) || c.CreatedAt > watchedSince) continue;
            var all = videos.TryGetValue(c.Id, out var found) ? found : [];
            var recent = all.Where(v => (v.PublishedAt ?? v.CreatedAt) >= watchedSince).ToList();
            var lastWatched = all.Max(v => v.WatchedAt);
            if (recent.Count < FewestVideos || lastWatched >= watchedSince) continue;
            list.Add(new StaleThing
            {
                Kind = StaleKind.Channel, Id = c.Id, Title = Name(c.Title, "Untitled channel"), Since = lastWatched ?? c.CreatedAt,
                Why = $"{recent.Count} videos in three months, none watched" + (lastWatched is { } w ? $" (the last on {Format.Date(w)})" : ""),
                Where = "Channel"
            });
        }

        // bookmarks never opened (not the favourites)
        var savedBefore = now - BookmarkUnopened;
        foreach (var b in db.Bookmarks.AsNoTracking().Where(b => b.Visits == 0 && b.LastVisitedAt == null && !b.IsFavorite && b.CreatedAt <= savedBefore)
                     .Select(b => new { b.Id, b.Title, b.Url, b.Folder, b.CreatedAt }).ToList().OrderBy(b => b.CreatedAt))
        {
            if (Kept(StaleKind.Bookmark, b.Id)) continue;
            list.Add(new StaleThing
            {
                Kind = StaleKind.Bookmark, Id = b.Id, Title = Name(b.Title, Name(b.Url, "Untitled bookmark")), Since = b.CreatedAt,
                Why = $"Never opened — saved {Format.Date(b.CreatedAt)}", Where = b.Folder.Trim()
            });
        }

        // notes untouched for a year (not pinned, archived, in the trash, or a journal page)
        var touchedBefore = now - NoteUntouched;
        foreach (var n in db.Notes.AsNoTracking()
                     .Where(n => !n.IsArchived && !n.IsTrashed && !n.IsPinned && n.Type != NoteType.Journal && n.UpdatedAt <= touchedBefore)
                     .Select(n => new { n.Id, n.Title, n.Type, n.JournalDate, n.UpdatedAt }).ToList().OrderBy(n => n.UpdatedAt))
        {
            if (Kept(StaleKind.Note, n.Id)) continue;
            list.Add(new StaleThing
            {
                Kind = StaleKind.Note, Id = n.Id, Since = n.UpdatedAt, Why = $"Untouched since {Format.Date(n.UpdatedAt)}",
                Title = new Note { Title = n.Title, Type = n.Type, JournalDate = n.JournalDate }.DisplayTitle
            });
        }
        return list;
    }

    private static string Name(string? text, string fallback) => string.IsNullOrWhiteSpace(text) ? fallback : text.Trim();

    private static string Weeks(TimeSpan span)
    {
        int weeks = (int)(span.TotalDays / 7);
        if (weeks >= 9) return Months(span);
        return weeks == 1 ? "a week" : $"{weeks} weeks";
    }

    private static string Months(TimeSpan span)
    {
        int months = (int)(span.TotalDays / 30.4);
        if (months >= 24) return $"{months / 12} years";
        return months <= 1 ? "a month" : $"{months} months";
    }

    // ----- keep -----

    /// <summary>Keeps them: they aren't asked about again for <see cref="KeepFor"/>. Gives what undoes it.</summary>
    public async Task<Func<Task>> KeepAsync(IReadOnlyCollection<StaleThing> things)
    {
        var keys = things.Select(t => (Kind: Word(t.Kind), t.Id)).Distinct().ToList();
        var before = await _store.RunAsync(db =>
        {
            var words = keys.Select(k => k.Kind).Distinct().ToList();
            var ids = keys.Select(k => k.Id).Distinct().ToList();
            var marks = db.CleanupMarks.AsTracking().Where(m => words.Contains(m.Kind) && ids.Contains(m.ItemId)).ToList()
                .Where(m => keys.Contains((m.Kind, m.ItemId))).ToList();
            var old = marks.ToDictionary(m => (m.Kind, m.ItemId), m => m.KeptAt);
            var now = DateTime.Now;
            foreach (var key in keys)
            {
                if (marks.FirstOrDefault(m => m.Kind == key.Kind && m.ItemId == key.Id) is { } mark) mark.KeptAt = now;
                else db.CleanupMarks.Add(new CleanupMark { Kind = key.Kind, ItemId = key.Id, KeptAt = now });
            }
            db.SaveChanges();
            return old;
        });
        return () => _store.RunAsync(db =>
        {
            var words = keys.Select(k => k.Kind).Distinct().ToList();
            var ids = keys.Select(k => k.Id).Distinct().ToList();
            foreach (var mark in db.CleanupMarks.AsTracking().Where(m => words.Contains(m.Kind) && ids.Contains(m.ItemId)).ToList())
            {
                if (!keys.Contains((mark.Kind, mark.ItemId))) continue;
                if (before.TryGetValue((mark.Kind, mark.ItemId), out var was)) mark.KeptAt = was;
                else db.CleanupMarks.Remove(mark);
            }
            db.SaveChanges();
        });
    }

    /// <summary>Marks of things kept long ago (or gone since) go.</summary>
    public Task<int> PurgeMarksAsync() => _store.RunAsync(db =>
    {
        var before = DateTime.Now - KeepFor;
        return db.CleanupMarks.Where(m => m.KeptAt < before).ExecuteDelete();
    });

    // ----- put away -----

    /// <summary>What putting it away is called: "Archive", "No date" ("Catch up" for a task that repeats), "Unfollow".</summary>
    public static string PutAwayText(StaleThing thing) => thing.Kind switch
    {
        StaleKind.Task => thing.Repeats ? "Catch up" : "No date",
        StaleKind.Feed or StaleKind.Channel => "Unfollow",
        _ => "Archive"
    };

    /// <summary>What putting it away does, for its button's tooltip.</summary>
    public static string PutAwayTip(StaleThing thing) => thing.Kind switch
    {
        StaleKind.Task when thing.Repeats => "It repeats: move it to its next date from today (the ones missed are skipped)",
        StaleKind.Task => "Take the date off: it stays in its list, no longer overdue",
        StaleKind.Feed => "Stop following it: its posts go with it, starred ones too (Recently deleted keeps them for 30 days)",
        StaleKind.Channel => "Stop following it (videos you saved, downloaded or put in a playlist stay; Recently deleted keeps the rest for 30 days)",
        StaleKind.Bookmark => "Move it into the “Archive” group of Bookmarks",
        _ => "Move it to the Notes archive"
    };

    /// <summary>Whether a kind also offers Delete (feeds and channels are unfollowed, which is the same).</summary>
    public static bool CanDelete(StaleKind kind) => kind is StaleKind.Task or StaleKind.Bookmark or StaleKind.Note;

    /// <summary>The group bookmarks are archived into.</summary>
    public const string ArchiveGroup = "Archive";

    /// <summary>Puts it away the way its tab does (see <see cref="PutAwayText"/>). Gives what undoes it (null: it's gone already).</summary>
    public async Task<Func<Task>?> PutAwayAsync(StaleThing thing)
    {
        switch (thing.Kind)
        {
            case StaleKind.Task:
            {
                DateTime? set = null;
                var was = await _store.RunAsync(db =>
                {
                    if (db.Tasks.AsTracking().FirstOrDefault(t => t.Id == thing.Id) is not { } task) return ((DateTime?, bool)?)null;
                    var prior = (task.DueDate, task.DueHasTime);
                    if (!string.IsNullOrWhiteSpace(task.Repeat) && task.DueDate is { } due)
                    {
                        // it repeats: on to its next date from today (the time of day stays)
                        var next = due;
                        for (int i = 0; next.Date < DateTime.Today && i < 5000; i++) next = TaskRepeat.Next(task.Repeat, next);
                        task.DueDate = set = next;
                    }
                    else
                    {
                        task.DueDate = null;
                        task.DueHasTime = false;
                    }
                    db.SaveChanges();
                    return prior;
                });
                if (was is not { } old) return null;
                return () => _store.RunAsync(db =>
                {
                    // (unless it was changed since)
                    if (db.Tasks.AsTracking().FirstOrDefault(t => t.Id == thing.Id) is not { } task || task.DueDate != set) return;
                    task.DueDate = old.Item1;
                    task.DueHasTime = old.Item2;
                    db.SaveChanges();
                });
            }
            case StaleKind.Bookmark:
            {
                var was = await _store.RunAsync(db =>
                {
                    if (db.Bookmarks.AsTracking().FirstOrDefault(b => b.Id == thing.Id) is not { } bookmark) return null;
                    var prior = bookmark.Folder;
                    bookmark.Folder = ArchiveGroup;
                    db.SaveChanges();
                    return prior;
                });
                if (was == null) return null;
                return () => _store.RunAsync(db =>
                {
                    if (db.Bookmarks.AsTracking().FirstOrDefault(b => b.Id == thing.Id) is not { } bookmark || bookmark.Folder != ArchiveGroup) return;
                    bookmark.Folder = was;
                    db.SaveChanges();
                });
            }
            case StaleKind.Note:
            {
                var done = await _store.RunAsync(db =>
                {
                    if (db.Notes.AsTracking().FirstOrDefault(n => n.Id == thing.Id) is not { } note) return false;
                    note.IsArchived = true;
                    note.IsPinned = false;
                    db.SaveChanges();
                    return true;
                });
                if (!done) return null;
                return () => _store.RunAsync(db =>
                {
                    if (db.Notes.AsTracking().FirstOrDefault(n => n.Id == thing.Id) is not { } note || !note.IsArchived) return;
                    note.IsArchived = false;
                    db.SaveChanges();
                });
            }
            case StaleKind.Feed:
                return await UnfollowFeedAsync(thing.Id);
            default:
                return await UnfollowChannelAsync(thing.Id);
        }
    }

    /// <summary>Deletes it (a task or a bookmark into Recently deleted, a note into the Notes trash). Gives what undoes it.</summary>
    public async Task<Func<Task>?> DeleteAsync(StaleThing thing)
    {
        switch (thing.Kind)
        {
            case StaleKind.Note:
            {
                var done = await _store.RunAsync(db =>
                {
                    if (db.Notes.AsTracking().FirstOrDefault(n => n.Id == thing.Id) is not { } note) return false;
                    note.IsTrashed = true;
                    note.TrashedAt = DateTime.Now;
                    db.SaveChanges();
                    return true;
                });
                if (!done) return null;
                return () => _store.RunAsync(db =>
                {
                    if (db.Notes.AsTracking().FirstOrDefault(n => n.Id == thing.Id) is not { } note || !note.IsTrashed) return;
                    note.IsTrashed = false;
                    note.TrashedAt = null;
                    db.SaveChanges();
                });
            }
            case StaleKind.Task:
            {
                var task = await _store.RunAsync(db => db.Tasks.AsNoTracking().FirstOrDefault(t => t.Id == thing.Id));
                if (task == null) return null;
                return Restorer(await _store.BinAsync(task, db => { db.Remove(task); db.SaveChanges(); }));
            }
            case StaleKind.Bookmark:
            {
                var bookmark = await _store.RunAsync(db => db.Bookmarks.AsNoTracking().FirstOrDefault(b => b.Id == thing.Id));
                if (bookmark == null) return null;
                return Restorer(await _store.BinAsync(bookmark, db => { db.Remove(bookmark); db.SaveChanges(); }));
            }
            default:
                return await PutAwayAsync(thing);
        }
    }

    private Func<Task>? Restorer(int? entry) => entry is int id ? async () => { await _store.RestoreFromBinAsync(id); } : null;

    /// <summary>Stops following a feed, as the Feeds tab does: its posts go with it, into Recently deleted.</summary>
    private async Task<Func<Task>?> UnfollowFeedAsync(int id)
    {
        var feed = await _store.RunAsync(db => db.Feeds.AsNoTracking().FirstOrDefault(f => f.Id == id));
        if (feed == null) return null;
        if (App.Services?.GetService(typeof(PodcastService)) is PodcastService podcast && podcast.NowPlaying?.FeedId == id) podcast.Stop();
        var entry = await _store.BinAsync(feed, db => { db.Remove(feed); db.SaveChanges(); });
        await PublishAsync(StaleKind.Feed);
        var restore = Restorer(entry);
        return restore == null ? null : async () => { await restore(); await PublishAsync(StaleKind.Feed); };
    }

    /// <summary>
    /// Stops following a channel, as the Videos tab does: of its videos shown (hidden private ones aren't touched), the ones you
    /// saved, downloaded, put on a board, in a playlist or on "Watch later" stay, without the channel; the others go with it,
    /// with their notes, into Recently deleted (putting it back gives the ones that stayed their channel back).
    /// </summary>
    private async Task<Func<Task>?> UnfollowChannelAsync(int id)
    {
        var channel = await _store.RunAsync(db => db.VideoChannels.AsNoTracking().FirstOrDefault(c => c.Id == id));
        if (channel == null) return null;
        var entry = await _store.BinAsync(channel, db =>
        {
            var inPlaylist = db.VideoPlaylistItems.IgnoreQueryFilters().Select(p => p.VideoId).ToHashSet();
            var shown = db.Videos.AsTracking().Where(v => v.ChannelId == id).ToList();
            var drop = shown.Where(v => !(v.IsSaved || v.IsWatchLater || v.BoardId != null || v.HasDownload || inPlaylist.Contains(v.Id))).ToList();
            var gone = drop.Select(v => v.Id).ToList();
            db.RemoveRange(db.VideoNotes.IgnoreQueryFilters().AsTracking().Where(n => gone.Contains(n.VideoId)).ToList());
            db.RemoveRange(drop);
            // the ones that stay lose their channel (the database's own rule, hidden ones too)
            db.Remove(db.VideoChannels.IgnoreQueryFilters().AsTracking().First(c => c.Id == id));
            db.SaveChanges();
        });
        await PublishAsync(StaleKind.Channel);
        var restore = Restorer(entry);
        return restore == null ? null : async () => { await restore(); await PublishAsync(StaleKind.Channel); };
    }

    /// <summary>The sidebar's counts follow (unread posts, new videos).</summary>
    private static async Task PublishAsync(StaleKind kind)
    {
        try
        {
            if (kind == StaleKind.Feed && App.Services?.GetService(typeof(FeedService)) is FeedService feeds) await feeds.PublishUnreadAsync();
            if (kind == StaleKind.Channel && App.Services?.GetService(typeof(VideoFeedService)) is VideoFeedService videos) await videos.PublishUnseenAsync();
        }
        catch (Exception ex)
        {
            App.Log("Clean-up: counts", ex);
        }
    }

    // ----- once a month -----

    /// <summary>The pass was made just now (the page was opened): the monthly note waits another month.</summary>
    public void MarkPassed()
    {
        _settings.Current.CleanupLastAt = DateTime.Now;
        _ = _settings.SaveAsync();
    }

    /// <summary>When the next monthly note is due (null: it's off).</summary>
    public DateTime? NextNote => _settings.Current.CleanupMonthly ? (_settings.Current.CleanupLastAt ?? DateTime.Now) + Monthly : null;

    /// <summary>Starts the monthly look (after an unlock): a minute on, then every six hours while Satchel runs.</summary>
    public void Start()
    {
        Stop();
        _timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) };
        _timer.Tick += async (_, _) =>
        {
            if (_timer != null) _timer.Interval = TimeSpan.FromHours(6);
            await CheckMonthlyAsync();
        };
        _timer.Start();
    }

    public void Stop()
    {
        _timer?.Stop();
        _timer = null;
    }

    /// <summary>
    /// Once a month (from the last pass): how many things went stale, in the bell. The first time, the month starts now.
    /// Gives how many were counted (0: not due, off, or nothing stale).
    /// </summary>
    public async Task<int> CheckMonthlyAsync(DateTime? now = null)
    {
        var at = now ?? DateTime.Now;
        var settings = _settings.Current;
        if (!settings.CleanupMonthly) return 0;
        if (settings.CleanupLastAt is not { } last)
        {
            settings.CleanupLastAt = at;
            await _settings.SaveAsync();
            return 0;
        }
        if (at - last < Monthly) return 0;
        List<StaleThing> stale;
        try
        {
            await PurgeMarksAsync();
            stale = await ScanAsync(at);
        }
        catch (Exception ex)
        {
            App.Log("Clean-up: the monthly look", ex);
            return 0;
        }
        settings.CleanupLastAt = at;
        await _settings.SaveAsync();
        if (stale.Count == 0) return 0;
        _notifications.Notify(NotificationSort.News, Summary(stale), "Time for a clean-up", source: "Cleanup", page: "Cleanup", openText: "Clean up",
            durationMs: 12000);
        return stale.Count;
    }

    /// <summary>"12 things went stale: 3 tasks overdue for weeks, 2 feeds, …".</summary>
    public static string Summary(IReadOnlyCollection<StaleThing> stale)
    {
        var parts = stale.GroupBy(s => s.Kind).OrderBy(g => g.Key).Select(g => Count(g.Key, g.Count())).ToList();
        var head = stale.Count == 1 ? "1 thing went stale" : $"{stale.Count.ToString("#,0", CultureInfo.CurrentCulture)} things went stale";
        return head + ": " + string.Join(", ", parts) + ".";
    }

    /// <summary>"3 tasks overdue for weeks", "1 feed you don't read".</summary>
    public static string Count(StaleKind kind, int n) => kind switch
    {
        StaleKind.Task => n == 1 ? "1 task overdue for weeks" : $"{n} tasks overdue for weeks",
        StaleKind.Feed => n == 1 ? "1 feed you don't read" : $"{n} feeds you don't read",
        StaleKind.Channel => n == 1 ? "1 channel you stopped watching" : $"{n} channels you stopped watching",
        StaleKind.Bookmark => n == 1 ? "1 bookmark never opened" : $"{n} bookmarks never opened",
        _ => n == 1 ? "1 note untouched for a year" : $"{n} notes untouched for a year"
    };
}
