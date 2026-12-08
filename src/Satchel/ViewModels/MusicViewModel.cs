using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>What the Music page lists: the playing queue, every track (1.5.15), one playlist — or (2.0.0) the audiobooks.</summary>
public enum MusicList { Queue, All, Playlist, Books }

/// <summary>
/// A song in the list: a playlist's track, an entry of the queue — or, in All tracks, a song with every copy of it (it's
/// listed once, whichever playlists it's in).
/// </summary>
public sealed partial class MusicRow(MusicTrack track) : ObservableObject
{
    public MusicTrack Track { get; } = track;

    /// <summary>The song's tracks: the one above, or every copy of it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlaysText), nameof(Plays), nameof(LastPlayed), nameof(Added))]
    private IReadOnlyList<MusicTrack> _copies = [track];

    /// <summary>The playlists it's in (All tracks).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLists), nameof(ListsTip))]
    private IReadOnlyList<MusicPlaylist> _lists = [];

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isCurrent;
    /// <summary>Songs are being selected: every row shows its tick.</summary>
    [ObservableProperty] private bool _isPicking;

    public bool HasLists => Lists.Count > 0;
    public string ListsTip => string.Join(", ", Lists.Select(l => l.Name));
    public int Plays => Copies.Sum(c => c.PlayCount);
    public string PlaysText => Plays > 0 ? $"{Plays:#,0}×" : "";
    public DateTime? LastPlayed => Copies.Max(c => c.LastPlayedAt);
    public DateTime Added => Copies.Max(c => c.CreatedAt);

    public void RaisePlays()
    {
        OnPropertyChanged(nameof(Plays));
        OnPropertyChanged(nameof(PlaysText));
        OnPropertyChanged(nameof(LastPlayed));
    }
}

/// <summary>A group's name in the list (All tracks in groups).</summary>
public sealed partial class MusicGroup(string key, string title, string info, string? color) : ObservableObject, ITileHeader
{
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Info { get; } = info;
    public string? Color { get; } = color;
    public bool HasColor => Color != null;
    [ObservableProperty] private bool _isFolded;
}

/// <summary>A tag to filter by: above the list (with how many of the songs shown have it), or in the side panel.</summary>
public sealed partial class MusicTag(string name, bool isNone = false) : ObservableObject
{
    /// <summary>The tag; "" for songs without any.</summary>
    public string Name { get; } = name;
    /// <summary>Songs without tags.</summary>
    public bool IsNone { get; } = isNone;
    public string Label => IsNone ? "No tags" : "#" + Name;
    [ObservableProperty] private int _count;
    [ObservableProperty] private bool _isSelected;
    public string? CountText => Count > 0 ? Count.ToString("#,0") : null;
    partial void OnCountChanged(int value) => OnPropertyChanged(nameof(CountText));
}

/// <summary>
/// Music: playlists of YouTube / YouTube Music links, played in the background by <see cref="MusicService"/>. 1.5.15: every
/// track in one list, tags and filters, rows or tiles, songs renamed, moved and copied between playlists (menu, drag, several
/// at once), and the player in a window of its own. This part is the lists and the filters; songs and playlists are in
/// <c>MusicViewModel.Songs.cs</c> and <c>MusicViewModel.Playlists.cs</c>.
/// </summary>
public sealed partial class MusicViewModel : PageViewModel, IDisposable
{
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly WebService _web;
    private List<MusicTrack> _all = [];
    private Dictionary<int, MusicTrack> _byId = [];
    private readonly Dictionary<(MusicTrack, string), MusicRow> _rows = [];
    private readonly HashSet<string> _foldedGroups = [];
    private bool _loaded, _disposed;
    private int _loadVersion;
    private int? _playAfterLoad;

    public MusicViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings, MusicService music, MusicWindowService popout, WebService web,
        AudiobookService books)
    {
        Books = new AudiobooksViewModel(books, music, dialogs, toasts);
        Books.CountChanged += () => OnPropertyChanged(nameof(BooksCountText));
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _web = web;
        Player = music;
        Popout = popout;
        Player.PropertyChanged += OnPlayerChanged;
        Player.QueueChanged += OnQueueChanged;
        Player.LibraryChanged += OnLibraryChanged;
        Player.SongsEdited += OnSongsEdited;
        Player.TrackPlayed += OnTrackPlayed;
    }

    public override string Title => "Music";
    public MusicService Player { get; }
    public MusicWindowService Popout { get; }
    /// <summary>2.0.0: the audiobooks (their shelf and one book's chapters).</summary>
    public AudiobooksViewModel Books { get; }
    public string? BooksCountText => Books.Count > 0 ? Books.Count.ToString("#,0") : null;
    public ObservableCollection<MusicPlaylist> Playlists { get; } = [];
    public ObservableCollection<MusicTag> SideTags { get; } = [];

    /// <summary>What's listed: songs (<see cref="MusicRow"/>) and groups' names (<see cref="MusicGroup"/>).</summary>
    public ObservableCollection<object> Rows { get; private set; } = [];
    public IEnumerable<MusicRow> Songs => Rows.OfType<MusicRow>();

    // ----- which list -----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsQueue), nameof(IsAll), nameof(IsPlaylist), nameof(IsBooks))]
    private MusicList _kind = MusicList.All;

    [ObservableProperty] private MusicPlaylist? _selected;
    [ObservableProperty] private string _search = "";

    public bool IsQueue => Kind == MusicList.Queue;
    public bool IsAll => Kind == MusicList.All;
    public bool IsPlaylist => Kind == MusicList.Playlist;
    public bool IsBooks => Kind == MusicList.Books;
    /// <summary>All tracks is the open list, with no tag from the side panel chosen.</summary>
    public bool IsAllOpen => IsAll && !SideTags.Any(t => t.IsSelected);
    public bool HasPlaylists => Playlists.Count > 0;
    public bool HasTags => SideTags.Count > 0;
    public bool IsOnline => _web.IsAvailable;
    /// <summary>How many songs there are altogether.</summary>
    [ObservableProperty] private string? _allCountText;

    public string HeaderTitle => Kind switch
    {
        MusicList.Queue => "Playing queue",
        MusicList.All => "All tracks",
        MusicList.Books => "Audiobooks",
        _ => Selected?.Name ?? "Music"
    };

    [ObservableProperty] private string _headerInfo = "";

    /// <summary>The list has nothing to show (and why).</summary>
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private bool _isNothingFound;
    public bool IsFirstTime => IsEmpty && _all.Count == 0 && !IsQueue;
    public string EmptyText => IsQueue ? "Nothing is playing. Pick a playlist and press Play all." : IsPlaylist ? "This playlist is empty. Add music, or drag songs onto its name at the left." : "No songs yet.";

    /// <summary>The list was replaced by another one: it starts at its top.</summary>
    public event Action? ScrollToTopRequested;

    public bool ShowVideo
    {
        get => _settings.Current.MusicShowVideo;
        set
        {
            _settings.Current.MusicShowVideo = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowCardPicture));
            VideoModeChanged?.Invoke();
        }
    }

    /// <summary>The view moves the hidden player over its video slot (or hides it again).</summary>
    public event Action? VideoModeChanged;

    /// <summary>The window is short: the now-playing card takes one line.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCardSlim))]
    private bool _isShort;

    public bool IsCardFolded
    {
        get => _settings.Current.MusicCardFolded;
        set
        {
            _settings.Current.MusicCardFolded = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsCardSlim));
            VideoModeChanged?.Invoke();
        }
    }

    public bool IsCardSlim => IsCardFolded || IsShort;

    [RelayCommand]
    private void ToggleCard() => IsCardFolded = !IsCardFolded;

    // ----- opening -----

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        OnPropertyChanged(nameof(AskBeforeDeleting));
        // Settings may have changed it meanwhile
        RaiseLayout();
        if (!_loaded)
        {
            await LoadAsync();
            if (_disposed) return;
            await Books.EnsureLoadedAsync();
            if (_disposed) return;
            RestoreView();
        }
        switch (parameter)
        {
            case "add": _ = OpenAdd(); break;
            case "queue": Open(MusicList.Queue); break;
            case "all": Open(MusicList.All); break;
            case "books": Open(MusicList.Books); Books.BackCommand.Execute(null); break;
            case string s when s.StartsWith("book:", StringComparison.Ordinal) && int.TryParse(s.AsSpan(5), out var bookId):
                Open(MusicList.Books);
                await Books.LoadAsync();
                if (!Books.OpenBook(bookId)) Books.BackCommand.Execute(null);
                break;
            case ItemRef r when Playlists.FirstOrDefault(p => p.Id == r.ParentId) is { } playlist:
                // A song from search: open its playlist and play it.
                _playAfterLoad = r.Id == 0 ? null : r.Id;
                Open(MusicList.Playlist, playlist);
                PlayPending();
                break;
        }
    }

    /// <summary>What was open last; the first time, the queue when something plays, else the first playlist.</summary>
    private void RestoreView()
    {
        var last = _settings.Current.MusicLastView;
        if (last == "all") Open(MusicList.All);
        else if (last == "books") Open(MusicList.Books);
        else if (last == "queue" && Player.HasTrack) Open(MusicList.Queue);
        else if (last.StartsWith("playlist:", StringComparison.Ordinal) && int.TryParse(last.AsSpan(9), out var id) && Playlists.FirstOrDefault(p => p.Id == id) is { } p) Open(MusicList.Playlist, p);
        else if (Player.HasTrack && last.Length == 0) Open(MusicList.Queue);
        else if (Playlists.FirstOrDefault() is { } first) Open(MusicList.Playlist, first);
        else Open(MusicList.All);
    }

    /// <summary>Opens a list. Search, filters and selection start anew, except when it's the one that's open.</summary>
    private void Open(MusicList list, MusicPlaylist? playlist = null, string? tag = null)
    {
        bool same = list == Kind && (list != MusicList.Playlist || ReferenceEquals(playlist, Selected)) && tag == null && !(list == MusicList.All && SideTags.Any(t => t.IsSelected));
        if (!same || !_loaded) ClearFilters(build: false);
        foreach (var p in Playlists) p.IsOpen = list == MusicList.Playlist && ReferenceEquals(p, playlist);
        if (list == MusicList.Playlist) Selected = playlist;
        Kind = list;
        if (tag != null)
        {
            _chosenTags.Clear();
            _chosenTags.Add(tag);
        }
        ClearSelection();
        MarkSideTags();
        _settings.Current.MusicLastView = list switch { MusicList.All => "all", MusicList.Queue => "queue", MusicList.Books => "books", _ => $"playlist:{playlist?.Id}" };
        if (list == MusicList.Books) _ = Books.EnsureLoadedAsync();
        _loaded = true;
        RaiseView();
        Build();
        if (!same) ScrollToTopRequested?.Invoke();
    }

    private void RaiseView()
    {
        OnPropertyChanged(nameof(HeaderTitle));
        OnPropertyChanged(nameof(IsAllOpen));
        OnPropertyChanged(nameof(CanRefreshFromSource));
        Refill(() => OnPropertyChanged(nameof(SortChoices)), nameof(SortBy));
        OnPropertyChanged(nameof(GroupBy));
        OnPropertyChanged(nameof(ShowFilterRow));
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(CopyText));
        OnPropertyChanged(nameof(RemoveText));
    }

    [RelayCommand]
    private void OpenQueue() => Open(MusicList.Queue);

    [RelayCommand]
    private void OpenAll() => Open(MusicList.All);

    /// <summary>2.0.0: the audiobooks' shelf.</summary>
    [RelayCommand]
    private void OpenBooks()
    {
        Open(MusicList.Books);
        Books.BackCommand.Execute(null);
    }

    [RelayCommand]
    private void OpenPlaylist(MusicPlaylist? playlist)
    {
        if (playlist != null) Open(MusicList.Playlist, playlist);
    }

    /// <summary>A tag in the side panel: every song with it.</summary>
    [RelayCommand]
    private void OpenTag(MusicTag? tag)
    {
        if (tag != null) Open(MusicList.All, tag: tag.Name);
    }

    /// <summary>Where to come back to when pages reload (private items shown or hidden, F5).</summary>
    public override object? ReloadParameter => Kind switch
    {
        MusicList.Queue => "queue", MusicList.All => "all", MusicList.Books => Books.Open is { } b ? "book:" + b.Book.Id : "books",
        _ => Selected is { } p ? new ItemRef(p.Id, 0) : "all"
    };

    /// <summary>2.0.0: the playlist open (the top bar's pin button pins it to the sidebar); the queue and All tracks aren't one.</summary>
    public override SidebarPin? PinTarget => Kind == MusicList.Playlist ? SidebarPin.For(Selected) : null;

    // ----- reading -----

    private Task _reading = Task.CompletedTask;
    private void OnLibraryChanged() => _reading = LoadAsync();

    private async Task LoadAsync()
    {
        int mine = ++_loadVersion;
        var (lists, tracks) = await Player.LoadLibraryAsync();
        // another read began since: that one has what's newest
        if (mine != _loadVersion || _disposed) return;
        var old = _byId;
        _all = new List<MusicTrack>(tracks.Count);
        foreach (var t in tracks)
        {
            if (old.TryGetValue(t.Id, out var have))
            {
                // the page keeps its objects (and with them its rows, its selection, its place)
                have.PlaylistId = t.PlaylistId;
                have.YoutubeId = t.YoutubeId;
                have.Title = t.Title;
                have.Artist = t.Artist;
                have.Duration = t.Duration;
                have.SortOrder = t.SortOrder;
                have.PlayCount = t.PlayCount;
                have.LastPlayedAt = t.LastPlayedAt;
                have.CannotEmbed = t.CannotEmbed;
                have.CustomTitle = t.CustomTitle;
                have.CustomArtist = t.CustomArtist;
                have.Tags = t.Tags;
                have.IsPrivate = t.IsPrivate;
                _all.Add(have);
            }
            else _all.Add(t);
        }
        _byId = _all.ToDictionary(t => t.Id);
        SyncPlaylists(lists);
        SyncSideTags();
        AllCountText = _all.Count == 0 ? null : _all.Select(t => t.YoutubeId).Distinct().Count().ToString("#,0");
        OnPropertyChanged(nameof(HasPlaylists));
        BuildTargets();
        if (!_loaded) return; // the view is restored next
        if (IsPlaylist && (Selected == null || !Playlists.Contains(Selected)))
        {
            // its playlist is gone (deleted, or hidden)
            if (Playlists.FirstOrDefault() is { } first) Open(MusicList.Playlist, first);
            else Open(MusicList.All);
            return;
        }
        Build();
    }

    private void SyncPlaylists(List<MusicPlaylist> lists)
    {
        var old = Playlists.ToDictionary(p => p.Id);
        var now = new List<MusicPlaylist>();
        foreach (var p in lists)
        {
            if (old.TryGetValue(p.Id, out var have))
            {
                have.Name = p.Name;
                have.Color = p.Color;
                have.SourceUrl = p.SourceUrl;
                have.SortOrder = p.SortOrder;
                have.LeftOut = p.LeftOut;
                have.IsPrivate = p.IsPrivate;
                have.TrackCount = p.TrackCount;
                now.Add(have);
            }
            else now.Add(p);
        }
        for (int i = Playlists.Count - 1; i >= 0; i--)
            if (!now.Contains(Playlists[i])) Playlists.RemoveAt(i);
        for (int i = 0; i < now.Count; i++)
        {
            int at = Playlists.IndexOf(now[i]);
            if (at < 0) Playlists.Insert(i, now[i]);
            else if (at != i) Playlists.Move(at, i);
        }
    }

    private void SyncSideTags()
    {
        // each song once, whichever playlists it's in
        var songs = _all.GroupBy(t => t.YoutubeId).Select(g => g.SelectMany(t => t.TagList).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList()).ToList();
        var counts = songs.SelectMany(t => t).GroupBy(t => t, StringComparer.CurrentCultureIgnoreCase).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
        for (int i = SideTags.Count - 1; i >= 0; i--)
            if (!counts.Any(c => c.Key == SideTags[i].Name)) SideTags.RemoveAt(i);
        for (int i = 0; i < counts.Count; i++)
        {
            if (i >= SideTags.Count || SideTags[i].Name != counts[i].Key)
            {
                var have = SideTags.FirstOrDefault(t => t.Name == counts[i].Key);
                if (have != null) SideTags.Move(SideTags.IndexOf(have), i);
                else SideTags.Insert(i, new MusicTag(counts[i].Key));
            }
            SideTags[i].Count = counts[i].Count();
        }
        OnPropertyChanged(nameof(HasTags));
    }

    /// <summary>Every tag in use, the most used first (suggestions in the dialogs).</summary>
    private IEnumerable<string> KnownTags => SideTags.OrderByDescending(t => t.Count).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).Select(t => t.Name);

    private void OnPlayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MusicService.Current)) MarkCurrent();
    }

    private void OnQueueChanged()
    {
        if (IsQueue && _loaded) Build();
    }

    private void OnSongsEdited(IReadOnlyList<SongEdit> edits)
    {
        var byId = edits.GroupBy(x => x.YoutubeId).ToDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);
        foreach (var t in _all)
            if (byId.TryGetValue(t.YoutubeId, out var e)) MusicService.Apply(t, e);
        SyncSideTags();
        MarkSideTags();
        Build();
    }

    /// <summary>The player learned something about a track: how long it is, that it was played, that it can't be.</summary>
    private void OnTrackPlayed(MusicTrack entry)
    {
        if (!_byId.TryGetValue(entry.Id, out var t)) return;
        if (entry.Duration > 0)
            foreach (var copy in _all.Where(c => c.YoutubeId == t.YoutubeId && (c.Duration <= 0 || c.Id == t.Id))) copy.Duration = entry.Duration;
        t.CannotEmbed = entry.CannotEmbed;
        t.Title = entry.Title;
        t.Artist = entry.Artist;
        if (entry.LastPlayedAt > (t.LastPlayedAt ?? DateTime.MinValue))
        {
            t.PlayCount++;
            t.LastPlayedAt = entry.LastPlayedAt;
        }
        foreach (var row in Songs.Where(r => r.Copies.Contains(t)).ToList()) row.RaisePlays();
    }

    // ----- sorting, grouping, rows or tiles -----

    private static readonly IReadOnlyList<Choice<string>> PlaylistSorts =
    [
        new("custom", "Your order"), new("title", "Title"), new("artist", "Artist"), new("longest", "Longest first"), new("shortest", "Shortest first"), new("newest", "Newest first"),
        new("plays", "Most played"), new("recent", "Played last"), new("unplayed", "Least played")
    ];

    private static readonly IReadOnlyList<Choice<string>> AllSorts = [new("playlist", "By playlist"), .. PlaylistSorts.Skip(1)];

    public static IReadOnlyList<Choice<string>> GroupChoices { get; } =
        [new("none", "No groups"), new("playlist", "In groups by playlist"), new("artist", "In groups by artist"), new("tag", "In groups by tag"), new("length", "In groups by length")];

    public IReadOnlyList<Choice<string>> SortChoices => IsAll ? AllSorts : PlaylistSorts;

    private string Sorting => IsAll ? _settings.Current.MusicAllSort : _settings.Current.MusicSort;

    /// <summary>The list's sorting (null for a moment while the box gets other choices, see <see cref="Refill"/>).</summary>
    public string? SortBy
    {
        get => _refilling ? null : Sorting;
        set
        {
            if (value == null || _refilling || value == Sorting || SortChoices.All(c => c.Value != value)) return;
            if (IsAll) _settings.Current.MusicAllSort = value;
            else _settings.Current.MusicSort = value;
            OnPropertyChanged();
            Build();
            ScrollToTopRequested?.Invoke();
        }
    }

    private bool _refilling;

    /// <summary>
    /// Gives a box other choices. With something chosen in it meanwhile, a box empties itself, takes its old value back in the
    /// middle of that — and then shows nothing: so nothing is chosen while the choices change, and what was is chosen again after.
    /// </summary>
    private void Refill(Action change, string chosen)
    {
        _refilling = true;
        OnPropertyChanged(chosen);
        change();
        _refilling = false;
        OnPropertyChanged(chosen);
    }

    public string GroupBy
    {
        get => _settings.Current.MusicGroupBy;
        set
        {
            if (value == null || value == _settings.Current.MusicGroupBy) return;
            _settings.Current.MusicGroupBy = value;
            _foldedGroups.Clear();
            OnPropertyChanged();
            Build();
            ScrollToTopRequested?.Invoke();
        }
    }

    [RelayCommand]
    private void ToggleGroup(MusicGroup? group)
    {
        if (group == null) return;
        if (!_foldedGroups.Remove(group.Key)) _foldedGroups.Add(group.Key);
        Build();
    }

    public bool IsTiles => _settings.Current.MusicLayout == "tiles";
    public string TileSize => _settings.Current.MusicTileSize;
    /// <summary>The narrowest a tile gets (0 = rows).</summary>
    public double TileMinWidth => !IsTiles ? 0 : TileSize switch { "S" => 138, "L" => 260, _ => 190 };
    /// <summary>A row's height, or a tile's below its picture — without pictures (1.5.16) a whole tile's (bound to the panel).</summary>
    public double ItemHeight => !IsTiles ? (Pictures ? 56 : 46) : Pictures ? (TileSize == "S" ? 66 : 88) : TileSize == "S" ? 76 : 106;
    public double ItemRatio => IsTiles && Pictures ? 9.0 / 16 : 0;
    public double ItemSpacing => TileSize == "S" ? 12 : 16;
    public double LineSpacing => !IsTiles ? 2 : TileSize == "S" ? 8 : 12;
    /// <summary>The songs' pictures in the lists, and the playing one's in the card (1.5.16).</summary>
    public bool Pictures
    {
        get => _settings.Current.MusicPictures;
        set
        {
            if (_settings.Current.MusicPictures == value) return;
            _settings.Current.MusicPictures = value;
            RaiseLayout();
            VideoModeChanged?.Invoke();
        }
    }

    /// <summary>The card's left part: the picture — or the video, when that's asked for, with pictures off too.</summary>
    public bool ShowCardPicture => Pictures || ShowVideo;

    /// <summary>Tags are left out of small tiles.</summary>
    public bool IsSmallTiles => IsTiles && TileSize == "S";

    [RelayCommand]
    private void SetLayout(string? layout)
    {
        if (layout is not ("list" or "tiles") || layout == _settings.Current.MusicLayout) return;
        _settings.Current.MusicLayout = layout;
        RaiseLayout();
    }

    [RelayCommand]
    private void SetTileSize(string? size)
    {
        if (size is not ("S" or "M" or "L")) return;
        _settings.Current.MusicTileSize = size;
        _settings.Current.MusicLayout = "tiles";
        RaiseLayout();
    }

    private void RaiseLayout()
    {
        OnPropertyChanged(nameof(IsTiles));
        OnPropertyChanged(nameof(TileSize));
        OnPropertyChanged(nameof(TileMinWidth));
        OnPropertyChanged(nameof(ItemHeight));
        OnPropertyChanged(nameof(ItemRatio));
        OnPropertyChanged(nameof(ItemSpacing));
        OnPropertyChanged(nameof(LineSpacing));
        OnPropertyChanged(nameof(IsSmallTiles));
        OnPropertyChanged(nameof(Pictures));
        OnPropertyChanged(nameof(ShowCardPicture));
    }

    // ----- filters -----

    private readonly HashSet<string> _chosenTags = new(StringComparer.CurrentCultureIgnoreCase);

    /// <summary>The tags of the songs listed, to filter by.</summary>
    public ObservableCollection<MusicTag> Tags { get; } = [];
    public bool ShowTags => Tags.Count > 0;

    /// <summary>More tags than the first dozen and a half.</summary>
    [ObservableProperty] private string _moreTagsText = "";
    [ObservableProperty] private bool _showAllTags;
    partial void OnShowAllTagsChanged(bool value) => Build();

    [RelayCommand]
    private void ToggleAllTags() => ShowAllTags = !ShowAllTags;

    /// <summary>Several tags chosen: songs with all of them, or with any.</summary>
    public bool TagsAll
    {
        get => _settings.Current.MusicTagsAll;
        set
        {
            if (_settings.Current.MusicTagsAll == value) return;
            _settings.Current.MusicTagsAll = value;
            OnPropertyChanged();
            Build();
        }
    }

    public bool ShowTagsMode => _chosenTags.Count(t => t.Length > 0) > 1;

    [RelayCommand]
    private void ToggleTagsMode() => TagsAll = !TagsAll;

    [RelayCommand]
    private void ToggleTag(MusicTag? tag)
    {
        if (tag == null) return;
        if (!_chosenTags.Remove(tag.Name)) _chosenTags.Add(tag.Name);
        // "No tags" and a tag rule each other out
        if (tag.IsNone) _chosenTags.RemoveWhere(t => t.Length > 0);
        else _chosenTags.Remove("");
        MarkSideTags();
        OnPropertyChanged(nameof(IsAllOpen));
        Build();
        ScrollToTopRequested?.Invoke();
    }

    private void MarkSideTags()
    {
        foreach (var t in SideTags) t.IsSelected = IsAll && _chosenTags.Count == 1 && _chosenTags.Contains(t.Name);
        OnPropertyChanged(nameof(IsAllOpen));
    }

    public bool ShowFilters
    {
        get => _settings.Current.MusicShowFilters;
        set
        {
            _settings.Current.MusicShowFilters = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ShowFilterRow));
        }
    }

    public bool ShowFilterRow => ShowFilters && !IsQueue;

    private int _playlistFilter;
    private string _artistFilter = "", _lengthFilter = "", _playedFilter = "", _moreFilter = "";

    public IReadOnlyList<Choice<int>> PlaylistFilters { get; private set; } = [new(0, "Every playlist")];
    public IReadOnlyList<Choice<string>> ArtistFilters { get; private set; } = [new("", "Every artist")];

    public static IReadOnlyList<Choice<string>> LengthFilters { get; } =
    [
        new("", "Any length"), new("0-4", "Under 4 minutes"), new("4-10", "4 to 10 minutes"), new("10-30", "10 to 30 minutes"), new("30-60", "Half an hour to an hour"), new("60-", "Over an hour"),
        new("?", "Length not known yet")
    ];

    public static IReadOnlyList<Choice<string>> PlayedFilters { get; } =
    [
        new("", "Played or not"), new("never", "Never played"), new("week", "Played in the last week"), new("month", "Played in the last month"), new("rested", "Not played for 3 months"),
        new("often", "Played 5 times or more")
    ];

    public static IReadOnlyList<Choice<string>> MoreFilters { get; } =
    [
        new("", "Everything"), new("new", "Added in the last week"), new("newer", "Added in the last month"), new("renamed", "With a name of your own"), new("several", "In several playlists"),
        new("blocked", "Can't be played here"), new("private", "Marked private")
    ];

    /// <summary>One playlist's songs only (All tracks); 0 = every playlist's.</summary>
    public int? PlaylistFilter
    {
        get => _refilling ? null : _playlistFilter;
        set { if (value is int id && id != _playlistFilter && !_refilling) { _playlistFilter = id; OnPropertyChanged(); FilterChanged(); } }
    }

    public string? ArtistFilter
    {
        get => _refilling ? null : _artistFilter;
        set { if (value != null && value != _artistFilter && !_refilling) { _artistFilter = value; OnPropertyChanged(); FilterChanged(); } }
    }

    public string LengthFilter
    {
        get => _lengthFilter;
        set { if (value != null && value != _lengthFilter) { _lengthFilter = value; OnPropertyChanged(); FilterChanged(); } }
    }

    public string PlayedFilter
    {
        get => _playedFilter;
        set { if (value != null && value != _playedFilter) { _playedFilter = value; OnPropertyChanged(); FilterChanged(); } }
    }

    public string MoreFilter
    {
        get => _moreFilter;
        set { if (value != null && value != _moreFilter) { _moreFilter = value; OnPropertyChanged(); FilterChanged(); } }
    }

    /// <summary>How many of the filter boxes narrow the list.</summary>
    public int ActiveFilters => (IsAll && _playlistFilter != 0 ? 1 : 0) + (_artistFilter.Length > 0 ? 1 : 0) + (_lengthFilter.Length > 0 ? 1 : 0) + (_playedFilter.Length > 0 ? 1 : 0) + (_moreFilter.Length > 0 ? 1 : 0);
    public string FiltersText => ActiveFilters > 0 ? $"Filters · {ActiveFilters}" : "Filters";
    /// <summary>Something narrows the list (search, tags, a filter).</summary>
    public bool IsFiltered => ActiveFilters > 0 || _chosenTags.Count > 0 || Search.Trim().Length > 0;

    private void FilterChanged()
    {
        RaiseFilters();
        Build();
        ScrollToTopRequested?.Invoke();
    }

    private void RaiseFilters()
    {
        OnPropertyChanged(nameof(ActiveFilters));
        OnPropertyChanged(nameof(FiltersText));
        OnPropertyChanged(nameof(IsFiltered));
        OnPropertyChanged(nameof(ShowTagsMode));
    }

    partial void OnSearchChanged(string value)
    {
        RaiseFilters();
        Build();
        ScrollToTopRequested?.Invoke();
    }

    [RelayCommand]
    private void ClearSearch() => Search = "";

    [RelayCommand]
    private void ClearAllFilters()
    {
        ClearFilters(build: true);
        ScrollToTopRequested?.Invoke();
    }

    private void ClearFilters(bool build)
    {
        _chosenTags.Clear();
        _playlistFilter = 0;
        _artistFilter = _lengthFilter = _playedFilter = _moreFilter = "";
        if (Search.Length > 0)
        {
#pragma warning disable MVVMTK0034 // it builds once, below
            _search = "";
#pragma warning restore MVVMTK0034
            OnPropertyChanged(nameof(Search));
        }
        foreach (var name in (string[])[nameof(PlaylistFilter), nameof(ArtistFilter), nameof(LengthFilter), nameof(PlayedFilter), nameof(MoreFilter)]) OnPropertyChanged(name);
        MarkSideTags();
        RaiseFilters();
        if (build) Build();
    }

    private static bool InLength(double seconds, string range)
    {
        if (range == "?") return seconds <= 0;
        if (seconds <= 0) return false;
        var parts = range.Split('-');
        double from = double.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture) * 60;
        double to = parts[1].Length == 0 ? double.MaxValue : double.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) * 60;
        return seconds >= from && seconds < to;
    }

    private bool Passes(MusicRow r)
    {
        var t = r.Track;
        if (IsAll && _playlistFilter != 0 && !r.Copies.Any(c => c.PlaylistId == _playlistFilter)) return false;
        if (_artistFilter.Length > 0 && !t.DisplayArtist.Equals(_artistFilter, StringComparison.CurrentCultureIgnoreCase)) return false;
        if (_lengthFilter.Length > 0 && !InLength(t.Duration, _lengthFilter)) return false;
        var now = DateTime.Now;
        switch (_playedFilter)
        {
            case "never" when r.Plays > 0: return false;
            case "week" when r.LastPlayed is not { } w || w < now.AddDays(-7): return false;
            case "month" when r.LastPlayed is not { } m || m < now.AddMonths(-1): return false;
            case "rested" when r.LastPlayed is { } q && q > now.AddMonths(-3): return false;
            case "often" when r.Plays < 5: return false;
        }
        return _moreFilter switch
        {
            "new" => r.Added >= now.AddDays(-7),
            "newer" => r.Added >= now.AddMonths(-1),
            "renamed" => t.IsRenamed,
            "several" => CopiesOf(t) > 1,
            "blocked" => t.CannotEmbed,
            "private" => r.Copies.Any(c => c.IsPrivate),
            _ => true
        };
    }

    private int CopiesOf(MusicTrack t) => _copies.GetValueOrDefault(t.YoutubeId)?.Select(c => c.PlaylistId).Distinct().Count() ?? 1;

    private bool Found(MusicRow r, string[] words)
    {
        if (words.Length == 0) return true;
        var t = r.Track;
        bool Has(string text, string w) => text.Contains(w, StringComparison.CurrentCultureIgnoreCase);
        // the name YouTube gives it counts too, and so does the playlist's in All tracks
        return words.All(w => Has(t.DisplayTitle, w) || Has(t.DisplayArtist, w) || Has(t.Title, w) || Has(t.Artist, w) || Has(t.Tags, w.TrimStart('#')) || r.Lists.Any(l => Has(l.Name, w)));
    }

    private bool HasChosenTags(MusicRow r)
    {
        if (_chosenTags.Count == 0) return true;
        var tags = r.Copies.Count == 1 ? r.Track.TagList : r.Copies.SelectMany(c => c.TagList).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        if (_chosenTags.Contains("")) return tags.Count == 0;
        bool Has(string t) => tags.Contains(t, StringComparer.CurrentCultureIgnoreCase);
        return TagsAll ? _chosenTags.All(Has) : _chosenTags.Any(Has);
    }

    // ----- the list -----

    private Dictionary<string, List<MusicTrack>> _copies = new(StringComparer.Ordinal);

    private MusicRow RowOf(MusicTrack track, string group = "")
    {
        if (!_rows.TryGetValue((track, group), out var row)) _rows[(track, group)] = row = new MusicRow(track) { IsPicking = HasSelection };
        return row;
    }

    /// <summary>Every song of the open list, before any filter.</summary>
    private List<MusicRow> Source()
    {
        var lists = Playlists.ToDictionary(p => p.Id);
        var order = new Dictionary<int, int>();
        for (int i = 0; i < Playlists.Count; i++) order[Playlists[i].Id] = i;
        _copies = _all.GroupBy(t => t.YoutubeId).ToDictionary(g => g.Key, g => g.OrderBy(t => order.GetValueOrDefault(t.PlaylistId, int.MaxValue)).ThenBy(t => t.SortOrder).ToList(), StringComparer.Ordinal);
        switch (Kind)
        {
            case MusicList.Queue:
                return Player.Queue.Select(t => RowOf(t)).ToList();
            case MusicList.Playlist:
                return Selected is not { } p ? [] : _all.Where(t => t.PlaylistId == p.Id).OrderBy(t => t.SortOrder).ThenBy(t => t.Id).Select(t =>
                {
                    var row = RowOf(t);
                    row.Copies = [t];
                    row.Lists = [];
                    return row;
                }).ToList();
            default:
                return _copies.Values.OrderBy(c => order.GetValueOrDefault(c[0].PlaylistId, int.MaxValue)).ThenBy(c => c[0].SortOrder).Select(c =>
                {
                    // one playlist's songs only: that playlist's copy is the one that plays (and moves)
                    var first = _playlistFilter != 0 ? c.FirstOrDefault(t => t.PlaylistId == _playlistFilter) ?? c[0] : c[0];
                    var row = RowOf(first, "song");
                    if (!row.Copies.SequenceEqual(c)) row.Copies = c;
                    var mine = c.Select(t => lists.GetValueOrDefault(t.PlaylistId)).OfType<MusicPlaylist>().Distinct().ToList();
                    if (!row.Lists.SequenceEqual(mine)) row.Lists = mine;
                    return row;
                }).ToList();
        }
    }

    /// <summary>Lists again what's open: searched, filtered, sorted, in groups.</summary>
    private void Build()
    {
        if (!_loaded || _disposed || IsBooks) return;
        var source = Source();
        FillFilterChoices(source);
        var words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var passed = source.Where(r => Found(r, words) && (IsQueue || Passes(r))).ToList();
        FillTags(source, passed);
        var shown = passed.Where(HasChosenTags).ToList();
        if (!IsQueue) shown = Sort(shown);
        var list = IsAll && GroupBy != "none" ? Grouped(shown) : shown.Cast<object>().ToList();
        Show(list);
        // rows of lists that aren't open any more
        if (_rows.Count > 4000 + Rows.Count * 2)
        {
            var kept = Songs.ToHashSet();
            foreach (var key in _rows.Where(p => !kept.Contains(p.Value)).Select(p => p.Key).ToList()) _rows.Remove(key);
        }
        MarkCurrent();
        double seconds = shown.Sum(r => r.Track.Duration);
        var length = MusicService.LengthText(seconds);
        HeaderInfo = (shown.Count == source.Count ? $"{shown.Count:#,0} {(IsAll ? "song" : "track")}{(shown.Count == 1 ? "" : "s")}" : $"{shown.Count:#,0} of {source.Count:#,0}")
                     + (length.Length > 0 ? " · " + length : "");
        IsNothingFound = shown.Count == 0 && source.Count > 0;
        IsEmpty = source.Count == 0;
        OnPropertyChanged(nameof(IsFirstTime));
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(CanReorder));
        OnPropertyChanged(nameof(Songs));
        RaiseFilters();
        RaiseSelection();
    }

    private void Show(List<object> list)
    {
        if (list.Count == Rows.Count && list.SequenceEqual(Rows, ReferenceEqualityComparer.Instance)) return;
        // a few songs left (moved away, taken out): they go one by one, so the rest glides up
        if (list.Count < Rows.Count && Rows.Count - list.Count <= 60)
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

    private List<MusicRow> Sort(List<MusicRow> rows)
    {
        var by = StringComparer.CurrentCultureIgnoreCase;
        return Sorting switch
        {
            "title" => [.. rows.OrderBy(r => r.Track.DisplayTitle, by)],
            "artist" => [.. rows.OrderBy(r => r.Track.DisplayArtist.Length == 0).ThenBy(r => r.Track.DisplayArtist, by).ThenBy(r => r.Track.DisplayTitle, by)],
            "longest" => [.. rows.OrderByDescending(r => r.Track.Duration)],
            "shortest" => [.. rows.OrderBy(r => r.Track.Duration <= 0).ThenBy(r => r.Track.Duration)],
            "newest" => [.. rows.OrderByDescending(r => r.Added).ThenByDescending(r => r.Track.Id)],
            "plays" => [.. rows.OrderByDescending(r => r.Plays).ThenByDescending(r => r.LastPlayed ?? DateTime.MinValue)],
            "recent" => [.. rows.OrderByDescending(r => r.LastPlayed ?? DateTime.MinValue)],
            "unplayed" => [.. rows.OrderBy(r => r.Plays).ThenBy(r => r.LastPlayed ?? DateTime.MinValue)],
            _ => rows
        };
    }

    private List<object> Grouped(List<MusicRow> rows)
    {
        IEnumerable<(string Key, string Title, string? Color, List<MusicRow> Items)> groups;
        switch (GroupBy)
        {
            case "playlist":
                // each playlist's own copies: a song in two playlists is under both
                groups = Playlists.Select(p => ($"p{p.Id}", p.Name, (string?)p.Color, rows.Select(r => (Row: r, Track: r.Copies.FirstOrDefault(c => c.PlaylistId == p.Id))).Where(x => x.Track != null).Select(x =>
                {
                    var row = RowOf(x.Track!, $"p{p.Id}");
                    row.Copies = [x.Track!];
                    row.Lists = x.Row.Lists;
                    return row;
                }).ToList()));
                if (Sorting == "playlist") groups = groups.Select(g => (g.Item1, g.Item2, g.Item3, g.Item4.OrderBy(r => r.Track.SortOrder).ToList()));
                break;
            case "tag":
                var tags = rows.SelectMany(r => r.Track.TagList).Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase).ToList();
                groups = tags.Select(tag => ("t" + tag.ToLowerInvariant(), "#" + tag, (string?)null, rows.Where(r => r.Track.TagList.Contains(tag, StringComparer.CurrentCultureIgnoreCase)).Select(r =>
                    Same(RowOf(r.Track, "t" + tag.ToLowerInvariant()), r)).ToList()))
                    .Append(("t", "No tags", null, rows.Where(r => !r.Track.HasTags).ToList()));
                break;
            case "artist":
                groups = rows.GroupBy(r => r.Track.DisplayArtist, StringComparer.CurrentCultureIgnoreCase).OrderBy(g => g.Key.Length == 0).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
                    .Select(g => ("a" + g.Key.ToLowerInvariant(), g.Key.Length == 0 ? "No artist" : g.Key, (string?)null, g.ToList()));
                break;
            default:
                groups = LengthFilters.Skip(1).Select(l => ("l" + l.Value, l.Label, (string?)null, rows.Where(r => InLength(r.Track.Duration, l.Value)).ToList()));
                break;
        }
        var list = new List<object>();
        foreach (var (key, title, color, items) in groups)
        {
            if (items.Count == 0) continue;
            var length = MusicService.LengthText(items.Sum(r => r.Track.Duration));
            bool folded = _foldedGroups.Contains(key);
            list.Add(new MusicGroup(key, title, $"{items.Count:#,0}{(length.Length > 0 ? " · " + length : "")}", color) { IsFolded = folded });
            if (!folded) list.AddRange(items);
        }
        return list;

        static MusicRow Same(MusicRow row, MusicRow like)
        {
            row.Copies = like.Copies;
            row.Lists = like.Lists;
            return row;
        }
    }

    private void FillFilterChoices(List<MusicRow> source)
    {
        if (IsQueue) return;
        if (IsAll)
        {
            var lists = new List<Choice<int>> { new(0, "Every playlist") };
            lists.AddRange(Playlists.Select(p => new Choice<int>(p.Id, p.Name)));
            if (!lists.SequenceEqual(PlaylistFilters))
                Refill(() =>
                {
                    PlaylistFilters = lists;
                    if (lists.All(l => l.Value != _playlistFilter)) _playlistFilter = 0;
                    OnPropertyChanged(nameof(PlaylistFilters));
                }, nameof(PlaylistFilter));
        }
        var artists = new List<Choice<string>> { new("", "Every artist") };
        artists.AddRange(source.Select(r => r.Track.DisplayArtist).Where(a => a.Length > 0).GroupBy(a => a, StringComparer.CurrentCultureIgnoreCase)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).Select(g => new Choice<string>(g.Key, $"{g.Key} ({g.Count():#,0})")));
        if (!artists.SequenceEqual(ArtistFilters))
            Refill(() =>
            {
                ArtistFilters = artists;
                if (artists.All(a => !a.Value.Equals(_artistFilter, StringComparison.CurrentCultureIgnoreCase))) _artistFilter = "";
                OnPropertyChanged(nameof(ArtistFilters));
            }, nameof(ArtistFilter));
    }

    private const int FirstTags = 18;

    private void FillTags(List<MusicRow> source, List<MusicRow> passed)
    {
        var counts = new Dictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
        int none = 0;
        foreach (var r in passed)
        {
            if (!r.Track.HasTags) { none++; continue; }
            foreach (var t in r.Track.TagList) counts[t] = counts.GetValueOrDefault(t) + 1;
        }
        // the ones chosen stay in sight, with nothing to show too
        foreach (var t in _chosenTags) if (t.Length > 0) counts.TryAdd(t, 0);
        bool anyTag = source.Any(r => r.Track.HasTags) || _chosenTags.Any(t => t.Length > 0);
        var names = counts.OrderByDescending(c => _chosenTags.Contains(c.Key)).ThenByDescending(c => c.Value).ThenBy(c => c.Key, StringComparer.CurrentCultureIgnoreCase).Select(c => c.Key).ToList();
        // in an order that doesn't jump about as they're chosen: by name among those shown
        int more = ShowAllTags ? 0 : Math.Max(0, names.Count - FirstTags);
        var shown = names.Take(names.Count - more).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        var old = Tags.ToDictionary(t => t.Name, StringComparer.CurrentCultureIgnoreCase);
        var now = new List<MusicTag>();
        if (anyTag && !IsQueue)
        {
            foreach (var n in shown)
            {
                var tag = old.GetValueOrDefault(n) ?? new MusicTag(n);
                tag.Count = counts[n];
                tag.IsSelected = _chosenTags.Contains(n);
                now.Add(tag);
            }
            if (none > 0 || _chosenTags.Contains(""))
            {
                var tag = old.GetValueOrDefault("") ?? new MusicTag("", isNone: true);
                tag.Count = none;
                tag.IsSelected = _chosenTags.Contains("");
                now.Add(tag);
            }
        }
        if (!now.SequenceEqual(Tags, ReferenceEqualityComparer.Instance as IEqualityComparer<MusicTag>))
        {
            Tags.Clear();
            foreach (var t in now) Tags.Add(t);
        }
        MoreTagsText = IsQueue || !anyTag ? "" : more > 0 ? $"{more} more" : ShowAllTags && names.Count > FirstTags ? "Fewer" : "";
        OnPropertyChanged(nameof(ShowTags));
    }

    private void MarkCurrent()
    {
        var current = Player.Current;
        foreach (var r in Songs)
            r.IsCurrent = current != null && (IsQueue ? ReferenceEquals(r.Track, current) : r.Track.YoutubeId == current.YoutubeId);
    }

    /// <summary>Songs can be dragged into another order: the queue, or a playlist in your own order with nothing filtered.</summary>
    public bool CanReorder => !IsFiltered && (IsQueue || (IsPlaylist && Sorting == "custom"));

    [RelayCommand]
    private async Task Reorder(ReorderEventArgs? args)
    {
        var order = Songs.Select(r => r.Track).ToList();
        if (IsQueue)
        {
            Player.SetQueueOrder(order);
            return;
        }
        if (!IsPlaylist || !CanReorder) return;
        // only the ones whose number changed are written
        var changed = new List<MusicTrack>();
        for (int i = 0; i < order.Count; i++)
        {
            if (order[i].SortOrder == i) continue;
            order[i].SortOrder = i;
            changed.Add(order[i]);
        }
        await _store.SaveOrderAsync(changed, t => t.SortOrder);
    }

    public override void OnNewShortcut() => _ = OpenAdd();

    public void Dispose()
    {
        _disposed = true;
        Player.PropertyChanged -= OnPlayerChanged;
        Player.QueueChanged -= OnQueueChanged;
        Player.LibraryChanged -= OnLibraryChanged;
        Player.SongsEdited -= OnSongsEdited;
        Player.TrackPlayed -= OnTrackPlayed;
        Books.Dispose();
    }
}
