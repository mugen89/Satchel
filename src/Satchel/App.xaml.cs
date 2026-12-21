using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Markup;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Data;
using Satchel.Security;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    private Mutex? _instanceMutex;
    private EventWaitHandle? _activateSignal;
    private bool _ownsMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
#if DEBUG
        // Rendering-cost tests: compare against WPF's software renderer.
        if (e.Args.Contains("--debug-software", StringComparer.OrdinalIgnoreCase))
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
#endif

        try
        {
            AppPaths.Initialize(e.Args);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"{AppInfo.Name} can't create its data folder next to the app.\n\n{ex.Message}\n\n" +
                            "Make sure the drive isn't write-protected.", AppInfo.Name, MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        // Started by an update (or a restore): wait for the previous copy to close, then tidy up after the update.
        UpdateService.PrepareStartup(e.Args);

        if (!AcquireSingleInstance())
        {
            Shutdown(0);
            return;
        }
        // Temporary copies of vault files an app was still holding when Satchel last closed.
        FileVault.CleanupTemp();

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log(args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) => { Log(args.Exception); args.SetObserved(); };

        var services = new ServiceCollection();
        services.AddSingleton<DataStore>();
        services.AddSingleton<SettingsService>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<SessionService>();
        services.AddSingleton<DialogService>();
        services.AddSingleton<ToastService>();
        services.AddSingleton<NotificationService>();
        services.AddSingleton<BackupService>();
        services.AddSingleton<ReminderService>();
        services.AddSingleton<SeedService>();
        services.AddSingleton<SearchService>();
        services.AddSingleton<PinService>();
        services.AddSingleton<TagService>();
        // 2.0.0: what went stale, once a month
        services.AddSingleton<CleanupService>();
        services.AddSingleton<AutoPayService>();
        // 2.0.0: notes, projects and boards from a template
        services.AddSingleton<TemplateService>();
        services.AddSingleton<WebService>();
        services.AddSingleton<VideoFeedService>();
        services.AddSingleton<PrivacyService>();
        services.AddSingleton<TimerService>();
        services.AddSingleton<MusicService>();
        // 1.5.15: the tracks' pictures, and the player in a window of its own
        services.AddSingleton<MusicCovers>();
        services.AddSingleton<VideoThumbs>();
        services.AddSingleton<MusicWindowService>();
        // 2.0.0: any tab in its own window
        services.AddSingleton<TabWindowService>();
        services.AddSingleton<PodcastService>();
        services.AddSingleton<WeatherService>();
        services.AddSingleton<FeedService>();
        services.AddSingleton<DashboardProfileService>();
        services.AddSingleton<KeyBindingService>();
        services.AddSingleton<UpdateService>();
        services.AddSingleton<MiniPlayerService>();
        services.AddSingleton<Ledger>();
        services.AddSingleton<FileVault>();
        services.AddSingleton<Services.Poker.GambleFx>();
        services.AddSingleton<GambleService>();
        services.AddSingleton<Services.Poker.SpinImportService>();
        services.AddSingleton<MarketData>();
        services.AddSingleton<StockService>();
        services.AddSingleton<LedgerLinks>();
        services.AddSingleton<SteamStatsService>();
        services.AddSingleton<VideoDownloadService>();
        // 2.0.0 (46): sites read with your browser's sign-in, as you allowed
        services.AddSingleton<Services.Downloads.SiteSignIns>();
        services.AddSingleton<MailService>();
        services.AddSingleton<GitHubService>();
        // 1.5.19: holidays, for the calendars and the Today page
        services.AddSingleton<HolidayService>();
        services.AddSingleton<CalendarMoves>();
        // 2.0.0: Invoicing (issuers, clients, invoices; their PDFs go to the File vault)
        services.AddSingleton<InvoiceService>();
        // 2.0.0: Home & car (things, vehicles, their jobs and their log; receipts go to the File vault)
        services.AddSingleton<HomeService>();
        // 2.0.0: Meals (the week's meals from the Recipe book, its shopping list, what the basket cost)
        services.AddSingleton<MealService>();
        // 2.0.0: Habits (the days each habit was done: from the tab, Today or a reminder)
        services.AddSingleton<HabitService>();
        // 2.0.0: Highlights (every highlight and quote read together; the day's few for Today; cheat sheets' marked rows)
        services.AddSingleton<HighlightService>();
        services.AddSingleton<AudiobookService>();
        // 2.0.0: Satchel in the tray, and quick capture (a note or a task from any app)
        services.AddSingleton<TrayService>();
        services.AddSingleton<CaptureService>();
        services.AddSingleton<LinkService>();
        services.AddSingleton<WorldService>();
        services.AddSingleton<HealthService>();
        services.AddSingleton<EpisodeService>();
        services.AddSingleton<SidePaneService>();
        // 1.5.11: Software's scripts, run from the tab and from the dashboard alike
        services.AddSingleton<ScriptRunner>();
        services.AddSingleton<MainWindowViewModel>();
        Services = services.BuildServiceProvider();

        try
        {
            DatabaseInitializer.Initialize(Services.GetRequiredService<DataStore>());
        }
        catch (Exception ex)
        {
            Log(ex);
            MessageBox.Show($"The database at\n{AppPaths.DatabasePath}\ncouldn't be opened.\n\n{ex.Message}", AppInfo.Name,
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        var settings = Services.GetRequiredService<SettingsService>();
        settings.Load();
        ApplyCulture(settings.Current.Culture, initial: true);
        settings.Changed += name => { if (name == nameof(AppSettings.Culture)) ApplyCulture(settings.Current.Culture, initial: false); };
        var theme = Services.GetRequiredService<ThemeService>();
        theme.Apply(settings.Current);
        settings.Changed += name =>
        {
            if (name is nameof(AppSettings.Theme) or nameof(AppSettings.Accent) or nameof(AppSettings.FontFamily) or
                nameof(AppSettings.CornerRadius) or nameof(AppSettings.AnimationsEnabled) or nameof(AppSettings.CardShadows))
                theme.Apply(settings.Current);
        };

        Services.GetRequiredService<DataStore>().Failed += ex => Log(ex);
        // Timers ring and music plays in the background, even on the lock screen.
        Services.GetRequiredService<TimerService>();
        Services.GetRequiredService<PrivacyService>();

        var window = new MainWindow { DataContext = Services.GetRequiredService<MainWindowViewModel>() };
        MainWindow = window;
        window.Show();
        // 2.0.0: the tray's icon (if you keep Satchel there) and the quick-capture keys; toasts by the clock while it's there
        Views.CornerToastWindow.Attach(Services.GetRequiredService<ToastService>());
        Services.GetRequiredService<TrayService>().Start();
        SessionEnding += (_, _) => Quitting = true;

        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    public static CultureInfo SystemCulture { get; } = CultureInfo.CurrentCulture;

    /// <summary>2.0.0: Satchel is closing for real (with Keep Satchel in the tray on, closing its window only hides it).</summary>
    public static bool Quitting { get; set; }

    /// <summary>2.0.0: Quit Satchel — from the tray's menu, search, an update starting the new version, or Windows signing out.</summary>
    public static void Quit()
    {
        Quitting = true;
        if (Current?.MainWindow is { } window) window.Close();
        else Current?.Shutdown();
    }

    /// <summary>Day/month names and date order follow this culture (English by default to match the UI).</summary>
    private static void ApplyCulture(string name, bool initial)
    {
        CultureInfo culture;
        try { culture = name == "system" ? SystemCulture : CultureInfo.GetCultureInfo(name); }
        catch (CultureNotFoundException) { culture = CultureInfo.GetCultureInfo("en-GB"); }
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.CurrentCulture = culture;
        if (initial)
        {
            // XAML StringFormat and spell checking use the element language; can only be set once per process.
            FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
                new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));
        }
    }

    private bool AcquireSingleInstance()
    {
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AppPaths.DataDirectory.ToUpperInvariant())))[..16];
        _instanceMutex = new Mutex(true, $"Satchel-{id}", out _ownsMutex);
        _activateSignal = new EventWaitHandle(false, EventResetMode.AutoReset, $"Satchel-Activate-{id}");
        if (!_ownsMutex)
        {
            // Another instance is using this data folder: bring it to the front instead.
            _activateSignal.Set();
            return false;
        }
        var signal = _activateSignal;
        var thread = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    signal.WaitOne();
                    Dispatcher.BeginInvoke(() => (MainWindow as MainWindow)?.BringToFront());
                }
                catch { return; }
            }
        }) { IsBackground = true, Name = "Satchel activation listener" };
        thread.Start();
        return true;
    }

    private async void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason != SessionSwitchReason.SessionLock) return;
        var settings = Services.GetRequiredService<SettingsService>();
        if (settings.Current.LockOnSessionLock)
            await Dispatcher.InvokeAsync(async () => await Services.GetRequiredService<SessionService>().LockAsync()).Task.Unwrap();
    }

    /// <summary>1.5.18: the database file isn't left open while the computer sleeps (a drive can be gone when it wakes up).</summary>
    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) _ = Services.GetRequiredService<DataStore>().LetGoAsync();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log(e.Exception);
        e.Handled = true;
        try
        {
            var message = e.Exception is IOException or SqliteException
                ? "Couldn't read or write the data file. Is the drive still connected?"
                : "Something went wrong: " + e.Exception.Message;
            Services?.GetService<ToastService>()?.Error(message);
        }
        catch
        {
            // ignore secondary failures
        }
    }

    public static void Log(Exception? ex) => Log(null, ex);

    public static void Log(string? context, Exception? ex)
    {
        if (ex == null) return;
        try
        {
            Directory.CreateDirectory(AppPaths.LogDirectory);
            var file = Path.Combine(AppPaths.LogDirectory, $"errors-{DateTime.Now:yyyy-MM}.log");
            var prefix = context == null ? "" : context + ": ";
            // The inner exceptions say what really went wrong (a XAML error's cause, a database error's SQL message).
            var inner = new StringBuilder();
            for (var e = ex.InnerException; e != null; e = e.InnerException) inner.Append($"  ← {e.GetType().Name}: {e.Message}\n");
            File.AppendAllText(file, $"[{DateTime.Now:u}] {prefix}{ex.GetType().Name}: {ex.Message}\n{inner}{ex.StackTrace}\n\n");
        }
        catch
        {
            // logging must never crash the app
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        // 2.0.0: the tray's icon goes and the quick-capture keys are given back
        try { Services?.GetService<TrayService>()?.Dispose(); } catch { }
        try { Services?.GetService<SettingsService>()?.SaveNow(); } catch { }
        // 1.5.11: scripts still running inside Satchel end with it (what they started too)
        try { Services?.GetService<ScriptRunner>()?.StopAll(); } catch { }
        // 1.5.15: downloaded videos deleted a moment ago go for good
        try { Services?.GetService<VideoDownloadService>()?.PurgeAside(); } catch { }
        try { Services?.GetService<FileVault>()?.StopWatching(); } catch { }
        FileVault.CleanupTemp();
        SecureClipboard.ClearIfOurs();
        Crypto.Clear();
        // 1.5.18: the database stays open between two uses
        try { Services?.GetService<DataStore>()?.Close(TimeSpan.FromSeconds(10)); } catch { }
        SqliteConnection.ClearAllPools();
        if (_ownsMutex) { try { _instanceMutex?.ReleaseMutex(); } catch { } }
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }
}
