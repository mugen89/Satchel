using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;
using Satchel.Services;
using Satchel.Services.Poker;

namespace Satchel.ViewModels;

// ===== 1.5.1: more widgets from the tabs added since the dashboard was made =====

// ----- Watching -----

/// <summary>A show (or movie) you're watching, with what's next.</summary>
public sealed record WatchRow(WatchItem Item)
{
    public int Id => Item.Id;
    public string Title => Item.Title;
    public byte[]? Poster => Item.Poster;
    public string Color => Item.Color;
    public double Progress => Item.Progress;
    /// <summary>A show (a movie has no episodes to count).</summary>
    public bool IsShow => Item.IsShow;
    public bool CanWatch => Item.IsMovie || Item.HasNextEpisode;
    public string WatchTip => Item.IsMovie ? "Watched it" : Item.NextEpisode is { } ep ? $"Watched {ep.Code}" : "";

    public string NextText
    {
        get
        {
            if (Item.IsMovie) return Item.Runtime > 0 ? $"Movie · {Format.Hours(Item.Runtime)}" : "Movie";
            if (Item.NextEpisode is { } ep) return ep.Label;
            return WatchingWidget.NextAiring(Item) is { } up ? $"Next: {up.Episode.Code} · {Format.FriendlyDay(up.Date)}" : "All caught up";
        }
    }

    public string LeftText
    {
        get
        {
            if (Item.IsMovie) return "";
            int left = Item.Episodes.Count(e => !e.Watched && e.HasAired);
            return left switch { 0 => "", 1 => "1 to go", _ => $"{left} to go" };
        }
    }
}

/// <summary>Up next to watch: the shows you're in the middle of, the next episode of each, and a button for "watched it".</summary>
public sealed partial class WatchingWidget : WidgetViewModel
{
    public WatchingWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "watching";
    public override string Title => "Up next to watch";
    public override string Glyph => Glyphs.Monitor;
    public override string ActionText => "Watching";
    public override string ActionPage => "Watching";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 4;

    public ObservableCollection<WatchRow> Items { get; } = [];
    [ObservableProperty] private string _summary = "";

    public bool HasSummary => Summary.Length > 0;
    partial void OnSummaryChanged(string value) => OnPropertyChanged(nameof(HasSummary));

    /// <summary>The whole rows (posters too): "Watched" saves the show, so nothing of it may be missing.</summary>
    public override object? Load(AppDbContext db, DashboardData data) =>
        db.WatchItems.Where(w => w.Status == WatchStatus.Watching).ToList();

    public override void Update(DashboardData data)
    {
        Items.Clear();
        var list = data.Get<List<WatchItem>>(Key) ?? [];
        foreach (var w in list.OrderByDescending(w => w.LastWatchedAt ?? w.StartedAt ?? w.UpdatedAt).Take(Capacity)) Items.Add(new WatchRow(w));
        int airing = list.Where(w => w.IsShow).Sum(w => w.Episodes.Count(e => AirDate(e) is { } d && d >= DateTime.Today && d < DateTime.Today.AddDays(7)));
        Summary = airing switch { 0 => "", 1 => "1 new episode this week", _ => $"{airing} new episodes this week" };
        IsEmpty = Items.Count == 0;
    }

    public static DateTime? AirDate(Episode e) =>
        DateTime.TryParse(e.Airdate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.Date : null;

    /// <summary>The next episode still to air, and when.</summary>
    public static (Episode Episode, DateTime Date)? NextAiring(WatchItem w)
    {
        (Episode Episode, DateTime Date)? next = null;
        foreach (var e in w.Episodes)
            if (!e.HasAired && AirDate(e) is { } d && (next == null || d < next.Value.Date)) next = (e, d);
        return next;
    }

    [RelayCommand]
    private void Open(WatchRow? row)
    {
        if (row != null) Owner.Navigator.NavigateTo("Watching", row.Id);
    }

    /// <summary>"Watched": the next episode (or the movie) — the same as in Watching, with an Undo.</summary>
    [RelayCommand]
    private async Task Watched(WatchRow? row)
    {
        if (row == null) return;
        // Watching saves what it has pending and reads the show fresh next time (its copy would undo this).
        await Owner.Navigator.ForgetPageAsync("Watching");
        if (await Owner.Store.FindAsync<WatchItem>(row.Id) is not { } w) return;
        var before = (w.EpisodesJson, w.Status, w.LastWatchedAt, w.FinishedAt);
        string message;
        if (w.IsMovie)
        {
            w.Status = WatchStatus.Completed;
            w.FinishedAt = DateTime.Today;
            w.LastWatchedAt = DateTime.Now;
            message = $"Watched {w.Title} 🎬";
        }
        else
        {
            if (w.NextEpisode is not { } ep) { Owner.Toasts.Info("No more aired episodes"); return; }
            ep.Watched = true;
            ep.WatchedAt = DateTime.Now;
            w.LastWatchedAt = DateTime.Now;
            if (w.Status is WatchStatus.Planned or WatchStatus.OnHold) w.Status = WatchStatus.Watching;
            if (w.Episodes.Count > 0 && w.Episodes.All(e => e.Watched && e.HasAired)) w.Status = WatchStatus.Completed;
            w.SaveEpisodes();
            message = $"{ep.Code} watched" + (w.NextEpisode is { } next ? $" — next: {next.Label}" : " — all caught up");
        }
        w.UpdatedAt = DateTime.Now;
        await Owner.Store.UpdateAsync(w);
        await Owner.RefreshWidgetAsync(this);
        Owner.Toasts.Show(message, ToastKind.Success, "Undo", async () =>
        {
            await Owner.Navigator.ForgetPageAsync("Watching");
            if (await Owner.Store.FindAsync<WatchItem>(row.Id) is not { } again) return;
            again.EpisodesJson = before.EpisodesJson;
            again.Status = before.Status;
            again.LastWatchedAt = before.LastWatchedAt;
            again.FinishedAt = before.FinishedAt;
            again.UpdatedAt = DateTime.Now;
            await Owner.Store.UpdateAsync(again);
            await Owner.RefreshWidgetAsync(this);
        }, durationMs: 4200);
    }

    [RelayCommand] private void Add() => Owner.Navigator.NavigateTo("Watching", "new");
}

// ----- Feeds -----

/// <summary>A post or an episode not read yet.</summary>
public sealed record FeedRow(int Id, int FeedId, string Title, string FeedTitle, string FeedColor, DateTime? PublishedAt, bool IsAudio, double Duration)
{
    public string Caption => string.Join(" · ", new[] { FeedTitle, PublishedAt is { } p ? Format.Relative(p) : "", IsAudio && Duration > 0 ? YouTube.FormatTime(Duration) : "" }
        .Where(s => s.Length > 0));
}

public sealed record FeedsData(List<FeedRow> Rows, int Unread, int Feeds);

/// <summary>From your feeds: the newest posts and episodes not read yet; an episode plays from here.</summary>
public sealed partial class FeedsWidget : WidgetViewModel
{
    public FeedsWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "feeds";
    public override string Title => "From your feeds";
    public override string Glyph => Glyphs.Feed;
    public override string ActionText => "Feeds";
    public override string ActionPage => "Feeds";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 5;

    public ObservableCollection<FeedRow> Items { get; } = [];
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private bool _hasFeeds;

    public override object? Load(AppDbContext db, DashboardData data)
    {
        var feeds = db.Feeds.Select(f => new { f.Id, f.Title, f.Color }).ToList().ToDictionary(f => f.Id);
        if (feeds.Count == 0) return new FeedsData([], 0, 0);
        var items = db.FeedItems.Where(i => !i.IsRead).OrderByDescending(i => i.PublishedAt).Take(40)
            .Select(i => new { i.Id, i.FeedId, i.Title, i.PublishedAt, i.EnclosureUrl, i.EnclosureType, i.Duration }).ToList();
        var rows = items.Where(i => feeds.ContainsKey(i.FeedId)).Select(i =>
        {
            var f = feeds[i.FeedId];
            bool audio = new FeedItem { EnclosureUrl = i.EnclosureUrl, EnclosureType = i.EnclosureType }.IsAudio;
            return new FeedRow(i.Id, i.FeedId, string.IsNullOrWhiteSpace(i.Title) ? "Untitled" : i.Title, f.Title, f.Color, i.PublishedAt, audio, i.Duration);
        }).ToList();
        return new FeedsData(rows, db.FeedItems.Count(i => !i.IsRead), feeds.Count);
    }

    public override void Update(DashboardData data)
    {
        Items.Clear();
        var d = data.Get<FeedsData>(Key);
        HasFeeds = d is { Feeds: > 0 };
        foreach (var r in d?.Rows.Take(Capacity) ?? []) Items.Add(r);
        Summary = d == null || d.Feeds == 0 ? "" : d.Unread switch { 0 => "All read — nothing new", 1 => "1 unread", var n => $"{n} unread" };
        IsEmpty = Items.Count == 0;
    }

    [RelayCommand]
    private void Open(FeedRow? row)
    {
        if (row != null) Owner.Navigator.NavigateTo("Feeds", new ItemRef(row.FeedId, row.Id));
    }

    /// <summary>Plays an episode in the app's podcast player (the whole row is read first: the player saves where you got to).</summary>
    [RelayCommand]
    private async Task Play(FeedRow? row)
    {
        if (row == null || DashboardViewModel.Service<PodcastService>() is not { } player) return;
        if (await Owner.Store.FindAsync<FeedItem>(row.Id) is not { } item) return;
        item.FeedTitle = row.FeedTitle;
        item.FeedColor = row.FeedColor;
        player.Play(item);
    }

    [RelayCommand] private void Add() => Owner.Navigator.NavigateTo("Feeds", "add");
}

// ----- Flashcards -----

public sealed record DeckRow(int Id, string Name, string Color, int Due, int New)
{
    public bool CanStudy => Due + New > 0;
    public string CountText => !CanStudy ? "Nothing due" : string.Join(" · ", new[] { Due > 0 ? $"{Due} due" : "", New > 0 ? $"{New} new" : "" }.Where(s => s.Length > 0));
}

public sealed record CardsData(List<DeckRow> Decks, int ReviewedToday, int Streak);

/// <summary>Flashcards due today, deck by deck, each with a Study button; today's reviews and the streak.</summary>
public sealed partial class FlashcardsWidget : WidgetViewModel
{
    public FlashcardsWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "flashcards";
    public override string Title => "Flashcards";
    public override string Glyph => Glyphs.Education;
    public override string ActionText => "Decks";
    public override string ActionPage => "Flashcards";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 4;

    public ObservableCollection<DeckRow> Items { get; } = [];
    [ObservableProperty] private string _headText = "";
    [ObservableProperty] private string _caption = "";
    [ObservableProperty] private bool _hasDue;

    public override object? Load(AppDbContext db, DashboardData data)
    {
        var decks = db.Decks.OrderBy(d => d.SortOrder).Select(d => new { d.Id, d.Name, d.Color, d.NewPerDay }).ToList();
        if (decks.Count == 0) return new CardsData([], 0, 0);
        var now = DateTime.Now;
        var today = DateTime.Today;
        var cards = db.Flashcards.Where(c => !c.IsSuspended).Select(c => new { c.DeckId, c.State, c.DueAt }).ToList();
        // New cards: the same daily allowance as the Flashcards tab (new cards studied today count against it).
        int newToday = db.ReviewLogs.Where(r => r.ReviewedAt >= today && r.WasNew).Select(r => r.CardId).Distinct().Count();
        var rows = decks.Select(d =>
        {
            var mine = cards.Where(c => c.DeckId == d.Id).ToList();
            int due = mine.Count(c => c.State != CardState.New && (c.DueAt ?? DateTime.MinValue) <= now);
            int fresh = Math.Min(mine.Count(c => c.State == CardState.New), Math.Max(0, d.NewPerDay - newToday));
            return new DeckRow(d.Id, d.Name, d.Color, due, fresh);
        }).ToList();
        int reviewed = db.ReviewLogs.Count(r => r.ReviewedAt >= today);
        var days = db.ReviewLogs.Where(r => r.ReviewedAt >= today.AddDays(-400)).Select(r => r.ReviewedAt).ToList().Select(t => t.Date).ToHashSet();
        return new CardsData(rows, reviewed, Streak(days, today));
    }

    /// <summary>Days in a row with reviews, up to today (or yesterday, when today has none yet).</summary>
    public static int Streak(HashSet<DateTime> days, DateTime today)
    {
        var d = days.Contains(today) ? today : today.AddDays(-1);
        int n = 0;
        while (days.Contains(d)) { n++; d = d.AddDays(-1); }
        return n;
    }

    public override void Update(DashboardData data)
    {
        Items.Clear();
        var d = data.Get<CardsData>(Key);
        if (d == null || d.Decks.Count == 0)
        {
            HeadText = Caption = "";
            HasDue = false;
            IsEmpty = true;
            return;
        }
        foreach (var r in d.Decks.OrderByDescending(r => r.Due).ThenByDescending(r => r.New).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).Take(Capacity)) Items.Add(r);
        int due = d.Decks.Sum(r => r.Due), fresh = d.Decks.Sum(r => r.New);
        HasDue = due + fresh > 0;
        HeadText = due > 0 ? (due == 1 ? "1 card to review" : $"{due} cards to review") : fresh > 0 ? $"{fresh} new card{(fresh == 1 ? "" : "s")} to learn" : "All reviewed for today";
        var parts = new List<string>();
        if (due > 0 && fresh > 0) parts.Add($"+ {fresh} new");
        parts.Add(d.ReviewedToday == 0 ? "none reviewed today" : $"{d.ReviewedToday} reviewed today");
        if (d.Streak > 1) parts.Add($"{d.Streak}-day streak");
        Caption = string.Join(" · ", parts);
        IsEmpty = false;
    }

    [RelayCommand]
    private void Study(DeckRow? row)
    {
        if (row != null) Owner.Navigator.NavigateTo("Flashcards", new FlashcardsStudy(row.Id));
    }

    [RelayCommand]
    private void Open(DeckRow? row)
    {
        if (row != null) Owner.Navigator.NavigateTo("Flashcards", new ItemRef(row.Id, 0));
    }
}

// ----- Photos -----

public sealed record PhotoPick(int Id, DateTime TakenAt, string Caption, bool OnThisDay, byte[]? Data);

/// <summary>
/// On this day: a photo taken on today's date in an earlier year — or, when there's none, a photo of the day from your
/// favourites (or all of them). The same one all day unless you ask for another.
/// </summary>
public sealed partial class PhotoWidget : WidgetViewModel
{
    private int _offset;
    private int _shownId;

    public PhotoWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "photo";
    public override string Title => _onThisDay ? "On this day" : "Photo of the day";
    public override string Glyph => Glyphs.Photo;
    public override string ActionText => "Photos";
    public override string ActionPage => "Photos";
    public override bool HasOwnData => true;

    private bool _onThisDay;
    [ObservableProperty] private BitmapSource? _image;
    [ObservableProperty] private string _whenText = "";
    [ObservableProperty] private string _caption = "";

    public bool HasCaption => Caption.Length > 0;
    partial void OnCaptionChanged(string value) => OnPropertyChanged(nameof(HasCaption));

    public override object? Load(AppDbContext db, DashboardData data)
    {
        var today = DateTime.Today;
        var onDay = db.Photos.Where(p => p.TakenAt.Month == today.Month && p.TakenAt.Day == today.Day && p.TakenAt.Year < today.Year && !p.IsScreenshot)
            .OrderByDescending(p => p.TakenAt).Select(p => p.Id).ToList();
        var pool = onDay;
        if (pool.Count == 0) pool = db.Photos.Where(p => p.IsFavorite && !p.IsScreenshot).OrderBy(p => p.Id).Select(p => p.Id).ToList();
        if (pool.Count == 0) pool = db.Photos.Where(p => !p.IsScreenshot).OrderBy(p => p.Id).Select(p => p.Id).Take(5000).ToList();
        if (pool.Count == 0) return null;
        int id = pool[(today.DayOfYear * 31 + _offset) % pool.Count];
        // The picture itself only when it changed (it's the largest thing read here).
        var p = db.Photos.Where(x => x.Id == id).Select(x => new { x.Id, x.TakenAt, x.Caption }).First();
        var bytes = id == _shownId && Image != null ? null : db.Photos.Where(x => x.Id == id).Select(x => x.Data ?? x.Thumb).First();
        return new PhotoPick(p.Id, p.TakenAt, p.Caption, onDay.Count > 0, bytes);
    }

    public override async Task<object?> LoadAsync(DashboardData data)
    {
        if (data.Get<PhotoPick>(Key) is not { } pick) return null;
        if (pick.Data is not { } bytes) return new PhotoShown(pick, null); // the one already on screen
        // Decoded at a sensible size away from the UI thread (a 2048 px photo would be wasted on a widget).
        var image = await Task.Run(() => ImageService.ToBitmap(bytes, 1400));
        return new PhotoShown(pick with { Data = null }, image);
    }

    private sealed record PhotoShown(PhotoPick Pick, BitmapSource? Image);

    public override void Update(DashboardData data)
    {
        if (data.Get<PhotoShown>(Key) is not { } shown)
        {
            Image = null;
            _shownId = 0;
            WhenText = Caption = "";
            IsEmpty = true;
            return;
        }
        var pick = shown.Pick;
        if (shown.Image != null || pick.Id != _shownId) Image = shown.Image;
        _shownId = pick.Id;
        int years = DateTime.Today.Year - pick.TakenAt.Year;
        WhenText = pick.OnThisDay ? (years == 1 ? "A year ago today" : $"{years} years ago today") + $" · {pick.TakenAt:yyyy}" : Format.Date(pick.TakenAt);
        Caption = pick.Caption.Trim();
        if (_onThisDay != pick.OnThisDay)
        {
            _onThisDay = pick.OnThisDay;
            OnPropertyChanged(nameof(Title));
        }
        IsEmpty = Image == null;
    }

    [RelayCommand]
    private async Task Another()
    {
        _offset++;
        await Owner.RefreshWidgetAsync(this);
    }

    [RelayCommand]
    private void Open()
    {
        if (_shownId != 0) Owner.Navigator.NavigateTo("Photos", _shownId);
    }

    [RelayCommand] private void Import() => Owner.Navigator.NavigateTo("Photos", "import");
}

// ----- Bookmarks -----

public sealed record BookmarkTile(int Id, string Url, string Title, byte[]? Icon, string Color)
{
    public string Domain => Uri.TryCreate(Url, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : Url;
    public string Name => string.IsNullOrWhiteSpace(Title) ? Domain : Title;
}

public sealed record BookmarksData(List<BookmarkTile> Tiles, int ReadLater, int Total);

/// <summary>Your starred bookmarks one click away (filled up with the ones you open most), and what's waiting to be read.</summary>
public sealed partial class BookmarksWidget : WidgetViewModel
{
    public BookmarksWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "bookmarks";
    public override string Title => "Bookmarks";
    public override string Glyph => Glyphs.Bookmark;
    public override string ActionText => "All";
    public override string ActionPage => "Bookmarks";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 8;

    public ObservableCollection<BookmarkTile> Items { get; } = [];
    [ObservableProperty] private string _readLaterText = "";

    public bool HasReadLater => ReadLaterText.Length > 0;
    partial void OnReadLaterTextChanged(string value) => OnPropertyChanged(nameof(HasReadLater));

    public override object? Load(AppDbContext db, DashboardData data)
    {
        var tiles = db.Bookmarks.Where(b => b.IsFavorite).OrderBy(b => b.SortOrder).Take(40)
            .Select(b => new BookmarkTile(b.Id, b.Url, b.Title, b.Icon, b.Color)).ToList();
        if (tiles.Count < 8)
            tiles.AddRange(db.Bookmarks.Where(b => !b.IsFavorite && b.Visits > 0).OrderByDescending(b => b.Visits).ThenByDescending(b => b.LastVisitedAt).Take(8 - tiles.Count)
                .Select(b => new BookmarkTile(b.Id, b.Url, b.Title, b.Icon, b.Color)).ToList());
        return new BookmarksData(tiles, db.Bookmarks.Count(b => b.IsReadLater), db.Bookmarks.Count());
    }

    public override void Update(DashboardData data)
    {
        Items.Clear();
        var d = data.Get<BookmarksData>(Key);
        foreach (var t in d?.Tiles.Take(Capacity) ?? []) Items.Add(t);
        ReadLaterText = d is { ReadLater: > 0 } ? (d.ReadLater == 1 ? "1 to read later" : $"{d.ReadLater} to read later") : "";
        IsEmpty = Items.Count == 0;
    }

    /// <summary>Opens the link in your browser and counts the visit (like opening it in Bookmarks).</summary>
    [RelayCommand]
    private async Task Open(BookmarkTile? tile)
    {
        if (tile == null) return;
        UiCommands.OpenUrl.Execute(tile.Url);
        await Owner.Navigator.ForgetPageAsync("Bookmarks");
        var id = tile.Id;
        var now = DateTime.Now;
        await Owner.Store.RunAsync(db => db.Bookmarks.Where(b => b.Id == id)
            .ExecuteUpdate(s => s.SetProperty(b => b.Visits, b => b.Visits + 1).SetProperty(b => b.LastVisitedAt, now).SetProperty(b => b.IsReadLater, false)));
    }

    [RelayCommand] private void Add() => Owner.Navigator.NavigateTo("Bookmarks", "add");
}

// ----- Recipes -----

public sealed record RecipePick(int Id, string Title, byte[]? Thumb, string Color, string TimeText, string Subtitle, string CookedText, double Rating, bool IsFavorite)
{
    public bool HasTime => TimeText.Length > 0;
    public bool HasSubtitle => Subtitle.Length > 0;
    public bool HasRating => Rating > 0;
    public string RatingText => Rating.ToString("0.#", CultureInfo.CurrentCulture);
}

/// <summary>
/// What to cook: a suggestion from the Recipe book — favourites and well-rated ones first, nothing you made in the last two
/// weeks. A new one each day, or whenever you ask.
/// </summary>
public sealed partial class RecipeWidget : WidgetViewModel
{
    private int _offset;

    public RecipeWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "recipe";
    public override string Title => "What to cook";
    public override string Glyph => Glyphs.Food;
    public override string ActionText => "Recipe book";
    public override string ActionPage => "Recipes";
    public override bool HasOwnData => true;

    [ObservableProperty] private RecipePick? _pick;

    public override object? Load(AppDbContext db, DashboardData data)
    {
        var all = db.Recipes.Select(r => new { r.Id, r.IsFavorite, r.Rating, r.LastCookedAt, r.CookedCount }).ToList();
        if (all.Count == 0) return null;
        var recent = DateTime.Today.AddDays(-14);
        var pool = all.Where(r => r.LastCookedAt == null || r.LastCookedAt < recent).ToList();
        if (pool.Count == 0) pool = all;
        // The best third (at least five) take turns: favourites and good ratings first, then the ones not made for longest.
        var ranked = pool.OrderByDescending(r => (r.IsFavorite ? 2 : 0) + r.Rating / 2.5).ThenBy(r => r.LastCookedAt ?? DateTime.MinValue).ThenBy(r => r.Id).ToList();
        var top = ranked.Take(Math.Max(5, ranked.Count / 3)).ToList();
        int id = top[(DateTime.Today.DayOfYear + _offset) % top.Count].Id;
        var r = db.Recipes.Where(x => x.Id == id).Select(x => new
        {
            x.Id, x.Title, x.Thumb, x.Color, x.PrepMinutes, x.CookMinutes, x.Course, x.Cuisine, x.CookedCount, x.LastCookedAt, x.Rating, x.IsFavorite
        }).First();
        int minutes = r.PrepMinutes + r.CookMinutes;
        var subtitle = string.Join(" · ", new[] { r.Course, r.Cuisine }.Where(s => !string.IsNullOrWhiteSpace(s)));
        var cooked = r.CookedCount switch
        {
            0 => "Not made yet",
            1 => "Made once",
            var n => $"Made {n} times"
        } + (r.LastCookedAt is { } last ? $" · last {Format.Relative(last)}" : "");
        return new RecipePick(r.Id, string.IsNullOrWhiteSpace(r.Title) ? "Untitled recipe" : r.Title, r.Thumb, r.Color,
            minutes > 0 ? RecipeMath.Minutes(minutes) : "", subtitle, cooked, r.Rating, r.IsFavorite);
    }

    public override void Update(DashboardData data)
    {
        Pick = data.Get<RecipePick>(Key);
        IsEmpty = Pick == null;
    }

    [RelayCommand]
    private async Task Another()
    {
        _offset++;
        await Owner.RefreshWidgetAsync(this);
    }

    [RelayCommand]
    private void Open()
    {
        if (Pick != null) Owner.Navigator.NavigateTo("Recipes", Pick.Id);
    }

    [RelayCommand] private void Add() => Owner.Navigator.NavigateTo("Recipes", "new");
}

// ----- Snippets -----

public sealed record SnippetRow(int Id, string Title, string Body, SnippetKind Kind, bool IsFavorite)
{
    public string Glyph => Snippet.Glyph(Kind);
    public string Name => string.IsNullOrWhiteSpace(Title) ? "Untitled" : Title;
    public bool HasBlanks => SnippetVariable.Parse(Body).Count > 0;

    public string Preview
    {
        get
        {
            var line = Body.Replace("\r", "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
            return line.Length > 90 ? line[..90] + "…" : line;
        }
    }
}

/// <summary>Snippets &amp; prompts you use most (starred first), each with Copy.</summary>
public sealed partial class SnippetsWidget : WidgetViewModel
{
    public SnippetsWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "snippets";
    public override string Title => "Snippets";
    public override string Glyph => Glyphs.Braces;
    public override string ActionText => "All";
    public override string ActionPage => "Snippets";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 5;

    public ObservableCollection<SnippetRow> Items { get; } = [];

    public override object? Load(AppDbContext db, DashboardData data) =>
        db.Snippets.OrderByDescending(s => s.IsFavorite).ThenByDescending(s => s.UseCount).ThenByDescending(s => s.LastUsedAt).Take(30)
            .Select(s => new SnippetRow(s.Id, s.Title, s.Body, s.Kind, s.IsFavorite)).ToList();

    public override void Update(DashboardData data)
    {
        Items.Clear();
        foreach (var s in data.Get<List<SnippetRow>>(Key)?.Take(Capacity) ?? []) Items.Add(s);
        IsEmpty = Items.Count == 0;
    }

    /// <summary>Copies it with its blanks' defaults filled in (like the card's Copy in Snippets) and counts the use.</summary>
    [RelayCommand]
    private async Task Copy(SnippetRow? row)
    {
        if (row == null) return;
        var text = SnippetVariable.Fill(row.Body, SnippetVariable.Parse(row.Body));
        SecureClipboard.Copy(text, sensitive: false, row.HasBlanks ? "Copied, with the blanks' defaults" : "Copied");
        await Owner.Navigator.ForgetPageAsync("Snippets");
        var id = row.Id;
        var now = DateTime.Now;
        await Owner.Store.RunAsync(db => db.Snippets.Where(s => s.Id == id)
            .ExecuteUpdate(u => u.SetProperty(s => s.UseCount, s => s.UseCount + 1).SetProperty(s => s.LastUsedAt, now)));
    }

    [RelayCommand]
    private void Open(SnippetRow? row)
    {
        if (row != null) Owner.Navigator.NavigateTo("Snippets", row.Id);
    }

    [RelayCommand] private void Add() => Owner.Navigator.NavigateTo("Snippets", "new");
}

// ----- Bucket list -----

/// <summary>The Bucket list: how much of it is done, and what you're on now or planned next.</summary>
public sealed partial class BucketWidget : WidgetViewModel
{
    public BucketWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "bucket";
    public override string Title => "Bucket list";
    public override string Glyph => Glyphs.FlagFilled;
    public override string ActionText => "All";
    public override string ActionPage => "Bucket";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 4;

    public ObservableCollection<BucketItem> Items { get; } = [];
    [ObservableProperty] private double _doneFraction;
    [ObservableProperty] private string _doneText = "";
    [ObservableProperty] private string _caption = "";

    public override object? Load(AppDbContext db, DashboardData data) =>
        db.BucketItems.Select(b => new BucketItem
        {
            Id = b.Id, Title = b.Title, Emoji = b.Emoji, Color = b.Color, Status = b.Status, TargetDate = b.TargetDate, TargetYear = b.TargetYear, DoneAt = b.DoneAt,
            Category = b.Category, Place = b.Place, SortOrder = b.SortOrder
        }).ToList();

    public override void Update(DashboardData data)
    {
        Items.Clear();
        var all = data.Get<List<BucketItem>>(Key) ?? [];
        if (all.Count == 0)
        {
            DoneFraction = 0;
            DoneText = Caption = "";
            IsEmpty = true;
            return;
        }
        int done = all.Count(b => b.IsDone);
        DoneFraction = (double)done / all.Count;
        DoneText = $"{done} of {all.Count}";
        int thisYear = all.Count(b => b.IsDone && b.DoneAt?.Year == DateTime.Today.Year);
        int doing = all.Count(b => b.Status == BucketStatus.Doing);
        Caption = string.Join(" · ", new[] { "done", thisYear > 0 ? $"{thisYear} this year" : "", doing > 0 ? $"{doing} on the go" : "" }.Where(s => s.Length > 0));
        // What you're on now first, then the nearest plans, then dreams.
        foreach (var b in all.Where(b => !b.IsDone)
                     .OrderBy(b => b.Status switch { BucketStatus.Doing => 0, BucketStatus.Planned => 1, _ => 2 })
                     .ThenBy(b => b.TargetDate ?? (b.TargetYear > 0 ? new DateTime(b.TargetYear, 12, 31) : DateTime.MaxValue))
                     .ThenBy(b => b.SortOrder).Take(Capacity))
            Items.Add(b);
        IsEmpty = false;
    }

    [RelayCommand]
    private void Open(BucketItem? item)
    {
        if (item != null) Owner.Navigator.NavigateTo("Bucket", item.Id);
    }

    [RelayCommand] private void Add() => Owner.Navigator.NavigateTo("Bucket", "new");
}

// ----- GitHub -----

/// <summary>A repository on the dashboard, with its newest release.</summary>
public sealed record GitHubRepoLine(GitHubRepo Repo, GitHubRelease? Latest, bool IsPinned)
{
    public string Name => Repo.Name;
    public string FullName => Repo.FullName;
    public string Description => Repo.Description;
    public bool HasDescription => Repo.Description.Length > 0;
    public bool IsPrivate => Repo.Private;
    public string Language => Repo.Language;
    public bool HasLanguage => Repo.Language.Length > 0;
    public string LanguageColor => GitHubViewModel.LanguageColor(Repo.Language);
    public bool HasStars => Repo.Stars > 0;
    public string StarsText => Repo.Stars.ToString("#,0", CultureInfo.CurrentCulture);
    public bool HasRelease => Latest != null;
    public string ReleaseTag => Latest?.Tag ?? "";
    public string PushedText => Repo.PushedAt is { } p ? "pushed " + Format.Relative(p) : "";
}

/// <summary>A release on the dashboard.</summary>
public sealed record GitHubReleaseLine(string RepoName, string RepoUrl, GitHubRelease Release)
{
    public string Tag => Release.Tag;
    /// <summary>Its name, when it says more than the tag.</summary>
    public string TitlePart => Release.Name.Length > 0 && Release.Name != Release.Tag ? "  " + Release.Name : "";
    public string Url => Release.HtmlUrl.Length > 0 ? Release.HtmlUrl : RepoUrl + "/releases";

    public string Detail => string.Join(" · ", new[]
    {
        RepoName,
        Release.PublishedAt is { } p ? Format.Relative(p) : "",
        Release.Downloads > 0 ? $"{Release.Downloads:#,0} download{(Release.Downloads == 1 ? "" : "s")}" : "",
        Release.Prerelease ? "pre-release" : ""
    }.Where(s => s.Length > 0));
}

/// <summary>
/// GitHub (1.5.1 — asked for once the account was connected: "list of repos and releases and option to open the links"): your
/// repositories, the last pushed first with their newest release, and the latest releases across them. Each opens on GitHub
/// in a click; a repository's name opens it in the GitHub tab.
/// </summary>
public sealed partial class GitHubWidget : WidgetViewModel
{
    private readonly GitHubService? _github;

    public GitHubWidget(DashboardViewModel owner) : base(owner)
    {
        _github = DashboardViewModel.Service<GitHubService>();
        if (_github != null) _github.Changed += OnGitHubChanged;
    }

    public override string Key => "github";
    public override string Title => "GitHub";
    public override string Glyph => Glyphs.Code;
    public override string ActionText => "Open";
    public override string ActionPage => "GitHub";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 5;

    /// <summary>Releases listed: a few, all the recent ones once the widget has a height of its own.</summary>
    private int ReleaseCapacity => IsFixedHeight ? 24 : 4;

    public ObservableCollection<GitHubRepoLine> Repos { get; } = [];
    public ObservableCollection<GitHubReleaseLine> Releases { get; } = [];
    [ObservableProperty] private bool _isConnected;
    [ObservableProperty] private byte[]? _avatar;
    [ObservableProperty] private string _login = "";
    [ObservableProperty] private string _profileTip = "Your profile on GitHub";
    [ObservableProperty] private string _caption = "";
    [ObservableProperty] private string _warningText = "";
    [ObservableProperty] private bool _isChecking;

    public bool HasReleases => Releases.Count > 0;
    public bool HasWarning => WarningText.Length > 0;
    partial void OnWarningTextChanged(string value) => OnPropertyChanged(nameof(HasWarning));

    public override async Task<object?> LoadAsync(DashboardData data)
    {
        if (_github == null) return null;
        await _github.LoadAsync();
        return _github;
    }

    public override void Update(DashboardData data)
    {
        Repos.Clear();
        Releases.Clear();
        var github = data.Get<GitHubService>(Key);
        IsConnected = github?.Accounts.Count > 0;
        if (github == null || !IsConnected)
        {
            WarningText = Caption = "";
            OnPropertyChanged(nameof(HasReleases));
            IsEmpty = true;
            return;
        }
        // 2.0.0: every account's repositories together (one that two accounts see counts once)
        var accounts = github.Accounts;
        var a = github.Account;
        var items = github.AllRepos();
        Login = accounts.Count == 1 ? a.Login : string.Join(" · ", accounts.Select(x => x.Login));
        ProfileTip = accounts.Count == 1 ? "Your profile on GitHub" : "Your accounts, in the GitHub tab";
        Avatar = github.SnapshotOf(a).Profile?.Avatar;
        var own = items.Where(i => !i.Repo.Fork).ToList();
        var shown = own.Count > 0 ? own : items;
        int stars = items.Sum(i => i.Repo.Stars);
        var checkedAt = accounts.Select(x => github.SnapshotOf(x).FetchedAt).OfType<DateTime>().ToList();
        Caption = string.Join(" · ", new[]
        {
            accounts.Count > 1 ? $"{accounts.Count} accounts" : "", shown.Count == 1 ? "1 repository" : $"{shown.Count:#,0} repositories", stars == 1 ? "1 star" : $"{stars:#,0} stars",
            checkedAt.Count > 0 ? "checked " + Format.Relative(checkedAt.Min()) : "not checked yet"
        }.Where(x => x.Length > 0));
        static bool Pinned((GitHubRepo Repo, GitHubAccount Account) i) => i.Account.Pinned.Contains(i.Repo.FullName, StringComparer.OrdinalIgnoreCase);
        List<GitHubRelease> ReleasesOf((GitHubRepo Repo, GitHubAccount Account) i) => GitHubService.ReleasesOf(github.SnapshotOf(i.Account), i.Repo.FullName);
        foreach (var i in shown.OrderByDescending(Pinned).ThenByDescending(i => i.Repo.PushedAt ?? DateTime.MinValue).Take(Capacity))
            Repos.Add(new GitHubRepoLine(i.Repo, ReleasesOf(i).FirstOrDefault(), Pinned(i)));
        foreach (var line in shown.SelectMany(i => ReleasesOf(i).Take(4).Select(rel => new GitHubReleaseLine(i.Repo.Name, i.Repo.HtmlUrl, rel)))
                     .OrderByDescending(l => l.Release.PublishedAt ?? DateTime.MinValue).Take(ReleaseCapacity))
            Releases.Add(line);
        OnPropertyChanged(nameof(HasReleases));
        // A repository whose latest Actions run failed.
        int failed = items.Count(i => github.SnapshotOf(i.Account).Details.TryGetValue(i.Repo.FullName, out var d) && d.Runs.OrderByDescending(r => r.At).FirstOrDefault() is { Failed: true });
        var errors = accounts.Where(x => github.SnapshotOf(x).LastError.Length > 0).ToList();
        WarningText = errors.Count > 0 ? string.Join(" · ", errors.Select(x => (accounts.Count > 1 ? "@" + x.Login + ": " : "") + github.SnapshotOf(x).LastError))
            : failed switch { 0 => "", 1 => "1 repository's last Actions run failed", _ => $"{failed} repositories' last Actions runs failed" };
        IsEmpty = false;
    }

    /// <summary>A check started or finished (on its timer, or in the GitHub tab): the spinner, then what it found.</summary>
    private void OnGitHubChanged()
    {
        System.Windows.Application.Current?.Dispatcher.InvokeAsync(() =>
        {
            IsChecking = _github?.IsBusy == true;
            if (!IsChecking && Owner.Widgets.Contains(this)) _ = Owner.RefreshWidgetAsync(this);
        });
    }

    public override void Detach()
    {
        if (_github != null) _github.Changed -= OnGitHubChanged;
    }

    [RelayCommand]
    private void OpenRepo(GitHubRepoLine? line)
    {
        if (line != null) Owner.Navigator.NavigateTo("GitHub", line.FullName);
    }

    [RelayCommand]
    private void OpenOnGitHub(GitHubRepoLine? line)
    {
        if (line is { Repo.HtmlUrl.Length: > 0 }) UiCommands.OpenUrl.Execute(line.Repo.HtmlUrl);
    }

    [RelayCommand]
    private void OpenRelease(GitHubReleaseLine? line)
    {
        if (line != null) UiCommands.OpenUrl.Execute(line.Url);
    }

    [RelayCommand]
    private void OpenProfile()
    {
        if (_github == null) return;
        // 2.0.0: several accounts — the GitHub tab, with all of them
        if (_github.Accounts.Count > 1)
        {
            Owner.Navigator.NavigateTo("GitHub");
            return;
        }
        var url = _github.Snapshot.Profile?.HtmlUrl is { Length: > 0 } u ? u : "https://github.com/" + Uri.EscapeDataString(_github.Account.Login);
        UiCommands.OpenUrl.Execute(url);
    }

    /// <summary>Checks GitHub now (the same as Refresh in the GitHub tab).</summary>
    [RelayCommand]
    private async Task Check()
    {
        if (_github == null || _github.IsBusy) return;
        if (DashboardViewModel.Service<WebService>() is { IsAvailable: false })
        {
            Owner.Toasts.Info("You're offline (or online features are off in Settings)");
            return;
        }
        IsChecking = true;
        try { await _github.CheckAsync(quiet: true); }
        finally { IsChecking = false; }
        await Owner.RefreshWidgetAsync(this);
    }

    [RelayCommand] private void Connect() => Owner.Navigator.NavigateTo("GitHub", "connect");
}

// ----- Spin & Go -----

/// <summary>A Spin &amp; Go bankroll on the dashboard.</summary>
public sealed record BankrollCard(int Id, string Name, string BalanceText, string BuyInsText, string TodayText, int TodayTone, string MonthText, int MonthTone,
    double? GoalProgress, string GoalText, IReadOnlyList<double> Trend)
{
    public bool HasGoal => GoalProgress != null;
    public bool HasTrend => Trend.Count > 1;
    public bool TodayUp => TodayTone > 0;
    public bool TodayDown => TodayTone < 0;
    public bool MonthUp => MonthTone > 0;
    public bool MonthDown => MonthTone < 0;
}

/// <summary>Spin &amp; Go: each open bankroll's balance (in buy-ins), today and this month, the goal, and the balance line.</summary>
public sealed partial class SpinsWidget : WidgetViewModel
{
    private readonly GambleService? _gamble;
    /// <summary>
    /// What was worked out last: the whole poker history is read for it, so it's kept until Gamble's data changes, the day
    /// turns, or ten minutes have passed (the dashboard is opened often).
    /// </summary>
    private List<BankrollCard>? _cards;
    private DateTime _cardsAt;
    private bool _changed = true;

    public SpinsWidget(DashboardViewModel owner) : base(owner)
    {
        _gamble = DashboardViewModel.Service<GambleService>();
        if (_gamble != null) _gamble.Changed += OnGambleChanged;
    }

    private void OnGambleChanged() => _changed = true;

    public override void Detach()
    {
        if (_gamble != null) _gamble.Changed -= OnGambleChanged;
    }

    public override string Key => "spins";
    public override string Title => "Spin & Go";
    public override string Glyph => Glyphs.Dice;
    public override string ActionText => "Open";
    public override string ActionPage => "Gamble";
    public override object ActionParameter => new GambleTarget("Spins", View: "bankroll");
    public override bool HasOwnData => true;
    public override bool HidesWithTab => true;
    protected override int DefaultCapacity => 2;

    public ObservableCollection<BankrollCard> Items { get; } = [];

    public override async Task<object?> LoadAsync(DashboardData data)
    {
        if (_gamble is not { } gamble) return null;
        if (!_changed && _cards != null && _cardsAt.Date == DateTime.Today && DateTime.Now - _cardsAt < TimeSpan.FromMinutes(10)) return _cards;
        _changed = false; // a change while it's read marks it again
        var g = await gamble.LoadAsync();
        var open = g.OpenBankrolls.ToList();
        _cards = g.Bankrolls.Count == 0 ? [] : await Task.Run(() =>
        {
            var states = SpinBankrolls.All(g);
            var month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            var cards = new List<BankrollCard>();
            foreach (var b in open)
            {
                if (!states.TryGetValue(b.Id, out var s)) continue;
                var c = s.Currency;
                var thisMonth = SpinBankrolls.Months(s).FirstOrDefault(m => m.Month == month);
                var today = s.TodayGames == 0 ? "No games today" : $"Today {Amounts.Signed(s.TodayResult, c)} · {s.TodayGames} game{(s.TodayGames == 1 ? "" : "s")}";
                var monthText = thisMonth is { Games: > 0 } m ? $"{month:MMMM} {Amounts.Signed(m.Results, c)} · {m.Games:#,0} games" : $"No games in {month:MMMM} yet";
                var goal = b.Goal is > 0 and { } target ? $"Goal {Amounts.Exact(target, c)} · {s.GoalProgress * 100:0}%" : "";
                var name = string.IsNullOrWhiteSpace(b.Site) || b.Name.Contains(b.Site, StringComparison.OrdinalIgnoreCase) ? b.Name : $"{b.Name} · {b.Site}";
                cards.Add(new BankrollCard(b.Id, name, Amounts.Exact(s.Balance, c), s.Level > 0 ? $"{SpinBankrolls.BuyInsText(s.BuyIns)} at {Amounts.Exact(s.Level, c)}" : "",
                    today, Math.Sign(s.TodayResult), monthText, Math.Sign(thisMonth?.Results ?? 0), s.GoalProgress, goal,
                    s.Timeline.Skip(Math.Max(0, s.Timeline.Count - 150)).Select(p => (double)p.Balance).ToList()));
            }
            return cards;
        });
        _cardsAt = DateTime.Now;
        return _cards;
    }

    public override void Update(DashboardData data)
    {
        Items.Clear();
        foreach (var c in data.Get<List<BankrollCard>>(Key)?.Take(Capacity) ?? []) Items.Add(c);
        IsEmpty = Items.Count == 0;
    }

    [RelayCommand]
    private void Open(BankrollCard? card)
    {
        if (card != null) Owner.Navigator.NavigateTo("Gamble", new GambleTarget("Spins", View: "bankroll", BankrollId: card.Id));
    }

    [RelayCommand] private void Pull() => Owner.Navigator.NavigateTo("Gamble", "spins-pull");
    [RelayCommand] private void Start() => Owner.Navigator.NavigateTo("Gamble", new GambleTarget("Spins"));
}

// ----- Invoices -----

/// <summary>An invoice in the File vault not paid yet.</summary>
public sealed record InvoiceRow(int FileId, string Who, string Name, decimal? Amount, string Currency, DateTime? DueOn, DateTime? IssuedOn)
{
    public string AmountText => Amount is { } a ? Amounts.Exact(a, Currency) : "";
    public bool IsOverdue => DueOn is { } d && d.Date < DateTime.Today;
    public bool IsSoon => DueOn is { } d && !IsOverdue && (d.Date - DateTime.Today).Days <= 7;

    public string WhenText
    {
        get
        {
            if (DueOn is not { } due) return IssuedOn is { } issued ? $"Issued {Format.Date(issued)}" : "No due date";
            int days = (due.Date - DateTime.Today).Days;
            return days switch
            {
                < -1 => $"{-days} days overdue",
                -1 => "1 day overdue",
                0 => "Due today",
                1 => "Due tomorrow",
                _ => "Due " + Format.FriendlyDay(due)
            };
        }
    }
}

public sealed record InvoicesData(List<InvoiceRow> Rows, bool HasSections);

/// <summary>Invoices to pay: the File vault's invoice sections, what's still open — overdue first — and how much in all.</summary>
public sealed partial class InvoicesWidget : WidgetViewModel
{
    public InvoicesWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "invoices";
    public override string Title => "Invoices to pay";
    public override string Glyph => Glyphs.Slip;
    public override string ActionText => "File vault";
    public override string ActionPage => "Files";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 5;

    public ObservableCollection<InvoiceRow> Items { get; } = [];
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private bool _hasSections;

    public override object? Load(AppDbContext db, DashboardData data)
    {
        var sections = db.VaultSections.Where(s => s.IsInvoices).Select(s => s.Name).ToList().Select(n => n.Trim()).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        if (sections.Count == 0) return new InvoicesData([], false);
        var rows = new List<InvoiceRow>();
        // Their details are encrypted, so they're read and checked here.
        foreach (var f in db.VaultFiles.Where(f => f.TrashedAt == null).Select(f => new { f.Id, f.Name, f.FileName, f.Folder, f.InvoiceJson }).ToList())
        {
            if (f.InvoiceJson.Length == 0 || !sections.Contains(f.Folder.Trim())) continue;
            var inv = VaultInvoice.Parse(f.InvoiceJson);
            if (inv.IsPaid || inv.IsBlank) continue;
            rows.Add(new InvoiceRow(f.Id, inv.Issuer.Length > 0 ? inv.Issuer : f.Folder.Trim(), string.IsNullOrWhiteSpace(f.Name) ? f.FileName : f.Name, inv.Amount,
                inv.Currency, inv.DueOn, inv.IssuedOn));
        }
        return new InvoicesData(rows, true);
    }

    public override void Update(DashboardData data)
    {
        Items.Clear();
        var d = data.Get<InvoicesData>(Key);
        HasSections = d?.HasSections == true;
        var main = Owner.Settings.Current.Currency;
        var rows = (d?.Rows ?? []).Select(r => r.Currency.Length > 0 ? r : r with { Currency = main }).ToList();
        foreach (var r in rows.OrderByDescending(r => r.IsOverdue).ThenBy(r => r.DueOn ?? DateTime.MaxValue).ThenByDescending(r => r.IssuedOn).Take(Capacity)) Items.Add(r);
        if (rows.Count == 0) Summary = HasSections ? "Everything's paid" : "";
        else
        {
            var sums = rows.Where(r => r.Amount != null).GroupBy(r => r.Currency.ToUpperInvariant())
                .OrderByDescending(g => g.Key == main.ToUpperInvariant()).Select(g => Amounts.Exact(g.Sum(r => r.Amount!.Value), g.Key));
            int overdue = rows.Count(r => r.IsOverdue);
            Summary = string.Join(" · ", new[] { rows.Count == 1 ? "1 to pay" : $"{rows.Count} to pay", string.Join(" + ", sums), overdue > 0 ? $"{overdue} overdue" : "" }
                .Where(s => s.Length > 0));
        }
        IsEmpty = Items.Count == 0;
    }

    [RelayCommand]
    private void Open(InvoiceRow? row)
    {
        if (row != null) Owner.Navigator.NavigateTo("Files", new VaultTarget(row.FileId));
    }

    [RelayCommand] private void Setup() => Owner.Navigator.NavigateTo("Files");
}

// ----- Timers -----

public sealed record TimerPreset(int Minutes)
{
    public string Label => Minutes < 60 ? $"{Minutes} min" : Minutes % 60 == 0 ? $"{Minutes / 60} h" : $"{Minutes / 60} h {Minutes % 60}";
}

/// <summary>Timers from the Clock: start one in a click, see the running ones count down, pause or dismiss them.</summary>
public sealed partial class TimersWidget : WidgetViewModel
{
    public TimersWidget(DashboardViewModel owner) : base(owner)
    {
        Timers = DashboardViewModel.Service<TimerService>();
        if (Timers != null) Timers.Timers.CollectionChanged += OnTimersChanged;
    }

    private void OnTimersChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => Raise();

    /// <summary>The timers outlive the dashboard (they're the app's): let go of them when it goes.</summary>
    public override void Detach()
    {
        if (Timers != null) Timers.Timers.CollectionChanged -= OnTimersChanged;
    }

    public override string Key => "timers";
    public override string Title => "Timers";
    public override string Glyph => Glyphs.Timer;
    public override string ActionText => "Clock";
    public override string ActionPage => "Clock";

    public TimerService? Timers { get; }
    public IReadOnlyList<TimerPreset> Presets { get; } = [new(5), new(10), new(15), new(25), new(45), new(60)];
    public bool HasTimers => Timers?.Timers.Count > 0;

    private void Raise()
    {
        OnPropertyChanged(nameof(HasTimers));
        IsEmpty = !HasTimers;
    }

    public override void Update(DashboardData data) => Raise();

    [RelayCommand]
    private void Start(TimerPreset? preset)
    {
        if (preset == null || Timers == null) return;
        Timers.Start(preset.Minutes * 60);
        Owner.Toasts.Show($"Timer set for {preset.Label} — it rings at {Format.Time(DateTime.Now.AddMinutes(preset.Minutes))}", ToastKind.Success, durationMs: 2400);
    }

    /// <summary>A timer of any length: "7", "1:30" (an hour and a half), "90s".</summary>
    [RelayCommand]
    private async Task Custom()
    {
        if (Timers == null) return;
        var text = await Owner.Dialogs.PromptAsync("New timer", "How long? Minutes (7), hours and minutes (1:30) or seconds (90s).", "", "e.g. 20", "Start");
        if (ParseLength(text) is not { } seconds) { if (!string.IsNullOrWhiteSpace(text)) Owner.Toasts.Info("That's not a length Satchel understands"); return; }
        Timers.Start(seconds);
    }

    public static int? ParseLength(string? text)
    {
        var t = (text ?? "").Trim().ToLowerInvariant().Replace(" ", "");
        if (t.Length == 0) return null;
        if (t.EndsWith('s') && int.TryParse(t[..^1], out var s) && s > 0) return Math.Min(s, 24 * 3600);
        if (t.EndsWith('h') && double.TryParse(t[..^1].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var h) && h > 0) return (int)Math.Min(h * 3600, 24 * 3600);
        if (t.EndsWith("min")) t = t[..^3];
        else if (t.EndsWith('m')) t = t[..^1];
        if (t.Split(':') is [var hh, var mm] && int.TryParse(hh, out var hours) && int.TryParse(mm, out var minutes) && hours >= 0 && minutes is >= 0 and < 60 && hours + minutes > 0)
            return Math.Min(hours * 3600 + minutes * 60, 24 * 3600);
        if (double.TryParse(t.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var m) && m > 0) return (int)Math.Min(Math.Round(m * 60), 24 * 3600);
        return null;
    }
}

// ----- Boards -----

public sealed record BoardCard(int Id, string Name, bool IsCork, IReadOnlyList<MiniNote> Notes, IReadOnlyList<MiniLink> Links, DateTime EditedAt)
{
    public string CountText => (Notes.Count == 1 ? "1 note" : $"{Notes.Count} notes") + " · " + Format.Relative(EditedAt);
}

/// <summary>Your boards in miniature — every note where it sits, the strings between them — the one you changed last first.</summary>
public sealed partial class BoardsWidget : WidgetViewModel
{
    public BoardsWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "boards";
    public override string Title => "Boards";
    public override string Glyph => Glyphs.Tiles;
    public override string ActionText => "Board";
    public override string ActionPage => "Board";
    public override int DefaultSpan => 2;
    public override bool HasOwnData => true;

    public ObservableCollection<BoardCard> Items { get; } = [];

    /// <summary>Two boards a column, all of them once it has a height of its own.</summary>
    protected override int Capacity => IsFixedHeight ? 24 : Math.Max(2, Span * 2);

    public override object? Load(AppDbContext db, DashboardData data)
    {
        var boards = db.Boards.OrderBy(b => b.SortOrder).Select(b => new { b.Id, b.Name, b.Style, b.UpdatedAt }).ToList();
        if (boards.Count == 0) return new List<BoardCard>();
        // Only where the notes are, not what's on them.
        var notes = db.Stickies.Select(s => new { s.Id, s.BoardId, s.X, s.Y, s.Width, s.Height, s.Color, s.Kind, s.UpdatedAt }).ToList().ToLookup(s => s.BoardId);
        var links = db.BoardLinks.Select(l => new { l.BoardId, l.FromId, l.ToId, l.Color }).ToList().ToLookup(l => l.BoardId);
        return boards.Select(b =>
        {
            var mine = notes[b.Id].ToList();
            var edited = mine.Count == 0 ? b.UpdatedAt : new[] { b.UpdatedAt, mine.Max(n => n.UpdatedAt) }.Max();
            return new BoardCard(b.Id, string.IsNullOrWhiteSpace(b.Name) ? "Board" : b.Name, b.Style == "cork",
                mine.Select(n => new MiniNote(n.Id, n.X, n.Y, n.Width, n.Height, n.Color, n.Kind == StickyKind.Image)).ToList(),
                links[b.Id].Select(l => new MiniLink(l.FromId, l.ToId, l.Color)).ToList(), edited);
        }).OrderByDescending(c => c.EditedAt).ToList();
    }

    public override void Update(DashboardData data)
    {
        Items.Clear();
        foreach (var c in data.Get<List<BoardCard>>(Key)?.Take(Capacity) ?? []) Items.Add(c);
        IsEmpty = Items.Count == 0;
    }

    [RelayCommand]
    private void Open(BoardCard? card)
    {
        if (card != null) Owner.Navigator.NavigateTo("Board", card.Id);
    }
}

// ----- Year progress -----

/// <summary>How far through the year, the month, the week and the day you are — and the week number.</summary>
public sealed partial class YearWidget : WidgetViewModel
{
    private int _minute = -1;

    public YearWidget(DashboardViewModel owner) : base(owner) => Recalc(DateTime.Now);
    public override string Key => "year";
    public override string Title => "Year progress";
    public override string Glyph => Glyphs.CalendarWeek;

    [ObservableProperty] private string _percentText = "";
    [ObservableProperty] private string _yearText = "";
    [ObservableProperty] private string _caption = "";
    [ObservableProperty] private double _yearFraction;
    [ObservableProperty] private double _monthFraction;
    [ObservableProperty] private string _monthText = "";
    [ObservableProperty] private double _weekFraction;
    [ObservableProperty] private string _weekText = "";
    [ObservableProperty] private double _dayFraction;
    [ObservableProperty] private string _dayText = "";

    public override void Update(DashboardData data) => Recalc(DateTime.Now);

    public override void OnClock(DateTime now)
    {
        if (now.Minute != _minute) Recalc(now);
    }

    private void Recalc(DateTime now)
    {
        _minute = now.Minute;
        var culture = CultureInfo.CurrentCulture;
        var yearStart = new DateTime(now.Year, 1, 1);
        int daysInYear = DateTime.IsLeapYear(now.Year) ? 366 : 365;
        YearFraction = Math.Clamp((now - yearStart).TotalDays / daysInYear, 0, 1);
        PercentText = $"{Math.Floor(YearFraction * 100):0}%";
        YearText = $"of {now.Year}";
        int left = daysInYear - now.DayOfYear;
        Caption = $"Day {now.DayOfYear} of {daysInYear} · {(left == 0 ? "the last day" : left == 1 ? "1 day left" : $"{left} days left")} · week {ISOWeek.GetWeekOfYear(now)}";
        var monthStart = new DateTime(now.Year, now.Month, 1);
        int daysInMonth = DateTime.DaysInMonth(now.Year, now.Month);
        MonthFraction = Math.Clamp((now - monthStart).TotalDays / daysInMonth, 0, 1);
        MonthText = $"{now.ToString("MMMM", culture)} · day {now.Day} of {daysInMonth}";
        var weekStart = Format.StartOfWeek(now.Date);
        WeekFraction = Math.Clamp((now - weekStart).TotalDays / 7, 0, 1);
        WeekText = $"This week · {now.ToString("dddd", culture)}";
        DayFraction = now.TimeOfDay.TotalHours / 24;
        var rest = now.Date.AddDays(1) - now;
        DayText = $"Today · {Format.Hours((int)rest.TotalMinutes)} left";
    }
}

// ----- Storage & backup -----

public sealed record StorageInfo(long Database, int Backups, long BackupBytes, DateTime? Newest, string NewestKind, long Free, long Total, string DriveText, bool Removable);

/// <summary>Where your data stands: the last backup (and a button for one now), the database's size, the backups, the drive's room.</summary>
public sealed partial class BackupWidget : WidgetViewModel
{
    public BackupWidget(DashboardViewModel owner) : base(owner) { }
    public override string Key => "backup";
    public override string Title => "Storage & backup";
    public override string Glyph => Glyphs.Database;
    public override string ActionText => "Settings";
    public override string ActionPage => "Settings";
    public override object ActionParameter => "Data";
    public override bool HasOwnData => true;

    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private bool _isStale;
    [ObservableProperty] private string _autoText = "";
    [ObservableProperty] private string _driveText = "";
    [ObservableProperty] private double _driveUsed;
    [ObservableProperty] private bool _driveLow;
    [ObservableProperty] private string _sizesText = "";
    [ObservableProperty] private bool _isBusy;

    public override Task<object?> LoadAsync(DashboardData data) => Task.Run<object?>(() =>
    {
        var backups = DashboardViewModel.Service<BackupService>()?.ListBackups() ?? [];
        long db = BackupService.DatabaseSize();
        try { db += new FileInfo(AppPaths.DatabasePath + "-wal").Length; } catch { /* no write-ahead log right now */ }
        long free = 0, total = 0;
        string drive = "";
        bool removable = false;
        try
        {
            var root = Path.GetPathRoot(AppPaths.DataDirectory);
            if (!string.IsNullOrEmpty(root))
            {
                var info = new DriveInfo(root);
                free = info.AvailableFreeSpace;
                total = info.TotalSize;
                removable = info.DriveType == DriveType.Removable;
                drive = (removable ? "Flash drive " : info.DriveType == DriveType.Network ? "Network drive " : "Drive ") + root.TrimEnd('\\');
            }
        }
        catch { /* a drive that's gone or not ready */ }
        var newest = backups.FirstOrDefault();
        return new StorageInfo(db, backups.Count, backups.Sum(b => b.Size), newest?.Created, newest?.Kind ?? "", free, total, drive, removable);
    });

    public override void Update(DashboardData data)
    {
        var s = Owner.Settings.Current;
        var info = data.Get<StorageInfo>(Key);
        var last = new[] { s.LastBackupAt, info?.Newest }.Where(d => d != null).Max();
        IsStale = last is not { } at || DateTime.Now - at > TimeSpan.FromDays(7);
        StatusText = last is { } when ? $"Backed up {Format.Relative(when)}" : "No backup yet";
        AutoText = s.AutoBackup ? $"A backup a day, the last {Math.Max(1, s.BackupKeepCount)} kept" : "Automatic backups are off";
        if (info == null)
        {
            DriveText = SizesText = "";
            IsEmpty = false;
            return;
        }
        DriveUsed = info.Total > 0 ? Math.Clamp(1 - (double)info.Free / info.Total, 0, 1) : 0;
        DriveLow = info.Total > 0 && (info.Free < 1L << 30 || (double)info.Free / info.Total < 0.05);
        DriveText = info.Total > 0 ? $"{Format.Bytes(info.Free)} free of {Format.Bytes(info.Total)}" + (info.DriveText.Length > 0 ? $" · {info.DriveText}" : "") : info.DriveText;
        SizesText = $"Database {Format.Bytes(info.Database)} · " + (info.Backups == 0 ? "no backups" : $"{info.Backups} backup{(info.Backups == 1 ? "" : "s")}, {Format.Bytes(info.BackupBytes)}");
        IsEmpty = false;
    }

    [RelayCommand]
    private async Task BackupNow()
    {
        if (IsBusy || DashboardViewModel.Service<BackupService>() is not { } backups) return;
        IsBusy = true;
        try
        {
            var path = await backups.CreateBackupAsync();
            Owner.Settings.Current.LastBackupAt = DateTime.Now;
            Owner.Toasts.Success($"Backup saved: {Path.GetFileName(path)}");
            await Owner.RefreshWidgetAsync(this);
        }
        catch (Exception ex)
        {
            Owner.Toasts.Error("Backup failed: " + ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
