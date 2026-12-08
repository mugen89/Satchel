using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>A dashboard profile's shortcut in the top bar.</summary>
public sealed record DashboardShortcut(string Id, string Name, string Icon, bool IsActive, string Tooltip);

/// <summary>Navigation shell shown while unlocked. Recreated for every session.</summary>
public sealed partial class ShellViewModel : ObservableObject, INavigator, IDisposable
{
    private readonly IServiceProvider _services;
    private readonly SessionService _session;
    private readonly SettingsService _settings;
    private readonly PrivacyService _privacy;
    private readonly Dictionary<string, PageViewModel> _pages = new();
    private readonly List<string> _back = [];
    private readonly List<string> _forward = [];
    private bool _navigating;

    private readonly VideoFeedService _videos;
    private readonly DashboardProfileService _dashboards;
    private readonly KeyBindingService _keys;
    private readonly SidePaneService _panes;
    private readonly TabWindowService _tabWindows;
    private bool _disposed;

    public ShellViewModel(IServiceProvider services, SessionService session, SettingsService settings, VideoFeedService videos, PrivacyService privacy,
        MusicService music, TimerService timers, PodcastService podcast, DashboardProfileService dashboards, KeyBindingService keys, SidePaneService panes, MusicWindowService musicWindow,
        TabWindowService tabWindows, NotificationService notifications)
    {
        MusicWindow = musicWindow;
        // 2.0.0: tabs in their own windows
        _tabWindows = tabWindows;
        _tabWindows.ClosedByYou += OnTabWindowClosed;
        DataChanges.Changed += OnDataChanged;
        Behaviors.DnD.DroppedOutside = OnDroppedOutside;
        _services = services;
        _session = session;
        _settings = settings;
        _videos = videos;
        _privacy = privacy;
        _dashboards = dashboards;
        _keys = keys;
        _keys.Changed += ApplyKeyBindings;
        // 1.5.9: the open tab's own side panel — folded or not, and whether there's one on screen at all
        _panes = panes;
        _panes.Changed += OnSidePanesChanged;
        _panes.ShownChanged += OnSidePanesChanged;
        _keys.Changed += OnSidePanesChanged;
        Music = music;
        Podcast = podcast;
        Timers = timers;
        _videos.UnseenChanged += OnUnseenVideos;
        _dashboards.Changed += RebuildDashboardShortcuts;

        AllNavItems =
        [
            new NavItem("Dashboard", "Dashboard", Glyphs.Home, typeof(DashboardViewModel)),
            new NavItem("Today", "Today", Glyphs.CalendarDay, typeof(TodayViewModel)),
            new NavItem("Notes", "Notes", Glyphs.Notes, typeof(NotesViewModel), "Organize"),
            new NavItem("Tasks", "Tasks", Glyphs.Tasks, typeof(TasksViewModel), "Organize"),
            new NavItem("Calendar", "Calendar", Glyphs.Calendar, typeof(CalendarViewModel), "Organize"),
            new NavItem("Projects", "Projects", Glyphs.Projects, typeof(ProjectsViewModel), "Organize"),
            // 2.0.0: Travel — trips: their days' plans, bookings and tickets, packing and budget
            new NavItem("Travel", "Travel", Glyphs.Airplane, typeof(TravelViewModel), "Organize"),
            new NavItem("Mail", "Mail", Glyphs.Mail, typeof(MailViewModel), "Organize"),
            new NavItem("Links", "Links", Glyphs.Link, typeof(LinksViewModel), "Organize"),
            // 2.0.0: Tags across tabs — every tag, and a page per tag
            new NavItem("Tags", "Tags", Glyphs.Tag, typeof(TagsViewModel), "Organize"),
            new NavItem("Vault", "Vault", Glyphs.Shield, typeof(VaultViewModel), "Keep"),
            new NavItem("Files", "File vault", Glyphs.ProtectedDocument, typeof(FilesViewModel), "Keep"),
            new NavItem("Contacts", "Contacts", Glyphs.People, typeof(ContactsViewModel), "Keep"),
            new NavItem("Money", "Money", Glyphs.Card, typeof(MoneyViewModel), "Keep"),
            new NavItem("Invoices", "Invoicing", Glyphs.Invoice, typeof(InvoicingViewModel), "Keep"),
            new NavItem("HomeCar", "Home & car", Glyphs.Repair, typeof(HomeCarViewModel), "Keep"),
            // 2.0.0: Meters — electricity, water, gas and heat, read now and then
            new NavItem("Meters", "Meters", Glyphs.Gauge, typeof(MetersViewModel), "Keep"),
            new NavItem("Stocks", "Stocks", Glyphs.Market, typeof(StocksViewModel), "Keep"),
            new NavItem("Gamble", "Gamble", Glyphs.Dice, typeof(GambleViewModel), "Keep"),
            new NavItem("Bookmarks", "Bookmarks", Glyphs.Bookmark, typeof(BookmarksViewModel), "Keep"),
            new NavItem("Recipes", "Recipe book", Glyphs.Food, typeof(RecipesViewModel), "Keep"),
            new NavItem("Meals", "Meals", Glyphs.Groceries, typeof(MealsViewModel), "Keep"),
            new NavItem("Board", "Board", Glyphs.Tiles, typeof(BoardViewModel), "Create"),
            new NavItem("Worlds", "Worlds", Glyphs.World, typeof(WorldsViewModel), "Create"),
            new NavItem("Sketch", "Sketch", Glyphs.Pen, typeof(SketchViewModel), "Create"),
            new NavItem("Pixels", "Pixel studio", Glyphs.Grid, typeof(PixelStudioViewModel), "Create"),
            new NavItem("Library", "Library", Glyphs.Library, typeof(LibraryViewModel), "Create"),
            new NavItem("Sheets", "Sheets", Glyphs.Sheet, typeof(SheetsViewModel), "Create"),
            new NavItem("Photos", "Photos", Glyphs.Photo, typeof(PhotosViewModel), "Create"),
            new NavItem("CV", "CV builder", Glyphs.ContactInfo, typeof(CvViewModel), "Create"),
            new NavItem("Portfolio", "Portfolio", Glyphs.Work, typeof(PortfolioViewModel), "Create"),
            new NavItem("Reading", "Reading", Glyphs.Book, typeof(ReadingViewModel), "Track"),
            // 2.0.0: Highlights — every highlight and quote in one place, a few back on Today each day
            new NavItem("Highlights", "Highlights", Glyphs.Highlight, typeof(HighlightsViewModel), "Track"),
            new NavItem("Learning", "Learning", Glyphs.Learn, typeof(LearningViewModel), "Track"),
            new NavItem("Skills", "Skills", Glyphs.Target, typeof(SkillsViewModel), "Track"),
            new NavItem("Games", "Games", Glyphs.Game, typeof(GamesViewModel), "Track"),
            new NavItem("Watching", "Watching", Glyphs.Monitor, typeof(WatchingViewModel), "Track"),
            new NavItem("Collections", "Collections", Glyphs.Grid9, typeof(CollectionsViewModel), "Track"),
            new NavItem("Bucket", "Bucket list", Glyphs.FlagFilled, typeof(BucketViewModel), "Track"),
            new NavItem("Health", "Health", Glyphs.Health, typeof(HealthViewModel), "Track"),
            // 2.0.0: Habits — daily or weekly, with streaks and a year
            new NavItem("Habits", "Habits", Glyphs.Habit, typeof(HabitsViewModel), "Track"),
            new NavItem("Videos", "Videos", Glyphs.Video, typeof(VideosViewModel), "Media"),
            new NavItem("Music", "Music", Glyphs.Music, typeof(MusicViewModel), "Media"),
            new NavItem("Feeds", "Feeds", Glyphs.Feed, typeof(FeedsViewModel), "Media"),
            new NavItem("Flashcards", "Flashcards", Glyphs.Education, typeof(FlashcardsViewModel), "Tools"),
            new NavItem("Snippets", "Snippets & prompts", Glyphs.Braces, typeof(SnippetsViewModel), "Tools"),
            new NavItem("Cheats", "Cheat sheets", Glyphs.CheatSheet, typeof(CheatSheetsViewModel), "Tools"),
            new NavItem("GitHub", "GitHub", Glyphs.Code, typeof(GitHubViewModel), "Tools"),
            new NavItem("Software", "Software", Glyphs.Package, typeof(SoftwareViewModel), "Tools"),
            // 2.0.0: Licences & keys — software and game keys, seats, renewals, the ones to redeem
            new NavItem("Licenses", "Licences & keys", Glyphs.Key, typeof(LicensesViewModel), "Tools"),
            new NavItem("Clock", "Clock", Glyphs.Timer, typeof(ClockViewModel), "Tools"),
            new NavItem("Insights", "Insights", Glyphs.Pulse, typeof(InsightsViewModel), "Tools"),
            // 2.0.0: what was deleted in any tab, for 30 days
            new NavItem("Recent", "Recently changed", Glyphs.History, typeof(RecentViewModel), "Tools"),
            new NavItem("Bin", "Recently deleted", Glyphs.Delete, typeof(BinViewModel), "Tools"),
            // 2.0.0: what went stale (overdue tasks, unread feeds, unwatched channels, unopened bookmarks, old notes)
            new NavItem("Cleanup", "Clean-up", Glyphs.Broom, typeof(CleanupViewModel), "Tools"),
        ];
        SettingsItem = new NavItem("Settings", "Settings", Glyphs.Settings, typeof(SettingsViewModel), shortcut: "Ctrl+,");
        // 2.0.0: the bell at the top — the tabs' icons, and which tab a toast came from
        Notifications = notifications;
        notifications.TabGlyphs = AllNavItems.Append(SettingsItem).ToDictionary(i => i.Key, i => i.Glyph, StringComparer.OrdinalIgnoreCase);
        // 2.0.0: Recently deleted says which tab each thing came from, as the sidebar names it
        BinViewModel.TabItems = AllNavItems.ToDictionary(i => i.Key, i => i, StringComparer.OrdinalIgnoreCase);
        notifications.SourceOf = ToastSource;

        RebuildNav();
        RebuildDashboardShortcuts();
        _session.Locking += FlushAllAsync;
        _settings.Changed += OnSettingChanged;
        _privacy.VisibilityChanged += OnPrivacyVisibilityChanged;
        _privacy.ItemChanged += OnPrivacyItemChanged;
        _privacy.TabsChanged += OnPrivateTabsChanged;
        Immersive.Changed += OnImmersiveChanged;
        // 1.5.13: another data folder than the usual one (a profile) says which
        DriveText = DataFolders.IsDefault || DataFolders.IsFixed ? AppPaths.DriveLabel : $"{AppPaths.DriveLabel} · {DataFolders.CurrentName}";
        IsRemovable = AppPaths.IsRemovableDrive;
    }

    /// <summary>Every page, including ones hidden from the sidebar (still reachable by links and search).</summary>
    public IReadOnlyList<NavItem> AllNavItems { get; }

    /// <summary>Pages shown in the sidebar, in order (Ctrl+1…9 follow this list).</summary>
    public ObservableCollection<NavItem> NavItems { get; } = [];

    /// <summary>Sidebar rows: section headers and items.</summary>
    public ObservableCollection<object> NavRows { get; } = [];

    public NavItem SettingsItem { get; }
    public MusicService Music { get; }
    /// <summary>1.5.15: the music player in a window of its own (the top bar's is gone meanwhile).</summary>
    public MusicWindowService MusicWindow { get; }
    /// <summary>For the parts of the top bar that open outside the window's own scaling (the music panel).</summary>
    public AppSettings Preferences => _settings.Current;
    public PodcastService Podcast { get; }
    public TimerService Timers { get; }
    /// <summary>2.0.0: the bell — the last 100 toasts and reminders, and quiet hours.</summary>
    public NotificationService Notifications { get; }

    /// <summary>The tab a toast came from: its window's tab, or the one open in the main window.</summary>
    private string? ToastSource(object? place) => place is Views.TabWindow tab ? tab.TabKey : ActiveKey;
    public string AppName => AppInfo.Name;
    public string DriveText { get; }
    public bool IsRemovable { get; }
    public string UserName => string.IsNullOrWhiteSpace(_settings.Current.UserName) ? Environment.UserName : _settings.Current.UserName;
    public bool CanGoBack => _back.Count > 0;

    /// <summary>Dashboard profiles that have an icon: one-click shortcuts in the top bar.</summary>
    public ObservableCollection<DashboardShortcut> DashboardShortcuts { get; } = [];
    public bool CanGoForward => _forward.Count > 0;

    /// <summary>The canonical section order of the sidebar.</summary>
    public static IReadOnlyList<string> Sections { get; } = ["", "Organize", "Keep", "Create", "Track", "Media", "Tools"];

    [ObservableProperty] private PageViewModel? _currentPage;
    [ObservableProperty] private NavItem? _selectedItem;

    /// <summary>The window is too narrow for everything in the top bar: the search box shrinks and the music titles are left out.</summary>
    [ObservableProperty] private bool _isTopBarCompact;

    /// <summary>Narrower still (1.5.15): the music player's Previous and Own window step aside (they're in its panel) — the volume stays.</summary>
    [ObservableProperty] private bool _isTopBarTight;

    /// <summary>A video is full screen: the sidebar and the top bar step aside (not for a video in a tab's own window).</summary>
    public bool IsImmersive => Immersive.IsOn && _immersiveHere;

    private bool _immersiveHere;

    private bool _narrow;
    private bool? _narrowOverride;

    /// <summary>
    /// Icons-only sidebar: your choice in Settings, or automatically while the window is narrow (clicking Expand then wins
    /// until the window is wide again).
    /// </summary>
    public bool IsSidebarCollapsed
    {
        get => IsAutoCompact ? _narrowOverride ?? true : _settings.Current.SidebarCollapsed;
        set
        {
            if (IsAutoCompact)
            {
                _narrowOverride = value;
                OnPropertyChanged();
                return;
            }
            if (_settings.Current.SidebarCollapsed == value) return;
            _settings.Current.SidebarCollapsed = value;
            OnPropertyChanged();
        }
    }

    private bool IsAutoCompact => _narrow && _settings.Current.AutoCompactSidebar && !_settings.Current.SidebarCollapsed;

    /// <summary>The shell's width (after the interface size): narrow windows get the compact sidebar and top bar.</summary>
    public void SetWidth(double width)
    {
        bool narrow = width < 1180;
        IsTopBarCompact = width < 1020;
        IsTopBarTight = width < 800;
        if (narrow == _narrow) return;
        _narrow = narrow;
        if (!narrow) _narrowOverride = null;
        OnPropertyChanged(nameof(IsSidebarCollapsed));
    }

    private void OnImmersiveChanged()
    {
        if (Immersive.IsOn) _immersiveHere = WindowPlaces.Current == null;
        OnPropertyChanged(nameof(IsImmersive));
    }

    // ----- the open tab's own side panel (1.5.9) -----

    /// <summary>The open tab has a side panel on screen (the top bar's fold button shows only then).</summary>
    public bool HasSidePane => _panes.HasPane(SelectedItem?.Key);

    /// <summary>The open tab's side panel is folded to its rail.</summary>
    public bool IsSidePaneFolded => _panes.IsFolded(SelectedItem?.Key);

    public string SidePaneTip => Controls.SidePane.Tip(IsSidePaneFolded ? "Show the side panel" : "Fold the side panel away");

    /// <summary>Ctrl+Q and the top bar's button: fold or unfold the open tab's panel (nothing on a tab without one).</summary>
    [RelayCommand]
    public void ToggleSidePane()
    {
        if (SelectedItem?.Key is { } key && _panes.HasPane(key)) _panes.Toggle(key);
    }

    private void OnSidePanesChanged()
    {
        OnPropertyChanged(nameof(HasSidePane));
        OnPropertyChanged(nameof(IsSidePaneFolded));
        OnPropertyChanged(nameof(SidePaneTip));
        OnSideFoldChanged();
    }

    partial void OnSelectedItemChanged(NavItem? value)
    {
        OnSidePanesChanged();
        OnPropertyChanged(nameof(CanSwapSides));
        OnPropertyChanged(nameof(ActiveKey));
        OnPropertyChanged(nameof(PickerTitle));
        // the picker offers what's not on the left now
        if (IsPicking) RebuildSideChoices();
    }

    partial void OnCurrentPageChanged(PageViewModel? value) => OnPropertyChanged(nameof(ActivePage));

    /// <summary>False for a private tab while private items are hidden (it can't be opened by links, keys or search then).</summary>
    public bool CanOpen(string key) => !PrivacyState.IsTabHidden(key);

    // The top bar's pills belong to these tabs; they step aside while the tab is private and hidden.
    public bool IsMusicHidden => PrivacyState.IsTabHidden("Music");
    public bool IsFeedsHidden => PrivacyState.IsTabHidden("Feeds");
    public bool IsClockHidden => PrivacyState.IsTabHidden("Clock");

    public event Action? PaletteRequested;

    public static IReadOnlySet<string> HiddenKeys(string hiddenTabs) =>
        hiddenTabs.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>All pages in the user's order (Dashboard always first).</summary>
    public static List<NavItem> Ordered(IEnumerable<NavItem> items, string tabOrder)
    {
        var list = items.ToList();
        var order = tabOrder.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        int Rank(NavItem n)
        {
            if (n.Key == "Dashboard") return -1;
            int i = order.FindIndex(k => k.Equals(n.Key, StringComparison.OrdinalIgnoreCase));
            // Pages added in an update (not in the saved order yet) keep their default place relative to their neighbours.
            return i >= 0 ? i * 100 : DefaultRank(n, list, order);
        }
        return list.Select((n, i) => (n, i)).OrderBy(x => Rank(x.n)).ThenBy(x => x.i).Select(x => x.n).ToList();
    }

    private static int DefaultRank(NavItem n, List<NavItem> all, List<string> order)
    {
        int index = all.IndexOf(n);
        for (int j = index - 1; j >= 0; j--)
        {
            int k = order.FindIndex(o => o.Equals(all[j].Key, StringComparison.OrdinalIgnoreCase));
            if (k >= 0) return k * 100 + 50;
        }
        return index;
    }

    /// <summary>Your groups (names, order, which tab is where).</summary>
    private SidebarLayout Layout => SidebarLayout.Parse(_settings.Current.SidebarGroups);

    private void RebuildNav()
    {
        var hidden = HiddenKeys(_settings.Current.HiddenTabs);
        var layout = Layout;
        foreach (var item in AllNavItems)
        {
            item.IsPrivate = PrivacyState.IsTabPrivate(item.Key);
            // Dashboard always stays at the top.
            item.Section = item.Key == "Dashboard" ? "" : layout.GroupOf(item.Key, item.DefaultSection);
        }
        // Private tabs leave the sidebar while private items are hidden (the dashboard can't be private).
        var ordered = Ordered(AllNavItems, _settings.Current.TabOrder)
            .Where(i => i.Key == "Dashboard" || (!hidden.Contains(i.Key) && !PrivacyState.IsTabHidden(i.Key))).ToList();
        bool headers = _settings.Current.ShowSectionHeaders;
        if (headers)
        {
            // Group by section: the top first, then your groups in your order (built-in groups you haven't touched after them).
            var firstSeen = ordered.Select(i => i.Section).Distinct().ToList();
            ordered = ordered.OrderBy(i => i.Key == "Dashboard" ? -2 : layout.Rank(i.Section)).ThenBy(i => firstSeen.IndexOf(i.Section)).ThenBy(i => ordered.IndexOf(i)).ToList();
        }
        // A private tab that's just been hidden: its music or podcast pauses, and its pill leaves the top bar.
        if (PrivacyState.IsTabHidden("Music") && Music.IsPlaying) Music.PlayPause();
        if (PrivacyState.IsTabHidden("Feeds") && Podcast.IsPlaying) Podcast.TogglePlay();
        OnPropertyChanged(nameof(IsMusicHidden));
        OnPropertyChanged(nameof(IsFeedsHidden));
        OnPropertyChanged(nameof(IsClockHidden));
        NavItems.Clear();
        NavRows.Clear();
        string? section = null;
        foreach (var item in ordered)
        {
            if (headers && item.Section != section)
            {
                section = item.Section;
                if (section.Length > 0)
                {
                    var look = layout.LookOf(section);
                    NavRows.Add(new NavSection(section) { Icon = look?.Icon ?? "", Color = look?.Color ?? "" });
                }
            }
            NavItems.Add(item);
            NavRows.Add(item);
        }
        ApplyFolding();
        ApplyKeyBindings();
        BuildGroupMoves(layout);
    }

    /// <summary>The "Move to group" entries of every tab: the groups there are, plus the top of the sidebar.</summary>
    private void BuildGroupMoves(SidebarLayout layout)
    {
        var groups = layout.Groups.ToList();
        foreach (var g in AllNavItems.Select(i => i.Section).Where(s => s.Length > 0).Distinct())
            if (!groups.Any(x => x.Equals(g, StringComparison.CurrentCultureIgnoreCase))) groups.Add(g);
        foreach (var item in AllNavItems)
        {
            var moves = new List<GroupMove> { new(item, "", "Top of the sidebar (no group)", item.Section.Length == 0, MoveTabToGroupCommand) };
            moves.AddRange(groups.Select(g => new GroupMove(item, g, g, item.Section.Equals(g, StringComparison.CurrentCultureIgnoreCase), MoveTabToGroupCommand)));
            moves.Add(new GroupMove(item, "\u0001new", "New group…", false, MoveTabToGroupCommand));
            item.GroupMoves = moves;
        }
    }

    /// <summary>
    /// The keys shown in the sidebar tooltips: Ctrl+1…9 by place in the sidebar (except a number you gave to something yourself),
    /// plus your own keys for each tab.
    /// </summary>
    private void ApplyKeyBindings()
    {
        foreach (var item in AllNavItems) item.Shortcut = "";
        for (int i = 0; i < NavItems.Count && i < 9; i++)
            if (_keys.ActionFor(new KeyChord(System.Windows.Input.ModifierKeys.Control, System.Windows.Input.Key.D1 + i)) == null) NavItems[i].Shortcut = $"Ctrl+{i + 1}";
        foreach (var item in AllNavItems.Append(SettingsItem)) item.CustomKeys = _keys.Text(KeyBindingService.PageAction(item.Key));
    }

    /// <summary>Runs your own key binding for these keys (a tab, showing / hiding private items, folding the side panel). False when the keys aren't bound.</summary>
    /// <param name="paneOf">Pressed in a tab's own window (2.0.0): its side panel is the one that folds.</param>
    public bool TryRunKeyBinding(KeyChord chord, string? paneOf = null)
    {
        if (_keys.ActionFor(chord) is not { } action) return false;
        if (action == KeyBindingService.PrivacyAction)
        {
            _ = _privacy.ToggleVisibleAsync();
            return true;
        }
        if (action == KeyBindingService.SidePaneAction)
        {
            // 2.0.0, side by side: the panel of the side you're working in
            paneOf ??= IsSideActive && IsSplit ? SideItem?.Key : null;
            if (paneOf == null) ToggleSidePane();
            else if (_panes.HasPane(paneOf)) _panes.Toggle(paneOf);
            return true;
        }
        // 2.0.0: quick capture's keys (they reach Satchel's windows only when Windows didn't give them to Satchel for every app)
        if (action == KeyBindingService.CaptureAction)
        {
            App.Services.GetRequiredService<CaptureService>().Open();
            return true;
        }
        if (KeyBindingService.PageOf(action) is not { } page || (page != SettingsItem.Key && FindNav(page) == null)) return false;
        // The keys of a private tab do nothing while private items are hidden (and give nothing away).
        if (!CanOpen(page)) return true;
        NavigateTo(page);
        return true;
    }

    /// <summary>Hides the tabs of collapsed sections — except the open page (and the one beside), so you always see where you are.</summary>
    private void ApplyFolding()
    {
        bool headers = _settings.Current.ShowSectionHeaders;
        var collapsed = HiddenKeys(_settings.Current.CollapsedSections);
        foreach (var item in AllNavItems)
            item.IsFoldedAway = headers && item.Section.Length > 0 && collapsed.Contains(item.Section) && !item.IsSelected && !item.IsBeside;
        foreach (var header in NavRows.OfType<NavSection>())
        {
            var hidden = NavItems.Where(n => n.Section == header.Title && n.IsFoldedAway).ToList();
            header.IsCollapsed = collapsed.Contains(header.Title);
            header.HiddenCount = hidden.Count;
            header.HasHiddenBadge = hidden.Any(n => n.Badge != null);
        }
    }

    [RelayCommand]
    private void ToggleSection(NavSection? header)
    {
        if (header == null) return;
        var collapsed = HiddenKeys(_settings.Current.CollapsedSections).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!collapsed.Remove(header.Title)) collapsed.Add(header.Title);
        // Your own group names count too (the built-in list only knows the built-in ones).
        var known = NavRows.OfType<NavSection>().Select(h => h.Title).Concat(Sections).Distinct(StringComparer.OrdinalIgnoreCase);
        _settings.Current.CollapsedSections = string.Join(",", known.Where(collapsed.Contains));
    }

    // ----- your own groups -----

    private void SaveLayout(SidebarLayout layout)
    {
        _settings.Current.SidebarGroups = layout.Serialize();
        // The setting may be unchanged text when the layout is the default again: rebuild anyway.
        RebuildNav();
        OnPropertyChanged(nameof(SelectedItem));
    }

    /// <summary>Right-click a tab → Move to group → a group (or a new one, or the top of the sidebar).</summary>
    [RelayCommand]
    private async Task MoveTabToGroup(GroupMove? move)
    {
        if (move == null || move.Tab.Key == "Dashboard") return;
        var layout = Layout;
        string group = move.Group;
        if (group == "\u0001new")
        {
            var name = await App.Services.GetRequiredService<DialogService>().PromptAsync("New group", $"A group in the sidebar for {move.Tab.Title} (and any tab you move there later).", "", "e.g. Daily, Work, Fun", "Create");
            if (string.IsNullOrWhiteSpace(name)) return;
            group = name.Trim();
            // Right after the tab's current group.
            int at = layout.Groups.FindIndex(g => g.Equals(move.Tab.Section, StringComparison.CurrentCultureIgnoreCase));
            if (!layout.Groups.Any(g => g.Equals(group, StringComparison.CurrentCultureIgnoreCase))) layout.Groups.Insert(at >= 0 ? at + 1 : layout.Groups.Count, group);
        }
        // Built-in groups that still have tabs keep their place in your list.
        foreach (var g in AllNavItems.Select(i => i.Section).Where(x => x.Length > 0).Distinct()) layout.EnsureGroup(g);
        layout.EnsureGroup(group);
        if (group.Equals(move.Tab.DefaultSection, StringComparison.CurrentCultureIgnoreCase)) layout.Tabs.Remove(move.Tab.Key);
        else layout.Tabs[move.Tab.Key] = group;
        SaveLayout(layout);
    }

    [RelayCommand]
    private async Task RenameGroup(NavSection? header)
    {
        if (header == null) return;
        var name = await App.Services.GetRequiredService<DialogService>().PromptAsync("Rename group", null, header.Title, "Group name", "Rename");
        if (string.IsNullOrWhiteSpace(name) || name.Trim() == header.Title) return;
        name = name.Trim();
        var layout = Layout;
        foreach (var g in AllNavItems.Select(i => i.Section).Where(x => x.Length > 0).Distinct()) layout.EnsureGroup(g);
        int i = layout.Groups.FindIndex(g => g.Equals(header.Title, StringComparison.CurrentCultureIgnoreCase));
        if (i >= 0) layout.Groups[i] = name;
        // Its icon and colour go with it.
        if (layout.Looks.Remove(header.Title, out var look)) layout.Looks[name] = look;
        // Every tab of the group follows the new name (tabs left in their built-in group get it written down).
        foreach (var item in AllNavItems.Where(t => t.Section.Equals(header.Title, StringComparison.CurrentCultureIgnoreCase))) layout.Tabs[item.Key] = name;
        var collapsed = HiddenKeys(_settings.Current.CollapsedSections).ToList();
        if (collapsed.RemoveAll(c => c.Equals(header.Title, StringComparison.OrdinalIgnoreCase)) > 0) { collapsed.Add(name); _settings.Current.CollapsedSections = string.Join(",", collapsed); }
        SaveLayout(layout);
    }

    [RelayCommand]
    private void MoveGroupUp(NavSection? header) => MoveGroup(header, -1);

    [RelayCommand]
    private void MoveGroupDown(NavSection? header) => MoveGroup(header, +1);

    private void MoveGroup(NavSection? header, int delta)
    {
        if (header == null) return;
        var layout = Layout;
        // The groups in the order they show now.
        var shown = NavRows.OfType<NavSection>().Select(h => h.Title).ToList();
        foreach (var g in layout.Groups.ToList()) if (!shown.Contains(g, StringComparer.CurrentCultureIgnoreCase)) shown.Add(g);
        int i = shown.FindIndex(g => g.Equals(header.Title, StringComparison.CurrentCultureIgnoreCase));
        int j = i + delta;
        if (i < 0 || j < 0 || j >= shown.Count) return;
        (shown[i], shown[j]) = (shown[j], shown[i]);
        layout.Groups = shown;
        SaveLayout(layout);
    }

    /// <summary>A new, empty group (it shows once a tab is moved into it — right-click a tab).</summary>
    [RelayCommand]
    private async Task NewGroup(NavSection? after)
    {
        var name = await App.Services.GetRequiredService<DialogService>().PromptAsync("New group", "Then right-click tabs → Move to group to put them in it.", "", "e.g. Daily, Work, Fun", "Create");
        if (string.IsNullOrWhiteSpace(name)) return;
        var layout = Layout;
        foreach (var g in NavRows.OfType<NavSection>().Select(h => h.Title)) layout.EnsureGroup(g);
        int at = after == null ? -1 : layout.Groups.FindIndex(g => g.Equals(after.Title, StringComparison.CurrentCultureIgnoreCase));
        if (!layout.Groups.Any(g => g.Equals(name.Trim(), StringComparison.CurrentCultureIgnoreCase))) layout.Groups.Insert(at >= 0 ? at + 1 : layout.Groups.Count, name.Trim());
        SaveLayout(layout);
        App.Services.GetService<ToastService>()?.Info($"“{name.Trim()}” is ready — right-click a tab → Move to group to fill it");
    }

    /// <summary>Removes a group: its tabs join the group above it (or the top of the sidebar).</summary>
    [RelayCommand]
    private void RemoveGroup(NavSection? header)
    {
        if (header == null) return;
        _undoLayout = _settings.Current.SidebarGroups;
        var layout = Layout;
        var shown = NavRows.OfType<NavSection>().Select(h => h.Title).ToList();
        int i = shown.FindIndex(g => g.Equals(header.Title, StringComparison.CurrentCultureIgnoreCase));
        string target = i > 0 ? shown[i - 1] : shown.Count > 1 ? shown[1] : "";
        foreach (var g in shown) layout.EnsureGroup(g);
        foreach (var item in AllNavItems.Where(t => t.Section.Equals(header.Title, StringComparison.CurrentCultureIgnoreCase)))
            layout.Tabs[item.Key] = target;
        layout.Groups.RemoveAll(g => g.Equals(header.Title, StringComparison.CurrentCultureIgnoreCase));
        layout.Looks.Remove(header.Title);
        SaveLayout(layout);
        App.Services.GetService<ToastService>()?.Show($"“{header.Title}” removed — its tabs moved to {(target.Length > 0 ? "“" + target + "”" : "the top")}", ToastKind.Info, "Undo",
            () => { _settings.Current.SidebarGroups = _undoLayout ?? ""; RebuildNav(); }, durationMs: 6000);
    }

    private string? _undoLayout;

    /// <summary>A group's name, icon and colour (right-click its name → Name, icon and colour…).</summary>
    [RelayCommand]
    private async Task EditGroupLook(NavSection? header)
    {
        if (header == null) return;
        var dialog = new Dialogs.CategoryDialogViewModel("Sidebar group", "Its name, and an icon and a colour that show next to it in the sidebar.", "Group name",
            GroupIcons, header.Title, header.HasIcon ? header.Icon : Glyphs.Remove, header.HasColor ? header.Color : "teal",
            validate: name => !name.Trim().Equals(header.Title, StringComparison.CurrentCultureIgnoreCase)
                              && NavRows.OfType<NavSection>().Any(h => h.Title.Equals(name.Trim(), StringComparison.CurrentCultureIgnoreCase)) ? "There's a group with that name" : null)
        ;
        if (await App.Services.GetRequiredService<DialogService>().ShowAsync(dialog) is not true) return;
        var layout = Layout;
        foreach (var g in AllNavItems.Select(i => i.Section).Where(x => x.Length > 0).Distinct()) layout.EnsureGroup(g);
        var name = dialog.Name.Trim();
        if (name.Length > 0 && name != header.Title)
        {
            int i = layout.Groups.FindIndex(g => g.Equals(header.Title, StringComparison.CurrentCultureIgnoreCase));
            if (i >= 0) layout.Groups[i] = name;
            layout.Looks.Remove(header.Title);
            foreach (var item in AllNavItems.Where(t => t.Section.Equals(header.Title, StringComparison.CurrentCultureIgnoreCase))) layout.Tabs[item.Key] = name;
            var collapsed = HiddenKeys(_settings.Current.CollapsedSections).ToList();
            if (collapsed.RemoveAll(c => c.Equals(header.Title, StringComparison.OrdinalIgnoreCase)) > 0) { collapsed.Add(name); _settings.Current.CollapsedSections = string.Join(",", collapsed); }
        }
        else name = header.Title;
        // The first icon (a dash) is "no icon".
        layout.Looks[name] = new GroupLook { Icon = dialog.Icon == Glyphs.Remove ? "" : dialog.Icon, Color = dialog.Color };
        SaveLayout(layout);
    }

    /// <summary>Icons a sidebar group can have.</summary>
    public static IReadOnlyList<string> GroupIcons { get; } =
    [
        Glyphs.Remove, Glyphs.Folder, Glyphs.Home, Glyphs.Work, Glyphs.Calendar, Glyphs.Tasks, Glyphs.Heart, Glyphs.Star, Glyphs.Lightning, Glyphs.Game, Glyphs.Music,
        Glyphs.Video, Glyphs.Book, Glyphs.Learn, Glyphs.Health, Glyphs.Card, Glyphs.Shield, Glyphs.Pen, Glyphs.Lightbulb, Glyphs.Globe, Glyphs.Coffee,
        Glyphs.Target, Glyphs.Flag, Glyphs.Tools, Glyphs.Sparkle
    ];

    // ----- dragging tabs (1.4.5) -----

    /// <summary>A tab dropped on another tab: it joins that tab's group, just above it (or below, on its lower half).</summary>
    [RelayCommand]
    private void DropOnTab(Behaviors.DropEventArgs? args)
    {
        if (args?.Data is not NavItem moved || args.Target is not NavItem target || ReferenceEquals(moved, target) || moved.Key == "Dashboard") return;
        bool after = args.Position.Y > 18; // the lower half of a 36 px row
        MoveTab(moved, target.Key == "Dashboard" ? "" : target.Section, target.Key == "Dashboard" ? "Dashboard" : target.Key, after || target.Key == "Dashboard");
    }

    /// <summary>A tab dropped on a group's name: it goes to the end of that group.</summary>
    [RelayCommand]
    private void DropOnGroup(Behaviors.DropEventArgs? args)
    {
        if (args?.Data is not NavItem moved || args.Target is not NavSection header || moved.Key == "Dashboard") return;
        var last = NavItems.LastOrDefault(n => n.Section.Equals(header.Title, StringComparison.CurrentCultureIgnoreCase) && !ReferenceEquals(n, moved));
        MoveTab(moved, header.Title, last?.Key, after: true);
    }

    /// <summary>Puts a tab in a group (its place in the order: next to <paramref name="nextTo"/>), in one rebuild.</summary>
    private void MoveTab(NavItem moved, string group, string? nextTo, bool after)
    {
        var layout = Layout;
        foreach (var g in AllNavItems.Select(i => i.Section).Where(x => x.Length > 0).Distinct()) layout.EnsureGroup(g);
        layout.EnsureGroup(group);
        if (group.Equals(moved.DefaultSection, StringComparison.CurrentCultureIgnoreCase)) layout.Tabs.Remove(moved.Key);
        else layout.Tabs[moved.Key] = group;
        // The order of the tabs: the one moved goes next to the one it was dropped on.
        if (nextTo != null)
        {
            var order = Ordered(AllNavItems, _settings.Current.TabOrder).Select(i => i.Key).ToList();
            order.Remove(moved.Key);
            int at = order.FindIndex(k => k.Equals(nextTo, StringComparison.OrdinalIgnoreCase));
            order.Insert(at < 0 ? order.Count : at + (after ? 1 : 0), moved.Key);
            _settings.Current.TabOrder = string.Join(",", order);
        }
        var before = moved.Section;
        SaveLayout(layout);
        if (!before.Equals(group, StringComparison.CurrentCultureIgnoreCase))
            App.Services.GetService<ToastService>()?.Show($"{moved.Title} → {(group.Length > 0 ? "“" + group + "”" : "the top of the sidebar")}", ToastKind.Success, durationMs: 1800);
    }

    /// <summary>Back to the built-in groups.</summary>
    [RelayCommand]
    public void ResetGroups()
    {
        _settings.Current.SidebarGroups = "";
        RebuildNav();
        OnPropertyChanged(nameof(SelectedItem));
    }

    private void OnSettingChanged(string name)
    {
        if (name is nameof(AppSettings.SidebarCollapsed) or nameof(AppSettings.AutoCompactSidebar)) OnPropertyChanged(nameof(IsSidebarCollapsed));
        if (name == nameof(AppSettings.UserName)) OnPropertyChanged(nameof(UserName));
        if (name is nameof(AppSettings.HiddenTabs) or nameof(AppSettings.TabOrder) or nameof(AppSettings.ShowSectionHeaders) or nameof(AppSettings.SidebarGroups))
        {
            RebuildNav();
            OnPropertyChanged(nameof(SelectedItem));
        }
        if (name == nameof(AppSettings.CollapsedSections)) ApplyFolding();
        if (name == nameof(AppSettings.Pins)) OnPinsSettingChanged();
    }

    public async Task StartAsync()
    {
        var start = _settings.Current.StartPage;
        if (!NavItems.Any(n => n.Key == start) && start != "Settings") start = "Dashboard";
        // 2.0.0: the tabs that were in their own windows when Satchel was locked or closed are there again
        var again = _tabWindows.RememberedOpen.Where(k => FindNav(k) is { CanPopOut: true } && CanOpen(k)).ToList();
        // 2.0.0: and the tab that was beside (if it's the start page, the start page shows the one before it)
        var side = RememberedSide(again);
        if (again.Contains(start)) start = MainFallback(start, again);
        if (side != null && string.Equals(side, start, StringComparison.OrdinalIgnoreCase)) start = MainFallback(start, again);
        var main = NavigateAsync(start, null);
        // 2.0.0: what's pinned to the sidebar (read while the first tab opens)
        var pins = StartPinsAsync();
        foreach (var key in again)
        {
            try { await PopOutAsync(key, activate: false); }
            catch (Exception ex) { App.Log($"Opening {key} in its own window", ex); }
        }
        if (side != null)
        {
            try { await OpenBesideAsync(side, focus: false); }
            catch (Exception ex) { App.Log($"Opening {side} beside", ex); }
        }
        await main;
        await pins;
    }

    [RelayCommand]
    private void Navigate(NavItem? item)
    {
        if (item == null) return;
        // 2.0.0: Ctrl+click opens the tab beside the open one
        if (item.CanBeBeside && !ReferenceEquals(item, SelectedItem) && System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control)
        {
            ResyncSidebar();
            _ = OpenBesideAsync(item.Key);
            return;
        }
        NavigateTo(item.Key);
    }

    public void NavigateTo(string pageKey, object? parameter = null) => _ = NavigateAsync(pageKey, parameter);

    public Task NavigateAsync(string key, object? parameter) => NavigateCoreAsync(key, parameter, history: true);

    private (string Key, object? Parameter, bool History)? _queued;

    private async Task NavigateCoreAsync(string key, object? parameter, bool history)
    {
        // 2.0.0: a tab in its own window comes forward there (and opens what was asked for); the main window stays as it is
        if (_tabWindows.WindowOf(key) is { } window && CanOpen(key))
        {
            window.BringForward();
            ResyncSidebar();
            if (parameter != null && _pages.TryGetValue(key, out var outPage))
            {
                // as if you'd gone to it: it leaves what it was showing, then opens what was asked for
                try { await outPage.OnNavigatedFromAsync(); } catch (Exception ex) { App.Log($"Leaving {key}", ex); }
                await LoadAsync(outPage, parameter, key);
            }
            return;
        }
        // 2.0.0: the tab beside: that side gets the keys (and opens what was asked for)
        if (IsSplit && SidePage != null && IsBeside(key) && CanOpen(key))
        {
            ResyncSidebar();
            if (WindowPlaces.Current != null && history && !_disposed) TabWindowService.ShowMain();
            await OpenBesideAsync(key, parameter);
            return;
        }
        // something opened from a tab's own window opens in the main window, which comes forward
        if (WindowPlaces.Current != null && history && !_disposed) TabWindowService.ShowMain();
        if (_navigating)
        {
            // Another switch is in progress: remember the latest request instead of dropping it.
            _queued = (key, parameter, history);
            return;
        }
        _navigating = true;
        PageViewModel? shown = null;
        HashSet<string>? missed = null;
        try
        {
            var item = key == SettingsItem.Key ? SettingsItem : AllNavItems.FirstOrDefault(n => n.Key == key);
            if (item == null) return;
            // A private tab can't be opened while private items are hidden — not from links, the palette or history either.
            if (!CanOpen(key)) return;

            if (CurrentPage != null && !ReferenceEquals(SelectedItem, item))
            {
                // (a page moving into its own window leaves once it's off screen here: PopOutAsync)
                if (!ReferenceEquals(CurrentPage, _moving)) await CurrentPage.OnNavigatedFromAsync();
                if (history && SelectedItem != null)
                {
                    _back.Add(SelectedItem.Key);
                    if (_back.Count > 50) _back.RemoveAt(0);
                    _forward.Clear();
                }
            }

            foreach (var n in AllNavItems) n.IsSelected = ReferenceEquals(n, item);
            SettingsItem.IsSelected = ReferenceEquals(SettingsItem, item);
            SelectedItem = item;
            ApplyFolding();
            // side by side: the left side gets the keys
            IsSideActive = false;

            // 2.0.0: kept since you were last here, and something it shows changed in another window meanwhile
            if (_pages.TryGetValue(key, out var kept) && !ReferenceEquals(kept, CurrentPage)) missed = await CatchUpAsync(key, kept);
            if (!_pages.TryGetValue(key, out var page))
            {
                page = CreatePage(item);
                _pages[key] = page;
            }
            if (!ReferenceEquals(CurrentPage, page)) CurrentPage = page;
            shown = page;
        }
        finally
        {
            _navigating = false;
            OnPropertyChanged(nameof(CanGoBack));
            OnPropertyChanged(nameof(CanGoForward));
        }
        if (_queued is { } next)
        {
            _queued = null;
            // (gone past before it was shown: it catches up next time)
            if (missed != null && shown != null) _behind[shown] = missed;
            await NavigateCoreAsync(next.Key, next.Parameter, next.History);
            return;
        }
        // Loading happens outside the lock, so a slow page never blocks the next click.
        // (NavigateTo doesn't wait for this, so a failure is written to the log here instead of vanishing.)
        if (shown == null) return;
        await LoadAsync(shown, parameter, key);
        if (missed != null && !_disposed) await RefreshInStepAsync(shown, key, missed);
    }

    [RelayCommand]
    public async Task GoBack()
    {
        // (a tab in its own window, or beside, isn't somewhere to go back to)
        while (_back.Count > 0 && IsElsewhere(_back[^1])) _back.RemoveAt(_back.Count - 1);
        if (_back.Count == 0 || SelectedItem == null) return;
        var target = _back[^1];
        _back.RemoveAt(_back.Count - 1);
        _forward.Add(SelectedItem.Key);
        await NavigateCoreAsync(target, null, history: false);
    }

    [RelayCommand]
    public async Task GoForward()
    {
        while (_forward.Count > 0 && IsElsewhere(_forward[^1])) _forward.RemoveAt(_forward.Count - 1);
        if (_forward.Count == 0 || SelectedItem == null) return;
        var target = _forward[^1];
        _forward.RemoveAt(_forward.Count - 1);
        _back.Add(SelectedItem.Key);
        await NavigateCoreAsync(target, null, history: false);
    }

    /// <summary>Ctrl+Tab / Ctrl+Shift+Tab: the next or previous page in the sidebar.</summary>
    public void NavigateRelative(int delta)
    {
        if (NavItems.Count == 0) return;
        int i = SelectedItem == null ? -1 : NavItems.IndexOf(SelectedItem);
        if (i < 0) i = delta > 0 ? -1 : 0;
        // (tabs in their own windows and the one beside are skipped: this goes round the left side's)
        for (int n = 0; n < NavItems.Count; n++)
        {
            i = (i + delta + NavItems.Count) % NavItems.Count;
            if (!IsElsewhere(NavItems[i].Key)) break;
        }
        NavigateTo(NavItems[i].Key);
    }

    public T? GetPage<T>(string key) where T : PageViewModel => _pages.TryGetValue(key, out var p) ? p as T : null;

    /// <inheritdoc />
    /// <inheritdoc />
    public async Task RestoredAsync(IReadOnlyCollection<string> tables, PageViewModel? from = null)
    {
        if (tables.Count > 0) OutsideChange(from, tables);
        await RefreshPinsAsync();
    }

    public async Task ForgetPageAsync(string pageKey)
    {
        // a tab in its own window (or beside) is on screen: it keeps in step by itself (OnDataChanged)
        if (IsElsewhere(pageKey)) return;
        if (!_pages.TryGetValue(pageKey, out var page) || ReferenceEquals(page, CurrentPage) || page.KeepOnRefresh) return;
        try { await page.FlushAsync(); } catch (Exception ex) { App.Log($"Saving {pageKey} before it reloads", ex); }
        // It may have been opened again meanwhile.
        if (ReferenceEquals(page, CurrentPage) || !_pages.TryGetValue(pageKey, out var still) || !ReferenceEquals(still, page)) return;
        (page as IDisposable)?.Dispose();
        _pages.Remove(pageKey);
        _behind.Remove(page);
    }

    public NavItem? FindNav(string key) => AllNavItems.FirstOrDefault(n => n.Key == key);

    /// <summary>True when the page is in the sidebar (not hidden in Settings).</summary>
    public bool IsVisible(string key) => NavItems.Any(n => n.Key == key);

    private void OnUnseenVideos(int count) => SetBadge("Videos", count);

    public void SetBadge(string key, int count)
    {
        if (FindNav(key) is { } nav) nav.Badge = count > 0 ? (count > 99 ? "99+" : count.ToString()) : null;
        ApplyFolding();
    }

    // ----- dashboard profiles -----

    private void RebuildDashboardShortcuts()
    {
        DashboardShortcuts.Clear();
        var all = _dashboards.All;
        var active = _dashboards.Active;
        for (int i = 0; i < all.Count; i++)
        {
            var p = all[i];
            if (string.IsNullOrEmpty(p.Icon)) continue;
            var tooltip = i < 9 ? $"{p.Name} dashboard  (Alt+{i + 1})" : $"{p.Name} dashboard";
            DashboardShortcuts.Add(new DashboardShortcut(p.Id, p.Name, p.Icon, ReferenceEquals(p, active), tooltip));
        }
    }

    [RelayCommand]
    private void OpenDashboardProfile(string? id)
    {
        if (id == null) return;
        _dashboards.Activate(id);
        if (SelectedItem?.Key != "Dashboard") NavigateTo("Dashboard");
    }

    /// <summary>Alt+1…9: the n-th dashboard profile (0-based). False when there's no such profile.</summary>
    public bool OpenDashboardProfileAt(int index)
    {
        if (!_dashboards.ActivateAt(index)) return false;
        if (SelectedItem?.Key != "Dashboard") NavigateTo("Dashboard");
        return true;
    }

    // ----- privacy -----

    private async void OnPrivacyVisibilityChanged()
    {
        RebuildNav();
        _ = RefreshPinsAsync();
        await ReloadPagesAsync(all: true);
    }

    /// <summary>A tab was marked private or not: the sidebar changes, and every page reloads (the tab's content may have left them).</summary>
    private async void OnPrivateTabsChanged()
    {
        RebuildNav();
        OnPropertyChanged(nameof(SelectedItem));
        _ = RefreshPinsAsync();
        await ReloadPagesAsync(all: true);
    }

    private async void OnPrivacyItemChanged(Entity item)
    {
        // a pinned thing made private (or not): its pin hides (or comes back)
        if (_settings.Current.Pins.Count > 0) _ = RefreshPinsAsync();
        // Something just became private while private items are hidden: the page reloads without it.
        if (item.IsPrivate && !_privacy.ShowPrivate) await ReloadPagesAsync(all: false);
    }

    /// <summary>
    /// Drops cached pages (all, or just the current one) and shows the current page again with fresh data. When the current
    /// page is a private tab that has just been hidden, the start page (or the dashboard) opens instead.
    /// </summary>
    public async Task ReloadPagesAsync(bool all) => await ReloadPagesAsync(all, refresh: false);

    /// <param name="refresh">F5: a page with something half-done (<see cref="PageViewModel.KeepOnRefresh"/>) stays as it is.</param>
    private async Task ReloadPagesAsync(bool all, bool refresh)
    {
        if (SelectedItem == null) return;
        var key = SelectedItem.Key;
        bool besideHadKeys = IsSideActive;
        object? parameter = null;
        if (!CanOpen(key))
        {
            var start = _settings.Current.StartPage;
            key = start != key && CanOpen(start) && !_tabWindows.IsOut(start) && (NavItems.Any(n => n.Key == start) || start == SettingsItem.Key) ? start
                : !_tabWindows.IsOut("Dashboard") ? "Dashboard" : MainFallback(key);
        }
        else if (CurrentPage is { } current)
        {
            try { parameter = current.ReloadParameter; } catch { /* reload without it */ }
        }
        // Back / forward never lead into a hidden tab.
        _back.RemoveAll(k => !CanOpen(k));
        _forward.RemoveAll(k => !CanOpen(k));
        var outside = new List<(string Key, object? Parameter)>();
        foreach (var (k, page) in _pages.ToList())
        {
            // tabs in their own windows (and the one beside) always: what changed may be on them too
            bool isOut = IsElsewhere(k);
            if (!all && k != SelectedItem.Key && !isOut) continue;
            if (refresh && page.KeepOnRefresh) continue;
            object? again = null;
            if (isOut)
            {
                try { again = page.ReloadParameter; } catch { /* reload without it */ }
            }
            try { await page.FlushAsync(); } catch { /* reload anyway */ }
            (page as IDisposable)?.Dispose();
            _pages.Remove(k);
            if (isOut) outside.Add((k, again));
        }
        foreach (var (k, again) in outside)
        {
            if (IsBeside(k))
            {
                // side by side: a fresh one beside (a private tab hidden now: one tab again)
                if (!CanOpen(k) || FindNav(k) is not { } beside) await CloseSideCoreAsync(leave: false);
                else
                {
                    var freshSide = CreatePage(beside);
                    _pages[k] = freshSide;
                    SidePage = freshSide;
                    _ = LoadAsync(freshSide, again, k);
                }
                continue;
            }
            if (_tabWindows.WindowOf(k) is not { } window) continue;
            if (!CanOpen(k) || FindNav(k) is not { } item)
            {
                // a private tab, hidden now: nothing of it stays on screen
                _tabWindows.Close(k, remember: false);
                if (FindNav(k) is { } gone) gone.IsOut = false;
                continue;
            }
            var fresh = CreatePage(item);
            _pages[k] = fresh;
            window.SetPage(fresh);
            _ = LoadAsync(fresh, again, k);
        }
        if (key != SelectedItem.Key)
        {
            // Leaving a tab that was just hidden: nothing of it may stay on screen.
            CurrentPage = null;
            SelectedItem = null;
        }
        await NavigateCoreAsync(key, parameter, history: false);
        if (besideHadKeys && SidePage != null) IsSideActive = true;
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
    }

    // ----- the sidebar's tab menu -----

    [RelayCommand]
    private void ToggleTabPrivate(NavItem? item)
    {
        if (item == null || !item.CanBePrivate) return;
        _privacy.SetTabPrivate(item.Key, !item.IsPrivate, item.Title);
    }

    [RelayCommand]
    private void HideTab(NavItem? item)
    {
        if (item == null || !item.CanHide) return;
        var hidden = HiddenKeys(_settings.Current.HiddenTabs).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!hidden.Add(item.Key)) return;
        _settings.Current.HiddenTabs = string.Join(",", hidden);
        App.Services.GetService<ToastService>()?.Show($"{item.Title} is hidden from the sidebar — search (Ctrl+K) still opens it", ToastKind.Info, "Undo", () =>
        {
            var again = HiddenKeys(_settings.Current.HiddenTabs).ToHashSet(StringComparer.OrdinalIgnoreCase);
            again.Remove(item.Key);
            _settings.Current.HiddenTabs = string.Join(",", again);
        }, durationMs: 5000);
    }

    /// <summary>The tab menu's "Open in its own window" / "Back into the main window".</summary>
    [RelayCommand]
    private async Task ToggleTabWindow(NavItem? item)
    {
        if (item == null || !item.CanPopOut) return;
        if (item.IsOut) await DockBackAsync(item.Key);
        else await PopOutAsync(item.Key);
    }

    /// <summary>The top bar's button: the open tab in its own window.</summary>
    [RelayCommand]
    private async Task PopOutCurrent()
    {
        if (SelectedItem is { CanPopOut: true } item) await PopOutAsync(item.Key);
    }

    [RelayCommand]
    private void OpenSidebarSettings() => NavigateTo("Settings", "Online");

    [RelayCommand]
    private void OpenPrivacySettings() => NavigateTo("Settings", "Privacy");

    public void ShowPalette() => PaletteRequested?.Invoke();

    [RelayCommand]
    private void OpenPalette() => ShowPalette();

    [RelayCommand]
    private async Task Lock() => await _session.LockAsync();

    [RelayCommand]
    private void ToggleSidebar() => IsSidebarCollapsed = !IsSidebarCollapsed;

    [RelayCommand]
    private void OpenSettings() => NavigateTo("Settings");

    [RelayCommand]
    private void OpenPage(string? key)
    {
        if (key != null) NavigateTo(key);
    }

    public void NavigateByIndex(int index)
    {
        if (index >= 0 && index < NavItems.Count) NavigateTo(NavItems[index].Key);
    }

    // ----- F5: every tab, fresh -----

    /// <summary>A refresh of every tab is running (the top bar's button turns).</summary>
    [ObservableProperty] private bool _isRefreshingAll;

    [RelayCommand]
    private Task RefreshAll() => RefreshAllAsync();

    /// <summary>
    /// F5 (1.5.0): every tab is read again from the database (anything unsaved is saved first) and the online parts are checked
    /// now — mail, videos, feeds and podcasts, stocks, GitHub — skipping tabs that are private and hidden. Mail and videos
    /// are only checked like this, or when their tab opens: nothing checks them in the background any more.
    /// </summary>
    public async Task RefreshAllAsync()
    {
        if (IsRefreshingAll) return;
        IsRefreshingAll = true;
        var toasts = App.Services.GetService<ToastService>();
        try
        {
            await ReloadPagesAsync(all: true, refresh: true);
            var web = App.Services.GetService<WebService>();
            if (web is not { IsAvailable: true })
            {
                toasts?.Info(web?.Enabled == false ? "Every tab reloaded (online features are off)" : "Every tab reloaded — you're offline, so nothing was checked online");
                return;
            }
            toasts?.Show("Every tab reloaded — checking mail, videos and feeds…", ToastKind.Info, durationMs: 2500);
            var found = new List<string>();
            var jobs = new List<Task>();
            async Task Run(string tab, Func<Task<string?>> job)
            {
                if (PrivacyState.IsTabHidden(tab) || !IsVisible(tab)) return;
                try { if (await job() is { Length: > 0 } text) found.Add(text); }
                catch (Exception ex) { App.Log($"Refreshing {tab}", ex); }
            }
            if (App.Services.GetService<MailService>() is { } mail)
                jobs.Add(Run("Mail", async () =>
                {
                    int before = mail.UnreadTotal;
                    await mail.SyncAllAsync(notify: false);
                    int more = mail.UnreadTotal - before;
                    return more > 0 ? (more == 1 ? "1 new email" : $"{more} new emails") : null;
                }));
            jobs.Add(Run("Videos", async () =>
            {
                int n = await _videos.RefreshAllAsync(notify: false);
                return n > 0 ? (n == 1 ? "1 new video" : $"{n} new videos") : null;
            }));
            if (App.Services.GetService<FeedService>() is { } feeds)
                jobs.Add(Run("Feeds", async () =>
                {
                    int n = await feeds.RefreshAllAsync(notify: false);
                    return n > 0 ? (n == 1 ? "1 new post" : $"{n} new posts and episodes") : null;
                }));
            if (App.Services.GetService<StockService>() is { } stocks)
                jobs.Add(Run("Stocks", async () => { await stocks.RefreshAsync(force: true); return null; }));
            if (App.Services.GetService<GitHubService>() is { } github)
                jobs.Add(Run("GitHub", async () =>
                {
                    var changes = await github.CheckAsync(quiet: true);
                    return changes.Count > 0 ? (changes.Count == 1 ? "1 change on GitHub" : $"{changes.Count} changes on GitHub") : null;
                }));
            // 1.5.3: the projects you follow
            if (App.Services.GetService<GitHubService>() is { } followed && followed.Following.Items.Count > 0)
                jobs.Add(Run("GitHub", async () =>
                {
                    // not forced: without a token each project is read at most every two hours (60 requests an hour)
                    var news = await followed.CheckFollowingAsync(quiet: true);
                    return news.Count > 0 ? (news.Count == 1 ? news[0].Text : GitHubUpdates.NewsText(news)) : null;
                }));
            await Task.WhenAll(jobs);
            toasts?.Show(found.Count == 0 ? "Every tab is up to date" : string.Join(" · ", found), ToastKind.Success, durationMs: 4000, title: found.Count == 0 ? null : "Refreshed");
        }
        finally { IsRefreshingAll = false; }
    }

    private async Task FlushAllAsync()
    {
        foreach (var page in _pages.Values)
        {
            try { await page.FlushAsync(); } catch { /* keep locking */ }
        }
    }

    public Task FlushAsync() => FlushAllAsync();

    public void Dispose()
    {
        _disposed = true;
        StopPins();
        // tabs in their own windows close while Satchel is locked, and open again when it's unlocked
        _tabWindows.ClosedByYou -= OnTabWindowClosed;
        _tabWindows.CloseAll(remember: true);
        foreach (var item in AllNavItems) item.IsOut = false;
        // the tab beside is there again too (AppSettings.SideTab stays as it is)
        foreach (var item in AllNavItems) item.IsBeside = false;
        SidePage = null;
        SideItem = null;
        IsSplit = false;
        DataChanges.SideBySide = false;
        if (Notifications.SourceOf == ToastSource) Notifications.SourceOf = null;
        DataChanges.Changed -= OnDataChanged;
        if (Behaviors.DnD.DroppedOutside == OnDroppedOutside) Behaviors.DnD.DroppedOutside = null;
        _stale.Clear();
        _behind.Clear();
        _session.Locking -= FlushAllAsync;
        _settings.Changed -= OnSettingChanged;
        _videos.UnseenChanged -= OnUnseenVideos;
        _dashboards.Changed -= RebuildDashboardShortcuts;
        _keys.Changed -= ApplyKeyBindings;
        _keys.Changed -= OnSidePanesChanged;
        _panes.Changed -= OnSidePanesChanged;
        _panes.ShownChanged -= OnSidePanesChanged;
        _privacy.VisibilityChanged -= OnPrivacyVisibilityChanged;
        _privacy.ItemChanged -= OnPrivacyItemChanged;
        _privacy.TabsChanged -= OnPrivateTabsChanged;
        Immersive.Changed -= OnImmersiveChanged;
        foreach (var page in _pages.Values) (page as IDisposable)?.Dispose();
        _pages.Clear();
        CurrentPage = null;
    }
}
