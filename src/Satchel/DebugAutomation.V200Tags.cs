#if DEBUG
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;
using Satchel.Views.Pages;
using WKey = System.Windows.Input.Key;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Tags across tabs" (<c>--debug-v200-only Tag</c>): one set of tags read from every tab (spellings, a song's
/// copies, private things and tabs, the trash, read again when something with tags is saved); renaming (everywhere, not an
/// edit, Undo, putting two together); taking a tag off everything (Recently deleted) and off one thing; the page (the
/// overview, a tag's page, chips, open, take off, rename, remove, Esc, in step beside another tab); pins; suggestions in tag
/// boxes (Enter, Tab, ↑ ↓, Esc before a dialog's, a box's own Enter); the palette; pictures. Made-up names.
/// </summary>
internal static partial class DebugAutomation
{
    /// <summary>What these checks made (they go again as each part starts and ends).</summary>
    private static readonly List<Entity> _tagMade200 = [];

    /// <summary>The tags these checks use: the others in the database are left out of what's compared.</summary>
    private static readonly HashSet<string> TagNames200 = new(StringComparer.Ordinal)
    {
        "car", "garden", "carpentry", "paperwork", "local", "drive", "surprise", "vehicle", "auto", "tools", "cheap"
    };

    private sealed record TagSeed200(Note Insurance, Note Hedge, Note Secret, Note Trashed, TaskItem Service, Bookmark Garage, Snippet Tyres,
        Project Shed, MusicTrack SongA, MusicTrack SongB);

    private static T Made200<T>(T thing) where T : Entity
    {
        _tagMade200.Add(thing);
        return thing;
    }

    private static async Task TagReset200()
    {
        var made = _tagMade200.ToList();
        _tagMade200.Clear();
        List<int> Ids<T>() where T : Entity => made.OfType<T>().Select(e => e.Id).Where(id => id > 0).ToList();
        var notes = Ids<Note>();
        var tasks = Ids<TaskItem>();
        var marks = Ids<Bookmark>();
        var snippets = Ids<Snippet>();
        var projects = Ids<Project>();
        var tracks = Ids<MusicTrack>();
        var lists = Ids<MusicPlaylist>();
        var boards = Ids<Board>();
        var contacts = Ids<Contact>();
        await store200().RunAsync(db =>
        {
            db.Notes.IgnoreQueryFilters().Where(x => notes.Contains(x.Id)).ExecuteDelete();
            db.Tasks.IgnoreQueryFilters().Where(x => tasks.Contains(x.Id)).ExecuteDelete();
            db.Bookmarks.IgnoreQueryFilters().Where(x => marks.Contains(x.Id)).ExecuteDelete();
            db.Snippets.IgnoreQueryFilters().Where(x => snippets.Contains(x.Id)).ExecuteDelete();
            db.Projects.IgnoreQueryFilters().Where(x => projects.Contains(x.Id)).ExecuteDelete();
            db.MusicTracks.IgnoreQueryFilters().Where(x => tracks.Contains(x.Id)).ExecuteDelete();
            db.MusicPlaylists.IgnoreQueryFilters().Where(x => lists.Contains(x.Id)).ExecuteDelete();
            db.Boards.IgnoreQueryFilters().Where(x => boards.Contains(x.Id)).ExecuteDelete();
            db.Contacts.IgnoreQueryFilters().Where(x => contacts.Contains(x.Id)).ExecuteDelete();
            db.TagInfos.IgnoreQueryFilters().ExecuteDelete();
        });
        var settings = Svc<SettingsService>().Current;
        if (settings.Pins.Any(p => p.Kind == SidebarPin.Tag)) settings.Pins = settings.Pins.Where(p => p.Kind != SidebarPin.Tag).ToList();
        await RecentReset200();
    }

    /// <summary>
    /// #car on a note, a private note, a note in the trash, a task (as “#Car”), a bookmark, a snippet and a song in two playlists;
    /// #garden on a note and a project (with #carpentry).
    /// </summary>
    /// <summary>Recently changed as it is: each row and its time (an edit of a thing already listed moves its row's time).</summary>
    private static string RecentState200() => string.Join(";", RecentRows200().Select(r => $"{r.Id}@{r.ChangedAt:O}"));

    private static async Task<TagSeed200> TagSeed200Async()
    {
        await TagReset200();
        var store = store200();
        async Task<T> Add<T>(T thing) where T : Entity
        {
            await store.AddAsync(Made200(thing));
            await Task.Delay(15); // (each a moment newer than the one before)
            return thing;
        }
        var shed = await Add(new Project { Name = "Shed rebuild", Description = "New roof felt and a workbench.", Tags = "garden, carpentry" });
        var hedge = await Add(new Note { Type = NoteType.Text, Title = "Hedge trimming", Content = "Twice a year: May and September.", Tags = "garden" });
        var trashed = await Add(new Note { Type = NoteType.Text, Title = "Old parking permit", Content = "Zone C, expired.", Tags = "car", IsTrashed = true, TrashedAt = DateTime.Now });
        var secret = await Add(new Note { Type = NoteType.Text, Title = "Gift ideas for Mara", Content = "A road atlas.", Tags = "car, surprise", IsPrivate = true });
        var road = await Add(new MusicPlaylist { Name = "Road trip" });
        var sunday = await Add(new MusicPlaylist { Name = "Sunday" });
        var songA = await Add(new MusicTrack { PlaylistId = road.Id, YoutubeId = "tagtest-road1", Title = "Open Road", Artist = "The Milestones", Tags = "car, drive" });
        var songB = await Add(new MusicTrack { PlaylistId = sunday.Id, YoutubeId = "tagtest-road1", Title = "Open Road", Artist = "The Milestones", Tags = "car, drive" });
        var tyres = await Add(new Snippet { Title = "Tyre pressure", Body = "2.3 bar front, 2.5 bar rear", Tags = "car" });
        var garage = await Add(new Bookmark { Title = "Garage on Elm Street", Url = "https://example.com/elm-garage", Tags = "car, local" });
        var service = await Add(new TaskItem { Title = "Book the car service", Tags = "#Car" });
        var insurance = await Add(new Note { Type = NoteType.Text, Title = "Insurance renewal", Content = "Compare three quotes before the 14th.", Tags = "car, Paperwork" });
        return new TagSeed200(insurance, hedge, secret, trashed, service, garage, tyres, shed, songA, songB);
    }

    /// <summary>A thing's tags as they're stored (past every filter), decrypted.</summary>
    private static string Tags200<T>(T thing) where T : Entity
    {
        int id = thing.Id;
        var row = store200().Run(db => db.Set<T>().IgnoreQueryFilters().AsNoTracking().FirstOrDefault(x => x.Id == id));
        return row == null ? "<gone>" : typeof(T).GetProperty("Tags")!.GetValue(row) as string ?? "";
    }

    private static DateTime Stamp200<T>(T thing) where T : Entity
    {
        int id = thing.Id;
        return store200().Run(db => db.Set<T>().IgnoreQueryFilters().AsNoTracking().Where(x => x.Id == id).Select(x => x.UpdatedAt).FirstOrDefault());
    }

    private static Task SetTags200<T>(T thing, string tags) where T : Entity
    {
        int id = thing.Id;
        return store200().RunAsync(db =>
        {
            var row = db.Set<T>().IgnoreQueryFilters().AsTracking().First(x => x.Id == id);
            typeof(T).GetProperty("Tags")!.SetValue(row, tags);
            db.SaveChanges();
        });
    }

    /// <summary>Typing without the real keyboard: the preview goes through the box's own handlers, then the text goes in at the caret.</summary>
    private static void TypeTag200(TextBox box, string text)
    {
        foreach (var ch in text)
        {
            var preview = new System.Windows.Input.TextCompositionEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                new System.Windows.Input.TextComposition(System.Windows.Input.InputManager.Current, box, ch.ToString()))
            {
                RoutedEvent = System.Windows.Input.TextCompositionManager.PreviewTextInputEvent
            };
            box.RaiseEvent(preview);
            if (preview.Handled) continue;
            int at = box.SelectionStart;
            box.SelectedText = ch.ToString();
            box.Select(at + 1, 0);
        }
    }

    // ===== one set of tags =====

    private static async Task TagIndex200Async(StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        bool showBefore = settings.ShowPrivate;
        var tabsBefore = settings.PrivateTabs;
        try
        {
            settings.ShowPrivate = false;
            await Task.Delay(300);
            Check(log, TagService.Clean("  #Car   insurance ") == "Car insurance" && TagService.KeyOf("#CAR") == "car" && TagService.Clean("a,b") == "a b",
                "a tag tidied: the # and extra spaces off; the same tag in any case");
            Check(log, TagService.Split("car, #Car, home,, , Garden").SequenceEqual(["car", "home", "Garden"]), "a thing's tags: each once, empty ones left out");
            Check(log, TagService.Replace("car, Paperwork, #CAR", "car", "Vehicle") == "Vehicle, Paperwork" && TagService.Replace("car, Paperwork", "car", null) == "Paperwork"
                       && TagService.Replace("Auto, car", "car", "auto") == "Auto",
                "one swapped (or taken off): the others stay as written, each once");
            Check(log, Note.SplitTags("#car, car, Tea").SequenceEqual(["car", "Tea"]) && Note.SplitTags(" #  , x").SequenceEqual(["x"]),
                "the tabs' own tag lists: #car and car are one (it showed as ##car)");

            var seed = await TagSeed200Async();
            var tags = Svc<TagService>();
            var timer = Stopwatch.StartNew();
            var index = await tags.GetAsync();
            long took = timer.ElapsedMilliseconds;
            var car = index.Find("car");
            string[] carTabs = ["Notes", "Tasks", "Bookmarks", "Snippets", "Music"];
            Check(log, car is { Name: "car", Count: 5 } && car.Tabs.Count == 5 && carTabs.All(car.Tabs.Contains),
                $"#car: 5 things in 5 tabs ({car?.Count}: {string.Join(", ", car?.Tabs ?? [])})");
            Check(log, index.Find("#CAR") == car && car != null && car.Hits.Any(h => h.Type == nameof(TaskItem) && h.Title == "Book the car service"),
                "“#Car” on the task is the same tag (found as #CAR too)");
            var song = car?.Hits.FirstOrDefault(h => h.Type == nameof(MusicTrack));
            Check(log, song is { Title: "Open Road", Tab: "Music" } && song.Ids.Count == 2 && song.Subtitle.Contains("Road trip", StringComparison.Ordinal)
                       && song.Subtitle.Contains("Sunday", StringComparison.Ordinal),
                $"a song in two playlists: one thing, both copies (“{song?.Subtitle}”)");
            Check(log, car != null && !car.Hits.Any(h => h.Title is "Gift ideas for Mara" or "Old parking permit"),
                "a private note (private items hidden) and one in the trash: not there");
            Check(log, car != null && car.Hits.Zip(car.Hits.Skip(1)).All(p => p.First.UpdatedAt >= p.Second.UpdatedAt) && car.Hits[0].Title == "Insurance renewal",
                $"newest first (“{car?.Hits[0].Title}”)");
            var garden = index.Find("garden");
            Check(log, garden is { Count: 2 } && garden.Tabs.Contains("Projects") && garden.Tabs.Contains("Notes") && index.Find("surprise") == null,
                "#garden: a note and a project; #surprise (only on the private note): not there");
            Check(log, index.Tags.Zip(index.Tags.Skip(1)).All(p => string.Compare(p.First.Name, p.Second.Name, StringComparison.CurrentCultureIgnoreCase) <= 0),
                "the tags A–Z");
            Check(log, ReferenceEquals(tags.Last, index) && ReferenceEquals(await tags.GetAsync(TimeSpan.FromMinutes(1)), index), "kept: asked again, it's the same");

            settings.ShowPrivate = true;
            await Task.Delay(300);
            Check(log, tags.Last == null, "private items shown: what was read goes");
            var shown = await tags.GetAsync();
            Check(log, shown.Find("car") is { Count: 6 } && shown.Find("surprise") is { Count: 1 }, "now the private note too (6), and #surprise");
            settings.PrivateTabs = string.Join(",", PrivacyState.ParseTabs(tabsBefore).Append("Bookmarks"));
            settings.ShowPrivate = false;
            await Task.Delay(500);
            var noMarks = await tags.GetAsync();
            Check(log, noMarks.Find("car") is { Count: 4 } c4 && !c4.Tabs.Contains("Bookmarks") && noMarks.Find("local") == null,
                "Bookmarks as a private tab: none of its things (#local goes)");
            settings.PrivateTabs = tabsBefore;
            await Task.Delay(500);

            // saved somewhere with tags: read again when next asked for; saved where there are none: kept
            var before = await tags.GetAsync();
            await store200().AddAsync(Made200(new Note { Type = NoteType.Text, Title = "Winter tyres", Content = "Swap them in November.", Tags = "car" }));
            Check(log, tags.Last == null, "a note saved with a tag: the tags are read again when next asked for");
            var after = await tags.GetAsync();
            Check(log, after.Find("car")?.Count == before.Find("car")?.Count + 1, $"and it's there ({before.Find("car")?.Count} → {after.Find("car")?.Count})");
            await store200().AddAsync(Made200(new Board { Name = "Fridge magnets" }));
            Check(log, ReferenceEquals(tags.Last, after), "a board saved (boards have no tags): what was read is kept");
            Check(log, took < 3000, $"every tab's tags read in {took} ms ({index.Tags.Count} tags on {index.Things} things)");
        }
        finally
        {
            settings.PrivateTabs = tabsBefore;
            settings.ShowPrivate = showBefore;
            await Task.Delay(400);
            await TagReset200();
        }
    }

    // ===== renamed everywhere =====

    private static async Task TagRename200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        bool showBefore = settings.ShowPrivate;
        try
        {
            settings.ShowPrivate = false;
            await Task.Delay(300);
            await SplitReset200(vm);
            var s = await TagSeed200Async();
            var tags = Svc<TagService>();
            var shell = vm.Shell!;
            // a Notes page kept from earlier (not on screen) is let go first: it'd save its old copies over the change
            await PageAsync<NotesViewModel>(vm, "Notes", null, 900);
            await PageAsync<DashboardViewModel>(vm, "Dashboard", null, 600);
            bool kept = shell.GetPage<NotesViewModel>("Notes") != null;
            var recent = RecentState200();
            var stamps = (Stamp200(s.Insurance), Stamp200(s.Service), Stamp200(s.SongA));

            var change = await tags.RenameAsync(shell, "Car", "Vehicle");
            Check(log, change.Count == 8 && Tags200(s.Insurance) == "Vehicle, Paperwork" && Tags200(s.Secret) == "Vehicle, surprise" && Tags200(s.Trashed) == "Vehicle"
                       && Tags200(s.Service) == "Vehicle" && Tags200(s.Garage) == "Vehicle, local" && Tags200(s.Tyres) == "Vehicle"
                       && Tags200(s.SongA) == "Vehicle, drive" && Tags200(s.SongB) == "Vehicle, drive" && Tags200(s.Hedge) == "garden",
                $"#car → #Vehicle on all 8 rows (a private note, one in the trash, both copies of the song); the other tags as written ({change.Count})");
            Check(log, (Stamp200(s.Insurance), Stamp200(s.Service), Stamp200(s.SongA)) == stamps && RecentState200() == recent,
                "not an edit of the things: their times stay, Recently changed leaves it out");
            Check(log, kept && shell.GetPage<NotesViewModel>("Notes") == null, "Notes' kept page was let go first");
            var index = await tags.GetAsync();
            Check(log, index.Find("car") == null && index.Find("vehicle") is { Name: "Vehicle", Count: 5 }, "the index: #Vehicle, 5 things; no #car");

            await change.Undo!();
            Check(log, Tags200(s.Insurance) == "car, Paperwork" && Tags200(s.Service) == "#Car" && Tags200(s.Secret) == "car, surprise" && Tags200(s.SongB) == "car, drive",
                "Undo: each as it was written (“#Car” too)");

            // Undo leaves alone what was changed since
            var again = await tags.RenameAsync(shell, "car", "vehicle");
            await SetTags200(s.Tyres, "vehicle, tools");
            await again.Undo!();
            Check(log, Tags200(s.Tyres) == "vehicle, tools" && Tags200(s.Insurance) == "car, Paperwork",
                $"Undo after one was changed since: that one's left as it is (“{Tags200(s.Tyres)}”)");
            await SetTags200(s.Tyres, "car");

            // renamed to a tag there is: the two are one
            var roof = Made200(new Note { Type = NoteType.Text, Title = "Roof box", Content = "Fits the estate.", Tags = "Auto, car" });
            await store200().AddAsync(roof);
            var carInfo = await tags.EnsureInfoAsync("car");
            var autoInfo = await tags.EnsureInfoAsync("Auto");
            var carPin = new SidebarPin(SidebarPin.Tag, carInfo.Id);
            settings.Pins = settings.Pins.Append(carPin).ToList();
            var merge = await tags.RenameAsync(shell, "car", "auto");
            var infos = store200().Run(db => db.TagInfos.IgnoreQueryFilters().AsNoTracking().Select(t => t.Id).ToList());
            Check(log, Tags200(roof) == "Auto" && Tags200(s.Insurance) == "auto, Paperwork" && (await tags.GetAsync()).Find("auto") is { Count: 6 },
                $"#car into #Auto: one tag (the note that had both: “{Tags200(roof)}”)");
            Check(log, !infos.Contains(carInfo.Id) && infos.Contains(autoInfo.Id) && !settings.Pins.Contains(carPin) && settings.Pins.Contains(new SidebarPin(SidebarPin.Tag, autoInfo.Id)),
                "#car's own row goes; its pin points at #Auto");
            await merge.Undo!();
            infos = store200().Run(db => db.TagInfos.IgnoreQueryFilters().AsNoTracking().Select(t => t.Id).ToList());
            Check(log, Tags200(roof) == "Auto, car" && Tags200(s.Insurance) == "car, Paperwork" && infos.Contains(carInfo.Id) && settings.Pins.Contains(carPin)
                       && !settings.Pins.Contains(new SidebarPin(SidebarPin.Tag, autoInfo.Id)),
                "Undo: two tags again — #car's row and its pin back");
            var nothing = await tags.RenameAsync(shell, "car", "#car ");
            Check(log, nothing is { Count: 0, Undo: null }, "renamed to itself: nothing to do");
        }
        finally
        {
            settings.ShowPrivate = showBefore;
            await Task.Delay(300);
            await TagReset200();
        }
    }

    // ===== off everything, off one =====

    private static async Task TagRemove200Async(MainWindowViewModel vm, StringBuilder log)
    {
        try
        {
            var s = await TagSeed200Async();
            var tags = Svc<TagService>();
            var store = store200();
            var shell = vm.Shell!;
            var recent = RecentState200();
            var change = await tags.RemoveAsync(shell, "car");
            Check(log, change.Count == 8 && Tags200(s.Insurance) == "Paperwork" && Tags200(s.Secret) == "surprise" && Tags200(s.Trashed) == "" && Tags200(s.Service) == ""
                       && Tags200(s.Garage) == "local" && Tags200(s.SongA) == "drive" && Tags200(s.SongB) == "drive",
                $"taken off everything (8 rows); the other tags stay ({change.Count})");
            var entry = BinEntries200().LastOrDefault();
            Check(log, entry is { ItemType: nameof(TagInfo), Tab: "Tags", Title: "#car" } && change.BinEntry == entry.Id && await tags.FindInfoAsync("car") == null,
                $"it waits in Recently deleted (“{entry?.Title}”, {entry?.Tab})");
            Check(log, RecentState200() == recent, "not an edit of the things (Recently changed leaves it out)");
            var back = await store.RestoreFromBinAsync(entry!.Id);
            Check(log, back.Problem == null && Tags200(s.Insurance) == "car, Paperwork" && Tags200(s.Service) == "#Car" && Tags200(s.Secret) == "car, surprise"
                       && Tags200(s.SongB) == "car, drive" && (await tags.GetAsync()).Find("car") is { Count: 5 },
                "put back from Recently deleted: on everything again, as written");

            var again = await tags.RemoveAsync(shell, "car");
            await SetTags200(s.Garage, "local, cheap");
            await again.Undo!();
            Check(log, Tags200(s.Garage) == "local, cheap" && Tags200(s.Insurance) == "car, Paperwork" && Tags200(s.Tyres) == "car",
                $"Undo: back where nothing changed since (the bookmark changed meanwhile: “{Tags200(s.Garage)}”)");

            // off one thing: a song (both its copies)
            var index = await tags.GetAsync();
            var song = index.Find("car")!.Hits.First(h => h.Type == nameof(MusicTrack));
            var stamp = Stamp200(s.SongA);
            var listed = RecentOf200(s.SongA)?.ChangedAt;
            await Task.Delay(20);
            var one = await tags.TakeOffAsync(shell, song, "car");
            Check(log, one.Count == 1 && Tags200(s.SongA) == "drive" && Tags200(s.SongB) == "drive" && Tags200(s.Insurance) == "car, Paperwork",
                "off one song: both its copies, nothing else");
            var listedNow = RecentOf200(s.SongA)?.ChangedAt;
            Check(log, Stamp200(s.SongA) > stamp && listed != null && listedNow > listed, $"an edit of the song, as in Music: its time, and Recently changed has it ({listed:HH:mm:ss.fff} → {listedNow:HH:mm:ss.fff})");
            await one.Undo!();
            Check(log, Tags200(s.SongA) == "car, drive" && Tags200(s.SongB) == "car, drive", "Undo: back on both copies");
            var none = await tags.TakeOffAsync(shell, song, "garden");
            Check(log, none is { Count: 0, Undo: null }, "a tag it hasn't: nothing to do");
        }
        finally
        {
            await TagReset200();
        }
    }

    // ===== the page =====

    private static async Task TagPage200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        try
        {
            await SplitReset200(vm);
            var s = await TagSeed200Async();
            var shell = vm.Shell!;
            var toasts = Svc<ToastService>();
            Check(log, shell.AllNavItems.Any(i => i is { Key: "Tags", Title: "Tags", DefaultSection: "Organize" }), "Tags is a tab, under Organize");
            var page = await PageAsync<TagsViewModel>(vm, "Tags", null, 1200);
            await page.ShowAllCommand.ExecuteAsync(null);
            await Until(() => page.List.Any(t => t.Name == "car"), 30);
            var mine = page.Cloud.Where(t => TagNames200.Contains(t.Key)).Select(t => t.Name).ToList();
            Check(log, page.IsOverview && page.List.FirstOrDefault(t => t.Name == "car") is { Count: 5, Badge: "5" } && page.Summary.Contains(" tags on ", StringComparison.Ordinal)
                       && mine.FirstOrDefault() == "car" && mine.IndexOf("garden") < mine.IndexOf("carpentry"),
                $"all tags: the most used first ({string.Join(", ", mine)}); {page.Summary}");
            Check(log, page.List.First(t => t.Name == "car").TabsText.EndsWith("and 3 more", StringComparison.Ordinal), $"where it is: “{page.List.First(t => t.Name == "car").TabsText}”");
            page.Find = "CAR";
            await Task.Delay(250);
            var found = page.List.Select(t => t.Name).ToList();
            Check(log, found.Contains("car") && found.Contains("carpentry") && !found.Contains("garden"), $"find “CAR”: {string.Join(", ", found.Where(TagNames200.Contains))}");
            page.Find = "zzz-none";
            await Task.Delay(250);
            Check(log, page.NoneFound && page.List.Count == 0, "nothing fits: says so");
            page.Find = "";
            await Task.Delay(200);

            await page.SelectCommand.ExecuteAsync("#CAR");
            var rows = page.Groups.SelectMany(g => g.Rows).ToList();
            Check(log, page.HasTag && page.TagTitle == "#car" && page.TagSummary == "5 things in 5 tabs" && page.Tabs.Count == 6 && page.Groups.Count == 5 && rows.Count == 5,
                $"#car's page: {page.TagSummary}, chips All and five tabs, a group for each");
            var noteRow = rows.FirstOrDefault(r => r.Title == "Insurance renewal");
            Check(log, noteRow is { TabTitle: "Notes" } && noteRow.Others.SequenceEqual(["Paperwork"]) && noteRow.Caption.StartsWith("note", StringComparison.Ordinal)
                       && noteRow.TakeOffTip == "Take #car off this note",
                $"a row: “{noteRow?.Title}” — {noteRow?.Caption}; its other tags: {string.Join(", ", noteRow?.Others ?? [])}");
            Check(log, page.List.Single(t => t.IsSelected).Name == "car" && page.ReloadParameter as string == "car", "chosen in the list; it opens again on #car");
            page.ShowTabCommand.Execute(page.Tabs.First(t => t.Key == "Music"));
            Check(log, page.Groups.Count == 1 && page.Groups[0].Rows.Count == 1 && page.Groups[0].Rows[0].Others.SequenceEqual(["drive"]), "a chip: only Music (the song once)");
            page.ShowTabCommand.Execute(page.Tabs[0]);
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "tags-page.png"));

            // open: where it is
            await page.OpenCommand.ExecuteAsync(rows.First(r => r.Title == "Book the car service"));
            await Until(() => shell.SelectedItem?.Key == "Tasks" && shell.GetPage<TasksViewModel>("Tasks")?.Detail?.Task.Id == s.Service.Id, 40);
            Check(log, shell.GetPage<TasksViewModel>("Tasks")?.Detail?.Task.Id == s.Service.Id, "open: the task, in Tasks");

            // a tag anywhere: its page
            TagCommands.Open.Execute("Garden");
            await Until(() => shell.SelectedItem?.Key == "Tags" && shell.GetPage<TagsViewModel>("Tags") is { Tag: "garden", IsLoading: false }, 40);
            page = shell.GetPage<TagsViewModel>("Tags")!;
            Check(log, page.Tag == "garden" && page.Groups.Count == 2, "a tag clicked anywhere opens its page (#garden: a note and a project)");
            var shedRow = page.Groups.SelectMany(g => g.Rows).FirstOrDefault(r => r.Title == "Shed rebuild");
            Check(log, shedRow is { TabTitle: "Projects" } && shedRow.Others.SequenceEqual(["carpentry"]), "the project, with its #carpentry");
            await page.SelectCommand.ExecuteAsync("carpentry");
            Check(log, page.Tag == "carpentry" && page.TagSummary == "1 thing in 1 tab" && page.Tabs.Count == 0, "another tag on a row: its page (one tab: no chips)");
            Check(log, page.OnEscape() && page.IsOverview && !page.OnEscape(), "Esc: back to all tags (on all tags, Esc is the window's)");

            // take off one, from the page (Undo in the toast)
            await page.SelectCommand.ExecuteAsync("car");
            await page.TakeOffCommand.ExecuteAsync(page.Groups.SelectMany(g => g.Rows).First(r => r.Title == "Tyre pressure"));
            var toast = toasts.Toasts.LastOrDefault();
            await Until(() => page.TagSummary == "4 things in 4 tabs", 40);
            Check(log, toast is { Message: "#car is off “Tyre pressure”", HasAction: true } && page.TagSummary == "4 things in 4 tabs" && Tags200(s.Tyres) == "",
                $"×: off the snippet — “{toast?.Message}”, {page.TagSummary}");
            toast?.ActCommand.Execute(null);
            await Until(() => page.TagSummary == "5 things in 5 tabs", 40);
            Check(log, page.TagSummary == "5 things in 5 tabs" && Tags200(s.Tyres) == "car", "Undo: back on it");

            // rename, asked first
            var renaming = page.RenameCommand.ExecuteAsync(null);
            var prompt = await Dialog1411<PromptDialogViewModel>();
            Check(log, prompt is { Title: "Rename #car", Value: "car" } && prompt.Message!.Contains("5 things in 5 tabs", StringComparison.Ordinal), $"Rename: asked (“{prompt?.Message}”)");
            if (prompt != null)
            {
                prompt.Value = "Vehicle";
                prompt.ConfirmCommand.Execute(null);
            }
            await renaming;
            toast = toasts.Toasts.LastOrDefault();
            Check(log, page.Tag == "Vehicle" && page.TagSummary == "5 things in 5 tabs" && toast?.Message == "#car is #Vehicle now on 5 things",
                $"renamed: the page is #Vehicle's (“{toast?.Message}”)");
            toast?.ActCommand.Execute(null);
            await Until(() => page.Tag == "car" && page.TagSummary == "5 things in 5 tabs", 40);
            Check(log, page.Tag == "car" && Tags200(s.Service) == "#Car", "Undo: #car again");

            // off everything, asked first
            var removing = page.RemoveCommand.ExecuteAsync(null);
            var ask = await Dialog1411<ConfirmDialogViewModel>();
            Check(log, ask?.Title == "Take #car off everything?" && ask.Message.Contains("5 things in 5 tabs", StringComparison.Ordinal), $"take it off everything: asked (“{ask?.Message}”)");
            ask?.ConfirmCommand.Execute(null);
            await removing;
            toast = toasts.Toasts.LastOrDefault();
            Check(log, page.TagIsGone && page.Groups.Count == 0 && toast?.Message == "#car is off everything — it's in Recently deleted" && Tags200(s.Insurance) == "Paperwork",
                $"off everything: “{toast?.Message}” (gone={page.TagIsGone}, groups={page.Groups.Count}, the note: “{Tags200(s.Insurance)}”, tag {page.Tag})");
            await Task.Delay(700);
            var gone = FindVisuals<TagsView>(window).FirstOrDefault(v => v.IsVisible && ReferenceEquals(v.DataContext, page));
            Check(log, gone is { RenameButton.IsEnabled: false, RemoveButton.IsEnabled: false, PinButton.IsEnabled: true },
                $"a tag nothing has: no Rename or Take off (Pin stays) ({gone?.RenameButton.IsEnabled}, {gone?.RemoveButton.IsEnabled}, {gone?.PinButton.IsEnabled})");
            Capture(window, Path.Combine(dir, "tags-gone.png"));
            toast?.ActCommand.Execute(null);
            await Until(() => !page.TagIsGone && page.TagSummary == "5 things in 5 tabs", 40);
            Check(log, !page.TagIsGone && Tags200(s.Insurance) == "car, Paperwork", "Undo: on everything again");

            // in step beside another tab
            System.Windows.Input.Keyboard.ClearFocus();
            await PageAsync<NotesViewModel>(vm, "Notes", null, 900);
            // (the keys stay on the left: a page doesn't read itself again under your typing)
            await shell.OpenBesideAsync("Tags", "garden", focus: false);
            await Until(() => shell.SidePage is TagsViewModel { Tag: "garden", IsLoading: false }, 40);
            var side = shell.SidePage as TagsViewModel;
            Check(log, side?.TagSummary == "2 things in 2 tabs", $"#garden beside Notes ({side?.TagSummary})");
            DataChanges.Input(shell.GetPage<NotesViewModel>("Notes"));
            s.Insurance.Tags = "car, Paperwork, garden";
            await store200().UpdateAsync(s.Insurance);
            await Until(() => side?.TagSummary == "3 things in 2 tabs", 60);
            Check(log, side?.TagSummary == "3 things in 2 tabs", $"a note given #garden on the left: the page beside has it at once ({side?.TagSummary}; the note “{Tags200(s.Insurance)}”; "
                + $"reads Notes={(side == null ? false : DataChanges.ReadsOf(side).Contains("Notes"))}, watching={DataChanges.Watching}, focus={System.Windows.Input.Keyboard.FocusedElement?.GetType().Name})");
        }
        finally
        {
            await SplitReset200(vm);
            await TagReset200();
        }
    }

    // ===== pinned =====

    private static async Task TagPins200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        bool showBefore = settings.ShowPrivate;
        try
        {
            settings.ShowPrivate = false;
            await Task.Delay(300);
            await SplitReset200(vm);
            await TagSeed200Async();
            var shell = vm.Shell!;
            var tags = Svc<TagService>();
            var page = await PageAsync<TagsViewModel>(vm, "Tags", "car", 1200);
            await Until(() => page is { Tag: "car", IsLoading: false }, 30);
            Check(log, page.PinTarget == null && page.PinText == "Pin" && store200().Run(db => db.TagInfos.IgnoreQueryFilters().Count()) == 0,
                "not pinned: the tag has no row of its own yet");
            await page.TogglePinCommand.ExecuteAsync(null);
            await Until(() => shell.Pins.Any(p => p.Pin.Kind == SidebarPin.Tag), 30);
            var pin = shell.Pins.FirstOrDefault(p => p.Pin.Kind == SidebarPin.Tag);
            Check(log, pin?.Title == "#car" && page.IsPinned && page.PinText == "Unpin" && page.PinTarget == pin.Pin && settings.Pins.Contains(pin.Pin),
                $"pinned: “{pin?.Title}” in the sidebar");
            var saved = JsonSerializer.Serialize(settings.Pins);
            Check(log, !saved.Contains("car", StringComparison.OrdinalIgnoreCase), $"the settings keep its row's id, never its name ({saved})");
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "tags-pin.png"));

            await PageAsync<DashboardViewModel>(vm, "Dashboard", null, 600);
            if (pin != null) await shell.OpenPinCommand.ExecuteAsync(pin);
            await Until(() => shell.SelectedItem?.Key == "Tags" && shell.GetPage<TagsViewModel>("Tags") is { Tag: "car", IsLoading: false }, 40);
            Check(log, shell.GetPage<TagsViewModel>("Tags")?.Tag == "car", "the pin opens the tag's page");

            await tags.RenameAsync(shell, "car", "Vehicle");
            await Until(() => shell.Pins.Any(p => p.Title == "#Vehicle"), 40);
            Check(log, shell.Pins.Any(p => p.Title == "#Vehicle"), "renamed: the pin follows (#Vehicle)");
            await tags.RenameAsync(shell, "Vehicle", "car");
            await Until(() => shell.Pins.Any(p => p.Title == "#car"), 40);

            // only on private things: hidden with them
            var secret = await tags.EnsureInfoAsync("surprise");
            await shell.TogglePinAsync(new SidebarPin(SidebarPin.Tag, secret.Id));
            await Task.Delay(400);
            Check(log, !shell.Pins.Any(p => p.Title == "#surprise") && settings.Pins.Contains(new SidebarPin(SidebarPin.Tag, secret.Id)),
                "#surprise (only on a private note): pinned, not shown while private items are hidden");
            settings.ShowPrivate = true;
            await Until(() => shell.Pins.Any(p => p.Title == "#surprise"), 40);
            Check(log, shell.Pins.Any(p => p.Title == "#surprise"), "private items shown: there");
            settings.ShowPrivate = false;
            await Until(() => !shell.Pins.Any(p => p.Title == "#surprise"), 40);

            // off everything: the pin waits; back: it's back
            var change = await tags.RemoveAsync(shell, "car");
            await Until(() => !shell.Pins.Any(p => p.Title == "#car"), 40);
            Check(log, !shell.Pins.Any(p => p.Title == "#car") && pin != null && settings.Pins.Contains(pin.Pin), "off everything (in Recently deleted): the pin waits, hidden");
            await change.Undo!();
            await Until(() => shell.Pins.Any(p => p.Title == "#car"), 40);
            Check(log, shell.Pins.Any(p => p.Title == "#car"), "put back: the pin's back");
        }
        finally
        {
            settings.ShowPrivate = showBefore;
            await Task.Delay(300);
            await SplitReset200(vm);
            await TagReset200();
        }
    }

    // ===== suggested as you type =====

    private static async Task TagSuggest200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        Window? host = null;
        try
        {
            await SplitReset200(vm);
            var s = await TagSeed200Async();
            var index = await Svc<TagService>().GetAsync();
            List<string> Mine(IEnumerable<TagSuggestion> offer) => offer.Select(o => o.Name).Where(n => TagNames200.Contains(TagService.KeyOf(n))).ToList();
            var ca = TagSuggest.Offer(index, "Ca", new HashSet<string>());
            Check(log, Mine(ca).SequenceEqual(["car", "carpentry", "local"]) && ca.First(o => o.Name == "car").Caption.StartsWith("5 · ", StringComparison.Ordinal),
                $"“Ca”: the tags it starts, the most used first, then the ones it's in ({string.Join(", ", Mine(ca))}; “{ca.FirstOrDefault(o => o.Name == "car")?.Caption}”)");
            var ar = TagSuggest.Offer(index, "ar", new HashSet<string>());
            Check(log, Mine(ar).SequenceEqual(["car", "garden", "carpentry"]), $"“ar”: the ones it's in, the most used first ({string.Join(", ", Mine(ar))})");
            Check(log, !TagSuggest.Offer(index, "car", new HashSet<string>()).Any(o => o.Name == "car"), "“car” typed in full: not offered back");
            var all = TagSuggest.Offer(index, "", new HashSet<string> { "car" });
            Check(log, all.Count <= TagSuggest.Most && all.Count > 0 && !all.Any(o => o.Name == "car"), $"nothing typed: the most used (at most {TagSuggest.Most}), not one already in the box");

            // a note's tag box
            await PageAsync<NotesViewModel>(vm, "Notes", s.Insurance.Id, 1400);
            TextBox? box = null;
            await Until(() => (box = FindVisuals<TextBox>(window).FirstOrDefault(t => t.IsVisible && TagSuggest.GetIsEnabled(t))) != null, 50);
            Check(log, box != null && box.Text == "car, Paperwork", $"the note's tag box suggests tags (“{box?.Text}”)");
            if (box == null) return;
            var picker = TagSuggest.PickerOf(box)!;
            box.Focus();
            box.Select(box.Text.Length, 0);
            TypeTag200(box, ", gar");
            await Until(() => picker.IsOpen && picker.Items.Count > 0, 40);
            Check(log, picker.IsOpen && picker.Items.FirstOrDefault()?.Name == "garden" && picker.Selected?.Name == "garden",
                $"“, gar” typed: #garden offered, chosen ({string.Join(", ", picker.Items.Select(i => i.Name))})");
            await Task.Delay(300);
            CaptureWithPopup155(window, picker.Popup, Path.Combine(dir, "tags-suggest.png"));
            Press(box, WKey.Enter);
            Check(log, !picker.IsOpen && box.Text == "car, Paperwork, garden" && box.CaretIndex == box.Text.Length, $"Enter takes it: “{box.Text}”");

            TypeTag200(box, ", ca");
            await Until(() => picker.IsOpen, 40);
            Check(log, picker.IsOpen && !picker.Items.Any(i => i.Name is "car" or "garden") && picker.Items.Any(i => i.Name == "carpentry"),
                "what's in the box already isn't offered again");
            Press(box, WKey.Escape);
            Check(log, !picker.IsOpen && box.Text == "car, Paperwork, garden, ca", "Esc: closed, the text as typed");

            box.Text = "car, Paperwork, garden";
            box.Select(box.Text.Length, 0);
            Check(log, !picker.IsOpen, "the text set (not typed): nothing offered");
            TypeTag200(box, ", ");
            Press(box, WKey.Down);
            await Until(() => picker.IsOpen, 40);
            var offered = picker.Items.Select(i => i.Name).ToList();
            Check(log, picker.IsOpen && offered.Count > 0 && !offered.Any(n => n is "car" or "Paperwork" or "garden"), $"↓ with nothing typed: the tags in use ({string.Join(", ", offered)})");
            Press(box, WKey.Down);
            Press(box, WKey.Up);
            var chosen = picker.Selected?.Name;
            Press(box, WKey.Tab);
            Check(log, chosen != null && !picker.IsOpen && box.Text == "car, Paperwork, garden, " + chosen && box.IsKeyboardFocusWithin,
                $"↓ ↑ then Tab: takes the one chosen, the box keeps the keys (“{box.Text}”)");

            box.Text = "Paperwork";
            box.Select(box.Text.Length, 0);
            TypeTag200(box, ", car");
            await Until(() => picker.IsOpen, 40);
            Check(log, picker.IsOpen && picker.Selected == null && picker.Items.Any(i => i.Name == "carpentry"),
                $"“car” typed in full: carpentry offered, nothing chosen (open={picker.IsOpen}, chosen={picker.Selected?.Name}, offered {string.Join(", ", picker.Items.Select(i => i.Name))}; “{box.Text}”)");
            Press(box, WKey.Enter);
            Check(log, !picker.IsOpen && box.Text == "Paperwork, car", "Enter with nothing chosen: the text as typed");
            TypeTag200(box, "p");
            await Until(() => picker.IsOpen, 40);
            box.Text = "car, Paperwork, garden";
            var elsewhere = FindVisuals<TextBox>(window).FirstOrDefault(t => t.IsVisible && !ReferenceEquals(t, box) && !TagSuggest.GetIsEnabled(t));
            elsewhere?.Focus();
            await Task.Delay(200);
            Check(log, !picker.IsOpen && elsewhere != null, "the box lets go of the keys: closed");
            await PageAsync<DashboardViewModel>(vm, "Dashboard", null, 900);
            await Until(() => Tags200(s.Insurance) == "car, Paperwork, garden", 40);
            Check(log, Tags200(s.Insurance) == "car, Paperwork, garden", $"the note keeps what the box has (“{Tags200(s.Insurance)}”)");

            // Esc in a dialog: the suggestions go first, then the dialog
            var dialogs = Svc<DialogService>();
            var editor = new ContactEditorViewModel(null);
            var showing = dialogs.ShowAsync(editor);
            TextBox? inDialog = null;
            await Until(() => (inDialog = FindVisuals<TextBox>(window).FirstOrDefault(t => t.IsVisible && TagSuggest.GetIsEnabled(t))) != null, 50);
            if (inDialog != null)
            {
                var dialogPicker = TagSuggest.PickerOf(inDialog)!;
                inDialog.Focus();
                TypeTag200(inDialog, "gar");
                await Until(() => dialogPicker.IsOpen, 40);
                Press(inDialog, WKey.Escape);
                Check(log, !dialogPicker.IsOpen && dialogs.Dialogs.Contains(editor), "Esc in a dialog's tag box: the suggestions close, the dialog stays");
                Press(inDialog, WKey.Escape);
                await Until(() => !dialogs.Dialogs.Contains(editor), 30);
                Check(log, !dialogs.Dialogs.Contains(editor), "Esc again: the dialog closes");
            }
            else Check(log, false, "the contact dialog has a tag box that suggests");
            if (dialogs.Dialogs.Contains(editor)) dialogs.CloseTop();
            await showing;

            // a box with an Enter of its own (Enter in a dialog saves): a tag chosen takes the Enter first — whichever was set first
            int ran = 0;
            var command = new RelayCommand(() => ran++);
            var first = new TextBox { Width = 300 };
            Ui.SetEnterCommand(first, command);
            TagSuggest.SetIsEnabled(first, true);
            var second = new TextBox { Width = 300, Margin = new Thickness(0, 10, 0, 0) };
            TagSuggest.SetIsEnabled(second, true);
            Ui.SetEnterCommand(second, command);
            host = new Window { Width = 420, Height = 220, ShowInTaskbar = false, Owner = window, Content = new StackPanel { Margin = new Thickness(20), Children = { first, second } } };
            host.Show();
            host.Activate();
            foreach (var (one, label) in new[] { (first, "Enter set first"), (second, "suggestions set first") })
            {
                ran = 0;
                one.Focus();
                TypeTag200(one, "gar");
                var p = TagSuggest.PickerOf(one)!;
                await Until(() => p.IsOpen, 40);
                Press(one, WKey.Enter);
                bool picked = one.Text == "garden" && ran == 0;
                Press(one, WKey.Enter);
                Check(log, picked && ran == 1, $"{label}: Enter takes the tag, the box's own Enter waits; Enter again runs it ({one.Text}, ran {ran})");
            }
        }
        finally
        {
            host?.Close();
            await SplitReset200(vm);
            await TagReset200();
        }
    }

    // ===== the palette, and a private Tags tab =====

    private static async Task TagPalette200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        bool showBefore = settings.ShowPrivate;
        var tabsBefore = settings.PrivateTabs;
        try
        {
            await SplitReset200(vm);
            await TagSeed200Async();
            var shell = vm.Shell!;
            var palette = ActivatorUtilities.CreateInstance<CommandPaletteViewModel>(App.Services, shell, vm);
            palette.Query = "#car";
            await Until(() => palette.Results.Any(r => r.Kind == "Tag"), 40);
            var tagResults = palette.Results.Where(r => r.Kind == "Tag").Select(r => r.Title).ToList();
            Check(log, palette.Results.FirstOrDefault() is { Title: "#car", Kind: "Tag" } top && top.Subtitle.StartsWith("5 things · ", StringComparison.Ordinal)
                       && tagResults.Contains("#carpentry"),
                $"“#car”: the tag's page first (“{palette.Results.FirstOrDefault()?.Subtitle}”), and the tags it starts ({string.Join(", ", tagResults)})");
            palette.Query = "garden";
            Check(log, palette.Results.Any(r => r is { Title: "#garden", Kind: "Tag" }), "“garden”: #garden among the results");
            palette.Query = "tags";
            Check(log, palette.Results.Any(r => r.Title == "Go to Tags"), "“tags”: Go to Tags");
            palette.Query = "#garden";
            await palette.ExecuteCommand.ExecuteAsync(palette.Results.First(r => r.Title == "#garden"));
            await Until(() => shell.SelectedItem?.Key == "Tags" && shell.GetPage<TagsViewModel>("Tags") is { Tag: "garden", IsLoading: false }, 40);
            Check(log, shell.GetPage<TagsViewModel>("Tags")?.Tag == "garden", "Enter: #garden's page");

            // beside: Shift+Enter in the palette, Ctrl+click on a tag
            await PageAsync<NotesViewModel>(vm, "Notes", null, 900);
            palette = ActivatorUtilities.CreateInstance<CommandPaletteViewModel>(App.Services, shell, vm);
            palette.Query = "#car";
            await Until(() => palette.Results.Any(r => r.Title == "#car"), 40);
            await palette.ExecuteBesideCommand.ExecuteAsync(palette.Results.First(r => r.Title == "#car"));
            await Until(() => shell.SidePage is TagsViewModel { Tag: "car", IsLoading: false }, 40);
            Check(log, shell.SidePage is TagsViewModel { Tag: "car" } && shell.CurrentPage is NotesViewModel, "Shift+Enter: #car beside Notes");
            Svc<TagService>().RequestOpen("garden", beside: true);
            await Until(() => shell.SidePage is TagsViewModel { Tag: "garden", IsLoading: false }, 40);
            Check(log, shell.SidePage is TagsViewModel { Tag: "garden" }, "a tag Ctrl+clicked: its page beside (the same side)");
            await SplitReset200(vm);

            // Tags as a private tab, private items hidden: a tag clicked doesn't open it
            settings.PrivateTabs = string.Join(",", PrivacyState.ParseTabs(tabsBefore).Append("Tags"));
            settings.ShowPrivate = false;
            await Task.Delay(600);
            await PageAsync<DashboardViewModel>(vm, "Dashboard", null, 600);
            TagCommands.Open.Execute("car");
            await Task.Delay(800);
            palette = ActivatorUtilities.CreateInstance<CommandPaletteViewModel>(App.Services, shell, vm);
            palette.Query = "#car";
            await Task.Delay(800);
            Check(log, shell.SelectedItem?.Key == "Dashboard" && !shell.CanOpen("Tags") && !palette.Results.Any(r => r.Kind == "Tag"),
                "Tags as a private tab (hidden): a tag clicked stays put, the palette has no tags");
        }
        finally
        {
            settings.PrivateTabs = tabsBefore;
            settings.ShowPrivate = showBefore;
            await Task.Delay(500);
            await SplitReset200(vm);
            await TagReset200();
        }
    }

    // ===== pictures =====

    private static async Task TagLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await SplitReset200(vm);
            var s = await TagSeed200Async();
            var shell = vm.Shell!;
            var page = await PageAsync<TagsViewModel>(vm, "Tags", null, 1200);
            await page.ShowAllCommand.ExecuteAsync(null);
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "tags-overview.png"));
            await page.SelectCommand.ExecuteAsync("car");
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "tags-car.png"));
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "tags-car-dark.png"));
            settings.Theme = theme;
            await Task.Delay(600);

            // beside another tab: what can be done goes under the name
            await PageAsync<NotesViewModel>(vm, "Notes", null, 900);
            await shell.OpenBesideAsync("Tags", "car");
            await Until(() => shell.SidePage is TagsViewModel { Tag: "car", IsLoading: false }, 40);
            await Task.Delay(900);
            var view = FindVisuals<TagsView>(window).FirstOrDefault(v => v.IsVisible && ReferenceEquals(v.DataContext, shell.SidePage));
            Check(log, view != null && Grid.GetRow(view.Tools) == 1 && view.Tools.HorizontalAlignment == HorizontalAlignment.Left,
                $"beside Notes (narrow): Rename, Pin and Take off go under the name ({view?.ActualWidth:0} px)");
            Capture(window, Path.Combine(dir, "tags-beside.png"));
            await SplitReset200(vm);

            // Projects: a tag box under the goal, tags on the cards
            var projects = await PageAsync<ProjectsViewModel>(vm, "Projects", null, 1200);
            await Task.Delay(600);
            Capture(window, Path.Combine(dir, "tags-project-cards.png"));
            await PageAsync<ProjectsViewModel>(vm, "Projects", s.Shed.Id, 1200);
            await Task.Delay(600);
            var tagBox = FindVisuals<TextBox>(window).FirstOrDefault(t => t.IsVisible && t.Name == "ProjectTags");
            Check(log, tagBox is { Text: "garden, carpentry" } && TagSuggest.GetIsEnabled(tagBox), $"a project's tags: a box under its goal (“{tagBox?.Text}”), with suggestions");
            Capture(window, Path.Combine(dir, "tags-project.png"));

            // the File vault: a file's tags open their page too
            var (file, _) = await Svc<FileVault>().AddBytesAsync(Encoding.UTF8.GetBytes("Four tyres, fitted in March."), "tyre-receipt.txt");
            try
            {
                file.Tags = "car, receipts";
                await store200().UpdateAsync(file);
                await PageAsync<FilesViewModel>(vm, "Files", null, 1500);
                await Task.Delay(900);
                var chips = FindVisuals<Button>(window).Where(b => b.IsVisible && ReferenceEquals(b.Command, TagCommands.Open)).Select(b => b.CommandParameter as string).ToList();
                Check(log, chips.Contains("car") && chips.Contains("receipts"), $"the File vault: a file's tags open their page ({string.Join(", ", chips)})");
                Capture(window, Path.Combine(dir, "tags-files.png"));
            }
            finally
            {
                await Svc<FileVault>().DeleteForeverAsync([file]);
            }
        }
        finally
        {
            settings.Theme = theme;
            await SplitReset200(vm);
            await TagReset200();
        }
    }
}
#endif
