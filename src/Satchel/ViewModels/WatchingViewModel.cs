using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Microsoft.EntityFrameworkCore;

namespace Satchel.ViewModels;

/// <summary>A search result in the add panel (one title, possibly found in two places).</summary>
public sealed partial class WatchSearchResult(TitleHit hit) : ObservableObject
{
    public TitleHit Hit { get; } = hit;
    public string Title => Hit.Title;
    public WatchKind Kind => Hit.Kind;
    public int Year => Hit.Year;
    public string Overview => Hit.Overview.Length > 0 ? Hit.Overview : Hit.People.Length > 0 ? "With " + Hit.People : "";
    public string PosterUrl => Hit.PosterUrl;
    public string ExternalId => Hit.ExternalId;
    public string Subtitle => string.Join(" · ", new[] { Year > 0 ? Year.ToString(CultureInfo.InvariantCulture) : "", Kind == WatchKind.Show ? "TV show" : "Movie", Hit.Network, Hit.Source }
        .Where(s => s.Length > 0));
    [ObservableProperty] private BitmapSource? _poster;
}

/// <summary>A column on the Watching board: a built-in one, or a section of your own (1.5.0).</summary>
public sealed partial class WatchColumn(string key, string title, string glyph, string? colorKey, ObservableCollection<WatchItem> items, WatchCategory? category) : ObservableObject
{
    /// <summary>The status ("Watching", "OnHold"…) or "cat:&lt;id&gt;" (also the drag-and-drop tag of the column's list).</summary>
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Glyph { get; } = glyph;
    public string? ColorKey { get; } = colorKey;
    public ObservableCollection<WatchItem> Items { get; } = items;
    public WatchCategory? Category { get; } = category;
    public bool IsCustom => Category != null;
    /// <summary>A built-in column with a name of your own (its menu offers the built-in name back).</summary>
    public bool IsRenamed { get; init; }
    public string BuiltInTitle { get; init; } = "";
    public string ResetText => $"Back to “{BuiltInTitle}”";
    public bool IsPrivate => Category?.IsPrivate ?? false;
    public int Count => Items.Count;
    public void Refresh() => OnPropertyChanged(nameof(Count));
}

public sealed record SeasonGroup(int Season, IReadOnlyList<Episode> Episodes)
{
    public string Title => $"Season {Season}";
    public string Progress => $"{Episodes.Count(e => e.Watched)} / {Episodes.Count}";
}

/// <summary>
/// Watching: movies and shows — plan, watch, finish; episodes with "next up". Search looks in IMDb's title list plus TVmaze
/// (shows, with episodes) and iTunes (movies); details missing from those come from Wikidata and Wikipedia.
/// </summary>
public sealed partial class WatchingViewModel : PageViewModel, IDisposable
{
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly WebService _web;
    private readonly DispatcherTimer _saveTimer;
    private readonly HashSet<WatchItem> _dirty = [];
    private bool _loaded;
    private CancellationTokenSource? _searchCts;

    private readonly EpisodeService _episodes;

    public WatchingViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings, WebService web, EpisodeService episodes)
    {
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _web = web;
        _episodes = episodes;
        _episodes.ShowsUpdated += OnShowsUpdated;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _saveTimer.Tick += async (_, _) => await FlushAsync();
    }

    /// <summary>The daily refresh brought new episode lists: take them (the database already has them).</summary>
    private async void OnShowsUpdated(IReadOnlyList<int> ids)
    {
        if (!_loaded) return;
        try
        {
            var fresh = await _store.RunAsync(db => db.WatchItems.Where(w => ids.Contains(w.Id)).Select(w => new { w.Id, w.EpisodesJson }).ToList());
            System.Windows.Application.Current?.Dispatcher.Invoke(() =>
            {
                foreach (var f in fresh)
                    if (All.FirstOrDefault(w => w.Id == f.Id) is { } item && item.EpisodesJson != f.EpisodesJson)
                    {
                        // Carry over anything ticked here since the refresh read the list.
                        var merged = EpisodeService.Merge(item.Episodes, WatchItem.ParseEpisodes(f.EpisodesJson));
                        item.PropertyChanged -= OnItemChanged;
                        item.EpisodesJson = JsonSerializer.Serialize(merged);
                        if (ReferenceEquals(item, Selected)) item.PropertyChanged += OnItemChanged;
                    }
                BuildSeasons();
                Distribute();
            });
        }
        catch (Exception ex) { App.Log("Watching: new episode lists", ex); }
    }

    /// <summary>New-episode alerts (Settings in the page's menu).</summary>
    public bool EpisodeAlerts
    {
        get => _settings.Current.EpisodeAlerts;
        set { _settings.Current.EpisodeAlerts = value; _settings.ScheduleSave(); OnPropertyChanged(); }
    }

    public override string Title => "Watching";
    public ObservableCollection<WatchItem> All { get; } = [];
    public ObservableCollection<WatchItem> Watching { get; } = [];
    public ObservableCollection<WatchItem> Planned { get; } = [];
    public ObservableCollection<WatchItem> Completed { get; } = [];
    public ObservableCollection<WatchItem> OnHold { get; } = [];
    public ObservableCollection<WatchItem> LibraryItems { get; } = [];

    /// <summary>The board's columns (1.5.0, like Games): the four built-in ones, then your own sections.</summary>
    public ObservableCollection<WatchColumn> Columns { get; } = [];
    /// <summary>The posters' filter chips: All, Shows, Movies, Not completed, Completed, the other columns and each section.</summary>
    public ObservableCollection<Choice<string>> LibraryFilters { get; } = [];
    /// <summary>Where a show can go (a card's Move to…): the built-in columns and your sections.</summary>
    public ObservableCollection<Choice<string>> ColumnChoices { get; } = [];
    /// <summary>The details' section chips: none, or one of yours.</summary>
    public ObservableCollection<Choice<string>> SectionChoices { get; } = [];
    /// <summary>Built-in columns left off the board (shown again from the header).</summary>
    public ObservableCollection<Choice<string>> HiddenColumns { get; } = [];
    private List<WatchCategory> _categories = [];

    public bool HasCategories => _categories.Count > 0;
    public bool HasHiddenColumns => HiddenColumns.Count > 0;
    public string HiddenColumnsText => HiddenColumns.Count == 1 ? "1 hidden column" : $"{HiddenColumns.Count} hidden columns";
    /// <summary>For the header: by status, wherever they are on the board.</summary>
    public int WatchingCount => All.Count(w => w.Status == WatchStatus.Watching);
    public int PlannedCount => All.Count(w => w.Status == WatchStatus.Planned);

    /// <summary>The built-in columns: their key (the status; On hold and Dropped share one), name and icon.</summary>
    public static IReadOnlyList<(string Key, string Title, string Glyph)> StatusColumns { get; } =
    [
        (nameof(WatchStatus.Watching), "Watching", Glyphs.Play), (nameof(WatchStatus.Planned), "Plan to watch", Glyphs.Bookmark),
        (nameof(WatchStatus.Completed), "Completed", Glyphs.Completed), (nameof(WatchStatus.OnHold), "On hold · dropped", Glyphs.Pause)
    ];
    public ObservableCollection<SeasonGroup> Seasons { get; } = [];
    public ObservableCollection<WatchSearchResult> SearchResults { get; } = [];

    [ObservableProperty] private WatchItem? _selected;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _libraryFilter = "All";
    [ObservableProperty] private bool _isAdding;
    [ObservableProperty] private string _addQuery = "";
    [ObservableProperty] private string _addKind = "show";
    [ObservableProperty] private bool _isSearching;
    [ObservableProperty] private string _searchMessage = "";

    public bool IsBoardView
    {
        get => _settings.Current.WatchingView != "Library";
        set { _settings.Current.WatchingView = value ? "Board" : "Library"; OnPropertyChanged(); OnPropertyChanged(nameof(IsLibraryView)); }
    }
    public bool IsLibraryView => !IsBoardView;
    public bool HasSelection => Selected != null;
    public bool IsEmpty => All.Count == 0;
    public bool AddShows => AddKind == "show";
    public bool AddMovies => AddKind == "movie";
    public int EpisodesThisMonth => All.SelectMany(w => w.Episodes).Count(e => e.WatchedAt is { } d && d.Year == DateTime.Today.Year && d.Month == DateTime.Today.Month);
    public int FinishedThisYear => All.Count(w => w.Status == WatchStatus.Completed && (w.FinishedAt ?? w.UpdatedAt).Year == DateTime.Today.Year);

    public static IReadOnlyList<Choice<WatchStatus>> Statuses { get; } =
    [
        new(WatchStatus.Watching, "Watching", Glyphs.Play), new(WatchStatus.Planned, "Plan to watch", Glyphs.Bookmark), new(WatchStatus.Completed, "Completed", Glyphs.Completed),
        new(WatchStatus.OnHold, "On hold", Glyphs.Pause), new(WatchStatus.Dropped, "Dropped", Glyphs.Close)
    ];

    partial void OnSearchChanged(string value) => ApplyLibrary();
    partial void OnLibraryFilterChanged(string value) => ApplyLibrary();
    partial void OnAddKindChanged(string value)
    {
        OnPropertyChanged(nameof(AddShows));
        OnPropertyChanged(nameof(AddMovies));
        SearchResults.Clear();
        SearchMessage = "";
    }

    partial void OnSelectedChanged(WatchItem? oldValue, WatchItem? newValue)
    {
        if (oldValue != null) oldValue.PropertyChanged -= OnItemChanged;
        if (newValue != null) newValue.PropertyChanged += OnItemChanged;
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectedSection));
        BuildSeasons();
    }

    private void BuildSeasons()
    {
        Seasons.Clear();
        if (Selected is not { IsShow: true } w) return;
        foreach (var g in w.Episodes.GroupBy(e => e.Season).OrderBy(g => g.Key)) Seasons.Add(new SeasonGroup(g.Key, g.OrderBy(e => e.Number).ToList()));
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not WatchItem w || e.PropertyName is nameof(Entity.UpdatedAt) or nameof(WatchItem.StatusText) or nameof(WatchItem.Progress) or nameof(WatchItem.ProgressText)
                or nameof(WatchItem.NextEpisode) or nameof(WatchItem.HasNextEpisode) or nameof(WatchItem.Episodes) or nameof(WatchItem.EpisodeCount) or nameof(WatchItem.WatchedCount)
                or nameof(WatchItem.Subtitle) or nameof(WatchItem.IsShow) or nameof(WatchItem.IsMovie) or nameof(Entity.IsPrivate)
                or nameof(WatchItem.ColumnKey) or nameof(WatchItem.ColumnTitle)) return;
        if (e.PropertyName == nameof(WatchItem.Status)) OnStatusChanged(w);
        if (e.PropertyName == nameof(WatchItem.CategoryId)) Distribute();
        MarkDirty(w);
    }

    private void OnStatusChanged(WatchItem w)
    {
        if (w.Status == WatchStatus.Watching) w.StartedAt ??= DateTime.Today;
        if (w.Status == WatchStatus.Completed) w.FinishedAt ??= DateTime.Today;
        Distribute();
    }

    private void MarkDirty(WatchItem w)
    {
        _dirty.Add(w);
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public override async Task FlushAsync()
    {
        _saveTimer.Stop();
        if (_dirty.Count == 0) return;
        var batch = _dirty.ToList();
        _dirty.Clear();
        foreach (var w in batch) w.UpdatedAt = DateTime.Now;
        await _store.UpdateRangeAsync(batch);
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded) await LoadAsync();
        if (parameter is int id && All.FirstOrDefault(w => w.Id == id) is { } item) Selected = item;
        else if (parameter is "new") OpenAdd();
    }

    public override void OnNewShortcut() => OpenAdd();

    private async Task LoadAsync()
    {
        var (items, categories) = await _store.RunAsync(db => (
            db.WatchItems.OrderBy(w => w.SortOrder).ToList(),
            db.WatchCategories.OrderBy(c => c.SortOrder).ToList()));
        All.Clear();
        foreach (var w in items) All.Add(w);
        _categories = categories;
        _loaded = true;
        BuildColumns();
        Distribute();
    }

    private ObservableCollection<WatchItem> StatusList(string key) => key switch
    {
        nameof(WatchStatus.Watching) => Watching,
        nameof(WatchStatus.Planned) => Planned,
        nameof(WatchStatus.Completed) => Completed,
        _ => OnHold
    };

    private static string BuiltInTitle(string key) => StatusColumns.First(c => c.Key == key).Title;

    /// <summary>A built-in column's name: yours if you renamed it, else the built-in one.</summary>
    public string StatusTitle(string key) =>
        _settings.Current.WatchColumnNames.TryGetValue(key, out var name) && !string.IsNullOrWhiteSpace(name) ? name : BuiltInTitle(key);

    private HashSet<string> HiddenStatuses => PrivacyState.ParseTabs(_settings.Current.WatchHiddenColumns);

    /// <summary>The four built-in columns (less the ones you hid), then a column for each section of your own.</summary>
    private void BuildColumns()
    {
        Columns.Clear();
        ColumnChoices.Clear();
        HiddenColumns.Clear();
        SectionChoices.Clear();
        var hidden = HiddenStatuses;
        foreach (var (key, builtIn, glyph) in StatusColumns)
        {
            var title = StatusTitle(key);
            if (hidden.Contains(key)) HiddenColumns.Add(new Choice<string>(key, title, glyph));
            else Columns.Add(new WatchColumn(key, title, glyph, key == nameof(WatchStatus.Completed) ? "green" : null, StatusList(key), null) { IsRenamed = title != builtIn, BuiltInTitle = builtIn });
            ColumnChoices.Add(new Choice<string>(key, title, glyph));
        }
        OnPropertyChanged(nameof(HasHiddenColumns));
        OnPropertyChanged(nameof(HiddenColumnsText));
        SectionChoices.Add(new Choice<string>("", "No section", Glyphs.Close));
        foreach (var c in _categories)
        {
            var glyph = string.IsNullOrEmpty(c.Icon) ? Glyphs.Tag : c.Icon;
            Columns.Add(new WatchColumn(c.Key, c.Name, glyph, c.Color, [], c));
            ColumnChoices.Add(new Choice<string>(c.Key, c.Name, glyph));
            SectionChoices.Add(new Choice<string>(c.Key, c.Name, glyph));
        }
        LibraryFilters.Clear();
        LibraryFilters.Add(new Choice<string>("All", "All"));
        LibraryFilters.Add(new Choice<string>("Shows", "Shows"));
        LibraryFilters.Add(new Choice<string>("Movies", "Movies"));
        // what you haven't finished: everything not marked completed (wherever it is on the board)
        LibraryFilters.Add(new Choice<string>("NotCompleted", "Not completed", Glyphs.Clock));
        LibraryFilters.Add(new Choice<string>(nameof(WatchStatus.Completed), StatusTitle(nameof(WatchStatus.Completed)), Glyphs.Completed));
        foreach (var (key, _, glyph) in StatusColumns.Where(c => c.Key != nameof(WatchStatus.Completed))) LibraryFilters.Add(new Choice<string>(key, StatusTitle(key), glyph));
        foreach (var c in _categories) LibraryFilters.Add(new Choice<string>(c.Key, c.Name, string.IsNullOrEmpty(c.Icon) ? Glyphs.Tag : c.Icon));
        if (!LibraryFilters.Any(f => f.Value == LibraryFilter)) LibraryFilter = "All";
        OnPropertyChanged(nameof(HasCategories));
        OnPropertyChanged(nameof(HasSections));
    }

    /// <summary>The column a show is in: its section when it has one (and it still exists), else its status column — null when that column is hidden.</summary>
    private WatchColumn? ColumnOf(WatchItem w) =>
        w.CategoryId is int id && Columns.FirstOrDefault(c => c.Category?.Id == id) is { } custom ? custom : Columns.FirstOrDefault(c => c.Key == WatchItem.StatusColumn(w.Status));

    private void Distribute()
    {
        foreach (var column in Columns) column.Items.Clear();
        // a hidden built-in column's list is emptied too (its shows are in the posters)
        foreach (var (key, _, _) in StatusColumns.Where(s => Columns.All(c => c.Key != s.Key))) StatusList(key).Clear();
        foreach (var w in All.OrderBy(w => w.SortOrder))
        {
            var column = ColumnOf(w);
            w.ColumnTitle = column?.Title ?? StatusTitle(WatchItem.StatusColumn(w.Status));
            column?.Items.Add(w);
        }
        foreach (var column in Columns) column.Refresh();
        ApplyLibrary();
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EpisodesThisMonth));
        OnPropertyChanged(nameof(FinishedThisYear));
        OnPropertyChanged(nameof(WatchingCount));
        OnPropertyChanged(nameof(PlannedCount));
    }

    private void ApplyLibrary()
    {
        var q = Search.Trim();
        IEnumerable<WatchItem> items = All;
        if (LibraryFilter == "Shows") items = items.Where(w => w.IsShow);
        else if (LibraryFilter == "Movies") items = items.Where(w => w.IsMovie);
        else if (LibraryFilter == "NotCompleted") items = items.Where(w => w.Status != WatchStatus.Completed);
        else if (WatchCategory.IdOf(LibraryFilter) is int sectionId) items = items.Where(w => w.CategoryId == sectionId);
        else if (LibraryFilter == nameof(WatchStatus.OnHold)) items = items.Where(w => w.Status is WatchStatus.OnHold or WatchStatus.Dropped);
        else if (Enum.TryParse<WatchStatus>(LibraryFilter, out var status)) items = items.Where(w => w.Status == status);
        if (q.Length > 0) items = items.Where(w => w.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase) || w.Genres.Contains(q, StringComparison.CurrentCultureIgnoreCase));
        LibraryItems.Clear();
        foreach (var w in items.OrderByDescending(w => w.LastWatchedAt ?? w.CreatedAt)) LibraryItems.Add(w);
    }

    // ----- board -----

    [RelayCommand] private void Select(WatchItem? w) => Selected = w;
    [RelayCommand] private void CloseDetail() => Selected = null;
    [RelayCommand] private void ShowBoard() => IsBoardView = true;
    [RelayCommand] private void ShowLibrary() => IsBoardView = false;
    [RelayCommand] private void SetLibraryFilter(string? f) => LibraryFilter = f ?? "All";
    [RelayCommand] private void ClearSearch() => Search = "";

    [RelayCommand]
    private void SetStatus(WatchStatus status)
    {
        if (Selected != null) Selected.Status = status;
    }

    [RelayCommand]
    private void SetRating(string? value)
    {
        if (Selected == null || !int.TryParse(value, out var r)) return;
        Selected.Rating = Selected.Rating == r ? 0 : r;
    }

    [RelayCommand]
    private async Task Reorder(ReorderEventArgs? args)
    {
        if (args == null) return;
        if (args.Item is WatchItem moved && args.ChangedList && args.TargetTag is string tag)
        {
            moved.PropertyChanged -= OnItemChanged;
            await MoveToColumnCoreAsync(moved, tag);
            if (ReferenceEquals(moved, Selected)) moved.PropertyChanged += OnItemChanged;
        }
        var changed = new List<WatchItem>();
        foreach (var column in Columns)
        {
            int i = 0;
            foreach (var w in column.Items) { w.SortOrder = i++; changed.Add(w); }
            column.Refresh();
        }
        await _store.SaveOrderAsync(changed, w => w.SortOrder);
        ApplyLibrary();
        OnPropertyChanged(nameof(WatchingCount));
        OnPropertyChanged(nameof(PlannedCount));
    }

    /// <summary>
    /// Puts a show in a column: a built-in one ("Watching", "Completed"…) or a section of your own ("cat:12"). A section keeps
    /// the show's status, so it still counts as watching, completed and so on.
    /// </summary>
    private async Task MoveToColumnCoreAsync(WatchItem w, string key)
    {
        if (WatchCategory.IdOf(key) is int sectionId)
        {
            if (w.CategoryId == sectionId) return;
            w.CategoryId = sectionId;
        }
        else if (Enum.TryParse<WatchStatus>(key, out var status))
        {
            w.CategoryId = null;
            // On hold and Dropped share a column: a dropped show dragged in there stays dropped
            if (WatchItem.StatusColumn(w.Status) != WatchItem.StatusColumn(status))
            {
                w.Status = status;
                if (status == WatchStatus.Watching) w.StartedAt ??= DateTime.Today;
                if (status == WatchStatus.Completed)
                {
                    w.FinishedAt ??= DateTime.Today;
                    _toasts.Success($"Finished {w.Title} 🎬");
                }
            }
        }
        else return;
        w.ColumnTitle = ColumnOf(w)?.Title ?? StatusTitle(WatchItem.StatusColumn(w.Status));
        await _store.UpdateAsync(w);
    }

    /// <summary>The details' section chips: one of your sections, or none (back to its status column).</summary>
    [RelayCommand]
    private async Task SetSection(string? key)
    {
        if (Selected is not { } w || key == null) return;
        int? target = WatchCategory.IdOf(key);
        if (w.CategoryId == target) return;
        w.PropertyChanged -= OnItemChanged;
        if (target == null) await MoveToColumnCoreAsync(w, WatchItem.StatusColumn(w.Status));
        else await MoveToColumnCoreAsync(w, key);
        w.PropertyChanged += OnItemChanged;
        OnPropertyChanged(nameof(SelectedSection));
        Distribute();
    }

    /// <summary>The selected show's section key ("" = none), for the details' chips.</summary>
    public string SelectedSection => Selected?.CategoryId is int id ? WatchCategory.KeyOf(id) : "";
    public bool HasSections => _categories.Count > 0;

    /// <summary>A card's menu → Move to…: any built-in column or section.</summary>
    [RelayCommand]
    private async Task MoveItemTo(WatchItem? item)
    {
        if (item == null) return;
        var options = ColumnChoices.Select(c => new ViewModels.Dialogs.PickOption(c.Label, WatchCategory.IdOf(c.Value) != null ? "Your section" : "Built-in column", c.Glyph ?? Glyphs.Tag, c.Value,
            _categories.FirstOrDefault(x => x.Key == c.Value)?.Color ?? "slate")).ToList();
        if (await _dialogs.ShowAsync(new ViewModels.Dialogs.PickDialogViewModel($"Move {item.Title} to…", null, options)) is not ViewModels.Dialogs.PickOption { Value: string key }) return;
        bool watching = ReferenceEquals(item, Selected);
        if (watching) item.PropertyChanged -= OnItemChanged;
        await MoveToColumnCoreAsync(item, key);
        if (watching) item.PropertyChanged += OnItemChanged;
        OnPropertyChanged(nameof(SelectedSection));
        Distribute();
    }

    // ----- sections of your own (extra board columns) -----

    private string? SectionNameProblem(string name, WatchCategory? except) =>
        StatusColumns.Any(c => string.Equals(c.Title, name, StringComparison.CurrentCultureIgnoreCase) || string.Equals(StatusTitle(c.Key), name, StringComparison.CurrentCultureIgnoreCase))
            ? $"“{name}” is already a column." :
        _categories.Any(c => !ReferenceEquals(c, except) && string.Equals(c.Name, name, StringComparison.CurrentCultureIgnoreCase))
            ? $"You already have a section called “{name}”." : null;

    [RelayCommand]
    private async Task NewSection()
    {
        var colors = new[] { "amber", "teal", "sky", "rose", "green", "orange", "blue", "red" };
        var dialog = new ViewModels.Dialogs.CategoryDialogViewModel("New section",
            "A column of your own on the board — Not completed, Rewatch, With friends… Drag shows and movies into it; they keep their status.",
            "e.g. Not completed, Rewatch", ViewModels.Dialogs.CategoryDialogViewModel.WatchIcons, color: colors[_categories.Count % colors.Length],
            validate: name => SectionNameProblem(name, null));
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        var section = new WatchCategory
        {
            Name = dialog.Name, Icon = dialog.Icon, Color = dialog.Color,
            SortOrder = _categories.Count == 0 ? 0 : _categories.Max(c => c.SortOrder) + 1
        };
        await _store.AddAsync(section);
        _categories.Add(section);
        BuildColumns();
        Distribute();
        IsBoardView = true;
        _toasts.Success($"“{section.Name}” added to the board — drag shows into it");
    }

    [RelayCommand]
    private async Task EditSection(WatchColumn? column)
    {
        if (column?.Category is not { } c) return;
        var dialog = new ViewModels.Dialogs.CategoryDialogViewModel("Edit section", "Deleting it puts its shows back in their status columns.",
            "Section name", ViewModels.Dialogs.CategoryDialogViewModel.WatchIcons, c.Name, c.Icon, c.Color, "Delete section", name => SectionNameProblem(name, c));
        var result = await _dialogs.ShowAsync(dialog);
        if (result is "delete") { await DeleteSection(column); return; }
        if (result is not true) return;
        c.Name = dialog.Name;
        c.Icon = dialog.Icon;
        c.Color = dialog.Color;
        await _store.UpdateAsync(c);
        BuildColumns();
        Distribute();
    }

    [RelayCommand]
    private async Task DeleteSection(WatchColumn? column)
    {
        if (column?.Category is not { } c) return;
        var items = All.Where(w => w.CategoryId == c.Id).ToList();
        if (_settings.Current.ConfirmDeletes && !await _dialogs.ConfirmAsync($"Delete “{c.Name}”?",
                items.Count == 0 ? "The column goes; nothing else changes." :
                $"{(items.Count == 1 ? "What's in it goes" : $"Its {items.Count} shows and movies go")} back to {(items.Count == 1 ? "its" : "their")} status column — nothing is deleted.",
                "Delete section", danger: true)) return;
        foreach (var w in items) w.CategoryId = null;
        // one entry in Recently deleted: putting the section back puts what was in it back in it
        int cid = c.Id;
        await _store.BinAsync(c, db =>
        {
            db.WatchItems.IgnoreQueryFilters().Where(x => x.CategoryId == cid).ExecuteUpdate(s => s.SetProperty(x => x.CategoryId, (int?)null));
            db.Remove(c);
            db.SaveChanges();
        });
        _categories.Remove(c);
        if (LibraryFilter == c.Key) LibraryFilter = "All";
        BuildColumns();
        Distribute();
    }

    [RelayCommand] private async Task MoveSectionLeft(WatchColumn? column) => await MoveSectionAsync(column, -1);
    [RelayCommand] private async Task MoveSectionRight(WatchColumn? column) => await MoveSectionAsync(column, +1);

    private async Task MoveSectionAsync(WatchColumn? column, int delta)
    {
        if (column?.Category is not { } c) return;
        int i = _categories.IndexOf(c), j = i + delta;
        if (i < 0 || j < 0 || j >= _categories.Count) return;
        (_categories[i], _categories[j]) = (_categories[j], _categories[i]);
        for (int k = 0; k < _categories.Count; k++) _categories[k].SortOrder = k;
        await _store.SaveOrderAsync(_categories, x => x.SortOrder);
        BuildColumns();
        Distribute();
    }

    // ----- the built-in columns: rename, hide, show -----

    [RelayCommand]
    private async Task RenameColumn(WatchColumn? column)
    {
        if (column == null || column.IsCustom) return;
        var builtIn = BuiltInTitle(column.Key);
        var name = await _dialogs.PromptAsync("Rename the column", $"Your own name for “{builtIn}” — leave it empty for the built-in name. The shows keep their status.",
            column.Title == builtIn ? "" : column.Title, builtIn, "Rename", allowEmpty: true);
        if (name == null) return;
        SetColumnName(column.Key, name.Trim());
    }

    [RelayCommand]
    private void ResetColumnName(WatchColumn? column)
    {
        if (column is { IsCustom: false }) SetColumnName(column.Key, "");
    }

    private void SetColumnName(string key, string name)
    {
        var names = new Dictionary<string, string>(_settings.Current.WatchColumnNames);
        if (name.Length == 0 || name == BuiltInTitle(key)) names.Remove(key);
        else names[key] = name;
        _settings.Current.WatchColumnNames = names;
        _settings.ScheduleSave();
        BuildColumns();
        Distribute();
    }

    [RelayCommand]
    private void HideColumn(WatchColumn? column)
    {
        if (column == null || column.IsCustom) return;
        if (Columns.Count(c => !c.IsCustom) <= 1) { _toasts.Info("One built-in column stays on the board"); return; }
        int count = column.Items.Count;
        SetHidden(column.Key, true);
        _toasts.Show(count == 0 ? $"“{column.Title}” is off the board" : $"“{column.Title}” is off the board — {(count == 1 ? "what's in it is" : $"its {count} shows are")} still in the posters",
            ToastKind.Info, "Undo", () => SetHidden(column.Key, false), 6000);
    }

    [RelayCommand]
    private void ShowColumn(string? key)
    {
        if (key != null) SetHidden(key, false);
    }

    private void SetHidden(string key, bool hide)
    {
        var hidden = HiddenStatuses;
        if (hide) hidden.Add(key); else hidden.Remove(key);
        // in the built-in order, so the setting reads the same however it was reached
        _settings.Current.WatchHiddenColumns = string.Join(",", StatusColumns.Select(c => c.Key).Where(hidden.Contains));
        _settings.ScheduleSave();
        BuildColumns();
        Distribute();
    }

    // ----- episodes -----

    /// <summary>"Watched": the next episode of a show (or the movie itself).</summary>
    [RelayCommand]
    private async Task WatchedNext(WatchItem? w)
    {
        w ??= Selected;
        if (w == null) return;
        if (w.IsMovie)
        {
            w.Status = WatchStatus.Completed;
            w.FinishedAt = DateTime.Today;
            w.LastWatchedAt = DateTime.Now;
            MarkDirty(w);
            await FlushAsync();
            Distribute();
            _toasts.Success($"Watched {w.Title} 🎬");
            return;
        }
        if (w.NextEpisode is not { } ep) { _toasts.Info("No more aired episodes"); return; }
        await SetEpisodeAsync(w, ep, true);
        _toasts.Show($"{ep.Code} watched" + (w.NextEpisode is { } next ? $" — next: {next.Label}" : " — all caught up"), ToastKind.Success, durationMs: 2400);
    }

    [RelayCommand]
    private async Task ToggleEpisode(Episode? ep)
    {
        if (ep == null || Selected is not { } w) return;
        await SetEpisodeAsync(w, ep, !ep.Watched);
    }

    private async Task SetEpisodeAsync(WatchItem w, Episode ep, bool watched)
    {
        ep.Watched = watched;
        ep.WatchedAt = watched ? DateTime.Now : null;
        if (watched)
        {
            w.LastWatchedAt = DateTime.Now;
            if (w.Status is WatchStatus.Planned or WatchStatus.OnHold) w.Status = WatchStatus.Watching;
            if (w.Episodes.All(e => e.Watched || !e.HasAired) && w.Episodes.Count > 0 && w.Episodes.All(e => e.HasAired)) w.Status = WatchStatus.Completed;
        }
        w.SaveEpisodes();
        MarkDirty(w);
        await FlushAsync();
        if (ReferenceEquals(w, Selected)) BuildSeasons();
        Distribute();
    }

    [RelayCommand]
    private async Task WatchSeason(SeasonGroup? season)
    {
        if (season == null || Selected is not { } w) return;
        bool all = season.Episodes.All(e => e.Watched);
        foreach (var e in season.Episodes.Where(e => e.HasAired || all))
        {
            e.Watched = !all;
            e.WatchedAt = !all ? (e.WatchedAt ?? DateTime.Now) : null;
        }
        if (!all) w.LastWatchedAt = DateTime.Now;
        w.SaveEpisodes();
        MarkDirty(w);
        await FlushAsync();
        BuildSeasons();
        Distribute();
    }

    [RelayCommand]
    private async Task RefreshEpisodes()
    {
        if (Selected is not { IsShow: true } w || !w.ExternalId.StartsWith("tvmaze:")) { _toasts.Info("Episodes come from TVmaze for shows added from search"); return; }
        if (!_web.IsAvailable) { _toasts.Info("You're offline"); return; }
        var fresh = await FetchEpisodesAsync(w.ExternalId[7..]);
        if (fresh.Count == 0) { _toasts.Warning("Couldn't load the episodes"); return; }
        var watched = w.Episodes.Where(e => e.Watched).ToDictionary(e => (e.Season, e.Number), e => e.WatchedAt);
        foreach (var e in fresh)
            if (watched.TryGetValue((e.Season, e.Number), out var when)) { e.Watched = true; e.WatchedAt = when; }
        w.EpisodesJson = JsonSerializer.Serialize(fresh);
        MarkDirty(w);
        await FlushAsync();
        BuildSeasons();
        _toasts.Success($"{fresh.Count} episodes · {fresh.Count(e => !e.HasAired)} still to air");
    }

    // ----- adding -----

    [RelayCommand]
    private void OpenAdd()
    {
        IsAdding = true;
        SearchMessage = _web.IsAvailable ? "Searches IMDb, TVmaze (shows) and iTunes (movies) for posters and details — or add anything by hand." : "Offline: type the title and add it by hand.";
    }

    [RelayCommand]
    private void CloseAdd()
    {
        IsAdding = false;
        _searchCts?.Cancel();
        SearchResults.Clear();
    }

    [RelayCommand] private void SetAddKind(string? kind) => AddKind = kind ?? "show";

    [RelayCommand]
    private async Task SearchOnline()
    {
        var q = AddQuery.Trim();
        if (q.Length < 2) return;
        if (!_web.IsAvailable) { SearchMessage = "You're offline — add it by hand."; return; }
        _searchCts?.Cancel();
        var cts = _searchCts = new CancellationTokenSource();
        IsSearching = true;
        SearchResults.Clear();
        SearchMessage = "Searching…";
        try
        {
            // The usual source and IMDb at the same time; the same title found in both becomes one result.
            var primary = AddShows ? SearchShowsAsync(q, cts.Token) : SearchMoviesAsync(q, cts.Token);
            var imdb = MovieLookup.SearchImdbAsync(_web, q, AddShows, cts.Token);
            await Task.WhenAll(primary, imdb);
            if (cts.IsCancellationRequested) return;
            var results = MovieLookup.Merge(primary.Result, imdb.Result).Take(16).Select(h => new WatchSearchResult(h)).ToList();
            foreach (var r in results) SearchResults.Add(r);
            SearchMessage = results.Count == 0 ? "Nothing found on IMDb, TVmaze or iTunes — add it by hand." : "";
            foreach (var r in results.Where(r => r.PosterUrl.Length > 0))
            {
                var bytes = await _web.GetBytesAsync(MovieLookup.SmallPoster(r.PosterUrl), ct: cts.Token);
                if (cts.IsCancellationRequested) return;
                if (bytes != null) r.Poster = ImageService.ToBitmap(bytes, 120);
            }
        }
        finally
        {
            if (ReferenceEquals(_searchCts, cts)) IsSearching = false;
        }
    }

    private async Task<List<TitleHit>> SearchShowsAsync(string q, CancellationToken ct)
    {
        var list = new List<TitleHit>();
        var json = await _web.GetStringAsync($"https://api.tvmaze.com/search/shows?q={Uri.EscapeDataString(q)}", ct);
        if (json == null) return list;
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var hit in doc.RootElement.EnumerateArray().Take(12))
            {
                if (!hit.TryGetProperty("show", out var s)) continue;
                string Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                int year = DateTime.TryParse(Str(s, "premiered"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var p) ? p.Year : 0;
                var poster = s.TryGetProperty("image", out var img) && img.ValueKind == JsonValueKind.Object ? Str(img, "original").Length > 0 ? Str(img, "original") : Str(img, "medium") : "";
                var network = s.TryGetProperty("network", out var n) && n.ValueKind == JsonValueKind.Object ? Str(n, "name")
                            : s.TryGetProperty("webChannel", out var wc) && wc.ValueKind == JsonValueKind.Object ? Str(wc, "name") : "";
                var genres = s.TryGetProperty("genres", out var g) ? string.Join(", ", g.EnumerateArray().Select(x => x.GetString()).Take(3)) : "";
                int runtime = s.TryGetProperty("averageRuntime", out var rt) && rt.ValueKind == JsonValueKind.Number ? rt.GetInt32() : 0;
                var imdbId = s.TryGetProperty("externals", out var ext) && ext.ValueKind == JsonValueKind.Object ? Str(ext, "imdb") : "";
                list.Add(new TitleHit
                {
                    Title = Str(s, "name"), Kind = WatchKind.Show, Year = year, Overview = FeedService.StripHtml(Str(s, "summary")), Genres = genres, Network = network,
                    PosterUrl = poster, ExternalId = "tvmaze:" + (s.TryGetProperty("id", out var id) ? id.GetInt32().ToString(CultureInfo.InvariantCulture) : ""),
                    Url = Str(s, "url"), Runtime = runtime, ImdbId = imdbId, Source = "TVmaze"
                });
            }
        }
        catch (JsonException) { }
        return list;
    }

    private async Task<List<TitleHit>> SearchMoviesAsync(string q, CancellationToken ct)
    {
        var list = new List<TitleHit>();
        var json = await _web.GetStringAsync($"https://itunes.apple.com/search?term={Uri.EscapeDataString(q)}&media=movie&entity=movie&limit=12", ct);
        if (json == null) return list;
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var m in doc.RootElement.GetProperty("results").EnumerateArray())
            {
                string Str(string n) => m.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                int year = DateTime.TryParse(Str("releaseDate"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out var d) ? d.Year : 0;
                int runtime = m.TryGetProperty("trackTimeMillis", out var t) && t.ValueKind == JsonValueKind.Number ? (int)(t.GetInt64() / 60000) : 0;
                var art = Str("artworkUrl100");
                list.Add(new TitleHit
                {
                    Title = Str("trackName"), Kind = WatchKind.Movie, Year = year, Overview = Str("longDescription"), Genres = Str("primaryGenreName"),
                    PosterUrl = art.Length > 0 ? Regex.Replace(art, @"\d+x\d+bb", "600x900bb") : "",
                    ExternalId = "itunes:" + (m.TryGetProperty("trackId", out var id) ? id.GetInt64().ToString(CultureInfo.InvariantCulture) : ""), Url = Str("trackViewUrl"), Runtime = runtime,
                    Source = "iTunes"
                });
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException) { }
        return list;
    }

    private Task<List<Episode>> FetchEpisodesAsync(string showId) => EpisodeService.FetchAsync(_web, showId);

    [RelayCommand]
    private async Task AddResult(WatchSearchResult? r)
    {
        if (r == null) return;
        var hit = r.Hit;
        if (All.FirstOrDefault(w => (w.ExternalId == hit.ExternalId && hit.ExternalId.Length > 6) || (hit.ImdbId.Length > 0 && w.Url.Contains(hit.ImdbId, StringComparison.Ordinal))) is { } existing)
        {
            _toasts.Info($"{existing.Title} is already on your list");
            CloseAdd();
            Selected = existing;
            return;
        }
        IsSearching = true;
        SearchMessage = "Adding…";
        try
        {
            // A show found only on IMDb: TVmaze matched by its IMDb id has the episodes.
            if (hit.Kind == WatchKind.Show && !hit.ExternalId.StartsWith("tvmaze:") && hit.ImdbId.Length > 0
                && await MovieLookup.TvMazeByImdbAsync(_web, hit.ImdbId) is { } tv)
            {
                hit.ExternalId = tv.ExternalId;
                if (hit.Network.Length == 0 || hit.Network == "Mini-series") hit.Network = tv.Network;
                if (hit.Overview.Length == 0) hit.Overview = tv.Overview;
                if (hit.Genres.Length == 0) hit.Genres = tv.Genres;
                if (hit.Runtime == 0) hit.Runtime = tv.Runtime;
                if (hit.PosterUrl.Length == 0) hit.PosterUrl = tv.PosterUrl;
            }
            // What's still missing (IMDb's list has no story or genres) comes from Wikidata and Wikipedia.
            if (hit.ImdbId.Length > 0 && (hit.Overview.Length == 0 || hit.Genres.Length == 0 || hit.Runtime == 0)) await MovieLookup.EnrichAsync(_web, hit);
            var overview = hit.Overview.Length > 0 ? hit.Overview : hit.People.Length > 0 ? "With " + hit.People + "." : "";
            var item = new WatchItem
            {
                Title = hit.Title, Kind = hit.Kind, Year = hit.Year, Overview = overview.Length > 1500 ? overview[..1500] + "…" : overview, Genres = hit.Genres, Network = hit.Network,
                ExternalId = hit.ExternalId, Url = hit.ImdbId.Length > 0 ? MovieLookup.ImdbUrl(hit.ImdbId) : hit.Url, Runtime = hit.Runtime, Status = WatchStatus.Planned,
                Color = RandomColor(), SortOrder = Planned.Count
            };
            if (hit.PosterUrl.Length > 0) item.Poster = await _web.GetImageAsync(MovieLookup.LargePoster(hit.PosterUrl), ImageService.CoverSize);
            if (hit.Kind == WatchKind.Show && hit.ExternalId.StartsWith("tvmaze:"))
            {
                var episodes = await FetchEpisodesAsync(hit.ExternalId[7..]);
                if (episodes.Count > 0) item.EpisodesJson = JsonSerializer.Serialize(episodes);
            }
            await AddItemAsync(item);
        }
        finally
        {
            IsSearching = false;
        }
    }

    [RelayCommand]
    private async Task AddManual()
    {
        var title = AddQuery.Trim();
        if (title.Length == 0) title = await _dialogs.PromptAsync(AddShows ? "Add a show" : "Add a movie", null, "", "Title", "Add") ?? "";
        if (string.IsNullOrWhiteSpace(title)) return;
        await AddItemAsync(new WatchItem { Title = title.Trim(), Kind = AddShows ? WatchKind.Show : WatchKind.Movie, Status = WatchStatus.Planned, Color = RandomColor(), SortOrder = Planned.Count });
    }

    private static string RandomColor() => Palettes.Tags[Random.Shared.Next(Math.Min(10, Palettes.Tags.Count))].Key;

    private async Task AddItemAsync(WatchItem item)
    {
        await _store.AddAsync(item);
        All.Add(item);
        CloseAdd();
        AddQuery = "";
        Distribute();
        Selected = item;
        _toasts.Success($"Added {item.Title}");
    }

    [RelayCommand]
    private async Task Delete()
    {
        if (Selected is not { } w) return;
        if (_settings.Current.ConfirmDeletes && !await _dialogs.ConfirmAsync("Remove from your list?", $"“{w.Title}” and its episode progress will be deleted.", "Remove", danger: true)) return;
        _dirty.Remove(w);
        await _store.DeleteAsync(w);
        All.Remove(w);
        Selected = null;
        Distribute();
    }

    [RelayCommand]
    private async Task PickPoster()
    {
        if (Selected is not { } show) return;
        // 2.0.0: Satchel's picture gallery first (or one from this computer, kept there too)
        var img = await PictureGallery.PickAsync(ImageService.CoverSize, true, "Watching");
        if (img != null) show.Poster = img;
    }

    [RelayCommand]
    private void OpenPage()
    {
        if (Selected is { Url.Length: > 0 } w) UiCommands.OpenUrl.Execute(w.Url);
    }

    public void Dispose()
    {
        _episodes.ShowsUpdated -= OnShowsUpdated;
        _saveTimer.Stop();
        _searchCts?.Cancel();
        if (Selected != null) Selected.PropertyChanged -= OnItemChanged;
    }
}
