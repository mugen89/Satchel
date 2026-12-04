#if DEBUG
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "one bin for everything" (<c>--debug-v200-only Bin</c>): what a delete keeps (what goes with it, links
/// set to nothing, values encrypted as they were) and putting it back with its own ids; a tab's own Undo; private things and
/// private tabs; 30 days; what can't come back; deletes in several tabs; pins; the page (filters, search, put back, delete for
/// good, empty); pictures. Made-up names.
/// </summary>
internal static partial class DebugAutomation
{
    /// <summary>Recently deleted, empty: the bin, the Notes trash and the File vault's.</summary>
    private static async Task BinReset200()
    {
        var store = Svc<DataStore>();
        await store.RunAsync(db =>
        {
            db.BinEntries.IgnoreQueryFilters().ExecuteDelete();
            db.Notes.IgnoreQueryFilters().Where(n => n.IsTrashed).ExecuteDelete();
            Bin.Tidy((SqliteConnection)db.Database.GetDbConnection(), null);
        });
        var files = store.Run(db => db.VaultFiles.IgnoreQueryFilters().Where(f => f.TrashedAt != null).Select(f => f.Id).ToList());
        if (files.Count > 0) await Svc<FileVault>().DeleteForeverAsync(files.Select(id => new VaultFile { Id = id }).ToList());
    }

    private static List<BinEntry> BinEntries200() =>
        Svc<DataStore>().Run(db => db.BinEntries.IgnoreQueryFilters().AsNoTracking().OrderBy(e => e.Id).ToList());

    private static long BinScalar200(string sql) => Svc<DataStore>().Run(db =>
    {
        using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt64(cmd.ExecuteScalar() ?? 0L);
    });

    /// <summary>The rows an entry keeps (one per row the delete touched).</summary>
    private static long BinKept200(int entry) => BinScalar200($"SELECT COUNT(DISTINCT \"Seq\") FROM \"BinCells\" WHERE \"EntryId\" = {entry};");

    // ===== what a delete keeps, and putting it back =====

    private static async Task BinCapture200Async(StringBuilder log)
    {
        await BinReset200();
        var store = Svc<DataStore>();

        // a board with three sticky notes and a string between two: the database takes them with it
        var board = new Board { Name = "Garden ideas" };
        await store.AddAsync(board);
        var stickies = new[] { "Raised beds", "Rain barrel", "Bean tunnel" }.Select(t => new StickyNote { BoardId = board.Id, Text = t }).ToList();
        await store.AddRangeAsync(stickies);
        var link = new BoardLink { BoardId = board.Id, FromId = stickies[0].Id, ToId = stickies[1].Id };
        await store.AddAsync(link);
        await store.DeleteAsync(board);
        var entries = BinEntries200();
        var e = entries.SingleOrDefault();
        Check(log, e is { Tab: "Board", ItemType: "Board", Count: 1, Title: "Garden ideas", Rows: 5 } && e.ItemIds == $",{board.Id},",
            $"a board deleted: one entry — Board, “{e?.Title}”, {e?.Rows} rows (the board, its 3 notes and the string)");
        Check(log, store.Run(db => !db.Boards.IgnoreQueryFilters().Any(b => b.Id == board.Id) && !db.Stickies.IgnoreQueryFilters().Any(s => s.BoardId == board.Id)),
            "… and it's gone from the Board tab, with its notes");
        Check(log, e != null && BinKept200(e.Id) == 5, $"five rows kept ({(e == null ? 0 : BinKept200(e.Id))})");
        long sealedText = BinScalar200($"SELECT COUNT(*) FROM \"BinCells\" WHERE \"Col\" = 'Text' AND \"Old\" LIKE '%Rain barrel%';");
        Check(log, sealedText == 0, "what it kept stays encrypted (no note's text in the clear)");

        var back = await store.RestoreFromBinAsync(e?.Id ?? 0);
        Check(log, back.Problem == null && back.Tables.Contains("Boards") && back.Tables.Contains("Stickies") && back.Tables.Contains("BoardLinks"),
            $"put back ({back.Problem ?? string.Join(", ", back.Tables)})");
        var (b2, s2, l2) = store.Run(db => (db.Boards.IgnoreQueryFilters().AsNoTracking().FirstOrDefault(b => b.Id == board.Id),
            db.Stickies.IgnoreQueryFilters().AsNoTracking().Where(s => s.BoardId == board.Id).OrderBy(s => s.Id).ToList(),
            db.BoardLinks.IgnoreQueryFilters().AsNoTracking().FirstOrDefault(l => l.Id == link.Id)));
        Check(log, b2?.Name == "Garden ideas" && s2.Select(s => s.Id).SequenceEqual(stickies.Select(s => s.Id)) && s2.Select(s => s.Text).SequenceEqual(["Raised beds", "Rain barrel", "Bean tunnel"]),
            "the board is back with its own id, its notes with theirs, their text readable");
        Check(log, l2 is { } l && l.FromId == stickies[0].Id && l.ToId == stickies[1].Id, "the string between them too");
        Check(log, BinEntries200().Count == 0 && BinScalar200("SELECT COUNT(*) FROM \"BinCells\";") == 0, "the entry and what it kept are gone");

        // a list: its tasks lose it (the database sets them to no list) — putting it back gives it back to them
        var list = new TaskList { Name = "Allotment" };
        await store.AddAsync(list);
        var tasks = new[] { "Order seed potatoes", "Fix the gate" }.Select(t => new TaskItem { Title = t, ListId = list.Id }).ToList();
        await store.AddRangeAsync(tasks);
        await store.DeleteAsync(list);
        e = BinEntries200().SingleOrDefault();
        var lost = store.Run(db => db.Tasks.IgnoreQueryFilters().Where(t => t.Id == tasks[0].Id || t.Id == tasks[1].Id).Select(t => t.ListId).ToList());
        Check(log, e is { Rows: 1, ItemType: "TaskList" } && lost.All(l => l == null) && e != null && BinKept200(e.Id) == 3,
            $"a list deleted: its tasks are in no list, and that's kept too ({e?.Rows} deleted, {(e == null ? 0 : BinKept200(e.Id))} kept)");
        back = await store.RestoreFromBinAsync(e?.Id ?? 0);
        var again = store.Run(db => db.Tasks.IgnoreQueryFilters().Where(t => t.Id == tasks[0].Id || t.Id == tasks[1].Id).Select(t => t.ListId).ToList());
        Check(log, back.Problem == null && again.All(l => l == list.Id) && back.Tables.Contains("Tasks"), "put back: the tasks are in it again");

        // an encrypted value is sealed afresh each time it's saved: what it hides is what's compared
        var category = new SoftwareCategory { Name = "Utilities" };
        var app = new SoftwareItem { Name = "Mapmaker", Category = "Utilities" };
        await store.AddAsync(category);
        await store.AddAsync(app);
        await store.BinAsync(category, db =>
        {
            db.Attach(app);
            app.Category = "Other";
            db.Entry(app).Property(x => x.Category).IsModified = true;
            db.Remove(category);
            db.SaveChanges();
        });
        var sealedBefore = BinScalar200($"SELECT length(\"Category\") FROM \"SoftwareItems\" WHERE \"Id\" = {app.Id};");
        string Cipher() => store.Run(db =>
        {
            using var cmd = db.Database.GetDbConnection().CreateCommand();
            cmd.CommandText = $"SELECT \"Category\" FROM \"SoftwareItems\" WHERE \"Id\" = {app.Id};";
            return cmd.ExecuteScalar()?.ToString() ?? "";
        });
        var cipher1 = Cipher();
        await store.UpdateAsync(app); // saved again, the same text
        Check(log, sealedBefore > 0 && Cipher() != cipher1 && !cipher1.Contains("Other", StringComparison.Ordinal), "saved again with the same text: sealed afresh (other bytes)");
        e = BinEntries200().SingleOrDefault();
        back = await store.RestoreFromBinAsync(e?.Id ?? 0);
        var cat = store.Run(db => db.SoftwareItems.IgnoreQueryFilters().AsNoTracking().First(s => s.Id == app.Id).Category);
        Check(log, back.Problem == null && cat == "Utilities", $"saved again with the same text: still put back (“{cat}”)");
        await store.BinAsync(category, db =>
        {
            db.Attach(app);
            app.Category = "Other";
            db.Entry(app).Property(x => x.Category).IsModified = true;
            db.Remove(category);
            db.SaveChanges();
        });
        app.Category = "Maps";
        await store.UpdateAsync(app); // changed since
        e = BinEntries200().SingleOrDefault();
        back = await store.RestoreFromBinAsync(e?.Id ?? 0);
        var (cat2, there) = store.Run(db => (db.SoftwareItems.IgnoreQueryFilters().AsNoTracking().First(s => s.Id == app.Id).Category,
            db.SoftwareCategories.IgnoreQueryFilters().Any(c => c.Id == category.Id)));
        Check(log, back.Problem == null && there && cat2 == "Maps", $"changed since: the category comes back, the newer value stays (“{cat2}”)");

        // a row the delete added (a video's "deleted" mark) goes when it's put back
        var video = new Video { YoutubeId = "zz-made-up-1", Title = "Paper boats" };
        await store.AddAsync(video);
        await store.BinAsync(video, db =>
        {
            db.Remove(video);
            db.Add(new VideoDeleted { YoutubeId = "zz-made-up-1" });
            db.SaveChanges();
        });
        e = BinEntries200().SingleOrDefault();
        back = await store.RestoreFromBinAsync(e?.Id ?? 0);
        var (vback, marks) = store.Run(db => (db.Videos.IgnoreQueryFilters().Any(v => v.Id == video.Id),
            db.DeletedVideos.IgnoreQueryFilters().AsEnumerable().Count(d => d.YoutubeId == "zz-made-up-1")));
        Check(log, back.Problem == null && vback && marks == 0, $"a video put back: its “deleted” mark goes ({marks} left)");

        // two at once: one entry
        var s1 = new Snippet { Title = "git log --oneline" };
        var s2b = new Snippet { Title = "dotnet watch" };
        var s3 = new Snippet { Title = "rg -n TODO" };
        await store.AddRangeAsync([s1, s2b, s3]);
        await store.DeleteRangeAsync([s1, s2b, s3]);
        e = BinEntries200().SingleOrDefault();
        Check(log, e is { Count: 3 } && e.Title == "git log --oneline, dotnet watch and 1 more" && BinKinds.Of(e.ItemType)?.Text(e.Count) == "3 snippets",
            $"three deleted at once: one entry (“{e?.Title}”)");
        await BinReset200();

        // what the bin doesn't keep is deleted for good, as before (notes have their own trash)
        var note = new Note { Type = NoteType.Text, Title = "Left empty" };
        await store.AddAsync(note);
        await store.DeleteAsync(note);
        Check(log, BinEntries200().Count == 0, "a note deleted for good (they have their trash): not in the bin");
        await store.DeleteForGoodAsync(await AddSnippet200("echo made-up"));
        Check(log, BinEntries200().Count == 0, "deleted for good: not in the bin");

        // how long a delete takes now (its triggers come and go with it), against one for good
        var binned = new List<long>();
        var plain = new List<long>();
        for (int i = 0; i < 6; i++)
        {
            var a = await AddSnippet200($"made-up {i}");
            var b = await AddSnippet200($"made-up plain {i}");
            var clock = Stopwatch.StartNew();
            await store.DeleteAsync(a);
            binned.Add(clock.ElapsedMilliseconds);
            clock.Restart();
            await store.DeleteForGoodAsync(b);
            plain.Add(clock.ElapsedMilliseconds);
        }
        Check(log, binned.Skip(1).Max() < 1500, $"a delete into the bin: {string.Join(", ", binned)} ms (for good: {string.Join(", ", plain)} ms)");
        await BinReset200();
    }

    private static async Task<Snippet> AddSnippet200(string title)
    {
        var s = new Snippet { Title = title };
        await Svc<DataStore>().AddAsync(s);
        return s;
    }

    // ===== a tab's own Undo =====

    private static async Task BinUndo200Async(StringBuilder log)
    {
        await BinReset200();
        var store = Svc<DataStore>();
        var board = new Board { Name = "Kitchen plans" };
        await store.AddAsync(board);
        var sticky = new StickyNote { BoardId = board.Id, Text = "Tiles" };
        await store.AddAsync(sticky);
        await store.DeleteAsync(sticky);
        Check(log, BinEntries200().Count == 1, "a sticky note deleted: in the bin");
        sticky.Id = 0;
        await store.AddAsync(sticky); // the Board's Undo: the very note again, as a new one
        Check(log, BinEntries200().Count == 0, "the Board's Undo puts it back: the bin lets it go (no second copy to put back)");

        var worlds = Svc<WorldService>();
        var world = new World { Name = "Saltmarsh" };
        await store.AddAsync(world);
        var harbour = new WorldPage { WorldId = world.Id, Title = "The harbour" };
        var inn = new WorldPage { WorldId = world.Id, Title = "The Gull inn" };
        await store.AddRangeAsync([harbour, inn]);
        await worlds.AddRelationAsync(world.Id, inn.Id, harbour.Id, "looks over");
        var (whole, relations) = await worlds.DeletePageAsync(harbour);
        Check(log, BinEntries200() is [{ ItemType: "WorldPage", Rows: 2 }], "a page deleted with its relation: one entry");
        await worlds.RestorePageAsync(whole, relations); // Undo: a copy, with its own id
        Check(log, BinEntries200().Count == 0, "Worlds' Undo (a copy with the page's own id): the bin lets it go");

        // taking back what was just added isn't a delete
        var meals = Svc<MealService>();
        var plan = new[] { "Pea risotto", "Lentil soup" }.Select(t => new MealEntry { Title = t, Date = DateTime.Today.AddDays(1) }).ToList();
        await store.AddRangeAsync(plan);
        await meals.DeleteAsync(plan, bin: false);
        Check(log, BinEntries200().Count == 0, "Meals: taking back a copied week isn't in the bin");
        var plan2 = new[] { "Pea risotto", "Lentil soup" }.Select(t => new MealEntry { Title = t, Date = DateTime.Today.AddDays(2) }).ToList();
        await store.AddRangeAsync(plan2);
        var undo = await meals.DeleteAsync(plan2);
        var e = BinEntries200().SingleOrDefault();
        Check(log, e is { Tab: "Meals", Count: 2 } && BinKinds.Of(e.ItemType)?.Text(e.Count) == "2 meals", $"two meals deleted: one entry (“{e?.Title}”)");
        await undo();
        Check(log, BinEntries200().Count == 0, "Meals' Undo: the bin lets them go");
        DateTime d1 = DateTime.Today.AddDays(1), d2 = DateTime.Today.AddDays(2);
        await store.RunAsync(db => db.MealEntries.IgnoreQueryFilters().Where(m => m.Date == d1 || m.Date == d2).ExecuteDelete());
    }

    // ===== private things, private tabs =====

    private static async Task BinPrivacy200Async(StringBuilder log)
    {
        await BinReset200();
        var store = Svc<DataStore>();
        var settings = Svc<SettingsService>().Current;
        bool showBefore = settings.ShowPrivate;
        var tabsBefore = settings.PrivateTabs;
        try
        {
            settings.ShowPrivate = true;
            await Task.Delay(300);
            var secret = new Board { Name = "Surprise party", IsPrivate = true };
            var open = new Board { Name = "Reading nook" };
            await store.AddAsync(secret);
            await store.AddAsync(open);
            var onSecret = new StickyNote { BoardId = secret.Id, Text = "Balloons" };
            await store.AddAsync(onSecret);
            await store.DeleteAsync(onSecret);
            await store.DeleteAsync(secret);
            await store.DeleteAsync(open);
            var all = BinEntries200();
            Check(log, all.Count == 3 && all[0].IsPrivate && all[1].IsPrivate && !all[2].IsPrivate,
                "a note on a private board is private in the bin (as it was shown), the private board too, the other board isn't");
            int shown = store.Run(db => db.BinEntries.Count());
            settings.ShowPrivate = false;
            await Task.Delay(300);
            int hidden = store.Run(db => db.BinEntries.Count());
            Check(log, shown == 3 && hidden == 1, $"private items hidden: the bin shows 1 of 3 ({hidden})");
            settings.PrivateTabs = string.Join(",", PrivacyState.ParseTabs(tabsBefore).Append("Board"));
            await Task.Delay(500);
            Check(log, store.Run(db => db.BinEntries.Count()) == 0, "Board as a private tab: none of its things while private items are hidden");
            settings.ShowPrivate = true;
            await Task.Delay(300);
            Check(log, store.Run(db => db.BinEntries.Count()) == 3, "shown again: all three");
        }
        finally
        {
            settings.PrivateTabs = tabsBefore;
            settings.ShowPrivate = showBefore;
            await Task.Delay(500);
            await BinReset200();
        }
    }

    // ===== 30 days =====

    private static async Task BinPurge200Async(MainWindowViewModel vm, StringBuilder log)
    {
        await BinReset200();
        var store = Svc<DataStore>();
        var old = await AddSnippet200("awk '{print $1}'");
        var young = await AddSnippet200("jq .name");
        await store.DeleteAsync(old);
        await store.DeleteAsync(young);
        var es = BinEntries200();
        int oldId = es[0].Id, youngId = es[1].Id;
        await store.RunAsync(db =>
        {
            db.BinEntries.IgnoreQueryFilters().Where(e => e.Id == oldId).ExecuteUpdate(s => s.SetProperty(e => e.DeletedAt, DateTime.Now.AddDays(-31)));
            db.BinEntries.IgnoreQueryFilters().Where(e => e.Id == youngId).ExecuteUpdate(s => s.SetProperty(e => e.DeletedAt, DateTime.Today.AddDays(-29).AddMinutes(1)));
        });
        int gone = await store.PurgeBinAsync();
        es = BinEntries200();
        Check(log, gone == 1 && es.Count == 1 && es[0].Id == youngId, $"31 days: gone for good; 29 days: still there ({gone} purged)");
        Check(log, BinKept200(oldId) == 0 && BinKept200(youngId) > 0, "what the old one kept went with it");
        var page = new BinViewModel(vm.Shell!, store, Svc<DialogService>(), Svc<ToastService>(), Svc<FileVault>());
        await page.LoadAsync();
        var row = page.Days.SelectMany(d => d.Rows).SingleOrDefault();
        Check(log, row?.Left == "1 day left" && row.Soon, $"the list says how long it has (“{row?.Left}”)");
        await BinReset200();
    }

    // ===== what can't come back =====

    private static async Task BinConflict200Async(StringBuilder log)
    {
        await BinReset200();
        var store = Svc<DataStore>();
        var board = new Board { Name = "Shed shelves" };
        await store.AddAsync(board);
        var sticky = new StickyNote { BoardId = board.Id, Text = "Paint tins" };
        await store.AddAsync(sticky);
        await store.DeleteAsync(sticky);
        await store.DeleteForGoodAsync(board);
        var e = BinEntries200().Single();
        var back = await store.RestoreFromBinAsync(e.Id);
        Check(log, back.Problem == "Its board has been deleted since." && back.Missing == "board", $"its board deleted for good since: it can't come back (“{back.Problem}”, {back.Missing})");
        Check(log, !store.Run(db => db.Stickies.IgnoreQueryFilters().Any(s => s.Id == sticky.Id)) && BinEntries200().Count == 1, "nothing changed: it waits in the bin");
        await store.DeleteFromBinAsync([e.Id]);
        back = await store.RestoreFromBinAsync(e.Id);
        Check(log, back.Problem != null && back.Entry == null, $"deleted for good from the bin: nothing to put back (“{back.Problem}”)");
        Check(log, BinScalar200("SELECT COUNT(*) FROM \"BinCells\";") == 0, "… and what it kept is gone");
    }

    // ===== deletes in several tabs =====

    private static async Task BinTabs200Async(MainWindowViewModel vm, StringBuilder log)
    {
        await BinReset200();
        var store = Svc<DataStore>();

        // Home & car: a thing with its jobs and log, in the bin's one transaction (it had its own)
        var home = Svc<HomeService>();
        var bike = new HomeItem { Kind = HomeItemKind.Vehicle, Name = "Blue cargo bike" };
        await home.SaveAsync(bike);
        await home.SaveAsync(new HomeJob { ItemId = bike.Id, Kind = HomeJobKind.Check, Title = "Brake pads", DueOn = DateTime.Today.AddDays(9) });
        await home.SaveAsync(new HomeLog { ItemId = bike.Id, Kind = HomeLogKind.Repair, Amount = 14m });
        await home.DeleteAsync(bike);
        var e = BinEntries200().SingleOrDefault();
        Check(log, e is { Tab: "HomeCar", Rows: 3, Title: "Blue cargo bike" }, $"Home & car: the bike, its job and its log in one entry ({e?.Rows})");
        var back = await store.RestoreFromBinAsync(e?.Id ?? 0);
        Check(log, back.Problem == null && store.Run(db => db.HomeJobs.IgnoreQueryFilters().Count(j => j.ItemId == bike.Id) == 1 && db.HomeLogs.IgnoreQueryFilters().Count(l => l.ItemId == bike.Id) == 1),
            "put back with its job and log");
        await home.DeleteAsync(bike);
        await BinReset200();

        // Worlds: a world with its pages and relations
        var worlds = Svc<WorldService>();
        var world = new World { Name = "Hollow Fen" };
        await store.AddAsync(world);
        var a = new WorldPage { WorldId = world.Id, Title = "Mill" };
        var b = new WorldPage { WorldId = world.Id, Title = "Ferry" };
        await store.AddRangeAsync([a, b]);
        await worlds.AddRelationAsync(world.Id, a.Id, b.Id, "trades with");
        await worlds.DeleteWorldAsync(world);
        e = BinEntries200().SingleOrDefault();
        Check(log, e is { Tab: "Worlds", Rows: 4 }, $"Worlds: the world, its two pages and the relation ({e?.Rows})");
        back = await store.RestoreFromBinAsync(e?.Id ?? 0);
        Check(log, back.Problem == null && store.Run(db => db.WorldPages.IgnoreQueryFilters().Count(p => p.WorldId == world.Id) == 2 && db.WorldRelations.IgnoreQueryFilters().Count(r => r.WorldId == world.Id) == 1),
            "put back whole");
        await worlds.DeleteWorldAsync(world);
        await BinReset200();

        // Music: a playlist with its songs; songs taken out of a playlist
        var music = Svc<MusicService>();
        var playlist = new MusicPlaylist { Name = "Rainy Sunday" };
        await store.AddAsync(playlist);
        var songs = new[] { "Low tide", "Window seat", "Slow kettle" }.Select((t, i) => new MusicTrack { PlaylistId = playlist.Id, YoutubeId = $"zz-made-up-{i}", Title = t }).ToList();
        await store.AddRangeAsync(songs);
        await music.RemoveAsync([songs[2].Id]);
        e = BinEntries200().SingleOrDefault();
        Check(log, e is { Tab: "Music", ItemType: "MusicTrack", Title: "Slow kettle" }, $"Music: a song taken out of its playlist (“{e?.Title}”)");
        await music.DeletePlaylistAsync(playlist);
        var es = BinEntries200();
        Check(log, es.Count == 2 && es[1] is { ItemType: "MusicPlaylist", Rows: 3, Title: "Rainy Sunday" }, $"the playlist with its two songs ({es.LastOrDefault()?.Rows})");
        back = await store.RestoreFromBinAsync(es[1].Id);
        Check(log, back.Problem == null && store.Run(db => db.MusicTracks.IgnoreQueryFilters().Count(t => t.PlaylistId == playlist.Id)) == 2, "put back with its songs");
        back = await store.RestoreFromBinAsync(es[0].Id);
        Check(log, back.Problem == null && store.Run(db => db.MusicTracks.IgnoreQueryFilters().Count(t => t.PlaylistId == playlist.Id)) == 3, "the song too, once its playlist is back");
        await music.DeletePlaylistAsync(playlist);
        await BinReset200();

        // Gamble: a session with its games
        var gamble = Svc<GambleService>();
        var session = new GambleEntry { Title = "Friday spins", Date = DateTime.Today };
        await store.AddAsync(session);
        await store.AddRangeAsync([new PokerGame { SessionId = session.Id, BuyInText = "5" }, new PokerGame { SessionId = session.Id, BuyInText = "10" }]);
        var undo = await gamble.DeleteAsync([session]);
        e = BinEntries200().SingleOrDefault();
        Check(log, e is { Tab: "Gamble", Rows: 3 }, $"Gamble: a session with its two games ({e?.Rows})");
        back = await store.RestoreFromBinAsync(e?.Id ?? 0);
        Check(log, back.Problem == null && store.Run(db => db.PokerGames.IgnoreQueryFilters().Count(g => g.SessionId == session.Id)) == 2, "put back with its games");
        await gamble.DeleteAsync([session]);
        await BinReset200();

        // the kinds: each is a table of the database, from a tab of the sidebar
        var tables = store.Run(db => db.Model.GetEntityTypes().Select(t => t.ClrType).ToHashSet());
        var keys = vm.Shell!.AllNavItems.Select(i => i.Key).ToHashSet();
        var odd = BinKinds.All.Where(k => !tables.Contains(k.Type) || !keys.Contains(k.Tab) || k.Bits == 0).Select(k => k.Type.Name).ToList();
        Check(log, odd.Count == 0 && BinKinds.All.Count() > 80, $"{BinKinds.All.Count()} kinds, each a table from a tab with its privacy bit{(odd.Count > 0 ? ": not " + string.Join(", ", odd) : "")}");
        Check(log, BinKinds.Of(typeof(Payment))!.Title(new Payment { Amount = 12.5m, Date = new DateTime(2026, 11, 3) }).StartsWith("Payment of", StringComparison.Ordinal),
            "a payment's title says what it was");
    }

    // ===== pins =====

    private static async Task BinPins200Async(MainWindowViewModel vm, StringBuilder log)
    {
        try
        {
            await PinsReset200(vm);
            await BinReset200();
            var shell = vm.Shell!;
            var store = Svc<DataStore>();
            var board = new Board { Name = "Balcony herbs" };
            await store.AddAsync(board);
            var pin = SidebarPin.For(board)!;
            await shell.TogglePinAsync(pin);
            await shell.RefreshPinsAsync();
            Check(log, shell.Pins.Any(p => p.Pin == pin), "a board pinned");
            await store.DeleteAsync(board);
            await shell.RefreshPinsAsync();
            var settings = Svc<SettingsService>().Current;
            Check(log, !shell.Pins.Any(p => p.Pin == pin) && settings.Pins.Contains(pin), "deleted: its pin waits, hidden, while it's in the bin");
            var back = await store.RestoreFromBinAsync(BinEntries200().Single().Id);
            await shell.RestoredAsync(back.Tables);
            Check(log, shell.Pins.Any(p => p.Pin == pin && p.Title == "Balcony herbs"), "put back: the pin is there again");
            await store.DeleteAsync(board);
            await store.DeleteFromBinAsync(BinEntries200().Select(e => e.Id).ToList());
            await shell.RefreshPinsAsync();
            Check(log, !settings.Pins.Contains(pin), "deleted for good from the bin: the pin goes");
        }
        finally
        {
            await PinsReset200(vm);
        }
    }

    // ===== the page =====

    /// <summary>Things deleted in a few tabs, a note in the Notes trash.</summary>
    private static async Task<(Board Board, Snippet Snippet, TaskItem Task, Note Note)> BinSeed200(MainWindowViewModel vm)
    {
        var store = Svc<DataStore>();
        var board = new Board { Name = "Garden ideas" };
        await store.AddAsync(board);
        await store.AddRangeAsync(new[] { "Raised beds", "Rain barrel" }.Select(t => new StickyNote { BoardId = board.Id, Text = t }).ToList());
        var snippet = await AddSnippet200("git stash list");
        var task = new TaskItem { Title = "Renew the library card" };
        await store.AddAsync(task);
        var note = new Note { Type = NoteType.Text, Title = "Old packing list", IsTrashed = true, TrashedAt = DateTime.Now.AddMinutes(-5) };
        await store.AddAsync(note);
        await store.DeleteAsync(board);
        await store.DeleteAsync(snippet);
        await store.DeleteAsync(task);
        foreach (var key in new[] { "Board", "Snippets", "Tasks", "Notes" }) await vm.Shell!.ForgetPageAsync(key);
        return (board, snippet, task, note);
    }

    private static async Task BinPage200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        try
        {
            await BinReset200();
            await SplitReset200(vm);
            var shell = vm.Shell!;
            Check(log, shell.AllNavItems.Any(i => i is { Key: "Bin", Title: "Recently deleted", DefaultSection: "Tools" }), "Recently deleted is a tab, under Tools");
            var (board, _, _, note) = await BinSeed200(vm);
            // Board open earlier, kept: it hears of what's put back (written past the watch on what changes)
            var boards = await PageAsync<BoardViewModel>(vm, "Board", null, 900);
            Check(log, !boards.Boards.Any(b => b.Id == board.Id), "the Board tab, kept: no “Garden ideas”");
            var page = await PageAsync<BinViewModel>(vm, "Bin", null, 900);
            await Until(() => page.Days.Count > 0, 30);
            var rows = page.Days.SelectMany(d => d.Rows).ToList();
            Check(log, page.Days.Count == 1 && page.Days[0].Title == "Today" && rows.Count == 4, $"four things, under Today ({rows.Count})");
            var boardRow = rows.FirstOrDefault(r => r.Title == "Garden ideas");
            Check(log, boardRow is { TabTitle: "Board", Left: "30 days left" } && boardRow.What.Contains("board, and 2 things with it", StringComparison.Ordinal),
                $"the board: “{boardRow?.TabTitle} · {boardRow?.What}”, {boardRow?.Left}");
            var noteRow = rows.FirstOrDefault(r => r.Source == BinRow.TrashedNote);
            Check(log, noteRow is { Title: "Old packing list", TabTitle: "Notes" } && noteRow.Left.Contains("Notes trash", StringComparison.Ordinal), $"the trashed note too (“{noteRow?.Left}”)");
            Check(log, page.Tabs.Count == 5 && page.Tabs[0] is { Key: "", Count: 4, IsSelected: true }, $"chips: All and the four tabs ({page.Tabs.Count})");
            page.Search = "garden";
            await Task.Delay(200);
            Check(log, page.Days.SelectMany(d => d.Rows).Select(r => r.Title).SequenceEqual(["Garden ideas"]), "search: “garden” finds the board");
            page.Search = "zzz-nothing";
            await Task.Delay(200);
            Check(log, page.NoMatch && !page.HasShown, "nothing fits: says so");
            page.Search = "";
            page.ShowTabCommand.Execute(page.Tabs.First(t => t.Key == "Snippets"));
            Check(log, page.Days.SelectMany(d => d.Rows).Select(r => r.Title).SequenceEqual(["git stash list"]) && page.Tabs.Single(t => t.IsSelected).Key == "Snippets",
                "a chip: only what came from Snippets");
            page.ShowTabCommand.Execute(page.Tabs[0]);
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "bin-page.png"));

            // put back: in its tab again, with a way to open it
            var toasts = Svc<ToastService>();
            await page.RestoreCommand.ExecuteAsync(boardRow);
            var toast = toasts.Toasts.LastOrDefault();
            Check(log, toast?.Message == "“Garden ideas” is back in Board" && toast.ActionText == "Open", $"put back: “{toast?.Message}” — {toast?.ActionText}");
            Check(log, store200().Run(db => db.Boards.Any(b => b.Id == board.Id) && db.Stickies.Count(s => s.BoardId == board.Id) == 2), "the board is back, with its notes");
            Check(log, page.Days.SelectMany(d => d.Rows).Count() == 3, "and it left the list");
            toast?.Action?.Invoke();
            await Until(() => shell.SelectedItem?.Key == "Board" && shell.GetPage<BoardViewModel>("Board")?.SelectedBoard?.Id == board.Id, 40);
            Check(log, shell.GetPage<BoardViewModel>("Board")?.SelectedBoard?.Id == board.Id, "Open: the Board tab caught up, on that board");

            // the note, put back into Notes
            page = await PageAsync<BinViewModel>(vm, "Bin", null, 600);
            await page.RestoreCommand.ExecuteAsync(page.Days.SelectMany(d => d.Rows).First(r => r.Source == BinRow.TrashedNote));
            Check(log, store200().Run(db => db.Notes.Any(n => n.Id == note.Id && !n.IsTrashed)), "the note is out of the Notes trash");

            // delete for good: asked first
            var snippetRow = page.Days.SelectMany(d => d.Rows).First(r => r.Title == "git stash list");
            var asking = page.DeleteForGoodCommand.ExecuteAsync(snippetRow);
            var ask = await Dialog1411<ConfirmDialogViewModel>();
            Check(log, ask?.Message.Contains("can't be put back", StringComparison.Ordinal) == true, $"delete for good: asked first (“{ask?.Message}”)");
            ask?.ConfirmCommand.Execute(null);
            await asking;
            Check(log, page.Days.SelectMany(d => d.Rows).Count() == 1 && BinEntries200().Count == 1, "gone from the list and the bin");

            // empty: says what's in it
            var trashed = new Note { Type = NoteType.Text, Title = "Draft speech", IsTrashed = true, TrashedAt = DateTime.Now };
            await store200().AddAsync(trashed);
            await page.LoadAsync();
            var emptying = page.EmptyCommand.ExecuteAsync(null);
            ask = await Dialog1411<ConfirmDialogViewModel>();
            Check(log, ask?.Title == "Empty Recently deleted?" && ask.Message.Contains("1 note in the Notes trash", StringComparison.Ordinal), $"Empty: asked, the trashed note said (“{ask?.Message}”)");
            ask?.ConfirmCommand.Execute(null);
            await emptying;
            Check(log, page.IsEmpty && BinEntries200().Count == 0 && !store200().Run(db => db.Notes.IgnoreQueryFilters().Any(n => n.Id == trashed.Id)), "emptied: nothing left, the note deleted for good");
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "bin-empty.png"));
        }
        finally
        {
            await BinReset200();
            await SplitReset200(vm);
        }
    }

    private static DataStore store200() => Svc<DataStore>();

    // ===== pictures =====

    private static async Task BinLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await BinReset200();
            await SplitReset200(vm);
            await BinSeed200(vm);
            var older = await AddSnippet200("docker ps -a");
            await store200().DeleteAsync(older);
            int olderId = BinEntries200().Max(e => e.Id);
            await store200().RunAsync(db => db.BinEntries.IgnoreQueryFilters().Where(e => e.Id == olderId).ExecuteUpdate(s => s.SetProperty(e => e.DeletedAt, DateTime.Now.AddDays(-28))));
            var page = await PageAsync<BinViewModel>(vm, "Bin", null, 1200);
            await Until(() => page.Days.Count > 1, 30);
            Check(log, page.Days.Count == 2 && page.Days.SelectMany(d => d.Rows).Count(r => r.Soon) == 1, "two days; the old one goes soon (marked)");
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "bin-look.png"));
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "bin-look-dark.png"));
            settings.Theme = theme;
            await Task.Delay(600);
            // beside another tab
            await vm.Shell!.OpenBesideAsync("Tasks", focus: false);
            await Task.Delay(1200);
            Capture(window, Path.Combine(dir, "bin-beside.png"));
        }
        finally
        {
            settings.Theme = theme;
            await BinReset200();
            await SplitReset200(vm);
        }
    }
}
#endif
