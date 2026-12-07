#if DEBUG
using System.IO;
using System.Text;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Tasks: streaks on repeating tasks" (<c>--debug-v200-only Streak</c>): on time is by the end of the due day; the
/// next one of a repeating task carries the streak on (done late, it starts again; the best is kept); the words; the streaks of the
/// repeating tasks there already were, counted once from the ones done before (a rule changed ends the count; one already counted
/// isn't touched; "Recently changed" doesn't fill up); the flame and the count on Tasks (list and board) and Today, the line in the
/// task's pane, the toasts; a repeating task dropped on Done on the board, or done in a project, repeats (they didn't). The look.
/// </summary>
internal static partial class DebugAutomation
{
    /// <summary>A task list of its own (the one from a run before, and its tasks, gone).</summary>
    private static async Task<TaskList> StreakList200Async(string name, string color = "amber")
    {
        var store = Svc<DataStore>();
        // names are encrypted in the database: compared once they're read
        foreach (var l in (await store.ListAsync<TaskList>()).Where(l => l.Name == name).ToList())
        {
            var tasks = store.Run(db => db.Tasks.Where(t => t.ListId == l.Id).ToList());
            if (tasks.Count > 0) await store.DeleteRangeForGoodAsync(tasks);
            await store.DeleteForGoodAsync(l);
        }
        var list = new TaskList { Name = name, Color = color, Icon = Glyphs.List, SortOrder = 95 };
        await store.AddAsync(list);
        return list;
    }

    private static (int Streak, int Best) Saved200(int id) =>
        Svc<DataStore>().Run(db => db.Tasks.Where(t => t.Id == id).Select(t => new { t.Streak, t.BestStreak }).ToList().Select(t => (t.Streak, t.BestStreak)).First());

    // ===== the count =====

    private static async Task StreakCount200Async(StringBuilder log)
    {
        var store = Svc<DataStore>();
        var today = DateTime.Today;
        Check(log, TaskRepeat.OnTime(new TaskItem { DueDate = today, CompletedAt = today.AddHours(23.5) })
                   && !TaskRepeat.OnTime(new TaskItem { DueDate = today.AddDays(-1), CompletedAt = today.AddHours(8) })
                   && TaskRepeat.OnTime(new TaskItem { DueDate = today.AddDays(-1).AddHours(9), DueHasTime = true, CompletedAt = today.AddDays(-1).AddHours(20) })
                   && TaskRepeat.OnTime(new TaskItem { CompletedAt = today }),
            "on time: by the end of its due day (one with a time too); one with no day always");
        string Words(int streak, int best) => TaskRepeat.StreakText(new TaskItem { Repeat = "daily", Streak = streak, BestStreak = best });
        Check(log, Words(12, 15) == "Done on time 12 times in a row — your best: 15" && Words(3, 3) == "Done on time 3 times in a row — your best yet"
                   && Words(1, 4) == "Done on time the last time — your best: 4 in a row" && Words(1, 1) == "Done on time the last time"
                   && Words(0, 4) == "Done late the last time — your best: 4 in a row" && Words(0, 0) == "",
            $"the words: “{Words(12, 15)}” · “{Words(3, 3)}” · “{Words(1, 4)}” · “{Words(0, 4)}”");
        Check(log, !new TaskItem { Repeat = "daily", Streak = 1 }.HasStreak && new TaskItem { Repeat = "daily", Streak = 2 }.HasStreak && !new TaskItem { Streak = 5 }.HasStreak,
            "a mark by the task from twice in a row (not on one that doesn't repeat)");

        var list = await StreakList200Async("Streak count");
        var t1 = new TaskItem { Title = "Stretch for ten minutes", ListId = list.Id, Repeat = "daily", DueDate = today };
        await store.AddAsync(t1);
        t1.IsDone = true;
        await store.UpdateAsync(t1);
        var t2 = await TaskRepeat.OnCompletedAsync(store, t1);
        Check(log, t2 is { Streak: 1, BestStreak: 1 } && t1.Repeat == "" && t2.DueDate == today.AddDays(1), $"done on time: the next one carries it — {t2?.Streak} (best {t2?.BestStreak})");
        t2!.IsDone = true; // a day early: on time too
        await store.UpdateAsync(t2);
        var t3 = await TaskRepeat.OnCompletedAsync(store, t2);
        Check(log, t3 is { Streak: 2, BestStreak: 2, HasStreak: true } && TaskRepeat.StreakNews(t2, t3) == " · 2 times in a row",
            $"a day early counts: {t3?.Streak} — the toast adds “{(t3 == null ? "" : TaskRepeat.StreakNews(t2, t3))}”");

        var late = new TaskItem { Title = "Water the ferns", ListId = list.Id, Repeat = "weekly", DueDate = today.AddDays(-2), Streak = 5, BestStreak = 7 };
        await store.AddAsync(late);
        late.IsDone = true;
        await store.UpdateAsync(late);
        var after = await TaskRepeat.OnCompletedAsync(store, late);
        Check(log, after is { Streak: 0, BestStreak: 7, HasStreak: false } && TaskRepeat.StreakNews(late, after) == " · late, so the streak of 5 starts again",
            $"done late: it starts again, the best kept — {after?.Streak} (best {after?.BestStreak}), “{(after == null ? "" : TaskRepeat.StreakNews(late, after))}”");

        var best = new TaskItem { Title = "Read twenty pages", ListId = list.Id, Repeat = "daily", DueDate = today, Streak = 7, BestStreak = 7 };
        await store.AddAsync(best);
        best.IsDone = true;
        await store.UpdateAsync(best);
        var beyond = await TaskRepeat.OnCompletedAsync(store, best);
        Check(log, beyond is { Streak: 8, BestStreak: 8 } && TaskRepeat.StreakNews(best, beyond) == " · 8 times in a row, your best yet" && Saved200(beyond.Id) == (8, 8),
            $"past the best: “{(beyond == null ? "" : TaskRepeat.StreakNews(best, beyond))}”, saved");
    }

    // ===== from the ones done before =====

    private static async Task StreakHistory200Async(StringBuilder log)
    {
        var store = Svc<DataStore>();
        Check(log, store.GetValue(TaskRepeat.StreaksCountedKey) == "1", "counted once already, when Satchel opened");
        var list = await StreakList200Async("Streak history");
        var other = await StreakList200Async("Streak elsewhere", "sky");
        var T = DateTime.Today;
        TaskItem Done(string title, int due, int doneOn, double hour = 9, int? listId = null) =>
            new() { Title = title, ListId = listId ?? list.Id, State = TaskState.Done, DueDate = T.AddDays(due), CompletedAt = T.AddDays(doneOn).AddHours(hour) };
        var stretch = new TaskItem { Title = "Stretch", ListId = list.Id, Repeat = "daily", DueDate = T };
        var grandma = new TaskItem { Title = "Call grandma", ListId = list.Id, Repeat = "weekly", DueDate = T.AddDays(2) };
        var floss = new TaskItem { Title = "Floss", ListId = list.Id, Repeat = "daily", DueDate = T, Streak = 6, BestStreak = 9 };
        var sweep = new TaskItem { Title = "Sweep the porch", ListId = list.Id, Repeat = "weekly", DueDate = T };
        await store.AddRangeAsync([stretch, grandma, floss, sweep]);
        await store.AddRangeAsync(
        [
            // three on time (one late in the evening of its day)
            Done("Stretch", -1, -1), Done("Stretch", -2, -2), Done("Stretch", -3, -3, 22),
            // late: caught up to the day it was done
            Done("Stretch", -6, -3),
            // four on time before it (one a day early)
            Done("Stretch", -7, -7), Done("Stretch", -8, -8), Done("Stretch", -9, -10), Done("Stretch", -10, -10),
            // not of the chain: another list, and one that made no next one there is
            Done("Stretch", -4, -4, 9, other.Id), Done("Stretch", -5, -5, 7, other.Id), Done("Stretch", -12, -12, 9, other.Id),
            // weekly: once on time, and before that it repeated some other way
            Done("Call grandma", -5, -5), Done("Call grandma", -9, -9),
            Done("Floss", -1, -1)
        ]);
        int recentBefore = store.Run(db => db.RecentChanges.IgnoreQueryFilters().Count());
        int counted = await TaskRepeat.CountStreaksFromHistoryAsync(store, again: true);
        var s = Saved200(stretch.Id);
        Check(log, s == (3, 4), $"Stretch, every day: {s.Streak} in a row, the best {s.Best} (3 on time, one late, 4 on time before it; the other list's don't count)");
        var g = Saved200(grandma.Id);
        Check(log, g == (1, 1), $"Call grandma, weekly: {g.Streak} (best {g.Best}) — the one before that didn't make the next one: the count ends there");
        Check(log, Saved200(floss.Id) == (6, 9) && Saved200(sweep.Id) == (0, 0), "one counted already isn't touched; one never done has none");
        Check(log, counted >= 2, $"{counted} with a streak now");
        Check(log, store.Run(db => db.RecentChanges.IgnoreQueryFilters().Count()) == recentBefore, "Recently changed doesn't fill up with them");
        stretch.Streak = 0;
        stretch.BestStreak = 0;
        await store.UpdateAsync(stretch);
        Check(log, await TaskRepeat.CountStreaksFromHistoryAsync(store) == 0 && Saved200(stretch.Id) == (0, 0), "once only: not again the next time Satchel opens");
    }

    // ===== on the pages =====

    private static async Task<(TasksViewModel Page, List<TaskItem> Shown)> StreakTasksPage200Async(MainWindowViewModel vm, string listName, int count)
    {
        var page = await PageAsync<TasksViewModel>(vm, "Tasks", null, 700);
        page.IsBoardView = false;
        page.SearchText = "";
        page.ShowCompleted = false;
        page.ClearPicks();
        await page.LoadAsync();
        page.SelectedFilter = page.ListFilters.First(f => f.Title == listName);
        if (page.Detail != null) page.CloseDetailCommand.Execute(null);
        await Until(() => page.Detail == null && page.Groups.SelectMany(g => g.Items).Count() == count, 30);
        // the page's own copies (it reads them from the database)
        return (page, page.Groups.SelectMany(g => g.Items).ToList());
    }

    private static int Flames200(System.Windows.DependencyObject? root) =>
        root == null ? 0 : FindVisuals<TextBlock>(root).Count(t => t.IsVisible && t.Text == Glyphs.Flame);

    private static async Task StreakPages200Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        string Last() => toasts.Toasts.LastOrDefault()?.Message ?? "";
        var T = DateTime.Today;
        await SplitReset200(vm);
        var list = await StreakList200Async("Daily habits");
        await store.AddRangeAsync(
        [
            new TaskItem { Title = "Drink a glass of water", ListId = list.Id, Repeat = "daily", DueDate = T, Streak = 4, BestStreak = 4, SortOrder = 0 },
            new TaskItem { Title = "Evening walk", ListId = list.Id, Repeat = "daily", DueDate = T.AddDays(-2), Streak = 5, BestStreak = 9, SortOrder = 1 },
            new TaskItem { Title = "Buy a new kettle", ListId = list.Id, SortOrder = 2 }
        ]);
        var (page, shown) = await StreakTasksPage200Async(vm, "Daily habits", 3);
        var water = shown.First(t => t.Title == "Drink a glass of water");
        var walk = shown.First(t => t.Title == "Evening walk");
        await Task.Delay(300);
        var view = FindVisuals<TasksView>(window).FirstOrDefault(v => v.IsVisible);
        var tips = view == null ? [] : FindVisuals<StackPanel>(view).Where(p => p.IsVisible && p.ToolTip is string).Select(p => (string)p.ToolTip).ToList();
        Check(log, Flames200(view) == 2 && tips.Contains("Done on time 4 times in a row — your best yet") && tips.Contains("Done on time 5 times in a row — your best: 9"),
            $"Tasks: a flame and the count by the two with a streak, not by the kettle ({Flames200(view)})");

        // done on time: on it goes
        await page.ToggleDoneCommand.ExecuteAsync(water);
        await Until(() => page.Groups.SelectMany(g => g.Items).Any(t => t.Title == water.Title && !t.IsDone), 30);
        var nextWater = page.Groups.SelectMany(g => g.Items).FirstOrDefault(t => t.Title == water.Title && !t.IsDone);
        Check(log, nextWater is { Streak: 5, BestStreak: 5 } && Last().EndsWith("next one tomorrow · 5 times in a row, your best yet", StringComparison.Ordinal),
            $"checked off: the next one, 5 in a row — “{Last()}”");
        // late: it starts again
        await page.ToggleDoneCommand.ExecuteAsync(walk);
        await Until(() => page.Groups.SelectMany(g => g.Items).Any(t => t.Title == walk.Title && !t.IsDone), 30);
        var nextWalk = page.Groups.SelectMany(g => g.Items).FirstOrDefault(t => t.Title == walk.Title && !t.IsDone);
        Check(log, nextWalk is { Streak: 0, BestStreak: 9, HasStreak: false } && Last().EndsWith("· late, so the streak of 5 starts again", StringComparison.Ordinal),
            $"two days late: “{Last()}”");
        await Task.Delay(300);
        Check(log, Flames200(view) == 1, $"one flame now ({Flames200(view)})");

        // the task's pane
        if (nextWater != null && nextWalk != null)
        {
            await page.ClickAsync(nextWater, ModifierKeys.None);
            await Until(() => page.Detail?.Task == nextWater, 30);
            await Task.Delay(300);
            var pane = FindVisuals<TaskDetailView>(window).FirstOrDefault(v => v.IsVisible);
            var line = pane == null ? null : FindVisuals<TextBlock>(pane).FirstOrDefault(t => t.IsVisible && t.Text.StartsWith("Done ", StringComparison.Ordinal));
            Check(log, line?.Text == "Done on time 5 times in a row — your best yet", $"its pane, under Repeat: “{line?.Text}”");
            await page.ClickAsync(nextWalk, ModifierKeys.None);
            await Until(() => page.Detail?.Task == nextWalk, 30);
            await Task.Delay(300);
            pane = FindVisuals<TaskDetailView>(window).FirstOrDefault(v => v.IsVisible);
            line = pane == null ? null : FindVisuals<TextBlock>(pane).FirstOrDefault(t => t.IsVisible && t.Text.StartsWith("Done ", StringComparison.Ordinal));
            Check(log, line?.Text == "Done late the last time — your best: 9 in a row", $"… and the late one's: “{line?.Text}”");
            page.CloseDetailCommand.Execute(null);

            // the board: dropped on Done, it repeats (it didn't)
            page.IsBoardView = true;
            await Until(() => page.TodoColumn.Contains(nextWater), 30);
            if (page.TodoColumn.Contains(nextWater))
            {
                page.TodoColumn.Remove(nextWater);
                page.DoneColumn.Insert(0, nextWater);
                await page.ReorderCommand.ExecuteAsync(new ReorderEventArgs
                {
                    Item = nextWater, SourceList = page.TodoColumn, TargetList = page.DoneColumn, NewIndex = 0, SourceTag = "Todo", TargetTag = "Done"
                });
            }
            var daily = store.Run(db => db.Tasks.Where(t => t.ListId == list.Id && t.State != TaskState.Done && t.Repeat == "daily").Select(t => new { t.Id, t.Streak, t.DueDate }).ToList());
            Check(log, nextWater.IsDone && nextWater.Repeat == "" && daily.Any(t => t.Streak == 6 && t.DueDate == T.AddDays(2)) && Last().Contains("· 6 times in a row, your best yet", StringComparison.Ordinal),
                $"the board: dropped on Done, it repeats — “{Last()}”");
            page.IsBoardView = false;
        }

        // Today: the mark, and the toast
        var cat = new TaskItem { Title = "Feed the cat", ListId = list.Id, Repeat = "daily", DueDate = T, Streak = 3, BestStreak = 3 };
        await store.AddAsync(cat);
        var today = await PageAsync<TodayViewModel>(vm, "Today", null, 900);
        await today.RefreshInPlaceAsync();
        await Until(() => today.Tasks.Any(t => t.Title == cat.Title), 30);
        await Task.Delay(400);
        var todayView = FindVisuals<TodayView>(window).FirstOrDefault(v => v.IsVisible);
        Check(log, Flames200(todayView) >= 1, $"Today: the flame by the cat ({Flames200(todayView)})");
        var catToday = today.Tasks.FirstOrDefault(t => t.Title == cat.Title);
        if (catToday != null) await today.ToggleTaskCommand.ExecuteAsync(catToday);
        Check(log, Last().StartsWith("Repeats — next on", StringComparison.Ordinal) && Last().EndsWith("· 4 times in a row, your best yet", StringComparison.Ordinal), $"… checked off there: “{Last()}”");

        // a project's tasks: done there, it repeats (it didn't)
        var porch = await StreakList200Async("Porch repair tasks", "green");
        var project = new Project { Name = "Porch repair", TaskListId = porch.Id };
        await store.AddAsync(project);
        await store.AddAsync(new TaskItem { Title = "Check the paint", ListId = porch.Id, Repeat = "weekly", DueDate = T, Streak = 2, BestStreak = 2 });
        var projects = await PageAsync<ProjectsViewModel>(vm, "Projects", project.Id, 1200);
        await Until(() => projects.TodoTasks.Any(t => t.Title == "Check the paint"), 30);
        var paint = projects.TodoTasks.FirstOrDefault(t => t.Title == "Check the paint");
        if (paint != null) await projects.ToggleTaskCommand.ExecuteAsync(paint);
        var nextPaint = projects.TodoTasks.FirstOrDefault(t => t.Title == "Check the paint");
        Check(log, paint is { IsDone: true, Repeat: "" } && projects.DoneTasks.Contains(paint) && nextPaint is { Streak: 3, Repeat: "weekly" } && nextPaint.DueDate == T.AddDays(7)
                   && Last().EndsWith("· 3 times in a row, your best yet", StringComparison.Ordinal),
            $"Projects: done there, the next one in To do — “{Last()}”");
    }

    // ===== how it looks =====

    private static async Task StreakLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        var store = Svc<DataStore>();
        var T = DateTime.Today;
        try
        {
            await SplitReset200(vm);
            var list = await StreakList200Async("Every day");
            await store.AddRangeAsync(
            [
                new TaskItem { Title = "Stretch for ten minutes", ListId = list.Id, Repeat = "daily", DueDate = T, Streak = 12, BestStreak = 15, SortOrder = 0 },
                new TaskItem { Title = "Read twenty pages", ListId = list.Id, Repeat = "daily", DueDate = T, Streak = 21, BestStreak = 21, SortOrder = 1, Priority = TaskPriority.Medium },
                new TaskItem { Title = "Water the ferns", ListId = list.Id, Repeat = "weekly", DueDate = T.AddDays(3), Streak = 0, BestStreak = 6, SortOrder = 2 },
                new TaskItem { Title = "Back up the photos", ListId = list.Id, Repeat = "monthly", DueDate = T.AddDays(12), Streak = 4, BestStreak = 4, SortOrder = 3 },
                new TaskItem { Title = "Buy a new kettle", ListId = list.Id, SortOrder = 4 }
            ]);
            var (page, shown) = await StreakTasksPage200Async(vm, "Every day", 5);
            await page.ClickAsync(shown.First(t => t.Title == "Stretch for ten minutes"), ModifierKeys.None);
            await Until(() => page.Detail != null, 30);
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "tasks-streaks.png"));
            var view = FindVisuals<TasksView>(window).FirstOrDefault(v => v.IsVisible);
            Check(log, Flames200(view) >= 4, $"three in the list with a flame, one in the pane ({Flames200(view)})");
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "tasks-streaks-dark.png"));
            page.CloseDetailCommand.Execute(null);
            page.IsBoardView = true;
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "tasks-streaks-board-dark.png"));
            page.IsBoardView = false;
            settings.Theme = theme;
            var today = await PageAsync<TodayViewModel>(vm, "Today", null, 900);
            await today.RefreshInPlaceAsync();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "today-streaks.png"));
        }
        finally
        {
            settings.Theme = theme;
        }
    }
}
#endif
