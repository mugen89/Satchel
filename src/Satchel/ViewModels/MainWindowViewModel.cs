using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Security;
using Satchel.Services;

namespace Satchel.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    private readonly IServiceProvider _services;
    private readonly SessionService _session;
    private readonly SettingsService _settings;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly ReminderService _reminders;
    private readonly NotificationService _notifications;
    private readonly BackupService _backups;
    private readonly VideoFeedService _videos;
    private readonly PrivacyService _privacy;
    private readonly FeedService _feeds;
    private readonly MailService _mail;
    private readonly StockService _stocks;
    private readonly LedgerLinks _links;

    public MainWindowViewModel(IServiceProvider services, SessionService session, SettingsService settings,
        DialogService dialogs, ToastService toasts, ReminderService reminders, BackupService backups, VideoFeedService videos,
        PrivacyService privacy, MusicService music, TimerService timers, FeedService feeds, MiniPlayerService mini, MailService mail, StockService stocks, LedgerLinks links,
        GitHubService github, LinkService linkService, ScriptRunner scripts, MusicWindowService musicWindow, NotificationService notifications,
        TrayService tray, CaptureService capture, TagService tags)
    {
        // 2.0.0: bills that paid themselves (or were taken back): the pages that show them read them again
        var autoPay = services.GetRequiredService<AutoPayService>();
        autoPay.Changed += () => Shell?.OutsideChange("Subscriptions", "Payments", "MoneyEntries");
        autoPay.SaveFirst = () => Shell?.FlushAsync() ?? Task.CompletedTask;
        // 2.0.0: Open on news, a reminder or a timer — in its toast or later in the bell
        _notifications = notifications;
        notifications.OpenRequested += OpenPage;
        notifications.BellRequested += OpenBell;
        // 2.0.0: Satchel in the tray, and quick capture from any app
        Tray = tray;
        Capture = capture;
        tray.OpenRequested += TabWindowService.ShowMain;
        tray.CaptureRequested += (kind, from) => capture.Open(kind, from);
        tray.LockRequested += () => _ = LockAsync();
        tray.QuitRequested += App.Quit;
        // what quick capture saved shows in the tabs that are open (Notes, Tasks, the dashboard, Today…)
        capture.Saved += saved => Shell?.OutsideChange(saved.IsTask ? "Tasks" : "Notes");
        reminders.UnlockRequested += TabWindowService.ShowMain;
        // 1.5.15: the detached music player's "Open Music"
        MusicWindow = musicWindow;
        musicWindow.OpenRequested += () =>
        {
            (System.Windows.Application.Current?.MainWindow as MainWindow)?.BringToFront();
            Shell?.NavigateTo("Music");
        };
        // 1.5.5: a link in a note (or a board note, a document, the graph) opens what it points at
        linkService.OpenRequested += (page, id) => Shell?.NavigateTo(page, id);
        // 2.0.0: a tag anywhere opens its page, with everything that has it (Ctrl+click: beside)
        tags.OpenRequested += OpenTag;
        // 1.5.11: a finished script's "Show" (from the dashboard too) opens it in Software, with its output
        scripts.OpenRequested += id => OpenPage("Software", id);
        // 1.5.3: the projects you follow with news since you last looked — a badge on GitHub
        _github = github;
        github.FollowingChanged += () => System.Windows.Application.Current?.Dispatcher.BeginInvoke(BadgeGitHub);
        _stocks = stocks;
        _links = links;
        _links.OpenRequested += OpenPage;
        _mail = mail;
        _mail.UnreadChanged += count => Shell?.SetBadge("Mail", count);
        _mail.OpenRequested += target => OpenPage("Mail", target);
        _privacy = privacy;
        Mini = mini;
        // The mini player's "back to Satchel": the main window comes forward and the Videos page continues the video.
        mini.ExpandRequested += (video, at) =>
        {
            (System.Windows.Application.Current?.MainWindow as MainWindow)?.BringToFront();
            Shell?.NavigateTo("Videos", new VideoResume(video.Id, at));
        };
        _feeds = feeds;
        _feeds.UnreadChanged += count => Shell?.SetBadge("Feeds", count);
        Music = music;
        Timers = timers;
        _services = services;
        _session = session;
        _settings = settings;
        _dialogs = dialogs;
        _toasts = toasts;
        _reminders = reminders;
        _backups = backups;
        _videos = videos;

        MainDialogs = new ListCollectionView(_dialogs.Dialogs) { Filter = o => o is DialogViewModel { Place: null } };
        MainToasts = new ListCollectionView(_toasts.Toasts) { Filter = o => o is ToastViewModel { Place: null } };
        _session.Unlocked += OnUnlocked;
        _session.Locked += OnLocked;
        SecureClipboard.Copied += message => _toasts.Show(message, ToastKind.Success, durationMs: 1800);
        _currentView = CreateLock();
        // 2.0.0: locked from the start — a reminder falling due is still said (when, not what)
        if (session.IsSetUp) _reminders.StartLocked();
    }

    /// <summary>2.0.0: the tray's icon and the quick-capture keys.</summary>
    public TrayService Tray { get; }
    public CaptureService Capture { get; }

    /// <summary>A toast's Open (a link, a finished script…) asks for a tab: with Satchel in the tray its window comes back first.</summary>
    private void OpenTag(string name, bool beside)
    {
        if (Shell is not { } shell || !shell.CanOpen("Tags")) return;
        if (beside && shell.FindNav("Tags") is { CanBeBeside: true }) _ = shell.OpenBesideAsync("Tags", name);
        else OpenPage("Tags", name);
    }

    private void OpenPage(string page, object? parameter)
    {
        if (Core.WindowPlaces.MainHidden) TabWindowService.ShowMain();
        Shell?.NavigateTo(page, parameter);
    }

    /// <summary>2.0.0: Satchel goes to the tray — what's half-typed is saved (its windows, players and tabs stay as they are).</summary>
    public async Task SaveForTrayAsync()
    {
        if (Shell != null) await Shell.FlushAsync();
        await _notifications.FlushAsync();
        _settings.SaveNow();
    }

    /// <summary>2.0.0: the window went to the tray: locked if you lock Satchel as it's minimized, and said once where Satchel is now.</summary>
    public async Task OnHiddenAsync()
    {
        if (_settings.Current.LockOnMinimize && IsUnlocked) await LockAsync();
        if (_settings.Current.TrayNoticeShown) return;
        _settings.Current.TrayNoticeShown = true;
        _settings.ScheduleSave();
        _toasts.ShowFor(null, "Satchel is still running — its icon is by the clock (or under the ^ beside it). Click it to open Satchel again, or right-click it to quit.",
            ToastKind.Info, null, 12000, "In the tray");
    }

    public AppSettings Settings => _settings.Current;
    public MusicService Music { get; }
    public MusicWindowService MusicWindow { get; }
    public MiniPlayerService Mini { get; }
    public TimerService Timers { get; }
    public ObservableCollection<DialogViewModel> Dialogs => _dialogs.Dialogs;
    public ObservableCollection<ToastViewModel> Toasts => _toasts.Toasts;
    /// <summary>The main window's own dialogs and toasts (a tab in its own window shows its own, 2.0.0).</summary>
    public ICollectionView MainDialogs { get; }
    public ICollectionView MainToasts { get; }

    [ObservableProperty] private object? _currentView;
    [ObservableProperty] private CommandPaletteViewModel? _palette;

    public ShellViewModel? Shell => CurrentView as ShellViewModel;
    public bool IsUnlocked => CurrentView is ShellViewModel;

    partial void OnCurrentViewChanged(object? value)
    {
        OnPropertyChanged(nameof(Shell));
        OnPropertyChanged(nameof(IsUnlocked));
    }

    private LockViewModel CreateLock() => ActivatorUtilities.CreateInstance<LockViewModel>(_services);

    private readonly GitHubService _github;

    /// <summary>GitHub's badge: how many of the projects you follow have news (1.5.3).</summary>
    // 2.0.0: a snoozed project's news don't count
    private void BadgeGitHub() => Shell?.SetBadge("GitHub", _github.Following.Items.Count(f => GitHubUpdates.HasNews(f, DateTime.Now)));

    private async void OnUnlocked()
    {
        _privacy.OnUnlocked();
        _ = _services.GetRequiredService<HolidayService>().LoadAsync();
        var shell = ActivatorUtilities.CreateInstance<ShellViewModel>(_services);
        shell.PaletteRequested += OpenPalette;
        CurrentView = shell;
        // 2.0.0: the streaks of the repeating tasks there are — counted once, from the ones done before (before a page shows them)
        try { await TaskRepeat.CountStreaksFromHistoryAsync(_services.GetRequiredService<Data.DataStore>()); }
        catch (Exception ex) { App.Log("Tasks: counting the streaks", ex); }
        await shell.StartAsync();
        // 2.0.0: what's been in Recently deleted for 30 days goes for good
        _ = PurgeBinAsync();
        _reminders.StopLocked();
        _reminders.Start();
        _videos.Start();
        _feeds.Start();
        _mail.Start();
        _stocks.Start();
        _links.Start();
        // 2.0.0: once a month, what went stale (a note in the bell)
        _services.GetRequiredService<CleanupService>().Start();
        // 2.0.0: bills and subscriptions on auto-pay pay themselves on their due date
        _services.GetRequiredService<AutoPayService>().Start();
        BadgeGitHub();
        _ = _backups.AutoBackupIfDueAsync();
        _ = AfterUnlockUpdatesAsync();
    }

    private async Task PurgeBinAsync()
    {
        try { await _services.GetRequiredService<Data.DataStore>().PurgeBinAsync(); }
        catch (Exception ex) { App.Log("Recently deleted: letting old things go", ex); }
        // 2.0.0: and what's been in Recently changed for 30 days
        try { await _services.GetRequiredService<Data.DataStore>().PurgeRecentAsync(); }
        catch (Exception ex) { App.Log("Recently changed: letting old changes go", ex); }
    }

    private bool _updateNoticeShown;
    private string? _notifiedVersion;
    /// <summary>Satchel asked GitHub during this run (the first unlock after opening it always does, 1.5.9).</summary>
    private bool _checkedThisRun;

    /// <summary>
    /// "Updated to …" once after an update; otherwise a quiet check for a newer version — each time Satchel is opened (1.5.9;
    /// it was once a day), then once a day for as long as it stays open. A version found shows on the dashboard's greeting.
    /// </summary>
    private async Task AfterUnlockUpdatesAsync()
    {
        try
        {
            var updates = _services.GetService(typeof(UpdateService)) as UpdateService;
            if (updates == null) return;
            if (UpdateService.JustUpdated is { } done && !_updateNoticeShown)
            {
                _updateNoticeShown = true;
                _checkedThisRun = true; // this run is the new version
                _toasts.Show($"Updated to {Core.AppInfo.Name} {done.To}. Everything you had is still here.", ToastKind.Success, "What's new",
                    () => Shell?.NavigateTo("Settings", "Updates"), durationMs: 10000);
                return;
            }
            var s = _settings.Current;
            if (!s.CheckUpdatesOnStart || updates.CannotCheckReason != null) return;
            ReleaseInfo? found = updates.AvailableUpdate;
            if (!_checkedThisRun || s.LastUpdateCheck is not { } last || DateTime.Now - last > TimeSpan.FromHours(20))
            {
                await Task.Delay(TimeSpan.FromSeconds(3)); // let the start settle first
                if (Shell == null) return;
                _checkedThisRun = true;
                var result = await updates.CheckAsync();
                found = result.Ok ? result.Available : found;
            }
            if (found != null && Shell != null && _notifiedVersion != found.VersionText)
            {
                _notifiedVersion = found.VersionText;
                _notifications.Notify(NotificationSort.News, $"{Core.AppInfo.Name} {found.VersionText} is available.", page: "Settings", parameter: "Updates",
                    openText: "See what's new", durationMs: 10000);
            }
        }
        catch (Exception ex)
        {
            App.Log("Update check after unlock", ex);
        }
    }

    /// <summary>"Show" on the toast after quiet hours: the main window comes forward with the bell open (2.0.0).</summary>
    private void OpenBell()
    {
        if (Shell == null) return;
        TabWindowService.ShowMain();
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => _notifications.IsBellOpen = true, System.Windows.Threading.DispatcherPriority.Input);
    }

    private void OnLocked()
    {
        _reminders.Stop();
        _reminders.StartLocked();
        _services.GetRequiredService<HolidayService>().Clear();
        _videos.Stop();
        _feeds.Stop();
        _mail.Stop();
        _stocks.Stop();
        _links.Stop();
        _services.GetRequiredService<CleanupService>().Stop();
        _services.GetRequiredService<AutoPayService>().Stop();
        Palette = null;
        // Cancel every open dialog (removal is animated/async, so iterate over a snapshot).
        foreach (var dialog in _dialogs.Dialogs.ToList()) dialog.Cancel();
        _dialogs.Dialogs.Clear();
        // Nor is what was just done (1.5.15): a song's or a note's name doesn't stay on the lock screen, and Undo couldn't work there.
        foreach (var toast in _toasts.Toasts.ToList()) toast.Dismiss();
        if (CurrentView is ShellViewModel shell)
        {
            shell.PaletteRequested -= OpenPalette;
            shell.Dispose();
        }
        CurrentView = CreateLock();
        GC.Collect();
    }

    public void OpenPalette()
    {
        if (Shell == null) return;
        if (Palette != null) { Palette = null; return; }
        var vm = ActivatorUtilities.CreateInstance<CommandPaletteViewModel>(_services, Shell, this);
        vm.CloseRequested += () => Palette = null;
        Palette = vm;
    }

    public async Task LockAsync() => await _session.LockAsync();

    /// <summary>Ctrl+Shift+T: "25 Focus", "10m", "1h30 Bread"…</summary>
    public async Task StartTimerPromptAsync()
    {
        var text = await _dialogs.PromptAsync("Start a timer", "How long? For example 25, 10m, 1h30 or 90s — add a label after a space: “25 Focus”.",
            "", "25 Focus", "Start");
        if (string.IsNullOrWhiteSpace(text)) return;
        var parts = text.Trim().Split(' ', 2);
        var duration = TimerService.ParseDuration(parts[0]);
        var label = parts.Length > 1 ? parts[1] : "";
        if (duration == null && parts.Length > 1 && TimerService.ParseDuration(text) is { } whole) { duration = whole; label = ""; }
        if (duration == null) { _toasts.Warning("Couldn't read that duration — try 25, 10m or 1h30"); return; }
        var timer = Timers.Start(duration.Value.TotalSeconds, label);
        _toasts.Show($"{timer.Label} — rings at {Core.Format.Time(DateTime.Now + duration.Value)}", ToastKind.Success, "Open", () => Shell?.NavigateTo("Clock"), durationMs: 3000);
    }

    public async Task FlushAsync()
    {
        // The mini player saves your place before Satchel closes.
        if (Mini.IsOpen) await Mini.CloseAsync();
        MusicWindow.CloseForExit();
        if (Shell != null) await Shell.FlushAsync();
        await _notifications.FlushAsync();
        // tabs in their own windows: their places are kept, and they open again next time
        _services.GetRequiredService<TabWindowService>().CloseForExit();
    }
}
