using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Downloads;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>Opens the Videos page playing this video at this moment (from the mini player, or when pages reload).</summary>
public sealed record VideoResume(int VideoId, double Start, bool Autoplay = true);

/// <summary>A channel group in the Videos side panel — or, with no group, the channels outside any group.</summary>
public sealed partial class ChannelGroupView : ObservableObject
{
    public ChannelGroupView(VideoGroup? group)
    {
        Group = group;
        _isCollapsed = group?.IsCollapsed ?? false;
    }

    public VideoGroup? Group { get; }
    public bool IsUngrouped => Group == null;
    public string Title => Group?.Name ?? "Other channels";
    public string ColorKey => Group?.Color ?? "slate";
    public string Icon => string.IsNullOrEmpty(Group?.Icon) ? Glyphs.Folder : Group!.Icon;
    public bool IsPrivate => Group?.IsPrivate ?? false;
    public ObservableCollection<VideoChannel> Channels { get; } = [];

    /// <summary>The ungrouped list only gets a header when there are groups above it.</summary>
    [ObservableProperty] private bool _showHeader = true;
    [ObservableProperty] private bool _isCollapsed;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private int _newCount;

    public bool IsEmpty => Channels.Count == 0;

    /// <summary>The line an empty list shows; it's part of the list, so dropping a channel on it works.</summary>
    public string EmptyHint => IsUngrouped ? "Drop here for no group" : "Drag channels here";
    /// <summary>"Other channels" only says so when there are groups (it has no header otherwise).</summary>
    public bool ShowHint => !IsUngrouped || ShowHeader;
    partial void OnShowHeaderChanged(bool value) => OnPropertyChanged(nameof(ShowHint));

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(ColorKey));
        OnPropertyChanged(nameof(Icon));
        OnPropertyChanged(nameof(IsPrivate));
    }
}

/// <summary>
/// A block of the video grid: everything (no header), or one channel, group or date range. In the list (<see
/// cref="VideosViewModel.Rows"/>) its header is a line of its own, with its videos after it unless it's folded.
/// </summary>
public sealed partial class VideoSection(string key, string title, string subtitle, bool hasHeader, IReadOnlyList<Video> items) : ObservableObject, Controls.ITileHeader
{
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Subtitle { get; } = subtitle;
    public bool HasHeader { get; } = hasHeader;
    public IReadOnlyList<Video> Items { get; } = items;
    [ObservableProperty] private bool _isCollapsed;
}

/// <summary>
/// YouTube companion: follow channels (RSS) and sort them into groups, save videos, browse them grouped and sorted, and
/// watch in the app — sized to fit any window, in theater mode, full screen or in a mini player — with timestamped
/// notes, chapters and a notes board.
/// </summary>
public sealed partial class VideosViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly WebService _web;
    private readonly VideoFeedService _feed;
    private readonly MiniPlayerService _mini;
    private readonly SessionService _session;
    private readonly VideoThumbs _thumbs;
    private List<Video> _all = [];
    private List<VideoGroup> _groups = [];
    private readonly HashSet<string> _collapsedSections = [];
    private readonly HashSet<int> _descriptionTried = [];
    private bool _loaded, _disposed;
    private DateTime _lastProgressSave;

    public VideosViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings, WebService web, VideoFeedService feed,
        MiniPlayerService mini, SessionService session, VideoDownloadService downloads, SiteSignIns signIns, VideoThumbs thumbs)
    {
        InitDownloads(downloads);
        InitSignIns(signIns);
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _web = web;
        _feed = feed;
        _mini = mini;
        _session = session;
        _thumbs = thumbs;
        _feed.Updated += OnFeedUpdated;
        _feed.Checked += OnFeedChecked;
        _mini.PropertyChanged += OnMiniChanged;
    }

    private void OnFeedChecked() => OnPropertyChanged(nameof(StatusText));

    /// <summary>
    /// On demand (1.5.0): opening Videos checks the channels when it's been half an hour (or not yet since Satchel started);
    /// nothing checks them in the background.
    /// </summary>
    private async Task CheckOnOpenAsync()
    {
        if (!_feed.OnDemand || !_web.IsAvailable || Channels.Count == 0 || _feed.IsChecking || IsRefreshing) return;
        if (_feed.LastRun is { } last && DateTime.Now - last < TimeSpan.FromMinutes(30)) return;
        IsRefreshing = true;
        OnPropertyChanged(nameof(StatusText));
        int added;
        try { added = await _feed.RefreshAllAsync(notify: false); }
        finally
        {
            IsRefreshing = false;
            OnPropertyChanged(nameof(StatusText));
        }
        if (added > 0) _toasts.Info(added == 1 ? "1 new video" : $"{added} new videos");
    }

    public override string Title => "Videos";
    public ObservableCollection<VideoChannel> Channels { get; } = [];
    public ObservableCollection<ChannelGroupView> ChannelGroups { get; } = [];
    /// <summary>The videos the grid shows, in order (all of them: the grid only makes the cards in sight).</summary>
    public ObservableCollection<Video> Visible { get; } = [];
    public ObservableCollection<VideoSection> Sections { get; } = [];
    /// <summary>What the grid lists: the sections' headers (<see cref="VideoSection"/>) and their videos, unless they're folded.</summary>
    public ObservableCollection<object> Rows { get; private set; } = [];
    public ObservableCollection<VideoNote> Notes { get; } = [];
    public ObservableCollection<VideoChapter> Chapters { get; } = [];
    public ObservableCollection<Video> UpNext { get; } = [];

    [ObservableProperty] private string _section = "New";
    [ObservableProperty] private VideoChannel? _selectedChannel;
    [ObservableProperty] private ChannelGroupView? _selectedGroup;
    [ObservableProperty] private Video? _playing;
    [ObservableProperty] private double _currentTime;
    [ObservableProperty] private double _duration;
    [ObservableProperty] private string _newNote = "";
    [ObservableProperty] private bool _isRefreshing;
    [ObservableProperty] private string _query = "";
    /// <summary>The embedded player is playing right now (not paused or ended).</summary>
    [ObservableProperty] private bool _isPlayerPlaying;
    [ObservableProperty] private bool _isFullscreen;
    /// <summary>The panel next to the video: "Notes" or "Chapters".</summary>
    [ObservableProperty] private string _sideTab = "Notes";
    [ObservableProperty] private bool _showDescription;

    public int NewCount => _all.Count(v => v.State == VideoState.New && v.ChannelId != null && (!HideShorts || !v.IsShort));
    public int LaterCount => _all.Count(v => v.IsWatchLater);
    public int SavedCount => _all.Count(v => v.IsSaved);
    public int InProgressCount => _all.Count(v => v.IsInProgress);
    public bool IsPlaying => Playing != null;
    public bool IsEmpty => Visible.Count == 0;
    public bool HasChannels => Channels.Count > 0;
    public bool HasGroups => _groups.Count > 0;
    public bool IsOnline => _web.IsAvailable;
    public bool PlayInApp => _settings.Current.VideoPlayInApp;
    public string CurrentTimeText => YouTube.FormatTime(CurrentTime);
    public bool HasChapters => Chapters.Count > 0;
    public bool HasDescription => !string.IsNullOrWhiteSpace(Playing?.Description);
    public bool IsChaptersTab => SideTab == "Chapters" && HasChapters;
    public string ResultText => Query.Trim().Length == 0 ? "" : Visible.Count == 1 ? "1 video" : $"{Visible.Count} videos";

    /// <summary>The mini player is showing a video (the Videos page says so and can take it back).</summary>
    public bool IsMiniOpen => _mini.IsOpen;
    public string MiniTitle => _mini.Title;

    public bool HideShorts
    {
        get => _settings.Current.VideoHideShorts;
        set
        {
            _settings.Current.VideoHideShorts = value;
            OnPropertyChanged();
            ApplyFilter();
            _ = _feed.PublishUnseenAsync();
        }
    }

    // ----- view options (kept in settings) -----

    public static IReadOnlyList<Choice<string>> GroupByChoices { get; } =
        [new("none", "No grouping"), new("channel", "By channel"), new("group", "By channel group"), new("date", "By date")];

    public static IReadOnlyList<Choice<string>> SortChoices { get; } =
        [new("newest", "Newest first"), new("oldest", "Oldest first"), new("title", "Title A–Z"), new("channel", "Channel A–Z")];

    public static IReadOnlyList<Choice<double>> SpeedChoices { get; } =
        [new(0.5, "0.5×"), new(0.75, "0.75×"), new(1, "Normal"), new(1.25, "1.25×"), new(1.5, "1.5×"), new(1.75, "1.75×"), new(2, "2×")];

    public string GroupBy
    {
        get => _settings.Current.VideoGroupBy;
        set
        {
            if (value == null || value == _settings.Current.VideoGroupBy) return;
            _settings.Current.VideoGroupBy = value;
            _collapsedSections.Clear();
            OnPropertyChanged();
            BuildSections();
        }
    }

    public string Sort
    {
        get => _settings.Current.VideoSort;
        set
        {
            if (value == null || value == _settings.Current.VideoSort) return;
            _settings.Current.VideoSort = value;
            OnPropertyChanged();
            ApplyFilter();
        }
    }

    public string CardSize
    {
        get => _settings.Current.VideoCardSize;
        set
        {
            if (value == null || value == _settings.Current.VideoCardSize) return;
            _settings.Current.VideoCardSize = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CardMinWidth));
            OnPropertyChanged(nameof(TileMinWidth));
            OnPropertyChanged(nameof(IsSmallCards));
        }
    }

    /// <summary>The narrowest a video card gets; the grid fits as many as it can and stretches them to the full width.</summary>
    public double CardMinWidth => CardSize switch { "S" => 196, "L" => 340, _ => 256 };

    /// <summary>
    /// After 1.6.2: how the videos are shown — "grid" (cards), "list" (a line each) or "details" (a line each with the
    /// description, its links and its times).
    /// </summary>
    public string ViewMode
    {
        get => _settings.Current.VideoView is "list" or "details" ? _settings.Current.VideoView : "grid";
        set
        {
            if (value is not ("grid" or "list" or "details") || value == ViewMode) return;
            _settings.Current.VideoView = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsGridView));
            OnPropertyChanged(nameof(IsSmallCards));
            OnPropertyChanged(nameof(TileMinWidth));
            OnPropertyChanged(nameof(TileRatio));
            OnPropertyChanged(nameof(TileHeight));
            OnPropertyChanged(nameof(TileRowSpacing));
        }
    }

    public bool IsGridView => ViewMode == "grid";
    /// <summary>Small cards: their buttons leave out the mini player (it's in the menu too).</summary>
    public bool IsSmallCards => IsGridView && CardSize == "S";

    // The grid's tiles for each view: cards fit as many to a line as they can; lines and details are one to a line.
    public double TileMinWidth => IsGridView ? CardMinWidth : 0;
    public double TileRatio => IsGridView ? 0.5625 : 0;
    public double TileHeight => ViewMode switch { "list" => 64, "details" => 160, _ => 70 };
    public double TileRowSpacing => ViewMode switch { "list" => 2, "details" => 8, _ => 20 };

    [RelayCommand]
    private void SetViewMode(string? mode)
    {
        if (mode != null) ViewMode = mode;
    }

    public bool IsTheater
    {
        get => _settings.Current.VideoTheater;
        set
        {
            _settings.Current.VideoTheater = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowNotesPanel));
        }
    }

    /// <summary>The notes and chapters panel next to the video (not in theater mode or full screen).</summary>
    public bool ShowNotesPanel => !IsTheater && !IsFullscreen;

    public bool Autoplay
    {
        get => _settings.Current.VideoAutoplay;
        set
        {
            _settings.Current.VideoAutoplay = value;
            OnPropertyChanged();
        }
    }

    public double Speed => _settings.Current.VideoSpeed;
    public string SpeedText => MiniPlayerService.SpeedLabel(Speed);
    public bool IsSpeedChanged => Math.Abs(Speed - 1) > 0.01;

    public string SectionTitle => Section switch
    {
        "New" => "New uploads",
        "Continue" => "Continue watching",
        "Later" => "Watch later",
        "Saved" => "Saved videos",
        "History" => "Watched",
        "Downloads" => "Downloads",
        "Channel" => SelectedChannel?.Title ?? "Channel",
        "Group" => SelectedGroup?.Title ?? "Group",
        "Playlist" => SelectedPlaylist?.Name ?? "Playlist",
        _ => "All videos"
    };

    public string StatusText
    {
        get
        {
            if (!_web.Enabled) return "Online features are off (Settings → Sidebar & online)";
            if (!_web.IsAvailable) return "Offline — showing saved videos";
            if (IsRefreshing) return "Checking channels…";
            var last = Channels.Where(c => c.LastCheckedAt.HasValue).Select(c => c.LastCheckedAt!.Value).DefaultIfEmpty().Max();
            if (_feed.LastRun is { } run && run > last) last = run;
            return last == default ? "Not checked yet" : $"Checked {Format.Relative(last)}";
        }
    }

    /// <summary>The view seeks the player when a timestamp is clicked.</summary>
    public event Action<double>? SeekRequested;
    /// <summary>The view loads a video into the player (id, start seconds).</summary>
    public event Action<string, double, string?>? PlayRequested;
    /// <summary>The view sets the player's speed.</summary>
    public event Action<double>? SpeedRequested;
    /// <summary>The view leaves the page's own full screen (Satchel ended full screen from its side).</summary>
    public event Action? ExitFullScreenRequested;
    /// <summary>The view puts the keyboard focus in the note box.</summary>
    public event Action? NoteFocusRequested;
    /// <summary>The view puts the keyboard focus in the search box.</summary>
    public event Action? SearchRequested;

    // after 1.6.2: another list, nothing picked
    partial void OnSelectedChannelChanged(VideoChannel? value) => ClearPick();
    partial void OnSelectedGroupChanged(ChannelGroupView? value) => ClearPick();

    partial void OnSectionChanged(string value)
    {
        ClearPick();
        if (value != "Channel") SelectedChannel = null;
        if (value != "Group") SelectedGroup = null;
        if (value != "Playlist") SelectedPlaylist = null;
        foreach (var g in ChannelGroups) g.IsSelected = ReferenceEquals(g, SelectedGroup);
        OnPropertyChanged(nameof(SectionTitle));
        OnPropertyChanged(nameof(IsDownloadsSection));
        if (value == "Downloads") { RaiseDownloadCounts(); _ = RefreshToolsTextAsync(); }
        ApplyFilter();
    }

    partial void OnQueryChanged(string value) => ApplyFilter();

    // after 1.6.2: what plays is never tidied away
    partial void OnPlayingChanged(Video? oldValue, Video? newValue)
    {
        if (oldValue != null) VideoTidy.Playing.Remove(oldValue.Id);
        if (newValue != null) VideoTidy.Playing.Add(newValue.Id);
    }

    partial void OnPlayingChanged(Video? value)
    {
        OnPropertyChanged(nameof(IsPlaying));
        OnPropertyChanged(nameof(HasDescription));
        OnPropertyChanged(nameof(StreamText));
        OnPropertyChanged(nameof(OpenOnSiteText));
        OnPropertyChanged(nameof(OpenOnSiteLong));
        if (!_suppressPlayingReload)
        {
            // A different video (not the same one reloaded after a feed check): it hasn't started yet.
            IsPlayerPlaying = false;
            ShowDescription = false;
        }
        if (value == null) IsFullscreen = false;
        RefreshUpNext();
        BuildChapters();
        _ = LoadNotesAsync(value);
        if (value != null) _ = FetchDescriptionAsync(value);
    }

    partial void OnIsFullscreenChanged(bool value)
    {
        Immersive.Set(value);
        OnPropertyChanged(nameof(ShowNotesPanel));
    }

    partial void OnSideTabChanged(string value) => OnPropertyChanged(nameof(IsChaptersTab));

    partial void OnCurrentTimeChanged(double value)
    {
        OnPropertyChanged(nameof(CurrentTimeText));
        HighlightChapter(value);
    }

    private void OnMiniChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MiniPlayerService.Video) or nameof(MiniPlayerService.IsOpen))
        {
            OnPropertyChanged(nameof(IsMiniOpen));
            OnPropertyChanged(nameof(MiniTitle));
        }
    }

    private void RefreshUpNext()
    {
        UpNext.Clear();
        if (Playing == null) return;
        var pool = Visible.Where(v => !ReferenceEquals(v, Playing)).ToList();
        if (pool.Count == 0 && Playing.ChannelId != null)
            pool = _all.Where(v => v.ChannelId == Playing.ChannelId && !ReferenceEquals(v, Playing)).OrderByDescending(v => v.PublishedAt).ToList();
        // Start after the video that's playing, so "up next" really is next in the list.
        int at = Visible.IndexOf(Playing);
        if (at >= 0) pool = Visible.Skip(at + 1).Concat(Visible.Take(at)).Where(v => !ReferenceEquals(v, Playing)).ToList();
        foreach (var v in pool.Take(12)) UpNext.Add(v);
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        OnPropertyChanged(nameof(AskBeforeDeleting));
        if (!_loaded) await LoadAsync();
        else _ = CheckDownloadsAsync(); // files may have been moved or deleted while the tab was away
        switch (parameter)
        {
            case VideoRequest request: await OpenRequestAsync(request); break;
            case VideoResume resume when _all.FirstOrDefault(v => v.Id == resume.VideoId) is { } video: await Play(video, resume.Start); break;
            case int id when _all.FirstOrDefault(v => v.Id == id) is { } video: await Play(video); break;
            case "New": Section = "New"; break;
            case "add": await SaveVideo(); break;
            case "Downloads": Section = "Downloads"; break;
            case "follow": await FollowChannel(); break;
            // 2.0.0: a channel (the clean-up pass opens one)
            case ItemRef { Id: 0 } channelRef when Channels.FirstOrDefault(c => c.Id == channelRef.ParentId) is { } channel: SelectChannel(channel); break;
        }
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(IsMiniOpen));
        _ = CheckOnOpenAsync();
    }

    /// <summary>
    /// Leaving the tab while a video plays: it carries on in the mini player (Settings → Sidebar &amp; online), otherwise your
    /// place is saved for next time.
    /// </summary>
    public override async Task OnNavigatedFromAsync()
    {
        IsFullscreen = false;
        if (Playing != null && IsPlayerPlaying && PlayInApp && _settings.Current.VideoMiniOnLeave) await PopOut();
        else await SaveProgressAsync();
        await base.OnNavigatedFromAsync();
    }

    /// <summary>After a reload (private items shown or hidden) the same video continues — if it's still visible.</summary>
    public override object? ReloadParameter => Playing is { Id: > 0 } v ? new VideoResume(v.Id, CurrentTime, IsPlayerPlaying) : null;

    /// <summary>2.0.0: a video playing isn't interrupted by a change made in another window.</summary>
    public override bool IsBusyForInStep => Playing != null && IsPlayerPlaying;

    public override bool OnEscape()
    {
        if (IsFullscreen) { ExitFullscreen(); return true; }
        if (Playing != null) { _ = ClosePlayer(); return true; }
        if (Query.Length > 0) { Query = ""; return true; }
        return false;
    }

    public override void OnSearchShortcut() => SearchRequested?.Invoke();

    /// <summary>
    /// Every video, without its picture (after 1.6.2): the pictures are read as cards come into sight (<see cref="VideoThumbs"/>),
    /// so thousands of videos don't hold thousands of pictures; saving one leaves its stored picture as it is.
    /// </summary>
    private static List<Video> ReadVideos(AppDbContext db) => db.Videos.Select(v => new Video
    {
        Id = v.Id, CreatedAt = v.CreatedAt, UpdatedAt = v.UpdatedAt, IsPrivate = v.IsPrivate, YoutubeId = v.YoutubeId, Site = v.Site, SourceUrl = v.SourceUrl,
        TabId = v.TabId, ChannelId = v.ChannelId, Title = v.Title, Author = v.Author, Notes = v.Notes, PublishedAt = v.PublishedAt, State = v.State,
        IsSaved = v.IsSaved, IsWatchLater = v.IsWatchLater, IsShort = v.IsShort, BoardId = v.BoardId, Position = v.Position, Duration = v.Duration,
        Views = v.Views, WatchedAt = v.WatchedAt, Description = v.Description, DownloadFile = v.DownloadFile, DownloadedAt = v.DownloadedAt,
        DownloadBytes = v.DownloadBytes, DownloadQuality = v.DownloadQuality, LacksThumbnail = true
    }).ToList();

    private async Task LoadAsync()
    {
        var (channels, videos, groups, tabs, playlists, items) = await _store.RunAsync(db => (
            db.VideoChannels.OrderBy(c => c.SortOrder).ToList(),
            ReadVideos(db),
            db.VideoGroups.OrderBy(g => g.SortOrder).ToList(),
            db.VideoTabs.OrderBy(t => t.SortOrder).ToList(),
            db.VideoPlaylists.OrderBy(p => p.SortOrder).ToList(),
            db.VideoPlaylistItems.ToList()));
        // pictures that weren't there may be now (a playlist's, fetched since)
        _thumbs.ForgetMissing();
        // The new rows keep what the last check found about their downloads until the next check (which follows): the
        // badges don't flicker, and the menus offer the right things meanwhile.
        var before = _everyVideo.Where(v => v.DownloadState != DownloadState.None).ToDictionary(v => v.Id);
        foreach (var v in videos)
            if (before.TryGetValue(v.Id, out var old))
            {
                v.DownloadState = old.DownloadState;
                v.DownloadProgress = old.DownloadProgress;
                v.DownloadStatus = old.DownloadStatus;
            }
        _everyChannel = channels;
        _everyVideo = videos;
        _everyGroup = groups;
        _tabs = tabs;
        _everyPlaylist = playlists;
        _items = items;
#pragma warning disable MVVMTK0034 // the tab opened last time, without the switching logic (nothing is loaded yet)
        if (!_loaded) _currentTab = _settings.Current.VideoTab;
#pragma warning restore MVVMTK0034
        ScopeToTab();
        _loaded = true;
        RebuildGroups();
        RefreshCounts();
        if (NewCount == 0 && Section == "New") Section = SavedCount + LaterCount > 0 ? (LaterCount > 0 ? "Later" : "Saved") : "All";
        if (Section == "Group" && SelectedGroup?.Group is { } g && ChannelGroups.FirstOrDefault(x => x.Group?.Id == g.Id) is { } again) SelectedGroup = again;
        ApplyFilter();
        _ = CheckDownloadsAsync();
    }

    private async void OnFeedUpdated()
    {
        if (!_loaded) return;
        var current = Playing?.Id;
        await LoadAsync();
        OnPropertyChanged(nameof(StatusText));
        if (current != null && _all.FirstOrDefault(v => v.Id == current) is { } same && !ReferenceEquals(same, Playing))
        {
            // Keep the live position: the reloaded row has the one saved a little earlier.
            same.Position = Playing?.Position ?? same.Position;
            _suppressPlayingReload = true;
            Playing = same;
            _suppressPlayingReload = false;
        }
    }

    private bool _suppressPlayingReload;

    // ----- side panel: groups of channels -----

    private void RebuildGroups()
    {
        var selected = SelectedGroup?.Group?.Id;
        ChannelGroups.Clear();
        var ids = _groups.Select(g => g.Id).ToHashSet();
        foreach (var g in _groups)
        {
            var view = new ChannelGroupView(g);
            foreach (var c in Channels.Where(c => c.GroupId == g.Id)) view.Channels.Add(c);
            view.Refresh();
            ChannelGroups.Add(view);
        }
        var others = new ChannelGroupView(null) { ShowHeader = _groups.Count > 0 };
        foreach (var c in Channels.Where(c => c.GroupId is not int id || !ids.Contains(id))) others.Channels.Add(c);
        others.Refresh();
        ChannelGroups.Add(others);
        if (selected != null && Section == "Group") SelectedGroup = ChannelGroups.FirstOrDefault(x => x.Group?.Id == selected);
        foreach (var view in ChannelGroups) view.IsSelected = ReferenceEquals(view, SelectedGroup);
        OnPropertyChanged(nameof(HasGroups));
        OnPropertyChanged(nameof(HasChannels));
    }

    private void RefreshCounts()
    {
        // one pass each (thousands of videos: not a count per channel, tab and playlist over all of them)
        var perChannel = new Dictionary<int, int>();
        foreach (var v in _all)
            if (v is { State: VideoState.New, ChannelId: int c } && (!HideShorts || !v.IsShort))
                perChannel[c] = perChannel.GetValueOrDefault(c) + 1;
        foreach (var c in Channels) c.NewCount = perChannel.GetValueOrDefault(c.Id);
        foreach (var g in ChannelGroups) g.NewCount = g.Channels.Sum(c => c.NewCount);
        var perTab = NewPerTab();
        foreach (var t in Tabs) t.NewCount = perTab.GetValueOrDefault(t.Id);
        var watched = _everyVideo.Where(v => v.State == VideoState.Watched).Select(v => v.Id).ToHashSet();
        var lists = _items.GroupBy(i => i.PlaylistId).ToDictionary(g => g.Key, g => g.Select(i => i.VideoId).ToHashSet());
        foreach (var p in Playlists) p.Watched = lists.TryGetValue(p.Id, out var ids) ? ids.Count(watched.Contains) : 0;
        OnPropertyChanged(nameof(NewCount));
        OnPropertyChanged(nameof(LaterCount));
        OnPropertyChanged(nameof(SavedCount));
        OnPropertyChanged(nameof(InProgressCount));
        OnPropertyChanged(nameof(HasChannels));
    }

    // ----- the grid: filter, search, sort, group -----

    private DateTime SortDate(Video v) => Section switch
    {
        "History" => v.WatchedAt ?? v.UpdatedAt,
        "Downloads" => v.DownloadedAt ?? DateTime.MaxValue,
        "Continue" => v.UpdatedAt,
        _ => v.PublishedAt ?? v.CreatedAt
    };

    private void ApplyFilter()
    {
        IEnumerable<Video> items = Section switch
        {
            "New" => _all.Where(v => v.State == VideoState.New && v.ChannelId != null),
            "Continue" => _all.Where(v => v.IsInProgress),
            "Later" => _all.Where(v => v.IsWatchLater),
            "Saved" => _all.Where(v => v.IsSaved),
            "History" => _all.Where(v => v.State == VideoState.Watched),
            "Downloads" => _all.Where(v => v.HasDownload || v.IsDownloading || v.IsDownloadFailed),
            "Channel" when SelectedChannel != null => _all.Where(v => v.ChannelId == SelectedChannel.Id),
            "Group" when SelectedGroup != null => GroupVideos(SelectedGroup),
            "Playlist" when SelectedPlaylist != null => PlaylistVideos(SelectedPlaylist),
            // a playlist's videos show in their playlist, unless they're more (saved, later, downloaded, a channel's)
            _ => _all.Where(v => v.ChannelId != null || v.IsSaved || v.IsWatchLater || v.HasDownload || v.State == VideoState.Watched || !_inPlaylist.Contains(v.Id))
        };
        if (HideShorts) items = items.Where(v => !v.IsShort);
        var words = Query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length > 0)
            items = items.Where(v => words.All(w => v.Title.Contains(w, StringComparison.CurrentCultureIgnoreCase) || v.Author.Contains(w, StringComparison.CurrentCultureIgnoreCase)));
        // a playlist keeps its own order
        if (Section != "Playlist") items = Sort switch
        {
            "oldest" => items.OrderBy(SortDate),
            "title" => items.OrderBy(v => v.Title, StringComparer.CurrentCultureIgnoreCase),
            "channel" => items.OrderBy(v => v.Author, StringComparer.CurrentCultureIgnoreCase).ThenByDescending(SortDate),
            _ => items.OrderByDescending(SortDate)
        };
        // all of them (it was the first 300 until 1.6.2): the grid only makes the cards in sight
        var list = items.ToList();
        if (!list.SequenceEqual(Visible, ReferenceEqualityComparer.Instance))
        {
            Visible.Clear();
            foreach (var v in list) Visible.Add(v);
        }
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ResultText));
        OnPropertyChanged(nameof(PlaylistInfo));
        BuildSections();
        KeepPickInList();
        if (Playing != null) RefreshUpNext();
    }

    private IEnumerable<Video> GroupVideos(ChannelGroupView group)
    {
        var ids = group.Channels.Select(c => c.Id).ToHashSet();
        return _all.Where(v => v.ChannelId is int id && ids.Contains(id));
    }

    /// <summary>Splits the visible videos into blocks with headers: by channel, by channel group or by date.</summary>
    private void BuildSections()
    {
        Sections.Clear();
        if (Visible.Count == 0)
        {
            ShowRows();
            return;
        }
        IEnumerable<(string Key, string Title, List<Video> Items)> groups = GroupBy switch
        {
            "channel" => Visible.GroupBy(v => v.ChannelId?.ToString() ?? "a:" + v.Author)
                .Select(g => (g.Key, ChannelName(g.First()), g.ToList()))
                .OrderBy(x => x.Item2, StringComparer.CurrentCultureIgnoreCase),
            "group" => Visible.GroupBy(GroupKeys())
                .Select(g => (g.Key, GroupName(g.Key), g.ToList()))
                .OrderBy(x => GroupRank(x.Key)),
            "date" => Visible.GroupBy(v => DateBucket(SortDate(v)))
                .Select(g => (g.Key.ToString(), DateBucketName(g.Key), g.ToList()))
                .OrderBy(x => int.Parse(x.Item1)),
            _ => [("all", "", Visible.ToList())]
        };
        foreach (var (key, title, items) in groups)
        {
            bool header = GroupBy != "none";
            var section = new VideoSection(key, title, items.Count == 1 ? "1 video" : $"{items.Count:#,0} videos", header, items)
            {
                IsCollapsed = header && _collapsedSections.Contains(key)
            };
            section.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(VideoSection.IsCollapsed)) return;
                if (section.IsCollapsed) _collapsedSections.Add(section.Key);
                else _collapsedSections.Remove(section.Key);
                ShowRows();
            };
            Sections.Add(section);
        }
        ShowRows();
    }

    /// <summary>The grid's list: each section's header (when it has one), then its videos unless it's folded.</summary>
    private void ShowRows()
    {
        var list = new List<object>(Visible.Count + Sections.Count);
        foreach (var s in Sections)
        {
            if (s.HasHeader) list.Add(s);
            if (!s.IsCollapsed) list.AddRange(s.Items);
        }
        if (list.Count == Rows.Count && list.SequenceEqual(Rows, ReferenceEqualityComparer.Instance)) return;
        // a few videos gone (deleted, watched, moved): they go one by one, so the others glide up
        if (list.Count < Rows.Count && Rows.Count - list.Count <= 60 && GroupBy == "none")
        {
            var gone = new List<int>();
            int j = 0;
            for (int i = 0; i < Rows.Count; i++)
            {
                if (j < list.Count && ReferenceEquals(Rows[i], list[j])) j++;
                else gone.Add(i);
            }
            if (j == list.Count && gone.Count == Rows.Count - list.Count)
            {
                for (int i = gone.Count - 1; i >= 0; i--) Rows.RemoveAt(gone[i]);
                return;
            }
        }
        Rows = new ObservableCollection<object>(list);
        OnPropertyChanged(nameof(Rows));
    }

    private string ChannelName(Video v) =>
        v.ChannelId is int id && Channels.FirstOrDefault(c => c.Id == id) is { } c ? c.Title : v.Author.Length > 0 ? v.Author : "Other videos";

    /// <summary>A video's channel group ("g12"), "other" (a channel in none) or "saved" (no channel) — looked up once per grouping.</summary>
    private Func<Video, string> GroupKeys()
    {
        var groups = _groups.Select(g => g.Id).ToHashSet();
        var keys = Channels.ToDictionary(c => c.Id, c => c.GroupId is int g && groups.Contains(g) ? "g" + g : "other");
        return v => v.ChannelId is not int id ? "saved" : keys.GetValueOrDefault(id, "other");
    }

    private string GroupName(string key) => key switch
    {
        "saved" => "Saved videos",
        "other" => _groups.Count > 0 ? "Other channels" : "Channels",
        _ => _groups.FirstOrDefault(g => "g" + g.Id == key)?.Name ?? "Group"
    };

    private int GroupRank(string key) => key switch
    {
        "other" => 10_000,
        "saved" => 10_001,
        _ => _groups.FindIndex(g => "g" + g.Id == key)
    };

    /// <summary>0 today, 1 yesterday, 2 this week, 3 last week, 4 this month, 5 earlier this year, 6 older.</summary>
    private static int DateBucket(DateTime date)
    {
        var today = DateTime.Today;
        var day = date.Date;
        if (day >= today) return 0;
        if (day == today.AddDays(-1)) return 1;
        int offset = ((int)today.DayOfWeek - (Format.WeekStartsMonday ? 1 : 0) + 7) % 7;
        var weekStart = today.AddDays(-offset);
        if (day >= weekStart) return 2;
        if (day >= weekStart.AddDays(-7)) return 3;
        if (day >= new DateTime(today.Year, today.Month, 1)) return 4;
        if (day.Year == today.Year) return 5;
        return 6;
    }

    private static string DateBucketName(int bucket) => bucket switch
    {
        0 => "Today",
        1 => "Yesterday",
        2 => "This week",
        3 => "Last week",
        4 => "Earlier this month",
        5 => "Earlier this year",
        _ => "Older"
    };

    [RelayCommand]
    private void ToggleSection(VideoSection? section)
    {
        if (section != null) section.IsCollapsed = !section.IsCollapsed;
    }

    [RelayCommand]
    private void SetCardSize(string? size)
    {
        if (size != null) CardSize = size;
    }

    [RelayCommand]
    private void ClearQuery() => Query = "";

    // ----- navigation -----

    [RelayCommand]
    private void SelectSection(string? section)
    {
        if (section != null) Section = section;
    }

    [RelayCommand]
    private void SelectChannel(VideoChannel? channel)
    {
        if (channel == null) return;
        SelectedChannel = channel;
        if (Section == "Channel") { OnPropertyChanged(nameof(SectionTitle)); ApplyFilter(); }
        else Section = "Channel";
    }

    [RelayCommand]
    private void SelectGroup(ChannelGroupView? group)
    {
        if (group == null) return;
        SelectedGroup = group;
        foreach (var g in ChannelGroups) g.IsSelected = ReferenceEquals(g, group);
        if (Section == "Group") { OnPropertyChanged(nameof(SectionTitle)); ApplyFilter(); }
        else Section = "Group";
    }

    // ----- channel groups -----

    [RelayCommand]
    private async Task ToggleGroupCollapsed(ChannelGroupView? view)
    {
        if (view == null) return;
        view.IsCollapsed = !view.IsCollapsed;
        if (view.Group is { } g)
        {
            g.IsCollapsed = view.IsCollapsed;
            await _store.UpdateAsync(g);
        }
    }

    private string? GroupNameProblem(string name, VideoGroup? except) =>
        _groups.Any(g => !ReferenceEquals(g, except) && string.Equals(g.Name, name, StringComparison.CurrentCultureIgnoreCase))
            ? $"You already have a group called “{name}”." : null;

    [RelayCommand]
    private async Task NewGroup() => await CreateGroupAsync(null);

    private async Task<VideoGroup?> CreateGroupAsync(VideoChannel? andMove)
    {
        var colors = new[] { "sky", "teal", "amber", "rose", "green", "orange", "blue", "red" };
        var dialog = new CategoryDialogViewModel("New channel group",
            "Sort your channels into groups — Study, Music, Gaming… Click a group to see all its videos; drag channels onto it.",
            "e.g. Study, Music, Cooking", CategoryDialogViewModel.GroupIcons, color: colors[_groups.Count % colors.Length],
            validate: name => GroupNameProblem(name, null));
        if (await _dialogs.ShowAsync(dialog) is not true) return null;
        var group = new VideoGroup
        {
            Name = dialog.Name, Icon = dialog.Icon, Color = dialog.Color, TabId = CurrentTabId,
            SortOrder = _groups.Count == 0 ? 0 : _groups.Max(g => g.SortOrder) + 1
        };
        await _store.AddAsync(group);
        _groups.Add(group);
        _everyGroup.Add(group);
        if (andMove != null) await MoveChannelAsync(andMove, group);
        else RebuildGroups();
        RefreshCounts();
        _toasts.Success(andMove == null ? $"Group “{group.Name}” created — drag channels onto it" : $"{andMove.Title} is in “{group.Name}”");
        return group;
    }

    [RelayCommand]
    private async Task EditGroup(ChannelGroupView? view)
    {
        if (view?.Group is not { } g) return;
        var dialog = new CategoryDialogViewModel("Edit group", "Its channels stay where they are; deleting the group moves them to “Other channels”.",
            "Group name", CategoryDialogViewModel.GroupIcons, g.Name, g.Icon, g.Color, "Delete group", name => GroupNameProblem(name, g));
        var result = await _dialogs.ShowAsync(dialog);
        if (result is "delete") { await DeleteGroup(view); return; }
        if (result is not true) return;
        g.Name = dialog.Name;
        g.Icon = dialog.Icon;
        g.Color = dialog.Color;
        await _store.UpdateAsync(g);
        view.Refresh();
        OnPropertyChanged(nameof(SectionTitle));
        if (GroupBy == "group") BuildSections();
    }

    [RelayCommand]
    private async Task DeleteGroup(ChannelGroupView? view)
    {
        if (view?.Group is not { } g) return;
        if (_settings.Current.ConfirmDeletes && !await MayDeleteAsync($"Delete “{g.Name}”?",
                "Only the group goes — its channels and their videos stay, under “Other channels”.", "Delete group")) return;
        var members = Channels.Where(c => c.GroupId == g.Id).ToList();
        foreach (var c in members) c.GroupId = null;
        // one entry in Recently deleted: putting the group back puts its channels back in it
        await _store.BinAsync(g, db =>
        {
            foreach (var c in members)
            {
                db.Attach(c);
                db.Entry(c).Property(x => x.GroupId).IsModified = true;
            }
            db.Remove(g);
            db.SaveChanges();
        });
        _groups.Remove(g);
        _everyGroup.Remove(g);
        if (ReferenceEquals(SelectedGroup, view)) Section = "All";
        RebuildGroups();
        RefreshCounts();
        ApplyFilter();
        var ids = members.Select(c => c.Id).ToList();
        _toasts.Show($"“{g.Name}” deleted — its channels are under “Other channels”", ToastKind.Info, "Undo", async () =>
        {
            await _store.RunAsync(db =>
            {
                db.Add(g);
                db.SaveChanges();
                db.VideoChannels.IgnoreQueryFilters().Where(c => ids.Contains(c.Id)).ExecuteUpdate(s => s.SetProperty(c => c.GroupId, g.Id));
            });
            if (!_disposed) await LoadAsync();
        });
    }

    [RelayCommand]
    private async Task MoveGroup(object? args)
    {
        // "up" / "down" via the group's menu.
        if (args is not object[] { Length: 2 } a || a[0] is not ChannelGroupView { Group: { } g } || a[1] is not string dir) return;
        int i = _groups.IndexOf(g), j = dir == "up" ? i - 1 : i + 1;
        if (i < 0 || j < 0 || j >= _groups.Count) return;
        (_groups[i], _groups[j]) = (_groups[j], _groups[i]);
        for (int k = 0; k < _groups.Count; k++) _groups[k].SortOrder = k;
        await _store.SaveOrderAsync(_groups, x => x.SortOrder);
        RebuildGroups();
        RefreshCounts();
    }

    [RelayCommand]
    private async Task MoveGroupUp(ChannelGroupView? view) => await MoveGroup(new object?[] { view, "up" });

    [RelayCommand]
    private async Task MoveGroupDown(ChannelGroupView? view) => await MoveGroup(new object?[] { view, "down" });

    [RelayCommand]
    private async Task ToggleGroupNotify(ChannelGroupView? view)
    {
        if (view == null || view.Channels.Count == 0) return;
        bool on = !view.Channels.All(c => c.Notify);
        foreach (var c in view.Channels) c.Notify = on;
        await _store.UpdateRangeAsync(view.Channels.ToList());
        _toasts.Info(on ? $"You'll be told about new videos in “{view.Title}”" : $"No more notifications for “{view.Title}”");
    }

    [RelayCommand]
    private async Task MarkGroupSeen(ChannelGroupView? view)
    {
        if (view == null) return;
        var ids = view.Channels.Select(c => c.Id).ToHashSet();
        await MarkSeenAsync(_all.Where(v => v.State == VideoState.New && v.ChannelId is int id && ids.Contains(id)).ToList());
    }

    /// <summary>
    /// New videos seen, in one write however many (after 1.6.2: thousands were saved one by one, every column) — not an edit
    /// for Recently changed.
    /// </summary>
    private async Task MarkSeenAsync(List<Video> targets)
    {
        if (targets.Count == 0) return;
        foreach (var v in targets) v.State = VideoState.Seen;
        var ids = targets.Select(v => v.Id).Where(id => id > 0).ToList();
        await _store.RunAsync(db => db.Videos.IgnoreQueryFilters().Where(v => ids.Contains(v.Id) && v.State == VideoState.New).ExecuteUpdate(s => s.SetProperty(v => v.State, VideoState.Seen)));
        RefreshCounts();
        ApplyFilter();
        await _feed.PublishUnseenAsync();
    }

    /// <summary>The channel's menu → Move to group: pick a group, no group, or a new one.</summary>
    [RelayCommand]
    private async Task MoveChannelToGroup(VideoChannel? channel)
    {
        if (channel == null) return;
        string Count(VideoGroup g)
        {
            int n = Channels.Count(c => c.GroupId == g.Id);
            return n == 1 ? "1 channel" : $"{n} channels";
        }
        var options = _groups.Select(g => new PickOption(g.Name, Count(g), string.IsNullOrEmpty(g.Icon) ? Glyphs.Folder : g.Icon, g, g.Color))
            .Append(new PickOption("No group", "Under “Other channels”", Glyphs.List, "none", "slate"))
            .Append(new PickOption("New group…", "Make a group and put the channel in it", Glyphs.NewFolder, "new", "teal"))
            .ToList();
        var pick = await _dialogs.ShowAsync(new PickDialogViewModel($"Move {channel.Title} to…", null, options, "Search groups")) as PickOption;
        switch (pick?.Value)
        {
            case VideoGroup g: await MoveChannelAsync(channel, g); break;
            case "none": await MoveChannelAsync(channel, null); break;
            case "new": await CreateGroupAsync(channel); break;
        }
    }

    private async Task MoveChannelAsync(VideoChannel channel, VideoGroup? group)
    {
        channel.GroupId = group?.Id;
        // Last in the target group.
        var siblings = Channels.Where(c => c.GroupId == channel.GroupId && !ReferenceEquals(c, channel)).ToList();
        channel.SortOrder = siblings.Count == 0 ? channel.SortOrder : siblings.Max(c => c.SortOrder) + 1;
        await _store.UpdateAsync(channel);
        RebuildGroups();
        RefreshCounts();
        if (Section == "Group") ApplyFilter();
        else if (GroupBy == "group") BuildSections();
    }

    /// <summary>Channels dragged within a group or onto another group's list.</summary>
    [RelayCommand]
    private async Task ReorderChannels(ReorderEventArgs? args)
    {
        if (args == null) return;
        if (args.Item is VideoChannel moved && args.TargetTag is ChannelGroupView target)
            moved.GroupId = target.Group?.Id;
        // The new order across every group, as shown.
        int i = 0;
        var all = ChannelGroups.SelectMany(g => g.Channels).ToList();
        foreach (var c in all) c.SortOrder = i++;
        await _store.RunAsync(db =>
        {
            foreach (var c in all)
            {
                db.Attach(c);
                db.Entry(c).Property(x => x.SortOrder).IsModified = true;
                db.Entry(c).Property(x => x.GroupId).IsModified = true;
            }
            db.SaveChanges();
        });
        // Keep the flat list in the same order (up next, sections and the status text use it).
        var ordered = all.ToList();
        Channels.Clear();
        foreach (var c in ordered) Channels.Add(c);
        foreach (var g in ChannelGroups) g.Refresh();
        RefreshCounts();
        if (Section == "Group") ApplyFilter();
        else if (GroupBy == "group") BuildSections();
    }

    /// <summary>A channel dropped on a group's header (handy when the group is folded).</summary>
    [RelayCommand]
    private async Task DropOnGroup(DropEventArgs? args)
    {
        if (args?.Data is VideoChannel channel && args.Target is ChannelGroupView view) await MoveChannelAsync(channel, view.Group);
    }

    // ----- channels -----

    [RelayCommand]
    private async Task FollowChannel()
    {
        var input = await _dialogs.PromptAsync("Follow a YouTube channel",
            "Paste the channel's link (youtube.com/@name), its @handle, or a link to any of its videos. New uploads will show up here.", "", "@channel or link", "Follow");
        if (string.IsNullOrWhiteSpace(input)) return;
        IsRefreshing = true;
        OnPropertyChanged(nameof(StatusText));
        try
        {
            var (channel, error) = await _feed.ResolveAsync(input);
            if (channel == null)
            {
                _toasts.Warning(error ?? "Couldn't add that channel");
                return;
            }
            if (_everyChannel.FirstOrDefault(c => c.YoutubeId == channel.YoutubeId) is { } existing)
            {
                if (!Channels.Contains(existing))
                {
                    _toasts.Info($"You follow {existing.Title} in another tab — its ⋯ → Move to tab brings it here");
                    CurrentTab = existing.TabId ?? 0;
                }
                else _toasts.Info($"You already follow {existing.Title}");
                if (Channels.FirstOrDefault(c => c.Id == existing.Id) is { } shown) SelectChannel(shown);
                return;
            }
            channel.TabId = CurrentTabId;
            // A group that's open in the side panel gets the new channel.
            if (Section == "Group" && SelectedGroup?.Group is { } group) channel.GroupId = group.Id;
            channel.SortOrder = Channels.Count == 0 ? 0 : Channels.Max(c => c.SortOrder) + 1;
            await _store.AddAsync(channel);
            Channels.Add(channel);
            var known = await _feed.KnownIdsAsync();
            await _feed.RefreshChannelAsync(channel, known, firstImport: true);
            await LoadAsync();
            if (Channels.FirstOrDefault(c => c.Id == channel.Id) is { } added) SelectChannel(added);
            _toasts.Success($"Following {channel.Title}");
            await _feed.PublishUnseenAsync();
        }
        finally
        {
            IsRefreshing = false;
            OnPropertyChanged(nameof(StatusText));
        }
    }

    [RelayCommand]
    private async Task Unfollow(VideoChannel? channel)
    {
        channel ??= SelectedChannel;
        if (channel == null) return;
        if (!await MayDeleteAsync("Unfollow channel?", $"Stop following {channel.Title}? Videos you saved, downloaded, put in a playlist or on “Watch later” are kept.", "Unfollow")) return;
        // 1.5.15: one that's downloaded (its file would be left behind) or in a playlist stays too
        var keep = _all.Where(v => v.ChannelId == channel.Id && (v.IsSaved || v.IsWatchLater || v.BoardId != null || v.HasDownload || _inPlaylist.Contains(v.Id))).ToList();
        var drop = _all.Where(v => v.ChannelId == channel.Id && !keep.Contains(v)).ToList();
        var gone = drop.Select(v => v.Id).ToList();
        // one entry in Recently deleted: the channel with its videos and their notes (the ones that stay get it back)
        // (the ones that stay lose their channel — hidden ones too, the database's own rule: putting it back gives it back)
        var entry = await _store.BinAsync(channel, db =>
        {
            db.RemoveRange(db.VideoNotes.IgnoreQueryFilters().Where(x => gone.Contains(x.VideoId)).ToList());
            db.RemoveRange(drop);
            db.Remove(channel);
            db.SaveChanges();
        });
        Channels.Remove(channel);
        if (Section == "Channel") Section = "All";
        await LoadAsync();
        await _feed.PublishUnseenAsync();
        _toasts.Show($"You don't follow {channel.Title} any more", ToastKind.Info, "Undo", async () =>
        {
            // all of it from Recently deleted, as it was (the videos' pictures too)
            if (entry is not int e) return;
            var back = await _store.RestoreFromBinAsync(e);
            if (back.Problem != null) _toasts.Warning("Couldn't bring it back: " + back.Problem);
            if (!_disposed) await LoadAsync();
            _ = _feed.PublishUnseenAsync();
        }, durationMs: 8000);
    }

    /// <summary>Videos' own "Ask before deleting" (1.5.15): off, deleting goes ahead without a window — there's Undo either way.</summary>
    public bool AskBeforeDeleting
    {
        get => _settings.Current.VideoConfirmDeletes;
        set
        {
            _settings.Current.VideoConfirmDeletes = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Asks first, when that's on. "Don't ask again" in the window turns it off.</summary>
    private async Task<bool> MayDeleteAsync(string title, string message, string confirm)
    {
        if (!AskBeforeDeleting) return true;
        var dialog = new ConfirmDialogViewModel(title, message, confirm, "Cancel", danger: true) { DontAskText = "Don't ask again in Videos" };
        if (await _dialogs.ShowAsync(dialog) is not true) return false;
        if (dialog.DontAsk) AskBeforeDeleting = false;
        return true;
    }

    [RelayCommand]
    private async Task ToggleNotify(VideoChannel? channel)
    {
        if (channel == null) return;
        channel.Notify = !channel.Notify;
        await _store.UpdateAsync(channel);
        _toasts.Info(channel.Notify ? $"You'll be told about new {channel.Title} videos" : $"No more notifications for {channel.Title}");
    }

    [RelayCommand]
    private void OpenChannelOnYouTube(VideoChannel? channel)
    {
        if (channel == null) return;
        UiCommands.OpenUrl.Execute(channel.Handle.Length > 0 ? $"https://www.youtube.com/{channel.Handle}" : $"https://www.youtube.com/channel/{channel.YoutubeId}");
    }

    [RelayCommand]
    private async Task RefreshNow()
    {
        if (!_web.IsAvailable) { _toasts.Info(_web.Enabled ? "You're offline" : "Online features are turned off in Settings"); return; }
        if (Channels.Count == 0) { await FollowChannel(); return; }
        IsRefreshing = true;
        OnPropertyChanged(nameof(StatusText));
        var added = await _feed.RefreshAllAsync(notify: false);
        IsRefreshing = false;
        OnPropertyChanged(nameof(StatusText));
        _toasts.Info(added == 0 ? "No new videos" : added == 1 ? "1 new video" : $"{added} new videos");
    }

    [RelayCommand]
    private Task MarkAllSeen() => MarkSeenAsync(Visible.Where(v => v.State == VideoState.New).ToList());

    // ----- videos -----

    [RelayCommand]
    private async Task SaveVideo()
    {
        var url = await _dialogs.PromptAsync("Save a video",
            "Paste a YouTube link — or one from another site (Dailymotion, the Internet Archive, Bilibili and many more: those play here too, read with yt-dlp; sites that want you signed in, like Vimeo and Reddit, are read with your browser's sign-in if you allow it). A playlist link brings in the whole playlist.",
            "", "https://youtu.be/…", "Save");
        if (string.IsNullOrWhiteSpace(url)) return;
        url = url.Trim();
        var id = YouTube.VideoId(url);
        if (YouTubePlaylists.ListId(url) is { } listId && (id == null || url.Contains("/playlist", StringComparison.OrdinalIgnoreCase)
                || await _dialogs.ConfirmAsync("A video in a playlist", "Bring in the whole playlist (every video, in order), or save just this video?", "The whole playlist", cancelText: "Just this video")))
        {
            await ImportPlaylistAsync(url, null);
            return;
        }
        Video? video;
        if (id != null) video = await EnsureVideoAsync(id, "", "");
        else if (Services.Downloads.OtherSites.LooksLikeLink(url)) video = await SaveOtherAsync(url);
        else { _toasts.Warning("That isn't a video link"); return; }
        if (video == null) return;
        video.IsSaved = true;
        await _store.UpdateAsync(video);
        Section = "Saved";
        RefreshCounts();
        ApplyFilter();
        _toasts.Success("Video saved");
    }

    /// <summary>
    /// The video with this YouTube id: the one you have (even a hidden private one — never a duplicate), or a new one.
    /// Null when it exists but is hidden right now.
    /// </summary>
    private async Task<Video?> EnsureVideoAsync(string youtubeId, string title, string author)
    {
        if (_everyVideo.FirstOrDefault(v => v.YoutubeId == youtubeId) is { } existing)
        {
            if (!_all.Contains(existing)) CurrentTab = TabOf(existing) ?? 0;
            return _all.FirstOrDefault(v => v.Id == existing.Id) ?? existing;
        }
        // (only the videos you have: one you deleted can be saved again)
        if (await _feed.StoredIdsAsync() is { } known && known.Contains(youtubeId))
        {
            _toasts.Info("That video is private — show private items to open it here");
            return null;
        }
        var video = await _feed.FetchVideoAsync(youtubeId) ?? new Video { YoutubeId = youtubeId };
        if (title.Length > 0 && video.Title == "YouTube video") video.Title = title;
        if (author.Length > 0 && video.Author.Length == 0) video.Author = author;
        video.TabId = CurrentTabId;
        await _store.AddAsync(video);
        await _feed.ForgetDeletedAsync([youtubeId]);
        _all.Add(video);
        _everyVideo.Add(video);
        return video;
    }

    private async Task OpenRequestAsync(VideoRequest request)
    {
        var video = await EnsureVideoAsync(request.VideoId, request.Title, request.Author);
        if (video == null)
        {
            UiCommands.OpenUrl.Execute(YouTube.WatchUrl(request.VideoId, request.Start));
            return;
        }
        if (!video.IsSaved && video.ChannelId == null)
        {
            video.IsSaved = true;
            await _store.UpdateAsync(video);
            RefreshCounts();
        }
        await Play(video, request.Start > 0 ? request.Start : null);
    }

    [RelayCommand]
    private Task Play(Video? video) => Play(video, null);

    private async Task Play(Video? video, double? start)
    {
        if (video == null) return;
        await SaveProgressAsync();
        // One video at a time: the mini player hands over.
        if (_mini.IsOpen) await _mini.CloseAsync();
        if (video.State == VideoState.New)
        {
            video.State = VideoState.Seen;
            await _store.UpdateAsync(video);
            RefreshCounts();
            _ = _feed.PublishUnseenAsync();
        }
        PlayingStream = null;
        Playing = video;
        CurrentTime = start ?? (video.WatchProgress is > 0.02 and < 0.95 ? video.Position : 0);
        Duration = video.Duration;
        // A downloaded copy plays from the file (offline too); a missing one falls back to YouTube.
        PlayingFile = await LocalCopyAsync(video);
        if (!ReferenceEquals(Playing, video)) return; // another video was picked meanwhile
        // Another site's video without a downloaded copy plays straight from the site (1.4.11; it used to need a download).
        if (video.IsExternal && PlayingFile == null)
        {
            if (PlayInApp) await PlayFromSiteAsync(video, CurrentTime);
            else OpenInBrowser();
            return;
        }
        if (PlayingFile != null) PlayRequested?.Invoke(video.YoutubeId, CurrentTime, PlayingFile);
        else if (video.IsDownloadMissing && !_web.IsAvailable)
            PlayerMessageRequested?.Invoke("The downloaded copy isn't there any more — it was moved, deleted, or its drive isn't connected — and Satchel is offline, so it can't stream it either. Find the file (right-click the video → Find the file…) or download it again later.");
        else if (PlayInApp) PlayRequested?.Invoke(video.YoutubeId, CurrentTime, null);
        else OpenInBrowser();
    }

    [RelayCommand]
    private async Task ClosePlayer()
    {
        await SaveProgressAsync();
        IsFullscreen = false;
        Playing = null;
        PlayingFile = null;
        PlayingStream = null;
        ApplyFilter();
    }

    /// <summary>Playback position from the embedded player (about once a second).</summary>
    public void ReportPlayback(double time, double duration)
    {
        if (Playing is not { } v) return;
        CurrentTime = time;
        if (duration > 0) Duration = duration;
        v.Position = time;
        if (duration > 0) v.Duration = duration;
        // Watching counts as using Satchel: auto-lock waits while a video plays.
        if (IsPlayerPlaying) _session.ResetIdle();
        if (duration > 30 && time / duration > 0.9 && v.State != VideoState.Watched)
        {
            v.State = VideoState.Watched;
            v.WatchedAt = DateTime.Now;
            if (v.IsWatchLater) v.IsWatchLater = false;
            // (what playing learns is no news to the other windows)
            using (DataChanges.Quiet()) _ = _store.UpdateAsync(v);
            RefreshCounts();
        }
        else if ((DateTime.Now - _lastProgressSave).TotalSeconds > 15) _ = SaveProgressAsync();
    }

    /// <summary>The player's state: playing or not, and the end of the video (autoplay goes on to the next one).</summary>
    public void ReportState(int state)
    {
        IsPlayerPlaying = state is 1 or 3;
        if (state == 0) _ = OnEndedAsync();
    }

    private async Task OnEndedAsync()
    {
        await SaveProgressAsync();
        if (Autoplay && UpNext.FirstOrDefault() is { } next)
        {
            _toasts.Show($"Up next: {next.Title}", ToastKind.Info, durationMs: 2500);
            await Play(next, 0);
        }
    }

    private async Task SaveProgressAsync()
    {
        if (Playing is not { Id: > 0 } v) return;
        _lastProgressSave = DateTime.Now;
        using var quiet = DataChanges.Quiet();
        await _store.UpdateAsync(v);
    }

    [RelayCommand]
    private async Task ToggleWatchLater(Video? video)
    {
        video ??= Playing;
        if (video == null) return;
        video.IsWatchLater = !video.IsWatchLater;
        await _store.UpdateAsync(video);
        RefreshCounts();
        if (Section == "Later") ApplyFilter();
    }

    [RelayCommand]
    private async Task ToggleSaved(Video? video)
    {
        video ??= Playing;
        if (video == null) return;
        video.IsSaved = !video.IsSaved;
        await _store.UpdateAsync(video);
        RefreshCounts();
        if (Section == "Saved") ApplyFilter();
    }

    [RelayCommand]
    private async Task ToggleWatched(Video? video)
    {
        video ??= Playing;
        if (video == null) return;
        bool watched = video.State != VideoState.Watched;
        video.State = watched ? VideoState.Watched : VideoState.Seen;
        video.WatchedAt = watched ? DateTime.Now : null;
        if (!watched && video.WatchProgress >= 0.95) video.Position = 0;
        await _store.UpdateAsync(video);
        RefreshCounts();
        if (Section is "New" or "History" or "Continue") ApplyFilter();
        _ = _feed.PublishUnseenAsync();
    }

    /// <summary>
    /// Deletes a video from Satchel (1.4.11). Its notes and its places in playlists go with it, and so does its downloaded
    /// file. Its id is kept as deleted, so neither the channel's feed nor the playlist's next check brings it back. Undo
    /// brings back everything but the file — with "Ask before deleting" off (1.5.15) the file too: it's only set aside until
    /// the message has gone.
    /// </summary>
    [RelayCommand]
    private async Task DeleteVideo(Video? video)
    {
        video ??= Playing;
        if (video == null || video.Id == 0) return;
        int id = video.Id;
        // a file the record points to (a missing one is only forgotten)
        bool hasFile = video.HasDownload && !video.IsDownloadMissing;
        int notes = await _store.CountAsync<VideoNote>(q => q.IgnoreQueryFilters().Where(n => n.VideoId == id));
        bool asked = AskBeforeDeleting && (_settings.Current.ConfirmDeletes || hasFile);
        if (asked)
        {
            var also = new List<string>();
            if (notes > 0) also.Add(notes == 1 ? "its note" : $"its {notes} notes");
            if (_inPlaylist.Contains(id)) also.Add("its places in playlists");
            var message = $"“{video.Title}” goes from Satchel" + (also.Count > 0 ? ", with " + string.Join(" and ", also) : "") + ".";
            if (hasFile) message += $" Its downloaded file{(video.DownloadSizeText.Length > 0 ? $" ({video.DownloadSizeText})" : "")} is deleted too.";
            if (video.ChannelId != null) message += " The channel's new videos won't bring it back.";
            if (!await MayDeleteAsync("Delete this video?", message, hasFile ? "Delete video and file" : "Delete video")) return;
        }
        // Stop it first, here or in the mini player: Windows won't let a playing file go, and a player saving its place
        // would write to a row that's gone.
        if (video.IsDownloading) _downloads.CancelJob(id);
        if (Playing?.Id == id) await ClosePlayer();
        if (_mini.Video?.Id == id) await _mini.CloseAsync();
        string? aside = null;
        if (hasFile)
        {
            if (asked)
            {
                if (!await _downloads.DeleteFileAsync(video)) return;
            }
            else if ((aside = await _downloads.SetAsideAsync(video)) == null) return;
        }
        _downloads.ClearJob(id);

        // one go, into Recently deleted: the notes, the places and the video go and the id is kept as deleted
        var mark = new VideoDeleted { YoutubeId = video.YoutubeId, ChannelId = video.ChannelId, IsPrivate = video.IsPrivate };
        var entry = await _store.BinAsync(video, db =>
        {
            db.RemoveRange(db.VideoNotes.IgnoreQueryFilters().Where(x => x.VideoId == id).ToList());
            db.RemoveRange(db.VideoPlaylistItems.IgnoreQueryFilters().Where(x => x.VideoId == id).ToList());
            db.Remove(video);
            db.Add(mark);
            db.SaveChanges();
        });
        _all.RemoveAll(v => v.Id == id);
        _everyVideo.RemoveAll(v => v.Id == id);
        _items.RemoveAll(i => i.VideoId == id);
        _inPlaylist = _items.Select(i => i.VideoId).ToHashSet();
        foreach (var p in Playlists) p.Count = _items.Where(i => i.PlaylistId == p.Id).Select(i => i.VideoId).Distinct().Count();
        RefreshCounts();
        RaiseDownloadCounts();
        ApplyFilter();
        _ = _feed.PublishUnseenAsync();

        _toasts.Show(hasFile ? "Video and its downloaded file deleted" : "Video deleted", ToastKind.Info, "Undo", async () =>
        {
            // everything comes back from Recently deleted as it was (its picture, notes and places, the deleted mark gone), the
            // file too when it was only set aside (else it can be downloaded again)
            if (entry is not int e) return;
            var back = await _store.RestoreFromBinAsync(e);
            if (back.Problem != null) { _toasts.Warning("Couldn't bring it back: " + back.Problem); return; }
            if (video.HasDownload && (string.IsNullOrEmpty(aside) || !_downloads.PutBack(aside))) await ForgetFilesAsync([id]);
            if (!_disposed) await LoadAsync();
            _ = _feed.PublishUnseenAsync();
        }, durationMs: 6000);
    }

    /// <summary>Videos back from Recently deleted whose downloaded files went: they're not downloaded any more.</summary>
    private Task ForgetFilesAsync(List<int> ids) => _store.RunAsync(db => db.Videos.IgnoreQueryFilters().Where(v => ids.Contains(v.Id)).ExecuteUpdate(s => s
        .SetProperty(v => v.DownloadFile, "").SetProperty(v => v.DownloadBytes, 0L).SetProperty(v => v.DownloadedAt, (DateTime?)null).SetProperty(v => v.DownloadQuality, "")));

    [RelayCommand]
    private void OpenInBrowser()
    {
        if (Playing is { } v) UiCommands.OpenUrl.Execute(v.IsExternal ? v.Url : YouTube.WatchUrl(v.YoutubeId, CurrentTime));
    }

    [RelayCommand]
    private void OpenVideoInBrowser(Video? video)
    {
        if (video != null) UiCommands.OpenUrl.Execute(video.IsExternal ? video.Url : YouTube.WatchUrl(video.YoutubeId));
    }

    // ----- the player: theater, full screen, mini player, speed, autoplay -----

    [RelayCommand]
    private void ToggleTheater() => IsTheater = !IsTheater;

    [RelayCommand]
    private void ToggleFullscreen()
    {
        if (Playing == null) return;
        if (IsFullscreen) ExitFullscreen();
        else IsFullscreen = true;
    }

    private void ExitFullscreen()
    {
        IsFullscreen = false;
        ExitFullScreenRequested?.Invoke();
    }

    /// <summary>The player's own full-screen button was used (or F inside the video).</summary>
    public void OnPlayerFullScreen(bool on)
    {
        if (Playing != null) IsFullscreen = on;
    }

    /// <summary>The video moves to the mini player, at the same moment, and keeps playing while you go elsewhere.</summary>
    [RelayCommand]
    private async Task PopOut()
    {
        if (Playing is not { } v) return;
        var at = CurrentTime;
        var file = PlayingFile;
        var stream = PlayingStream;
        await SaveProgressAsync();
        IsFullscreen = false;
        Playing = null;
        PlayingFile = null;
        PlayingStream = null;
        ApplyFilter();
        _mini.Open(v, at, autoplay: true, file, stream);
    }

    /// <summary>A card's "play in the mini player": the video starts straight in the small window (where you left off).</summary>
    [RelayCommand]
    private async Task PlayMini(Video? video)
    {
        if (video == null) return;
        var file = await LocalCopyAsync(video);
        if (!PlayInApp && file == null) { OpenVideoInBrowser(video); return; }
        // another site's video: from the site (1.4.11); when it can't be read, the page's player explains and offers a download
        Services.Downloads.OtherSites.Stream? stream = null;
        if (video.IsExternal && file == null)
        {
            _toasts.Show($"Getting the video from {video.Site}…", ToastKind.Info, durationMs: 2500);
            (stream, _) = await StreamForAsync(video);
            if (stream == null) { await Play(video, null); return; }
        }
        if (Playing != null)
        {
            await SaveProgressAsync();
            IsFullscreen = false;
            Playing = null;
        }
        if (video.State == VideoState.New)
        {
            video.State = VideoState.Seen;
            await _store.UpdateAsync(video);
            RefreshCounts();
            ApplyFilter();
            _ = _feed.PublishUnseenAsync();
        }
        _mini.Open(video, video.WatchProgress is > 0.02 and < 0.95 ? video.Position : 0, autoplay: true, file, stream);
    }

    /// <summary>Takes the video back from the mini player.</summary>
    [RelayCommand]
    private async Task TakeBackFromMini()
    {
        if (_mini.Video is not { } v) return;
        var at = _mini.CurrentTime;
        await _mini.CloseAsync();
        var mine = _all.FirstOrDefault(x => x.Id == v.Id) ?? v;
        await Play(mine, at);
    }

    [RelayCommand]
    private void SetSpeed(object? value)
    {
        double s = value switch { double d => d, Choice<double> c => c.Value, string text when double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p) => p, _ => 1 };
        ApplySpeed(s);
    }

    /// <summary>Faster or slower by a step (Shift+. and Shift+, in the player).</summary>
    public void StepSpeed(int direction)
    {
        var steps = SpeedChoices.Select(c => c.Value).ToList();
        int i = steps.FindIndex(x => Math.Abs(x - Speed) < 0.01);
        if (i < 0) i = steps.IndexOf(1);
        ApplySpeed(steps[Math.Clamp(i + direction, 0, steps.Count - 1)]);
        _toasts.Show($"Speed {SpeedText}", ToastKind.Info, durationMs: 900);
    }

    private void ApplySpeed(double speed)
    {
        _settings.Current.VideoSpeed = Math.Clamp(speed, 0.25, 2);
        RaiseSpeed();
        SpeedRequested?.Invoke(Speed);
    }

    /// <summary>The speed was changed in YouTube's own settings menu.</summary>
    public void OnPlayerRateChanged(double rate)
    {
        _settings.Current.VideoSpeed = rate;
        RaiseSpeed();
    }

    private void RaiseSpeed()
    {
        OnPropertyChanged(nameof(Speed));
        OnPropertyChanged(nameof(SpeedText));
        OnPropertyChanged(nameof(IsSpeedChanged));
    }

    [RelayCommand]
    private void ToggleAutoplay() => Autoplay = !Autoplay;

    [RelayCommand]
    private void ToggleDescription() => ShowDescription = !ShowDescription;

    [RelayCommand]
    private void SetSideTab(string? tab)
    {
        if (tab != null) SideTab = tab;
    }

    public void FocusNote() => NoteFocusRequested?.Invoke();

    // ----- chapters and the description -----

    private void BuildChapters()
    {
        Chapters.Clear();
        if (Playing is { } v)
            foreach (var (seconds, title) in YouTube.ParseChapters(v.Description)) Chapters.Add(new VideoChapter(seconds, title));
        OnPropertyChanged(nameof(HasChapters));
        OnPropertyChanged(nameof(IsChaptersTab));
        OnPropertyChanged(nameof(HasDescription));
        HighlightChapter(CurrentTime);
    }

    private void HighlightChapter(double time)
    {
        if (Chapters.Count == 0) return;
        VideoChapter? current = null;
        foreach (var c in Chapters)
            if (c.Seconds <= time + 0.5) current = c;
        foreach (var c in Chapters) c.IsCurrent = ReferenceEquals(c, current);
    }

    /// <summary>
    /// Saved videos, and ones from before descriptions were kept, get theirs from YouTube the first time they're played (and,
    /// after 1.6.2, when the details view shows them). Each is asked for once a session.
    /// </summary>
    private async Task FetchDescriptionAsync(Video v, bool inSight = false)
    {
        if ((_suppressPlayingReload && !inSight) || v.Description.Length > 0 || v.Id <= 0 || v.IsExternal || !_web.IsAvailable || !_descriptionTried.Add(v.Id)) return;
        try
        {
            var text = await _feed.FetchDescriptionAsync(v.YoutubeId);
            if (string.IsNullOrWhiteSpace(text)) return;
            v.Description = text;
            // (what YouTube says isn't anybody's edit: not in Recently changed)
            using (DataChanges.Upkeep())
                await _store.RunAsync(db =>
                {
                    db.Attach(v);
                    db.Entry(v).Property(x => x.Description).IsModified = true;
                    db.SaveChanges();
                });
            if (ReferenceEquals(Playing, v)) BuildChapters();
        }
        catch (Exception ex)
        {
            App.Log("Video description", ex);
        }
    }

    // after 1.6.2: the details view's lines in sight that have no description
    private readonly HashSet<int> _descriptionWanted = [];
    private readonly Queue<Video> _descriptionQueue = new();
    private int _descriptionFetching;

    /// <summary>
    /// A line of the details view came into sight (or left it). A video without a description gets it from YouTube while its
    /// line is in sight: when online, two at a time, and once a session.
    /// </summary>
    public void WantDescription(Video v, bool inSight)
    {
        if (!inSight) { _descriptionWanted.Remove(v.Id); return; }
        if (v.Description.Length > 0 || v.IsExternal || v.Id <= 0 || !_web.IsAvailable || _descriptionTried.Contains(v.Id) || !_descriptionWanted.Add(v.Id)) return;
        _descriptionQueue.Enqueue(v);
        while (_descriptionFetching < 2 && _descriptionQueue.Count > 0)
        {
            _descriptionFetching++;
            _ = FetchWantedDescriptionsAsync();
        }
    }

    private async Task FetchWantedDescriptionsAsync()
    {
        try
        {
            while (_descriptionQueue.TryDequeue(out var v))
                if (_descriptionWanted.Remove(v.Id)) await FetchDescriptionAsync(v, inSight: true);
        }
        finally
        {
            _descriptionFetching--;
        }
    }

    /// <summary>After 1.6.2: a time clicked in a description: the video plays from there (the one playing goes there).</summary>
    [RelayCommand]
    private async Task PlayFrom(Controls.LinkedTime? time)
    {
        if (time?.Target is not Video v) return;
        if (!ReferenceEquals(Playing, v))
        {
            await Play(v, time.Seconds);
            return;
        }
        CurrentTime = time.Seconds;
        if (PlayInApp || PlayingFile != null || PlayingStream != null) SeekRequested?.Invoke(time.Seconds);
        else UiCommands.OpenUrl.Execute(v.IsExternal ? v.Url : YouTube.WatchUrl(v.YoutubeId, time.Seconds));
    }

    [RelayCommand]
    private void SeekToChapter(VideoChapter? chapter)
    {
        if (chapter == null) return;
        CurrentTime = chapter.Seconds;
        if (PlayInApp) SeekRequested?.Invoke(chapter.Seconds);
        else if (Playing != null) UiCommands.OpenUrl.Execute(YouTube.WatchUrl(Playing.YoutubeId, chapter.Seconds));
    }

    // ----- notes -----

    private async Task LoadNotesAsync(Video? video)
    {
        Notes.Clear();
        if (video is not { Id: > 0 }) return;
        var id = video.Id;
        var notes = await _store.ListAsync<VideoNote>(q => q.Where(n => n.VideoId == id).OrderBy(n => n.Seconds));
        if (!ReferenceEquals(Playing, video)) return;
        foreach (var n in notes) Notes.Add(n);
    }

    [RelayCommand]
    private async Task AddNote()
    {
        if (Playing is not { } v || string.IsNullOrWhiteSpace(NewNote)) return;
        var (seconds, text) = VideoNotes.Parse(NewNote, CurrentTime);
        if (text.Length == 0) return;
        var note = await VideoNotes.AddAsync(_store, v, seconds, text);
        int index = Notes.TakeWhile(n => n.Seconds <= note.Seconds).Count();
        Notes.Insert(index, note);
        NewNote = "";
        SideTab = "Notes";
    }

    [RelayCommand]
    private void SeekTo(VideoNote? note)
    {
        if (note == null) return;
        CurrentTime = note.Seconds;
        if (PlayInApp) SeekRequested?.Invoke(note.Seconds);
        else if (Playing != null) UiCommands.OpenUrl.Execute(YouTube.WatchUrl(Playing.YoutubeId, note.Seconds));
    }

    [RelayCommand]
    private async Task DeleteNote(VideoNote? note)
    {
        if (note == null) return;
        Notes.Remove(note);
        await _store.DeleteAsync(note);
    }

    [RelayCommand]
    private void CopyNotes()
    {
        if (Playing is not { } v || Notes.Count == 0) return;
        var lines = Notes.Select(n => $"[{n.TimeText}] {n.Text}  {YouTube.WatchUrl(v.YoutubeId, n.Seconds)}");
        Security.SecureClipboard.Copy($"{v.Title}\n\n{string.Join("\n", lines)}", sensitive: false, "Notes copied");
    }

    /// <summary>Opens (creating if needed) a board for this video, with the video card and its notes as stickies.</summary>
    [RelayCommand]
    private async Task OpenBoard()
    {
        if (Playing is not { } v) return;
        if (_nav is ShellViewModel shell && !shell.CanOpen("Board"))
        {
            _toasts.Info("Board is a private tab — show private items to open the notes board");
            return;
        }
        if (v.BoardId is { } existingId && await _store.FindAsync<Board>(existingId) == null && await VideoNotes.BoardExistsAsync(_store, existingId))
        {
            // The board is there but private: never replace it with a new one.
            _toasts.Info("This video's board is private — show private items to open it");
            return;
        }
        if (v.BoardId is not { } boardId || !await VideoNotes.BoardExistsAsync(_store, boardId))
        {
            var board = new Board { Name = v.Title.Length > 40 ? v.Title[..40] + "…" : v.Title, Style = "cork", SortOrder = 500 };
            await _store.AddAsync(board);
            // (the list's videos are read without their pictures)
            int vid = v.Id;
            var picture = v.Thumbnail ?? await _store.RunAsync(db => db.Videos.IgnoreQueryFilters().Where(x => x.Id == vid).Select(x => x.Thumbnail).FirstOrDefault());
            var card = new StickyNote
            {
                BoardId = board.Id, Kind = StickyKind.Link, Url = YouTube.WatchUrl(v.YoutubeId), Caption = v.Title, Subtitle = v.Author, Image = picture,
                Color = "white", X = 60, Y = 60, Width = 320, Height = 266, Rotation = -1.5, ZIndex = 1
            };
            await _store.AddAsync(card);
            var colors = new[] { "yellow", "pink", "green", "blue", "orange", "teal" };
            int i = 0;
            // Each note keeps a link with its time: the ▶ chip on the board jumps the video there.
            var stickies = Notes.Select(n => new StickyNote
            {
                BoardId = board.Id, Color = colors[i % colors.Length], Text = $"{n.TimeText} — {n.Text}",
                Content = BoardViewModel.PlainToRich(n.Text), Url = YouTube.WatchUrl(v.YoutubeId, n.Seconds),
                X = 440 + (i % 4) * 250, Y = 70 + (i++ / 4) * 230, Rotation = Math.Round(Random.Shared.NextDouble() * 5 - 2.5, 1), ZIndex = i + 1
            }).ToList();
            if (stickies.Count > 0)
            {
                await _store.AddRangeAsync(stickies);
                await _store.AddRangeAsync(stickies.Select(s => new BoardLink { BoardId = board.Id, FromId = card.Id, ToId = s.Id }));
            }
            v.BoardId = board.Id;
            await _store.UpdateAsync(v);
            boardId = board.Id;
        }
        if ((_nav as ShellViewModel)?.GetPage<BoardViewModel>("Board") is { } boards) await boards.ReloadBoardsAsync(boardId);
        await SaveProgressAsync();
        // The board opens with the video in its study panel, at the current moment.
        _nav.NavigateTo("Board", new BoardStudyRequest(boardId, v.YoutubeId, v.Title, CurrentTime));
    }

    public void Dispose()
    {
        _disposed = true;
        if (Playing != null) VideoTidy.Playing.Remove(Playing.Id);
        _feed.Updated -= OnFeedUpdated;
        _feed.Checked -= OnFeedChecked;
        _mini.PropertyChanged -= OnMiniChanged;
        DisposeDownloads();
        DisposeSignIns();
        if (IsFullscreen) Immersive.Set(false);
    }
}
