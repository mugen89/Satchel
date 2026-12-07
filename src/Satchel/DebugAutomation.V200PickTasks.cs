#if DEBUG
using System.IO;
using System.Text;
using System.Windows.Controls;
using System.Windows.Input;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Tasks: many at once" (<c>--debug-v200-only Pick</c>): Ctrl-click picks one (or lets it go), Shift-click picks
/// every task shown from the last one clicked (Ctrl+Shift adds them), the task that's open is picked too when picking begins, a
/// plain click opens one and lets them go, the board too; one no longer shown isn't picked (another list, a search). Then one date
/// (today, none, a date picked — a time of day kept), one list, one priority, tags added and taken off, done (a repeating one's next
/// time; Undo takes it back), not done, deleted as one into Recently deleted — each with Undo. The look, light and dark.
/// </summary>
internal static partial class DebugAutomation
{
    private static readonly string[] Errands200 = ["Buy stamps", "Return library books", "Pick up dry cleaning", "Renew parking permit", "Order printer ink"];

    /// <summary>Errands (five tasks, one with a time, one repeating, one tagged) and Garden (one), on the Tasks page with Errands open.</summary>
    private static async Task<(TasksViewModel Page, List<TaskItem> Tasks, TaskList Errands, TaskList Garden)> PickSetup200Async(MainWindowViewModel vm)
    {
        var store = Svc<DataStore>();
        // names are encrypted in the database: compared once they're read
        var old = (await store.ListAsync<TaskList>()).Where(l => l.Name is "Errands" or "Garden").ToList();
        foreach (var l in old)
        {
            var tasks = store.Run(db => db.Tasks.Where(t => t.ListId == l.Id).ToList());
            if (tasks.Count > 0) await store.DeleteRangeForGoodAsync(tasks);
            await store.DeleteForGoodAsync(l);
        }
        var errands = new TaskList { Name = "Errands", Color = "sky", Icon = Glyphs.List, SortOrder = 90 };
        var garden = new TaskList { Name = "Garden", Color = "green", Icon = Glyphs.List, SortOrder = 91 };
        await store.AddAsync(errands);
        await store.AddAsync(garden);
        var list = Errands200.Select((title, i) => new TaskItem { Title = title, ListId = errands.Id, SortOrder = i }).ToList();
        list[0].Tags = "home";
        list[1].DueDate = DateTime.Today.AddDays(2).AddHours(15.5);
        list[1].DueHasTime = true;
        list[2].Repeat = "weekly";
        list[2].DueDate = DateTime.Today;
        await store.AddRangeAsync(list);
        await store.AddAsync(new TaskItem { Title = "Prune the roses", ListId = garden.Id });
        var page = await PageAsync<TasksViewModel>(vm, "Tasks", null, 700);
        page.IsBoardView = false;
        page.SearchText = "";
        page.ShowCompleted = false;
        page.ClearPicks();
        await page.LoadAsync();
        page.SelectedFilter = page.ListFilters.First(f => f.Title == "Errands");
        if (page.Detail != null) page.CloseDetailCommand.Execute(null);
        await Until(() => page.Detail == null && page.Groups.SelectMany(g => g.Items).Count() == 5, 30);
        // the page's own copies (it reads them from the database)
        var shown = page.Groups.SelectMany(g => g.Items).ToList();
        return (page, Errands200.Select(title => shown.First(x => x.Title == title)).ToList(), errands, garden);
    }

    private static string Picked200(TasksViewModel page) => string.Join(", ", page.Picked.Select(t => Array.IndexOf(Errands200, t.Title) + 1).Order());

    // ===== picking =====

    private static async Task PickTasks200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var (page, t, _, _) = await PickSetup200Async(vm);
        var ctrl = ModifierKeys.Control;
        await page.ClickAsync(t[0], ctrl);
        Check(log, page is { IsPicking: true, PickedText: "1 task picked", Detail: null } && t[0].IsPicked, "Ctrl-click: picked, not opened");
        await page.ClickAsync(t[2], ctrl);
        Check(log, Picked200(page) == "1, 3", $"Ctrl-click another: {Picked200(page)}");
        await page.ClickAsync(t[4], ModifierKeys.Shift);
        Check(log, Picked200(page) == "3, 4, 5" && !t[0].IsPicked, $"Shift-click: every one from the last clicked — {Picked200(page)}");
        await page.ClickAsync(t[0], ctrl | ModifierKeys.Shift);
        Check(log, Picked200(page) == "1, 2, 3, 4, 5" && !page.CanPickAll, $"Ctrl+Shift-click adds them: {Picked200(page)}");
        await page.ClickAsync(t[1], ctrl);
        Check(log, Picked200(page) == "1, 3, 4, 5" && page is { CanPickAll: true, PickAllText: "Pick all 5", PickedText: "4 tasks picked" } && !t[1].IsPicked,
            $"Ctrl-click a picked one lets it go: {Picked200(page)} — “{page.PickAllText}”");
        await page.ClickAsync(t[3], ModifierKeys.None);
        Check(log, page is { IsPicking: false } && page.Detail?.Task == t[3] && !t.Any(x => x.IsPicked), "a plain click opens it and lets them go");
        await page.ClickAsync(t[1], ctrl);
        Check(log, Picked200(page) == "2, 4" && page.Detail == null, $"picking with one open: it's picked too, its panel closes — {Picked200(page)}");
        await page.ClickAsync(t[0], ModifierKeys.None);
        await page.ClickAsync(t[2], ModifierKeys.Shift);
        Check(log, Picked200(page) == "1, 2, 3" && page.Detail == null, $"open one, Shift-click another: from it — {Picked200(page)}");

        page.SelectedFilter = page.ListFilters.First(f => f.Title == "Garden");
        Check(log, !page.IsPicking && !t.Any(x => x.IsPicked), "another list: none of them is shown, none is picked");
        page.SelectedFilter = page.ListFilters.First(f => f.Title == "Errands");
        await page.PickAllCommand.ExecuteAsync(null);
        Check(log, Picked200(page) == "1, 2, 3, 4, 5", "Pick all (Ctrl+A)");
        page.SearchText = "stamps";
        await Until(() => page.Groups.SelectMany(g => g.Items).Count() == 1, 20);
        Check(log, Picked200(page) == "1", $"a search: only what it shows stays picked — {Picked200(page)}");
        page.SearchText = "";
        page.ClearPicksCommand.Execute(null);
        Check(log, !page.IsPicking, "Esc: let go");

        page.IsBoardView = true;
        await page.ClickAsync(t[0], ctrl);
        await page.ClickAsync(t[2], ModifierKeys.Shift);
        Check(log, Picked200(page) == "1, 2, 3", $"the board: the same — {Picked200(page)}");
        page.ClearPicks();
        page.IsBoardView = false;
    }

    // ===== one for all =====

    private static async Task PickApply200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var (page, t, errands, garden) = await PickSetup200Async(vm);
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        string Last() => toasts.Toasts.LastOrDefault()?.Message ?? "";
        async Task Undo(Func<bool> back)
        {
            toasts.Toasts.LastOrDefault()?.ActCommand.Execute(null);
            await Until(back, 30);
        }
        async Task PickThree()
        {
            page.ClearPicks();
            foreach (var x in t.Take(3)) await page.ClickAsync(x, ModifierKeys.Control);
        }
        TaskItem? Saved(TaskItem x) => store.Run(db => db.Tasks.FirstOrDefault(y => y.Id == x.Id));

        await PickThree();
        var stampsTime = t[1].DueDate;
        await page.DuePickedCommand.ExecuteAsync("0");
        Check(log, t[0].DueDate == DateTime.Today && t[2].DueDate == DateTime.Today && t[1].DueDate == DateTime.Today.AddHours(15.5) && t[1].DueHasTime
                   && Saved(t[0])?.DueDate == DateTime.Today && Last() == "2 tasks due today",
            $"Due → Today: all three today (one keeps its 15:30); saved — “{Last()}”");
        await Undo(() => t[1].DueDate == stampsTime);
        Check(log, t[0].DueDate == null && t[1].DueDate == stampsTime && t[2].DueDate == DateTime.Today && Saved(t[1])?.DueDate == stampsTime, "Undo: each as it was");
        await page.DuePickedCommand.ExecuteAsync("-1");
        Check(log, t.Take(3).All(x => x.DueDate == null) && !t[1].DueHasTime && Last() == "No date on 2 tasks", $"No date: “{Last()}”");
        var running = page.DuePickedCommand.ExecuteAsync("pick");
        var dlg = await Dialog1411<PickDateDialogViewModel>();
        Check(log, dlg is { Title: "A due date for 3 tasks" } && dlg.Date == DateTime.Today, $"Pick a date…: “{dlg?.Title}”");
        if (dlg != null)
        {
            dlg.Date = DateTime.Today.AddDays(10);
            dlg.ConfirmCommand.Execute(null);
        }
        await running;
        var day = DateTime.Today.AddDays(10);
        Check(log, t.Take(3).All(x => x.DueDate == day) && Last() == $"3 tasks due on {Format.FriendlyDay(day)}", $"the date picked, for all: “{Last()}”");

        await page.MovePickedCommand.ExecuteAsync(page.ListChoices.First(l => l.Name == "Garden"));
        Check(log, t.Take(3).All(x => x.ListId == garden.Id) && !page.IsPicking && page.Groups.SelectMany(g => g.Items).Count() == 2 && Last() == "3 tasks moved to Garden",
            $"List → Garden: they leave Errands (and aren't picked) — “{Last()}”");
        await Undo(() => t.Take(3).All(x => x.ListId == errands.Id) && page.Groups.SelectMany(g => g.Items).Count() == 5);
        Check(log, t.Take(3).All(x => x.ListId == errands.Id) && page.Groups.SelectMany(g => g.Items).Count() == 5, "Undo: back in Errands");
        await PickThree();
        await page.MovePickedCommand.ExecuteAsync(page.ListChoices.First(l => l.Id == 0));
        Check(log, t.Take(3).All(x => x.ListId == null) && Last() == "3 tasks moved to the Inbox", $"the Inbox too: “{Last()}”");
        await Undo(() => t.Take(3).All(x => x.ListId == errands.Id));

        await PickThree();
        await page.PriorityPickedCommand.ExecuteAsync(TaskDetailViewModel.Priorities.First(p => p.Value == TaskPriority.High));
        Check(log, t.Take(3).All(x => x.Priority == TaskPriority.High) && Saved(t[2])?.Priority == TaskPriority.High && Last() == "3 tasks: high priority", $"Priority → High: “{Last()}”");
        await page.PriorityPickedCommand.ExecuteAsync(TaskDetailViewModel.Priorities.First(p => p.Value == TaskPriority.High));
        Check(log, Last() == "They're that way already", "again: nothing to change");

        await page.TagForPickedAsync("home, #weekend");
        Check(log, t[0].Tags == "home, weekend" && t[1].Tags == "home, weekend" && t[2].TagList.SequenceEqual(["home", "weekend"]) && Last() == "3 tasks tagged #home #weekend"
                   && string.Join(", ", page.PickedTags) == "home, weekend" && page.HasPickedTags,
            $"tagged: each keeps its own, “#weekend” as “weekend” — “{Last()}”");
        running = page.TagPickedCommand.ExecuteAsync(null);
        var prompt = await Dialog1411<PromptDialogViewModel>();
        Check(log, prompt?.Title == "Tag 3 tasks", $"Tag…: asked “{prompt?.Title}”");
        if (prompt != null)
        {
            prompt.Value = "errand";
            prompt.ConfirmCommand.Execute(null);
        }
        await running;
        await page.UntagPickedCommand.ExecuteAsync("weekend");
        Check(log, t.Take(3).All(x => x.Tags == "home, errand") && Last() == "#weekend taken off 3 tasks", $"Untag → #weekend: “{Last()}”");

        int before = store.Run(db => db.Tasks.Count());
        await page.DonePickedCommand.ExecuteAsync(null);
        var next = (await store.ListAsync<TaskItem>()).Where(x => x.Title == Errands200[2] && x.State != TaskState.Done).ToList();
        Check(log, t.Take(3).All(x => x.IsDone) && !page.IsPicking && Last() == "Completed 3 tasks — one repeats" && next.Count == 1 && next[0].Repeat == "weekly"
                   && store.Run(db => db.Tasks.Count()) == before + 1,
            $"Done: all three — the weekly one's next time is there — “{Last()}”");
        await Undo(() => !t[0].IsDone && store.Run(db => db.Tasks.Count()) == before && t[2].Repeat == "weekly" && Saved(t[1])?.State == TaskState.Todo);
        Check(log, t.Take(3).All(x => !x.IsDone) && t[2].Repeat == "weekly" && store.Run(db => db.Tasks.Count()) == before
                   && Saved(t[1])?.State == TaskState.Todo,
            $"Undo: not done, the next time taken back, the repeat back on the task — done {string.Join("", t.Take(3).Select(x => x.IsDone ? 1 : 0))}, "
            + $"repeat “{t[2].Repeat}”, {store.Run(db => db.Tasks.Count()) - before:+0;-0;0} tasks, saved {Saved(t[1])?.State}");

        page.ShowCompleted = true;
        await PickThree();
        await page.DonePickedCommand.ExecuteAsync(null);
        await Until(() => page.CompletedTasks.Count >= 3, 20);
        page.ClearPicks();
        await page.ClickAsync(t[0], ModifierKeys.Control);
        Check(log, page.DonePickedText == "Not done", $"a done one picked (Completed shown): “{page.DonePickedText}”");
        await page.DonePickedCommand.ExecuteAsync(null);
        Check(log, !t[0].IsDone && t[1].IsDone && Last() == "1 task not done", $"Not done: “{Last()}”");
        page.ShowCompleted = false;

        page.ClearPicks();
        await page.ClickAsync(t[3], ModifierKeys.Control);
        await page.ClickAsync(t[4], ModifierKeys.Control);
        var ids = new[] { t[3].Id, t[4].Id };
        int bin = store.Run(db => db.BinEntries.Count());
        await page.DeletePickedCommand.ExecuteAsync(null);
        Check(log, store.Run(db => db.Tasks.Count(x => ids.Contains(x.Id))) == 0 && store.Run(db => db.BinEntries.Count()) == bin + 1 && !page.IsPicking && Last() == "2 tasks deleted",
            $"Delete: both into Recently deleted, as one — “{Last()}”");
        await Undo(() => page.Groups.SelectMany(g => g.Items).Any(x => x.Id == ids[0]));
        Check(log, store.Run(db => db.Tasks.Count(x => ids.Contains(x.Id))) == 2 && page.Groups.SelectMany(g => g.Items).Count(x => ids.Contains(x.Id)) == 2
                   && store.Run(db => db.BinEntries.Count()) == bin,
            "Undo: both back, as they were (and out of Recently deleted)");
    }

    // ===== the look =====

    private static async Task PickLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await SplitReset200(vm);
            var (page, t, _, _) = await PickSetup200Async(vm);
            await page.ClickAsync(t[0], ModifierKeys.Control);
            await page.ClickAsync(t[2], ModifierKeys.Shift);
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "tasks-picked.png"));
            var view = FindVisuals<TasksView>(window).FirstOrDefault(x => x.IsVisible);
            var texts = view == null ? [] : FindVisuals<TextBlock>(view).Where(x => x.IsVisible).Select(x => x.Text).ToList();
            string[] wanted = ["3 tasks picked", "Due", "List", "Priority", "Tag…", "Untag", "Done", "Delete", "Pick all 5"];
            var missing = wanted.Where(w => !texts.Contains(w)).ToList();
            Check(log, missing.Count == 0, "the bar: " + (missing.Count == 0 ? string.Join(" · ", wanted) : "missing " + string.Join(", ", missing)));
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "tasks-picked-dark.png"));
            settings.Theme = theme;
            page.IsBoardView = true;
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "tasks-picked-board.png"));
            page.IsBoardView = false;
            page.ClearPicks();
        }
        finally
        {
            settings.Theme = theme;
        }
    }
}
#endif
