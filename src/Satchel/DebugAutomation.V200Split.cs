#if DEBUG
using System.IO;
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
/// 2.0.0 checks for "two tabs side by side" (<c>--debug-v200-only Split</c>): the picker, a tab beside and what stays with the
/// left one (the sidebar, Back, Ctrl+Tab), changing places, one tab again; both sides in step (in place, or afresh; not for a
/// side's own writes), F5 and a private tab hidden; F6, Esc, Ctrl+Q and the search's Shift+Enter; tabs in their own windows;
/// locking and the start page; a tab dragged onto the page; the divider, narrow windows and full screen; pictures. Made-up names.
/// </summary>
internal static partial class DebugAutomation
{
    private static Views.ShellView? ShellView200(Window window) => FindVisuals<Views.ShellView>(window).FirstOrDefault();

    /// <summary>One tab again, every tab back in the main window, the dashboard on the left.</summary>
    private static async Task SplitReset200(MainWindowViewModel vm)
    {
        if (vm.Shell is not { } shell) return;
        await shell.CloseSide();
        foreach (var key in Svc<TabWindowService>().Windows.Select(w => w.TabKey).ToList()) await shell.DockBackAsync(key, show: false);
        shell.SetActiveSide(false);
        await PageAsync<DashboardViewModel>(vm, "Dashboard");
    }

    private static async Task SplitOpen200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var headers = settings.ShowSectionHeaders;
        var collapsed = settings.CollapsedSections;
        try
        {
            await SplitOpenFlow200Async(window, vm, dir, log, settings);
        }
        finally
        {
            settings.ShowSectionHeaders = headers;
            settings.CollapsedSections = collapsed;
            await SplitReset200(vm);
        }
    }

    private static async Task SplitOpenFlow200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log, AppSettings settings)
    {
        var shell = vm.Shell!;
        var view = ShellView200(window)!;
        var notes = await PageAsync<NotesViewModel>(vm, "Notes");
        var notesNav = shell.FindNav("Notes")!;
        var calNav = shell.FindNav("Calendar")!;
        var tasksNav = shell.FindNav("Tasks")!;
        var button = FindVisuals<Button>(window).FirstOrDefault(b => b.Name == "SideBySideButton");
        Check(log, button is { IsVisible: true } && !shell.IsSplit && shell.SplitTip.StartsWith("Two tabs side by side", StringComparison.Ordinal),
            $"the top bar has a side-by-side button (“{shell.SplitTip}”)");
        Check(log, calNav is { IsBeside: false, CanBeBeside: true } && calNav.BesideMenuText.StartsWith("Open beside", StringComparison.Ordinal), $"the tab's menu: “{calNav.BesideMenuText}”");

        // ----- the picker -----
        await shell.ToggleSideBySideCommand.ExecuteAsync(null);
        await Task.Delay(500);
        Check(log, shell.IsSplit && shell.IsPicking && shell.SideItem == null && shell.IsSideActive, "the button splits the window: the picker beside, with the keys");
        Check(log, view.TestPicker.IsVisible && view.TestPanes().SideShown && view.TestPanes().MainShown, "the picker shows on the right, Notes stays on the left");
        Check(log, shell.PickerTitle == "Which tab beside Notes?", $"it asks: “{shell.PickerTitle}”");
        Check(log, !shell.SideChoices.Contains(notesNav) && shell.SideChoices.Contains(tasksNav) && shell.SideChoices.Contains(calNav) && shell.SideChoices.All(n => n.Key != "Settings"),
            $"it offers the other tabs ({shell.SideChoices.Count}), not the open one");
        Capture(window, Path.Combine(dir, "split-picker.png"));
        shell.SideFilter = "cal";
        Check(log, shell.SideChoices.Count >= 1 && shell.SideChoices.All(n => n.Title.Contains("cal", StringComparison.CurrentCultureIgnoreCase)) && shell.SideChoices[0] == calNav,
            $"“cal” finds the Calendar ({string.Join(", ", shell.SideChoices.Select(n => n.Title))})");
        await shell.PickFirstBesideCommand.ExecuteAsync(null);
        await Task.Delay(900);
        var cal = shell.SidePage as CalendarViewModel;
        Check(log, shell.SideItem == calNav && cal != null && calNav.IsBeside && shell.IsBeside("Calendar") && !shell.IsPicking,
            "Enter in the picker: the Calendar opens beside");
        Check(log, shell.SelectedItem == notesNav && ReferenceEquals(shell.CurrentPage, notes), "Notes stays on the left (the same page)");
        Check(log, settings.SideTab == "Calendar" && settings.SideTabLast == "Calendar" && DataChanges.Watching && DataChanges.SideBySide, "it's remembered; writes are watched now");
        if (cal == null) return;
        var panes = view.TestPanes();
        Check(log, panes is { MainShown: true, SideShown: true, DividerShown: true, ZonesShown: false } && Math.Abs(panes.Main - panes.Side) < 30,
            $"two sides, half and half ({panes.Main:0} | {panes.Side:0} px), the divider between them");
        Check(log, FindVisuals<Views.Pages.CalendarView>(view.TestSideHost).Any(v => v.IsVisible && ReferenceEquals(v.DataContext, cal)), "the Calendar shows on the right");
        Check(log, FindVisuals<Views.Pages.NotesView>(view.TestMainHost).Any(v => v.IsVisible && ReferenceEquals(v.DataContext, notes)), "Notes on the left");
        Check(log, FindVisuals<TextBlock>(window).Any(t => t.Name == "besideMark" && t.IsVisible), "the sidebar marks the tab beside");
        Check(log, calNav.Tooltip.EndsWith("— beside", StringComparison.Ordinal) && calNav.BesideMenuText.StartsWith("Close beside", StringComparison.Ordinal),
            $"its tip “{calNav.Tooltip}”, its menu “{calNav.BesideMenuText}”");
        Check(log, shell.SideTitle == "Calendar" && view.TestSideBar.IsVisible && shell.SplitTip.StartsWith("One tab again", StringComparison.Ordinal),
            $"the bar beside: “{shell.SideTitle}”; the button now: “{shell.SplitTip}”");
        Capture(window, Path.Combine(dir, "split-notes-calendar.png"));

        // ----- what the sidebar does now -----
        shell.NavigateTo("Calendar");
        await Task.Delay(500);
        Check(log, shell.IsSideActive && ReferenceEquals(shell.ActivePage, cal) && shell.SelectedItem == notesNav && shell.ActiveKey == "Calendar",
            "opening the tab beside (a click, its keys, search) gives that side the keys; Notes stays on the left");
        var tasks = await PageAsync<TasksViewModel>(vm, "Tasks");
        Check(log, shell.SelectedItem == tasksNav && !shell.IsSideActive && ReferenceEquals(shell.SidePage, cal) && ReferenceEquals(shell.ActivePage, tasks),
            "another tab opens on the left (and gets the keys); the Calendar stays beside");
        await shell.GoBack();
        await Task.Delay(600);
        Check(log, shell.SelectedItem == notesNav && ReferenceEquals(shell.SidePage, cal), "Back: Notes on the left again");
        int at = shell.NavItems.IndexOf(calNav);
        if (at > 0 && at < shell.NavItems.Count - 1 && !Loud200.Contains(shell.NavItems[at - 1].Key) && !Loud200.Contains(shell.NavItems[at + 1].Key))
        {
            string before = shell.NavItems[at - 1].Key, after = shell.NavItems[at + 1].Key;
            shell.NavigateTo(before);
            await Task.Delay(800);
            shell.NavigateRelative(1);
            await Task.Delay(800);
            Check(log, shell.SelectedItem?.Key == after && ReferenceEquals(shell.SidePage, cal), $"Ctrl+Tab passes over the tab beside ({before} → {shell.SelectedItem?.Key})");
            await PageAsync<NotesViewModel>(vm, "Notes");
        }
        else log.AppendLine("  (Ctrl+Tab not checked: the Calendar's neighbours open something online)");
        Check(log, shell.SelectedItem == notesNav, "Notes on the left");

        // a collapsed group keeps the tab beside in sight
        settings.ShowSectionHeaders = true;
        settings.CollapsedSections = calNav.Section;
        await Task.Delay(300);
        Check(log, calNav.Section.Length == 0 || !calNav.IsFoldedAway, $"its group “{calNav.Section}” collapsed: the tab beside still shows");
        settings.CollapsedSections = "";

        // ----- changing places -----
        Check(log, shell.CanSwapSides, "the sides can change places");
        shell.FocusSide(true);
        await shell.SwapSides();
        await Task.Delay(800);
        Check(log, shell.SelectedItem == calNav && ReferenceEquals(shell.CurrentPage, cal) && shell.SideItem == notesNav && ReferenceEquals(shell.SidePage, notes),
            "swap: the Calendar on the left, Notes beside — the same pages, where you were in them");
        Check(log, !shell.IsSideActive && ReferenceEquals(shell.ActivePage, cal), "the keys stay with the tab you were working in (the Calendar, on the left now)");
        Check(log, notesNav.IsBeside && !calNav.IsBeside && settings.SideTab == "Notes", "the sidebar and the memory follow");
        await shell.OpenBesideAsync("Calendar");
        await Task.Delay(800);
        Check(log, shell.SelectedItem == notesNav && shell.SideItem == calNav && ReferenceEquals(shell.SidePage, cal) && ReferenceEquals(shell.CurrentPage, notes),
            "the left tab opened beside: they change places again");

        // ----- another tab beside, and one tab again -----
        await shell.OpenBesideAsync("Tasks");
        await Task.Delay(800);
        Check(log, shell.SideItem == tasksNav && ReferenceEquals(shell.SidePage, tasks) && !calNav.IsBeside && tasksNav.IsBeside && shell.SelectedItem == notesNav,
            "Tasks beside: the Calendar goes back to the sidebar (Tasks' own page comes along)");
        Check(log, ReferenceEquals(shell.GetPage<CalendarViewModel>("Calendar"), cal), "…kept as you left it");
        await shell.OpenBesideAsync("Settings");
        Check(log, shell.SideItem == tasksNav, "Settings can't be beside");
        await shell.CloseSide();
        await Task.Delay(600);
        panes = view.TestPanes();
        Check(log, !shell.IsSplit && shell.SideItem == null && shell.SidePage == null && !tasksNav.IsBeside && settings.SideTab == "" && !DataChanges.Watching,
            "one tab again: nothing beside, not remembered, nothing watched");
        Check(log, panes is { MainShown: true, SideShown: false, DividerShown: false } && shell.SelectedItem == notesNav && ReferenceEquals(shell.CurrentPage, notes),
            "Notes fills the window again");
        Check(log, ReferenceEquals(shell.GetPage<TasksViewModel>("Tasks"), tasks), "Tasks is kept for later");

        // the picker remembers the last one; the tab's menu opens it beside and closes it again
        shell.OpenPicker();
        Check(log, shell.SideChoices.FirstOrDefault() == tasksNav, $"the picker offers the last tab beside first ({shell.SideChoices.FirstOrDefault()?.Title})");
        await shell.PickBesideCommand.ExecuteAsync(calNav);
        await Task.Delay(700);
        Check(log, shell.SideItem == calNav && ReferenceEquals(shell.SidePage, cal), "a click in the picker: the Calendar beside (the page kept from before)");
        await shell.ToggleBesideCommand.ExecuteAsync(calNav);
        await Task.Delay(400);
        Check(log, !shell.IsSplit && !calNav.IsBeside, "its menu: “Close beside”");
        await shell.ToggleBesideCommand.ExecuteAsync(tasksNav);
        await Task.Delay(700);
        Check(log, shell.SideItem == tasksNav && shell.IsSplit, "its menu: “Open beside”");
        await shell.ToggleSideBySideCommand.ExecuteAsync(null);
        Check(log, !shell.IsSplit, "the top bar's button: one tab again");
    }

    /// <summary>Both sides keep in step: what one writes, the other reads again (in place, or afresh); F5; a private tab hidden.</summary>
    private static async Task SplitInStep200Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        settings.ShowTasksInCalendar = true;
        settings.ShowPrivate = false;
        try
        {
            await SplitInStepFlow200Async(window, vm, log);
        }
        finally
        {
            Svc<PrivacyService>().SetTabPrivate("Calendar", false, quiet: true);
            await Task.Delay(400);
            await SplitReset200(vm);
        }
    }

    private static async Task SplitInStepFlow200Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var shell = vm.Shell!;
        var view = ShellView200(window)!;
        var store = Svc<DataStore>();
        var tasks = await PageAsync<TasksViewModel>(vm, "Tasks");
        tasks.SelectFilterCommand.Execute(tasks.AllFilter);
        await shell.OpenBesideAsync("Calendar");
        await Task.Delay(900);
        if (shell.SidePage is not CalendarViewModel cal)
        {
            Check(log, false, "the Calendar beside Tasks");
            return;
        }
        Check(log, ReferenceEquals(shell.CurrentPage, tasks), "Tasks on the left, the Calendar beside");

        // where a click or a key comes from: its side
        var inSide = FindVisuals<FrameworkElement>(view.TestSideHost).FirstOrDefault(e => e.IsVisible && e is Control);
        var inMain = FindVisuals<FrameworkElement>(view.TestMainHost).FirstOrDefault(e => e.IsVisible && e is Control);
        Check(log, inSide != null && ReferenceEquals(shell.PageFor(inSide), cal) && inMain != null && ReferenceEquals(shell.PageFor(inMain), tasks) && ReferenceEquals(shell.PageFor(null), shell.ActivePage),
            "a click or a key is the doing of the side it's on (else of the side with the keys)");
        Check(log, ReferenceEquals(Controls.PageHost.HostOf(cal), view.TestSideHost) && ReferenceEquals(Controls.PageHost.HostAt(inSide), view.TestSideHost),
            "each side knows its page (typing on one side doesn't hold the other up)");

        DataChanges.Input(tasks);
        await store.AddAsync(new TaskItem { Title = "Oil the gate hinges", DueDate = DateTime.Today });
        DataChanges.FlushNow();
        await Until(() => OnCalendar200(cal, "Oil the gate hinges"), 40);
        Check(log, OnCalendar200(cal, "Oil the gate hinges") && ReferenceEquals(shell.SidePage, cal),
            "a task added on the left shows on the Calendar beside (read again in place: the month stays)");

        await Task.Delay(1600);
        DataChanges.Input(cal);
        await store.AddAsync(new TaskItem { Title = "Sweep the porch", DueDate = DateTime.Today });
        DataChanges.FlushNow();
        await Until(() => tasks.Groups.SelectMany(g => g.Items).Any(t => t.Title == "Sweep the porch"), 40);
        Check(log, ReferenceEquals(shell.CurrentPage, tasks) && tasks.Groups.SelectMany(g => g.Items).Any(t => t.Title == "Sweep the porch"),
            "a task added from the Calendar's side shows in Tasks on the left (in place)");
        await Task.Delay(1600);
        Check(log, !OnCalendar200(cal, "Sweep the porch"), "what the Calendar writes itself doesn't load it again");

        // a page that can't read itself again in place: a fresh one, on its side
        await shell.OpenBesideAsync("Contacts");
        await Task.Delay(900);
        if (shell.SidePage is ContactsViewModel contacts)
        {
            int count = contacts.TotalCount;
            DataChanges.Input(tasks);
            await store.AddAsync(new Contact { FirstName = "Wren", LastName = "Halloway", Color = "teal" });
            DataChanges.FlushNow();
            await Until(() => shell.SidePage is ContactsViewModel c && !ReferenceEquals(c, contacts) && c.TotalCount == count + 1, 40);
            Check(log, shell.SidePage is ContactsViewModel fresh && !ReferenceEquals(fresh, contacts) && fresh.TotalCount == count + 1 && shell.FindNav("Contacts")!.IsBeside,
                $"a contact added on the left: Contacts opens afresh beside ({count} → {(shell.SidePage as ContactsViewModel)?.TotalCount})");
            Check(log, FindVisuals<Views.Pages.ContactsView>(view.TestSideHost).Any(v => v.IsVisible && ReferenceEquals(v.DataContext, shell.SidePage)), "…and shows there");
        }
        else Check(log, false, "Contacts beside");

        // F5: both sides afresh, still side by side
        await shell.OpenBesideAsync("Calendar");
        await Task.Delay(700);
        var beforeLeft = shell.CurrentPage;
        var beforeSide = shell.SidePage;
        shell.FocusSide(true);
        await shell.ReloadPagesAsync(all: true);
        await Task.Delay(900);
        Check(log, shell.SidePage is CalendarViewModel && !ReferenceEquals(shell.SidePage, beforeSide) && shell.CurrentPage is TasksViewModel && !ReferenceEquals(shell.CurrentPage, beforeLeft),
            "F5: both sides open afresh, the Calendar still beside");
        Check(log, shell.IsSideActive && ReferenceEquals(shell.GetPage<CalendarViewModel>("Calendar"), shell.SidePage), "…and the keys stay beside");
        Check(log, FindVisuals<Views.Pages.CalendarView>(view.TestSideHost).Any(v => v.IsVisible && ReferenceEquals(v.DataContext, shell.SidePage)), "the fresh Calendar shows beside");

        // a private tab, hidden: nothing of it stays on screen
        Svc<PrivacyService>().SetTabPrivate("Calendar", true, quiet: true);
        await Until(() => !shell.IsSplit, 50);
        await Task.Delay(300);
        Check(log, !shell.IsSplit && shell.SideItem == null && shell.SidePage == null && !shell.IsVisible("Calendar") && !shell.FindNav("Calendar")!.IsBeside && Svc<SettingsService>().Current.SideTab == "",
            "the Calendar made private while private items are hidden: one tab again, nothing of it left");
        Check(log, !FindVisuals<Views.Pages.CalendarView>(window).Any(v => v.IsVisible), "no Calendar on screen");
        await shell.OpenBesideAsync("Calendar");
        Check(log, !shell.IsSplit, "it can't be opened beside while hidden");
        Svc<PrivacyService>().SetTabPrivate("Calendar", false, quiet: true);
        await Until(() => shell.IsVisible("Calendar"), 50);
        Check(log, shell.IsVisible("Calendar") && !shell.FindNav("Calendar")!.IsBeside, "no longer private: back in the sidebar");
    }

    /// <summary>F6, Esc in the picker, Ctrl+Q on the side with the keys, toasts, and the search's Shift+Enter.</summary>
    private static async Task SplitKeys200Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var folded = settings.FoldedSidePanes;
        try
        {
            var shell = vm.Shell!;
            await PageAsync<TasksViewModel>(vm, "Tasks");
            await shell.OpenBesideAsync("Notes");
            await Task.Delay(1000);
            Check(log, shell.SideItem?.Key == "Notes" && shell.IsSideActive, "Notes beside Tasks, with the keys");
            Press(window, Key.F6);
            await Task.Delay(300);
            Check(log, !shell.IsSideActive && shell.ActivePage is TasksViewModel && shell.ActiveKey == "Tasks", "F6: the keys go to the left (Tasks)");
            Press(window, Key.F6);
            await Task.Delay(300);
            Check(log, shell.IsSideActive && shell.ActivePage is NotesViewModel && shell.ActiveKey == "Notes", "F6 again: to Notes beside");

            // Ctrl+Q folds the side panel of the side with the keys
            var panes = Svc<SidePaneService>();
            var chord = KeyChord.Parse(Svc<KeyBindingService>().Text(KeyBindingService.SidePaneAction) ?? "Ctrl+Q");
            bool notesFolded = panes.IsFolded("Notes"), tasksFolded = panes.IsFolded("Tasks");
            Check(log, chord != null && shell.SideHasPane, $"Notes beside has its side panel (its bar has the fold button); the keys: {chord}");
            if (chord is { } keys)
            {
                shell.TryRunKeyBinding(keys);
                Check(log, panes.IsFolded("Notes") != notesFolded && panes.IsFolded("Tasks") == tasksFolded && shell.IsSideFolded != notesFolded,
                    "Ctrl+Q with the keys beside: Notes' panel folds, Tasks' doesn't");
                shell.TryRunKeyBinding(keys);
                shell.FocusSide(false);
                shell.TryRunKeyBinding(keys);
                Check(log, panes.IsFolded("Tasks") != tasksFolded && panes.IsFolded("Notes") == notesFolded, "with the keys on the left: Tasks' panel");
                shell.TryRunKeyBinding(keys);
            }
            shell.ToggleSideFoldCommand.Execute(null);
            Check(log, panes.IsFolded("Notes") != notesFolded, "the bar's fold button folds Notes' panel");
            shell.ToggleSideFoldCommand.Execute(null);

            // toasts say which tab they came from: the one with the keys
            shell.FocusSide(true);
            Check(log, shell.ActiveKey == "Notes", "a toast raised now comes from Notes (the side with the keys)");

            // Esc in the picker: one tab again
            await shell.CloseSide();
            shell.OpenPicker();
            await Task.Delay(300);
            Press(window, Key.Escape);
            await Task.Delay(400);
            Check(log, !shell.IsSplit && !shell.IsPicking, "Esc in the picker: one tab again");

            // the search: Shift+Enter opens it beside
            var palette = Microsoft.Extensions.DependencyInjection.ActivatorUtilities.CreateInstance<CommandPaletteViewModel>(App.Services, shell, vm);
            palette.Query = "side by side";
            await Task.Delay(1200);
            var open = palette.Results.FirstOrDefault(r => r.Title == "Side by side…");
            Check(log, open != null, "the search offers “Side by side…”");
            palette.Query = "go to contacts";
            await Task.Delay(1200);
            var go = palette.Results.FirstOrDefault(r => r.Title == "Go to Contacts");
            Check(log, go?.RunBeside != null, "“Go to Contacts” can open beside");
            if (go != null)
            {
                await palette.ExecuteBesideCommand.ExecuteAsync(go);
                await Until(() => shell.SideItem?.Key == "Contacts", 30);
                Check(log, shell.SideItem?.Key == "Contacts" && shell.SelectedItem?.Key == "Tasks", "Shift+Enter: Contacts beside Tasks");
            }
            var palette2 = Microsoft.Extensions.DependencyInjection.ActivatorUtilities.CreateInstance<CommandPaletteViewModel>(App.Services, shell, vm);
            palette2.Query = "sides";
            await Task.Delay(1200);
            Check(log, palette2.Results.Any(r => r.Title == "Swap sides") && !palette2.Results.Any(r => r.Title == "Side by side…"), "side by side now: “Swap sides”");
            palette2.Query = "close side";
            await Task.Delay(1200);
            var close = palette2.Results.FirstOrDefault(r => r.Title == "Close side by side");
            Check(log, close is { Subtitle: "Ctrl+W" }, "…and “Close side by side” (Ctrl+W)");
            if (close != null)
            {
                await palette2.ExecuteCommand.ExecuteAsync(close);
                Check(log, !shell.IsSplit, "it closes it");
            }
            // Shift+Enter on a command that opens nothing: as Enter
            var palette3 = Microsoft.Extensions.DependencyInjection.ActivatorUtilities.CreateInstance<CommandPaletteViewModel>(App.Services, shell, vm);
            palette3.Query = "side by side";
            await Task.Delay(1200);
            if (palette3.Results.FirstOrDefault(r => r.Title == "Side by side…") is { } picker)
            {
                await palette3.ExecuteBesideCommand.ExecuteAsync(picker);
                Check(log, shell.IsPicking, "Shift+Enter on “Side by side…” opens the picker, as Enter does");
            }
            Check(log, Shortcuts.All.Any(g => g.Title == "Two tabs side by side" && g.Items.Any(i => i.Keys == "F6")) && Shortcuts.All.Any(g => g.Items.Any(i => i.Keys == "Shift+Enter")),
                "the cheat sheet has them");
            Check(log, KeyBindingService.TakenBy(new KeyChord(ModifierKeys.None, Key.F6)) != null && KeyBindingService.TakenBy(new KeyChord(ModifierKeys.Control, Key.W)) != null,
                "F6 and Ctrl+W can't be given to a tab");
        }
        finally
        {
            settings.FoldedSidePanes = folded;
            await SplitReset200(vm);
        }
    }

    /// <summary>Tabs in their own windows and side by side: from one to the other, and back.</summary>
    private static async Task SplitWindows200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var tabs = Svc<TabWindowService>();
        try
        {
            var shell = vm.Shell!;
            var notes = await PageAsync<NotesViewModel>(vm, "Notes");
            await shell.OpenBesideAsync("Calendar");
            await Task.Delay(900);
            var cal = shell.SidePage as CalendarViewModel;
            Check(log, cal != null, "the Calendar beside Notes");

            // the tab beside, into its own window
            await shell.SideToWindowCommand.ExecuteAsync(null);
            await Until(() => shell.WindowOf("Calendar") is { IsLoaded: true }, 30);
            Check(log, !shell.IsSplit && shell.IsOut("Calendar") && ReferenceEquals(shell.WindowOf("Calendar")?.Page, cal) && tabs.Count == 1,
                "its bar's button: the Calendar in its own window (the same page), one tab here again");
            Check(log, DataChanges.Watching && !DataChanges.SideBySide, "writes still watched (for the window)");

            // …and back beside
            await shell.OpenBesideAsync("Calendar");
            await Task.Delay(900);
            Check(log, shell.SideItem?.Key == "Calendar" && ReferenceEquals(shell.SidePage, cal) && !shell.IsOut("Calendar") && tabs.Count == 0,
                "opened beside from its window: the window closes, the Calendar is beside (the same page)");

            // the left tab into its own window: the left shows the one before it (not the one beside)
            await shell.PopOutAsync("Notes");
            await Until(() => shell.WindowOf("Notes") is { IsLoaded: true }, 30);
            await Task.Delay(500);
            Check(log, shell.IsOut("Notes") && ReferenceEquals(shell.WindowOf("Notes")?.Page, notes) && shell.SelectedItem?.Key is { } left && left != "Notes" && left != "Calendar"
                       && shell.SideItem?.Key == "Calendar", $"Notes into its own window: the left shows {shell.SelectedItem?.Key}, the Calendar stays beside");
            await shell.DockBackAsync("Notes");
            await Task.Delay(700);
            Check(log, shell.SelectedItem?.Key == "Notes" && ReferenceEquals(shell.CurrentPage, notes) && shell.SideItem?.Key == "Calendar", "back into the main window: on the left");

            // a tab in its own window, picked to go beside
            await shell.PopOutAsync("Contacts");
            await Until(() => shell.WindowOf("Contacts") is { IsLoaded: true }, 30);
            var contacts = shell.WindowOf("Contacts")?.Page;
            await shell.OpenBesideAsync("Contacts");
            await Task.Delay(800);
            Check(log, shell.SideItem?.Key == "Contacts" && ReferenceEquals(shell.SidePage, contacts) && !shell.IsOut("Contacts") && !shell.FindNav("Calendar")!.IsBeside,
                "Contacts from its own window to beside (the Calendar goes back to the sidebar)");
            // the one beside opened (a click) while you're in a tab's own window: the main window comes forward
            shell.NavigateTo("Contacts");
            await Task.Delay(400);
            Check(log, shell.IsSideActive, "opening it gives that side the keys");
        }
        finally
        {
            await SplitReset200(vm);
        }
    }

    /// <summary>Locked: the split is remembered; unlocked: it's there again (the left keeps the keys). The start page beside.</summary>
    private static async Task SplitRestore200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var start = settings.StartPage;
        try
        {
            settings.StartPage = "Dashboard";
            await PageAsync<NotesViewModel>(vm, "Notes");
            await vm.Shell!.OpenBesideAsync("Tasks");
            await Task.Delay(800);
            await vm.LockAsync();
            await Until(() => vm.Shell == null, 30);
            Check(log, settings.SideTab == "Tasks" && !DataChanges.Watching, "locked: the tab beside is remembered (nothing watched meanwhile)");
            await Unlock200(vm);
            await Until(() => vm.Shell?.SidePage is TasksViewModel, 60);
            await Task.Delay(800);
            var shell = vm.Shell!;
            Check(log, shell.IsSplit && shell.SideItem?.Key == "Tasks" && shell.SidePage is TasksViewModel && shell.FindNav("Tasks")!.IsBeside && DataChanges.Watching,
                "unlocked: Tasks is beside again");
            Check(log, shell.SelectedItem?.Key == "Dashboard" && !shell.IsSideActive, $"the start page on the left ({shell.SelectedItem?.Key}), with the keys");
            var view = ShellView200(Application.Current.MainWindow);
            Check(log, view != null && view.TestPanes() is { MainShown: true, SideShown: true }, "both sides show");

            // the start page is the tab beside: the left shows another
            settings.StartPage = "Tasks";
            await vm.LockAsync();
            await Until(() => vm.Shell == null, 30);
            await Unlock200(vm);
            await Until(() => vm.Shell?.SidePage is TasksViewModel, 60);
            await Task.Delay(600);
            // what the unlock wrote is told now, and the page beside reads it again and is drawn before it closes: closed while
            // its rows were still being made, it logged binding errors for them (2 runs in 3 since item 8; only a test is that quick)
            // (not UntilIdle: just after unlocking, with both sides drawing, ApplicationIdle never came — the run hung)
            DataChanges.FlushNow();
            for (int i = 0; i < 2; i++)
            {
                await Until(() => vm.Shell?.SidePage is TasksViewModel { IsLoading: false }, 30);
                // what's queued above Background is done: layout, drawing, the bindings' last tries (at most 2 s)
                await Task.WhenAny(Application.Current.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background).Task,
                    Task.Delay(2000));
            }
            shell = vm.Shell!;
            Check(log, shell.SideItem?.Key == "Tasks" && shell.SelectedItem?.Key is { } left && left != "Tasks", $"the start page (Tasks) is beside: the left shows {shell.SelectedItem?.Key}");
            await shell.CloseSide();
            Check(log, settings.SideTab == "", "one tab again: not remembered any more");
            // as a person would: closing the side catches the left up (the dashboard reads again), and opening the dashboard
            // in that same instant reads it once more — rows made by the first and dropped by the second before WPF bound them
            // log binding errors (only a test can be that quick: a click waits for the binding work)
            await Task.Delay(800);
        }
        finally
        {
            settings.StartPage = start;
            await SplitReset200(vm);
        }
    }

    /// <summary>A sidebar tab dragged onto the page: “Open here” on the left, “Open beside” on the right.</summary>
    private static async Task SplitDrag200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        try
        {
            var shell = vm.Shell!;
            var view = ShellView200(window)!;
            await PageAsync<NotesViewModel>(vm, "Notes");
            Check(log, DnD.DraggingGroup == null && !view.TestPanes().ZonesShown, "no drag: no places shown");
            view.TestDragging(true);
            await Task.Delay(400);
            var here = view.TestDropHere;
            var beside = view.TestDropBeside;
            Check(log, view.TestPanes().ZonesShown && here.IsVisible && beside.IsVisible && Math.Abs(here.ActualWidth - beside.ActualWidth) < 20,
                $"a tab dragged over the page: “Open here” and “Open beside”, half and half ({here.ActualWidth:0} | {beside.ActualWidth:0})");
            DnD.SetIsDragOver(beside, true);
            await Task.Delay(300);
            Capture(window, Path.Combine(dir, "split-drop.png"));
            DnD.SetIsDragOver(beside, false);
            var contactsNav = shell.FindNav("Contacts")!;
            await shell.DropBesideCommand.ExecuteAsync(new DropEventArgs { Data = contactsNav });
            await Task.Delay(800);
            Check(log, shell.SideItem == contactsNav && shell.SelectedItem?.Key == "Notes", "let go on the right: Contacts beside");
            view.TestDragging(true);
            await Task.Delay(300);
            Check(log, Math.Abs(here.ActualWidth + 7 - view.TestPanes().Main) < 30, $"split: the places line up with the sides ({here.ActualWidth:0} ≈ {view.TestPanes().Main:0})");
            await shell.DropHereCommand.ExecuteAsync(new DropEventArgs { Data = shell.FindNav("Tasks")! });
            await Task.Delay(800);
            Check(log, shell.SelectedItem?.Key == "Tasks" && shell.SideItem == contactsNav && !shell.IsSideActive, "let go on the left: Tasks opens there");
            await shell.DropHereCommand.ExecuteAsync(new DropEventArgs { Data = contactsNav });
            await Task.Delay(800);
            Check(log, shell.SelectedItem == contactsNav && shell.SideItem?.Key == "Tasks", "the tab beside let go on the left: the sides change places");
            await shell.DropBesideCommand.ExecuteAsync(new DropEventArgs { Data = new object() });
            Check(log, shell.SideItem?.Key == "Tasks", "only a tab can be dropped there");
            view.TestDragging(false);
            await Task.Delay(200);
            Check(log, !view.TestPanes().ZonesShown, "let go: the places go");
        }
        finally
        {
            ShellView200(window)?.TestDragging(false);
            await SplitReset200(vm);
        }
    }

    /// <summary>The divider, each side's own width, a narrow window (only the side with the keys), full screen.</summary>
    private static async Task SplitLayout200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var share = settings.SideShare;
        try
        {
            var shell = vm.Shell!;
            var view = ShellView200(window)!;
            await PageAsync<NotesViewModel>(vm, "Notes");
            await shell.OpenBesideAsync("Tasks");
            await Task.Delay(900);
            var p = view.TestPanes();
            double total = p.Main + p.Side;
            view.TestDragDivider(0.35);
            await Task.Delay(500);
            p = view.TestPanes();
            Check(log, Math.Abs(settings.SideShare - 0.35) < 0.02 && Math.Abs(p.Side / (p.Main + p.Side) - 0.35) < 0.03,
                $"the divider dragged: Tasks takes {p.Side / (p.Main + p.Side):P0} ({p.Main:0} | {p.Side:0}), and that's kept ({settings.SideShare:0.00})");
            shell.SetSideShare(0.9);
            Check(log, Math.Abs(settings.SideShare - 0.75) < 0.001, "at most three quarters");
            shell.SetSideShare(0.5);
            await Task.Delay(500);
            p = view.TestPanes();
            Check(log, Math.Abs(p.Main - p.Side) < 30, $"double-click: half and half again ({p.Main:0} | {p.Side:0})");
            double sidebar = view.ActualWidth - total - 7;
            var side = view.TestSideLayout;
            Check(log, Math.Abs(side.Width - (p.Side + sidebar)) < 12 && Math.Abs(LayoutState.Current.Width - (p.Main + sidebar)) < 12 && side.IsCompact && LayoutState.Current.IsCompact,
                $"each side lays out for its own width (left {LayoutState.Current.Width:0}, beside {side.Width:0}: compact)");
            var pane = FindVisuals<Controls.SidePane>(view.TestSideHost).FirstOrDefault(x => x.IsVisible);
            Check(log, pane == null || Math.Abs(pane.PaneWidth - side.SidePanelWidth) < 0.5, $"Tasks' side panel follows it ({pane?.PaneWidth:0} px)");

            // a narrow window: only the side with the keys
            window.Width = 760;
            await Task.Delay(900);
            p = view.TestPanes();
            Check(log, shell.IsSideSqueezed && p.SideShown != p.MainShown && !p.DividerShown, $"a narrow window: one side at a time ({(p.SideShown ? "Tasks" : "Notes")})");
            shell.FocusSide(false);
            await Task.Delay(400);
            p = view.TestPanes();
            Check(log, p is { MainShown: true, SideShown: false }, "the keys on the left: Notes fills it");
            Press(window, Key.F6);
            await Task.Delay(400);
            p = view.TestPanes();
            Check(log, p is { MainShown: false, SideShown: true } && shell.IsSideActive, "F6: Tasks fills it");
            Check(log, shell.SplitTip.Contains("too narrow", StringComparison.Ordinal), $"the button says so: “{shell.SplitTip}”");
            Capture(window, Path.Combine(dir, "split-narrow.png"));
            window.Width = 1600;
            await Task.Delay(900);
            p = view.TestPanes();
            Check(log, !shell.IsSideSqueezed && p is { MainShown: true, SideShown: true, DividerShown: true }, "wide again: both sides");

            // full screen (a video): only the side it's on
            shell.FocusSide(true);
            Immersive.Set(true);
            await Task.Delay(800);
            p = view.TestPanes();
            Check(log, shell.IsImmersive && p is { MainShown: false, SideShown: true } && !view.TestSideBar.IsVisible, "full screen beside: only that side, without its bar");
            Immersive.Set(false);
            await Task.Delay(800);
            p = view.TestPanes();
            Check(log, p is { MainShown: true, SideShown: true } && view.TestSideBar.IsVisible, "full screen ends: both sides again");
        }
        finally
        {
            Immersive.Set(false);
            window.Width = 1600;
            settings.SideShare = share;
            await SplitReset200(vm);
        }
    }

    /// <summary>Pictures: light and dark, the side with the keys, the picker.</summary>
    private static async Task SplitLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            var shell = vm.Shell!;
            await PageAsync<TasksViewModel>(vm, "Tasks");
            await shell.OpenBesideAsync("Notes");
            await Task.Delay(1200);
            Capture(window, Path.Combine(dir, "split-tasks-notes-beside-active.png"));
            shell.FocusSide(false);
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "split-tasks-notes-left-active.png"));
            var bar = ShellView200(window)!.TestSideBar;
            Check(log, bar.IsVisible && bar.ActualHeight is > 30 and < 50, $"the bar beside: {bar.ActualWidth:0}×{bar.ActualHeight:0}");
            // the plan's two: Tasks beside the Calendar, Notes beside the Board
            await shell.OpenBesideAsync("Calendar");
            await Task.Delay(1200);
            Capture(window, Path.Combine(dir, "split-tasks-calendar.png"));
            var period = FindVisuals<TextBlock>(ShellView200(window)!.TestSideHost).FirstOrDefault(t => t.Name == "PeriodText" && t.IsVisible);
            Check(log, period != null && period.ActualWidth > 100 && Grid.GetRow(period) == 1, $"the Calendar's month title beside: under the buttons, {period?.ActualWidth:0} px wide (not cut short)");
            await PageAsync<NotesViewModel>(vm, "Notes");
            await shell.OpenBesideAsync("Board");
            await Task.Delay(1400);
            Capture(window, Path.Combine(dir, "split-notes-board.png"));
            Check(log, shell.SideItem?.Key == "Board" && shell.SidePage is BoardViewModel, "Notes beside the Board");
            settings.Theme = "graphite";
            await Task.Delay(900);
            shell.FocusSide(true);
            await Task.Delay(400);
            Capture(window, Path.Combine(dir, "split-dark.png"));
            await shell.CloseSide();
            shell.OpenPicker();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "split-picker-dark.png"));
            Check(log, shell.IsPicking, "pictures taken (light, dark, the picker)");
        }
        finally
        {
            settings.Theme = theme;
            await Task.Delay(500);
            await SplitReset200(vm);
        }
    }
}
#endif
