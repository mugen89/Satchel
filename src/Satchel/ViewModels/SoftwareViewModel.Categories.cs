using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>
/// A place above Software's list (1.5.12): pick one to see only what's for it — Home's scripts, Work's — or every place.
/// Its count is what the view on the left has for that place.
/// </summary>
public sealed partial class SoftwarePlaceChip : ObservableObject
{
    public SoftwarePlaceChip(SoftwarePlace? place, bool isHere)
    {
        Place = place;
        IsHere = isHere;
    }

    /// <summary>null: every place.</summary>
    public SoftwarePlace? Place { get; }
    public bool IsAll => Place == null;
    /// <summary>This computer is at this place.</summary>
    public bool IsHere { get; }
    public string Title => Place?.Name ?? "Every place";
    public string Icon => Place?.Icon ?? Glyphs.Globe;
    public string Color => Place?.Color ?? "slate";
    public string Tip => Place == null ? "What's for every place, and for each — all of it"
        : IsHere ? $"Only what's for {Place.Name} — this computer is here" : $"Only what's for {Place.Name}";

    [ObservableProperty] private int _count;
    [ObservableProperty] private bool _isSelected;
}

/// <summary>
/// Software 1.5.12: categories of your own (made from the names in use, added with +, renamed, recoloured, deleted with
/// Undo), the place shown above the list (only Home's entries, only Work's…), the list in groups by place, and which places
/// the open entry is for.
/// </summary>
public sealed partial class SoftwareViewModel
{
    // ===== categories =====

    public ObservableCollection<SoftwareCategory> Categories { get; } = [];
    public bool HasCategories => Categories.Count > 0;
    /// <summary>A category is open in the middle.</summary>
    public bool IsCategoryOpen => SelectedFilter.Payload is SoftwareCategory;

    /// <summary>Names being made into categories right now (a name typed twice quickly makes one).</summary>
    private readonly HashSet<string> _makingCategories = new(StringComparer.CurrentCultureIgnoreCase);

    public static IReadOnlyList<string> CategoryIcons { get; } =
    [
        Glyphs.Tag, Glyphs.Code, Glyphs.Terminal, Glyphs.Globe, Glyphs.Tools, Glyphs.Settings, Glyphs.Video, Glyphs.Music, Glyphs.Photo, Glyphs.Work,
        Glyphs.Chat, Glyphs.Shield, Glyphs.Key, Glyphs.Game, Glyphs.Save, Glyphs.Archive, Glyphs.Refresh, Glyphs.Database, Glyphs.Cloud, Glyphs.Package
    ];

    private static readonly string[] CategoryColors = ["teal", "sky", "amber", "rose", "green", "orange", "blue", "cyan", "lime", "red", "brown", "slate"];

    /// <summary>The icon and colour a category starts with: the usual ones have their own, the rest take the next colour.</summary>
    public static (string Icon, string Color) CategoryLook(string name, int index) => name.Trim().ToLowerInvariant() switch
    {
        "development" => (Glyphs.Code, "sky"),
        "browsers" => (Glyphs.Globe, "teal"),
        "utilities" => (Glyphs.Tools, "amber"),
        "media" => (Glyphs.Video, "rose"),
        "office" => (Glyphs.Work, "blue"),
        "communication" => (Glyphs.Chat, "green"),
        "security" => (Glyphs.Shield, "red"),
        "drivers" => (Glyphs.Settings, "slate"),
        "games" => (Glyphs.Game, "orange"),
        "backups" => (Glyphs.Save, "teal"),
        "maintenance" => (Glyphs.Refresh, "amber"),
        _ => (Glyphs.Tag, CategoryColors[Math.Abs(index) % CategoryColors.Length])
    };

    private SoftwareCategory NewCategoryFor(string name, int index)
    {
        var (icon, color) = CategoryLook(name, index);
        return new SoftwareCategory
        {
            Name = name.Trim(), Icon = icon, Color = color,
            SortOrder = Categories.Count == 0 ? 0 : Categories.Max(c => c.SortOrder) + 1
        };
    }

    /// <summary>Your category of that name (any case), if there is one.</summary>
    public SoftwareCategory? CategoryNamed(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : Categories.FirstOrDefault(c => SoftwareCategory.Same(c.Name, name));

    /// <summary>
    /// Your categories; every name an entry has is one (the first time in 1.5.12 they're made from the names in use — a
    /// backup from before, or an entry shown again, makes its own the same way).
    /// </summary>
    private async Task LoadCategoriesAsync()
    {
        var list = await _store.ListAsync<SoftwareCategory>(q => q.OrderBy(c => c.SortOrder));
        Categories.Clear();
        foreach (var c in list) Categories.Add(c);
        var missing = _all.Select(s => s.Category.Trim()).Where(n => n.Length > 0 && CategoryNamed(n) == null)
            .Distinct(StringComparer.CurrentCultureIgnoreCase).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (missing.Count > 0)
        {
            var made = new List<SoftwareCategory>();
            foreach (var name in missing)
            {
                var c = NewCategoryFor(name, Categories.Count + made.Count);
                c.SortOrder = (Categories.Count == 0 ? 0 : Categories.Max(x => x.SortOrder) + 1) + made.Count;
                made.Add(c);
            }
            await _store.AddRangeAsync(made);
            foreach (var c in made) Categories.Add(c);
        }
        // entries written another way than their category ("utilities") take its name
        foreach (var s in _all)
            if (CategoryNamed(s.Category) is { } c && s.Category != c.DisplayName) s.Category = c.DisplayName;
        OnPropertyChanged(nameof(HasCategories));
    }

    /// <summary>The categories in the side panel — the empty ones too — by name; the open one stays open.</summary>
    private void RefreshCategoryFilters(string selectedKey)
    {
        CategoryFilters.Clear();
        bool swapped = false;
        foreach (var c in Categories.OrderBy(c => c.DisplayName, StringComparer.CurrentCultureIgnoreCase))
        {
            var f = new SideFilter("cat:" + c.Id, c.DisplayName, string.IsNullOrEmpty(c.Icon) ? Glyphs.Tag : c.Icon, c, c.Color)
            {
                Count = _all.Count(s => SoftwareCategory.Same(s.Category, c.Name))
            };
            CategoryFilters.Add(f);
#pragma warning disable MVVMTK0034 // the same category after a rebuild: swap its filter without filtering again
            if (f.Key == selectedKey && !ReferenceEquals(f, SelectedFilter))
            {
                _selectedFilter = f;
                f.IsSelected = true;
                swapped = true;
            }
#pragma warning restore MVVMTK0034
        }
        if (swapped)
        {
            OnPropertyChanged(nameof(SelectedFilter));
            OnPropertyChanged(nameof(ListTitle));
        }
        if (selectedKey.StartsWith("cat:", StringComparison.Ordinal) && CategoryFilters.All(f => f.Key != selectedKey)) SelectedFilter = AllFilter;
        OnPropertyChanged(nameof(HasCategories));
        OnPropertyChanged(nameof(IsCategoryOpen));
    }

    /// <summary>
    /// A category typed on an entry: written like yours when you have it ("utilities" → "Utilities"; true: the entry was
    /// changed, that change comes round again), else it's one of yours from now on.
    /// </summary>
    private bool AdoptCategory(SoftwareItem s)
    {
        var name = s.Category.Trim();
        if (name.Length == 0) return false;
        if (CategoryNamed(name) is { } known)
        {
            if (s.Category == known.DisplayName) return false;
            s.Category = known.DisplayName;
            return true;
        }
        _ = EnsureCategoryAsync(name);
        return false;
    }

    private async Task<SoftwareCategory?> EnsureCategoryAsync(string name)
    {
        name = name.Trim();
        if (name.Length == 0) return null;
        if (CategoryNamed(name) is { } known) return known;
        if (!_makingCategories.Add(name)) return null;
        try
        {
            var c = NewCategoryFor(name, Categories.Count);
            await _store.AddAsync(c);
            Categories.Add(c);
            RefreshSide();
            Apply();
            return c;
        }
        catch (Exception ex)
        {
            App.Log("Software: a new category", ex);
            return null;
        }
        finally { _makingCategories.Remove(name); }
    }

    private CategoryDialogViewModel CategoryDialog(string heading, string hint, SoftwareCategory? category = null)
    {
        var (icon, color) = category != null ? (category.Icon, category.Color) : CategoryLook("", Categories.Count);
        return new CategoryDialogViewModel(heading, hint, "Development, Backups, Work tools…", CategoryIcons, category?.DisplayName ?? "", icon, color,
            category == null ? null : "Delete category",
            n => Categories.Any(c => !ReferenceEquals(c, category) && SoftwareCategory.Same(c.Name, n)) ? "There's a category with that name already" : null);
    }

    /// <summary>A new category of your own (+ beside Categories): its name, icon and colour.</summary>
    [RelayCommand]
    public async Task NewCategory()
    {
        var dialog = CategoryDialog("New category", "A group of your own: Development, Backups, Work tools… Pick it on an entry — or open it and press New, and what you make is in it.");
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        var c = NewCategoryFor(dialog.Name, Categories.Count);
        c.Icon = dialog.Icon;
        c.Color = dialog.Color;
        await _store.AddAsync(c);
        Categories.Add(c);
        RefreshSide();
        _toasts.Success($"“{c.DisplayName}” is one of your categories now");
    }

    /// <summary>A category's name, icon and colour (a new name is its entries' too) — or deleting it.</summary>
    [RelayCommand]
    private async Task EditCategory(SoftwareCategory? c)
    {
        c ??= SelectedFilter.Payload as SoftwareCategory;
        if (c == null) return;
        var dialog = CategoryDialog("Category", "Its name, icon and colour. A new name is the name on its entries too.", c);
        var result = await _dialogs.ShowAsync(dialog);
        if (result is "delete")
        {
            await DeleteCategory(c);
            return;
        }
        if (result is not true) return;
        var old = c.Name;
        c.Name = dialog.Name.Trim();
        c.Icon = dialog.Icon;
        c.Color = dialog.Color;
        await _store.UpdateAsync(c);
        foreach (var s in _all.Where(s => SoftwareCategory.Same(s.Category, old))) s.Category = c.DisplayName;
        await FlushAsync();
        RefreshSide();
        Apply();
    }

    /// <summary>Deletes a category: its entries stay, without one (Undo puts it back on them).</summary>
    [RelayCommand]
    private async Task DeleteCategory(SoftwareCategory? c)
    {
        c ??= SelectedFilter.Payload as SoftwareCategory;
        if (c == null) return;
        var entries = _all.Where(s => SoftwareCategory.Same(s.Category, c.Name)).ToList();
        if (entries.Count > 0 && _settings.Current.ConfirmDeletes && !await _dialogs.ConfirmAsync($"Delete “{c.DisplayName}”?",
                entries.Count == 1 ? "Its entry stays in Software, without a category." : $"Its {entries.Count} entries stay in Software, without a category.",
                "Delete category", danger: true))
            return;
        await FlushAsync();
        // gone first: an entry letting go of it doesn't make it again
        Categories.Remove(c);
        foreach (var s in entries) s.Category = "";
        // one entry in Recently deleted: putting the category back puts its entries back in it
        await _store.BinAsync(c, db =>
        {
            foreach (var s in entries)
            {
                db.Attach(s);
                db.Entry(s).Property(x => x.Category).IsModified = true;
            }
            db.Remove(c);
            db.SaveChanges();
        });
        await FlushAsync();
        RefreshSide();
        Apply();
        _toasts.Show(entries.Count == 0 ? $"“{c.DisplayName}” deleted" : $"“{c.DisplayName}” deleted — its entries stay", ToastKind.Info, "Undo", async () =>
        {
            c.Id = 0;
            await _store.AddAsync(c);
            Categories.Add(c);
            foreach (var s in entries.Where(e => _all.Contains(e) && e.Category.Length == 0)) s.Category = c.DisplayName;
            await FlushAsync();
            RefreshSide();
            Apply();
        }, durationMs: 6000);
    }

    // ===== the place shown above the list =====

    /// <summary>Every place, then each place — shown when there are two places or more.</summary>
    public ObservableCollection<SoftwarePlaceChip> PlaceChips { get; } = [];
    public bool ShowPlaceChips => Places.Count > 1;

    private SoftwarePlace? _placeView;

    /// <summary>Only what's for this place is shown (null: every place's).</summary>
    public SoftwarePlace? PlaceView => Places.Count > 1 ? _placeView : null;

    /// <summary>For the place shown — or every place is shown.</summary>
    private bool InPlaceView(SoftwareItem s) => PlaceView is not { } place || s.IsFor(place.Id);

    /// <summary>The place shown last time (a place deleted since: every place).</summary>
    private void RestorePlaceView() =>
        _placeView = int.TryParse(_settings.Current.SoftwarePlaceView, out var id) ? Places.FirstOrDefault(p => p.Id == id) : null;

    /// <summary>The places above the list, made again (a place added, renamed, deleted; this computer at another).</summary>
    private void RebuildPlaceChips()
    {
        if (_placeView != null && !Places.Contains(_placeView))
            _placeView = Places.FirstOrDefault(p => p.Id == _placeView.Id);
        PlaceChips.Clear();
        if (Places.Count > 1)
        {
            PlaceChips.Add(new SoftwarePlaceChip(null, false) { IsSelected = PlaceView == null });
            foreach (var p in Places) PlaceChips.Add(new SoftwarePlaceChip(p, ReferenceEquals(p, ThisPlace)) { IsSelected = ReferenceEquals(p, PlaceView) });
        }
        OnPropertyChanged(nameof(ShowPlaceChips));
        OnPropertyChanged(nameof(PlaceView));
        OnPropertyChanged(nameof(IsGroupedByPlace));
    }

    /// <summary>How many of the view's entries are for each place.</summary>
    private void CountPlaceViews(IReadOnlyList<SoftwareItem> inView)
    {
        foreach (var chip in PlaceChips) chip.Count = chip.Place is { } p ? inView.Count(s => s.IsFor(p.Id)) : inView.Count;
    }

    /// <summary>Only what's for a place (null: every place's), kept for next time.</summary>
    public void SetPlaceView(SoftwarePlace? place)
    {
        _placeView = place;
        var value = place?.Id.ToString() ?? "";
        if (_settings.Current.SoftwarePlaceView != value) _settings.Current.SoftwarePlaceView = value;
        foreach (var chip in PlaceChips) chip.IsSelected = ReferenceEquals(chip.Place, PlaceView);
        OnPropertyChanged(nameof(PlaceView));
        Apply();
    }

    [RelayCommand]
    private void SelectPlaceView(SoftwarePlaceChip? chip) => SetPlaceView(chip?.Place);

    // ===== in groups by place =====

    /// <summary>The list in groups by place: Home's, Work's, those for more than one, those for every place (1.5.12).</summary>
    public bool IsGroupedByPlace => _settings.Current.SoftwareGroupBy == "place" && Places.Count > 1;

    [RelayCommand]
    private void ToggleGroupByPlace()
    {
        _settings.Current.SoftwareGroupBy = IsGroupedByPlace ? "category" : "place";
        OnPropertyChanged(nameof(IsGroupedByPlace));
        Apply();
    }

    /// <summary>One group per place (in the places' order), then the ones for a few places, then the ones for every place.</summary>
    private List<SoftwareGroup> GroupByPlace(IEnumerable<SoftwareItem> items)
    {
        var index = Places.Select((p, i) => (p.Id, i)).ToDictionary(x => x.Id, x => x.i);
        return items.GroupBy(s => string.Join(",", s.PlaceTags.Select(t => t.PlaceId)))
            .Select(g => (Tags: g.First().PlaceTags, Items: g.OrderBy(s => s.Kind).ThenBy(s => s.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList()))
            .OrderBy(g => g.Tags.Count == 0 ? 2 : g.Tags.Count == 1 ? 0 : 1)
            .ThenBy(g => g.Tags.Count == 0 ? 0 : index.GetValueOrDefault(g.Tags[0].PlaceId))
            .ThenBy(g => g.Tags.Count)
            .Select(g => g.Tags.Count switch
            {
                0 => new SoftwareGroup("Every place", g.Items, Glyphs.Globe, "slate"),
                1 => new SoftwareGroup(g.Tags[0].Name, g.Items, g.Tags[0].Icon, g.Tags[0].Color),
                _ => new SoftwareGroup(string.Join(" · ", g.Tags.Select(t => t.Name)), g.Items)
            })
            .ToList();
    }

    // ===== the open entry's places =====

    /// <summary>"Every place", "Only Home", "Home and Work".</summary>
    public string PlacesSummary
    {
        get
        {
            if (Selected is not { } s || Places.Count < 2) return "";
            var names = Places.Where(p => s.IsFor(p.Id)).Select(p => p.Name).ToList();
            return names.Count == Places.Count ? "Every place" : names.Count == 1 ? "Only " + names[0] : string.Join(" and ", names);
        }
    }
}
