using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;
using Satchel.Security;

namespace Satchel.Services;

public sealed class WidgetState
{
    public string Key { get; set; } = "";
    public bool Visible { get; set; } = true;
    /// <summary>Width in dashboard columns.</summary>
    public int Span { get; set; } = 1;
    /// <summary>Fixed height in pixels; 0 = as tall as the content.</summary>
    public double Height { get; set; }
}

/// <summary>A named dashboard setup (which widgets, their order and size). With an icon it gets a shortcut in the top bar.</summary>
public sealed class DashboardProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Main";
    /// <summary>Icon glyph, or empty for none.</summary>
    public string Icon { get; set; } = "";
    public List<WidgetState> Layout { get; set; } = [];
}

/// <summary>A clock on the dashboard / Clock page.</summary>
public sealed class WorldClock
{
    public string ZoneId { get; set; } = "";
    public string Label { get; set; } = "";
}

/// <summary>A countdown timer (kept in settings so it survives restarts).</summary>
public sealed class TimerState
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Label { get; set; } = "";
    public double Seconds { get; set; }
    /// <summary>When it rings (while running).</summary>
    public DateTime? EndsAt { get; set; }
    /// <summary>Seconds left while paused.</summary>
    public double Remaining { get; set; }
}

public sealed class StopwatchState
{
    public DateTime? StartedAt { get; set; }
    public double ElapsedBefore { get; set; }
    public List<double> Laps { get; set; } = [];
}

/// <summary>A tab in its own window (2.0.0): where it was, and whether it's open (it opens again with Satchel).</summary>
public sealed class TabWindowPlacement
{
    public string Key { get; set; } = "";
    public bool Open { get; set; }
    public WindowPlacement? Place { get; set; }
}

public sealed class WindowPlacement
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool Maximized { get; set; }
}

/// <summary>User preferences. Stored as plain JSON (they're needed before unlock, e.g. the theme).</summary>
public partial class AppSettings : ObservableObject
{
    // Appearance
    [ObservableProperty] private string _theme = "daylight";
    [ObservableProperty] private string? _accent;
    [ObservableProperty] private string _fontFamily = "Segoe UI Variable Text, Segoe UI";
    [ObservableProperty] private double _uiScale = 1.0;
    [ObservableProperty] private double _cornerRadius = 10;
    [ObservableProperty] private bool _animationsEnabled = true;
    [ObservableProperty] private bool _ambientEffects = true;
    [ObservableProperty] private bool _sidebarCollapsed;
    [ObservableProperty] private bool _cardShadows = true;

    // General
    [ObservableProperty] private string _userName = "";
    [ObservableProperty] private string _startPage = "Dashboard";
    [ObservableProperty] private bool _weekStartsMonday = true;
    [ObservableProperty] private bool _use24HourClock = true;
    [ObservableProperty] private string _dateFormat = "";
    /// <summary>"en-GB", "en-US" or "system" — language used for day/month names and date order.</summary>
    [ObservableProperty] private string _culture = "en-GB";
    [ObservableProperty] private bool _confirmDeletes = true;
    [ObservableProperty] private bool _showTasksInCalendar = true;
    [ObservableProperty] private bool _showBirthdaysInCalendar = true;
    /// <summary>1.5.19: holidays on the calendar, the Today page and the date pickers.</summary>
    [ObservableProperty] private bool _showHolidays = true;
    /// <summary>
    /// The calendar layers from the other tabs (<see cref="CalendarFeed.Layers"/>) turned on or off, as changes from their
    /// defaults: "-bills,+journal". Tasks and birthdays keep their own switches above.
    /// </summary>
    [ObservableProperty] private string _calendarLayers = "";
    [ObservableProperty] private bool _reminderSound = true;
    /// <summary>2.0.0: quiet hours — reminders and news wait in the bell until they end (no pop-up, sound or flash).</summary>
    [ObservableProperty] private bool _quietHours;
    /// <summary>"22:00" (invariant HH:mm); they can go past midnight.</summary>
    [ObservableProperty] private string _quietFrom = "22:00";
    [ObservableProperty] private string _quietTo = "07:00";
    /// <summary>Remind me this many days before a file, card or token expires (also a week before and on the day); 0 = never.</summary>
    [ObservableProperty] private int _expiryRemindDays = 30;
    /// <summary>2.0.0: closing the window leaves Satchel running in the tray (reminders, timers and checks go on).</summary>
    [ObservableProperty] private bool _keepInTray;
    /// <summary>2.0.0: the tray's "still running" note was shown (once).</summary>
    [ObservableProperty] private bool _trayNoticeShown;
    /// <summary>2.0.0: what the quick-capture keys open: "note" or "task" (the kind used last).</summary>
    [ObservableProperty] private string _captureKind = "note";
    /// <summary>2.0.0: once a month, a note in the bell when things went stale (the clean-up pass).</summary>
    [ObservableProperty] private bool _cleanupMonthly = true;
    /// <summary>2.0.0: the last clean-up pass (the page opened, or the monthly note); null = not yet (the first note a month on).</summary>
    [ObservableProperty] private DateTime? _cleanupLastAt;
    /// <summary>2.0.0: an outline beside long notes — their headings, to jump to (its ✕ turns it off; the note's ⋯ menu back on).</summary>
    [ObservableProperty] private bool _notesOutline = true;

    // Security
    [ObservableProperty] private int _autoLockMinutes = 10;
    [ObservableProperty] private int _clipboardClearSeconds = 30;
    [ObservableProperty] private bool _lockOnMinimize;
    [ObservableProperty] private bool _lockOnSessionLock = true;

    // Data
    [ObservableProperty] private bool _autoBackup = true;
    [ObservableProperty] private int _backupKeepCount = 10;
    [ObservableProperty] private DateTime? _lastBackupAt;

    // Privacy
    /// <summary>Show items marked private (they're hidden from every list, search and widget otherwise).</summary>
    [ObservableProperty] private bool _showPrivate;
    /// <summary>Hide private items again every time Satchel is unlocked.</summary>
    [ObservableProperty] private bool _hidePrivateOnUnlock = true;
    /// <summary>Ask for the master password before showing private items.</summary>
    [ObservableProperty] private bool _privateNeedsPassword;
    /// <summary>
    /// Comma-separated keys of tabs marked private. While private items are hidden, such a tab is left out of the sidebar,
    /// search and shortcuts, and everything in it is left out of the dashboard, Today, Insights and the other tabs.
    /// </summary>
    [ObservableProperty] private string _privateTabs = "";

    // Navigation & network
    /// <summary>Comma-separated page keys hidden from the sidebar.</summary>
    [ObservableProperty] private string _hiddenTabs = "";
    /// <summary>
    /// Gamble is off unless you turn it on (1.4.2): set once Gamble has been hidden the first time, so turning it on again sticks.
    /// </summary>
    [ObservableProperty] private bool _gambleOffApplied;
    /// <summary>1.5.0: mail and videos were switched to on demand once (the background checks slowed the app down).</summary>
    [ObservableProperty] private bool _onDemandApplied;
    /// <summary>Comma-separated page keys in the order chosen in Settings (empty = default order).</summary>
    [ObservableProperty] private string _tabOrder = "";
    [ObservableProperty] private bool _showSectionHeaders = true;
    /// <summary>Icons-only sidebar while the window is narrow (it comes back when the window is wide again).</summary>
    [ObservableProperty] private bool _autoCompactSidebar = true;
    /// <summary>Your own sidebar groups and which tab is in which (JSON, <see cref="Core.SidebarLayout"/>); "" = the built-in groups.</summary>
    [ObservableProperty] private string _sidebarGroups = "";
    /// <summary>Comma-separated sidebar sections folded away (their tabs are hidden until the header is clicked again).</summary>
    [ObservableProperty] private string _collapsedSections = "";
    /// <summary>1.5.9: comma-separated tab keys whose own side panel (filters, folders, list) is folded to a slim rail.</summary>
    [ObservableProperty] private string _foldedSidePanes = "";
    /// <summary>1.5.10: the Software tab's view last open ("all", "programs", "must"…).</summary>
    [ObservableProperty] private string _softwareFilter = "all";
    /// <summary>1.5.10: Home and Work were made once (deleting both doesn't bring them back).</summary>
    [ObservableProperty] private bool _softwarePlacesMade;
    /// <summary>1.5.11: the Software list as rows ("list") or as tiles with big icons ("icons").</summary>
    [ObservableProperty] private string _softwareLayout = "list";
    /// <summary>1.5.11: the size of Software's tiles: "small", "medium" or "large".</summary>
    [ObservableProperty] private string _softwareTileSize = "medium";
    /// <summary>1.5.11: the scripts on the dashboard's Scripts widget, in order (",4,9,").</summary>
    [ObservableProperty] private string _dashboardScripts = "";
    /// <summary>1.5.11: the Scripts widget as tiles ("tiles") or as rows ("list").</summary>
    [ObservableProperty] private string _dashboardScriptsLayout = "tiles";
    /// <summary>
    /// 1.5.12: the place each computer's Scripts widget shows, by computer name ("HOMEPC=3;WORKPC=all"); a computer that
    /// isn't in it shows the place it's at.
    /// </summary>
    [ObservableProperty] private string _dashboardScriptsPlace = "";
    /// <summary>1.5.12: the place Software shows the entries of (a place's id; "" = every place).</summary>
    [ObservableProperty] private string _softwarePlaceView = "";
    /// <summary>1.5.12: Software's list in groups by category ("category") or by place ("place").</summary>
    [ObservableProperty] private string _softwareGroupBy = "category";
    /// <summary>Master switch for everything that touches the internet (video feeds, link previews, book/game lookup).</summary>
    [ObservableProperty] private bool _onlineFeatures = true;

    // Updates (GitHub releases)
    /// <summary>"owner/name" of the GitHub repository with Satchel's releases; empty = the one built into the app.</summary>
    [ObservableProperty] private string _updateRepository = "";
    /// <summary>Look for a new version each time Satchel opens (1.5.9; it was once a day), after unlocking (needs online features).</summary>
    [ObservableProperty] private bool _checkUpdatesOnStart = true;
    [ObservableProperty] private DateTime? _lastUpdateCheck;

    // Videos
    /// <summary>0 = on demand (1.5.0, the default): when Videos opens (at most every half hour) or on F5; otherwise in the background.</summary>
    [ObservableProperty] private int _videoCheckMinutes;
    [ObservableProperty] private bool _videoHideShorts;
    [ObservableProperty] private bool _videoNotify = true;
    [ObservableProperty] private bool _videoPlayInApp = true;
    /// <summary>Block ads and trackers in the in-app YouTube players (videos, music, boards).</summary>
    [ObservableProperty] private bool _blockVideoAds = true;
    /// <summary>Theater mode: the video takes the whole width (the notes panel is hidden).</summary>
    [ObservableProperty] private bool _videoTheater;
    /// <summary>Playback speed of the in-app video players (0.25 – 2).</summary>
    [ObservableProperty] private double _videoSpeed = 1.0;
    /// <summary>When a video ends, play the next one in "Up next".</summary>
    [ObservableProperty] private bool _videoAutoplay;
    /// <summary>A video that's playing moves to the mini player when you leave the Videos tab.</summary>
    [ObservableProperty] private bool _videoMiniOnLeave = true;
    /// <summary>The mini player stays above other windows.</summary>
    [ObservableProperty] private bool _videoMiniOnTop = true;
    /// <summary>"none", "channel", "group" or "date".</summary>
    [ObservableProperty] private string _videoGroupBy = "none";
    /// <summary>"newest", "oldest", "title" or "channel".</summary>
    [ObservableProperty] private string _videoSort = "newest";
    /// <summary>Thumbnail size in the video grid: "S", "M" or "L".</summary>
    [ObservableProperty] private string _videoCardSize = "M";
    /// <summary>After 1.6.2: how Videos lists them — "grid" (cards), "list" (a line each) or "details" (with the description and its links).</summary>
    [ObservableProperty] private string _videoView = "grid";
    /// <summary>
    /// After 1.6.2: Videos' "Tidy up" — the rules last used, each on or off with its age in days (or how many a channel keeps).
    /// Saved, Watch later, downloaded, in a playlist, on a board, with notes and half-watched videos are never tidied.
    /// </summary>
    [ObservableProperty] private bool _videoTidySeen = true;
    [ObservableProperty] private int _videoTidySeenDays = 180;
    [ObservableProperty] private bool _videoTidyWatched = true;
    [ObservableProperty] private int _videoTidyWatchedDays = 365;
    [ObservableProperty] private bool _videoTidyNew;
    [ObservableProperty] private int _videoTidyNewDays = 60;
    [ObservableProperty] private bool _videoTidyShorts;
    [ObservableProperty] private int _videoTidyShortsDays = 30;
    [ObservableProperty] private bool _videoTidyPerChannel;
    [ObservableProperty] private int _videoTidyPerChannelKeep = 200;
    /// <summary>... and on its own, once a day, with those rules (off unless you turn it on); when it last did.</summary>
    [ObservableProperty] private bool _videoTidyAuto;
    [ObservableProperty] private DateTime? _videoTidyLastAuto;
    /// <summary>Where the mini player was last (physical pixels of its monitor's work area are checked before reuse).</summary>
    public WindowPlacement? VideoMiniWindow { get; set; }
    /// <summary>Where downloaded videos go: "" = "Downloads" next to the app; a relative path is relative to the app's folder.</summary>
    [ObservableProperty] private string _videoDownloadFolder = "";
    /// <summary>"1080", "720", "480", "360" or "audio".</summary>
    [ObservableProperty] private string _videoDownloadQuality = "1080";
    /// <summary>Ask for the quality every time (off = use the one above straight away).</summary>
    [ObservableProperty] private bool _videoDownloadAsk = true;

    // Mail
    /// <summary>Check for new mail every … minutes while Satchel is open and unlocked (0 = only when you refresh).</summary>
    /// <summary>0 = on demand (1.5.0, the default): when Mail opens (at most every two minutes) or on F5; otherwise in the background.</summary>
    [ObservableProperty] private int _mailCheckMinutes;
    [ObservableProperty] private bool _mailNotify = true;
    /// <summary>Pictures from the internet in messages load only when you ask (they can tell the sender you opened it).</summary>
    [ObservableProperty] private bool _mailLoadImages;
    /// <summary>The mailbox open last ("all" or "accountId:labelId").</summary>
    [ObservableProperty] private string _mailFolder = "all";

    // 1.4.4 tabs
    /// <summary>Recipe book: show amounts in metric ("metric"), US ("us") or as written ("").</summary>
    [ObservableProperty] private string _recipeUnits = "";
    /// <summary>2.0.0 Meals: the meals the week shows (comma-separated: Breakfast, Lunch, Dinner, Snack).</summary>
    [ObservableProperty] private string _mealSlots = "Breakfast,Lunch,Dinner";
    /// <summary>2.0.0 Meals: how many a meal is for, unless you say otherwise.</summary>
    [ObservableProperty] private int _mealServings = 2;
    /// <summary>2.0.0 Meals: what's usually at home (left off the shopping list, shown apart), comma-separated.</summary>
    [ObservableProperty] private string _mealStaples = "salt, pepper, black pepper, salt and pepper, water, сол, черен пипер, сол и черен пипер, вода";
    /// <summary>2.0.0 Meals: the Money group a basket goes under (0 = Groceries).</summary>
    [ObservableProperty] private int _mealBasketCategoryId;
    /// <summary>2.0.0 Meals: the part shown last ("Week", "List" or "Baskets").</summary>
    [ObservableProperty] private string _mealsSection = "Week";
    /// <summary>2.0.0 Meals: your own aisle for an ingredient (moved on the shopping list): ingredient → aisle.</summary>
    public Dictionary<string, string> MealAisles { get; set; } = [];
    /// <summary>Learning: the course whose study timer is running, and since when (it survives restarts).</summary>
    [ObservableProperty] private int _studyTimerCourse;
    [ObservableProperty] private DateTime? _studyTimerStart;
    /// <summary>Bucket list: show done items too.</summary>
    [ObservableProperty] private bool _bucketShowDone = true;
    /// <summary>Snippets: "Cards" or "List".</summary>
    [ObservableProperty] private string _snippetsView = "Cards";
    /// <summary>Learning's study goal (1.4.5): "day" (minutes a day), "week" (minutes a week) or "" for none.</summary>
    [ObservableProperty] private string _studyGoalKind = "";
    [ObservableProperty] private int _studyGoalMinutes = 30;
    /// <summary>Remind me in the evening when today's study (or the streak) is still open.</summary>
    [ObservableProperty] private bool _studyReminder = true;
    /// <summary>When that reminder comes ("20:00").</summary>
    [ObservableProperty] private string _studyReminderTime = "20:00";

    // 1.4.5 tabs
    /// <summary>Health shows pounds and miles (kilograms and kilometres are stored either way).</summary>
    [ObservableProperty] private bool _healthImperial;
    /// <summary>The Health section open last (Overview, Weight, Sleep, Workouts, Medication, Visits).</summary>
    [ObservableProperty] private string _healthSection = "Overview";
    /// <summary>The weight you're aiming for, in kg (0 = none).</summary>
    [ObservableProperty] private double _healthWeightGoal;
    /// <summary>Hours of sleep a night you aim for.</summary>
    [ObservableProperty] private double _healthSleepGoal = 8;
    /// <summary>Minutes of exercise a week you aim for (the WHO suggests 150).</summary>
    [ObservableProperty] private int _healthWorkoutGoal = 150;
    /// <summary>Skills: the skill whose practice timer is running, and since when (it survives restarts).</summary>
    [ObservableProperty] private int _skillTimerSkill;
    [ObservableProperty] private DateTime? _skillTimerStart;
    /// <summary>Skills: show archived skills too.</summary>
    [ObservableProperty] private bool _skillsShowArchived;
    /// <summary>Skills ids folded in the tree (comma-separated).</summary>
    [ObservableProperty] private string _skillsCollapsed = "";
    /// <summary>Watching: tell me when a new episode of a show I'm watching comes out (episode lists are refreshed once a day).</summary>
    [ObservableProperty] private bool _episodeAlerts = true;
    [ObservableProperty] private DateTime? _episodesCheckedAt;

    // Music
    [ObservableProperty] private double _musicVolume = 70;
    [ObservableProperty] private bool _musicShuffle;
    /// <summary>"off", "all" or "one".</summary>
    [ObservableProperty] private string _musicRepeat = "all";
    [ObservableProperty] private bool _musicShowVideo;
    /// <summary>1.5.15: the tracks as rows ("list") or as tiles ("tiles"), and the tiles' size: "S", "M" or "L".</summary>
    [ObservableProperty] private string _musicLayout = "list";
    [ObservableProperty] private string _musicTileSize = "M";
    /// <summary>1.5.15: how a playlist is sorted ("custom" = your own order), and how All tracks is.</summary>
    [ObservableProperty] private string _musicSort = "custom";
    [ObservableProperty] private string _musicAllSort = "playlist";
    /// <summary>1.5.15: All tracks in groups: "none", "playlist", "artist", "tag" or "length".</summary>
    [ObservableProperty] private string _musicGroupBy = "none";
    /// <summary>1.5.15: several tags chosen: songs with all of them (else with any of them).</summary>
    [ObservableProperty] private bool _musicTagsAll;
    /// <summary>1.5.15: the row of filters (playlist, artist, length, plays…) is shown.</summary>
    [ObservableProperty] private bool _musicShowFilters;
    /// <summary>1.5.15: what Music showed last: "all", "queue" or "playlist:ID".</summary>
    [ObservableProperty] private string _musicLastView = "";
    /// <summary>1.5.15: the now-playing card on the Music page folded to one line.</summary>
    [ObservableProperty] private bool _musicCardFolded;
    /// <summary>1.5.15: playback speed of the music player (0.25 – 2).</summary>
    [ObservableProperty] private double _musicSpeed = 1.0;
    /// <summary>1.5.15: the music player is out of the top bar, in a window of its own; that window's place, on top or not, and its open parts.</summary>
    [ObservableProperty] private bool _musicDetached;
    [ObservableProperty] private bool _musicOnTop = true;
    [ObservableProperty] private bool _musicWindowQueue;
    [ObservableProperty] private bool _musicWindowOptions;
    public WindowPlacement? MusicWindow { get; set; }
    /// <summary>2.0.0: tabs in their own windows.</summary>
    public List<TabWindowPlacement> TabWindows { get; set; } = [];
    /// <summary>2.0.0: the tab beside the open one in the main window ("" = one tab); it's there again after a lock or a restart.</summary>
    [ObservableProperty] private string _sideTab = "";
    /// <summary>2.0.0: the tab that was beside last (the picker offers it first).</summary>
    [ObservableProperty] private string _sideTabLast = "";
    /// <summary>2.0.0: how much of the window the tab beside takes (0.25–0.75; the divider drags it).</summary>
    [ObservableProperty] private double _sideShare = 0.5;
    /// <summary>
    /// 2.0.0: things pinned to the sidebar, in their order — a kind and an id each, never a title (the settings are read
    /// before Satchel is unlocked).
    /// </summary>
    [ObservableProperty] private List<SidebarPin> _pins = [];
    /// <summary>1.5.16: pictures on the Music page (lists and card), and in the player (top bar, panel, its window, dashboard, board).</summary>
    [ObservableProperty] private bool _musicPictures = true;
    [ObservableProperty] private bool _musicPlayerPictures = true;
    /// <summary>1.5.16: the player's list keeps the songs before the one playing.</summary>
    [ObservableProperty] private bool _musicShowPlayed = true;
    /// <summary>
    /// 1.5.16: how the detached player looks: "player", "bar" (a slim bar, like the top bar's) or "pocket" (a pocket player with
    /// a click wheel), with a place of its own for each; the pocket player's colour and size ("S", "M", "L").
    /// </summary>
    [ObservableProperty] private string _musicLook = "player";
    /// <summary>1.5.16: the slim bar says which song it is (off: only the buttons and the volume).</summary>
    [ObservableProperty] private bool _musicBarSong = true;
    [ObservableProperty] private string _musicPocketColor = "theme";
    [ObservableProperty] private string _musicPocketSize = "M";
    public WindowPlacement? MusicBarWindow { get; set; }
    public WindowPlacement? MusicPocketWindow { get; set; }
    /// <summary>1.5.15: ask before deleting in Music, and in Videos (each tab has its own switch).</summary>
    [ObservableProperty] private bool _musicConfirmDeletes = true;
    [ObservableProperty] private bool _videoConfirmDeletes = true;

    // Feeds
    [ObservableProperty] private int _feedCheckMinutes = 60;
    [ObservableProperty] private bool _feedNotify = true;

    // Clock, weather & money
    [ObservableProperty] private bool _weatherFahrenheit;
    [ObservableProperty] private bool _timerSound = true;
    [ObservableProperty] private string _currency = "EUR";
    /// <summary>The day the financial month starts (1–28): set it to payday and "this month" runs from one payday to the next.</summary>
    [ObservableProperty] private int _moneyMonthStart = 1;
    /// <summary>The ledger's starting categories and accounts were put in place (only ever once).</summary>
    [ObservableProperty] private bool _moneyLedgerSeeded;
    /// <summary>The Money section last open (Overview, Entries, Bills, …).</summary>
    [ObservableProperty] private string _moneySection = "Overview";
    public List<WorldClock> WorldClocks { get; set; } = [];
    public List<TimerState> Timers { get; set; } = [];
    /// <summary>Payments already announced, as "subscriptionId:yyyy-MM-dd" (kept here so editing a subscription can't reset it).</summary>
    public List<string> RemindedPayments { get; set; } = [];
    /// <summary>
    /// Other reminders already given (1.4.5: loans, goals, expiring files, new episodes, study, medicine, visits), as
    /// "what:yyyy-MM-dd" — the date after the last colon is when it's about, so old ones can be dropped.
    /// </summary>
    public List<string> RemindedKeys { get; set; } = [];
    /// <summary>2.0.0: automatic payments you took back — "id:yyyy-MM-dd", the bill and its due date — not paid again by themselves.</summary>
    public List<string> AutoPayUndone { get; set; } = [];

    /// <summary>2.0.0 (46): sites read with a browser's sign-in, as you allowed: "vimeo.com" → "firefox".</summary>
    public Dictionary<string, string> SiteSignIns { get; set; } = [];
    public StopwatchState Stopwatch { get; set; } = new();

    // Reading
    [ObservableProperty] private int _readingGoal = 12;

    // Library reader
    [ObservableProperty] private string _readerTheme = "app";
    [ObservableProperty] private string _readerFont = "serif";
    [ObservableProperty] private double _readerFontSize = 17;
    [ObservableProperty] private double _readerLineHeight = 1.65;
    [ObservableProperty] private double _readerWidth = 720;
    [ObservableProperty] private bool _readerJustify;
    [ObservableProperty] private bool _readerShowToc = true;
    /// <summary>1.5.8: the Library's highlights (and a PDF's page notes) beside the text.</summary>
    [ObservableProperty] private bool _readerShowNotes = true;
    /// <summary>"scroll" (continuous) or "pages" (paged, like a PDF).</summary>
    [ObservableProperty] private string _readerLayout = "scroll";
    /// <summary>"A4", "Letter", "A5" or "Fit".</summary>
    [ObservableProperty] private string _readerPageSize = "A4";
    /// <summary>"narrow", "normal" or "wide".</summary>
    [ObservableProperty] private string _readerMargins = "normal";
    [ObservableProperty] private bool _readerTwoPages = true;
    /// <summary>Ids of the Library folders that are folded in the folder pane (comma-separated).</summary>
    [ObservableProperty] private string _libraryCollapsedFolders = "";

    // Sketch
    [ObservableProperty] private string _sketchColor = "#1F2328";
    [ObservableProperty] private double _sketchSize = 3;

    // View state
    [ObservableProperty] private string _gamesView = "Board";
    /// <summary>Games: show only favourites (board and library).</summary>
    [ObservableProperty] private bool _gamesFavoritesOnly;
    /// <summary>Games: the built-in columns you renamed (status → your name, e.g. "Completed" → "Finished").</summary>
    public Dictionary<string, string> GameColumnNames { get; set; } = [];
    /// <summary>Games: built-in columns left off the board (comma-separated statuses; their games stay in the library).</summary>
    [ObservableProperty] private string _gamesHiddenColumns = "";
    [ObservableProperty] private string _calendarView = "Month";
    [ObservableProperty] private string _notesView = "Grid";
    [ObservableProperty] private string _notesSort = "Custom";
    [ObservableProperty] private string _tasksView = "List";
    [ObservableProperty] private string _vaultSort = "Custom";
    [ObservableProperty] private double _boardZoom = 1.0;
    [ObservableProperty] private string _photosThumbSize = "M";
    [ObservableProperty] private string _bookmarksView = "Cards";
    [ObservableProperty] private string _watchingView = "Board";
    /// <summary>Watching (1.5.0): the built-in columns you renamed (status column → your name).</summary>
    public Dictionary<string, string> WatchColumnNames { get; set; } = [];
    /// <summary>Watching: built-in columns left off the board (comma-separated; their shows stay in the posters).</summary>
    [ObservableProperty] private string _watchHiddenColumns = "";
    /// <summary>File vault: "Grid" or "List".</summary>
    [ObservableProperty] private string _filesView = "Grid";
    /// <summary>File vault: "newest", "name", "size", "type" or "expiry".</summary>
    [ObservableProperty] private string _filesSort = "newest";
    /// <summary>
    /// 1.4.3: vault names became optional names of your own. Names that were just the file name without its extension
    /// (the old default) were cleared once, so the cards show the real file name.
    /// </summary>
    [ObservableProperty] private bool _vaultNamesCleared;
    /// <summary>The Gamble section last open (Overview, Poker, Spins, Sports, Slots, Limits).</summary>
    [ObservableProperty] private string _gambleSection = "Overview";
    /// <summary>The Spin &amp; Go view last open (Overview, Buy-ins, Time…).</summary>
    [ObservableProperty] private string _spinView = "overview";
    /// <summary>The Spin &amp; Go Board's tiles (JSON: key, columns, height; "" = the starting layout).</summary>
    [ObservableProperty] private string _spinBoard = "";
    /// <summary>Charts made in the Spin &amp; Go Studio (JSON).</summary>
    [ObservableProperty] private string _spinCharts = "";
    /// <summary>1.4.9: the Spin &amp; Go bankroll looked at (0 = every bankroll).</summary>
    [ObservableProperty] private int _spinBankroll;
    /// <summary>1.4.9: closed bankrolls show in the strip.</summary>
    [ObservableProperty] private bool _spinShowClosed;
    /// <summary>1.4.9: what the hand bucket list's grid of starting hands counts: "won" (won a pot with it) or "dealt".</summary>
    [ObservableProperty] private string _spinBucketGrid = "won";
    /// <summary>1.4.10: how big the bucket list's grid of every starting hand is drawn ("S", "M", "L").</summary>
    [ObservableProperty] private string _spinComboSize = "M";
    /// <summary>1.4.9 Bookmarks: how the page is grouped ("folder", "site", "tag", "none"), the card size (S/M/L), a click opens the link.</summary>
    [ObservableProperty] private string _bookmarksGroupBy = "folder";
    [ObservableProperty] private string _bookmarksCardSize = "M";
    [ObservableProperty] private string _bookmarksCardStyle = "full";
    [ObservableProperty] private bool _bookmarksClickOpens;
    /// <summary>1.4.9 Videos: the tab open (0 = the first, "Main").</summary>
    [ObservableProperty] private int _videoTab;
    /// <summary>1.4.9 Videos: the first tab's name ("" = Main).</summary>
    [ObservableProperty] private string _videoMainTabName = "";
    /// <summary>The Stocks section last open (Overview, Watchlist, Holdings, Trades, News, Plan).</summary>
    [ObservableProperty] private string _stocksSection = "Overview";
    /// <summary>The CV open last time.</summary>
    [ObservableProperty] private int _cvLastId;
    /// <summary>CV builder on a narrow window: "edit" or "preview".</summary>
    [ObservableProperty] private string _cvPane = "edit";
    /// <summary>2.0.0 Invoicing on a narrow window: "edit" or "preview".</summary>
    [ObservableProperty] private string _invoicesPane = "edit";
    /// <summary>1.5.2: what the dashboard's Upcoming bills covers — the next "week" (7 days) or "month".</summary>
    [ObservableProperty] private string _dashboardBillsPeriod = "week";
    /// <summary>1.5.3: the part of the GitHub tab shown last — your own repositories ("mine") or the projects you follow ("following").</summary>
    [ObservableProperty] private string _gitHubSection = "mine";
    /// <summary>1.5.4: the Vault shows a profile's accounts folded (name and quick copy only) when it has several.</summary>
    [ObservableProperty] private bool _vaultAccountsFolded;
    /// <summary>1.5.4: the File vault's list in groups — "none", "section", "kind", "document" or "month".</summary>
    [ObservableProperty] private string _filesGroupBy = "none";
    /// <summary>1.5.4: the File vault's folded groups (JSON list of "how:key"), and its folded side-panel groups (comma-separated).</summary>
    [ObservableProperty] private string _filesFoldedGroups = "";
    [ObservableProperty] private string _filesFoldedSide = "";

    /// <summary>The single layout used before dashboard profiles (moved into the first profile on start).</summary>
    public List<WidgetState> DashboardLayout { get; set; } = [];
    public List<DashboardProfile> DashboardProfiles { get; set; } = [];
    /// <summary>Your own shortcuts (Settings → Key bindings): action → keys, e.g. "page:Board" → "Ctrl+Shift+B". "" = none.</summary>
    public Dictionary<string, string> KeyBindings { get; set; } = [];
    [ObservableProperty] private string _activeDashboard = "";
    public PasswordOptions Generator { get; set; } = new();
    public WindowPlacement? Window { get; set; }
}
