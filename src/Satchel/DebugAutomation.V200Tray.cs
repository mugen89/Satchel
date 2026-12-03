#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.Views;

namespace Satchel;

/// <summary>
/// 2.0.0, Satchel in the tray and quick capture: TrayKeys, Capture, CaptureLocked, TrayHide, TrayLocked, TrayLook. Nothing
/// reaches Windows (a test run only pretends to have a tray icon and keys for every app); made-up names.
/// </summary>
internal static partial class DebugAutomation
{
    private static string Password200 => Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-password").Skip(1).First();

    private static async Task Unlock200(MainWindowViewModel vm)
    {
        if (vm.CurrentView is not LockViewModel lockVm) return;
        lockVm.Password = Password200;
        await lockVm.UnlockCommand.ExecuteAsync(null);
        await Until(() => vm.Shell != null, 80);
        await Task.Delay(600);
    }

    /// <summary>The icon (pretended), its menu, quick capture's keys for every app and where they're set.</summary>
    private static async Task TrayKeys200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var tray = Svc<TrayService>();
        var keys = Svc<KeyBindingService>();
        var settings = Svc<SettingsService>().Current;
        bool keep = settings.KeepInTray;
        var standard = new KeyChord(ModifierKeys.Control | ModifierKeys.Alt, Key.Space);
        try
        {
            Check(log, TrayService.Simulated, "a test run: the tray icon and the keys are only pretended");
            Check(log, tray.CaptureKeys == standard && tray.KeysProblem == null, $"quick capture's keys work in any app from the start: {tray.CaptureKeys}");
            Check(log, !settings.KeepInTray && !tray.IconShown, "not kept in the tray until you say so: no icon");

            // keys for every app mustn't take an app's own
            var ctrlN = keys.Set(KeyBindingService.CaptureAction, new KeyChord(ModifierKeys.Control, Key.N));
            Check(log, !ctrlN.Ok && ctrlN.Message!.Contains("every app") && tray.CaptureKeys == standard, $"Ctrl+N refused: {ctrlN.Message}");
            Check(log, !keys.Set(KeyBindingService.CaptureAction, new KeyChord(ModifierKeys.None, Key.F8)).Ok, "F8 on its own refused too");
            Check(log, keys.Set(KeyBindingService.CaptureAction, new KeyChord(ModifierKeys.Alt, Key.F9)).Ok && tray.CaptureKeys == new KeyChord(ModifierKeys.Alt, Key.F9),
                "Alt+F9 is fine (an F key with Alt)");
            var mine = new KeyChord(ModifierKeys.Control | ModifierKeys.Shift, Key.J);
            var set = keys.Set(KeyBindingService.CaptureAction, mine);
            Check(log, set.Ok && tray.CaptureKeys == mine, $"Ctrl+Shift+J: {tray.CaptureKeys}");
            int opened = 0;
            void Count(string? kind, string? from) => opened++;
            tray.CaptureRequested += Count;
            try
            {
                Check(log, tray.TestKeys("Some app") && opened == 1, "pressed in another app: quick capture opens");
                keys.Set(KeyBindingService.CaptureAction, null);
                Check(log, tray.CaptureKeys == null && !tray.TestKeys() && opened == 1, "no keys: nothing to press");
            }
            finally
            {
                tray.CaptureRequested -= Count;
            }

            // keys another app has: said in Settings → Key bindings
            var page = await PageAsync<SettingsViewModel>(vm, "Settings", "Bindings");
            var busy = new KeyChord(ModifierKeys.Control | ModifierKeys.Alt, Key.K);
            TrayService.TakenElsewhere = busy;
            try
            {
                keys.Set(KeyBindingService.CaptureAction, busy);
                Check(log, tray.CaptureKeys == null && tray.KeysProblem?.Contains("Another app") == true, $"another app has Ctrl+Alt+K: {tray.KeysProblem}");
                Check(log, page.CaptureKey.IsError && page.CaptureKey.Message == tray.KeysProblem, "…and Settings says so on quick capture's row");
            }
            finally
            {
                TrayService.TakenElsewhere = null;
            }
            keys.Set(KeyBindingService.CaptureAction, standard);
            Check(log, tray.CaptureKeys == standard && tray.KeysProblem == null && !page.CaptureKey.IsError && page.CaptureKey.Keys == "Ctrl+Alt+Space",
                "back to Ctrl+Alt+Space: the row is fine again");
            Check(log, !settings.KeyBindings.ContainsKey(KeyBindingService.CaptureAction), "(the default isn't stored)");
            page.ClearKeyCommand.Execute(page.CaptureKey);
            Check(log, tray.CaptureKeys == null && page.CaptureKey.Message?.Contains("Ctrl+K") == true, $"cleared in Settings: {page.CaptureKey.Message}");
            keys.Set(KeyBindingService.CaptureAction, standard);
            Check(log, page.TrayText.Replace("\u2060", "").Contains("Ctrl+Alt+Space") && page.TrayText.Contains("Ctrl\u2060+\u2060Alt"), $"General → Keep Satchel in the tray says the keys: {page.TrayText}");

            // the keys inside Satchel (when Windows didn't give them to Satchel for every app)
            CaptureWindow.StayOpen = true;
            var capture = Svc<CaptureService>();
            Check(log, vm.Shell!.TryRunKeyBinding(standard) && capture.Window != null, "Ctrl+Alt+Space in Satchel: quick capture");
            capture.Window?.Close();
            await Until(() => capture.Window == null, 20);

            // the icon, its tooltip and its menu
            settings.KeepInTray = true;
            await Until(() => tray.IconShown, 20);
            Check(log, tray.IconShown && tray.Tip == "Satchel", $"kept in the tray: the icon is there ({tray.Tip})");
            var words = tray.TestMenuWords().Where(w => !w.Contains("music")).ToList();
            Check(log, words.SequenceEqual(["Open Satchel", "Quick note…", "Quick task…", "Lock", "Quit Satchel"]), $"its menu: {string.Join(" · ", words)}");
            Check(log, tray.TestMenu("Quick task…") && capture.Window?.Vm.IsTask == true, "Quick task… opens quick capture for a task");
            Check(log, tray.TestMenu("Quick note…") && capture.Window?.Vm.IsTask == false, "…Quick note… switches it to a note (the same window)");
            capture.Window?.Close();
            await Until(() => capture.Window == null, 20);
            settings.KeepInTray = false;
            await Until(() => !tray.IconShown, 20);
            Check(log, !tray.IconShown, "switched off: the icon goes");

            // search and the cheat sheet
            var palette = ActivatorUtilities.CreateInstance<CommandPaletteViewModel>(App.Services, vm.Shell!, vm);
            palette.Query = "quick capture";
            await Task.Delay(1200);
            Check(log, palette.Results.FirstOrDefault(r => r.Title == "Quick capture") is { Subtitle: "Ctrl+Alt+Space" }, "search: Quick capture, with its keys");
            palette.Query = "quit";
            await Task.Delay(1200);
            Check(log, palette.Results.Any(r => r.Title == "Quit Satchel"), "search: Quit Satchel");
            var line = Shortcuts.All.SelectMany(g => g.Items).FirstOrDefault(i => i.Action.StartsWith("Quick capture"));
            Check(log, line?.Keys == "Ctrl+Alt+Space", $"the cheat sheet: {line?.Keys} — {line?.Action}");
            Check(log, KeyBindingService.TakenBy(standard) == null, "Ctrl+Alt+Space isn't one of Satchel's fixed keys");
        }
        finally
        {
            CaptureWindow.StayOpen = false;
            settings.KeepInTray = keep;
            keys.Set(KeyBindingService.CaptureAction, standard);
            foreach (var w in Application.Current.Windows.OfType<CaptureWindow>().ToList()) w.Close();
        }
        await PageAsync<DashboardViewModel>(vm, "Dashboard");
    }

    /// <summary>Quick capture while Satchel is unlocked: notes and tasks, their words, the window, and the tabs showing them.</summary>
    private static async Task Capture200Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var capture = Svc<CaptureService>();
        var store = Svc<DataStore>();
        var settings = Svc<SettingsService>().Current;
        var kind = settings.CaptureKind;
        CaptureWindow.StayOpen = true;
        var made = new List<object>();
        try
        {
            // how a task line is read (as Tasks' quick add)
            var preview = CaptureService.Preview("Call the garage fri 9:00 !high", []);
            Check(log, preview.Contains("📅") && preview.Contains("9:00") && preview.Contains("⚑ High"), $"a task's words: {preview}");
            Check(log, CaptureService.Preview("Water the plants every monday", []).Contains("🔁"), "…\"every monday\" repeats");
            Check(log, CaptureService.Preview("", []) == "", "…nothing typed: nothing shown");

            // a note: the first line is its title
            var note = await capture.SaveAsync(false, "Garden ideas\nRaised beds by the fence\nMint in a pot", "Notepad — garden.txt");
            var saved = await store.FindAsync<Note>(note.Id);
            if (saved != null) made.Add(saved);
            Check(log, note.Message == "Saved to Notes" && saved?.Title == "Garden ideas" && saved.Tags == "quick", $"a note: {saved?.Title} [{saved?.Tags}] — {note.Message}");
            Check(log, saved?.Content.Contains("Raised beds by the fence\nMint in a pot") == true && saved.Content.EndsWith("From: Notepad — garden.txt"),
                "…the other lines are its text, and where it came from at the end");
            var longLine = "A very long first line about the plans for the allotment next spring and the new shed";
            var longNote = await capture.SaveAsync(false, longLine, null);
            var savedLong = await store.FindAsync<Note>(longNote.Id);
            if (savedLong != null) made.Add(savedLong);
            Check(log, savedLong?.Title.EndsWith("…") == true && savedLong.Title.Length <= 61 && savedLong.Content == longLine, $"a long first line: \"{savedLong?.Title}\", all of it in the text");

            // a task: the first line as Tasks reads it
            var home = new TaskList { Name = "Cottage", SortOrder = 99 };
            await store.AddAsync(home);
            made.Add(home);
            var task = await capture.SaveAsync(true, "Call the garage tomorrow 9:00 !high #cottage\nAsk about the brakes", "Mail — Garage");
            var savedTask = await store.FindAsync<TaskItem>(task.Id);
            if (savedTask != null) made.Add(savedTask);
            Check(log, savedTask?.Title == "Call the garage" && savedTask.ListId == home.Id && savedTask.Priority == TaskPriority.High
                && savedTask.DueDate == DateTime.Today.AddDays(1).AddHours(9) && savedTask.DueHasTime,
                $"a task: {savedTask?.Title} · list {savedTask?.ListId} · {savedTask?.Priority} · {savedTask?.DueDate:g}");
            Check(log, savedTask?.Notes == "Ask about the brakes\n\nFrom: Mail — Garage", $"…its notes: {savedTask?.Notes.Replace("\n", "⏎")}");
            Check(log, task.Message.StartsWith("Added to Cottage · due"), $"…said: {task.Message}");
            var repeat = await capture.SaveAsync(true, "Water the plants every monday", null);
            var savedRepeat = await store.FindAsync<TaskItem>(repeat.Id);
            if (savedRepeat != null) made.Add(savedRepeat);
            Check(log, savedRepeat?.Repeat == "weekly" && savedRepeat.DueDate?.DayOfWeek == DayOfWeek.Monday && savedRepeat.ListId == null,
                $"\"every monday\": {savedRepeat?.Repeat}, first on {savedRepeat?.DueDate:ddd d MMM}, in the Inbox");
            Check(log, repeat.Message.StartsWith("Added to Inbox"), $"…said: {repeat.Message}");

            // the window: a task, from another app
            capture.Open("task", "Browser — Bus times");
            var win = capture.Window;
            var cvm = win?.Vm;
            Check(log, win != null && cvm != null && cvm.IsTask && cvm.HasFrom && !cvm.AddFrom && cvm.FromText == "From “Browser — Bus times”",
                $"opened for a task, from another app: {cvm?.FromText}");
            await Until(() => win!.IsLoaded, 20);
            Check(log, win!.Topmost && !win.ShowInTaskbar, "on top, and not on the taskbar");
            var work = SystemParameters.WorkArea;
            Check(log, win.Left >= work.Left - 1 && win.Left + win.ActualWidth <= work.Right + 1 && win.Top >= work.Top - 1, $"on the screen ({win.Left:0},{win.Top:0})");
            cvm!.Text = "";
            await cvm.Save();
            Check(log, cvm.Error == "Type the task first." && capture.Window != null, $"nothing typed: {cvm.Error}");
            cvm.Text = "Buy stamps tomorrow";
            Check(log, cvm.Error == null && cvm.HasPreview && cvm.Preview.Contains("📅"), $"typing: {cvm.Preview}");
            cvm.ToggleFromCommand.Execute(null);
            Check(log, cvm.AddFrom, "the \"from\" chip: added");

            // Tasks open on the page: the task shows there at once
            var tasksPage = await PageAsync<TasksViewModel>(vm, "Tasks", "all");
            bool Shows(string title) => vm.Shell?.GetPage<TasksViewModel>("Tasks") is { } p && p.Groups.SelectMany(g => g.Items).Any(t => t.Title == title);
            Check(log, !Shows("Buy stamps"), "(not on the Tasks page yet)");
            // Enter in the box saves
            var source = PresentationSource.FromVisual(win.Input);
            win.Input.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source!, 0, Key.Return) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            await Until(() => cvm.IsDone, 30);
            Check(log, cvm.IsDone && cvm.Done!.StartsWith("Added to Inbox · due"), $"Enter adds it: {cvm.Done}");
            await Until(() => capture.Window == null, 40);
            Check(log, capture.Window == null, "…and the window closes a moment later");
            Check(log, settings.CaptureKind == "task", "the kind used last is kept (the keys open a task next time)");
            var stamps = (await store.ListAsync<TaskItem>(q => q.Where(t => t.DueDate != null))).FirstOrDefault(t => t.Title == "Buy stamps");
            if (stamps != null) made.Add(stamps);
            Check(log, stamps?.Notes == "From: Browser — Bus times" && stamps.DueDate == DateTime.Today.AddDays(1), $"saved, with where it came from: {stamps?.Notes}");
            await Until(() => Shows("Buy stamps"), 40);
            Check(log, Shows("Buy stamps"), "the Tasks page on screen shows it");
            Check(log, ReferenceEquals(vm.Shell!.GetPage<TasksViewModel>("Tasks"), tasksPage) && tasksPage.SelectedFilter == tasksPage.AllFilter, "…read again in place (All tasks still chosen)");

            // a note while the Notes page is kept for later: it's there when it's shown
            await PageAsync<NotesViewModel>(vm, "Notes");
            await PageAsync<DashboardViewModel>(vm, "Dashboard");
            capture.Open("note");
            cvm = capture.Window!.Vm;
            Check(log, !cvm.IsTask && !cvm.HasFrom && cvm.Hint.StartsWith("Enter saves"), "a note this time (no other app): Enter saves, Shift+Enter a new line");
            cvm.Text = "Library books due Friday";
            await cvm.Save();
            await Until(() => capture.Window == null, 40);
            var library = (await store.ListAsync<Note>(q => q.Where(n => !n.IsTrashed))).FirstOrDefault(n => n.Tags == "quick" && n.Title == "Library books due Friday");
            if (library != null) made.Add(library);
            Check(log, library != null, "saved to Notes");
            var notes = await PageAsync<NotesViewModel>(vm, "Notes");
            await Until(() => vm.Shell?.GetPage<NotesViewModel>("Notes") is { } n && n.PinnedNotes.Concat(n.OtherNotes).Any(x => x.Title == "Library books due Friday"), 40);
            Check(log, vm.Shell?.GetPage<NotesViewModel>("Notes") is { } np && np.PinnedNotes.Concat(np.OtherNotes).Any(x => x.Title == "Library books due Friday"),
                "the Notes page kept for later shows it as it's opened");

            // what you typed waits for next time (Esc, or a click elsewhere)
            capture.Open("note");
            win = capture.Window!;
            win.Vm.Text = "Half a thought";
            await Until(() => win.IsLoaded, 20);
            var esc = PresentationSource.FromVisual(win.Input);
            win.Input.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, esc!, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
            await Until(() => capture.Window == null, 20);
            Check(log, capture.Window == null && capture.Draft?.Text == "Half a thought", "Esc closes it — what was typed is kept");
            capture.Open();
            Check(log, capture.Window?.Vm.Text == "Half a thought" && capture.Draft == null, "…and it's there next time");
            capture.Window?.Vm.SetKindCommand.Execute("task");
            Check(log, capture.Window?.Vm.IsTask == true && settings.CaptureKind == "task", "Note / Task switch");
            capture.Window!.Vm.SetKindCommand.Execute("note");
            win = capture.Window!;
            CaptureWindow.StayOpen = false;
            win.Activate();
            await Task.Delay(400);
            // (on the hidden desktop another window can't be made to take the keyboard: the window is told so)
            if (!window.Activate()) win.TestDeactivated();
            await Until(() => capture.Window == null, 30);
            Check(log, capture.Window == null && capture.Draft?.Text == "Half a thought", "a click elsewhere closes it too (what was typed waits)");
            CaptureWindow.StayOpen = true;
            capture.Window?.Close();
            await Until(() => capture.Window == null, 20);
            capture.Draft = null;
        }
        finally
        {
            CaptureWindow.StayOpen = false;
            settings.CaptureKind = kind;
            foreach (var w in Application.Current.Windows.OfType<CaptureWindow>().ToList()) w.Close();
            capture.Draft = null;
            foreach (var o in made)
            {
                switch (o)
                {
                    case Note n: await store.DeleteAsync(n); break;
                    case TaskItem t: await store.DeleteAsync(t); break;
                    case TaskList l: await store.DeleteAsync(l); break;
                }
            }
        }
        await PageAsync<DashboardViewModel>(vm, "Dashboard");
        if (vm.Shell != null)
        {
            await vm.Shell.ForgetPageAsync("Tasks");
            await vm.Shell.ForgetPageAsync("Notes");
        }
    }

    /// <summary>Quick capture while Satchel is locked: the password saves it, and Satchel stays locked.</summary>
    private static async Task CaptureLocked200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var capture = Svc<CaptureService>();
        var session = Svc<SessionService>();
        var store = Svc<DataStore>();
        CaptureWindow.StayOpen = true;
        try
        {
            // what was typed doesn't outlive a lock
            capture.Open("note");
            capture.Window!.Vm.Text = "Not for after the lock";
            capture.Window.Close();
            await Until(() => capture.Window == null, 20);
            Check(log, capture.Draft != null, "(typed and closed: kept for next time)");
            await vm.LockAsync();
            await Until(() => vm.CurrentView is LockViewModel, 40);
            Check(log, capture.Draft == null && !session.IsSessionActive, "locked: what was typed is gone");

            capture.Open("note");
            var cvm = capture.Window!.Vm;
            Check(log, cvm.IsLocked && cvm.AsksPassword && !cvm.NeedsSetUp, "locked: it asks for the password");
            cvm.Text = "Idea from the train\nA folding bike rack";
            await cvm.Save();
            Check(log, !cvm.IsDone && cvm.Error == null && capture.Window != null, "Enter without the password: nothing yet (the password box gets the keyboard)");
            cvm.Password = "not-the-password";
            await cvm.Save();
            Check(log, !cvm.IsDone && cvm.Error == "Incorrect password. Try again." && cvm.Password == "" && !Security.Crypto.IsUnlocked, $"a wrong password: {cvm.Error}");
            cvm.Password = Password200;
            await cvm.Save();
            Check(log, cvm.Done == "Saved to Notes", $"the right one: {cvm.Done}");
            Check(log, !Security.Crypto.IsUnlocked && !session.IsSessionActive && vm.CurrentView is LockViewModel, "…and Satchel is still locked");
            await Until(() => capture.Window == null, 40);

            capture.Open("task");
            cvm = capture.Window!.Vm;
            cvm.Text = "Return the drill saturday #nolist";
            Check(log, cvm.HasPreview && !cvm.Preview.Contains("☰"), $"a task while locked: lists aren't known (their names are encrypted): {cvm.Preview}");
            cvm.Password = Password200;
            await cvm.Save();
            Check(log, cvm.Done?.StartsWith("Added to Inbox · due") == true && !Security.Crypto.IsUnlocked, $"…added: {cvm.Done}");
            await Until(() => capture.Window == null, 40);

            await Unlock200(vm);
            var note = (await store.ListAsync<Note>(q => q.Where(n => !n.IsTrashed))).FirstOrDefault(n => n.Tags == "quick" && n.Title == "Idea from the train");
            Check(log, note?.Content == "A folding bike rack", $"unlocked: the note reads fine ({note?.Title} — {note?.Content})");
            var drill = (await store.ListAsync<TaskItem>(q => q.Where(t => t.DueDate != null))).FirstOrDefault(t => t.Title.StartsWith("Return the drill"));
            Check(log, drill != null && drill.DueDate?.DayOfWeek == DayOfWeek.Saturday && drill.Tags == "nolist", $"…and the task ({drill?.Title}, {drill?.DueDate:ddd}, #{drill?.Tags})");
            if (note != null) await store.DeleteAsync(note);
            if (drill != null) await store.DeleteAsync(drill);
        }
        finally
        {
            CaptureWindow.StayOpen = false;
            foreach (var w in Application.Current.Windows.OfType<CaptureWindow>().ToList()) w.Close();
            capture.Draft = null;
            await Unlock200(vm);
        }
        await PageAsync<DashboardViewModel>(vm, "Dashboard");
    }

    /// <summary>Closing the window with Satchel kept in the tray: it hides (the tabs' windows too), toasts go by the clock, a click brings it back.</summary>
    private static async Task TrayHide200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var tray = Svc<TrayService>();
        var tabs = Svc<TabWindowService>();
        var toasts = Svc<ToastService>();
        var notifications = Svc<NotificationService>();
        var settings = Svc<SettingsService>().Current;
        bool keep = settings.KeepInTray, sound = settings.ReminderSound, quiet = settings.QuietHours, lockMin = settings.LockOnMinimize;
        settings.ReminderSound = false;
        settings.QuietHours = false;
        try
        {
            // not kept in the tray: Satchel closes as always (checked without closing: the setting decides)
            Check(log, !settings.KeepInTray && !WindowPlaces.MainHidden, "(not kept in the tray at first)");
            settings.KeepInTray = true;
            await Until(() => tray.IconShown, 20);
            await vm.Shell!.PopOutAsync("Calendar");
            await Until(() => tabs.Count == 1, 30);
            var calendar = tabs.WindowOf("Calendar");
            Check(log, calendar?.IsVisible == true, "(the Calendar in its own window)");
            toasts.Toasts.Clear();

            window.Close();
            await Until(() => WindowPlaces.MainHidden && !window.IsVisible, 40);
            Check(log, WindowPlaces.MainHidden && !window.IsVisible && Application.Current.MainWindow == window, "closed: the window hides, Satchel keeps running");
            Check(log, calendar?.IsVisible == false && tabs.Count == 1 && tabs.HiddenCount == 1, "…the tab in its own window goes with it (still open)");
            Check(log, vm.IsUnlocked, "…still unlocked (Lock when minimized is off)");
            await Until(() => CornerToastWindow.Shown != null, 20);
            var notice = toasts.Toasts.FirstOrDefault(t => t.Title == "In the tray");
            Check(log, notice != null && ReferenceEquals(notice.Place, WindowPlaces.Corner) && settings.TrayNoticeShown, $"said once where Satchel is now: {notice?.Message}");
            Check(log, CornerToastWindow.Shown?.Items.Contains(notice!) == true && CornerToastWindow.Shown.Topmost && !CornerToastWindow.Shown.ShowActivated,
                "…by the clock, on top, without taking the keyboard");
            Check(log, !notifications.Items.Any(e => e.Message == notice?.Message), "…and not kept in the bell");

            // a reminder while it's in the tray: by the clock; Open brings Satchel back on that tab
            var entry = notifications.Notify(NotificationSort.Reminder, "Water the tomatoes", "🔔 Greenhouse", page: "Tasks", durationMs: 15000);
            var reminder = toasts.Toasts.LastOrDefault(t => t.Message == "Water the tomatoes");
            Check(log, reminder != null && ReferenceEquals(reminder.Place, WindowPlaces.Corner) && CornerToastWindow.Shown?.Items.Contains(reminder) == true,
                "a reminder: by the clock");
            await Task.Delay(700);
            if (CornerToastWindow.Shown is { } corner)
            {
                Capture(corner, Path.Combine(dir, "tray-corner.png"));
                var work = SystemParameters.WorkArea;
                Check(log, Math.Abs(corner.Left + corner.ActualWidth - work.Right) < 2 && Math.Abs(corner.Top + corner.ActualHeight - work.Bottom) < 2,
                    $"…in the bottom-right corner ({corner.Left:0},{corner.Top:0} {corner.ActualWidth:0}×{corner.ActualHeight:0} of {work.Right:0}×{work.Bottom:0})");
            }
            reminder?.ActCommand.Execute(null);
            await Until(() => window.IsVisible && vm.Shell?.SelectedItem?.Key == "Tasks", 40);
            Check(log, window.IsVisible && !WindowPlaces.MainHidden && vm.Shell?.SelectedItem?.Key == "Tasks", "Open: Satchel is back, on Tasks");
            await Until(() => calendar?.IsVisible == true, 20);
            Check(log, calendar?.IsVisible == true && tabs.HiddenCount == 0, "…and so is the Calendar's window");
            await Until(() => CornerToastWindow.Shown == null, 30);
            Check(log, CornerToastWindow.Shown == null && !toasts.Toasts.Any(t => ReferenceEquals(t.Place, WindowPlaces.Corner) && !t.IsClosing),
                "…the toasts by the clock go");
            Check(log, notifications.Items.Contains(entry), "(the reminder stays in the bell)");

            // the tray icon's click
            window.Close();
            await Until(() => WindowPlaces.MainHidden, 40);
            Check(log, !toasts.Toasts.Any(t => t.Title == "In the tray" && !t.IsClosing), "closed again: the note about the tray isn't said twice");
            tray.TestClick();
            await Until(() => window.IsVisible, 30);
            Check(log, window.IsVisible && !WindowPlaces.MainHidden, "a click on the icon brings it back");

            // Lock when minimized: closing to the tray locks too
            settings.LockOnMinimize = true;
            window.Close();
            await Until(() => WindowPlaces.MainHidden && !vm.IsUnlocked, 60);
            Check(log, WindowPlaces.MainHidden && !vm.IsUnlocked && tabs.Count == 0, "with Lock when minimized: it locks as it goes to the tray (the tab's window closes)");
            Check(log, tray.Tip == "Satchel · locked" && !tray.TestMenuWords().Contains("Lock"), $"the icon says so ({tray.Tip}); no Lock in its menu");
            tray.TestMenu("Open Satchel");
            await Until(() => window.IsVisible, 30);
            Check(log, window.IsVisible && vm.CurrentView is LockViewModel, "Open Satchel: the sign-in screen");
            settings.LockOnMinimize = lockMin;
            await Unlock200(vm);
            await Until(() => tabs.Count == 1, 40);
            Check(log, tabs.Count == 1 && tabs.WindowOf("Calendar")?.IsVisible == true, "unlocked: the Calendar's window opens again");
            Check(log, tray.Tip == "Satchel", "(the icon: unlocked)");
        }
        finally
        {
            settings.LockOnMinimize = lockMin;
            if (!window.IsVisible) TabWindowService.ShowMain();
            await Until(() => window.IsVisible, 20);
            if (vm.CurrentView is LockViewModel) await Unlock200(vm);
            if (vm.Shell is { } shell)
                foreach (var key in tabs.Windows.Select(w => w.TabKey).ToList()) await shell.DockBackAsync(key, show: false);
            settings.KeepInTray = keep;
            settings.ReminderSound = sound;
            settings.QuietHours = quiet;
            toasts.Toasts.Clear();
        }
        await PageAsync<DashboardViewModel>(vm, "Dashboard");
    }

    /// <summary>Reminders while Satchel is locked: when, not what — only times are read.</summary>
    private static async Task TrayLocked200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var reminders = Svc<ReminderService>();
        var toasts = Svc<ToastService>();
        var notifications = Svc<NotificationService>();
        var settings = Svc<SettingsService>().Current;
        bool sound = settings.ReminderSound, quiet = settings.QuietHours;
        var (quietFrom, quietTo) = (settings.QuietFrom, settings.QuietTo);
        settings.ReminderSound = false;
        settings.QuietHours = false;
        // a minute from now, so everything falls due after the lock
        var b = DateTime.Now.AddMinutes(1);
        b = b.AddTicks(-(b.Ticks % TimeSpan.TicksPerSecond));
        var task = new TaskItem { Title = "Ring the plumber", ReminderAt = b.AddMinutes(2) };
        var ev = new CalendarEvent { Title = "Swimming lesson", Start = b.AddMinutes(15), End = b.AddMinutes(75), ReminderMinutes = 10 };
        var dose = b.AddMinutes(3);
        var med = new Medication { Name = "Vitamin D", Times = dose.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), Days = 127, Remind = true, IsActive = true };
        var visit = new HealthVisit { Title = "Dentist check-up", Date = b.AddMinutes(70), HasTime = true, RemindMinutes = 60 };
        await store.AddAsync(task);
        await store.AddAsync(ev);
        await store.AddAsync(med);
        await store.AddAsync(visit);
        var doseAt = dose.Date + Medication.ParseTimes(med.Times)[0];
        try
        {
            await vm.LockAsync();
            await Until(() => vm.CurrentView is LockViewModel, 40);
            // the half-minute check isn't left to chance here: the test says when "now" is
            reminders.LockedTimerOn = false;
            Check(log, !Security.Crypto.IsUnlocked, "(locked)");
            var times = await reminders.DueTimesAsync(b.AddHours(-1), b.AddHours(26));
            Check(log, times.Contains(b.AddMinutes(2)) && times.Contains(b.AddMinutes(5)) && times.Contains(doseAt) && times.Contains(b.AddMinutes(10)),
                $"locked, the times are read (the task, the dose, the event, the visit): {string.Join(", ", times.Where(t => t >= b && t <= b.AddMinutes(11)).Select(t => t.ToString("HH:mm:ss")))}");
            Check(log, await reminders.CheckLockedAsync(b) == 0, "nothing due yet: nothing said");
            toasts.Toasts.Clear();
            int n = await reminders.CheckLockedAsync(b.AddMinutes(3).AddSeconds(5));
            var said = toasts.Toasts.LastOrDefault(t => t.ActionText == "Unlock");
            Check(log, n >= 2 && said?.Message == $"{n} reminders are due — unlock Satchel to see them." && said.Title == "🔔 Reminder", $"the task and the dose: {said?.Message}");
            Check(log, said?.Message.Contains("plumber") == false && said.Message.Contains("Vitamin") == false, "…what they are isn't said");
            Check(log, !notifications.Items.Any(e => e.Message.Contains("unlock Satchel to see")), "…nor kept in the bell");
            Check(log, await reminders.CheckLockedAsync(b.AddMinutes(4)) == 0, "said once");
            toasts.Toasts.Clear();
            Check(log, await reminders.CheckLockedAsync(b.AddMinutes(5).AddSeconds(5)) == 1
                && toasts.Toasts.LastOrDefault()?.Message == $"A reminder is due at {Format.Time(b.AddMinutes(5))} — unlock Satchel to see it.",
                $"the event's: {toasts.Toasts.LastOrDefault()?.Message}");
            // quiet hours: nothing pops up
            settings.QuietHours = true;
            settings.QuietFrom = b.AddMinutes(-30).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            settings.QuietTo = b.AddMinutes(60).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            toasts.Toasts.Clear();
            await reminders.CheckLockedAsync(b.AddMinutes(10).AddSeconds(5));
            Check(log, !toasts.Toasts.Any(t => t.ActionText == "Unlock"), "in quiet hours: the visit's isn't said");
            settings.QuietHours = false;
            Check(log, await reminders.CheckLockedAsync(b.AddMinutes(11)) == 0, "…nor later");
            // a reminder long past isn't said any more
            Check(log, await reminders.CheckLockedAsync(b.AddMinutes(80)) == 0, "(long past: nothing)");
            toasts.Toasts.Clear();
        }
        finally
        {
            settings.ReminderSound = sound;
            settings.QuietHours = quiet;
            (settings.QuietFrom, settings.QuietTo) = (quietFrom, quietTo);
            await Unlock200(vm);
            await store.DeleteAsync(task);
            await store.DeleteAsync(ev);
            await store.DeleteAsync(med);
            await store.DeleteAsync(visit);
            toasts.Toasts.Clear();
        }
        Check(log, !reminders.LockedTimerOn, "unlocked: the locked check stops");
        await PageAsync<DashboardViewModel>(vm, "Dashboard");
    }

    /// <summary>Pictures: quick capture (a note, a task, locked) and the tray's row in Settings, light and dark.</summary>
    private static async Task TrayLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var capture = Svc<CaptureService>();
        var settings = Svc<SettingsService>().Current;
        var kind = settings.CaptureKind;
        CaptureWindow.StayOpen = true;
        async Task Shot(string kindOf, string text, string? from, string name, string? password = null)
        {
            capture.Open(kindOf, from);
            var w = capture.Window!;
            w.Vm.Text = text;
            if (from != null) w.Vm.AddFrom = true;
            if (password != null) w.Vm.Password = password;
            await Task.Delay(700);
            Capture(w, Path.Combine(dir, name + ".png"));
            Check(log, w.ActualHeight is > 150 and < 420 && w.ActualWidth is > 500 and < 700, $"{name}: {w.ActualWidth:0}×{w.ActualHeight:0}");
            w.Close();
            await Until(() => capture.Window == null, 20);
            capture.Draft = null;
        }
        try
        {
            await Shot("note", "Garden ideas\nRaised beds by the fence, mint in a pot", "Notepad — garden.txt", "tray-capture-note");
            await Shot("task", "Call the garage fri 9:00 !high", null, "tray-capture-task");
            var page = await PageAsync<SettingsViewModel>(vm, "Settings", "General");
            await Task.Delay(900);
            var row = FindVisuals<System.Windows.Controls.CheckBox>(window).FirstOrDefault(c => c.Name == "TraySwitch" && c.IsVisible);
            row?.BringIntoView();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "tray-settings.png"));
            Check(log, row != null && page.TrayText.Length > 0, "Settings → General: Keep Satchel in the tray");
            vm.Shell!.NavigateTo("Settings", "Bindings");
            await Task.Delay(1200);
            Capture(window, Path.Combine(dir, "tray-keys.png"));

            var theme = settings.Theme;
            settings.Theme = "graphite";
            await Task.Delay(1500);
            try
            {
                await Shot("note", "Garden ideas\nRaised beds by the fence, mint in a pot", "Notepad — garden.txt", "tray-capture-note-dark");
                await Shot("task", "Call the garage fri 9:00 !high", null, "tray-capture-task-dark");
                await vm.LockAsync();
                await Until(() => vm.CurrentView is LockViewModel, 40);
                await Shot("note", "Idea from the train", null, "tray-capture-locked-dark", "secret");
                await Unlock200(vm);
            }
            finally
            {
                settings.Theme = theme;
                await Task.Delay(800);
            }
        }
        finally
        {
            CaptureWindow.StayOpen = false;
            settings.CaptureKind = kind;
            foreach (var w in Application.Current.Windows.OfType<CaptureWindow>().ToList()) w.Close();
            capture.Draft = null;
            if (vm.CurrentView is LockViewModel) await Unlock200(vm);
        }
        await PageAsync<DashboardViewModel>(vm, "Dashboard");
    }
}
#endif
