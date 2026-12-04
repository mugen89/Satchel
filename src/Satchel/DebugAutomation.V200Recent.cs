#if DEBUG
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Recently changed" (<c>--debug-v200-only Recent</c>): what's noted as it's saved and what isn't (a save
/// that changes nothing, the order of a list, a trash, refreshes and syncs, a page loading, a delete into the bin); private
/// things and private tabs; 30 days; the page (by day, chips, search, the time shown, a few saved together, open, clear); in
/// step beside another tab; pictures. Made-up names.
/// </summary>
internal static partial class DebugAutomation
{
    private static async Task RecentReset200()
    {
        await Svc<DataStore>().ClearRecentAsync();
        await BinReset200();
    }

    private static List<RecentChange> RecentRows200() =>
        Svc<DataStore>().Run(db => db.RecentChanges.IgnoreQueryFilters().AsNoTracking().OrderBy(r => r.Id).ToList());

    private static RecentChange? RecentOf200(Entity thing) =>
        RecentRows200().FirstOrDefault(r => r.ItemType == thing.GetType().Name && r.ItemId == thing.Id);

    // ===== what's noted =====

    private static async Task RecentLog200Async(StringBuilder log)
    {
        await RecentReset200();
        var store = Svc<DataStore>();
        var task = new TaskItem { Title = "Call the plumber" };
        await store.AddAsync(task);
        var row = RecentOf200(task);
        Check(log, row is { Tab: "Tasks", Title: "Call the plumber", Added: true } && RecentRows200().Count == 1, $"a task added: on the list (“{row?.Title}”, new)");
        await Task.Delay(30);
        task.Title = "Call the plumber about the tap";
        await store.UpdateAsync(task);
        var again = RecentOf200(task);
        Check(log, again != null && again.Id == row!.Id && again.Title == "Call the plumber about the tap" && again.ChangedAt > row.ChangedAt && again.Added,
            "changed: the same row, its new title and time (still new)");
        var raw = store.Run(db =>
        {
            using var cmd = db.Database.GetDbConnection().CreateCommand();
            cmd.CommandText = "SELECT \"Title\" FROM \"RecentChanges\" LIMIT 1";
            return Convert.ToString(cmd.ExecuteScalar()) ?? "";
        });
        Check(log, raw.Length > 0 && !raw.Contains("plumber", StringComparison.OrdinalIgnoreCase), "its title is kept encrypted");

        // saves that change nothing that counts
        var at = again!.ChangedAt;
        await Task.Delay(30);
        await store.UpdateAsync(task);
        Check(log, RecentOf200(task)!.ChangedAt == at, "saved as it was: not noted again");
        task.SortOrder += 5;
        task.Touch();
        await store.UpdateAsync(task);
        Check(log, RecentOf200(task)!.ChangedAt == at, "moved in its list (and its time touched): not an edit");
        task.IsDone = true;
        await store.UpdateAsync(task);
        Check(log, RecentOf200(task)!.ChangedAt > at, "done: that's a change");

        // a note: listed by its title, and not while it's in the trash
        var note = new Note { Type = NoteType.Text, Title = "Tile colours", Content = "Sage for the bathroom, sand for the hall." };
        await store.AddAsync(note);
        var noteAt = RecentOf200(note)?.ChangedAt;
        note.IsTrashed = true;
        note.TrashedAt = DateTime.Now;
        await store.UpdateAsync(note);
        var listed = await store.RecentAsync(DateTime.Today);
        Check(log, noteAt != null && RecentOf200(note)?.ChangedAt == noteAt && !listed.Any(r => r.ItemType == nameof(Note))
                   && listed.Any(r => r.ItemType == nameof(TaskItem)), "a note in the trash: not listed (and the trash isn't an edit)");
        note.IsTrashed = false;
        note.TrashedAt = null;
        await store.UpdateAsync(note);
        Check(log, (await store.RecentAsync(DateTime.Today)).Any(r => r.ItemType == nameof(Note) && r.Title == "Tile colours"), "out of the trash: listed again");

        // a few saved together
        var marks = new[] { "Tide tables", "Bread proofing", "Bike gears", "Fern care" }.Select(t => new Bookmark { Title = t, Url = "https://example.com/" + t.Replace(' ', '-') }).ToList();
        await store.AddRangeAsync(marks);
        var batch = RecentRows200().Where(r => r.ItemType == nameof(Bookmark)).ToList();
        var rows = RecentViewModel.Rows(await store.RecentAsync(DateTime.Today), DateTime.Today);
        var group = rows.FirstOrDefault(r => r.Tab == "Bookmarks");
        Check(log, batch.Count == 4 && batch.Select(r => r.ChangedAt).Distinct().Count() == 1 && group is { Count: 4, What: "4 bookmarks", IsNew: true }
                   && group.Title.EndsWith("and 2 more", StringComparison.Ordinal) && rows.Count(r => r.Tab == "Bookmarks") == 1,
            $"four bookmarks added at once: one row (“{group?.Title}”, {group?.What})");

        // what a save costs now
        var timer = new Stopwatch();
        var noted = new List<long>();
        var plain = new List<long>();
        for (int i = 0; i < 6; i++)
        {
            note.Content = $"Sage for the bathroom, sand for the hall. ({i})";
            timer.Restart();
            await store.UpdateAsync(note);
            noted.Add(timer.ElapsedMilliseconds);
            note.Content = $"Sage for the bathroom, sand for the hall. [{i}]";
            timer.Restart();
            using (DataChanges.Upkeep()) await store.UpdateAsync(note);
            plain.Add(timer.ElapsedMilliseconds);
        }
        Check(log, noted.Skip(1).Max() < 1000, $"a note saved: {string.Join(", ", noted)} ms (not noted: {string.Join(", ", plain)} ms)");
        await RecentReset200();
    }

    // ===== what isn't anybody's edit =====

    private static async Task RecentUpkeep200Async(StringBuilder log)
    {
        await RecentReset200();
        var store = Svc<DataStore>();
        var task = new TaskItem { Title = "Renew the parking permit" };
        using (DataChanges.Upkeep()) await store.AddAsync(task);
        Check(log, RecentOf200(task) == null, "added as upkeep: not noted");
        task.Title = "Renew the parking permit (zone B)";
        using (DataChanges.Quiet()) await store.UpdateAsync(task);
        Check(log, RecentOf200(task) == null, "a quiet write: not noted");
        task.Title = "Renew the parking permit (zone C)";
        await DataChanges.LoadAsync(new object(), false, () => store.UpdateAsync(task));
        Check(log, RecentOf200(task) == null, "written by a page as it loads: not noted");
        task.Title = "Renew the parking permit (zone D)";
        await store.UpdateAsync(task);
        Check(log, RecentOf200(task)?.Title == "Renew the parking permit (zone D)", "and by you: noted");

        // a delete into the bin: what it changes on the way isn't an edit
        var list = new TaskList { Name = "Garage" };
        await store.AddAsync(list);
        var inList = new[] { new TaskItem { Title = "Sort the screws", ListId = list.Id }, new TaskItem { Title = "Oil the hinges", ListId = list.Id } };
        await store.AddRangeAsync(inList);
        await store.ClearRecentAsync();
        await store.BinAsync(list, db =>
        {
            foreach (var t in inList)
            {
                t.ListId = null;
                db.Update(t);
            }
            db.Remove(list);
            db.SaveChanges();
        });
        int left = inList[0].Id;
        Check(log, RecentRows200().Count == 0 && store.Run(db => db.Tasks.Count(t => t.Id == left && t.ListId == null)) == 1,
            "a list deleted: its tasks left in no list aren't noted");

        // Gamble → Money: the session is yours, what Money keeps in step isn't
        var session = new GambleEntry
        {
            Kind = GambleKind.Poker, Venue = "Riverside Card Room", Stake = 20m, Return = 35m, Minutes = 90, Date = DateTime.Today.AddHours(-3),
            Status = GambleStatus.Finished
        };
        await Svc<GambleService>().AddAsync(session);
        // (Gamble's change starts it too, a moment later: whichever runs, it's in Money in the end)
        await Svc<LedgerLinks>().SyncGambleAsync();
        await Until(() => store.Run(db => db.MoneyEntries.IgnoreQueryFilters().Any(e => e.GambleEntryId == session.Id)), 60);
        await Task.Delay(300);
        var kinds = RecentRows200().Select(r => r.ItemType).Distinct().ToList();
        bool mirrored = store.Run(db => db.MoneyEntries.IgnoreQueryFilters().Any(e => e.GambleEntryId == session.Id));
        Check(log, mirrored && kinds.SequenceEqual([nameof(GambleEntry)]), $"a poker session: noted; its result in Money isn't ({string.Join(", ", kinds)})");
        await RecentReset200();
    }

    // ===== private things =====

    private static async Task RecentPrivacy200Async(StringBuilder log)
    {
        await RecentReset200();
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
            await store.AddAsync(new StickyNote { BoardId = secret.Id, Text = "Balloons" });
            var task = new TaskItem { Title = "Water the ferns" };
            await store.AddAsync(task);
            int shown = (await store.RecentAsync(DateTime.Today)).Count;
            settings.ShowPrivate = false;
            await Task.Delay(300);
            var hidden = (await store.RecentAsync(DateTime.Today)).Select(r => r.Title).OrderBy(t => t).ToList();
            Check(log, shown == 4 && hidden.SequenceEqual(["Reading nook", "Water the ferns"]),
                $"private items hidden: the private board and the note on it aren't listed ({shown} → {string.Join(", ", hidden)})");
            settings.PrivateTabs = string.Join(",", PrivacyState.ParseTabs(tabsBefore).Append("Board"));
            await Task.Delay(500);
            var noBoard = (await store.RecentAsync(DateTime.Today)).Select(r => r.Title).ToList();
            Check(log, noBoard.SequenceEqual(["Water the ferns"]), "Board as a private tab: none of its things");
            settings.ShowPrivate = true;
            await Task.Delay(300);
            Check(log, (await store.RecentAsync(DateTime.Today)).Count == 4, "shown again: all four");
        }
        finally
        {
            settings.PrivateTabs = tabsBefore;
            settings.ShowPrivate = showBefore;
            await Task.Delay(500);
            await RecentReset200();
        }
    }

    // ===== 30 days =====

    private static async Task RecentPurge200Async(StringBuilder log)
    {
        await RecentReset200();
        var store = Svc<DataStore>();
        var old = new Snippet { Title = "docker ps -a" };
        var young = new Snippet { Title = "git log --oneline" };
        await store.AddAsync(old);
        await store.AddAsync(young);
        await store.RunAsync(db =>
        {
            db.RecentChanges.IgnoreQueryFilters().Where(r => r.ItemId == old.Id && r.ItemType == nameof(Snippet))
                .ExecuteUpdate(s => s.SetProperty(r => r.ChangedAt, DateTime.Now.AddDays(-31)));
            db.RecentChanges.IgnoreQueryFilters().Where(r => r.ItemId == young.Id && r.ItemType == nameof(Snippet))
                .ExecuteUpdate(s => s.SetProperty(r => r.ChangedAt, DateTime.Now.AddDays(-29)));
        });
        int gone = await store.PurgeRecentAsync();
        Check(log, gone == 1 && RecentOf200(old) == null && RecentOf200(young) != null, $"31 days: off the list; 29 days: still on it ({gone} gone)");
        Check(log, store.Run(db => db.Snippets.Count(s => s.Id == old.Id)) == 1, "the snippet itself stays, of course");
        await RecentReset200();
    }

    // ===== the page =====

    private static async Task<(TaskItem Task, Note Note, Board Board, Snippet Snippet)> RecentSeed200()
    {
        var store = Svc<DataStore>();
        var snippet = new Snippet { Title = "git stash list" };
        await store.AddAsync(snippet);
        var board = new Board { Name = "Garden ideas" };
        await store.AddAsync(board);
        var note = new Note { Type = NoteType.Text, Title = "Tile colours", Content = "Sage for the bathroom." };
        await store.AddAsync(note);
        await store.AddRangeAsync(new[] { "Tide tables", "Bread proofing", "Bike gears", "Fern care" }
            .Select(t => new Bookmark { Title = t, Url = "https://example.com/" + t.Replace(' ', '-') }).ToList());
        var task = new TaskItem { Title = "Call the plumber" };
        await store.AddAsync(task);
        return (task, note, board, snippet);
    }

    private static async Task RecentPage200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        try
        {
            await RecentReset200();
            await SplitReset200(vm);
            var shell = vm.Shell!;
            Check(log, shell.AllNavItems.Any(i => i is { Key: "Recent", Title: "Recently changed", DefaultSection: "Tools" }), "Recently changed is a tab, under Tools");
            var (task, _, _, snippet) = await RecentSeed200();
            var page = await PageAsync<RecentViewModel>(vm, "Recent", null, 900);
            await Until(() => page.Days.Count > 0, 30);
            var rows = page.Days.SelectMany(d => d.Rows).ToList();
            Check(log, page.IsWeek && page.Days.Count == 1 && page.Days[0].Title == "Today" && rows.Count == 5 && page.Summary == "8 things",
                $"this week: five rows, under Today ({rows.Count}, {page.Summary})");
            Check(log, rows[0].Title == "Call the plumber" && rows[0] is { TabTitle: "Tasks", What: "task", IsNew: true } && rows[^1].Title == "git stash list",
                $"newest first: “{rows[0].Title}” ({rows[0].TabTitle} · {rows[0].What}), new");
            var marks = rows.FirstOrDefault(r => r.Tab == "Bookmarks");
            Check(log, marks is { Count: 4, What: "4 bookmarks" }, $"the four bookmarks added at once: one row (“{marks?.Title}”)");
            Check(log, page.Tabs.Count == 6 && page.Tabs[0] is { Key: "", Count: 8, IsSelected: true }, $"chips: All and the five tabs ({page.Tabs.Count})");
            page.Search = "plumber";
            await Task.Delay(200);
            Check(log, page.Days.SelectMany(d => d.Rows).Select(r => r.Title).SequenceEqual(["Call the plumber"]), "search: “plumber” finds the task");
            page.Search = "zzz-nothing";
            await Task.Delay(200);
            Check(log, page.NoMatch && !page.HasShown, "nothing fits: says so");
            page.Search = "";
            page.ShowTabCommand.Execute(page.Tabs.First(t => t.Key == "Snippets"));
            Check(log, page.Days.SelectMany(d => d.Rows).Select(r => r.Title).SequenceEqual(["git stash list"]), "a chip: only Snippets");
            page.ShowTabCommand.Execute(page.Tabs[0]);

            // how far back
            var store = store200();
            await store.RunAsync(db =>
            {
                db.RecentChanges.IgnoreQueryFilters().Where(r => r.ItemType == nameof(Snippet) && r.ItemId == snippet.Id)
                    .ExecuteUpdate(s => s.SetProperty(r => r.ChangedAt, DateTime.Today.AddDays(-3).AddHours(15)).SetProperty(r => r.CreatedAt, DateTime.Today.AddDays(-3).AddHours(15)));
                db.RecentChanges.IgnoreQueryFilters().Where(r => r.ItemType == nameof(Board))
                    .ExecuteUpdate(s => s.SetProperty(r => r.ChangedAt, DateTime.Today.AddDays(-10).AddHours(11)).SetProperty(r => r.CreatedAt, DateTime.Today.AddDays(-40)));
            });
            await page.LoadAsync();
            Check(log, page.Days.Count == 2 && page.Days.SelectMany(d => d.Rows).Count() == 4, $"this week: today, and three days ago ({page.Days.Count} days)");
            page.ShowPeriodCommand.Execute("1");
            await Until(() => !page.IsLoading && page.Days.Count == 1, 30);
            Check(log, page.IsToday && page.Days.Count == 1 && page.Days.SelectMany(d => d.Rows).Count() == 3, "today: only today's");
            page.ShowPeriodCommand.Execute("30");
            await Until(() => !page.IsLoading && page.Days.Count == 3, 30);
            var month = page.Days.SelectMany(d => d.Rows).ToList();
            var boardRow = month.FirstOrDefault(r => r.Title == "Garden ideas");
            Check(log, page.IsMonth && page.Days.Count == 3 && boardRow is { IsNew: false }, "this month: ten days ago too (added before the month: not new)");
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "recent-page.png"));

            // open: where it is
            page.OpenCommand.Execute(month.First(r => r.Title == "Call the plumber"));
            await Until(() => shell.SelectedItem?.Key == "Tasks" && shell.GetPage<TasksViewModel>("Tasks")?.Detail?.Task.Id == task.Id, 40);
            Check(log, shell.GetPage<TasksViewModel>("Tasks")?.Detail?.Task.Id == task.Id, "open: the task, in Tasks");
            page = await PageAsync<RecentViewModel>(vm, "Recent", null, 600);
            await Until(() => page.Days.Count > 0, 30);
            page.OpenCommand.Execute(page.Days.SelectMany(d => d.Rows).First(r => r.Tab == "Bookmarks"));
            await Until(() => shell.SelectedItem?.Key == "Bookmarks", 40);
            Check(log, shell.SelectedItem?.Key == "Bookmarks", "a few saved together: their tab");

            // clear: asked first; nothing changes back
            page = await PageAsync<RecentViewModel>(vm, "Recent", null, 600);
            await Until(() => page.Days.Count > 0, 30);
            var clearing = page.ClearCommand.ExecuteAsync(null);
            var ask = await Dialog1411<ConfirmDialogViewModel>();
            Check(log, ask?.Title == "Clear Recently changed?" && ask.Message.Contains("Nothing you changed is undone", StringComparison.Ordinal), $"clear: asked first (“{ask?.Message}”)");
            ask?.ConfirmCommand.Execute(null);
            await clearing;
            Check(log, page.IsEmpty && RecentRows200().Count == 0 && store.Run(db => db.Tasks.Any(t => t.Id == task.Id)), "cleared: the list is empty, the task is still there");
            Check(log, page.EmptyTitle == "Nothing changed this month", $"says so (“{page.EmptyTitle}”)");
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "recent-empty.png"));
        }
        finally
        {
            await RecentReset200();
            await SplitReset200(vm);
        }
    }

    // ===== in step, beside another tab =====

    private static async Task RecentInStep200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        try
        {
            await RecentReset200();
            await SplitReset200(vm);
            var shell = vm.Shell!;
            var task = new TaskItem { Title = "Book the chimney sweep" };
            await store200().AddAsync(task);
            var page = await PageAsync<RecentViewModel>(vm, "Recent", null, 900);
            await Until(() => page.Days.Count > 0, 30);
            await shell.OpenBesideAsync("Tasks", focus: false);
            await Task.Delay(900);
            var tasks = shell.GetPage<TasksViewModel>("Tasks");
            Check(log, tasks != null, "Tasks beside Recently changed");
            // an edit in Tasks (as you'd type it there)
            DataChanges.Input(tasks);
            task.Title = "Book the chimney sweep for March";
            await store200().UpdateAsync(task);
            // (the page on screen: it may be a fresh one by now)
            bool Follows() => shell.GetPage<RecentViewModel>("Recent")?.Days.SelectMany(d => d.Rows).Any(r => r.Title == "Book the chimney sweep for March") == true;
            await Until(Follows, 60);
            var titles = shell.GetPage<RecentViewModel>("Recent")?.Days.SelectMany(d => d.Rows).Select(r => r.Title) ?? [];
            Check(log, Follows(), $"edited beside it: the list follows ({string.Join(", ", titles)})");
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "recent-beside.png"));
        }
        finally
        {
            await RecentReset200();
            await SplitReset200(vm);
        }
    }

    // ===== pictures =====

    private static async Task RecentLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await RecentReset200();
            await SplitReset200(vm);
            await RecentSeed200();
            await store200().RunAsync(db => db.RecentChanges.IgnoreQueryFilters().Where(r => r.ItemType == nameof(Snippet))
                .ExecuteUpdate(s => s.SetProperty(r => r.ChangedAt, DateTime.Today.AddDays(-1).AddHours(18)).SetProperty(r => r.Added, false)));
            var page = await PageAsync<RecentViewModel>(vm, "Recent", null, 1200);
            await Until(() => page.Days.Count > 1, 30);
            Check(log, page.Days.Count == 2 && page.Days[1].Title == "Yesterday", $"two days: today and yesterday ({page.Days.Count})");
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "recent-look.png"));
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "recent-look-dark.png"));
            settings.Theme = theme;
            await Task.Delay(600);
        }
        finally
        {
            settings.Theme = theme;
            await RecentReset200();
            await SplitReset200(vm);
        }
    }
}
#endif
