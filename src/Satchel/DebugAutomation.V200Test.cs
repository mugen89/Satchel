#if DEBUG
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 2.0.0 checks, a part per feature: <c>--debug-v200-test &lt;dir&gt;</c> (<c>--debug-v200-only Move,Accounts,Page,Widget,Look</c>).
/// Several GitHub accounts: 1.5.19's one account moved into the list; two accounts, each read with its own token from a made-up
/// GitHub; one or all of them shown; pins, notes, checks, news, hourly limits and disconnecting, each per account; the
/// dashboard's widget. Invoicing (DebugAutomation.V200Invoices.cs): Words, Ids, Sums, Invoices, InvoiceLook. Any tab in its own
/// window (DebugAutomation.V200TabWindows.cs): TabWindows, TabLock, TabMusic. Notification history and quiet hours
/// (DebugAutomation.V200Notifications.cs): Bell, Quiet, BellKeep, BellLook. Home &amp; car (DebugAutomation.V200Home.cs):
/// HomeSums, HomeStore, HomePrivacy, HomeReminders, HomeCalendar, HomeSearch, HomePage, HomeLook. Meals
/// (DebugAutomation.V200Meals.cs): MealMath, MealStore, MealPrivacy, MealCalendar, MealPage, MealBasket, MealLook. Tray and quick
/// capture (DebugAutomation.V200Tray.cs): TrayKeys, Capture, CaptureLocked, TrayHide, TrayLocked, TrayLook. Two tabs side by
/// side (DebugAutomation.V200Split.cs): SplitOpen, SplitInStep, SplitKeys, SplitWindows, SplitRestore, SplitDrag, SplitLayout,
/// SplitLook. Pin anything to the sidebar (DebugAutomation.V200Pins.cs): PinOpen, PinKinds, PinLive, PinOrder, PinLock, PinLook. One
/// bin for everything (DebugAutomation.V200Bin.cs): BinCapture, BinUndo, BinPrivacy, BinPurge, BinConflict, BinTabs, BinPins,
/// BinPage, BinLook. Recently changed (DebugAutomation.V200Recent.cs): RecentLog, RecentUpkeep, RecentPrivacy, RecentPurge,
/// RecentPage, RecentInStep, RecentLook. Tags across tabs (DebugAutomation.V200Tags.cs): TagIndex, TagRename, TagRemove, TagPage,
/// TagPins, TagSuggest, TagPalette, TagLook. A clean-up pass (DebugAutomation.V200Cleanup.cs): CleanScan, CleanKeep, CleanPutAway,
/// CleanMonthly, CleanPage, CleanLook. Templates (DebugAutomation.V200Templates.cs): TemplateReady, TemplateUse, TemplateSave,
/// TemplatePage, TemplateLook. Follow one issue or pull request (DebugAutomation.V200Issues.cs): IssueRead, IssueFollow, IssueNews, IssueLook.
/// Is it alive? (DebugAutomation.V200Alive.cs): AliveRead, AliveFollow, AliveLook. Follow many at once (DebugAutomation.V200Many.cs):
/// ManyRead, ManyFollow, ManyList, ManyLook. Snooze a project (DebugAutomation.V200Snooze.cs): SnoozeRead, SnoozeFollow, SnoozeLook.
/// Everything since your version (DebugAutomation.V200Since.cs): SinceRead, SinceFollow, SinceLook. Who visits your repositories
/// (DebugAutomation.V200Visitors.cs): VisitRead, VisitCheck, VisitLook. The list as a file (DebugAutomation.V200ListFile.cs):
/// AsFileRead, AsFileAdd, AsFileLook. Tasks: many at once (DebugAutomation.V200PickTasks.cs): PickTasks, PickApply, PickLook.
/// Notes: an outline beside long notes (DebugAutomation.V200Outline.cs): OutlineRead, OutlineShow, OutlineJump, OutlineLook.
/// Notes: text from a picture (DebugAutomation.V200Ocr.cs): OcrRead, OcrNotes, OcrMenus, OcrLook.
/// Tasks: streaks on repeating tasks (DebugAutomation.V200Streaks.cs): StreakCount, StreakHistory, StreakPages, StreakLook.
/// Projects: a budget (DebugAutomation.V200Budget.cs): BudgetMoney, BudgetPage, BudgetLook.
/// Contacts: gift ideas (DebugAutomation.V200Gifts.cs): GiftIdeas, GiftNameDay, GiftRemind, GiftLook.
/// Software: settings files (DebugAutomation.V200Settings.cs): SettingsDiff, SettingsKeep, SettingsPut, SettingsNewPc, SettingsDelete, SettingsLook.
/// Software: what starts with Windows (DebugAutomation.V200Startup.cs): StartupRead, StartupMatch, StartupView, StartupLook.
/// Software: PATH and environment variables (DebugAutomation.V200Environment.cs): EnvRead, EnvView, EnvLook.
/// Habits (DebugAutomation.V200Habits.cs): HabitMath, HabitTab, HabitToday, HabitRemind, HabitLook.
/// Meters (DebugAutomation.V200Meters.cs): MeterMath, MeterTab, MeterRemind, MeterLook.
/// Licences & keys (DebugAutomation.V200Licenses.cs): LicenseMath, LicenseTab, LicenseRemind, LicenseLook.
/// Highlights (DebugAutomation.V200Highlights.cs): HighlightMath, HighlightTab, HighlightToday, HighlightLook.
/// Travel (DebugAutomation.V200Travel.cs): TravelMath, TravelTab, TravelPack, TravelMoney, TravelToday, TravelRemind, TravelLook.
/// Audiobooks (DebugAutomation.V200Audiobooks.cs): BookRead, BookStore, BookPlay, BookPage, BookLook.
/// Software: installers on the drive (DebugAutomation.V200Installers.cs): InstallerFacts, InstallerKeep, InstallerUse, InstallerLook.
/// Files where they make sense (DebugAutomation.V200FileBoxes.cs): FileBoxAdd, FileBoxUse, FileBoxPanels, FileBoxLook.
/// Satchel's own picture gallery (DebugAutomation.V200Gallery.cs): GalleryStore, GalleryPick, GalleryManage, GalleryLook.
/// More widgets (DebugAutomation.V200Widgets.cs): WidgetTrack, WidgetHome, WidgetMore, WidgetLook.
/// A gallery to add widgets (DebugAutomation.V200AddWidgets.cs): AddWidgetsGallery, AddWidgetsLook.
/// Upcoming bills: paid automatically (DebugAutomation.V200AutoPay.cs): AutoPayDue, AutoPayPages.
/// Upcoming bills: will the money be there? (DebugAutomation.V200MoneyAhead.cs): AheadWidget, AheadBell, AheadLook.
/// Upcoming bills: pay a loan instalment from the widget (DebugAutomation.V200LoanPay.cs): LoanPayWidget, LoanPayMoney.
/// Upcoming bills: until payday (DebugAutomation.V200Payday.cs): PaydayWidget.
/// Videos: more sites without downloading (DebugAutomation.V200Sites.cs): SitesPick, SitesSignIn, SitesJoin, SitesLook.
/// Videos, quicker and easier to keep in order (1.7.0, DebugAutomation.V200Videos.cs): VideoPerf (5,000 videos: opening, switching,
/// scrolling, deleting, a tidy-up, timed), VideoSave, VideoPick, VideoViews, VideoTidy.
/// Made-up names; nothing goes online and no link opens.
/// </summary>
internal static partial class DebugAutomation
{
    private static readonly List<string> _links200 = [];
    private static FakeGitHub200 _fake200 = new();
    /// <summary>The made-up GitHub's "now" (its dates stay the same all run long).</summary>
    private static readonly DateTime Base200 = DateTime.UtcNow.AddMinutes(-30);

    private static async Task V200TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        Calm1517();
        window.WindowState = WindowState.Normal;
        window.Width = 1600;
        window.Height = 1000;
        await Task.Delay(700);
        await Svc<DataStore>().WaitIdleAsync();
        // a part stuck with the window's thread blocked: a timer on another thread writes down who holds the database
        DataStore.TraceHolders = true;
        using var watchdog = new System.Threading.Timer(_ => Watchdog200(vm, dir), null, 30_000, 30_000);
        UiCommands.LinkCatcher = url => _links200.Add(url);
        _fake200 = Seed200();
        GitHubService.FakeApi = _fake200.Answer;
        // item 16's "Is it alive?" reads more of each project: only its own parts turn that on (the others count requests)
        GitHubService.HealthReads = false;
        try
        {
            foreach (var (name, part) in new (string, Func<Task>)[]
                     {
                         ("Move", () => Move200Async(log)),
                         ("Accounts", () => Accounts200Async(log)),
                         ("Page", () => Page200Async(vm, log)),
                         ("Widget", () => Widget200Async(vm, log)),
                         ("Look", () => Look200Async(window, vm, dir, log)),
                         // Invoicing
                         ("Words", () => { Words200(log); return Task.CompletedTask; }),
                         ("Ids", () => { Ids200(log); return Task.CompletedTask; }),
                         ("Sums", () => { Sums200(log); return Task.CompletedTask; }),
                         ("Invoices", () => Invoices200Async(window, vm, dir, log)),
                         ("InvoiceLook", () => InvoiceLook200Async(window, vm, dir, log)),
                         // Any tab in its own window
                         ("TabWindows", () => TabWindows200Async(window, vm, dir, log)),
                         ("TabLock", () => TabLock200Async(vm, log)),
                         ("TabMusic", () => TabMusic200Async(vm, dir, log)),
                         // Notification history and quiet hours
                         ("Bell", () => Bell200Async(window, vm, log)),
                         ("Quiet", () => Quiet200Async(window, vm, log)),
                         ("BellKeep", () => BellKeep200Async(vm, log)),
                         ("BellLook", () => BellLook200Async(window, vm, dir, log)),
                         // Home & car
                         ("HomeSums", () => { HomeSums200(log); return Task.CompletedTask; }),
                         ("HomeStore", () => HomeStore200Async(dir, log)),
                         ("HomePrivacy", () => HomePrivacy200Async(log)),
                         ("HomeReminders", () => HomeReminders200Async(log)),
                         ("HomeCalendar", () => HomeCalendar200Async(vm, log)),
                         ("HomeSearch", () => HomeSearch200Async(vm, log)),
                         ("HomePage", () => HomePage200Async(window, vm, dir, log)),
                         ("HomeLook", () => HomeLook200Async(window, vm, dir, log)),
                         // Meals
                         ("MealMath", () => { MealMath200(log); return Task.CompletedTask; }),
                         ("MealStore", () => MealStore200Async(log)),
                         ("MealPrivacy", () => MealPrivacy200Async(log)),
                         ("MealCalendar", () => MealCalendar200Async(vm, log)),
                         ("MealPage", () => MealPage200Async(window, vm, dir, log)),
                         ("MealBasket", () => MealBasket200Async(window, vm, dir, log)),
                         ("MealLook", () => MealLook200Async(window, vm, dir, log)),
                         ("TrayKeys", () => TrayKeys200Async(vm, log)),
                         ("Capture", () => Capture200Async(window, vm, log)),
                         ("CaptureLocked", () => CaptureLocked200Async(vm, log)),
                         ("TrayHide", () => TrayHide200Async(window, vm, dir, log)),
                         ("TrayLocked", () => TrayLocked200Async(vm, log)),
                         ("TrayLook", () => TrayLook200Async(window, vm, dir, log)),
                         // Two tabs side by side
                         ("SplitOpen", () => SplitOpen200Async(window, vm, dir, log)),
                         ("SplitInStep", () => SplitInStep200Async(window, vm, log)),
                         ("SplitKeys", () => SplitKeys200Async(window, vm, log)),
                         ("SplitWindows", () => SplitWindows200Async(vm, log)),
                         ("SplitRestore", () => SplitRestore200Async(vm, log)),
                         ("SplitDrag", () => SplitDrag200Async(window, vm, dir, log)),
                         ("SplitLayout", () => SplitLayout200Async(window, vm, dir, log)),
                         ("SplitLook", () => SplitLook200Async(window, vm, dir, log)),
                         ("PinOpen", () => PinOpen200Async(window, vm, dir, log)),
                         ("PinKinds", () => PinKinds200Async(vm, log)),
                         ("PinLive", () => PinLive200Async(vm, log)),
                         ("PinOrder", () => PinOrder200Async(vm, log)),
                         ("PinLock", () => PinLock200Async(vm, log)),
                         ("PinLook", () => PinLook200Async(window, vm, dir, log)),
                         // One bin for everything
                         ("BinCapture", () => BinCapture200Async(log)),
                         ("BinUndo", () => BinUndo200Async(log)),
                         ("BinPrivacy", () => BinPrivacy200Async(log)),
                         ("BinPurge", () => BinPurge200Async(vm, log)),
                         ("BinConflict", () => BinConflict200Async(log)),
                         ("BinTabs", () => BinTabs200Async(vm, log)),
                         ("BinPins", () => BinPins200Async(vm, log)),
                         ("BinPage", () => BinPage200Async(window, vm, dir, log)),
                         ("BinLook", () => BinLook200Async(window, vm, dir, log)),
                         ("RecentLog", () => RecentLog200Async(log)),
                         ("RecentUpkeep", () => RecentUpkeep200Async(log)),
                         ("RecentPrivacy", () => RecentPrivacy200Async(log)),
                         ("RecentPurge", () => RecentPurge200Async(log)),
                         ("RecentPage", () => RecentPage200Async(window, vm, dir, log)),
                         ("RecentInStep", () => RecentInStep200Async(window, vm, dir, log)),
                         ("RecentLook", () => RecentLook200Async(window, vm, dir, log)),
                         // Tags across tabs
                         ("TagIndex", () => TagIndex200Async(log)),
                         ("TagRename", () => TagRename200Async(vm, log)),
                         ("TagRemove", () => TagRemove200Async(vm, log)),
                         ("TagPage", () => TagPage200Async(window, vm, dir, log)),
                         ("TagPins", () => TagPins200Async(window, vm, dir, log)),
                         ("TagSuggest", () => TagSuggest200Async(window, vm, dir, log)),
                         ("TagPalette", () => TagPalette200Async(vm, log)),
                         ("TagLook", () => TagLook200Async(window, vm, dir, log)),
                         // A clean-up pass
                         ("CleanScan", () => CleanScan200Async(log)),
                         ("CleanKeep", () => CleanKeep200Async(log)),
                         ("CleanPutAway", () => CleanPutAway200Async(log)),
                         ("CleanMonthly", () => CleanMonthly200Async(vm, log)),
                         ("CleanPage", () => CleanPage200Async(vm, log)),
                         ("CleanLook", () => CleanLook200Async(window, vm, dir, log)),
                         // Templates
                         ("TemplateReady", () => TemplateReady200Async(log)),
                         ("TemplateUse", () => TemplateUse200Async(log)),
                         ("TemplateSave", () => TemplateSave200Async(log)),
                         ("TemplatePage", () => TemplatePage200Async(vm, log)),
                         ("TemplateLook", () => TemplateLook200Async(window, vm, dir, log)),
                         // Follow one issue or pull request
                         ("IssueRead", () => IssueRead200(log)),
                         ("IssueFollow", () => IssueFollow200Async(vm, log)),
                         ("IssueNews", () => IssueNews200Async(vm, log)),
                         ("IssueLook", () => IssueLook200Async(window, vm, dir, log)),
                         ("AliveRead", () => AliveRead200(log)),
                         ("AliveFollow", () => AliveFollow200Async(vm, log)),
                         ("AliveLook", () => AliveLook200Async(window, vm, dir, log)),
                         ("ManyRead", () => ManyRead200(log)),
                         ("ManyFollow", () => ManyFollow200Async(vm, log)),
                         ("ManyList", () => ManyList200Async(vm, log)),
                         ("ManyLook", () => ManyLook200Async(window, vm, dir, log)),
                         ("SnoozeRead", () => SnoozeRead200(log)),
                         ("SnoozeFollow", () => SnoozeFollow200Async(vm, log)),
                         ("SnoozeLook", () => SnoozeLook200Async(window, vm, dir, log)),
                         ("SinceRead", () => SinceRead200(log)),
                         ("SinceFollow", () => SinceFollow200Async(vm, log)),
                         ("SinceLook", () => SinceLook200Async(window, vm, dir, log)),
                         ("VisitRead", () => VisitRead200(log)),
                         ("VisitCheck", () => VisitCheck200Async(vm, log)),
                         ("VisitLook", () => VisitLook200Async(window, vm, dir, log)),
                         ("AsFileRead", () => AsFileRead200(log)),
                         ("AsFileAdd", () => AsFileAdd200Async(vm, dir, log)),
                         ("AsFileLook", () => AsFileLook200Async(window, vm, dir, log)),
                         ("PickTasks", () => PickTasks200Async(vm, log)),
                         ("PickApply", () => PickApply200Async(vm, log)),
                         ("PickLook", () => PickLook200Async(window, vm, dir, log)),
                         ("OutlineRead", () => OutlineRead200Async(log)),
                         ("OutlineShow", () => OutlineShow200Async(window, vm, log)),
                         ("OutlineJump", () => OutlineJump200Async(window, vm, log)),
                         ("OutlineLook", () => OutlineLook200Async(window, vm, dir, log)),
                         ("OcrRead", () => OcrRead200Async(dir, log)),
                         ("OcrNotes", () => OcrNotes200Async(window, vm, dir, log)),
                         ("OcrMenus", () => OcrMenus200Async(window, vm, log)),
                         ("OcrLook", () => OcrLook200Async(window, vm, dir, log)),
                         ("StreakCount", () => StreakCount200Async(log)),
                         ("StreakHistory", () => StreakHistory200Async(log)),
                         ("StreakPages", () => StreakPages200Async(window, vm, log)),
                         ("StreakLook", () => StreakLook200Async(window, vm, dir, log)),
                         ("BudgetMoney", () => BudgetMoney200Async(log)),
                         ("BudgetPage", () => BudgetPage200Async(window, vm, log)),
                         ("BudgetLook", () => BudgetLook200Async(window, vm, dir, log)),
                         ("GiftIdeas", () => GiftIdeas200Async(window, vm, log)),
                         ("GiftNameDay", () => GiftNameDay200Async(vm, log)),
                         ("GiftRemind", () => GiftRemind200Async(vm, log)),
                         ("GiftLook", () => GiftLook200Async(window, vm, dir, log)),
                         ("SettingsDiff", () => SettingsDiff200Async(dir, log)),
                         ("SettingsKeep", () => SettingsKeep200Async(vm, dir, log)),
                         ("SettingsPut", () => SettingsPut200Async(vm, dir, log)),
                         ("SettingsNewPc", () => SettingsNewPc200Async(vm, dir, log)),
                         ("SettingsDelete", () => SettingsDelete200Async(vm, dir, log)),
                         ("SettingsLook", () => SettingsLook200Async(window, vm, dir, log)),
                         ("StartupRead", () => StartupRead200Async(dir, log)),
                         ("StartupMatch", () => StartupMatch200Async(dir, log)),
                         ("StartupView", () => StartupView200Async(vm, dir, log)),
                         ("StartupLook", () => StartupLook200Async(window, vm, dir, log)),
                         ("EnvRead", () => EnvRead200Async(dir, log)),
                         ("EnvView", () => EnvView200Async(vm, dir, log)),
                         ("EnvLook", () => EnvLook200Async(window, vm, dir, log)),
                         ("HabitMath", () => HabitMath200Async(log)),
                         ("HabitTab", () => HabitTab200Async(vm, log)),
                         ("HabitToday", () => HabitToday200Async(vm, log)),
                         ("HabitRemind", () => HabitRemind200Async(log)),
                         ("HabitLook", () => HabitLook200Async(window, vm, dir, log)),
                         ("MeterMath", () => MeterMath200Async(log)),
                         ("MeterTab", () => MeterTab200Async(vm, log)),
                         ("MeterRemind", () => MeterRemind200Async(vm, log)),
                         ("MeterLook", () => MeterLook200Async(window, vm, dir, log)),
                         // Licences & keys
                         ("LicenseMath", () => { LicenseMath200(log); return Task.CompletedTask; }),
                         ("LicenseTab", () => LicenseTab200Async(vm, log)),
                         ("LicenseRemind", () => LicenseRemind200Async(vm, log)),
                         ("LicenseLook", () => LicenseLook200Async(window, vm, dir, log)),
                         // Highlights
                         ("HighlightMath", () => { HighlightMath200(log); return Task.CompletedTask; }),
                         ("HighlightTab", () => HighlightTab200Async(window, vm, log)),
                         ("HighlightToday", () => HighlightToday200Async(vm, log)),
                         ("HighlightLook", () => HighlightLook200Async(window, vm, dir, log)),
                         // Travel
                         ("TravelMath", () => { TravelMath200(log); return Task.CompletedTask; }),
                         ("TravelTab", () => TravelTab200Async(vm, dir, log)),
                         ("TravelPack", () => TravelPack200Async(vm, log)),
                         ("TravelMoney", () => TravelMoney200Async(vm, log)),
                         ("TravelToday", () => TravelToday200Async(vm, log)),
                         ("TravelRemind", () => TravelRemind200Async(vm, log)),
                         ("TravelLook", () => TravelLook200Async(window, vm, dir, log)),
                         // Audiobooks
                         ("BookRead", () => { BookRead200(dir, log); return Task.CompletedTask; }),
                         ("BookStore", () => BookStore200Async(dir, log)),
                         ("BookPlay", () => BookPlay200Async(vm, dir, log)),
                         ("BookPage", () => BookPage200Async(vm, dir, log)),
                         ("BookLook", () => BookLook200Async(window, vm, dir, log)),
                         ("InstallerFacts", () => InstallerFacts200(dir, log)),
                         ("InstallerKeep", () => InstallerKeep200Async(vm, dir, log)),
                         ("InstallerUse", () => InstallerUse200Async(vm, dir, log)),
                         ("InstallerLook", () => InstallerLook200Async(window, vm, dir, log)),
                         ("FileBoxAdd", () => FileBoxAdd200Async(window, vm, dir, log)),
                         ("FileBoxUse", () => FileBoxUse200Async(window, vm, dir, log)),
                         ("FileBoxPanels", () => FileBoxPanels200Async(window, vm, dir, log)),
                         ("FileBoxLook", () => FileBoxLook200Async(window, vm, dir, log)),
                         ("GalleryStore", () => GalleryStore200Async(dir, log)),
                         ("GalleryPick", () => GalleryPick200Async(window, vm, dir, log)),
                         ("GalleryManage", () => GalleryManage200Async(window, vm, dir, log)),
                         ("GalleryLook", () => GalleryLook200Async(window, vm, dir, log)),
                         ("WidgetTrack", () => WidgetTrack200Async(vm, dir, log)),
                         ("WidgetHome", () => WidgetHome200Async(vm, dir, log)),
                         ("WidgetMore", () => WidgetMore200Async(vm, dir, log)),
                         ("WidgetLook", () => WidgetLook200Async(window, vm, dir, log)),
                         ("AddWidgetsGallery", () => AddWidgetsGallery200Async(window, vm, dir, log)),
                         ("AddWidgetsLook", () => AddWidgetsLook200Async(window, vm, dir, log)),
                         ("AutoPayDue", () => AutoPayDue200Async(vm, dir, log)),
                         ("AutoPayPages", () => AutoPayPages200Async(window, vm, dir, log)),
                         ("AheadWidget", () => AheadWidget200Async(vm, log)),
                         ("AheadBell", () => AheadBell200Async(vm, log)),
                         ("AheadLook", () => AheadLook200Async(window, vm, dir, log)),
                         ("LoanPayWidget", () => LoanPayWidget200Async(window, vm, dir, log)),
                         ("LoanPayMoney", () => LoanPayMoney200Async(vm, log)),
                         ("PaydayWidget", () => PaydayWidget200Async(window, vm, dir, log)),
                         ("SitesPick", () => SitesPick200Async(log)),
                         ("SitesSignIn", () => SitesSignIn200Async(vm, log)),
                         ("SitesJoin", () => SitesJoin200Async(dir, log)),
                         ("SitesLook", () => SitesLook200Async(window, vm, dir, log)),
                         // Videos, quality of life (after 1.6.2)
                         ("VideoPerf", () => VideoPerf200Async(window, vm, dir, log)),
                         ("VideoSave", () => VideoSave200Async(window, vm, dir, log)),
                         ("VideoPick", () => VideoPick200Async(window, vm, dir, log)),
                         ("VideoViews", () => VideoViews200Async(window, vm, dir, log)),
                         ("VideoTidy", () => VideoTidy200Async(window, vm, dir, log)),
                     })
            {
                if (Arg1517("--debug-v200-only") is { } only && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                _part200 = (name, System.Diagnostics.Stopwatch.GetTimestamp());
                try
                {
                    // a part that never ends (a wait nothing answers): said, with what was open, and the run goes on
                    var running = part();
                    if (await Task.WhenAny(running, Task.Delay(TimeSpan.FromMinutes(PartMinutes200))) != running)
                        Check(log, false, $"{name} still running after {PartMinutes200} minutes — left behind; {Stuck200(vm)}");
                    else await running;
                }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                _part200 = (null, 0);
                while (DataStore.Calls.TryDequeue(out _)) { }
                foreach (var open in Svc<DialogService>().Dialogs.ToList()) open.Cancel();
                await Task.Delay(300);
                File.WriteAllText(Path.Combine(dir, "v200.txt"), log.ToString());
            }
            Check(log, _links200.Count == 0, $"no link was opened{(_links200.Count > 0 ? ": " + string.Join(", ", _links200) : "")}");
        }
        finally
        {
            DataStore.TraceHolders = false;
            while (DataStore.Calls.TryDequeue(out _)) { }
            UiCommands.LinkCatcher = null;
            GitHubService.FakeApi = null;
            GitHubService.HealthReads = true;
            Svc<SettingsService>().Current.OnlineFeatures = false;
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v200.txt"), log.ToString());
    }

    // ===== a part that never ends =====

    /// <summary>How long a part may run before the run goes on without it.</summary>
    private const int PartMinutes200 = 6;
    /// <summary>The part running and since when (read by the watchdog's timer, on another thread).</summary>
    private static (string? Name, long Since) _part200;
    private static string? _stuckSaid200;

    /// <summary>A part running for 5 minutes: what's open and who holds the database, written to v200-stuck.txt — even when the window's thread is blocked (then the part never ends, and this is all there is).</summary>
    private static void Watchdog200(MainWindowViewModel vm, string dir)
    {
        var (name, since) = _part200;
        if (name == null || name == _stuckSaid200) return;
        double minutes = (System.Diagnostics.Stopwatch.GetTimestamp() - since) / (double)System.Diagnostics.Stopwatch.Frequency / 60;
        if (minutes < 5) return;
        _stuckSaid200 = name;
        try { File.AppendAllText(Path.Combine(dir, "v200-stuck.txt"), $"  FAIL stuck: {name}, {minutes:0} minutes — {Stuck200(vm)}{Environment.NewLine}"); }
        catch { }
    }

    /// <summary>The dialogs open (with what they say), the page, and who holds the database (with where it asked for it).</summary>
    private static string Stuck200(MainWindowViewModel vm)
    {
        var said = new List<string>();
        try
        {
            var dialogs = Svc<DialogService>().Dialogs.ToList();
            said.Add("dialogs: " + (dialogs.Count == 0 ? "none" : string.Join(", ", dialogs.Select(d =>
                d.GetType().Name + (d.GetType().GetProperty("Error")?.GetValue(d) is string { Length: > 0 } e ? $" (says “{e}”)" : "") + (d.IsClosing ? ", closing" : "")))));
            said.Add("page: " + (vm.Shell?.CurrentPage?.GetType().Name ?? "none"));
        }
        catch (Exception ex) { said.Add("(" + ex.GetType().Name + ")"); }
        var (who, ms) = Svc<DataStore>().CurrentHolder;
        said.Add(who == null ? "the database: free" : $"the database held for {ms / 1000:0} s, asked for at: {who.Replace(Environment.NewLine, " | ")}");
        return string.Join("; ", said);
    }

    // ===== a made-up GitHub =====

    /// <summary>Each token sees its own account ("" = no token: public answers only); every request is noted with the token it came with.</summary>
    private sealed class FakeGitHub200
    {
        /// <summary>token → path → JSON (item 16: a path with its query is looked for first, then without).</summary>
        public readonly Dictionary<string, Dictionary<string, string>> Answers = new(StringComparer.Ordinal);
        public readonly List<(string Token, string Path)> Asked = [];
        private readonly Dictionary<string, int> _left = new(StringComparer.Ordinal);
        /// <summary>Item 16: a path answered with this status every time — or the next few times, before its JSON.</summary>
        public readonly Dictionary<string, HttpStatusCode> StatusAlways = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, Queue<HttpStatusCode>> StatusOnce = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Item 16: a path's Link header names this as its last page.</summary>
        public readonly Dictionary<string, int> Links = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Item 16: the Accept header each path was last asked with.</summary>
        public readonly Dictionary<string, string> AcceptOf = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>Item 16: ETags — an answer that hasn't changed is "304 Not Modified" (off unless a part turns it on).</summary>
        public bool Etags;
        public int NotModified;

        public Task<HttpResponseMessage> Answer(HttpRequestMessage request)
        {
            var token = request.Headers.Authorization?.Parameter ?? "";
            var uri = request.RequestUri!;
            lock (Asked) Asked.Add((token, uri.PathAndQuery));
            HttpResponseMessage r;
            HttpStatusCode? status = null;
            lock (StatusOnce)
            {
                AcceptOf[uri.PathAndQuery] = string.Join(",", request.Headers.Accept.Select(a => a.MediaType));
                if ((StatusOnce.TryGetValue(uri.PathAndQuery, out var once) || StatusOnce.TryGetValue(uri.AbsolutePath, out once)) && once.Count > 0) status = once.Dequeue();
                else if (StatusAlways.TryGetValue(uri.PathAndQuery, out var always) || StatusAlways.TryGetValue(uri.AbsolutePath, out always)) status = always;
            }
            if (!Answers.TryGetValue(token, out var paths))
                r = new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("""{"message":"Bad credentials"}""") };
            else if (status is { } code)
                r = code == HttpStatusCode.NoContent ? new HttpResponseMessage(code) : new HttpResponseMessage(code) { Content = new StringContent("""{"message":"made up"}""") };
            else if (paths.TryGetValue(uri.PathAndQuery, out var json) || paths.TryGetValue(uri.AbsolutePath, out json))
            {
                var etag = "W/\"" + Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(json)))[..16].ToLowerInvariant() + "\"";
                if (Etags && request.Headers.TryGetValues("If-None-Match", out var sent) && sent.FirstOrDefault() == etag)
                {
                    lock (Asked) NotModified++;
                    r = new HttpResponseMessage(HttpStatusCode.NotModified);
                }
                else r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
                if (Etags) r.Headers.ETag = System.Net.Http.Headers.EntityTagHeaderValue.Parse(etag);
                if (Links.TryGetValue(uri.PathAndQuery, out var last) || Links.TryGetValue(uri.AbsolutePath, out last))
                    r.Headers.TryAddWithoutValidation("Link", $"<https://api.github.com{uri.AbsolutePath}?per_page=1&page=2>; rel=\"next\", <https://api.github.com{uri.AbsolutePath}?per_page=1&page={last}>; rel=\"last\"");
            }
            else
                r = new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"message":"Not Found"}""") };
            int left;
            lock (_left) left = _left[token] = (_left.TryGetValue(token, out var n) ? n : token.Length > 0 ? 5000 : 60) - 1;
            r.Headers.Add("X-RateLimit-Remaining", left.ToString(CultureInfo.InvariantCulture));
            r.Headers.Add("X-RateLimit-Limit", token.Length > 0 ? "5000" : "60");
            r.Headers.Add("X-RateLimit-Reset", DateTimeOffset.UtcNow.AddMinutes(40).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
            r.RequestMessage = request;
            return Task.FromResult(r);
        }

        public List<(string Token, string Path)> Since(int from)
        {
            lock (Asked) return Asked.Skip(from).ToList();
        }

        public int Count
        {
            get { lock (Asked) return Asked.Count; }
        }

        public int LeftOf(string token)
        {
            lock (_left) return _left.TryGetValue(token, out var n) ? n : -1;
        }

        /// <summary>Item 17: what's left of a token's hour, from now on.</summary>
        public void SetLeft(string token, int left)
        {
            lock (_left) _left[token] = left;
        }
    }

    private static string J200(object o) => JsonSerializer.Serialize(o);
    private static string When200(DateTime utc) => utc.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private static object Profile200(string login, string name, string bio, int followers) => new
    {
        login, name, bio, location = "Port Lumen", followers, following = 3, html_url = "https://github.com/" + login, avatar_url = "", created_at = "2019-04-02T10:00:00Z"
    };

    private static object Repo200(string full, string language, int stars, double pushedDaysAgo, bool fork = false, bool isPrivate = false, int issues = 0) => new
    {
        id = Math.Abs(full.GetHashCode(StringComparison.Ordinal)), name = full.Split('/')[1], full_name = full, owner = new { login = full.Split('/')[0], avatar_url = "" },
        description = "The " + full.Split('/')[1] + " project", html_url = "https://github.com/" + full, language, @private = isPrivate, fork, archived = false,
        stargazers_count = stars, forks_count = stars / 5, open_issues_count = issues, pushed_at = When200(Base200.AddDays(-pushedDaysAgo)), created_at = "2021-05-01T09:00:00Z"
    };

    private static object Push200(string repo, string actor, double hoursAgo, int size, string message) => new
    {
        type = "PushEvent", repo = new { name = repo }, actor = new { login = actor }, created_at = When200(Base200.AddHours(-hoursAgo)),
        payload = new { size, @ref = "refs/heads/main", commits = new[] { new { message } } }
    };

    private static object Release200(string full, string tag, double daysAgo, int downloads) => new
    {
        tag_name = tag, name = tag, draft = false, prerelease = false, published_at = When200(Base200.AddDays(-daysAgo)), html_url = $"https://github.com/{full}/releases/tag/{tag}",
        assets = new[] { new { name = "app.zip", download_count = downloads, size = 1024, browser_download_url = $"https://github.com/{full}/releases/download/{tag}/app.zip" } }
    };

    /// <summary>A contribution calendar: the last 17 weeks, some days empty.</summary>
    private static string Calendar200(int seed, int total)
    {
        var rnd = new Random(seed);
        var days = new List<object>();
        for (int i = 118; i >= 0; i--)
            days.Add(new { date = DateTime.Today.AddDays(-i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), contributionCount = rnd.Next(0, 4) == 0 ? 0 : rnd.Next(1, 7) });
        return J200(new { data = new { user = new { contributionsCollection = new { contributionCalendar = new { totalContributions = total, weeks = new[] { new { contributionDays = days } } } } } } });
    }

    private static string HarbourRepos200(double alphaPushedDaysAgo = 0.2) => J200(new[]
    {
        Repo200("harbour-dev/alpha", "C#", 5, alphaPushedDaysAgo), Repo200("harbour-dev/beta", "Python", 2, 3), Repo200("harbour-dev/gamma", "Go", 40, 9, fork: true),
        Repo200("tide-collective/charts", "TypeScript", 18, 1)
    });

    private static string TideRepos200(int lighthouseStars = 40) => J200(new[]
    {
        Repo200("tidewater-co/lighthouse", "Go", lighthouseStars, 0.5, issues: 2), Repo200("tidewater-co/buoy", "Rust", 12, 4, isPrivate: true),
        Repo200("tide-collective/charts", "TypeScript", 18, 1)
    });

    private static FakeGitHub200 Seed200()
    {
        var f = new FakeGitHub200();
        // harbour-dev, with its own token: three repositories (one a fork) and one of an organization it's in
        var harbour = f.Answers["tok-harbour"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        harbour["/user"] = harbour["/users/harbour-dev"] = J200(Profile200("harbour-dev", "Harbour Dev", "Small tools for small boats", 12));
        harbour["/user/repos"] = HarbourRepos200();
        harbour["/users/harbour-dev/events"] = J200(new[] { Push200("harbour-dev/alpha", "harbour-dev", 5, 3, "Tidy the sails"), Push200("tide-collective/charts", "harbour-dev", 30, 1, "New buoy colours") });
        harbour["/graphql"] = Calendar200(1, 120);
        harbour["/repos/harbour-dev/alpha/releases"] = J200(new[] { Release200("harbour-dev/alpha", "v1.2", 6, 31) });
        // tidewater-co, with its own token: two repositories and the same organization's
        var tide = f.Answers["tok-tide"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        tide["/user"] = tide["/users/tidewater-co"] = J200(Profile200("tidewater-co", "Tidewater Co", "Charts and tide tables", 48));
        tide["/user/repos"] = TideRepos200();
        tide["/users/tidewater-co/events"] = J200(new[] { Push200("tidewater-co/lighthouse", "tidewater-co", 2, 2, "A brighter beam"), Push200("tide-collective/charts", "harbour-dev", 30, 1, "New buoy colours") });
        tide["/graphql"] = Calendar200(2, 80);
        tide["/repos/tidewater-co/lighthouse/releases"] = J200(new[] { Release200("tidewater-co/lighthouse", "v3.0", 2, 210) });
        // a new token of tidewater-co's sees the same
        f.Answers["tok-tide-2"] = tide;
        // without a token: public profiles only
        var none = f.Answers[""] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        none["/users/sea-glass"] = J200(Profile200("sea-glass", "Sea Glass", "Pebbles and markdown", 5));
        none["/users/sea-glass/repos"] = J200(new[] { Repo200("sea-glass/pebble", "TypeScript", 9, 2) });
        none["/users/sea-glass/events/public"] = J200(new[] { Push200("sea-glass/pebble", "sea-glass", 8, 1, "Rounder edges") });
        none["/users/drift-works"] = J200(Profile200("drift-works", "Drift Works", "Lamps for your scripts", 2));
        none["/users/drift-works/repos"] = J200(new[] { Repo200("drift-works/lantern", "Go", 57, 6) });
        return f;
    }

    /// <summary>harbour-dev and tidewater-co connected (through the made-up GitHub), and no other account — whatever ran before.</summary>
    private static async Task<GitHubService> Two200Async()
    {
        var github = Svc<GitHubService>();
        Svc<SettingsService>().Current.OnlineFeatures = true;
        await github.LoadAsync();
        foreach (var a in github.Accounts.Where(a => a.Login is not ("harbour-dev" or "tidewater-co")).ToList()) await github.DisconnectAsync(a);
        if (github.Find("harbour-dev") == null) await github.ConnectAsync("harbour-dev", "tok-harbour");
        if (github.Find("tidewater-co") == null) await github.ConnectAsync("tidewater-co", "tok-tide");
        return github;
    }

    private static async Task<GitHubViewModel> GitHubPage200Async(MainWindowViewModel vm, object? parameter = null)
    {
        var shell = vm.Shell!;
        if (shell.GetPage<GitHubViewModel>("GitHub") != null)
        {
            // from elsewhere, as a link or a toast's Open does
            shell.NavigateTo("Dashboard");
            await Task.Delay(400);
        }
        shell.NavigateTo("GitHub", parameter);
        await Until(() => shell.GetPage<GitHubViewModel>("GitHub") != null, 50);
        await Task.Delay(700);
        return shell.GetPage<GitHubViewModel>("GitHub")!;
    }

    // ===== 1.5.19's one account =====

    private static async Task Move200Async(StringBuilder log)
    {
        var store = Svc<DataStore>();
        var github = Svc<GitHubService>();
        await github.LoadAsync();
        foreach (var x in github.Accounts.ToList()) await github.DisconnectAsync(x);
        var json = new JsonSerializerOptions { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
        // as 1.5.19 kept it: the account under "github.account", what was fetched under "github.snapshot"
        var old = new GitHubAccount
        {
            Login = "harbour-dev", Token = "tok-harbour", TokenLogin = "harbour-dev", EveryMinutes = 60, Notify = false, Pinned = ["harbour-dev/beta"],
            Notes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["harbour-dev/alpha"] = "Ships on Fridays" }
        };
        var snap = new GitHubSnapshot
        {
            FetchedAt = DateTime.Now.AddHours(-2), Profile = new GitHubProfile { Login = "harbour-dev", Name = "Harbour Dev", Followers = 12 },
            Repos = [Repo151("alpha", 5, "C#", 0.2), Repo151("beta", 2, "Python", 3)],
            RateLimit = 5000, RateRemaining = 4100, RateReset = DateTime.Now.AddMinutes(30)
        };
        snap.Details["harbour-dev/alpha"] = new GitHubRepoDetails { FetchedAt = DateTime.Now.AddHours(-2), Releases = [Release151("v1.1", 4, 9)] };
        await store.SetSecureAsync("github.accounts", null);
        await store.SetSecureAsync("github.account", JsonSerializer.Serialize(old, json));
        await store.SetSecureAsync("github.snapshot", JsonSerializer.Serialize(snap, json));
        await github.ReloadForTestAsync();
        var a = github.Account;
        Check(log, github.Accounts.Count == 1 && a.Login == "harbour-dev" && a.Token == "tok-harbour" && a.EveryMinutes == 60 && !a.Notify,
            $"1.5.19's account is the first of the list: @{a.Login} with its token, checked every {a.EveryMinutes} minutes, notify {a.Notify} ({github.Accounts.Count} account)");
        Check(log, a.Pinned.SequenceEqual(["harbour-dev/beta"]) && a.Notes.GetValueOrDefault("HARBOUR-DEV/alpha") == "Ships on Fridays",
            $"its pins and notes came along ({string.Join(", ", a.Pinned)}; {a.Notes.Count} note, found whatever the case)");
        var release = github.ReleasesOf("harbour-dev/alpha").FirstOrDefault()?.Tag;
        Check(log, github.Snapshot.Repos.Count == 2 && release == "v1.1" && github.Snapshot.Profile?.Name == "Harbour Dev",
            $"and what was fetched: {github.Snapshot.Repos.Count} repositories, alpha's release {release}");
        var rate = github.RateOf(a);
        Check(log, rate.Limit == 5000 && rate.Remaining == 4100, $"the hourly limit kept with it shows until that hour is over ({rate.Remaining} of {rate.Limit})");
        var oldAccount = await store.GetSecureAsync("github.account");
        var oldSnap = await store.GetSecureAsync("github.snapshot");
        var list = await store.GetSecureAsync("github.accounts") ?? "";
        var moved = await store.GetSecureAsync("github.snapshot:harbour-dev") ?? "";
        Check(log, string.IsNullOrEmpty(oldAccount) && string.IsNullOrEmpty(oldSnap) && list.Contains("tok-harbour", StringComparison.Ordinal) && moved.Contains("alpha", StringComparison.Ordinal),
            $"the old keys are gone (the token is kept in one place only); the list and the account's snapshot are saved ({list.Length} and {moved.Length} characters)");
        await github.ReloadForTestAsync();
        Check(log, github.Accounts.Count == 1 && github.Account.Token == "tok-harbour" && github.Snapshot.Repos.Count == 2 && github.Account.Notes.Count == 1,
            "read again (as after unlocking): the same — nothing moved twice or lost");
        // an account disconnected in 1.5.19 (or a damaged one) moves as no account
        await store.SetSecureAsync("github.accounts", null);
        await store.SetSecureAsync("github.snapshot:harbour-dev", null);
        await store.SetSecureAsync("github.account", """{"Login":""}""");
        await github.ReloadForTestAsync();
        Check(log, github.Accounts.Count == 0 && !github.Account.IsConnected && string.IsNullOrEmpty(await store.GetSecureAsync("github.account")),
            $"an empty 1.5.19 account becomes no account, and its key goes ({github.Accounts.Count})");
    }

    // ===== the accounts =====

    private static async Task Accounts200Async(StringBuilder log)
    {
        var github = Svc<GitHubService>();
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        Svc<SettingsService>().Current.OnlineFeatures = true;
        await github.LoadAsync();
        foreach (var x in github.Accounts.ToList()) await github.DisconnectAsync(x);
        Check(log, github.Accounts.Count == 0 && !github.Account.IsConnected && !github.ShowAll, "no account to start with");

        var problem = await github.ConnectAsync("harbour-dev", "tok-harbour");
        var harbour = github.Find("harbour-dev")!;
        Check(log, problem == null && github.Accounts.Count == 1 && github.SnapshotOf(harbour).Repos.Count == 4 && github.SnapshotOf(harbour).ContributionsTotal == 120,
            $"the first account connects: {github.SnapshotOf(harbour).Repos.Count} repositories, {github.SnapshotOf(harbour).ContributionsTotal} contributions ({problem})");
        problem = await github.ConnectAsync("@tidewater-co", "tok-tide");
        var tide = github.Find("tidewater-co")!;
        Check(log, problem == null && github.Accounts.Count == 2 && ReferenceEquals(github.Account, tide) && github.SnapshotOf(tide).Repos.Count == 3
                   && github.SnapshotOf(harbour).Repos.Count == 4 && !github.ShowAll,
            $"a second one connects beside it and is the one shown: @{github.Account.Login} with {github.SnapshotOf(tide).Repos.Count} repositories, the first keeps its {github.SnapshotOf(harbour).Repos.Count} ({problem})");
        var asked = _fake200.Since(0);
        var ofHarbour = asked.Where(x => x.Path.Contains("harbour-dev", StringComparison.Ordinal)).ToList();
        var ofTide = asked.Where(x => x.Path.Contains("tidewater-co", StringComparison.Ordinal)).ToList();
        Check(log, ofHarbour.Count > 5 && ofHarbour.All(x => x.Token == "tok-harbour") && ofTide.Count > 5 && ofTide.All(x => x.Token == "tok-tide") && asked.All(x => x.Token.Length > 0),
            $"each account is read with its own token ({ofHarbour.Count} requests about @harbour-dev, {ofTide.Count} about @tidewater-co)");
        Check(log, asked.Any(x => x.Token == "tok-harbour" && x.Path.StartsWith("/repos/tide-collective/charts", StringComparison.Ordinal))
                   && asked.Any(x => x.Token == "tok-tide" && x.Path.StartsWith("/repos/tide-collective/charts", StringComparison.Ordinal)),
            "an organization's repository both can see is read by each with its own token");
        var rh = github.RateOf(harbour);
        var rt = github.RateOf(tide);
        Check(log, rh.Limit == 5000 && rt.Limit == 5000 && rh.Remaining == _fake200.LeftOf("tok-harbour") && rt.Remaining == _fake200.LeftOf("tok-tide") && rh.Remaining != rt.Remaining,
            $"each token has its own hourly limit: @harbour-dev {rh.Remaining} of {rh.Limit}, @tidewater-co {rt.Remaining} of {rt.Limit}");

        problem = await github.ConnectAsync("Harbour-Dev", "tok-harbour");
        Check(log, problem != null && problem.Contains("connected already", StringComparison.Ordinal) && github.Accounts.Count == 2, $"the same account twice is refused: {problem}");
        problem = await github.ConnectAsync("sea-glass", "tok-wrong");
        Check(log, problem != null && problem.Contains("didn't accept", StringComparison.Ordinal) && github.Accounts.Count == 2, $"a token GitHub doesn't know: {problem}");

        var all = github.AllRepos();
        Check(log, all.Count == 6 && all.Count(x => x.Repo.FullName == "tide-collective/charts") == 1 && all.Count(x => x.Repo.Fork) == 1,
            $"every account's repositories together: {all.Count}, the organization's shared one once");
        Check(log, ReferenceEquals(github.AccountOfRepo("tide-collective/charts"), tide) && ReferenceEquals(github.AccountOfRepo("harbour-dev/alpha"), harbour)
                   && github.AccountOfRepo("someone/else") == null,
            "a repository both can see is read with the account shown; the others with their own");
        await github.ShowAsync("harbour-dev");
        Check(log, ReferenceEquals(github.Account, harbour) && ReferenceEquals(github.AccountOfRepo("tide-collective/charts"), harbour) && !github.ShowAll,
            "with @harbour-dev shown, the shared one is read with it");
        await github.ShowAsync("");
        Check(log, github.ShowAll && ReferenceEquals(github.Account, harbour), "all of them together (the one picked last stays the account in front)");
        await github.ReloadForTestAsync();
        harbour = github.Find("harbour-dev")!;
        tide = github.Find("tidewater-co")!;
        Check(log, github.Accounts.Count == 2 && github.ShowAll && github.Account.Login == "harbour-dev" && tide.Token == "tok-tide" && harbour.Token == "tok-harbour"
                   && github.SnapshotOf(tide).Repos.Count == 3 && github.SnapshotOf(harbour).Repos.Count == 4,
            "read again: both accounts, their tokens, what was fetched for each, and that all are shown");
        Check(log, !string.IsNullOrEmpty(await store.GetSecureAsync("github.snapshot:harbour-dev")) && !string.IsNullOrEmpty(await store.GetSecureAsync("github.snapshot:tidewater-co"))
                   && string.IsNullOrEmpty(await store.GetSecureAsync("github.account")),
            "each account's snapshot is kept under a key of its own");

        // news: a push to alpha with a release, three new stars on lighthouse — each account says its own
        var said = new List<ToastViewModel>();
        void Said(object? sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.NewItems != null) said.AddRange(e.NewItems.OfType<ToastViewModel>());
        }
        toasts.Toasts.CollectionChanged += Said;
        try
        {
            _fake200.Answers["tok-harbour"]["/user/repos"] = HarbourRepos200(alphaPushedDaysAgo: 0.01);
            _fake200.Answers["tok-harbour"]["/repos/harbour-dev/alpha/releases"] = J200(new[] { Release200("harbour-dev/alpha", "v1.3", 0.01, 0), Release200("harbour-dev/alpha", "v1.2", 6, 31) });
            _fake200.Answers["tok-tide"]["/user/repos"] = TideRepos200(lighthouseStars: 43);
            var changes = await github.CheckAsync(quiet: false);
            await Task.Delay(300);
            var fromTide = said.FirstOrDefault(t => t.Title == "GitHub · @tidewater-co");
            var fromHarbour = said.FirstOrDefault(t => t.Title == "GitHub · @harbour-dev");
            Check(log, changes.Count == 2 && fromTide?.Message.Contains("3 new stars", StringComparison.Ordinal) == true && fromHarbour?.Message.Contains("v1.3", StringComparison.Ordinal) == true,
                $"a check of all: each account's news says whose it is — {string.Join(" | ", said.Select(t => t.Title + ": " + t.Message))}");
            tide.Notify = false;
            await github.SaveAccountsAsync();
            said.Clear();
            _fake200.Answers["tok-tide"]["/user/repos"] = TideRepos200(lighthouseStars: 44);
            changes = await github.CheckAsync(quiet: false);
            await Task.Delay(300);
            Check(log, changes.Any(c => c.Text.Contains("1 new star", StringComparison.Ordinal)) && said.All(t => t.Title != "GitHub · @tidewater-co"),
                $"an account told to keep quiet keeps quiet ({changes.Count} change, {said.Count} said)");
            tide.Notify = true;
        }
        finally { toasts.Toasts.CollectionChanged -= Said; }

        // the timer: as often as the account checked most often; each account on its own time
        harbour.EveryMinutes = 15;
        tide.EveryMinutes = 60;
        github.ApplyTimer();
        var timer = (DispatcherTimer)typeof(GitHubService).GetField("_timer", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(github)!;
        Check(log, timer.IsEnabled && timer.Interval == TimeSpan.FromMinutes(15), $"the timer runs as often as the account checked most often wants ({timer.Interval.TotalMinutes} minutes)");
        github.SnapshotOf(harbour).FetchedAt = DateTime.Now.AddMinutes(-20);
        github.SnapshotOf(tide).FetchedAt = DateTime.Now.AddMinutes(-10);
        int from = _fake200.Count;
        await (Task)typeof(GitHubService).GetMethod("CheckDueAsync", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(github, null)!;
        var due = _fake200.Since(from);
        Check(log, due.Any(x => x.Token == "tok-harbour") && due.All(x => x.Token != "tok-tide"),
            $"when it comes, only the accounts whose time has come are checked: @harbour-dev (every 15 minutes, 20 since) yes, @tidewater-co (hourly, 10 since) not yet ({due.Count} requests)");
        harbour.EveryMinutes = tide.EveryMinutes = 0;
        github.ApplyTimer();
        Check(log, !timer.IsEnabled, "with every account checked only by hand, the timer stops");
        harbour.EveryMinutes = tide.EveryMinutes = 30;
        github.ApplyTimer();
        await github.SaveAccountsAsync();

        // a new token for the same account: its place, pins, notes and what was fetched stay
        tide.Pinned.Add("tidewater-co/buoy");
        tide.Notes["tidewater-co/lighthouse"] = "Ask about the lens";
        await github.SaveAccountsAsync();
        problem = await github.ConnectAsync("tidewater-co", "tok-tide-2", tide);
        var tide2 = github.Find("tidewater-co")!;
        Check(log, problem == null && tide2.Token == "tok-tide-2" && tide2.Pinned.Contains("tidewater-co/buoy") && tide2.Notes.Count == 1 && github.SnapshotOf(tide2).Repos.Count == 3
                   && github.Accounts.Count == 2 && ReferenceEquals(github.Accounts[1], tide2),
            $"a new token for @tidewater-co keeps its place, its pins, its note and what was fetched ({problem})");

        // an account without a token, then that account changed to another profile
        problem = await github.ConnectAsync("https://github.com/sea-glass", "");
        var sea = github.Find("sea-glass");
        var ofSea = _fake200.Since(0).Where(x => x.Path.Contains("sea-glass", StringComparison.Ordinal)).ToList();
        Check(log, problem == null && sea != null && github.SnapshotOf(sea).Repos.Count == 1 && ofSea.Count >= 3 && ofSea.All(x => x.Token.Length == 0),
            $"an account without a token is read without one — the others' tokens aren't lent to it ({ofSea.Count} requests, {problem})");
        Check(log, ReferenceEquals(github.Account, sea) && github.HasFollowToken && github.FollowRate.Remaining == github.RateOf(harbour).Remaining,
            $"the projects you follow are still read with a token: the first account's that has one, @harbour-dev ({github.FollowRate.Remaining} of {github.FollowRate.Limit} left)");
        problem = await github.ConnectAsync("drift-works", "", sea);
        var drift = github.Find("drift-works");
        Check(log, problem == null && drift != null && github.Find("sea-glass") == null && github.Accounts.Count == 3 && ReferenceEquals(github.Accounts[2], drift)
                   && string.IsNullOrEmpty(await store.GetSecureAsync("github.snapshot:sea-glass")) && github.SnapshotOf(drift).Repos.Count == 1,
            $"another profile in its place starts afresh, and the old one's snapshot goes ({string.Join(", ", github.Accounts.Select(x => x.Login))})");
        await github.DisconnectAsync(drift!);
        Check(log, github.Accounts.Count == 2 && string.IsNullOrEmpty(await store.GetSecureAsync("github.snapshot:drift-works")) && tide2.Notes.Count == 1 && github.Find("harbour-dev") != null,
            "disconnecting one account takes only it — the others, their tokens and notes stay");
        await github.ShowAsync("");
        await github.DisconnectAsync(tide2);
        Check(log, !github.ShowAll && github.Accounts.Count == 1 && github.Account.Login == "harbour-dev", "with one account left it's shown on its own");
        problem = await github.ConnectAsync("tidewater-co", "tok-tide");
        Check(log, problem == null && github.Accounts.Count == 2, $"and the second connects again ({problem})");
    }

    // ===== the page =====

    private static async Task Page200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var github = await Two200Async();
        Svc<SettingsService>().Current.GitHubSection = "mine";
        await github.ShowAsync("tidewater-co");
        var page = await GitHubPage200Async(vm);
        page.SetSectionCommand.Execute("mine");
        page.Search = "";
        await Task.Delay(300);
        var harbour = github.Find("harbour-dev")!;
        var tide = github.Find("tidewater-co")!;
        Check(log, page.ShowMine && page.ShowAccountChips && page.AccountChips.Count == 3 && page.AccountChips[0].IsAll && page.AccountChips.Count(c => c.IsOn) == 1
                   && page.AccountChips.Single(c => c.IsOn).Login == "tidewater-co" && page.IsOneView,
            $"two accounts: a chip for all of them and one each, @tidewater-co's on ({string.Join(" | ", page.AccountChips.Select(c => c.Text + (c.IsOn ? " (on)" : "")))})");
        Check(log, page.Repos.Count == 3 && page.LoginText == "@tidewater-co" && page.Name == "Tidewater Co" && page.Repos.Count(r => r.ShowOwner) == 1,
            $"one account's page: {page.Name} {page.LoginText}, {page.Repos.Count} repositories, only the organization's says whose it is");

        await page.ShowAccountCommand.ExecuteAsync("");
        await Task.Delay(300);
        var tiles = page.Tiles.ToDictionary(t => t.Label, t => t.Value);
        Check(log, page.IsAllView && page.Name == "All accounts" && page.AccountAvatars.Count == 2 && page.Repos.Count == 6 && page.Repos.All(r => r.ShowOwner)
                   && page.AccountChips[0].IsOn,
            $"all accounts together: {page.Repos.Count} repositories, each saying whose it is ({page.LoginText})");
        Check(log, tiles.GetValueOrDefault("Repositories") == "6" && tiles.GetValueOrDefault("Contributions") == "200" && page.Events.Count == 3,
            $"the tiles add up ({tiles.GetValueOrDefault("Repositories")} repositories, {tiles.GetValueOrDefault("Contributions")} contributions) and the feed has both, a shared push once ({page.Events.Count})");
        Check(log, page.StatusText.Contains("@harbour-dev: Checked", StringComparison.Ordinal) && page.StatusText.Contains("@tidewater-co: Checked", StringComparison.Ordinal)
                   && page.TokenText == "Each with its own token." && page.LatelyNote.StartsWith("What happened on your profiles", StringComparison.Ordinal),
            $"the status line speaks of each: {page.StatusText} · {page.TokenText}");

        await page.TogglePinAsync("tidewater-co/lighthouse");
        Check(log, tide.Pinned.Contains("tidewater-co/lighthouse") && !harbour.Pinned.Contains("tidewater-co/lighthouse") && page.Repos[0].Repo.FullName == "tidewater-co/lighthouse" && page.Repos[0].IsPinned,
            "a pin in the shared list belongs to the repository's own account, and lifts it to the top");
        await page.SaveNoteAsync("harbour-dev/alpha", "Ships on Fridays");
        Check(log, harbour.Notes.ContainsKey("harbour-dev/alpha") && !tide.Notes.ContainsKey("harbour-dev/alpha"), "a note is kept with the repository's account");
        page.Search = "fridays";
        await Task.Delay(200);
        Check(log, page.Repos.Count == 1 && page.Repos[0].Repo.Name == "alpha", $"the shared list finds it by its note ({page.Repos.Count})");
        page.Search = "";

        page.SetEveryCommand.Execute("15");
        Check(log, harbour.EveryMinutes == 15 && tide.EveryMinutes == 15, "while all are shown, how often to check is set for every account");
        page.Notify = false;
        Check(log, !harbour.Notify && !tide.Notify, "and so is whether to say what's new");
        page.Notify = true;
        await page.ShowAccountCommand.ExecuteAsync("harbour-dev");
        page.SetEveryCommand.Execute("60");
        Check(log, harbour.EveryMinutes == 60 && tide.EveryMinutes == 15 && page.IsOneView && page.Repos.Count == 4 && page.DisconnectText == "Disconnect @harbour-dev",
            $"with one account shown, only its own ({page.DisconnectText})");
        page.SetEveryCommand.Execute("30");
        await page.ShowAccountCommand.ExecuteAsync("tidewater-co");
        page.SetEveryCommand.Execute("30");

        // adding one from the page
        page.AddAccountCommand.Execute(null);
        await Task.Delay(300);
        Check(log, page.ShowConnect && page.ConnectTitle == "Add a GitHub account" && page.ConnectButton == "Add" && !page.IsFirstConnect && page.CanCancelChange && page.LoginInput.Length == 0,
            $"Add another GitHub account opens the card for it: “{page.ConnectTitle}”, {page.ConnectButton} and Cancel");
        page.CancelChangeCommand.Execute(null);
        Check(log, page.ShowMine && page.LoginText == "@tidewater-co", "Cancel goes back to the account shown");
        page.AddAccountCommand.Execute(null);
        page.LoginInput = "TIDEWATER-CO";
        page.TokenInput = "tok-tide";
        await page.ConnectCommand.ExecuteAsync(null);
        Check(log, page.ShowConnect && page.ConnectError.Contains("connected already", StringComparison.Ordinal) && github.Accounts.Count == 2, $"the same account again: {page.ConnectError}");
        page.LoginInput = "https://github.com/sea-glass";
        page.TokenInput = "";
        await page.ConnectCommand.ExecuteAsync(null);
        await Task.Delay(300);
        Check(log, page.ShowMine && github.Accounts.Count == 3 && page.AccountChips.Count == 4 && page.LoginText == "@sea-glass" && page.Repos.Count == 1 && page.ConnectError.Length == 0
                   && page.TokenText.StartsWith("Public repositories only", StringComparison.Ordinal),
            $"an account without a token, from its profile's link: {page.LoginText}, {page.Repos.Count} repository, {page.AccountChips.Count} chips ({page.ConnectError})");
        page.ChangeConnectionCommand.Execute(null);
        Check(log, page.ShowConnect && page.ConnectTitle == "Token or profile of @sea-glass" && page.ConnectButton == "Save" && page.LoginInput == "sea-glass",
            $"Token or profile… changes the account shown: “{page.ConnectTitle}”");
        page.TokenInput = "tok-wrong";
        await page.ConnectCommand.ExecuteAsync(null);
        Check(log, page.ShowConnect && page.ConnectError.Contains("didn't accept", StringComparison.Ordinal) && github.Find("sea-glass")?.Token == "", $"a token GitHub refuses changes nothing: {page.ConnectError}");
        page.CancelChangeCommand.Execute(null);

        // a repository of an account that isn't shown, from elsewhere (a toast's Open, a link)
        page = await GitHubPage200Async(vm, "tidewater-co/buoy");
        await Until(() => page.Selected?.FullName == "tidewater-co/buoy", 40);
        Check(log, page.Selected?.FullName == "tidewater-co/buoy" && page.LoginText == "@tidewater-co" && page.IsOneView,
            $"@tidewater-co's repository opened from elsewhere brings that account up ({page.LoginText}, {page.Selected?.FullName})");
        await page.ShowAccountCommand.ExecuteAsync("");
        page = await GitHubPage200Async(vm, "harbour-dev/alpha");
        await Until(() => page.Selected?.FullName == "harbour-dev/alpha", 40);
        Check(log, page.IsAllView && page.Selected?.FullName == "harbour-dev/alpha", "while all are shown, it opens among them");
        page = await GitHubPage200Async(vm, "connect");
        Check(log, page.ShowConnect && page.ConnectTitle == "Add a GitHub account", "the dashboard's Connect asks for another account when there are some");
        page.CancelChangeCommand.Execute(null);

        // disconnecting one from the page
        await page.ShowAccountCommand.ExecuteAsync("sea-glass");
        var asking = page.DisconnectCommand.ExecuteAsync(null);
        var ask = await Dialog1411<ConfirmDialogViewModel>();
        Check(log, ask?.Title == "Disconnect @sea-glass?" && ask.Message.Contains("other accounts stay", StringComparison.Ordinal), $"Disconnect asks about that account only: “{ask?.Title}” {ask?.Message}");
        ask?.ConfirmCommand.Execute(null);
        await asking;
        await Task.Delay(300);
        Check(log, github.Accounts.Count == 2 && github.Find("sea-glass") == null && page.ShowMine && page.AccountChips.Count == 3 && page.IsOneView,
            $"…and takes only it ({string.Join(", ", github.Accounts.Select(a => a.Login))}; {page.LoginText} shown)");
    }

    // ===== the dashboard =====

    private static async Task Widget200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var github = await Two200Async();
        var tide = github.Find("tidewater-co")!;
        if (!tide.Pinned.Contains("tidewater-co/lighthouse")) tide.Pinned.Add("tidewater-co/lighthouse");
        await github.SaveAccountsAsync();
        var dash = await PageAsync<DashboardViewModel>(vm, "Dashboard", wait: 1200);
        if (dash.HiddenWidgets.FirstOrDefault(w => w.Key == "github") is { } hidden) dash.ShowWidgetCommand.Execute(hidden);
        await dash.RefreshAsync();
        await Task.Delay(500);
        var gh = dash.Widgets.OfType<GitHubWidget>().First();
        Check(log, gh.IsConnected && gh.Login == "harbour-dev · tidewater-co" && gh.Caption.StartsWith("2 accounts · 5 repositories", StringComparison.Ordinal),
            $"the GitHub widget: {gh.Login} — {gh.Caption}");
        Check(log, gh.Repos.Count == 5 && gh.Repos[0].FullName == "tidewater-co/lighthouse" && gh.Repos[0].IsPinned && gh.Repos.Any(r => r.Repo.Owner == "harbour-dev") && gh.Repos.All(r => !r.Repo.Fork),
            $"its repositories come from both accounts, @tidewater-co's pin first, no forks: {string.Join(", ", gh.Repos.Select(r => r.FullName))}");
        Check(log, gh.Releases.Any(r => r.Tag == "v3.0") && gh.Releases.Any(r => r.Tag.StartsWith("v1.", StringComparison.Ordinal)), $"and both accounts' releases: {string.Join(", ", gh.Releases.Select(r => r.Tag))}");
    }

    // ===== pictures =====

    private static byte[] Avatar200(string letter, Color a, Color b)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(a, b, 45), null, new Rect(0, 0, 160, 160));
            var ft = new FormattedText(letter, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), 84, new SolidColorBrush(Colors.White), 1);
            dc.DrawText(ft, new Point((160 - ft.Width) / 2, (160 - ft.Height) / 2));
        }
        var rtb = new RenderTargetBitmap(160, 160, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    private static async Task Look200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var github = await Two200Async();
        var settings = Svc<SettingsService>().Current;
        // the made-up GitHub has no pictures: these stand in
        void Face(string login, string letter, Color a, Color b)
        {
            if (github.Find(login) is { } x && github.SnapshotOf(x).Profile is { } p) p.Avatar = Avatar200(letter, a, b);
        }
        Face("harbour-dev", "H", Color.FromRgb(0x0F, 0x76, 0x6E), Color.FromRgb(0x2D, 0xD4, 0xBF));
        Face("tidewater-co", "T", Color.FromRgb(0xB4, 0x53, 0x09), Color.FromRgb(0xFB, 0xBF, 0x24));
        var tide = github.Find("tidewater-co")!;
        if (!tide.Pinned.Contains("tidewater-co/lighthouse")) tide.Pinned.Add("tidewater-co/lighthouse");
        await github.ShowAsync("");
        var page = await GitHubPage200Async(vm);
        page.SetSectionCommand.Execute("mine");
        page.Search = "";
        page.Selected = null;
        await Task.Delay(900);
        Capture(window, Path.Combine(dir, "github-all.png"));
        await page.ShowAccountCommand.ExecuteAsync("tidewater-co");
        await Task.Delay(800);
        Capture(window, Path.Combine(dir, "github-one.png"));
        page.AddAccountCommand.Execute(null);
        await Task.Delay(800);
        Capture(window, Path.Combine(dir, "github-add.png"));
        page.CancelChangeCommand.Execute(null);
        await page.ShowAccountCommand.ExecuteAsync("");
        var theme = settings.Theme;
        settings.Theme = "graphite";
        await Task.Delay(1200);
        Capture(window, Path.Combine(dir, "github-all-dark.png"));
        await page.ShowAccountCommand.ExecuteAsync("harbour-dev");
        await Task.Delay(800);
        Capture(window, Path.Combine(dir, "github-one-dark.png"));
        settings.Theme = theme;
        await Task.Delay(800);
        Check(log, new[] { "github-all", "github-one", "github-add", "github-all-dark", "github-one-dark" }.All(n => File.Exists(Path.Combine(dir, n + ".png"))),
            "pictures: all accounts, one, adding one, and both dark");
    }
}
#endif
