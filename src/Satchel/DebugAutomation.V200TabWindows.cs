#if DEBUG
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "any tab in its own window" (<c>--debug-v200-only Tab</c>): a tab moves into its own window and back; what
/// goes where (the main window's tab, the sidebar, Ctrl+Tab, dialogs, toasts, Esc); the windows in step with one another (in
/// place, or a fresh page; not for a page's own writes, nor quiet ones); F5; a private tab hidden; a tab dragged out; locking
/// (the windows close, and open again as Satchel unlocks); Music in its own window. Made-up names.
/// </summary>
internal static partial class DebugAutomation
{
    private static readonly FieldInfo CalendarTasks200 = typeof(CalendarViewModel).GetField("_tasks", BindingFlags.NonPublic | BindingFlags.Instance)!;

    /// <summary>The Calendar has read this task (what it shows on its days, in any view).</summary>
    private static bool OnCalendar200(CalendarViewModel cal, string title) => CalendarTasks200.GetValue(cal) is List<TaskItem> tasks && tasks.Any(t => t.Title == title);

    /// <summary>Tabs that may go online or make a sound when opened: the test doesn't open them.</summary>
    private static readonly HashSet<string> Loud200 = new(StringComparer.OrdinalIgnoreCase) { "Browser", "Music", "Videos", "Feeds", "Mail", "GitHub" };

    private static async Task TabWindows200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var tabs = Svc<TabWindowService>();
        settings.ShowTasksInCalendar = true;
        settings.ShowPrivate = false;
        try
        {
            await TabFlow200Async(window, vm, dir, log, settings, tabs);
        }
        finally
        {
            if (vm.Shell is { } shell)
                foreach (var key in tabs.Windows.Select(w => w.TabKey).ToList()) await shell.DockBackAsync(key, show: false);
            WindowPlaces.Used(window);
        }
    }

    private static async Task TabFlow200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log, AppSettings settings, TabWindowService tabs)
    {
        var shell = vm.Shell!;
        var store = Svc<DataStore>();
        var dialogs = Svc<DialogService>();
        var toasts = Svc<ToastService>();

        // ----- out -----
        await PageAsync<DashboardViewModel>(vm, "Dashboard");
        var cal = await PageAsync<CalendarViewModel>(vm, "Calendar");
        var calNav = shell.FindNav("Calendar")!;
        var popButton = FindVisuals<Button>(window).FirstOrDefault(b => b.Name == "PopOutButton");
        Check(log, popButton is { IsVisible: true }, "the top bar has a button for the open tab in its own window");
        Check(log, calNav is { IsOut: false, CanPopOut: true } && calNav.WindowMenuText == "Open in its own window", $"the tab's menu: “{calNav.WindowMenuText}”");
        await shell.PopOutAsync("Calendar");
        var calWin = shell.WindowOf("Calendar");
        await Until(() => calWin is { IsLoaded: true }, 30);
        Check(log, calWin is { IsVisible: true } && shell.IsOut("Calendar") && calNav.IsOut && tabs.Count == 1, "the Calendar in its own window");
        if (calWin == null) return;
        Check(log, ReferenceEquals(calWin.Page, cal), "the same page moved there (not a copy)");
        Check(log, shell.SelectedItem?.Key == "Dashboard" && shell.CurrentPage is DashboardViewModel, $"the main window shows the tab before it ({shell.SelectedItem?.Key})");
        Check(log, calWin.Title == "Calendar — Satchel", $"its title: {calWin.Title}");
        Check(log, calNav.WindowMenuText == "Back into the main window" && calNav.Tooltip.Contains("its own window"), $"the tab's menu now: “{calNav.WindowMenuText}”; its tip: “{calNav.Tooltip}”");
        await Task.Delay(600);
        Check(log, FindVisuals<TextBlock>(window).Any(t => t.Name == "outMark" && t.IsVisible), "the sidebar marks the tab");
        Check(log, FindVisuals<Views.Pages.CalendarView>(calWin).Any(v => v.IsVisible && ReferenceEquals(v.DataContext, cal)), "its window shows the Calendar");
        Check(log, !FindVisuals<Views.Pages.CalendarView>(window).Any(v => v.IsVisible), "the main window doesn't");
        Capture(window, Path.Combine(dir, "tabs-main.png"));
        Capture(calWin, Path.Combine(dir, "tabs-calendar.png"));

        // ----- opening it from the main window: its window comes forward, the main window stays -----
        shell.NavigateTo("Calendar");
        await Task.Delay(600);
        Check(log, shell.SelectedItem?.Key == "Dashboard" && calWin.IsVisible && ReferenceEquals(calWin.Page, cal), "opening the tab again brings its window forward (the main window stays on the Dashboard)");
        int at = shell.NavItems.IndexOf(calNav);
        if (at > 0 && at < shell.NavItems.Count - 1 && !Loud200.Contains(shell.NavItems[at - 1].Key) && !Loud200.Contains(shell.NavItems[at + 1].Key))
        {
            string before = shell.NavItems[at - 1].Key, after = shell.NavItems[at + 1].Key;
            shell.NavigateTo(before);
            await Task.Delay(800);
            shell.NavigateRelative(1);
            await Task.Delay(800);
            Check(log, shell.SelectedItem?.Key == after, $"Ctrl+Tab passes over it ({before} → {shell.SelectedItem?.Key})");
            shell.NavigateTo("Dashboard");
            await Task.Delay(700);
        }
        else log.AppendLine($"  (Ctrl+Tab not checked: the Calendar's neighbours open something online)");

        // ----- dialogs and toasts: in the window you used last -----
        WindowPlaces.Used(calWin);
        var there = toasts.Show("A toast in the Calendar's window", durationMs: 8000);
        Check(log, ReferenceEquals(there.Place, calWin) && calWin.Vm.Toasts.Cast<object>().Contains(there) && !vm.MainToasts.Cast<object>().Contains(there),
            "a toast shows in the window you used last (the Calendar's)");
        var asked = dialogs.ConfirmAsync("Move the meeting?", "Asked in the Calendar's window.", "Move");
        await Until(() => dialogs.IsOpenIn(calWin), 30);
        Check(log, dialogs.IsOpenIn(calWin) && !dialogs.IsOpenIn(null), "so does a dialog");
        Check(log, dialogs.Covers(calWin) && !dialogs.Covers(window), "it covers that window only");
        await Task.Delay(500);
        Capture(calWin, Path.Combine(dir, "tabs-calendar-dialog.png"));
        Press(window, Key.Escape);
        await Task.Delay(300);
        Check(log, dialogs.IsOpenIn(calWin), "Esc in the main window leaves it open");
        Press(calWin, Key.Escape);
        await Until(() => asked.IsCompleted && !dialogs.IsOpenIn(calWin), 30);
        Check(log, asked.IsCompleted && !asked.Result && !dialogs.IsOpenIn(calWin), "Esc in its window closes it");
        WindowPlaces.Used(window);
        var here = toasts.Show("A toast in the main window", durationMs: 1500);
        Check(log, here.Place == null && vm.MainToasts.Cast<object>().Contains(here) && !calWin.Vm.Toasts.Cast<object>().Contains(here), "used the main window: there");

        // ----- in step -----
        DataChanges.Input(shell.CurrentPage);
        await store.AddAsync(new TaskItem { Title = "Water the fern", DueDate = DateTime.Today });
        DataChanges.FlushNow();
        await Until(() => OnCalendar200(cal, "Water the fern"), 40);
        Check(log, OnCalendar200(cal, "Water the fern") && ReferenceEquals(calWin.Page, cal),
            "a task added in the main window shows on the Calendar in its own window (read again in place: the month stays)");

        await Task.Delay(1600);
        DataChanges.Input(cal);
        await store.AddAsync(new TaskItem { Title = "Repot the cactus", DueDate = DateTime.Today });
        DataChanges.FlushNow();
        await Task.Delay(1800);
        Check(log, !OnCalendar200(cal, "Repot the cactus"), "what the Calendar writes itself doesn't load it again");

        DataChanges.Input(shell.CurrentPage);
        using (DataChanges.Quiet()) await store.AddAsync(new TaskItem { Title = "Quietly added", DueDate = DateTime.Today });
        DataChanges.FlushNow();
        await Task.Delay(1800);
        Check(log, !OnCalendar200(cal, "Quietly added"), "a quiet write (a play count, where a video got to) is no news to the other windows");

        // a page kept in the main window catches up as it's shown again (one that can't read itself again in place: afresh)
        var keptNotes = await PageAsync<NotesViewModel>(vm, "Notes");
        await PageAsync<DashboardViewModel>(vm, "Dashboard");
        DataChanges.Input(cal);
        await store.AddAsync(new Note { Title = "Fern care", Content = "Water it weekly.", PlainText = "Water it weekly." });
        DataChanges.FlushNow();
        await Task.Delay(300);
        var notesNow = await PageAsync<NotesViewModel>(vm, "Notes");
        Check(log, !ReferenceEquals(notesNow, keptNotes) && notesNow.PinnedNotes.Concat(notesNow.OtherNotes).Any(n => n.Title == "Fern care"),
            "a note added in another window: Notes, kept in the main window, opens afresh with it");
        Capture(window, Path.Combine(dir, "tabs-notes-caught-up.png"));
        await PageAsync<DashboardViewModel>(vm, "Dashboard");

        // a page that can't read itself again in place: a fresh one, where you were
        await shell.PopOutAsync("Contacts");
        var conWin = shell.WindowOf("Contacts");
        await Until(() => conWin is { IsLoaded: true }, 30);
        await Task.Delay(700);
        Check(log, conWin?.Page is ContactsViewModel && shell.SelectedItem?.Key == "Dashboard" && tabs.Count == 2, "Contacts in its own window too (the main window stays where it was)");
        if (conWin?.Page is not ContactsViewModel contacts) return;
        Check(log, conWin.Left > calWin.Left && conWin.Top > calWin.Top, $"it opens a step lower and to the right ({calWin.Left:0},{calWin.Top:0} → {conWin.Left:0},{conWin.Top:0})");
        int count = contacts.TotalCount;
        DataChanges.Input(shell.CurrentPage);
        await store.AddAsync(new Contact { FirstName = "Petra", LastName = "Nightingale", Color = "teal" });
        DataChanges.FlushNow();
        await Until(() => conWin.Page is ContactsViewModel c && !ReferenceEquals(c, contacts) && c.TotalCount == count + 1, 40);
        Check(log, conWin.Page is ContactsViewModel fresh && !ReferenceEquals(fresh, contacts) && fresh.TotalCount == count + 1,
            $"a contact added in the main window: Contacts opens afresh in its window ({count} → {(conWin.Page as ContactsViewModel)?.TotalCount})");

        // Tasks reads again in place: the list you're in and the task you had open stay
        await shell.PopOutAsync("Tasks");
        var taskWin = shell.WindowOf("Tasks");
        await Until(() => taskWin is { IsLoaded: true }, 30);
        await Task.Delay(900);
        if (taskWin?.Page is not TasksViewModel tasks)
        {
            Check(log, false, "Tasks in its own window");
            return;
        }
        tasks.SelectFilterCommand.Execute(tasks.AllFilter);
        var fern = tasks.Groups.SelectMany(g => g.Items).FirstOrDefault(t => t.Title == "Water the fern");
        Check(log, fern != null, "Tasks, kept since Ctrl+Tab passed it, catches up as it opens in its own window (the task added since is there)");
        if (fern == null) return;
        await tasks.SelectAsync(fern);
        DataChanges.Input(shell.CurrentPage);
        var renamed = await store.FindAsync<TaskItem>(fern.Id);
        renamed!.Title = "Water the fern twice";
        await store.UpdateAsync(renamed);
        DataChanges.FlushNow();
        await Until(() => tasks.Detail?.Task.Title == "Water the fern twice", 40);
        Check(log, ReferenceEquals(taskWin.Page, tasks) && tasks.SelectedFilter == tasks.AllFilter && tasks.Detail?.Task.Title == "Water the fern twice",
            "a task renamed in the main window: Tasks reads again in place (still all tasks, the task still open, renamed)");
        await Until(() => OnCalendar200(cal, "Water the fern twice"), 40);
        Check(log, OnCalendar200(cal, "Water the fern twice"), "…and so does the Calendar in its window");
        await Task.Delay(1500);
        Capture(taskWin, Path.Combine(dir, "tabs-tasks.png"));
        _ = tasks.CloseDetailCommand.ExecuteAsync(null);
        await Task.Delay(1500);
        Capture(taskWin, Path.Combine(dir, "tabs-tasks-list.png"));
        // its pages lay out for its own width
        var layout = LayoutState.GetOf(taskWin);
        var pane = FindVisuals<Controls.SidePane>(taskWin).FirstOrDefault(p => p.IsVisible);
        var mainPane = LayoutState.Current.SidePanelWidth;
        Check(log, !ReferenceEquals(layout, LayoutState.Current) && Math.Abs(layout.Width - taskWin.Host.ActualWidth) < 9 && layout.IsCompact != LayoutState.Current.IsCompact,
            $"its pages lay out for its own width ({layout.Width:0} px, compact {layout.IsCompact}; the main window's {LayoutState.Current.Width:0} px, compact {LayoutState.Current.IsCompact})");
        Check(log, pane == null || Math.Abs(pane.PaneWidth - layout.SidePanelWidth) < 0.5,
            $"the side panel follows it ({pane?.PaneWidth:0} px here, {mainPane:0} px in the main window)");

        // ----- back into the main window -----
        await shell.DockBackAsync("Calendar");
        await Task.Delay(600);
        Check(log, shell.WindowOf("Calendar") == null && !calNav.IsOut && !calWin.IsVisible && tabs.Count == 2, "the Calendar back into the main window: its window closes");
        Check(log, shell.SelectedItem?.Key == "Calendar" && shell.CurrentPage is CalendarViewModel,
            $"…and the main window shows it ({(ReferenceEquals(shell.CurrentPage, cal) ? "the same page" : "a fresh page")})");
        Check(log, FindVisuals<Views.Pages.CalendarView>(window).Any(v => v.IsVisible), "the main window shows the Calendar");

        taskWin.Close();
        await Until(() => !shell.IsOut("Tasks"), 30);
        var tasksNav = shell.FindNav("Tasks")!;
        Check(log, !shell.IsOut("Tasks") && !tasksNav.IsOut && shell.SelectedItem?.Key == "Calendar", "its close button: the tab is back in the sidebar, the main window stays as it was");
        Check(log, settings.TabWindows.FirstOrDefault(t => t.Key == "Tasks") is { Open: false, Place: not null }, "it remembers its place, and that it's closed");

        // ----- F5 in a tab's window -----
        var beforeF5 = conWin.Page;
        Press(conWin, Key.F5);
        await Until(() => !ReferenceEquals(conWin.Page, beforeF5) && conWin.Page is ContactsViewModel { TotalCount: > 0 }, 50);
        await Task.Delay(400);
        Check(log, conWin.IsVisible && !ReferenceEquals(conWin.Page, beforeF5) && shell.IsOut("Contacts") && shell.SelectedItem?.Key == "Calendar",
            "F5 in its window: everything opens afresh, Contacts stays in its window");

        // ----- a private tab, hidden: its window goes -----
        Svc<PrivacyService>().SetTabPrivate("Contacts", true, quiet: true);
        await Until(() => !shell.IsOut("Contacts"), 50);
        await Task.Delay(300);
        var conNav = shell.FindNav("Contacts")!;
        Check(log, !shell.IsOut("Contacts") && !conWin.IsVisible && !conNav.IsOut && !shell.IsVisible("Contacts"),
            "Contacts made private while private items are hidden: its window closes with the tab");
        Svc<PrivacyService>().SetTabPrivate("Contacts", false, quiet: true);
        await Until(() => shell.IsVisible("Contacts"), 50);
        await Task.Delay(500);
        Check(log, shell.IsVisible("Contacts") && !shell.IsOut("Contacts") && !shell.FindNav("Contacts")!.IsOut, "no longer private: back in the sidebar, in the main window");

        // ----- a tab dragged out of the sidebar -----
        Check(log, DnD.DroppedOutside != null && !DnD.DroppedOutside(new object(), new Point(300, 200)), "only a tab can be dragged out of the window");
        var drop = new Point(300, 200);
        bool took = DnD.DroppedOutside!(tasksNav, drop);
        await Until(() => shell.WindowOf("Tasks") is { IsLoaded: true }, 30);
        var dragged = shell.WindowOf("Tasks");
        Check(log, took && dragged != null && new Rect(dragged.Left, dragged.Top, dragged.ActualWidth, dragged.ActualHeight).Contains(drop),
            $"Tasks dragged out of the sidebar opens where it was let go ({dragged?.Left:0},{dragged?.Top:0})");
        if (dragged != null)
        {
            var again = new Point(520, 330);
            DnD.DroppedOutside!(tasksNav, again);
            await Task.Delay(400);
            Check(log, ReferenceEquals(shell.WindowOf("Tasks"), dragged) && new Rect(dragged.Left, dragged.Top, dragged.ActualWidth, dragged.ActualHeight).Contains(again) && dragged.Left > 210,
                $"dragged out again: the same window moves there ({dragged.Left:0},{dragged.Top:0})");
            // its own button puts it back
            dragged.Vm.DockBackCommand.Execute(null);
            await Until(() => !shell.IsOut("Tasks") && shell.SelectedItem?.Key == "Tasks", 40);
            Check(log, !shell.IsOut("Tasks") && shell.SelectedItem?.Key == "Tasks", "its “back into the main window” button: Tasks opens in the main window");
        }

        await shell.PopOutAsync("Settings");
        Check(log, !shell.IsOut("Settings") && !shell.SettingsItem.CanPopOut, "Settings stays in the main window");
        Check(log, tabs.Count == 0 && WindowPlaces.Open == 0 && !DataChanges.Watching, "no window left: nothing is watched");
        await PageAsync<DashboardViewModel>(vm, "Dashboard");
    }

    /// <summary>Locked: the windows close (and are remembered); unlocked: they open again, the start page too.</summary>
    private static async Task TabLock200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var tabs = Svc<TabWindowService>();
        var start = settings.StartPage;
        try
        {
            await vm.Shell!.PopOutAsync("Calendar");
            await vm.Shell.PopOutAsync("Notes");
            await Until(() => tabs.Count == 2, 30);
            Check(log, tabs.Count == 2, "the Calendar and Notes in their own windows");
            settings.StartPage = "Calendar";
            await vm.LockAsync();
            await Until(() => tabs.Count == 0, 30);
            Check(log, tabs.Count == 0 && WindowPlaces.Open == 0, "locked: the windows close");
            Check(log, settings.TabWindows.Count(t => t.Open && t.Key is "Calendar" or "Notes") == 2, "…and are remembered");
            var lockVm = (LockViewModel)vm.CurrentView!;
            lockVm.Password = Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-password").Skip(1).First();
            await lockVm.UnlockCommand.ExecuteAsync(null);
            await Until(() => vm.Shell != null && tabs.Count == 2, 80);
            await Task.Delay(1000);
            var shell = vm.Shell!;
            Check(log, tabs.Count == 2 && shell.IsOut("Calendar") && shell.IsOut("Notes") && shell.FindNav("Calendar")!.IsOut, "unlocked: they open again");
            Check(log, shell.WindowOf("Calendar")?.Page is CalendarViewModel && shell.WindowOf("Notes")?.Page is NotesViewModel, "each with its page");
            Check(log, shell.SelectedItem?.Key is { } k && k != "Calendar" && k != "Notes", $"the start page (Calendar) is in its own window: the main window shows {shell.SelectedItem?.Key}");
            foreach (var key in tabs.Windows.Select(w => w.TabKey).ToList()) await shell.DockBackAsync(key, show: false);
            Check(log, tabs.Count == 0 && settings.TabWindows.All(t => !t.Open), "back into the main window: not remembered any more");
        }
        finally
        {
            settings.StartPage = start;
        }
        await PageAsync<DashboardViewModel>(vm, "Dashboard");
    }

    /// <summary>Music in its own window: the page is there, the player stays in the main window (the song's picture instead).</summary>
    private static async Task TabMusic200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var shell = vm.Shell!;
        await shell.PopOutAsync("Music");
        var win = shell.WindowOf("Music");
        await Until(() => win is { IsLoaded: true }, 30);
        await Task.Delay(1200);
        Check(log, win?.Page is MusicViewModel, "Music in its own window");
        Check(log, MainWindow.MusicHost is not { IsShown: true }, "the player isn't laid over it (it stays in the main window)");
        if (win != null) Capture(win, Path.Combine(dir, "tabs-music.png"));
        await shell.DockBackAsync("Music");
        await Task.Delay(900);
        Check(log, shell.SelectedItem?.Key == "Music" && shell.CurrentPage is MusicViewModel && !shell.IsOut("Music"), "back in the main window");
        await PageAsync<DashboardViewModel>(vm, "Dashboard");
    }
}
#endif
