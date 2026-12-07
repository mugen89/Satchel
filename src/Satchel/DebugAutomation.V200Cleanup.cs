#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "A clean-up pass" (<c>--debug-v200-only Clean</c>): what counts as stale in each tab, and what doesn't (done,
/// due lately, private, favourites, opened, pinned, journal pages, the archive, the trash, followed lately, read or watched
/// lately); keeping (half a year, Undo, old marks go); putting away and deleting each kind, with Undo (a repeating task catches
/// up, a channel's saved and hidden videos stay); the monthly note in the bell; the page (rows, chips, Keep, put away, delete,
/// all of a kind, opening where it is, the empty state); Ctrl+K and Settings; pictures. Made-up names.
/// </summary>
internal static partial class DebugAutomation
{
    private sealed record CleanSeed200(TaskList Errands, TaskItem Permit, TaskItem Ferns, TaskItem Drill, TaskItem Fence, TaskItem Party,
        Feed Gazette, Feed Allotment, Feed Lighthouse, Feed Bakery, Feed Tidewater,
        VideoChannel Knots, VideoChannel Pottery, VideoChannel Woodturning, Video KnotsSaved, Video KnotsHidden, List<Video> KnotsNew,
        Bookmark Tides, Bookmark Knitting, Bookmark Splicing, Bookmark FreshLink,
        Note Boat, Note Recipes, Note Journal, Note Archived, Note Trashed, Note Fresh);

    /// <summary>What these checks made (it goes again as each part starts and ends).</summary>
    private static readonly List<Entity> _cleanMade200 = [];
    /// <summary>When the first of them was made: entries put in Recently deleted since go too.</summary>
    private static DateTime _cleanSince200 = DateTime.MaxValue;

    private static T CleanMade200<T>(T thing) where T : Entity
    {
        _cleanMade200.Add(thing);
        return thing;
    }

    private static async Task CleanReset200()
    {
        var made = _cleanMade200.ToList();
        _cleanMade200.Clear();
        List<int> Ids<T>() where T : Entity => made.OfType<T>().Select(e => e.Id).Where(id => id > 0).ToList();
        var lists = Ids<TaskList>();
        var tasks = Ids<TaskItem>();
        var feeds = Ids<Feed>();
        var channels = Ids<VideoChannel>();
        var videos = Ids<Video>();
        var bookmarks = Ids<Bookmark>();
        var notes = Ids<Note>();
        await store200().RunAsync(db =>
        {
            db.Tasks.IgnoreQueryFilters().Where(x => tasks.Contains(x.Id)).ExecuteDelete();
            db.TaskLists.IgnoreQueryFilters().Where(x => lists.Contains(x.Id)).ExecuteDelete();
            db.FeedItems.IgnoreQueryFilters().Where(x => feeds.Contains(x.FeedId)).ExecuteDelete();
            db.Feeds.IgnoreQueryFilters().Where(x => feeds.Contains(x.Id)).ExecuteDelete();
            db.Videos.IgnoreQueryFilters().Where(x => videos.Contains(x.Id)).ExecuteDelete();
            db.VideoChannels.IgnoreQueryFilters().Where(x => channels.Contains(x.Id)).ExecuteDelete();
            db.Bookmarks.IgnoreQueryFilters().Where(x => bookmarks.Contains(x.Id)).ExecuteDelete();
            db.Notes.IgnoreQueryFilters().Where(x => notes.Contains(x.Id)).ExecuteDelete();
            db.CleanupMarks.ExecuteDelete();
        });
        var since = _cleanSince200;
        var bins = BinEntries200().Where(e => e.CreatedAt >= since).Select(e => e.Id).ToList();
        if (bins.Count > 0) await store200().DeleteFromBinAsync(bins);
        _cleanSince200 = DateTime.MaxValue;
        await RecentReset200();
    }

    /// <summary>
    /// Stale: a task 40 days overdue (in "Errands") and a weekly one 30 days overdue; a feed with six unread posts, one quiet for
    /// 250 days, a podcast with five unplayed episodes; a channel with four unwatched videos (and a saved one, and a hidden
    /// private one); a bookmark never opened in 200 days; a note untouched for 400 days. Not stale: the rest.
    /// </summary>
    private static async Task<CleanSeed200> CleanSeed200Async()
    {
        await CleanReset200();
        _cleanSince200 = DateTime.Now.AddSeconds(-1);
        var store = store200();
        var now = DateTime.Now;
        var today = DateTime.Today;
        async Task<T> Add<T>(T thing) where T : Entity
        {
            await store.AddAsync(CleanMade200(thing));
            return thing;
        }
        var errands = await Add(new TaskList { Name = "Errands" });
        var permit = await Add(new TaskItem { Title = "Renew the parking permit", ListId = errands.Id, DueDate = today.AddDays(-40) });
        var ferns = await Add(new TaskItem { Title = "Water the ferns", DueDate = today.AddDays(-30), Repeat = "weekly" });
        var drill = await Add(new TaskItem { Title = "Return the drill", DueDate = today.AddDays(-5) });
        var fence = await Add(new TaskItem { Title = "Paint the fence", DueDate = today.AddDays(-60), State = TaskState.Done, CompletedAt = now.AddDays(-50) });
        var party = await Add(new TaskItem { Title = "Plan the surprise party", DueDate = today.AddDays(-50), IsPrivate = true });

        async Task<Feed> FeedOf(string title, FeedKind kind, int followedDaysAgo, int posts, int firstDaysAgo, int stepDays, int readIndex = -1)
        {
            var feed = await Add(new Feed { Title = title, Kind = kind, Url = $"https://example.com/{title.Replace(' ', '-').ToLowerInvariant()}.xml", CreatedAt = now.AddDays(-followedDaysAgo) });
            for (int i = 0; i < posts; i++)
            {
                var at = now.AddDays(-(firstDaysAgo + i * stepDays));
                await store.AddAsync(new FeedItem
                {
                    FeedId = feed.Id, Guid = $"cleantest-{feed.Id}-{i}", Title = $"{title}, part {i + 1}", PublishedAt = at, CreatedAt = at,
                    IsRead = i == readIndex
                });
            }
            return feed;
        }
        var gazette = await FeedOf("Harbour Gazette", FeedKind.Articles, 100, 6, 5, 8);
        var allotment = await FeedOf("Allotment Notes", FeedKind.Articles, 100, 6, 5, 8, readIndex: 3);
        var lighthouse = await FeedOf("Quiet Lighthouse", FeedKind.Articles, 300, 2, 250, 10, readIndex: 0);
        var bakery = await FeedOf("Corner Bakery News", FeedKind.Articles, 10, 6, 1, 1);
        var tidewater = await FeedOf("Tidewater Talks", FeedKind.Podcast, 100, 5, 4, 9);

        async Task<VideoChannel> ChannelOf(string title, string tag, int followedDaysAgo)
            => await Add(new VideoChannel { Title = title, YoutubeId = "UCcleantest" + tag, CreatedAt = now.AddDays(-followedDaysAgo) });
        async Task<Video> VideoOf(VideoChannel channel, string id, int publishedDaysAgo, int? watchedDaysAgo = null, bool saved = false, bool hidden = false)
            => await Add(new Video
            {
                ChannelId = channel.Id, YoutubeId = "cleantest-" + id, Title = $"{channel.Title} {id}", PublishedAt = now.AddDays(-publishedDaysAgo),
                CreatedAt = now.AddDays(-publishedDaysAgo), WatchedAt = watchedDaysAgo is int w ? now.AddDays(-w) : null,
                State = watchedDaysAgo != null ? VideoState.Watched : VideoState.Seen, IsSaved = saved, IsPrivate = hidden
            });
        var knots = await ChannelOf("Knot Tying Weekly", "knots", 120);
        var knotsNew = new List<Video>();
        for (int i = 0; i < 4; i++) knotsNew.Add(await VideoOf(knots, $"k{i}", 10 + i * 15));
        var knotsSaved = await VideoOf(knots, "ksaved", 200, saved: true);
        var knotsHidden = await VideoOf(knots, "khidden", 20, hidden: true);
        var pottery = await ChannelOf("Pottery Wheel", "pottery", 120);
        for (int i = 0; i < 4; i++) await VideoOf(pottery, $"p{i}", 10 + i * 15, watchedDaysAgo: i == 1 ? 10 : null);
        var woodturning = await ChannelOf("Woodturning Basics", "wood", 20);
        for (int i = 0; i < 4; i++) await VideoOf(woodturning, $"w{i}", 2 + i * 4);

        var tides = await Add(new Bookmark { Title = "Tide tables archive", Url = "https://example.com/tides", Folder = "Sailing", CreatedAt = now.AddDays(-200) });
        var knitting = await Add(new Bookmark { Title = "Knitting patterns", Url = "https://example.com/knitting", CreatedAt = now.AddDays(-200), Visits = 2, LastVisitedAt = now.AddDays(-100) });
        var splicing = await Add(new Bookmark { Title = "Rope splicing guide", Url = "https://example.com/splicing", CreatedAt = now.AddDays(-200), IsFavorite = true });
        var freshLink = await Add(new Bookmark { Title = "Seed swap calendar", Url = "https://example.com/seeds", CreatedAt = now.AddDays(-10) });

        Note Old(Note n)
        {
            n.CreatedAt = now.AddDays(-500);
            n.UpdatedAt = now.AddDays(-400);
            return n;
        }
        var boat = await Add(Old(new Note { Type = NoteType.Text, Title = "Old boat measurements", Content = "Beam 2.1 m, draft 0.6 m." }));
        var recipes = await Add(Old(new Note { Type = NoteType.Text, Title = "Pinned recipes", Content = "Pea soup.", IsPinned = true }));
        var journal = await Add(Old(new Note { Type = NoteType.Journal, JournalDate = today.AddDays(-400), Content = "A windy day at the pier." }));
        var archived = await Add(Old(new Note { Type = NoteType.Text, Title = "Old flat inventory", Content = "Two chairs.", IsArchived = true }));
        var trashed = await Add(Old(new Note { Type = NoteType.Text, Title = "Old shopping list", Content = "Rope.", IsTrashed = true, TrashedAt = now.AddDays(-2) }));
        var fresh = await Add(new Note { Type = NoteType.Text, Title = "Mooring fees", Content = "Due in spring." });
        return new CleanSeed200(errands, permit, ferns, drill, fence, party, gazette, allotment, lighthouse, bakery, tidewater,
            knots, pottery, woodturning, knotsSaved, knotsHidden, knotsNew, tides, knitting, splicing, freshLink,
            boat, recipes, journal, archived, trashed, fresh);
    }

    private static StaleThing? CleanFind200(IEnumerable<StaleThing> stale, StaleKind kind, int id) => stale.FirstOrDefault(t => t.Kind == kind && t.Id == id);

    private static T? CleanRow200<T>(int id) where T : Entity =>
        store200().Run(db => db.Set<T>().IgnoreQueryFilters().AsNoTracking().FirstOrDefault(x => x.Id == id));

    private static StaleRow? CleanPageRow200(CleanupViewModel page, StaleKind kind, int id) =>
        page.Groups.SelectMany(g => g.Rows).FirstOrDefault(r => r.Thing.Kind == kind && r.Thing.Id == id);

    /// <summary>Private items hidden, no quiet hours, the monthly look not running (each part puts them back).</summary>
    private static (bool ShowPrivate, bool Quiet, bool Monthly, DateTime? Last) CleanCalm200()
    {
        var settings = Svc<SettingsService>().Current;
        var before = (settings.ShowPrivate, settings.QuietHours, settings.CleanupMonthly, settings.CleanupLastAt);
        settings.ShowPrivate = false;
        settings.QuietHours = false;
        Svc<CleanupService>().Stop();
        return before;
    }

    private static void CleanUncalm200((bool ShowPrivate, bool Quiet, bool Monthly, DateTime? Last) before)
    {
        var settings = Svc<SettingsService>().Current;
        settings.ShowPrivate = before.ShowPrivate;
        settings.QuietHours = before.Quiet;
        settings.CleanupMonthly = before.Monthly;
        settings.CleanupLastAt = before.Last;
    }

    // ===== what's stale =====

    private static async Task CleanScan200Async(StringBuilder log)
    {
        var calm = CleanCalm200();
        try
        {
            var s = await CleanSeed200Async();
            var svc = Svc<CleanupService>();
            var stale = await svc.ScanAsync();
            StaleThing? Find(StaleKind kind, int id) => CleanFind200(stale, kind, id);

            var permit = Find(StaleKind.Task, s.Permit.Id);
            Check(log, permit is { Title: "Renew the parking permit", Where: "Errands", Repeats: false } && permit.Why.StartsWith("Overdue since ", StringComparison.Ordinal)
                       && permit.Why.EndsWith("— 5 weeks", StringComparison.Ordinal),
                $"a task 40 days overdue: “{permit?.Why}” in “{permit?.Where}”");
            var ferns = Find(StaleKind.Task, s.Ferns.Id);
            Check(log, ferns is { Repeats: true, Where: "Every week" }, $"a weekly task 30 days overdue: it repeats (“{ferns?.Where}”)");
            Check(log, Find(StaleKind.Task, s.Drill.Id) == null && Find(StaleKind.Task, s.Fence.Id) == null && Find(StaleKind.Task, s.Party.Id) == null,
                "not: a task 5 days overdue, a done one, a private one (private items hidden)");
            var tasks = stale.Where(t => t.Kind == StaleKind.Task).Select(t => t.Id).ToList();
            Check(log, tasks.IndexOf(s.Permit.Id) < tasks.IndexOf(s.Ferns.Id), "the longest overdue first");

            var gazette = Find(StaleKind.Feed, s.Gazette.Id);
            Check(log, gazette is { Why: "6 posts in two months, none read", Where: "Feed" }, $"a feed with six unread posts: “{gazette?.Why}”");
            var lighthouse = Find(StaleKind.Feed, s.Lighthouse.Id);
            Check(log, lighthouse != null && lighthouse.Why.StartsWith("Nothing new since ", StringComparison.Ordinal), $"a feed quiet for 250 days: “{lighthouse?.Why}”");
            var tidewater = Find(StaleKind.Feed, s.Tidewater.Id);
            Check(log, tidewater is { Why: "5 episodes in two months, none played", Where: "Podcast" }, $"a podcast: “{tidewater?.Why}” ({tidewater?.Where})");
            Check(log, Find(StaleKind.Feed, s.Allotment.Id) == null && Find(StaleKind.Feed, s.Bakery.Id) == null,
                "not: a feed with one post read, one followed 10 days ago");

            var knots = Find(StaleKind.Channel, s.Knots.Id);
            Check(log, knots is { Why: "4 videos in three months, none watched" }, $"a channel with four unwatched videos (a hidden one not counted): “{knots?.Why}”");
            Check(log, Find(StaleKind.Channel, s.Pottery.Id) == null && Find(StaleKind.Channel, s.Woodturning.Id) == null,
                "not: a channel watched 10 days ago, one followed 20 days ago");

            var tides = Find(StaleKind.Bookmark, s.Tides.Id);
            Check(log, tides is { Where: "Sailing" } && tides.Why.StartsWith("Never opened — saved ", StringComparison.Ordinal), $"a bookmark never opened: “{tides?.Why}” in “{tides?.Where}”");
            Check(log, Find(StaleKind.Bookmark, s.Knitting.Id) == null && Find(StaleKind.Bookmark, s.Splicing.Id) == null && Find(StaleKind.Bookmark, s.FreshLink.Id) == null,
                "not: an opened bookmark, a favourite, a new one");

            var boat = Find(StaleKind.Note, s.Boat.Id);
            Check(log, boat is { Title: "Old boat measurements" } && boat.Why.StartsWith("Untouched since ", StringComparison.Ordinal), $"a note untouched for 400 days: “{boat?.Why}”");
            Check(log, new[] { s.Recipes, s.Journal, s.Archived, s.Trashed, s.Fresh }.All(n => Find(StaleKind.Note, n.Id) == null),
                "not: a pinned note, a journal page, the archive, the trash, a new one");

            var summary = CleanupService.Summary(stale);
            Check(log, summary.StartsWith($"{stale.Count} things went stale: ", StringComparison.Ordinal) && summary.Contains("tasks overdue for weeks", StringComparison.Ordinal)
                       && summary.Contains("3 feeds you don't read", StringComparison.Ordinal) && summary.Contains("1 note untouched for a year", StringComparison.Ordinal),
                $"the summary: “{summary}”");

            // shown: the private task is listed too
            var settings = Svc<SettingsService>().Current;
            settings.ShowPrivate = true;
            Check(log, CleanFind200(await svc.ScanAsync(), StaleKind.Task, s.Party.Id) != null, "with private items shown, the private task is listed too");
            // a tab taken off the sidebar isn't asked about
            var hiddenBefore = settings.HiddenTabs;
            settings.HiddenTabs = "Feeds";
            try
            {
                var without = await svc.ScanAsync();
                Check(log, without.All(t => t.Kind != StaleKind.Feed) && CleanFind200(without, StaleKind.Task, s.Permit.Id) != null, "Feeds off the sidebar: no feeds asked about");
            }
            finally
            {
                settings.HiddenTabs = hiddenBefore;
            }
        }
        finally
        {
            CleanUncalm200(calm);
            await CleanReset200();
        }
    }

    // ===== keep =====

    private static async Task CleanKeep200Async(StringBuilder log)
    {
        var calm = CleanCalm200();
        try
        {
            var s = await CleanSeed200Async();
            var svc = Svc<CleanupService>();
            var permit = CleanFind200(await svc.ScanAsync(), StaleKind.Task, s.Permit.Id)!;
            var undo = await svc.KeepAsync([permit]);
            Check(log, CleanFind200(await svc.ScanAsync(), StaleKind.Task, s.Permit.Id) == null, "kept: not asked about again");
            await undo();
            Check(log, CleanFind200(await svc.ScanAsync(), StaleKind.Task, s.Permit.Id) != null, "Undo: asked about again");

            await svc.KeepAsync([permit]);
            await svc.KeepAsync([permit]);
            int marks = store200().Run(db => db.CleanupMarks.Count(m => m.Kind == "task" && m.ItemId == s.Permit.Id));
            Check(log, marks == 1, $"kept twice: one mark ({marks})");
            int id = s.Permit.Id;
            await store200().RunAsync(db => db.CleanupMarks.Where(m => m.Kind == "task" && m.ItemId == id)
                .ExecuteUpdate(u => u.SetProperty(m => m.KeptAt, DateTime.Now.AddDays(-200))));
            Check(log, CleanFind200(await svc.ScanAsync(), StaleKind.Task, s.Permit.Id) != null, "kept 200 days ago: asked about again");
            int purged = await svc.PurgeMarksAsync();
            Check(log, purged >= 1 && store200().Run(db => !db.CleanupMarks.Any(m => m.Kind == "task" && m.ItemId == id)), $"old marks go ({purged})");

            // a kept feed and a kept channel (another kind, the same id, isn't kept)
            var stale = await svc.ScanAsync();
            var gazette = CleanFind200(stale, StaleKind.Feed, s.Gazette.Id)!;
            var knots = CleanFind200(stale, StaleKind.Channel, s.Knots.Id)!;
            var undoTwo = await svc.KeepAsync([gazette, knots]);
            stale = await svc.ScanAsync();
            Check(log, CleanFind200(stale, StaleKind.Feed, s.Gazette.Id) == null && CleanFind200(stale, StaleKind.Channel, s.Knots.Id) == null
                       && CleanFind200(stale, StaleKind.Task, s.Permit.Id) != null, "a feed and a channel kept at once; the task isn't");
            await undoTwo();
            stale = await svc.ScanAsync();
            Check(log, CleanFind200(stale, StaleKind.Feed, s.Gazette.Id) != null && CleanFind200(stale, StaleKind.Channel, s.Knots.Id) != null, "Undo: both asked about again");
        }
        finally
        {
            CleanUncalm200(calm);
            await CleanReset200();
        }
    }

    // ===== put away, delete =====

    private static async Task CleanPutAway200Async(StringBuilder log)
    {
        var calm = CleanCalm200();
        try
        {
            var s = await CleanSeed200Async();
            var svc = Svc<CleanupService>();
            var stale = await svc.ScanAsync();
            StaleThing Thing(StaleKind kind, int id) => CleanFind200(stale, kind, id)!;

            // a task: the date comes off; Undo puts it back
            var undo = await svc.PutAwayAsync(Thing(StaleKind.Task, s.Permit.Id));
            var permit = CleanRow200<TaskItem>(s.Permit.Id);
            Check(log, permit is { DueDate: null, State: TaskState.Todo, ListId: not null } && CleanFind200(await svc.ScanAsync(), StaleKind.Task, s.Permit.Id) == null,
                "No date: the task stays in its list, no longer overdue");
            await undo!();
            Check(log, CleanRow200<TaskItem>(s.Permit.Id)?.DueDate == DateTime.Today.AddDays(-40), "Undo: its date is back");

            // a weekly task: on to its next date from today
            undo = await svc.PutAwayAsync(Thing(StaleKind.Task, s.Ferns.Id));
            var ferns = CleanRow200<TaskItem>(s.Ferns.Id);
            Check(log, ferns?.DueDate == DateTime.Today.AddDays(5) && ferns.Repeat == "weekly",
                $"Catch up: the weekly task is due {ferns?.DueDate:d} (five weeks on, the missed ones skipped)");
            await undo!();
            Check(log, CleanRow200<TaskItem>(s.Ferns.Id)?.DueDate == DateTime.Today.AddDays(-30), "Undo: back to its old date");

            // a bookmark: into the Archive group
            undo = await svc.PutAwayAsync(Thing(StaleKind.Bookmark, s.Tides.Id));
            Check(log, CleanRow200<Bookmark>(s.Tides.Id)?.Folder == "Archive", "a bookmark: into the “Archive” group");
            await undo!();
            Check(log, CleanRow200<Bookmark>(s.Tides.Id)?.Folder == "Sailing", "Undo: back in “Sailing”");

            // a note: into the archive
            undo = await svc.PutAwayAsync(Thing(StaleKind.Note, s.Boat.Id));
            Check(log, CleanRow200<Note>(s.Boat.Id) is { IsArchived: true, IsTrashed: false }, "a note: into the Notes archive");
            await undo!();
            Check(log, CleanRow200<Note>(s.Boat.Id) is { IsArchived: false }, "Undo: out of the archive");

            // a feed: unfollowed, its posts with it, into Recently deleted
            int binsBefore = BinEntries200().Count;
            undo = await svc.PutAwayAsync(Thing(StaleKind.Feed, s.Gazette.Id));
            int gazetteId = s.Gazette.Id;
            int posts = store200().Run(db => db.FeedItems.IgnoreQueryFilters().Count(i => i.FeedId == gazetteId));
            var entry = BinEntries200().LastOrDefault();
            Check(log, CleanRow200<Feed>(gazetteId) == null && posts == 0 && BinEntries200().Count == binsBefore + 1 && entry is { ItemType: "Feed", Tab: "Feeds" },
                $"a feed: unfollowed, its posts with it, into Recently deleted ({entry?.Title})");
            await undo!();
            posts = store200().Run(db => db.FeedItems.IgnoreQueryFilters().Count(i => i.FeedId == gazetteId));
            Check(log, CleanRow200<Feed>(gazetteId) != null && posts == 6 && BinEntries200().Count == binsBefore, $"Undo: followed again, with its six posts ({posts})");

            // a channel: the unwatched videos go; the saved one and the hidden one stay, without the channel
            int knotsId = s.Knots.Id;
            undo = await svc.PutAwayAsync(Thing(StaleKind.Channel, knotsId));
            var gone = s.KnotsNew.Count(v => CleanRow200<Video>(v.Id) == null);
            var saved = CleanRow200<Video>(s.KnotsSaved.Id);
            var hidden = CleanRow200<Video>(s.KnotsHidden.Id);
            Check(log, CleanRow200<VideoChannel>(knotsId) == null && gone == 4 && saved is { ChannelId: null } && hidden is { ChannelId: null },
                $"a channel: unfollowed; its 4 unwatched videos go ({gone}); the saved one and a hidden private one stay, without it");
            await undo!();
            saved = CleanRow200<Video>(s.KnotsSaved.Id);
            hidden = CleanRow200<Video>(s.KnotsHidden.Id);
            var back = s.KnotsNew.Count(v => CleanRow200<Video>(v.Id)?.ChannelId == knotsId);
            Check(log, CleanRow200<VideoChannel>(knotsId) != null && back == 4 && saved?.ChannelId == knotsId && hidden?.ChannelId == knotsId,
                $"Undo: the channel is back, with its videos ({back}), the ones that stayed in it again");

            // delete: a task and a bookmark into Recently deleted, a note into the trash
            undo = await svc.DeleteAsync(Thing(StaleKind.Task, s.Permit.Id));
            Check(log, CleanRow200<TaskItem>(s.Permit.Id) == null && BinEntries200().LastOrDefault() is { ItemType: "TaskItem" }, "Delete: the task is in Recently deleted");
            await undo!();
            Check(log, CleanRow200<TaskItem>(s.Permit.Id) is { DueDate: not null }, "Undo: it's back, date and all");
            undo = await svc.DeleteAsync(Thing(StaleKind.Bookmark, s.Tides.Id));
            Check(log, CleanRow200<Bookmark>(s.Tides.Id) == null, "Delete: the bookmark is in Recently deleted");
            await undo!();
            Check(log, CleanRow200<Bookmark>(s.Tides.Id) is { Folder: "Sailing" }, "Undo: it's back");
            undo = await svc.DeleteAsync(Thing(StaleKind.Note, s.Boat.Id));
            Check(log, CleanRow200<Note>(s.Boat.Id) is { IsTrashed: true, TrashedAt: not null }, "Delete: the note is in the Notes trash");
            await undo!();
            Check(log, CleanRow200<Note>(s.Boat.Id) is { IsTrashed: false, TrashedAt: null }, "Undo: out of the trash");
            Check(log, !CleanupService.CanDelete(StaleKind.Feed) && !CleanupService.CanDelete(StaleKind.Channel) && CleanupService.CanDelete(StaleKind.Note),
                "feeds and channels are unfollowed, not deleted (the same thing)");

            // gone meanwhile: nothing to do, no Undo
            var drill = new StaleThing { Kind = StaleKind.Task, Id = int.MaxValue - 7, Title = "Gone", Why = "" };
            Check(log, await svc.PutAwayAsync(drill) == null && await svc.DeleteAsync(drill) == null, "something gone meanwhile: nothing done, no Undo");
        }
        finally
        {
            CleanUncalm200(calm);
            await CleanReset200();
        }
    }

    // ===== once a month =====

    private static async Task CleanMonthly200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var calm = CleanCalm200();
        var settings = Svc<SettingsService>().Current;
        var bell = Svc<NotificationService>();
        try
        {
            await CleanSeed200Async();
            var svc = Svc<CleanupService>();
            int NotesInBell() => bell.Items.Count(i => i.Source == "Cleanup");
            int before = NotesInBell();

            settings.CleanupMonthly = false;
            settings.CleanupLastAt = DateTime.Now.AddDays(-40);
            Check(log, await svc.CheckMonthlyAsync() == 0 && NotesInBell() == before && svc.NextNote == null, "off: no note");

            settings.CleanupMonthly = true;
            settings.CleanupLastAt = null;
            Check(log, await svc.CheckMonthlyAsync() == 0 && NotesInBell() == before && settings.CleanupLastAt is { } first && (DateTime.Now - first).TotalMinutes < 1,
                "the first time: no note, the month starts now");
            settings.CleanupLastAt = DateTime.Now.AddDays(-12);
            Check(log, await svc.CheckMonthlyAsync() == 0 && NotesInBell() == before, "12 days on: not yet");

            settings.CleanupLastAt = DateTime.Now.AddDays(-31);
            int expected = (await svc.ScanAsync()).Count;
            int n = await svc.CheckMonthlyAsync();
            var note = bell.Items.FirstOrDefault(i => i.Source == "Cleanup");
            Check(log, n == expected && n >= 8 && NotesInBell() == before + 1 && note is { Page: "Cleanup", Title: "Time for a clean-up", Sort: NotificationSort.News, OpenText: "Clean up" }
                       && note.Message.StartsWith($"{n} things went stale: ", StringComparison.Ordinal),
                $"a month on: a note in the bell — “{note?.Title}: {note?.Message}”");
            Check(log, settings.CleanupLastAt is { } again && (DateTime.Now - again).TotalMinutes < 1 && svc.NextNote is { } next && Math.Abs((next - again).TotalDays - 30) < 0.01,
                "and the next month starts");
            note?.RemoveCommand.Execute(null);

            // nothing stale: no note (all kept)
            var all = await svc.ScanAsync();
            await svc.KeepAsync(all);
            settings.CleanupLastAt = DateTime.Now.AddDays(-31);
            Check(log, await svc.CheckMonthlyAsync() == 0 && NotesInBell() == before, "nothing stale: no note");

            // opening the page is the month's pass
            settings.CleanupLastAt = DateTime.Now.AddDays(-20);
            await PageAsync<CleanupViewModel>(vm, "Cleanup", null, 900);
            Check(log, settings.CleanupLastAt is { } seen && (DateTime.Now - seen).TotalMinutes < 1, "opening Clean-up is the month's pass");
        }
        finally
        {
            foreach (var left in bell.Items.Where(i => i.Source == "Cleanup").ToList()) left.RemoveCommand.Execute(null);
            CleanUncalm200(calm);
            await CleanReset200();
        }
    }

    // ===== the page =====

    private static async Task CleanPage200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var calm = CleanCalm200();
        try
        {
            await SplitReset200(vm);
            var s = await CleanSeed200Async();
            var shell = vm.Shell!;
            var page = await PageAsync<CleanupViewModel>(vm, "Cleanup", null, 900);
            await Until(() => !page.IsLoading && CleanPageRow200(page, StaleKind.Note, s.Boat.Id) != null, 40);
            StaleRow? Row(StaleKind kind, int id) => CleanPageRow200(page, kind, id);

            var kinds = page.Groups.Select(g => g.Kind).ToList();
            Check(log, kinds.SequenceEqual([StaleKind.Task, StaleKind.Feed, StaleKind.Channel, StaleKind.Bookmark, StaleKind.Note])
                       && page.Groups[0].Title == "Tasks overdue for weeks" && page.Groups[4].Title == "Notes untouched for a year",
                $"a section per kind, in order: {string.Join(", ", page.Groups.Select(g => g.Title))}");
            var permit = Row(StaleKind.Task, s.Permit.Id);
            Check(log, permit is { PutAwayText: "No date", CanDelete: true } && permit.Caption.EndsWith("— 5 weeks · Errands", StringComparison.Ordinal),
                $"a task: “{permit?.Caption}”, No date and Delete");
            Check(log, Row(StaleKind.Task, s.Ferns.Id) is { PutAwayText: "Catch up" } && Row(StaleKind.Feed, s.Gazette.Id) is { PutAwayText: "Unfollow", CanDelete: false }
                       && Row(StaleKind.Bookmark, s.Tides.Id) is { PutAwayText: "Archive", CanDelete: true } && Row(StaleKind.Note, s.Boat.Id) is { PutAwayText: "Archive" },
                "a weekly task catches up; feeds and channels are unfollowed; bookmarks and notes archived");
            Check(log, Row(StaleKind.Task, s.Drill.Id) == null && Row(StaleKind.Feed, s.Allotment.Id) == null && Row(StaleKind.Note, s.Fresh.Id) == null, "nothing that isn't stale");
            Check(log, page.Summary.Contains("things went stale", StringComparison.Ordinal) && page.MonthlyText.StartsWith("Once a month the bell says", StringComparison.Ordinal),
                $"the summary and when the bell says it: “{page.MonthlyText}”");

            // the chips
            Check(log, page.Kinds.Count == 6 && page.Kinds[0] is { Key: "", Title: "All", IsSelected: true } && page.Kinds[0].Count == page.Groups.Sum(g => g.Count),
                $"chips: {string.Join(", ", page.Kinds.Select(k => $"{k.Title} {k.Count}"))}");
            page.ShowKindCommand.Execute(page.Kinds.First(k => k.Key == "bookmark"));
            Check(log, page.Groups.Count == 1 && page.Groups[0].Kind == StaleKind.Bookmark && page.Kinds.Single(k => k.IsSelected).Key == "bookmark", "Bookmarks: only the bookmarks");
            page.ShowKindCommand.Execute(page.Kinds[0]);
            Check(log, page.Groups.Count == 5, "All: every kind again");

            // Keep, with Undo
            await page.KeepCommand.ExecuteAsync(permit);
            var toast = Undo200();
            Check(log, Row(StaleKind.Task, s.Permit.Id) == null && toast != null && toast.Message.StartsWith("“Renew the parking permit” is kept", StringComparison.Ordinal),
                $"Keep: off the list — “{toast?.Message}”");
            toast?.ActCommand.Execute(null);
            await Until(() => Row(StaleKind.Task, s.Permit.Id) != null, 40);
            Check(log, Row(StaleKind.Task, s.Permit.Id) != null, "Undo: back on the list");

            // put away (a note), with Undo
            await page.PutAwayCommand.ExecuteAsync(Row(StaleKind.Note, s.Boat.Id));
            toast = Undo200();
            Check(log, Row(StaleKind.Note, s.Boat.Id) == null && CleanRow200<Note>(s.Boat.Id) is { IsArchived: true } && toast?.Message == "“Old boat measurements” is archived",
                $"Archive: the note is archived — “{toast?.Message}”");
            Check(log, page.Groups.All(g => g.Kind != StaleKind.Note), "its section goes with its last row");
            toast?.ActCommand.Execute(null);
            await Until(() => Row(StaleKind.Note, s.Boat.Id) != null, 40);
            Check(log, Row(StaleKind.Note, s.Boat.Id) != null && CleanRow200<Note>(s.Boat.Id) is { IsArchived: false }, "Undo: back, not archived");

            // delete (a bookmark), with Undo
            await page.DeleteCommand.ExecuteAsync(Row(StaleKind.Bookmark, s.Tides.Id));
            toast = Undo200();
            Check(log, CleanRow200<Bookmark>(s.Tides.Id) == null && toast?.Message == "“Tide tables archive” is in Recently deleted", $"Delete: “{toast?.Message}”");
            toast?.ActCommand.Execute(null);
            await Until(() => Row(StaleKind.Bookmark, s.Tides.Id) != null, 40);
            Check(log, Row(StaleKind.Bookmark, s.Tides.Id) != null, "Undo: the bookmark is back");

            // all the feeds at once: asked first
            var feeds = page.Groups.First(g => g.Kind == StaleKind.Feed);
            Check(log, feeds.Count == 3 && feeds.PutAwayAllText == "Unfollow all", $"the feeds: {feeds.Count}, “{feeds.PutAwayAllText}”");
            var running = page.PutAwayAllCommand.ExecuteAsync(feeds);
            var ask = await Dialog1411<ConfirmDialogViewModel>();
            Check(log, ask != null && ask.Title == "Unfollow 3 feeds?", $"asked first: “{ask?.Title}”");
            ask?.ConfirmCommand.Execute(null);
            await running;
            toast = Undo200();
            Check(log, page.Groups.All(g => g.Kind != StaleKind.Feed) && CleanRow200<Feed>(s.Gazette.Id) == null && CleanRow200<Feed>(s.Tidewater.Id) == null
                       && toast?.Message == "You don't follow 3 feeds any more", $"all three unfollowed — “{toast?.Message}”");
            toast?.ActCommand.Execute(null);
            await Until(() => page.Groups.Any(g => g.Kind == StaleKind.Feed && g.Count == 3), 50);
            Check(log, CleanRow200<Feed>(s.Gazette.Id) != null && CleanRow200<Feed>(s.Lighthouse.Id) != null && CleanRow200<Feed>(s.Tidewater.Id) != null
                       && page.Groups.Any(g => g.Kind == StaleKind.Feed && g.Count == 3), "Undo: all three followed again");
            // ... and saying no does nothing
            running = page.PutAwayAllCommand.ExecuteAsync(page.Groups.First(g => g.Kind == StaleKind.Bookmark));
            ask = await Dialog1411<ConfirmDialogViewModel>();
            ask?.Cancel();
            await running;
            Check(log, CleanRow200<Bookmark>(s.Tides.Id)?.Folder == "Sailing" && Row(StaleKind.Bookmark, s.Tides.Id) != null, "Cancel: nothing is archived");

            // open where it is
            page.OpenCommand.Execute(Row(StaleKind.Feed, s.Gazette.Id));
            await Until(() => shell.CurrentPage is FeedsViewModel { SelectedFeed: { } f } && f.Id == s.Gazette.Id, 40);
            Check(log, shell.CurrentPage is FeedsViewModel { SelectedFeed: { } feed } && feed.Id == s.Gazette.Id, "a feed opens in Feeds, chosen");
            page = await PageAsync<CleanupViewModel>(vm, "Cleanup", null, 600);
            await Until(() => !page.IsLoading && CleanPageRow200(page, StaleKind.Channel, s.Knots.Id) != null, 40);
            page.OpenCommand.Execute(CleanPageRow200(page, StaleKind.Channel, s.Knots.Id));
            await Until(() => shell.CurrentPage is VideosViewModel { SelectedChannel: { } c } && c.Id == s.Knots.Id, 40);
            Check(log, shell.CurrentPage is VideosViewModel { Section: "Channel", SelectedChannel: { } channel } && channel.Id == s.Knots.Id, "a channel opens in Videos, on its page");
            page = await PageAsync<CleanupViewModel>(vm, "Cleanup", null, 600);
            await Until(() => !page.IsLoading && CleanPageRow200(page, StaleKind.Note, s.Boat.Id) != null, 40);
            page.OpenCommand.Execute(CleanPageRow200(page, StaleKind.Note, s.Boat.Id));
            await Until(() => shell.CurrentPage is NotesViewModel { Editor: { } e } && e.Note.Id == s.Boat.Id, 40);
            Check(log, shell.CurrentPage is NotesViewModel { Editor: { } editor } && editor.Note.Id == s.Boat.Id, "a note opens in Notes");
            page = await PageAsync<CleanupViewModel>(vm, "Cleanup", null, 600);
            await Until(() => !page.IsLoading && CleanPageRow200(page, StaleKind.Task, s.Permit.Id) != null, 40);
            page.OpenCommand.Execute(CleanPageRow200(page, StaleKind.Task, s.Permit.Id));
            await Until(() => shell.CurrentPage is TasksViewModel { Detail: { } d } && d.Task.Id == s.Permit.Id, 40);
            Check(log, shell.CurrentPage is TasksViewModel { Detail: { } detail } && detail.Task.Id == s.Permit.Id, "a task opens in Tasks");

            // changed elsewhere: the page is up to date when it's opened again
            await store200().RunAsync(db => db.Tasks.Where(t => t.Id == s.Permit.Id).ExecuteUpdate(u => u.SetProperty(t => t.State, TaskState.Done)));
            page = await PageAsync<CleanupViewModel>(vm, "Cleanup", null, 600);
            await Until(() => !page.IsLoading && CleanPageRow200(page, StaleKind.Note, s.Boat.Id) != null, 40);
            Check(log, CleanPageRow200(page, StaleKind.Task, s.Permit.Id) == null, "done in Tasks meanwhile: off the list");

            // keep all of everything: the empty state
            foreach (var group in page.Groups.ToList()) await page.KeepAllCommand.ExecuteAsync(group);
            Check(log, page.IsEmpty && !page.HasShown && page.Kinds.Count == 0, "everything kept: “Nothing went stale”");
            await page.LoadCommand.ExecuteAsync(null);
            Check(log, page.IsEmpty, "Look again: still nothing");
        }
        finally
        {
            foreach (var t in Svc<ToastService>().Toasts.ToList()) t.Dismiss();
            CleanUncalm200(calm);
            await CleanReset200();
        }
    }

    // ===== Ctrl+K, Settings, pictures =====

    private static async Task CleanLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var calm = CleanCalm200();
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await SplitReset200(vm);
            var s = await CleanSeed200Async();
            var shell = vm.Shell!;
            Check(log, shell.AllNavItems.Any(i => i is { Key: "Cleanup", Title: "Clean-up", DefaultSection: "Tools" }), "Tools → Clean-up in the sidebar");
            var palette = ActivatorUtilities.CreateInstance<CommandPaletteViewModel>(App.Services, shell, vm);
            palette.Query = "stale";
            Check(log, palette.Results.Any(r => r.Title == "Go to Clean-up"), "Ctrl+K “stale”: Go to Clean-up");

            var page = await PageAsync<CleanupViewModel>(vm, "Cleanup", null, 900);
            await Until(() => !page.IsLoading && CleanPageRow200(page, StaleKind.Note, s.Boat.Id) != null, 40);
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "cleanup.png"));
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "cleanup-dark.png"));
            settings.Theme = theme;
            await Task.Delay(600);

            // beside another tab: Look again goes under the title
            await PageAsync<NotesViewModel>(vm, "Notes", null, 900);
            await shell.OpenBesideAsync("Cleanup");
            await Until(() => shell.SidePage is CleanupViewModel { IsLoading: false }, 40);
            await Task.Delay(900);
            var view = FindVisuals<CleanupView>(window).FirstOrDefault(v => v.IsVisible && ReferenceEquals(v.DataContext, shell.SidePage));
            Check(log, view != null && Grid.GetRow(view.Tools) == 1 && view.Tools.HorizontalAlignment == HorizontalAlignment.Left,
                $"beside Notes (narrow): Look again goes under the title ({view?.ActualWidth:0} px)");
            Capture(window, Path.Combine(dir, "cleanup-beside.png"));
            await SplitReset200(vm);

            // nothing stale
            await Svc<CleanupService>().KeepAsync(await Svc<CleanupService>().ScanAsync());
            page = await PageAsync<CleanupViewModel>(vm, "Cleanup", null, 900);
            await Until(() => !page.IsLoading && page.IsEmpty, 40);
            await Task.Delay(600);
            var empty = FindVisuals<CleanupView>(window).FirstOrDefault(v => v.IsVisible);
            Check(log, empty != null && empty.EmptyState.IsVisible && !empty.List.IsVisible, "the empty state shows");
            Capture(window, Path.Combine(dir, "cleanup-empty.png"));

            // Settings → General: the monthly note's switch
            await PageAsync<SettingsViewModel>(vm, "Settings", "General", 1200);
            var sw = FindVisuals<CheckBox>(window).FirstOrDefault(c => c.Name == "CleanupSwitch");
            Check(log, sw != null && sw.IsChecked == settings.CleanupMonthly, "Settings → General: “A clean-up pass once a month”");
        }
        finally
        {
            settings.Theme = theme;
            CleanUncalm200(calm);
            await CleanReset200();
        }
    }
}
#endif
