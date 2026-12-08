using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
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

/// <summary>Game backlog and play tracker: status board, library grid, play sessions with a timer, Steam lookup.</summary>
public sealed partial class GamesViewModel : PageViewModel, IDisposable
{
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly WebService _web;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _clock;
    private readonly HashSet<Entity> _dirty = [];
    private List<PlaySession> _sessions = [];
    private bool _loaded;
    private CancellationTokenSource? _searchCts;

    public GamesViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings, WebService web)
    {
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _web = web;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _saveTimer.Tick += async (_, _) => await FlushAsync();
        _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += (_, _) => OnPropertyChanged(nameof(TimerText));
    }

    public override string Title => "Games";
    public ObservableCollection<Game> Games { get; } = [];
    public ObservableCollection<Game> Playing { get; } = [];
    public ObservableCollection<Game> Backlog { get; } = [];
    public ObservableCollection<Game> Wishlist { get; } = [];
    public ObservableCollection<Game> Completed { get; } = [];
    public ObservableCollection<Game> Dropped { get; } = [];
    public ObservableCollection<Game> LibraryItems { get; } = [];

    /// <summary>The board's columns: the five statuses, then your own categories (On hold, Co-op, Replay…).</summary>
    public ObservableCollection<GameColumn> Columns { get; } = [];
    /// <summary>The library's filter chips: All, Favourites, each status and each category.</summary>
    public ObservableCollection<Choice<string>> LibraryFilters { get; } = [];
    /// <summary>Where a game can go, in its details: the statuses and your categories.</summary>
    public ObservableCollection<Choice<string>> ColumnChoices { get; } = [];
    private List<GameCategory> _categories = [];

    /// <summary>Show only your favourite games (board and library).</summary>
    public bool FavoritesOnly
    {
        get => _settings.Current.GamesFavoritesOnly;
        set
        {
            if (value == _settings.Current.GamesFavoritesOnly) return;
            _settings.Current.GamesFavoritesOnly = value;
            OnPropertyChanged();
            Distribute();
        }
    }

    public int FavoriteCount => Games.Count(g => g.IsFavorite);
    public bool HasCategories => _categories.Count > 0;
    public ObservableCollection<PlaySession> Sessions { get; } = [];
    public ObservableCollection<GameSearchResult> SearchResults { get; } = [];

    [ObservableProperty] private Game? _selected;
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private string _libraryFilter = "All";
    [ObservableProperty] private bool _isAdding;
    [ObservableProperty] private string _addQuery = "";
    [ObservableProperty] private bool _isSearching;
    [ObservableProperty] private string _searchMessage = "";
    [ObservableProperty] private string _sessionMinutes = "";
    [ObservableProperty] private string _sessionNote = "";
    [ObservableProperty] private Game? _timerGame;
    [ObservableProperty] private DateTime _timerStart;

    public bool IsBoardView
    {
        get => _settings.Current.GamesView != "Library";
        set { _settings.Current.GamesView = value ? "Board" : "Library"; OnPropertyChanged(); OnPropertyChanged(nameof(IsLibraryView)); }
    }
    public bool IsLibraryView => !IsBoardView;
    public bool HasSelection => Selected != null;
    public bool IsEmpty => Games.Count == 0;
    public bool IsTimerRunning => TimerGame != null;
    public string TimerText => TimerGame == null ? "" : (DateTime.Now - TimerStart).ToString(@"h\:mm\:ss");
    public int CompletedThisYear => Games.Count(g => g.Status == GameStatus.Completed && (g.FinishedAt ?? g.UpdatedAt).Year == DateTime.Today.Year);
    public double HoursThisYear => Math.Round(_sessions.Where(s => s.Date.Year == DateTime.Today.Year).Sum(s => s.Minutes) / 60.0, 1);

    // The wishlist has a cart: the heart is for favourites now.
    public static IReadOnlyList<Choice<GameStatus>> Statuses { get; } =
    [
        new(GameStatus.Playing, "Playing", Glyphs.Play), new(GameStatus.Backlog, "Backlog", Glyphs.List), new(GameStatus.Wishlist, "Wishlist", Glyphs.Cart),
        new(GameStatus.Completed, "Completed", Glyphs.Completed), new(GameStatus.Dropped, "Dropped", Glyphs.Close)
    ];

    public static IReadOnlyList<string> Platforms { get; } = ["PC", "Steam Deck", "PlayStation 5", "PlayStation 4", "Xbox Series", "Nintendo Switch", "Mobile", "VR", "Retro"];

    partial void OnSearchTextChanged(string value) => ApplyLibrary();
    partial void OnLibraryFilterChanged(string value) => ApplyLibrary();
    partial void OnTimerGameChanged(Game? value) => OnPropertyChanged(nameof(IsTimerRunning));

    partial void OnSelectedChanged(Game? oldValue, Game? newValue)
    {
        if (oldValue != null) oldValue.PropertyChanged -= OnGameChanged;
        if (newValue != null) newValue.PropertyChanged += OnGameChanged;
        OnPropertyChanged(nameof(HasSelection));
        Sessions.Clear();
        if (newValue != null)
            foreach (var s in _sessions.Where(s => s.GameId == newValue.Id).OrderByDescending(s => s.Date).Take(40)) Sessions.Add(s);
        OnSelectedForSteam(newValue);
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded) await LoadAsync();
        if (parameter is int id && Games.FirstOrDefault(g => g.Id == id) is { } game) Selected = game;
        else if (parameter is "new") OpenAdd();
    }

    private async Task LoadAsync()
    {
        var (games, sessions, categories) = await _store.RunAsync(db => (
            db.Games.OrderBy(g => g.SortOrder).ToList(),
            db.PlaySessions.OrderBy(s => s.Date).ToList(),
            db.GameCategories.OrderBy(c => c.SortOrder).ToList()));
        Games.Clear();
        foreach (var g in games) Games.Add(g);
        _sessions = sessions;
        _categories = categories;
        _loaded = true;
        BuildColumns();
        Distribute();
    }

    private ObservableCollection<Game> StatusList(GameStatus status) => status switch
    {
        GameStatus.Playing => Playing,
        GameStatus.Backlog => Backlog,
        GameStatus.Wishlist => Wishlist,
        GameStatus.Completed => Completed,
        _ => Dropped
    };

    /// <summary>A status column's name: yours if you renamed it ("Finished" for Completed), else the built-in one.</summary>
    public string StatusTitle(GameStatus status) =>
        _settings.Current.GameColumnNames.TryGetValue(status.ToString(), out var name) && !string.IsNullOrWhiteSpace(name) ? name : Statuses.First(s => s.Value == status).Label;

    private HashSet<string> HiddenStatuses => PrivacyState.ParseTabs(_settings.Current.GamesHiddenColumns);

    /// <summary>Built-in columns left off the board (shown again from the header).</summary>
    public ObservableCollection<Choice<string>> HiddenColumns { get; } = [];
    public bool HasHiddenColumns => HiddenColumns.Count > 0;
    public string HiddenColumnsText => HiddenColumns.Count == 1 ? "1 hidden column" : $"{HiddenColumns.Count} hidden columns";

    /// <summary>The five status columns (less the ones you hid), then a column for each category of your own.</summary>
    private void BuildColumns()
    {
        Columns.Clear();
        ColumnChoices.Clear();
        HiddenColumns.Clear();
        var hidden = HiddenStatuses;
        foreach (var s in Statuses)
        {
            var title = StatusTitle(s.Value);
            if (hidden.Contains(s.Value.ToString())) HiddenColumns.Add(new Choice<string>(s.Value.ToString(), title, s.Glyph));
            else Columns.Add(new GameColumn(s.Value.ToString(), title, s.Glyph ?? Glyphs.Game, s.Value == GameStatus.Completed ? "green" : null, StatusList(s.Value), null, s.Value)
            {
                IsRenamed = title != s.Label, BuiltInTitle = s.Label
            });
            ColumnChoices.Add(new Choice<string>(s.Value.ToString(), title, s.Glyph));
        }
        OnPropertyChanged(nameof(HasHiddenColumns));
        OnPropertyChanged(nameof(HiddenColumnsText));
        foreach (var c in _categories)
        {
            Columns.Add(new GameColumn(c.Key, c.Name, string.IsNullOrEmpty(c.Icon) ? Glyphs.Tag : c.Icon, c.Color, [], c, null));
            ColumnChoices.Add(new Choice<string>(c.Key, c.Name, string.IsNullOrEmpty(c.Icon) ? Glyphs.Tag : c.Icon));
        }
        LibraryFilters.Clear();
        LibraryFilters.Add(new Choice<string>("All", "All"));
        LibraryFilters.Add(new Choice<string>("Favorites", "Favourites", Glyphs.HeartFilled));
        foreach (var choice in ColumnChoices) LibraryFilters.Add(choice);
        if (!LibraryFilters.Any(f => f.Value == LibraryFilter)) LibraryFilter = "All";
        OnPropertyChanged(nameof(HasCategories));
    }

    /// <summary>
    /// The column a game is in: its category of your own when it has one (and it still exists), otherwise its status — null
    /// when that status column is hidden (the game is in the library only).
    /// </summary>
    private GameColumn? ColumnOf(Game g) =>
        g.CategoryId is int id && Columns.FirstOrDefault(c => c.Category?.Id == id) is { } custom ? custom : Columns.FirstOrDefault(c => c.Status == g.Status);

    private void Distribute()
    {
        foreach (var column in Columns) column.Items.Clear();
        // A hidden status column's list is emptied too (its games are in the library).
        foreach (var s in Statuses.Where(s => Columns.All(c => c.Status != s.Value))) StatusList(s.Value).Clear();
        foreach (var g in Games.OrderBy(g => g.SortOrder))
        {
            var column = ColumnOf(g);
            g.ColumnTitle = column?.Title ?? StatusTitle(g.Status);
            if (column == null || (FavoritesOnly && !g.IsFavorite)) continue;
            column.Items.Add(g);
        }
        foreach (var column in Columns) column.Refresh();
        ApplyLibrary();
        RaiseStats();
    }

    private void ApplyLibrary()
    {
        var q = SearchText.Trim();
        IEnumerable<Game> items = Games;
        if (FavoritesOnly || LibraryFilter == "Favorites") items = items.Where(g => g.IsFavorite);
        if (GameCategory.IdOf(LibraryFilter) is int categoryId) items = items.Where(g => g.CategoryId == categoryId);
        // A status shows the games in that column (not the ones you moved into a category of your own).
        else if (Enum.TryParse<GameStatus>(LibraryFilter, out var status)) items = items.Where(g => (ColumnOf(g)?.Status ?? (g.CategoryId == null ? g.Status : null)) == status);
        if (q.Length > 0) items = items.Where(g => g.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase) || g.Platform.Contains(q, StringComparison.CurrentCultureIgnoreCase) || g.Genre.Contains(q, StringComparison.CurrentCultureIgnoreCase));
        LibraryItems.Clear();
        foreach (var g in items.OrderByDescending(g => g.LastPlayedAt ?? g.CreatedAt)) LibraryItems.Add(g);
    }

    private void RaiseStats()
    {
        OnPropertyChanged(nameof(CompletedThisYear));
        OnPropertyChanged(nameof(HoursThisYear));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(FavoriteCount));
    }

    private void OnGameChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not Game g || e.PropertyName is nameof(Game.UpdatedAt) or nameof(Game.HoursText) or nameof(Game.StatusText)
            or nameof(Game.ColumnKey) or nameof(Game.ColumnTitle)) return;
        if (e.PropertyName == nameof(Game.Status)) StatusChanged(g);
        if (e.PropertyName == nameof(Game.CategoryId)) Distribute();
        if (e.PropertyName == nameof(Game.IsFavorite) && FavoritesOnly) Distribute();
        MarkDirty(g);
    }

    private void StatusChanged(Game g)
    {
        if (g.Status == GameStatus.Playing) g.StartedAt ??= DateTime.Today;
        if (g.Status == GameStatus.Completed) { g.FinishedAt ??= DateTime.Today; if (g.Completion < 100) g.Completion = Math.Max(g.Completion, 100); }
        Distribute();
    }

    private void MarkDirty(Entity e)
    {
        _dirty.Add(e);
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public override async Task FlushAsync()
    {
        _saveTimer.Stop();
        if (_dirty.Count == 0) return;
        var batch = _dirty.ToList();
        _dirty.Clear();
        foreach (var e in batch) e.UpdatedAt = DateTime.Now;
        await _store.RunAsync(db => { db.UpdateRange(batch); db.SaveChanges(); });
    }

    public override void OnNewShortcut() => OpenAdd();

    // ----- board / selection -----

    [RelayCommand]
    private void Select(Game? game) => Selected = game;

    [RelayCommand]
    private void CloseDetail() => Selected = null;

    [RelayCommand]
    private void SetLibraryFilter(string? filter) => LibraryFilter = filter ?? "All";

    [RelayCommand]
    private void ShowBoard() => IsBoardView = true;

    [RelayCommand]
    private void ShowLibrary() => IsBoardView = false;

    [RelayCommand]
    private async Task Reorder(ReorderEventArgs? args)
    {
        if (args == null) return;
        if (args.Item is Game moved && args.ChangedList && args.TargetTag is string tag)
        {
            moved.PropertyChanged -= OnGameChanged;
            await MoveToColumnCoreAsync(moved, tag);
            if (ReferenceEquals(moved, Selected)) moved.PropertyChanged += OnGameChanged;
        }
        var changed = new List<Game>();
        foreach (var column in Columns)
        {
            int i = 0;
            foreach (var g in column.Items) { g.SortOrder = i++; changed.Add(g); }
            column.Refresh();
        }
        await _store.SaveOrderAsync(changed, g => g.SortOrder);
        ApplyLibrary();
        RaiseStats();
    }

    /// <summary>
    /// Puts a game in a column: a status ("Playing", "Completed"…) or a category of your own ("cat:12"). A category keeps the
    /// game's status, so it still counts as finished, playing and so on.
    /// </summary>
    private async Task MoveToColumnCoreAsync(Game game, string key)
    {
        if (GameCategory.IdOf(key) is int categoryId)
        {
            if (game.CategoryId == categoryId) return;
            game.CategoryId = categoryId;
        }
        else if (Enum.TryParse<GameStatus>(key, out var status))
        {
            game.CategoryId = null;
            if (game.Status != status)
            {
                game.Status = status;
                if (status == GameStatus.Playing) game.StartedAt ??= DateTime.Today;
                if (status == GameStatus.Completed) game.FinishedAt ??= DateTime.Today;
                if (status == GameStatus.Completed) _toasts.Success($"Completed {game.Title} 🏆");
            }
        }
        else return;
        game.ColumnTitle = ColumnOf(game)?.Title ?? StatusTitle(game.Status);
        await _store.UpdateAsync(game);
    }

    [RelayCommand]
    private void SetStatus(GameStatus status)
    {
        if (Selected != null) Selected.Status = status;
    }

    /// <summary>The details' column chips: a status or one of your categories.</summary>
    [RelayCommand]
    private async Task SetColumn(string? key)
    {
        if (Selected is not { } g || key == null || key == g.ColumnKey) return;
        g.PropertyChanged -= OnGameChanged;
        await MoveToColumnCoreAsync(g, key);
        if (key == nameof(GameStatus.Completed) && g.Completion < 100) g.Completion = 100;
        g.PropertyChanged += OnGameChanged;
        Distribute();
    }

    // ----- favourites -----

    [RelayCommand]
    private async Task ToggleFavorite(Game? game)
    {
        game ??= Selected;
        if (game == null) return;
        bool watching = ReferenceEquals(game, Selected);
        if (watching) game.PropertyChanged -= OnGameChanged;
        game.IsFavorite = !game.IsFavorite;
        if (watching) game.PropertyChanged += OnGameChanged;
        await _store.UpdateAsync(game);
        if (FavoritesOnly || LibraryFilter == "Favorites") Distribute();
        else RaiseStats();
        _toasts.Show(game.IsFavorite ? $"{game.Title} is a favourite ♥" : $"{game.Title} is no longer a favourite", ToastKind.Success, durationMs: 1600);
    }

    [RelayCommand]
    private void ToggleFavoritesOnly() => FavoritesOnly = !FavoritesOnly;

    // ----- categories of your own (extra board columns) -----

    private string? CategoryNameProblem(string name, GameCategory? except) =>
        Statuses.Any(s => string.Equals(s.Label, name, StringComparison.CurrentCultureIgnoreCase))
            ? $"“{name}” is already a column." :
        _categories.Any(c => !ReferenceEquals(c, except) && string.Equals(c.Name, name, StringComparison.CurrentCultureIgnoreCase))
            ? $"You already have a category called “{name}”." : null;

    // ----- the built-in columns: rename, hide, show -----

    [RelayCommand]
    private async Task RenameColumn(GameColumn? column)
    {
        if (column?.Status is not { } status) return;
        var builtIn = Statuses.First(s => s.Value == status).Label;
        var name = await _dialogs.PromptAsync("Rename the column", $"Your own name for “{builtIn}” — leave it empty for the built-in name. The games keep their status.",
            column.Title == builtIn ? "" : column.Title, builtIn, "Rename", allowEmpty: true);
        if (name == null) return;
        SetColumnName(status, name.Trim());
    }

    [RelayCommand]
    private void ResetColumnName(GameColumn? column)
    {
        if (column?.Status is { } status) SetColumnName(status, "");
    }

    private void SetColumnName(GameStatus status, string name)
    {
        var names = new Dictionary<string, string>(_settings.Current.GameColumnNames);
        if (name.Length == 0 || name == Statuses.First(s => s.Value == status).Label) names.Remove(status.ToString());
        else names[status.ToString()] = name;
        _settings.Current.GameColumnNames = names;
        _settings.ScheduleSave();
        BuildColumns();
        Distribute();
    }

    [RelayCommand]
    private void HideColumn(GameColumn? column)
    {
        if (column?.Status is not { } status) return;
        if (Columns.Count(c => !c.IsCustom) <= 1) { _toasts.Info("One status column stays on the board"); return; }
        int count = Games.Count(g => g.Status == status && g.CategoryId == null);
        SetHidden(status.ToString(), true);
        _toasts.Show(count == 0 ? $"“{column.Title}” is off the board" : $"“{column.Title}” is off the board — its {count} game{(count == 1 ? " is" : "s are")} still in the library",
            ToastKind.Info, "Undo", () => SetHidden(status.ToString(), false), 6000);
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
        // In the built-in order, so the setting reads the same however it was reached.
        _settings.Current.GamesHiddenColumns = string.Join(",", Statuses.Select(s => s.Value.ToString()).Where(hidden.Contains));
        _settings.ScheduleSave();
        BuildColumns();
        Distribute();
    }

    [RelayCommand]
    private async Task NewCategory()
    {
        var colors = new[] { "teal", "amber", "sky", "rose", "green", "orange", "blue", "red" };
        var dialog = new ViewModels.Dialogs.CategoryDialogViewModel("New category",
            "A column of your own on the board — On hold, Co-op, Replay, Retro… Drag games into it; they keep their status.",
            "e.g. On hold, Co-op, Replay", ViewModels.Dialogs.CategoryDialogViewModel.GameIcons, color: colors[_categories.Count % colors.Length],
            validate: name => CategoryNameProblem(name, null));
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        var category = new GameCategory
        {
            Name = dialog.Name, Icon = dialog.Icon, Color = dialog.Color,
            SortOrder = _categories.Count == 0 ? 0 : _categories.Max(c => c.SortOrder) + 1
        };
        await _store.AddAsync(category);
        _categories.Add(category);
        BuildColumns();
        Distribute();
        IsBoardView = true;
        _toasts.Success($"“{category.Name}” added to the board — drag games into it");
    }

    [RelayCommand]
    private async Task EditCategory(GameColumn? column)
    {
        if (column?.Category is not { } c) return;
        var dialog = new ViewModels.Dialogs.CategoryDialogViewModel("Edit category", "Deleting it puts its games back in their status columns.",
            "Category name", ViewModels.Dialogs.CategoryDialogViewModel.GameIcons, c.Name, c.Icon, c.Color, "Delete category", name => CategoryNameProblem(name, c));
        var result = await _dialogs.ShowAsync(dialog);
        if (result is "delete") { await DeleteCategory(column); return; }
        if (result is not true) return;
        c.Name = dialog.Name;
        c.Icon = dialog.Icon;
        c.Color = dialog.Color;
        await _store.UpdateAsync(c);
        BuildColumns();
        Distribute();
    }

    [RelayCommand]
    private async Task DeleteCategory(GameColumn? column)
    {
        if (column?.Category is not { } c) return;
        var games = Games.Where(g => g.CategoryId == c.Id).ToList();
        if (_settings.Current.ConfirmDeletes && !await _dialogs.ConfirmAsync($"Delete “{c.Name}”?",
                games.Count == 0 ? "The column goes; nothing else changes." :
                $"{(games.Count == 1 ? "Its game goes" : $"Its {games.Count} games go")} back to {(games.Count == 1 ? "its" : "their")} status column — nothing is deleted.",
                "Delete category", danger: true)) return;
        foreach (var g in games) g.CategoryId = null;
        // one entry in Recently deleted: putting the category back puts its games back in it
        int cid = c.Id;
        await _store.BinAsync(c, db =>
        {
            db.Games.IgnoreQueryFilters().Where(x => x.CategoryId == cid).ExecuteUpdate(s => s.SetProperty(x => x.CategoryId, (int?)null));
            db.Remove(c);
            db.SaveChanges();
        });
        _categories.Remove(c);
        if (LibraryFilter == c.Key) LibraryFilter = "All";
        BuildColumns();
        Distribute();
    }

    [RelayCommand]
    private async Task MoveCategoryLeft(GameColumn? column) => await MoveCategoryAsync(column, -1);

    [RelayCommand]
    private async Task MoveCategoryRight(GameColumn? column) => await MoveCategoryAsync(column, +1);

    private async Task MoveCategoryAsync(GameColumn? column, int delta)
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

    /// <summary>A card's menu → Move to: any status or category.</summary>
    [RelayCommand]
    private async Task MoveGameTo(Game? game)
    {
        if (game == null) return;
        var options = Columns.Select(c => new ViewModels.Dialogs.PickOption(c.Title, c.IsCustom ? "Your category" : "Status", c.Glyph, c.Key, c.ColorKey ?? "slate")).ToList();
        if (await _dialogs.ShowAsync(new ViewModels.Dialogs.PickDialogViewModel($"Move {game.Title} to…", null, options)) is not ViewModels.Dialogs.PickOption { Value: string key }) return;
        bool watching = ReferenceEquals(game, Selected);
        if (watching) game.PropertyChanged -= OnGameChanged;
        await MoveToColumnCoreAsync(game, key);
        if (watching) game.PropertyChanged += OnGameChanged;
        Distribute();
    }

    [RelayCommand]
    private void SetRating(string? value)
    {
        if (Selected == null || !int.TryParse(value, out var r)) return;
        Selected.Rating = Selected.Rating == r ? 0 : r;
    }

    [RelayCommand]
    private void SetPlatform(string? platform)
    {
        if (Selected != null && platform != null) Selected.Platform = platform;
    }

    [RelayCommand]
    private async Task PickCover()
    {
        if (Selected is not { } game) return;
        // 2.0.0: Satchel's picture gallery first (or one from this computer, kept there too)
        var img = await PictureGallery.PickAsync(ImageService.CoverSize, true, "Games");
        if (img != null) game.Cover = img;
    }

    [RelayCommand]
    private void PasteCover()
    {
        if (Selected == null) return;
        var img = ImageService.FromClipboard(ImageService.CoverSize, photo: true);
        if (img != null) Selected.Cover = img;
        else _toasts.Info("Copy an image first");
    }

    [RelayCommand]
    private void OpenStore()
    {
        if (Selected is { StoreUrl.Length: > 0 } g) UiCommands.OpenUrl.Execute(g.StoreUrl);
    }

    [RelayCommand]
    private async Task DeleteGame()
    {
        if (Selected is not { } g) return;
        if (_settings.Current.ConfirmDeletes && !await _dialogs.ConfirmAsync("Remove game?", $"“{g.Title}” and its play sessions will be deleted.", "Remove", danger: true)) return;
        if (ReferenceEquals(TimerGame, g)) StopTimerCore(save: false);
        _dirty.Remove(g);
        await _store.DeleteAsync(g);
        Games.Remove(g);
        _sessions.RemoveAll(s => s.GameId == g.Id);
        Selected = null;
        Distribute();
    }

    // ----- sessions & timer -----

    [RelayCommand]
    private async Task LogSession()
    {
        if (Selected is not { } g) return;
        if (!int.TryParse(SessionMinutes.Trim(), out var minutes) || minutes <= 0)
        {
            _toasts.Info("Enter the minutes you played");
            return;
        }
        await AddSessionAsync(g, minutes, SessionNote.Trim());
        SessionMinutes = "";
        SessionNote = "";
    }

    private async Task AddSessionAsync(Game g, int minutes, string note)
    {
        var session = new PlaySession { GameId = g.Id, Date = DateTime.Now, Minutes = minutes, Note = note };
        await _store.AddAsync(session);
        _sessions.Add(session);
        if (ReferenceEquals(Selected, g)) Sessions.Insert(0, session);
        g.Hours = Math.Round(g.Hours + minutes / 60.0, 2);
        g.LastPlayedAt = DateTime.Now;
        if (g.Status is GameStatus.Backlog or GameStatus.Wishlist) g.Status = GameStatus.Playing;
        MarkDirty(g);
        await FlushAsync();
        RaiseStats();
    }

    [RelayCommand]
    private void StartTimer(Game? game)
    {
        game ??= Selected;
        if (game == null) return;
        if (TimerGame != null) StopTimerCore(save: true);
        TimerGame = game;
        TimerStart = DateTime.Now;
        _clock.Start();
        OnPropertyChanged(nameof(TimerText));
        _toasts.Info($"Session started — {game.Title}");
    }

    [RelayCommand]
    private void StopTimer() => StopTimerCore(save: true);

    private async void StopTimerCore(bool save)
    {
        if (TimerGame is not { } g) return;
        var minutes = (int)Math.Round((DateTime.Now - TimerStart).TotalMinutes);
        TimerGame = null;
        _clock.Stop();
        OnPropertyChanged(nameof(TimerText));
        if (!save) return;
        if (minutes < 1) { _toasts.Info("Session too short to log"); return; }
        await AddSessionAsync(g, minutes, "");
        _toasts.Success($"Logged {minutes} min of {g.Title}");
    }

    // ----- adding games -----

    [RelayCommand]
    private void OpenAdd()
    {
        IsAdding = true;
        SearchMessage = _web.IsAvailable ? "Search the Steam store for cover art — or add any game by hand." : "Offline: type the title and add it by hand.";
    }

    [RelayCommand]
    private void CloseAdd()
    {
        IsAdding = false;
        _searchCts?.Cancel();
        SearchResults.Clear();
    }

    [RelayCommand]
    private async Task Search()
    {
        var q = AddQuery.Trim();
        if (q.Length < 2) return;
        if (!_web.IsAvailable) { SearchMessage = "You're offline — add the game by hand."; return; }
        _searchCts?.Cancel();
        var cts = _searchCts = new CancellationTokenSource();
        IsSearching = true;
        SearchResults.Clear();
        SearchMessage = "Searching…";
        try
        {
            var json = await _web.GetStringAsync($"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(q)}&l=english&cc=US", cts.Token);
            if (cts.IsCancellationRequested) return;
            var results = new List<GameSearchResult>();
            if (json != null)
            {
                try
                {
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("items", out var items))
                        foreach (var it in items.EnumerateArray())
                        {
                            var name = it.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                            var id = it.TryGetProperty("id", out var i) && i.TryGetInt32(out var v) ? v : 0;
                            var thumb = it.TryGetProperty("tiny_image", out var t) ? t.GetString() ?? "" : "";
                            if (name.Length > 0 && id > 0) results.Add(new GameSearchResult(name, id, thumb));
                        }
                }
                catch (JsonException) { }
            }
            foreach (var r in results) SearchResults.Add(r);
            SearchMessage = results.Count == 0 ? "Nothing found on Steam — add it by hand (any platform works)." : "";
            foreach (var r in results)
            {
                if (r.ThumbUrl.Length == 0) continue;
                var bytes = await _web.GetBytesAsync(r.ThumbUrl, ct: cts.Token);
                if (cts.IsCancellationRequested) return;
                if (bytes != null) r.Thumb = ImageService.ToBitmap(bytes, 160);
            }
        }
        finally
        {
            if (ReferenceEquals(_searchCts, cts)) IsSearching = false;
        }
    }

    [RelayCommand]
    private async Task AddResult(GameSearchResult? r)
    {
        if (r == null) return;
        var game = new Game
        {
            Title = r.Name, SteamAppId = r.AppId, Platform = "PC", StoreUrl = $"https://store.steampowered.com/app/{r.AppId}",
            Status = GameStatus.Backlog, Color = RandomColor(), SortOrder = Backlog.Count
        };
        game.Cover = await _web.GetImageAsync($"https://cdn.akamai.steamstatic.com/steam/apps/{r.AppId}/library_600x900.jpg", ImageService.CoverSize)
                     ?? await _web.GetImageAsync($"https://cdn.akamai.steamstatic.com/steam/apps/{r.AppId}/header.jpg", ImageService.CoverSize);
        var details = await _web.GetStringAsync($"https://store.steampowered.com/api/appdetails?appids={r.AppId}&l=english");
        if (details != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(details);
                if (doc.RootElement.TryGetProperty(r.AppId.ToString(), out var app) && app.TryGetProperty("data", out var data))
                {
                    if (data.TryGetProperty("genres", out var genres))
                        game.Genre = string.Join(", ", genres.EnumerateArray().Select(gn => gn.TryGetProperty("description", out var d) ? d.GetString() : null).Where(s => s != null).Take(3));
                }
            }
            catch (JsonException) { }
        }
        await AddGameAsync(game);
    }

    [RelayCommand]
    private async Task AddManual()
    {
        var title = AddQuery.Trim();
        if (title.Length == 0) title = await _dialogs.PromptAsync("Add a game", null, "", "Title", "Add") ?? "";
        if (string.IsNullOrWhiteSpace(title)) return;
        await AddGameAsync(new Game { Title = title.Trim(), Status = GameStatus.Backlog, Color = RandomColor(), SortOrder = Backlog.Count });
    }

    private static string RandomColor() => Palettes.Tags[Random.Shared.Next(Math.Min(10, Palettes.Tags.Count))].Key;

    private async Task AddGameAsync(Game game)
    {
        await _store.AddAsync(game);
        Games.Add(game);
        CloseAdd();
        AddQuery = "";
        Distribute();
        Selected = game;
        _toasts.Success($"Added {game.Title}");
    }

    [RelayCommand]
    private void ClearSearch() => SearchText = "";

    public void Dispose()
    {
        _saveTimer.Stop();
        _clock.Stop();
        _searchCts?.Cancel();
        if (Selected != null) Selected.PropertyChanged -= OnGameChanged;
    }
}

/// <summary>A column on the Games board: one of the five statuses, or a category of your own.</summary>
public sealed partial class GameColumn(string key, string title, string glyph, string? colorKey, ObservableCollection<Game> items, GameCategory? category, GameStatus? status)
    : ObservableObject
{
    /// <summary>The status name, or "cat:&lt;id&gt;" (also the drag-and-drop tag of the column's list).</summary>
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Glyph { get; } = glyph;
    public string? ColorKey { get; } = colorKey;
    public ObservableCollection<Game> Items { get; } = items;
    public GameCategory? Category { get; } = category;
    public GameStatus? Status { get; } = status;
    public bool IsCustom => Category != null;
    /// <summary>A built-in column with a name of your own (its menu offers the built-in name back).</summary>
    public bool IsRenamed { get; init; }
    public string BuiltInTitle { get; init; } = "";
    public string ResetText => $"Back to “{BuiltInTitle}”";
    public bool IsPrivate => Category?.IsPrivate ?? false;
    public int Count => Items.Count;
    public void Refresh() => OnPropertyChanged(nameof(Count));
}

public sealed partial class GameSearchResult(string name, int appId, string thumbUrl) : ObservableObject
{
    public string Name { get; } = name;
    public int AppId { get; } = appId;
    public string ThumbUrl { get; } = thumbUrl;
    [ObservableProperty] private BitmapSource? _thumb;
}
