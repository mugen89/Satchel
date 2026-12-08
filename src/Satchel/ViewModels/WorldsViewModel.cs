using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>A kind in the side list (null = every page), with how many pages it has.</summary>
public sealed partial class WorldKindRow : ObservableObject
{
    public WorldKind? Kind { get; init; }
    public string Name => Kind?.Plural ?? "All pages";
    public string Glyph => Kind?.Glyph ?? Glyphs.Tiles;
    public string Color => Kind?.Color ?? "slate";
    [ObservableProperty] private int _count;
    [ObservableProperty] private bool _isCurrent;
}

/// <summary>Pages of one kind, under its heading.</summary>
public sealed class WorldPageGroup
{
    public required WorldKind Kind { get; init; }
    public required IReadOnlyList<WorldPage> Pages { get; init; }
    public string Heading => Kind.Plural;
    public int Count => Pages.Count;
}

/// <summary>One of the open page's details ("Role": "Hero").</summary>
public sealed partial class WorldFieldRow : ObservableObject
{
    private readonly WorldPage _page;

    public WorldFieldRow(WorldPage page, string name)
    {
        _page = page;
        Name = name;
        _value = page.Fields.GetValueOrDefault(name, "");
    }

    public string Name { get; }
    [ObservableProperty] private string _value;
    partial void OnValueChanged(string value) => _page.SetField(Name, value);
}

/// <summary>A relation of the open page, read as a sentence the same way on both pages: "Wren · apprentice of · Old Tamsin".</summary>
public sealed class WorldRelationRow
{
    public required WorldRelation Relation { get; init; }
    public required WorldPage From { get; init; }
    public required WorldPage To { get; init; }
    /// <summary>The page at the other end (a click opens it).</summary>
    public required WorldPage Other { get; init; }
    public string Label => Relation.Label;
}

/// <summary>
/// Worlds (1.5.6): a shelf of worlds; inside one, its pages by kind (cards), the open page (details, picture, rich text with
/// [[links]], relations, Linked from), the relations graph and the game design document. Edits save after a pause; a page
/// from the list has no rich text or big picture until it opens, and only then are those saved (<see cref="WorldService"/>).
/// </summary>
public sealed partial class WorldsViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly WorldService _worlds;
    private readonly LinkService _links;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly PrivacyService _privacy;
    private readonly DispatcherTimer _timer;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private readonly HashSet<WorldPage> _dirtyPages = [];
    /// <summary>The page objects whose rich text and picture were read — only theirs are saved. Objects, not ids: a reload brings
    /// new objects for the same pages without their text, and saving one of those as "read" would write an empty text over it.</summary>
    private readonly HashSet<WorldPage> _bodies = [];
    private readonly HashSet<WorldPage> _pictures = [];
    private bool _worldDirty, _coverDirty, _titlesChanged, _quiet, _loaded, _disposed;
    private List<WorldPage> _pages = [];
    private List<WorldRelation> _relations = [];

    public WorldsViewModel(INavigator nav, WorldService worlds, LinkService links, DialogService dialogs, ToastService toasts, PrivacyService privacy)
    {
        _nav = nav;
        _worlds = worlds;
        _links = links;
        _dialogs = dialogs;
        _toasts = toasts;
        _privacy = privacy;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _timer.Tick += async (_, _) =>
        {
            _timer.Stop();
            await SaveAsync();
        };
        Kinds = [new WorldKindRow { IsCurrent = true }, .. WorldKinds.All.Where(k => k.Kind != WorldPageKind.Design).Select(k => new WorldKindRow { Kind = k })];
        _kind = Kinds[0];
        _privacy.ItemChanged += OnPrivacyChanged;
    }

    public override string Title => "Worlds";

    public ObservableCollection<WorldCard> Shelf { get; } = [];
    public IReadOnlyList<WorldKindRow> Kinds { get; }
    public ObservableCollection<WorldPageGroup> Groups { get; } = [];
    public ObservableCollection<WorldFieldRow> Fields { get; } = [];
    public ObservableCollection<WorldRelationRow> Relations { get; } = [];

    /// <summary>The open world (null: the shelf).</summary>
    [ObservableProperty] private World? _world;
    [ObservableProperty] private WorldKindRow _kind;
    [ObservableProperty] private string _search = "";
    /// <summary>The open page.</summary>
    [ObservableProperty] private WorldPage? _page;
    /// <summary>"pages", "relations" or "design".</summary>
    [ObservableProperty] private string _view = "pages";
    [ObservableProperty] private LinkGraphData? _graph;
    [ObservableProperty] private string? _graphSelected;
    /// <summary>The world's game design document (null until started).</summary>
    [ObservableProperty] private WorldPage? _design;
    [ObservableProperty] private WorldPage? _relationTarget;
    [ObservableProperty] private string _relationLabel = "";

    public bool IsShelf => World == null;
    public bool InWorld => World != null;
    public bool HasWorlds => Shelf.Count > 0;
    public bool IsPagesView => View == "pages";
    public bool IsRelationsView => View == "relations";
    public bool IsDesignView => View == "design";
    public bool HasPage => Page != null;
    public bool HasDesign => Design != null;
    public bool HasRelations => Relations.Count > 0;
    public bool HasFields => Fields.Count > 0;
    public bool IsEmptyWorld => InWorld && _pages.All(p => p.Kind == WorldPageKind.Design);
    public bool NothingFound => InWorld && !IsEmptyWorld && Groups.Count == 0;
    public bool GraphIsEmpty => Graph is { Edges.Count: 0 };
    public IReadOnlyList<WorldPage> Pages => _pages;
    public IReadOnlyList<WorldPage> RelationTargets =>
        Page == null ? [] : _pages.Where(p => p.Kind != WorldPageKind.Design && p.Id != Page.Id).OrderBy(p => p.DisplayTitle, StringComparer.CurrentCultureIgnoreCase).ToList();
    public string[] RelationNames => WorldKinds.RelationNames;
    public IReadOnlyList<WorldKind> NewKinds { get; } = WorldKinds.All.Where(k => k.Kind != WorldPageKind.Design).ToList();
    public IReadOnlyList<WorldKind> PageKinds => NewKinds;
    public static IReadOnlyList<string> Colors { get; } = ["teal", "sky", "blue", "cyan", "green", "lime", "amber", "orange", "red", "rose", "brown", "slate"];
    public static IReadOnlyList<string> Icons { get; } =
        [Glyphs.World, Glyphs.Globe, Glyphs.Game, Glyphs.MapPin, Glyphs.Shield, Glyphs.Diamond, Glyphs.Lightbulb, Glyphs.Book, Glyphs.Flag, Glyphs.Star, Glyphs.Bug, Glyphs.Target];

    public string WorldStats
    {
        get
        {
            if (World == null) return "";
            var pages = _pages.Count(p => p.Kind != WorldPageKind.Design);
            return pages == 0 ? "No pages yet" : $"{pages} page{(pages == 1 ? "" : "s")} · {_relations.Count} relation{(_relations.Count == 1 ? "" : "s")}";
        }
    }

    /// <summary>The view pushes what's typed in its editors into the pages (before a save).</summary>
    public event Action? FlushRequested;
    /// <summary>A new page: the view puts the caret in its title.</summary>
    public event Action? TitleFocusRequested;
    public event Action? FitRequested;
    /// <summary>The last export's Library document (tests).</summary>
    public int? LastExportId { get; private set; }

    public override object? ReloadParameter => Page != null ? $"page:{Page.Id}" : World != null ? $"world:{World.Id}" : null;

    partial void OnWorldChanged(World? oldValue, World? newValue)
    {
        if (oldValue != null) oldValue.PropertyChanged -= OnWorldEdited;
        if (newValue != null) newValue.PropertyChanged += OnWorldEdited;
        OnPropertyChanged(nameof(IsShelf));
        OnPropertyChanged(nameof(InWorld));
        OnPropertyChanged(nameof(WorldStats));
        OnPropertyChanged(nameof(IsEmptyWorld));
    }

    partial void OnKindChanged(WorldKindRow value)
    {
        foreach (var row in Kinds) row.IsCurrent = ReferenceEquals(row, value);
        Apply();
    }

    partial void OnSearchChanged(string value) => Apply();

    partial void OnPageChanged(WorldPage? value)
    {
        BuildFields();
        BuildRelations();
        RelationTarget = null;
        RelationLabel = "";
        OnPropertyChanged(nameof(HasPage));
        OnPropertyChanged(nameof(RelationTargets));
    }

    partial void OnViewChanged(string value)
    {
        OnPropertyChanged(nameof(IsPagesView));
        OnPropertyChanged(nameof(IsRelationsView));
        OnPropertyChanged(nameof(IsDesignView));
    }

    partial void OnDesignChanged(WorldPage? value) => OnPropertyChanged(nameof(HasDesign));
    partial void OnGraphChanged(LinkGraphData? value) => OnPropertyChanged(nameof(GraphIsEmpty));

    // ----- opening -----

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded) await LoadShelfAsync();
        switch (parameter)
        {
            case "new": await NewWorld(); break;
            case "example": await TryExample(); break;
            case string s when s.StartsWith("world:", StringComparison.Ordinal) && int.TryParse(s[6..], out var worldId):
                await OpenWorldAsync(worldId);
                break;
            case string s when s.StartsWith("page:", StringComparison.Ordinal) && int.TryParse(s[5..], out var pageId):
                await OpenPageByIdAsync(pageId);
                break;
            case int id: await OpenWorldAsync(id); break;
        }
    }

    public override async Task OnNavigatedFromAsync() => await SaveAsync();

    public override Task FlushAsync() => SaveAsync();

    public override void OnNewShortcut()
    {
        if (InWorld) _ = NewPage(null);
        else _ = NewWorld();
    }

    public override bool OnEscape()
    {
        if (Page != null) { _ = ClosePage(); return true; }
        if (InWorld && View != "pages") { _ = SetView("pages"); return true; }
        if (Search.Length > 0) { Search = ""; return true; }
        if (InWorld) { _ = CloseWorld(); return true; }
        return false;
    }

    private async Task LoadShelfAsync()
    {
        var cards = await _worlds.ShelfAsync();
        Shelf.Clear();
        foreach (var c in cards) Shelf.Add(c);
        _loaded = true;
        OnPropertyChanged(nameof(HasWorlds));
    }

    [RelayCommand]
    private Task OpenWorld(WorldCard? card) => card == null ? Task.CompletedTask : OpenWorldAsync(card.World.Id);

    public async Task OpenWorldAsync(int id)
    {
        await SaveAsync();
        if (World?.Id == id) return;
        var card = Shelf.FirstOrDefault(c => c.World.Id == id);
        if (card == null)
        {
            await LoadShelfAsync();
            card = Shelf.FirstOrDefault(c => c.World.Id == id);
        }
        if (card == null) return;
        Page = null;
        _bodies.Clear();
        _pictures.Clear();
        World = card.World;
        View = "pages";
        Search = "";
        Kind = Kinds[0];
        await ReloadWorldAsync();
    }

    private async Task OpenPageByIdAsync(int pageId)
    {
        if (await _worlds.WorldOfAsync(pageId) is not int worldId) return;
        await OpenWorldAsync(worldId);
        if (_pages.FirstOrDefault(p => p.Id == pageId) is { } page) await OpenPage(page);
    }

    private async Task ReloadWorldAsync()
    {
        if (World is not { } world) return;
        // what's pending goes to the old objects first: the new ones come without their text
        await SaveAsync();
        IsLoading = true;
        try
        {
            var pages = await _worlds.PagesAsync(world.Id);
            var relations = await _worlds.RelationsAsync(world.Id);
            if (World?.Id != world.Id) return;
            foreach (var p in _pages) p.PropertyChanged -= OnPageEdited;
            _bodies.Clear();
            _pictures.Clear();
            _pages = pages;
            _relations = relations;
            foreach (var p in _pages) p.PropertyChanged += OnPageEdited;
            var design = _pages.FirstOrDefault(p => p.Kind == WorldPageKind.Design);
            if (design != null) await LoadBodyAsync(design);
            Design = design;
            if (Page != null)
            {
                var again = _pages.FirstOrDefault(p => p.Id == Page.Id);
                if (again != null) await LoadBodyAsync(again);
                Page = again;
            }
            Apply();
            if (IsRelationsView) await BuildGraphAsync();
        }
        finally { IsLoading = false; }
    }

    /// <summary>A page's rich text and picture, read once when it opens.</summary>
    private async Task LoadBodyAsync(WorldPage page)
    {
        if (!_bodies.Add(page)) return;
        var (content, picture) = await _worlds.BodyAsync(page.Id);
        _quiet = true;
        try
        {
            page.Content = content ?? "";
            page.Picture = picture;
        }
        finally { _quiet = false; }
    }

    [RelayCommand]
    private async Task CloseWorld()
    {
        await SaveAsync();
        Page = null;
        Graph = null;
        Design = null;
        foreach (var p in _pages) p.PropertyChanged -= OnPageEdited;
        _pages = [];
        _relations = [];
        _bodies.Clear();
        _pictures.Clear();
        Groups.Clear();
        World = null;
        View = "pages";
        Search = "";
        await LoadShelfAsync();
    }

    // ----- the list -----

    private void Apply()
    {
        var words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var visible = _pages.Where(p => p.Kind != WorldPageKind.Design)
            .Where(p => Kind.Kind == null || p.Kind == Kind.Kind.Kind)
            .Where(p => words.All(w => Haystack(p).Contains(w, StringComparison.CurrentCultureIgnoreCase)))
            .ToList();
        Groups.Clear();
        foreach (var kind in NewKinds)
        {
            var mine = visible.Where(p => p.Kind == kind.Kind).ToList();
            if (mine.Count > 0) Groups.Add(new WorldPageGroup { Kind = kind, Pages = mine });
        }
        foreach (var row in Kinds)
            row.Count = row.Kind == null ? _pages.Count(p => p.Kind != WorldPageKind.Design) : _pages.Count(p => p.Kind == row.Kind.Kind);
        OnPropertyChanged(nameof(IsEmptyWorld));
        OnPropertyChanged(nameof(NothingFound));
        OnPropertyChanged(nameof(WorldStats));
        OnPropertyChanged(nameof(RelationTargets));
    }

    private static string Haystack(WorldPage p) => $"{p.Title} {p.Summary} {p.KindName} {p.Tags} {string.Join(' ', p.Fields.Values)} {p.Text}";

    [RelayCommand]
    private void SetKind(WorldKindRow? row) => Kind = row ?? Kinds[0];

    [RelayCommand]
    private void ClearSearch() => Search = "";

    // ----- worlds -----

    [RelayCommand]
    private async Task NewWorld()
    {
        var name = await _dialogs.PromptAsync("New world", "What is it called? You can change it later.", "", "The game or the world's name", "Create");
        if (string.IsNullOrWhiteSpace(name)) return;
        var world = await _worlds.CreateAsync(name);
        _links.ItemsChanged();
        await LoadShelfAsync();
        await OpenWorldAsync(world.Id);
    }

    [RelayCommand]
    private async Task TryExample()
    {
        var world = await _worlds.CreateExampleAsync();
        _links.ItemsChanged();
        await LoadShelfAsync();
        await OpenWorldAsync(world.Id);
        _toasts.Info("An example world to look around in — change it, or delete it from ⋯");
    }

    [RelayCommand]
    private void SetColor(string? color)
    {
        if (World != null && !string.IsNullOrEmpty(color)) World.Color = color;
    }

    [RelayCommand]
    private void SetIcon(string? icon)
    {
        if (World != null && !string.IsNullOrEmpty(icon)) World.Icon = icon;
    }

    [RelayCommand]
    private async Task ChooseCover()
    {
        if (await PictureGallery.PickAsync(1000, true, "Worlds") is { } bytes) SetCover(bytes);
    }

    [RelayCommand]
    private void RemoveCover() => SetCover(null);

    public void SetCover(byte[]? bytes)
    {
        if (World == null) return;
        World.Cover = bytes is null ? null : ImageService.Resize(bytes, 1000, photo: true) ?? bytes;
        _coverDirty = true;
    }

    [RelayCommand]
    private async Task DeleteWorld()
    {
        if (World is not { } world) return;
        var pages = _pages.Count(p => p.Kind != WorldPageKind.Design);
        if (!await _dialogs.ConfirmAsync("Delete this world?",
                $"{world.DisplayName} goes with its {pages} page{(pages == 1 ? "" : "s")} and the design document. Undo brings it back for a few seconds.",
                "Delete", danger: true)) return;
        await SaveAsync();
        var (whole, allPages, relations) = await _worlds.DeleteWorldAsync(world);
        _links.ItemsChanged();
        await CloseWorld();
        _toasts.Show($"Deleted {whole.DisplayName}", ToastKind.Info, "Undo", () => _ = UndoDeleteWorldAsync(whole, allPages, relations), 8000);
    }

    private async Task UndoDeleteWorldAsync(World world, List<WorldPage> pages, List<WorldRelation> relations)
    {
        await _worlds.RestoreWorldAsync(world, pages, relations);
        _links.ItemsChanged();
        await LoadShelfAsync();
        await OpenWorldAsync(world.Id);
    }

    [RelayCommand]
    private async Task Export()
    {
        if (World is not { } world) return;
        await SaveAsync();
        await _nav.ForgetPageAsync("Library");
        var id = await _worlds.ExportAsync(world);
        LastExportId = id;
        _toasts.Show($"{world.DisplayName} is in the Library, in Worlds", ToastKind.Success, "Open", () => _nav.NavigateTo("Library", id), 6000);
    }

    // ----- pages -----

    [RelayCommand]
    private async Task NewPage(WorldKind? kind)
    {
        if (World is not { } world) return;
        var k = kind?.Kind ?? Kind.Kind?.Kind ?? WorldPageKind.Character;
        await SaveAsync();
        var order = _pages.Count == 0 ? 0 : _pages.Max(p => p.SortOrder) + 1;
        var page = await _worlds.AddPageAsync(world.Id, k, "", order);
        page.PropertyChanged += OnPageEdited;
        _pages.Add(page);
        _bodies.Add(page);
        _links.ItemsChanged();
        if (Kind.Kind != null && Kind.Kind.Kind != k) Kind = Kinds[0];
        Search = "";
        View = "pages";
        Apply();
        Page = page;
        TitleFocusRequested?.Invoke();
    }

    [RelayCommand]
    private async Task OpenPage(WorldPage? page)
    {
        if (page == null) return;
        await SaveAsync();
        await LoadBodyAsync(page);
        if (page.Kind == WorldPageKind.Design)
        {
            Page = null;
            View = "design";
            return;
        }
        View = "pages";
        Page = page;
    }

    [RelayCommand]
    private async Task ClosePage()
    {
        await SaveAsync();
        Page = null;
    }

    [RelayCommand]
    private async Task DeletePage(WorldPage? page)
    {
        page ??= Page;
        if (page == null || World == null) return;
        await SaveAsync();
        if (ReferenceEquals(Page, page)) Page = null;
        var (whole, relations) = await _worlds.DeletePageAsync(page);
        page.PropertyChanged -= OnPageEdited;
        _pages.Remove(page);
        _relations.RemoveAll(r => r.FromId == page.Id || r.ToId == page.Id);
        _links.ItemsChanged();
        Apply();
        if (IsRelationsView) await BuildGraphAsync();
        _toasts.Show($"Deleted {whole.DisplayTitle}", ToastKind.Info, "Undo", () => _ = UndoDeletePageAsync(whole, relations), 6000);
    }

    private async Task UndoDeletePageAsync(WorldPage page, List<WorldRelation> relations)
    {
        await _worlds.RestorePageAsync(page, relations);
        _links.ItemsChanged();
        if (World?.Id == page.WorldId) await ReloadWorldAsync();
    }

    [RelayCommand]
    private async Task ChoosePicture()
    {
        if (await PictureGallery.PickAsync(800, true, "Worlds") is { } bytes) SetPicture(bytes);
    }

    [RelayCommand]
    private void RemovePicture() => SetPicture(null);

    /// <summary>The open page's picture (chosen, dropped, or none).</summary>
    public void SetPicture(byte[]? bytes)
    {
        if (Page is not { } page) return;
        var picture = bytes == null ? null : ImageService.Resize(bytes, 800, photo: true) ?? bytes;
        page.Picture = picture;
        page.Thumb = picture == null ? null : ImageService.Resize(picture, 240, photo: true);
    }

    [RelayCommand]
    private async Task StartDesign()
    {
        if (World is not { } world || Design != null) return;
        var design = await _worlds.AddDesignAsync(world);
        design.PropertyChanged += OnPageEdited;
        _pages.Add(design);
        _bodies.Add(design);
        _links.ItemsChanged();
        Design = design;
    }

    // ----- details and relations -----

    private void BuildFields()
    {
        Fields.Clear();
        if (Page != null)
            foreach (var name in Page.Info.Fields) Fields.Add(new WorldFieldRow(Page, name));
        OnPropertyChanged(nameof(HasFields));
    }

    private void BuildRelations()
    {
        Relations.Clear();
        if (Page is { } page)
        {
            var byId = _pages.ToDictionary(p => p.Id);
            foreach (var r in _relations.Where(r => r.FromId == page.Id || r.ToId == page.Id))
            {
                if (!byId.TryGetValue(r.FromId, out var from) || !byId.TryGetValue(r.ToId, out var to)) continue;
                Relations.Add(new WorldRelationRow { Relation = r, From = from, To = to, Other = r.FromId == page.Id ? to : from });
            }
        }
        OnPropertyChanged(nameof(HasRelations));
        OnPropertyChanged(nameof(WorldStats));
    }

    [RelayCommand]
    private async Task AddRelation()
    {
        if (World is not { } world || Page is not { } page || RelationTarget is not { } target) return;
        var label = RelationLabel.Trim();
        if (label.Length == 0) label = "related to";
        _relations.Add(await _worlds.AddRelationAsync(world.Id, page.Id, target.Id, label));
        RelationTarget = null;
        RelationLabel = "";
        BuildRelations();
    }

    [RelayCommand]
    private async Task RemoveRelation(WorldRelationRow? row)
    {
        if (row == null) return;
        await _worlds.DeleteRelationAsync(row.Relation);
        _relations.Remove(row.Relation);
        BuildRelations();
    }

    [RelayCommand]
    private Task OpenRelated(WorldRelationRow? row) => row == null ? Task.CompletedTask : OpenPage(row.Other);

    // ----- views -----

    [RelayCommand]
    private async Task SetView(string? view)
    {
        if (string.IsNullOrEmpty(view) || World == null) return;
        await SaveAsync();
        if (view != "pages") Page = null;
        View = view;
        if (view == "relations") await BuildGraphAsync();
    }

    [RelayCommand]
    private void Fit() => FitRequested?.Invoke();

    /// <summary>The relations graph: the world's pages, their relations (named on the strings) and their [[links]] to each other.</summary>
    public async Task BuildGraphAsync()
    {
        var items = _pages.Where(p => p.Kind != WorldPageKind.Design)
            .ToDictionary(p => p.Id, p => new LinkItem("page", p.Id, p.DisplayTitle, p.KindName, p.Glyph, p.Color, p.KindName));
        var edges = new List<(LinkItem From, LinkItem To)>();
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
        static string Pair(int a, int b) => a < b ? $"{a}-{b}" : $"{b}-{a}";
        foreach (var r in _relations)
        {
            if (!items.TryGetValue(r.FromId, out var a) || !items.TryGetValue(r.ToId, out var b) || a == b) continue;
            var pair = Pair(r.FromId, r.ToId);
            if (pairs.TryGetValue(pair, out var labelKey)) labels[labelKey] = labels[labelKey] + ", " + r.Label;
            else
            {
                edges.Add((a, b));
                pairs[pair] = LinkGraphData.LabelKey(a, b);
                labels[pairs[pair]] = r.Label;
            }
        }
        var targets = await _links.TargetsOfAsync(items.Values.Select(i => i.Key).ToList());
        foreach (var (source, list) in targets)
        {
            if (!LinkService.TryParse(LinkService.Scheme + source, out _, out var fromId) || !items.TryGetValue(fromId, out var a)) continue;
            foreach (var target in list)
            {
                if (!target.StartsWith("page/", StringComparison.Ordinal) || !int.TryParse(target[5..], out var toId)) continue;
                if (!items.TryGetValue(toId, out var b) || fromId == toId) continue;
                var pair = Pair(fromId, toId);
                if (pairs.ContainsKey(pair)) continue;
                pairs[pair] = "";
                edges.Add((a, b));
            }
        }
        Graph = new LinkGraphData(items.Values.ToList(), edges, labels);
    }

    /// <summary>A double-click in the graph: that page opens.</summary>
    public async Task OpenGraphItemAsync(LinkItem item)
    {
        if (_pages.FirstOrDefault(p => p.Id == item.Id) is { } page)
        {
            View = "pages";
            await OpenPage(page);
        }
    }

    // ----- saving -----

    private static readonly HashSet<string> PageSaved =
    [
        nameof(WorldPage.Title), nameof(WorldPage.Summary), nameof(WorldPage.Kind), nameof(WorldPage.FieldsJson), nameof(WorldPage.Tags),
        nameof(WorldPage.Content), nameof(WorldPage.Text), nameof(WorldPage.Picture), nameof(WorldPage.Thumb)
    ];

    private static readonly HashSet<string> WorldSaved =
        [nameof(World.Name), nameof(World.Pitch), nameof(World.Genre), nameof(World.Color), nameof(World.Icon), nameof(World.Cover)];

    private void OnPageEdited(object? sender, PropertyChangedEventArgs e)
    {
        if (_quiet || sender is not WorldPage page || e.PropertyName == null || !PageSaved.Contains(e.PropertyName)) return;
        _dirtyPages.Add(page);
        if (e.PropertyName is nameof(WorldPage.Picture) or nameof(WorldPage.Thumb)) _pictures.Add(page);
        if (e.PropertyName == nameof(WorldPage.Title)) _titlesChanged = true;
        if (e.PropertyName == nameof(WorldPage.Kind))
        {
            if (ReferenceEquals(page, Page)) BuildFields();
            Apply();
        }
        _timer.Stop();
        _timer.Start();
    }

    private void OnWorldEdited(object? sender, PropertyChangedEventArgs e)
    {
        if (_quiet || e.PropertyName == null || !WorldSaved.Contains(e.PropertyName)) return;
        _worldDirty = true;
        if (e.PropertyName == nameof(World.Cover)) _coverDirty = true;
        if (e.PropertyName == nameof(World.Name)) _titlesChanged = true;
        _timer.Stop();
        _timer.Start();
    }

    /// <summary>Writes what changed — the world's own fields, and each changed page's columns (its text and picture only once read).</summary>
    public async Task SaveAsync()
    {
        _timer.Stop();
        FlushRequested?.Invoke();
        await _saveGate.WaitAsync();
        try
        {
            if (World is { } world && _worldDirty)
            {
                _worldDirty = false;
                var columns = WorldService.WorldColumns.ToList();
                if (_coverDirty) columns.Add(nameof(World.Cover));
                _coverDirty = false;
                Quietly(() => world.UpdatedAt = DateTime.Now);
                await _worlds.SaveAsync(world, columns);
            }
            foreach (var page in _dirtyPages.ToList())
            {
                _dirtyPages.Remove(page);
                if (page.Id == 0) continue;
                var columns = WorldService.PageColumns.ToList();
                if (_bodies.Contains(page)) columns.AddRange(WorldService.BodyColumns);
                if (_pictures.Remove(page)) columns.AddRange(WorldService.PictureColumns);
                Quietly(() => page.UpdatedAt = DateTime.Now);
                await _worlds.SaveAsync(page, columns);
            }
            if (_titlesChanged)
            {
                _titlesChanged = false;
                _links.ItemsChanged();
            }
        }
        finally { _saveGate.Release(); }
    }

    private void Quietly(Action change)
    {
        _quiet = true;
        try { change(); }
        finally { _quiet = false; }
    }

    // ----- privacy -----

    /// <summary>The world (or a page) marked private while private items are hidden: it steps aside. (The database's filters
    /// read PrivacyState, so that's what decides whether it's hidden now.)</summary>
    private async void OnPrivacyChanged(Entity item)
    {
        // (On the current page the shell also reloads the page; this keeps a cached one right.)
        if (_disposed || !item.IsPrivate || Core.PrivacyState.ShowPrivate) return;
        if (item is World w && World?.Id == w.Id) await CloseWorld();
        else if (item is World) await LoadShelfAsync();
        else if (item is WorldPage p && _pages.Any(x => x.Id == p.Id))
        {
            if (Page?.Id == p.Id) Page = null;
            await ReloadWorldAsync();
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
        _privacy.ItemChanged -= OnPrivacyChanged;
        if (World != null) World.PropertyChanged -= OnWorldEdited;
        foreach (var p in _pages) p.PropertyChanged -= OnPageEdited;
    }
}
