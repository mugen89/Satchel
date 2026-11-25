using System.ComponentModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>A line of the pocket player's menus.</summary>
public sealed partial class PocketItem(string text, Action run) : ObservableObject
{
    public string Text { get; } = text;
    public Action Run { get; } = run;
    /// <summary>At the right: a setting's value, a song's length.</summary>
    public string Detail { get; init; } = "";
    /// <summary>It opens another list.</summary>
    public bool Opens { get; init; }
    /// <summary>The song playing, or what's chosen.</summary>
    public bool IsCurrent { get; init; }
    [ObservableProperty] private bool _isSelected;
}

/// <summary>One of the pocket player's screens: a list — or (without one) the song playing.</summary>
public sealed class PocketPage(string title, Func<List<PocketItem>>? build)
{
    public string Title { get; } = title;
    public bool IsNowPlaying => build == null;
    /// <summary>Made from the library (it goes when that changes).</summary>
    public bool FromLibrary { get; init; }
    /// <summary>The playing queue.</summary>
    public bool IsQueue { get; init; }
    public List<PocketItem> Items { get; private set; } = [];
    public int Selected { get; set; }
    public int Top { get; set; }

    public void Build()
    {
        if (build != null) Items = build();
        Selected = Math.Clamp(Selected, 0, Math.Max(0, Items.Count - 1));
    }

    /// <summary>Shows a word until there's something to list.</summary>
    public void Wait(string text) => Items = [new PocketItem(text, () => { })];
}

/// <summary>The pocket player's colours: its body, its ring and its middle.</summary>
public sealed record PocketColor(string Key, string Name, string BodyTop, string BodyBottom, string Edge, string Ring, string RingEdge, string Label, string Middle, string MiddleEdge)
{
    public static IReadOnlyList<PocketColor> All { get; } =
    [
        new("theme", "As the theme", "", "", "", "", "", "", "", ""),
        new("white", "White", "#FFFFFF", "#E9EBEE", "#CDD2D7", "#F3F4F6", "#DADEE2", "#8A929A", "#FFFFFF", "#DDE1E5"),
        new("silver", "Silver", "#E6E9EC", "#BCC3CA", "#A3ABB3", "#F7F8F9", "#CBD1D7", "#848C94", "#D8DDE2", "#BAC2C9"),
        new("graphite", "Graphite", "#4B5056", "#282B30", "#17191C", "#1C1E22", "#34383D", "#C3C9D0", "#3A3F45", "#202327"),
        new("black", "Black", "#2A2C30", "#0F1012", "#050506", "#1B1D20", "#303338", "#CDD2D8", "#222428", "#0E0F11"),
        new("green", "Green", "#93D3AE", "#57A67B", "#458A64", "#F3FAF6", "#C6E3D3", "#6E8B7B", "#77BF97", "#5AA57D"),
        new("blue", "Blue", "#97C6EB", "#5493C6", "#417AA8", "#F2F8FD", "#C3DCF0", "#6B8299", "#78AFDA", "#5690C0"),
        new("red", "Red", "#E77A74", "#B3403B", "#8F302C", "#FCF4F3", "#EBCBC9", "#96706E", "#CF5D58", "#AD423D"),
        new("gold", "Gold", "#EED597", "#C4A052", "#A1823E", "#FDF8EC", "#E9DABA", "#94835C", "#DBBC78", "#BD9A4E")
    ];

    public static PocketColor Of(string key) => All.FirstOrDefault(c => c.Key == key) ?? All[0];
}

/// <summary>
/// The pocket player (1.5.16): menus moved through with a click wheel — the queue, playlists, songs, artists, tags and the
/// settings — and the song playing, where the wheel is the volume. The library is read when it's first asked for.
/// </summary>
public sealed partial class MusicPocketViewModel : ObservableObject, IDisposable
{
    /// <summary>How many lines a menu shows.</summary>
    public const int Lines = 6;
    private const double LineHeight = 22;

    private readonly MusicWindowService _service;
    private readonly PrivacyService? _privacy;
    private readonly PocketPage _root, _now;
    private readonly List<PocketPage> _pages = [];
    private (List<MusicPlaylist> Playlists, List<MusicTrack> Tracks)? _library;
    private readonly DispatcherTimer _letterTimer;
    private long _lastTurn;
    private int _spin, _way;

    public MusicPocketViewModel(MusicWindowService service)
    {
        _service = service;
        _now = new PocketPage("Now playing", null);
        _root = new PocketPage("Music", Root);
        _letterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _letterTimer.Tick += (_, _) =>
        {
            _letterTimer.Stop();
            Letter = "";
        };
        Player.PropertyChanged += OnPlayerChanged;
        Player.QueueChanged += OnQueueChanged;
        Player.LibraryChanged += Forget;
        Player.SongsEdited += OnSongsEdited;
        _service.PropertyChanged += OnServiceChanged;
        _privacy = App.Services?.GetService<PrivacyService>();
        if (_privacy != null)
        {
            _privacy.VisibilityChanged += Forget;
            _privacy.ItemChanged += OnPrivacyItem;
        }
        _root.Build();
        _pages.Add(_root);
        _pages.Add(_now);
    }

    public MusicService Player => _service.Player;
    public MusicWindowService Window => _service;
    public bool IsLocked => _service.IsLocked;

    /// <summary>What's on the screen.</summary>
    public PocketPage Page => _pages[^1];
    public bool IsNowPlaying => !IsLocked && Page.IsNowPlaying;
    public bool IsMenu => !IsLocked && !Page.IsNowPlaying;
    public string Title => IsLocked ? "Locked" : Page.Title;

    /// <summary>"3 of 48".</summary>
    public string QueueText
    {
        get
        {
            var queue = Player.Queue;
            for (int i = 0; i < queue.Count; i++)
                if (ReferenceEquals(queue[i], Player.Current)) return queue.Count == 1 ? "" : $"{i + 1:#,0} of {queue.Count:#,0}";
            return "";
        }
    }

    /// <summary>The menu's lines in sight.</summary>
    public IReadOnlyList<PocketItem> Rows => IsMenu ? Page.Items.Skip(Page.Top).Take(Lines).ToList() : [];
    public bool HasScroll => IsMenu && Page.Items.Count > Lines;
    public double ScrollHeight => HasScroll ? Math.Max(10, Lines * LineHeight * Lines / Page.Items.Count) : 0;
    public System.Windows.Thickness ScrollMargin => !HasScroll ? default
        : new(0, (Lines * LineHeight - ScrollHeight) * Page.Top / Math.Max(1, Page.Items.Count - Lines), 2, 0);

    /// <summary>Turned quickly through a long list: the letter it's at.</summary>
    [ObservableProperty] private string _letter = "";

    // ----- the wheel -----

    /// <summary>MENU: back to the list this one was opened from.</summary>
    public void Menu()
    {
        if (IsLocked || _pages.Count < 2) return;
        _pages.RemoveAt(_pages.Count - 1);
        // a list may have changed since (a setting, the song playing)
        Refresh(rebuild: true);
    }

    /// <summary>The middle: what's selected; on the song playing, its menu.</summary>
    public void Select()
    {
        if (IsLocked) return;
        if (IsNowPlaying) { Menu(); return; }
        if (Page.Items.Count > 0) Run(Page.Items[Page.Selected]);
    }

    /// <summary>A line (the middle button, or a click on it).</summary>
    public void Run(PocketItem item)
    {
        if (IsLocked || !IsMenu) return;
        int at = Page.Items.IndexOf(item);
        if (at >= 0) Page.Selected = at;
        item.Run();
    }

    /// <summary>Turned: the volume while a song shows, else up and down the list — faster the longer it's turned.</summary>
    public void Turn(int notches)
    {
        if (IsLocked || IsNowPlaying)
        {
            Player.ChangeVolume(notches * 2);
            return;
        }
        long now = Environment.TickCount64;
        _spin = now - _lastTurn < 110 && Math.Sign(notches) == _way ? _spin + 1 : 0;
        _lastTurn = now;
        _way = Math.Sign(notches);
        int count = Page.Items.Count;
        int speed = count < 30 || _spin < 8 ? 1 : Math.Min(Math.Max(1, count / 40), 1 + (_spin - 8) / 4);
        MoveBy(notches * speed);
        if (speed < 3) return;
        Letter = Page.Items[Page.Selected].Text is { Length: > 0 } text ? char.ToUpper(text[0]).ToString() : "";
        _letterTimer.Stop();
        _letterTimer.Start();
    }

    /// <summary>Up or down the list, as far as it goes.</summary>
    public void MoveBy(int lines)
    {
        if (!IsMenu || Page.Items.Count == 0) return;
        int to = Math.Clamp(Page.Selected + lines, 0, Page.Items.Count - 1);
        if (to == Page.Selected) return;
        Page.Selected = to;
        Refresh(rebuild: false);
    }

    // ----- the screens -----

    private void Refresh(bool rebuild)
    {
        var page = Page;
        if (rebuild && !page.IsNowPlaying && !(page.FromLibrary && _library == null)) page.Build();
        // the selected line is in sight
        if (page.Selected < page.Top) page.Top = page.Selected;
        if (page.Selected >= page.Top + Lines) page.Top = page.Selected - Lines + 1;
        page.Top = Math.Clamp(page.Top, 0, Math.Max(0, page.Items.Count - Lines));
        for (int i = 0; i < page.Items.Count; i++) page.Items[i].IsSelected = i == page.Selected;
        foreach (var name in (string[])[nameof(Page), nameof(IsNowPlaying), nameof(IsMenu), nameof(Title), nameof(Rows), nameof(HasScroll), nameof(ScrollHeight), nameof(ScrollMargin)]) OnPropertyChanged(name);
    }

    private void Open(PocketPage page)
    {
        _pages.Add(page);
        if (page.FromLibrary && _library == null)
        {
            page.Wait("Reading…");
            Refresh(rebuild: false);
            _ = ReadAsync(page);
            return;
        }
        page.Build();
        Refresh(rebuild: false);
    }

    private int _reads;

    /// <summary>Reads the library — and forgets what it read when something was hidden, moved or renamed meanwhile.</summary>
    private async Task<bool> ReadLibraryAsync()
    {
        if (_library != null) return true;
        for (int tries = 0; tries < 3 && !IsLocked; tries++)
        {
            int mine = _reads;
            (List<MusicPlaylist>, List<MusicTrack>) read;
            try { read = await Player.LoadLibraryAsync(); }
            catch { return false; } // locked meanwhile
            if (mine != _reads) continue;
            _library = read;
            return true;
        }
        return false;
    }

    private async Task ReadAsync(PocketPage page)
    {
        if (!await ReadLibraryAsync() || IsLocked || !_pages.Contains(page)) return;
        page.Build();
        if (ReferenceEquals(Page, page)) Refresh(rebuild: false);
    }

    private void ShowNow()
    {
        if (_pages.Contains(_now)) _pages.Remove(_now);
        _pages.Add(_now);
        Refresh(rebuild: false);
    }

    private static string OnOff(bool on) => on ? "On" : "Off";

    private List<PocketItem> Root()
    {
        var list = new List<PocketItem>();
        if (Player.HasTrack) list.Add(new PocketItem("Now playing", ShowNow) { Opens = true });
        list.Add(new PocketItem("Queue", OpenQueue) { Opens = true, Detail = Player.QueueCount > 0 ? Player.QueueCount.ToString("#,0") : "" });
        list.Add(new PocketItem("Playlists", () => Open(new PocketPage("Playlists", Playlists) { FromLibrary = true })) { Opens = true });
        list.Add(new PocketItem("All songs", () => Open(new PocketPage("All songs", () => Songs(AllSongs(), "All tracks")) { FromLibrary = true })) { Opens = true });
        list.Add(new PocketItem("Artists", () => Open(new PocketPage("Artists", Artists) { FromLibrary = true })) { Opens = true });
        list.Add(new PocketItem("Tags", () => Open(new PocketPage("Tags", Tags) { FromLibrary = true })) { Opens = true });
        list.Add(new PocketItem("Shuffle all songs", () => _ = ShuffleAllAsync()));
        list.Add(new PocketItem("Settings", () => Open(new PocketPage("Settings", Settings))) { Opens = true });
        return list;
    }

    private void OpenQueue()
    {
        var page = new PocketPage("Queue", Queue) { IsQueue = true };
        // at the song playing
        var queue = Player.Queue;
        for (int i = 0; i < queue.Count; i++) if (ReferenceEquals(queue[i], Player.Current)) page.Selected = i;
        page.Top = Math.Max(0, page.Selected - 2);
        Open(page);
    }

    private List<PocketItem> Queue()
    {
        if (Player.Queue.Count == 0) return [new PocketItem("Nothing in it", () => { })];
        return Player.Queue.Select(t => new PocketItem(t.DisplayTitle, () =>
        {
            if (!ReferenceEquals(t, Player.Current)) Player.JumpToCommand.Execute(t);
            ShowNow();
        }) { Detail = t.DurationText, IsCurrent = ReferenceEquals(t, Player.Current) }).ToList();
    }

    private List<MusicTrack> AllSongs() => (_library?.Tracks ?? []).GroupBy(t => t.YoutubeId).Select(g => g.First()).OrderBy(t => t.DisplayTitle, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Songs to play; a click on one plays it and the rest after it.</summary>
    private List<PocketItem> Songs(List<MusicTrack> tracks, string source)
    {
        var list = new List<PocketItem>();
        if (tracks.Count == 0) { list.Add(new PocketItem("No songs", () => { })); return list; }
        void Play(MusicTrack t)
        {
            Player.PlayList(tracks, t, source);
            ShowNow();
        }
        if (tracks.Count > 1) list.Add(new PocketItem("Shuffle", () =>
        {
            Player.Shuffle = true;
            Play(tracks[Random.Shared.Next(tracks.Count)]);
        }) { Detail = $"{tracks.Count:#,0}" });
        var current = Player.Current;
        list.AddRange(tracks.Select(t => new PocketItem(t.DisplayTitle, () => Play(t)) { Detail = t.DurationText, IsCurrent = current != null && t.YoutubeId == current.YoutubeId }));
        return list;
    }

    private void OpenSongs(string title, string source, Func<List<MusicTrack>> tracks) => Open(new PocketPage(title, () => Songs(tracks(), source)) { FromLibrary = true });

    private List<PocketItem> Playlists()
    {
        var lists = _library?.Playlists ?? [];
        if (lists.Count == 0) return [new PocketItem("No playlists", () => { })];
        return lists.Select(p => new PocketItem(p.Name, () => OpenSongs(p.Name, p.Name, () => (_library?.Tracks ?? []).Where(t => t.PlaylistId == p.Id).OrderBy(t => t.SortOrder).ThenBy(t => t.Id).ToList()))
        { Opens = true, Detail = $"{p.TrackCount:#,0}" }).ToList();
    }

    private List<PocketItem> Artists()
    {
        var groups = AllSongs().GroupBy(t => t.DisplayArtist, StringComparer.CurrentCultureIgnoreCase).OrderBy(g => g.Key.Length == 0).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (groups.Count == 0) return [new PocketItem("No artists", () => { })];
        return groups.Select(g =>
        {
            var name = g.Key.Length == 0 ? "No artist" : g.Key;
            return new PocketItem(name, () => OpenSongs(name, name, () => AllSongs().Where(t => t.DisplayArtist.Equals(g.Key, StringComparison.CurrentCultureIgnoreCase)).ToList())) { Opens = true, Detail = $"{g.Count():#,0}" };
        }).ToList();
    }

    private List<PocketItem> Tags()
    {
        var tags = AllSongs().SelectMany(t => t.TagList).GroupBy(t => t, StringComparer.CurrentCultureIgnoreCase).OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (tags.Count == 0) return [new PocketItem("No tags", () => { })];
        return tags.Select(g => new PocketItem("#" + g.Key, () => OpenSongs("#" + g.Key, "#" + g.Key, () => AllSongs().Where(t => t.TagList.Contains(g.Key, StringComparer.CurrentCultureIgnoreCase)).ToList()))
        { Opens = true, Detail = $"{g.Count():#,0}" }).ToList();
    }

    private async Task ShuffleAllAsync()
    {
        if (!await ReadLibraryAsync()) return;
        var all = AllSongs();
        if (all.Count == 0 || IsLocked) return;
        Player.Shuffle = true;
        Player.PlayList(all, all[Random.Shared.Next(all.Count)], "All tracks");
        ShowNow();
    }

    /// <summary>A setting: changed, and shown as it is now.</summary>
    private PocketItem Setting(string text, string value, Action change) => new(text, () =>
    {
        change();
        Refresh(rebuild: true);
    }) { Detail = value };

    private static string RepeatName(string mode) => mode switch { "one" => "One", "off" => "Off", _ => "All" };

    private List<PocketItem> Settings()
    {
        var s = _service.Settings.Current;
        return
        [
            Setting("Shuffle", OnOff(Player.Shuffle), () => Player.Shuffle = !Player.Shuffle),
            Setting("Repeat", RepeatName(Player.RepeatMode), () => Player.CycleRepeatCommand.Execute(null)),
            Setting("Speed", Player.SpeedText, () =>
            {
                var speeds = MusicService.Speeds;
                int at = 0;
                for (int i = 0; i < speeds.Count; i++) if (Math.Abs(speeds[i] - Player.Speed) < 0.01) at = i;
                Player.Speed = speeds[(at + 1) % speeds.Count];
            }),
            new PocketItem("Sleep timer", () => Open(new PocketPage("Sleep timer", Sleep))) { Opens = true, Detail = Player.IsSleeping ? "On" : "Off" },
            Setting("Pictures", OnOff(Player.ShowPictures), () => Player.ShowPictures = !Player.ShowPictures),
            Setting("Stay on top", OnOff(_service.OnTop), () => _service.OnTop = !_service.OnTop),
            new PocketItem("Colour", () => Open(new PocketPage("Colour", Colors))) { Opens = true, Detail = PocketColor.Of(s.MusicPocketColor).Name },
            Setting("Size", s.MusicPocketSize switch { "S" => "Small", "L" => "Large", _ => "Medium" }, () => s.MusicPocketSize = s.MusicPocketSize switch { "S" => "M", "M" => "L", _ => "S" }),
            new PocketItem("Look", () => Open(new PocketPage("Look", LookList))) { Opens = true, Detail = "Pocket" },
            new PocketItem("Back into Satchel", () => _service.Attach())
        ];
    }

    private List<PocketItem> Sleep() => MusicService.SleepChoices.Select(c => Choose(c.Label, c.Value == Player.SleepMode, () => Player.SleepMode = c.Value)).ToList();

    private List<PocketItem> Colors() => PocketColor.All.Select(c => Choose(c.Name, c.Key == PocketColor.Of(_service.Settings.Current.MusicPocketColor).Key, () => _service.Settings.Current.MusicPocketColor = c.Key)).ToList();

    private List<PocketItem> LookList() => MusicWindowService.Looks.Select(l => Choose(l.Label, l.Value == _service.Look, () => _service.SetLookCommand.Execute(l.Value))).ToList();

    private PocketItem Choose(string text, bool chosen, Action choose) => new(text, () =>
    {
        choose();
        Refresh(rebuild: true);
    }) { IsCurrent = chosen };

    // ----- what changes meanwhile -----

    private void OnPlayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MusicService.Current)) return;
        OnPropertyChanged(nameof(QueueText));
        if (IsMenu) Refresh(rebuild: true);
    }

    private void OnQueueChanged()
    {
        OnPropertyChanged(nameof(QueueText));
        if (IsMenu && Page.IsQueue) Refresh(rebuild: true);
    }

    private void OnSongsEdited(IReadOnlyList<SongEdit> edits) => Forget();

    private void OnPrivacyItem(Entity item)
    {
        if (item is MusicTrack or MusicPlaylist) Forget();
    }

    private void OnServiceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MusicWindowService.IsLocked)) return;
        if (IsLocked) Forget();
        OnPropertyChanged(nameof(IsLocked));
        Refresh(rebuild: true);
    }

    /// <summary>Songs were added, moved, renamed or hidden: lists made from the library go (what's in them may be gone).</summary>
    private void Forget()
    {
        _library = null;
        _reads++;
        _pages.RemoveAll(p => p.FromLibrary);
        if (IsLocked)
        {
            _pages.Clear();
            _pages.Add(_root);
            _pages.Add(_now);
        }
        Refresh(rebuild: true);
    }

    public void Dispose()
    {
        _letterTimer.Stop();
        Player.PropertyChanged -= OnPlayerChanged;
        Player.QueueChanged -= OnQueueChanged;
        Player.LibraryChanged -= Forget;
        Player.SongsEdited -= OnSongsEdited;
        _service.PropertyChanged -= OnServiceChanged;
        if (_privacy == null) return;
        _privacy.VisibilityChanged -= Forget;
        _privacy.ItemChanged -= OnPrivacyItem;
    }
}
