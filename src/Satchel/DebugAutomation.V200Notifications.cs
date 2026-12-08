#if DEBUG
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>
/// 2.0.0 item 4, the notification history and quiet hours: <c>--debug-v200-only Bell,Quiet</c> (= Bell, Quiet, BellKeep,
/// BellLook). Every toast is kept (the same one again adds up; your own go first when it's full); news, reminders and timers
/// count in the bell until you've seen them; a toast's own button works once, in its toast or in the bell; Open goes where it
/// says, after locking too; private lines hide with private items; quiet hours hold reminders and news (not timers, not what
/// you do) and show them when they end. Made-up names; no sound (Reminder sound is off while it runs).
/// </summary>
internal static partial class DebugAutomation
{
    private static readonly MethodInfo RaiseReminder200 = typeof(ReminderService).GetMethod("Raise", BindingFlags.NonPublic | BindingFlags.Instance)!;

    /// <summary>A reminder as the reminder service raises it (a toast, or held in quiet hours).</summary>
    private static void Remind200(string title, string message, string page, object? parameter, string? actionText = null, Func<Task>? action = null) =>
        RaiseReminder200.Invoke(Svc<ReminderService>(), [new ReminderInfo(title, message, page, parameter), actionText, action]);

    /// <summary>"HH:mm" so many minutes from now (past midnight too).</summary>
    private static string Clock200(int minutes) => DateTime.Now.AddMinutes(minutes).ToString("HH:mm", CultureInfo.InvariantCulture);

    private static ToastViewModel? ToastOf200(NotificationEntry entry) =>
        Svc<ToastService>().Toasts.LastOrDefault(t => ReferenceEquals(t.Entry, entry) && !t.IsClosing);

    private static List<NotificationEntry> Listed200() => Svc<NotificationService>().View.Cast<NotificationEntry>().ToList();

    /// <summary>An empty bell, no toasts, quiet hours off.</summary>
    private static async Task FreshBell200Async()
    {
        var n = Svc<NotificationService>();
        Svc<SettingsService>().Current.QuietHours = false;
        n.IsBellOpen = false;
        n.ClearAllCommand.Execute(null);
        foreach (var t in Svc<ToastService>().Toasts.ToList()) t.Dismiss();
        await Task.Delay(400);
    }

    private static async Task Bell200Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var n = Svc<NotificationService>();
        var toasts = Svc<ToastService>();
        var shell = vm.Shell!;
        bool sound = settings.ReminderSound;
        var privateTabs = settings.PrivateTabs;
        settings.ReminderSound = false;
        settings.ShowPrivate = false;
        // the test database's own reminders don't come in between
        Svc<ReminderService>().Stop();
        try
        {
            await PageAsync<NotesViewModel>(vm, "Notes");
            await FreshBell200Async();
            Check(log, n.Items.Count == 0 && n.IsEmpty && n.Unseen == 0 && !n.HasUnseen, "the bell starts empty");
            var bell = FindVisuals<ToggleButton>(window).FirstOrDefault(b => b.Name == "Bell");
            var badge = FindVisuals<Border>(window).FirstOrDefault(b => b.Name == "BellBadge");
            Check(log, bell is { IsVisible: true } && badge is { IsVisible: false } && bell.Content as string == Glyphs.Bell, "a bell at the top of the window, without a number");

            // ----- what you did -----
            toasts.Show("Saved “Harbour list”", ToastKind.Success);
            var saved = n.Items.FirstOrDefault();
            Check(log, saved is { Sort: NotificationSort.You, IsSeen: true, Source: "Notes", HasButton: false } && saved.Glyph == Glyphs.Notes && n.Unseen == 0,
                $"a toast about what you did is kept (from {saved?.Source}) and isn't counted");
            toasts.Show("Saved “Harbour list”", ToastKind.Success);
            toasts.Show("Saved “Harbour list”", ToastKind.Success);
            Check(log, n.Items.Count == 1 && saved is { Times: 3, HasTimes: true, TimesText: "×3" }, $"the same one again adds up ({saved?.TimesText})");

            int undone = 0;
            var del = toasts.Show("Deleted “Driftwood ideas”", ToastKind.Info, "Undo", () => undone++);
            var delEntry = n.Items[0];
            Check(log, ReferenceEquals(del.Entry, delEntry) && delEntry.ButtonText == "Undo" && n.Items.Count == 2, "a toast with a button: its line has the same button");
            del.ActCommand.Execute(null);
            Check(log, undone == 1 && !delEntry.HasButton, "Undo in the toast works, and the line's button goes (it works once)");
            delEntry.RunCommand.Execute(null);
            Check(log, undone == 1, "… so the bell can't do it again");
            int undone2 = 0;
            toasts.Show("Deleted “Lantern notes”", ToastKind.Info, "Undo", () => undone2++);
            var del2 = n.Items[0];
            foreach (var t in toasts.Toasts.Where(t => ReferenceEquals(t.Entry, del2)).ToList()) t.Dismiss(); // as if it went by itself
            await Task.Delay(300);
            Check(log, del2.HasButton && del2.ButtonText == "Undo", "a toast that went by itself: its Undo waits in the bell");
            del2.RunCommand.Execute(null);
            del2.RunCommand.Execute(null);
            Check(log, undone2 == 1 && !del2.HasButton, "… and works from there, once");

            // ----- news -----
            var day = DateTime.Today.AddDays(3);
            var news = n.Notify(NotificationSort.News, "Tide Pool: the made-up charts for Friday", "New mail · tide@example.test", page: "Calendar", parameter: day);
            var newsToast = ToastOf200(news);
            Check(log, newsToast is { HasAction: true, ActionText: "Open" } && newsToast.Title == news.Title && newsToast.Message == news.Message && n.Unseen == 1 && n.BadgeText == "1",
                $"news shows as a toast and counts in the bell ({n.BadgeText})");
            await Task.Delay(300);
            Check(log, badge is { IsVisible: true }, "the bell shows the number");
            newsToast?.Dismiss(); // went by itself
            await Task.Delay(300);
            Check(log, n.Unseen == 1 && !news.IsSeen, "a toast that went by itself stays counted (you may have missed it)");
            var mail2 = n.Notify(NotificationSort.News, "Quiet Harbour: a made-up invoice question", "New mail · tide@example.test", page: "Calendar");
            ToastOf200(mail2)?.CloseCommand.Execute(null);
            Check(log, mail2.IsSeen && n.Unseen == 1, "closing a toast with × counts as seen");

            // ----- reminders and timers -----
            Remind200("Water the made-up ferns", "Today at 18:00", "Tasks", 0);
            var fern = n.Items[0];
            var fernToast = ToastOf200(fern);
            Check(log, fern is { Sort: NotificationSort.Reminder, Page: "Tasks", ButtonText: "Open" } && fern.Title == "🔔 Water the made-up ferns" && fernToast?.Title == fern.Title
                && fern.Glyph == Glyphs.Tasks && n.Unseen == 2, $"a reminder: its toast (“{fernToast?.Title}”) and its line, counted");
            int taken = 0;
            Remind200("💊 Harbour drops", "Due now", "Health", new HealthTarget("Medication", 7), "Taken", () => { taken++; return Task.CompletedTask; });
            var drops = n.Items[0];
            var dropsToast = ToastOf200(drops);
            Check(log, dropsToast?.ActionText == "Taken" && drops.ButtonText == "Taken" && drops.Title == "💊 Harbour drops", $"a reminder with a button of its own: “{dropsToast?.ActionText}”");
            dropsToast?.ActCommand.Execute(null);
            Check(log, taken == 1 && drops.ButtonText == "Open" && drops.IsSeen, $"Taken works once; then the line opens the medicine ({drops.ButtonText})");
            int restarted = 0;
            var tea = n.Notify(NotificationSort.Alarm, "Time's up!", "⏰ Tea", page: "Clock", actionText: "Restart", action: () => restarted++);
            Check(log, ToastOf200(tea)?.ActionText == "Restart" && tea.Counts && tea.Glyph == Glyphs.Timer, "a timer rings: its toast with Restart, counted");

            // ----- the bell -----
            Check(log, n.Unseen == 3 && n.BadgeText == "3" && n.BellTooltip.Contains("3 you may have missed", StringComparison.Ordinal), $"{n.Unseen} you may have missed: “{n.BellTooltip}”");
            var panel = FindVisuals<Popup>(window).FirstOrDefault(p => p.Name == "BellPanel");
            if (bell != null) bell.IsChecked = true; // as a click
            await Task.Delay(700);
            Check(log, panel is { IsOpen: true } && n.IsBellOpen, "the bell opens its list");
            Check(log, n.Unseen == 0 && !n.HasUnseen && news.IsNew && fern.IsNew && tea.IsNew && !mail2.IsNew && !saved!.IsNew,
                "opening it: nothing is counted any more, and what was new stands out");
            await Task.Delay(300);
            Check(log, badge is { IsVisible: false }, "the number goes");
            var rows = panel?.Child is { } child ? FindVisuals<TextBlock>(child).Count(t => t.Name == "message") : 0;
            var buttons = panel?.Child is { } child2 ? FindVisuals<Button>(child2).Where(b => b.IsVisible).Select(b => b.Content as string).ToList() : [];
            Check(log, rows == n.Items.Count && rows == 8, $"every line is listed ({rows} of {n.Items.Count})");
            Check(log, buttons.Contains("Open") && buttons.Contains("Restart") && !buttons.Contains("Undo") && buttons.Contains("Clear all") && buttons.Contains("Change"),
                $"with their buttons: {string.Join(", ", buttons.Where(b => b != null).Distinct())}");
            news.RunCommand.Execute(null);
            await Until(() => shell.SelectedItem?.Key == "Calendar", 30);
            // the day is shown once the Calendar has read its days: slower when the virus scanner is slow to close files
            await Until(() => shell.GetPage<CalendarViewModel>("Calendar")?.Anchor == day, 100);
            var cal = shell.GetPage<CalendarViewModel>("Calendar");
            Check(log, !n.IsBellOpen && panel is { IsOpen: false } && shell.SelectedItem?.Key == "Calendar" && cal?.Anchor == day,
                $"Open in the bell goes where the news is about (the Calendar at {cal?.Anchor:d}) and closes the bell");
            await PageAsync<NotesViewModel>(vm, "Notes");
            news.RunCommand.Execute(null);
            await Until(() => shell.SelectedItem?.Key == "Calendar", 30);
            Check(log, shell.SelectedItem?.Key == "Calendar" && news.HasButton, "Open works again (it isn't used up)");
            tea.RunCommand.Execute(null);
            Check(log, restarted == 1 && tea.ButtonText == "Open", $"the timer's Restart from the bell, then it opens the Clock ({tea.ButtonText})");
            await PageAsync<NotesViewModel>(vm, "Notes");

            // ----- private -----
            settings.ShowPrivate = true;
            await Task.Delay(300);
            toasts.Show("Marked “Secret harbour” private", ToastKind.Success);
            var secret = n.Items[0];
            Check(log, secret.WhilePrivate && Listed200().Contains(secret), "made while private items are shown: listed");
            settings.ShowPrivate = false;
            await Task.Delay(300);
            Check(log, !Listed200().Contains(secret) && n.Items.Contains(secret), "hiding private items hides the lines made while they were shown");
            var bucket = n.Notify(NotificationSort.News, "More made-up bucket news", "Bucket list", source: "Bucket");
            settings.PrivateTabs = string.Join(",", PrivacyState.ParseTabs(privateTabs).Append("Bucket"));
            await Task.Delay(500);
            Check(log, !Listed200().Contains(bucket) && !bucket.Counts && n.Unseen == 0, "a private tab's lines hide too (and don't count)");
            settings.PrivateTabs = privateTabs;
            await Task.Delay(500);
            Check(log, Listed200().Contains(bucket) && n.Unseen == 1, "… and come back with the tab");
            settings.ShowPrivate = true;
            await Task.Delay(300);
            Check(log, Listed200().Contains(secret), "showing private items brings the others back");
            settings.ShowPrivate = false;

            // ----- full -----
            int others = n.Items.Count(e => e.Sort != NotificationSort.You);
            for (int i = 1; i <= 110; i++) toasts.Show($"Made-up step {i}", ToastKind.Info);
            await Task.Delay(300);
            Check(log, n.Items.Count == NotificationService.Keep && n.Items.Count(e => e.Sort != NotificationSort.You) == others && n.Items.Contains(fern)
                && !n.Items.Contains(saved!) && n.Items[0].Message == "Made-up step 110",
                $"full at {n.Items.Count}: your own messages go first ({others} news, reminders and timers stay)");
            foreach (var t in toasts.Toasts.ToList()) t.Dismiss();

            // ----- remove, clear -----
            fern.RemoveCommand.Execute(null);
            Check(log, !n.Items.Contains(fern) && n.Items.Count == NotificationService.Keep - 1, "× removes a line");
            n.ClearAllCommand.Execute(null);
            Check(log, n.Items.Count == 0 && n.IsEmpty && n.Unseen == 0, "Clear all empties the bell");
        }
        finally
        {
            settings.ReminderSound = sound;
            settings.PrivateTabs = privateTabs;
            settings.ShowPrivate = false;
            n.IsBellOpen = false;
            Svc<ReminderService>().Start();
        }
    }

    private static async Task Quiet200Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var n = Svc<NotificationService>();
        var toasts = Svc<ToastService>();
        bool sound = settings.ReminderSound;
        settings.ReminderSound = false;
        Svc<ReminderService>().Stop();
        try
        {
            // ----- when -----
            var s = new AppSettings { QuietHours = true, QuietFrom = "22:00", QuietTo = "07:00" };
            bool At(int h, int m) => NotificationService.IsQuietAt(s, DateTime.Today.AddHours(h).AddMinutes(m));
            Check(log, At(22, 0) && At(23, 30) && At(0, 0) && At(6, 59) && !At(7, 0) && !At(12, 0) && !At(21, 59), "22:00–07:00 goes past midnight");
            s.QuietFrom = "09:00";
            s.QuietTo = "17:30";
            Check(log, At(9, 0) && At(17, 29) && !At(17, 30) && !At(8, 59), "09:00–17:30 within a day");
            s.QuietTo = "09:00";
            Check(log, !At(9, 0) && !At(3, 0), "the same time twice is no quiet time");
            s.QuietTo = "17:30";
            s.QuietHours = false;
            Check(log, !At(12, 0), "off is off");
            Check(log, NotificationService.ParseTime("nonsense", 22) == TimeSpan.FromHours(22) && NotificationService.ParseTime("7:05", 22) == new TimeSpan(7, 5, 0)
                && NotificationService.TimeText(new TimeSpan(7, 5, 0)) == "07:05", "times read and kept as 07:05 (nonsense = the default)");

            // ----- held -----
            await PageAsync<NotesViewModel>(vm, "Notes");
            await FreshBell200Async();
            settings.QuietFrom = Clock200(-60);
            settings.QuietTo = Clock200(60);
            settings.QuietHours = true;
            await Task.Delay(300);
            var bell = FindVisuals<ToggleButton>(window).First(b => b.Name == "Bell");
            Check(log, n.IsQuietNow && n.BellGlyph == Glyphs.Moon && bell.Content as string == Glyphs.Moon && n.BellTooltip.Contains("quiet hours until", StringComparison.Ordinal),
                $"in quiet hours the bell is a moon: “{n.BellTooltip}”");
            int showing = toasts.Toasts.Count(t => !t.IsClosing);
            Remind200("Call the made-up harbour master", "In 15 min", "Calendar", DateTime.Today);
            var call = n.Items[0];
            var post = n.Notify(NotificationSort.News, "Lantern Weekly: a made-up post", "📰 Feeds", page: "Feeds", openText: "Show", durationMs: 8000);
            Check(log, call.IsHeld && post.IsHeld && ToastOf200(call) == null && ToastOf200(post) == null && toasts.Toasts.Count(t => !t.IsClosing) == showing,
                "a reminder and news wait: no toast");
            Check(log, n.Held == 2 && n.Unseen == 2 && n.HasHeld && n.HeldText.StartsWith("2 notifications wait", StringComparison.Ordinal) && call.TimeText == "Waits for quiet hours to end",
                $"the bell counts them: “{n.HeldText}”");
            var tea = n.Notify(NotificationSort.Alarm, "Time's up!", "⏰ Tea", page: "Clock", actionText: "Restart", action: () => { });
            toasts.Show("Saved “Harbour list”", ToastKind.Success);
            var saved = n.Items[0];
            Check(log, !tea.IsHeld && ToastOf200(tea) != null && !saved.IsHeld && ToastOf200(saved) != null, "a timer still rings, and what you do still shows");

            // ----- over -----
            settings.QuietTo = Clock200(-1);
            await Task.Delay(300);
            Check(log, !n.IsQuietNow && n.BellGlyph == Glyphs.Bell && !call.IsHeld && !post.IsHeld && n.Held == 0, "quiet hours are over: nothing waits");
            Check(log, ToastOf200(call)?.Title == call.Title && ToastOf200(post)?.ActionText == "Show", "… and what waited shows now, each as its own toast");
            Check(log, n.Unseen == 3, $"they're counted until seen ({n.Unseen}: the two and the timer)");

            // ----- many -----
            foreach (var t in toasts.Toasts.ToList()) t.Dismiss();
            settings.QuietTo = Clock200(60);
            await Task.Delay(300);
            var many = Enumerable.Range(1, 5).Select(i => n.Notify(NotificationSort.News, $"Made-up news {i}", "Drift Works", page: "Notes")).ToList();
            Check(log, many.All(e => e.IsHeld) && n.Held == 5, "five more wait");
            int kept = n.Items.Count;
            settings.QuietHours = false; // switched off: they come out too
            await Task.Delay(300);
            var summary = toasts.Toasts.LastOrDefault(t => !t.IsClosing && t.Title == "Quiet hours are over");
            Check(log, summary is { Message: "5 notifications came while it was quiet.", ActionText: "Show" } && many.All(e => ToastOf200(e) == null && !e.IsHeld),
                $"more than three: one toast for them all (“{summary?.Message}”)");
            summary?.ActCommand.Execute(null);
            await Until(() => n.IsBellOpen, 30);
            await Task.Delay(500);
            var panel = FindVisuals<Popup>(window).First(p => p.Name == "BellPanel");
            Check(log, n.IsBellOpen && panel.IsOpen && n.Items.Count == kept, "its Show opens the bell (that toast isn't kept itself)");
            n.IsBellOpen = false;

            // ----- seen while it was quiet -----
            settings.QuietHours = true;
            await Task.Delay(200);
            var early = n.Notify(NotificationSort.News, "Made-up news, read early", page: "Notes");
            n.IsBellOpen = true;
            await Task.Delay(300);
            n.IsBellOpen = false;
            settings.QuietHours = false;
            await Task.Delay(300);
            Check(log, !early.IsHeld && early.IsSeen && ToastOf200(early) == null, "what you saw in the bell while it was quiet doesn't pop up later");
        }
        finally
        {
            settings.QuietHours = false;
            settings.ReminderSound = sound;
            n.IsBellOpen = false;
            Svc<ReminderService>().Start();
        }
    }

    private static async Task BellKeep200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var n = Svc<NotificationService>();
        var toasts = Svc<ToastService>();
        var store = Svc<DataStore>();
        bool sound = settings.ReminderSound;
        settings.ReminderSound = false;
        try
        {
            await PageAsync<NotesViewModel>(vm, "Notes");
            await FreshBell200Async();
            var day = DateTime.Today.AddDays(5);
            toasts.Show("Deleted “Driftwood ideas”", ToastKind.Info, "Undo", () => { });
            var news = n.Notify(NotificationSort.News, "Quiet Harbour: a made-up question", "New mail · tide@example.test", page: "Calendar", parameter: day);
            Remind200("💊 Harbour drops", "Due now", "Health", new HealthTarget("Medication", 7));
            settings.QuietFrom = Clock200(-60);
            settings.QuietTo = Clock200(60);
            settings.QuietHours = true;
            await Task.Delay(200);
            var held = n.Notify(NotificationSort.News, "Made-up news that waits", page: "Notes");
            await n.FlushAsync();
            var json = await store.GetSecureAsync("notifications.history");
            Check(log, json != null && json.Contains("Quiet Harbour", StringComparison.Ordinal) && json.Contains("Satchel.Models.HealthTarget", StringComparison.Ordinal),
                "the bell is kept in the database (with the vault's encrypted values)");

            await vm.LockAsync();
            await Until(() => vm.Shell == null, 30);
            Check(log, n.Items.Count == 0 && n.Unseen == 0 && !n.IsBellOpen, "locked: none of it stays in memory");
            var lockVm = (LockViewModel)vm.CurrentView!;
            lockVm.Password = Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-password").Skip(1).First();
            await lockVm.UnlockCommand.ExecuteAsync(null);
            await Until(() => vm.Shell != null && n.Items.Any(e => e.Message == held.Message), 80);
            await Task.Delay(600);
            var back = n.Items.ToList();
            var news2 = back.FirstOrDefault(e => e.Message == news.Message);
            var drops2 = back.FirstOrDefault(e => e.Title == "💊 Harbour drops");
            var del2 = back.FirstOrDefault(e => e.Message == "Deleted “Driftwood ideas”");
            var held2 = back.FirstOrDefault(e => e.Message == held.Message);
            Check(log, news2 != null && drops2 != null && del2 != null && held2 != null && new[] { news2, drops2, held2 }.All(e => e.Counts), $"unlocked: the bell is back ({back.Count} lines, {n.Unseen} not seen)");
            Check(log, news2 is { Page: "Calendar", ButtonText: "Open" } && news2.Parameter is DateTime d && d == day && news2.Title == news.Title, "news still opens the day it's about");
            Check(log, drops2?.Parameter is HealthTarget { Section: "Medication", Id: 7 } && drops2.Sort == NotificationSort.Reminder, "a reminder still opens its medicine");
            Check(log, del2 is { HasButton: false }, "Undo doesn't outlive locking (its page is gone)");
            Check(log, held2 is { IsHeld: true } && n.Held == 1 && n.IsQuietNow, "still in quiet hours: what waited still waits");
            settings.QuietHours = false;
            await Task.Delay(300);
            Check(log, held2 != null && ToastOf200(held2) != null && !held2.IsHeld, "… and shows when they end");
            drops2?.RunCommand.Execute(null);
            await Until(() => vm.Shell!.SelectedItem?.Key == "Health", 30);
            Check(log, vm.Shell!.SelectedItem?.Key == "Health", "Open on a line from before the lock works");
            await PageAsync<NotesViewModel>(vm, "Notes");
            await FreshBell200Async();
        }
        finally
        {
            settings.QuietHours = false;
            settings.ReminderSound = sound;
        }
    }

    private static async Task BellLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var n = Svc<NotificationService>();
        var toasts = Svc<ToastService>();
        bool sound = settings.ReminderSound;
        settings.ReminderSound = false;
        try
        {
            await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 1500);
            await FreshBell200Async();
            toasts.Warning("“Harbour plan.xlsx” is in use — close it in other apps and try again");
            toasts.Show("Saved “Harbour list”", ToastKind.Success);
            toasts.Show("Saved “Harbour list”", ToastKind.Success);
            n.Notify(NotificationSort.News, "harbour-dev/alpha: v1.3 is out", "GitHub", page: "GitHub", parameter: "harbour-dev/alpha");
            n.Notify(NotificationSort.News, "Tide Pool: the made-up charts for Friday", "New mail · tide@example.test", page: "Calendar", parameter: DateTime.Today.AddDays(3));
            toasts.Show("Deleted “Driftwood ideas”", ToastKind.Info, "Undo", () => { });
            n.Notify(NotificationSort.Alarm, "Time's up!", "⏰ Tea", page: "Clock", actionText: "Restart", action: () => { });
            Remind200("Water the made-up ferns", "Today at 18:00", "Tasks", 0);
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "bell-toasts.png"));
            foreach (var t in toasts.Toasts.ToList()) t.Dismiss();
            await Task.Delay(500);
            var bell = FindVisuals<ToggleButton>(window).First(b => b.Name == "Bell");
            var panel = FindVisuals<Popup>(window).First(p => p.Name == "BellPanel");
            Capture(window, Path.Combine(dir, "bell-badge.png"));
            bell.IsChecked = true;
            await Task.Delay(900);
            CaptureWithPopup155(window, panel, Path.Combine(dir, "bell-open.png"));
            var list = (FrameworkElement)((Border)panel.Child).Child;
            Check(log, list.ActualHeight > 300 && list.ActualWidth >= 400, $"the bell's list ({list.ActualWidth:0} × {list.ActualHeight:0})");
            var at = window.PointFromScreen(list.PointToScreen(new Point(list.ActualWidth, 0)));
            var bellAt = window.PointFromScreen(bell.PointToScreen(new Point(bell.ActualWidth, bell.ActualHeight)));
            Check(log, Math.Abs(at.X - bellAt.X) < 16 && at.Y >= bellAt.Y - 2 && at.Y < bellAt.Y + 20, $"it opens under the bell, right edges together ({at.X:0},{at.Y:0} / {bellAt.X:0},{bellAt.Y:0})");
            bell.IsChecked = false;
            await Task.Delay(400);

            // quiet hours
            settings.QuietFrom = Clock200(-60);
            settings.QuietTo = Clock200(60);
            settings.QuietHours = true;
            Remind200("Call the made-up harbour master", "In 15 min", "Calendar", DateTime.Today);
            n.Notify(NotificationSort.News, "Lantern Weekly: a made-up post", "📰 Feeds", page: "Feeds", openText: "Show");
            await Task.Delay(500);
            Capture(window, Path.Combine(dir, "bell-quiet.png"));
            bell.IsChecked = true;
            await Task.Delay(900);
            CaptureWithPopup155(window, panel, Path.Combine(dir, "bell-quiet-open.png"));
            bell.IsChecked = false;
            await Task.Delay(300);
            // the held ones were seen in the bell: hold two more for the toasts after
            Remind200("Take the made-up bins out", "Tonight", "Tasks", 0);
            n.Notify(NotificationSort.News, "Drift Works: two made-up stars", "GitHub", page: "GitHub");
            settings.QuietHours = false;
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "bell-after-quiet.png"));
            foreach (var t in toasts.Toasts.ToList()) t.Dismiss();

            // Settings
            n.OpenQuietSettingsCommand.Execute(null);
            await Until(() => vm.Shell!.CurrentPage is SettingsViewModel, 30);
            var page = vm.Shell!.CurrentPage as SettingsViewModel;
            Check(log, page != null && !n.IsBellOpen, "the bell's Change opens Settings");
            settings.QuietHours = true;
            await Task.Delay(1500);
            var quietSwitch = FindVisuals<CheckBox>(window).FirstOrDefault(c => c.Name == "QuietSwitch");
            var from = FindVisuals<Controls.TimeBox>(window).FirstOrDefault(c => c.Name == "QuietFromBox");
            quietSwitch?.BringIntoView();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "bell-settings.png"));
            Check(log, quietSwitch is { IsChecked: true } && from is { IsVisible: true } && from.Time == NotificationService.ParseTime(settings.QuietFrom, 22),
                $"Settings → General: Quiet hours, from {from?.Time:hh\\:mm}");
            if (page != null) page.QuietFrom = new TimeSpan(21, 30, 0);
            if (page != null) page.QuietTo = new TimeSpan(6, 45, 0);
            Check(log, settings.QuietFrom == "21:30" && settings.QuietTo == "06:45" && n.QuietText == $"{Format.Time(DateTime.Today.AddHours(21.5))}–{Format.Time(DateTime.Today.AddHours(6.75))}",
                $"the times are kept as 21:30 and 06:45 ({n.QuietText})");
        }
        finally
        {
            settings.QuietHours = false;
            settings.QuietFrom = "22:00";
            settings.QuietTo = "07:00";
            settings.ReminderSound = sound;
            n.IsBellOpen = false;
            await FreshBell200Async();
        }
    }
}
#endif
