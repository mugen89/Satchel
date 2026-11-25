using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>
/// A part of the Bookmarks page (1.4.9): a group (a folder) with its colour and icon, or the bookmarks of one site or tag;
/// folds away; in groups, cards are dragged in, out and around.
/// </summary>
public sealed partial class BookmarkSection : ObservableObject
{
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string Color { get; init; } = "slate";
    public string Icon { get; init; } = Glyphs.Folder;
    /// <summary>A folder group: it can be renamed, styled, moved, and cards dropped in it.</summary>
    public bool IsGroup { get; init; }
    public bool HasHeader { get; init; }
    public ObservableCollection<Bookmark> Items { get; } = [];
    [ObservableProperty] private bool _isCollapsed;
    public string CountText => Items.Count == 1 ? "1 link" : $"{Items.Count} links";
    public bool IsEmpty => Items.Count == 0;
    public bool ShowBody => !IsCollapsed;
    public bool IsUngrouped => IsGroup && Key.Length == 0;
    partial void OnIsCollapsedChanged(bool value) => OnPropertyChanged(nameof(ShowBody));

    public void RaiseCount()
    {
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(IsEmpty));
    }
}

/// <summary>Bookmarks: saved links with previews, groups, favorites, read-later; import from browsers, export as HTML.</summary>
public sealed partial class BookmarksViewModel : PageViewModel, IDisposable
{
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly WebService _web;
    private readonly DispatcherTimer _saveTimer;
    private readonly HashSet<Bookmark> _dirty = [];
    private List<Bookmark> _all = [];
    private bool _loaded;

    public BookmarksViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings, WebService web)
    {
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _web = web;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _saveTimer.Tick += async (_, _) => await FlushAsync();
        AllFilter = new SideFilter("all", "All bookmarks", Glyphs.Bookmark);
        FavoritesFilter = new SideFilter("fav", "Favorites", Glyphs.Star);
        LaterFilter = new SideFilter("later", "Read later", Glyphs.Clock);
        RecentFilter = new SideFilter("recent", "Recently opened", Glyphs.History);
        _selectedFilter = AllFilter;
        AllFilter.IsSelected = true;
    }

    public override string Title => "Bookmarks";
    public SideFilter AllFilter { get; }
    public SideFilter FavoritesFilter { get; }
    public SideFilter LaterFilter { get; }
    public SideFilter RecentFilter { get; }
    public IReadOnlyList<SideFilter> MainFilters => [AllFilter, FavoritesFilter, LaterFilter, RecentFilter];
    public ObservableCollection<SideFilter> Folders { get; } = [];
    public ObservableCollection<Bookmark> Visible { get; } = [];
    public ObservableCollection<string> FolderNames { get; } = [];
    /// <summary>The page in parts: groups (folders), sites or tags (1.4.9).</summary>
    public ObservableCollection<BookmarkSection> Sections { get; } = [];
    /// <summary>Each group's colour, icon, place and folding — empty groups too (kept encrypted).</summary>
    private List<BookmarkGroupStyle> _groups = [];
    private const string GroupsKey = "bookmarks.groups";

    [ObservableProperty] private SideFilter _selectedFilter;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private Bookmark? _selected;
    [ObservableProperty] private bool _isBusy;

    public bool HasSelection => Selected != null;
    public bool IsEmpty => Visible.Count == 0;
    public bool HasAny => _all.Count > 0;
    public bool IsCards
    {
        get => _settings.Current.BookmarksView != "List";
        set { _settings.Current.BookmarksView = value ? "Cards" : "List"; OnPropertyChanged(); OnPropertyChanged(nameof(IsList)); }
    }
    public bool IsList => !IsCards;

    // ----- the page's look (1.4.9) -----

    public static IReadOnlyList<Choice<string>> GroupByChoices { get; } =
        [new("folder", "By group"), new("site", "By site"), new("tag", "By tag"), new("none", "No grouping")];
    public static IReadOnlyList<Choice<string>> StyleChoices { get; } =
        [new("full", "Full cards"), new("compact", "Compact"), new("tile", "Tiles"), new("image", "Pictures")];

    public string GroupBy
    {
        get => _settings.Current.BookmarksGroupBy is { Length: > 0 } g ? g : "folder";
        set
        {
            if (value == null || value == GroupBy) return;
            _settings.Current.BookmarksGroupBy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanDragBetween));
            Apply();
        }
    }

    /// <summary>Cards move between groups only when the page shows groups.</summary>
    public bool CanDragBetween => GroupBy == "folder";

    public string CardStyle
    {
        get => _settings.Current.BookmarksCardStyle is { Length: > 0 } c ? c : "full";
        set
        {
            if (value == null || value == CardStyle) return;
            _settings.Current.BookmarksCardStyle = value;
            OnPropertyChanged();
            foreach (var b in _all) b.EffectiveStyle = b.CardStyle.Length > 0 ? b.CardStyle : value;
        }
    }

    public string CardSize
    {
        get => _settings.Current.BookmarksCardSize is { Length: > 0 } c ? c : "M";
        set
        {
            if (value == null || value == CardSize) return;
            _settings.Current.BookmarksCardSize = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CardMinWidth));
        }
    }

    public double CardMinWidth => CardSize switch { "S" => 180, "L" => 320, _ => 240 };

    /// <summary>One click on a card opens the link (the details: the pencil); otherwise it shows the details.</summary>
    public bool ClickOpens
    {
        get => _settings.Current.BookmarksClickOpens;
        set
        {
            _settings.Current.BookmarksClickOpens = value;
            OnPropertyChanged();
        }
    }

    [RelayCommand] private void SetGroupBy(string? g) => GroupBy = g ?? "folder";
    [RelayCommand] private void SetCardStyle(string? c) => CardStyle = c ?? "full";
    [RelayCommand] private void SetCardSize(string? size) => CardSize = size ?? "M";
    [RelayCommand] private void ToggleClickOpens() => ClickOpens = !ClickOpens;

    /// <summary>A card clicked: the link, or its details (as set).</summary>
    [RelayCommand]
    private async Task CardClick(Bookmark? b)
    {
        if (b == null) return;
        if (ClickOpens) await Open(b);
        else Selected = b;
    }

    partial void OnSelectedFilterChanged(SideFilter? oldValue, SideFilter newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        newValue.IsSelected = true;
        Apply();
    }

    partial void OnSearchChanged(string value) => Apply();

    partial void OnSelectedChanged(Bookmark? oldValue, Bookmark? newValue)
    {
        if (oldValue != null) oldValue.PropertyChanged -= OnBookmarkChanged;
        if (newValue != null) newValue.PropertyChanged += OnBookmarkChanged;
        OnPropertyChanged(nameof(HasSelection));
    }

    private void OnBookmarkChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not Bookmark b || e.PropertyName is nameof(Bookmark.UpdatedAt) or nameof(Bookmark.Domain) or nameof(Bookmark.DisplayTitle)
                or nameof(Bookmark.TagList) or nameof(Bookmark.HasDescription) or nameof(Bookmark.Initial) or nameof(Entity.IsPrivate)
                or nameof(Bookmark.EffectiveStyle) or nameof(Bookmark.IsCompact) or nameof(Bookmark.IsTile) or nameof(Bookmark.IsImageCard) or nameof(Bookmark.IsFull)
                or nameof(Bookmark.ShowImage) or nameof(Bookmark.ShowDescriptionOnCard) or nameof(Bookmark.ShowNotesOnCard) or nameof(Bookmark.HasBadge) or nameof(Bookmark.HasAccent)) return;
        _dirty.Add(b);
        _saveTimer.Stop();
        _saveTimer.Start();
        if (e.PropertyName is nameof(Bookmark.Folder) or nameof(Bookmark.IsFavorite) or nameof(Bookmark.IsReadLater)) { RefreshSide(); if (e.PropertyName == nameof(Bookmark.Folder)) Apply(); }
        if (e.PropertyName == nameof(Bookmark.CardStyle)) b.EffectiveStyle = b.CardStyle.Length > 0 ? b.CardStyle : CardStyle;
    }

    public override async Task FlushAsync()
    {
        _saveTimer.Stop();
        if (_dirty.Count == 0) return;
        var batch = _dirty.ToList();
        _dirty.Clear();
        foreach (var b in batch) b.UpdatedAt = DateTime.Now;
        await _store.UpdateRangeAsync(batch);
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded) await LoadAsync();
        if (parameter is "add") await Add();
        else if (parameter is int id && _all.FirstOrDefault(b => b.Id == id) is { } bookmark) Selected = bookmark;
        else if (parameter is string url && url.Contains("://")) await AddUrlAsync(url);
    }

    public override void OnNewShortcut() => _ = Add();

    private async Task LoadAsync()
    {
        _all = await _store.ListAsync<Bookmark>();
        foreach (var b in _all) b.EffectiveStyle = b.CardStyle.Length > 0 ? b.CardStyle : CardStyle;
        try
        {
            var json = await _store.GetSecureAsync(GroupsKey);
            _groups = string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<List<BookmarkGroupStyle>>(json) ?? [];
        }
        catch (JsonException) { _groups = []; }
        _loaded = true;
        RefreshSide();
        Apply();
    }

    private void RefreshSide()
    {
        AllFilter.Count = _all.Count;
        FavoritesFilter.Count = _all.Count(b => b.IsFavorite);
        LaterFilter.Count = _all.Count(b => b.IsReadLater);
        RecentFilter.Count = 0;
        var names = _all.Select(b => b.Folder.Trim()).Concat(_groups.Select(g => g.Name.Trim())).Where(f => f.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(f => GroupStyle(f)?.Order ?? double.MaxValue).ThenBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToList();
        var selectedKey = SelectedFilter.Key;
        Folders.Clear();
        foreach (var f in names)
        {
            var style = GroupStyle(f);
            var filter = new SideFilter("folder:" + f, f, style?.Icon is { Length: > 0 } icon ? icon : Glyphs.Folder, f) { Count = _all.Count(b => b.Folder.Trim().Equals(f, StringComparison.CurrentCultureIgnoreCase)) };
            Folders.Add(filter);
#pragma warning disable MVVMTK0034 // same filter after a rebuild: swap the instance without re-filtering
            if (filter.Key == selectedKey && !ReferenceEquals(filter, SelectedFilter)) { _selectedFilter = filter; filter.IsSelected = true; }
#pragma warning restore MVVMTK0034
        }
        NameList.Sync(FolderNames, names.ToList());
        OnPropertyChanged(nameof(HasAny));
    }

    private void Apply()
    {
        IEnumerable<Bookmark> items = _all;
        var f = SelectedFilter;
        if (f == FavoritesFilter) items = items.Where(b => b.IsFavorite);
        else if (f == LaterFilter) items = items.Where(b => b.IsReadLater);
        else if (f == RecentFilter) items = items.Where(b => b.LastVisitedAt != null).OrderByDescending(b => b.LastVisitedAt).Take(60);
        else if (f.Payload is string folder) items = items.Where(b => b.Folder.Trim().Equals(folder, StringComparison.CurrentCultureIgnoreCase));
        var q = Search.Trim();
        if (q.Length > 0)
            items = items.Where(b => b.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase) || b.Url.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                     b.Description.Contains(q, StringComparison.CurrentCultureIgnoreCase) || b.Tags.Contains(q, StringComparison.CurrentCultureIgnoreCase) ||
                                     b.Notes.Contains(q, StringComparison.CurrentCultureIgnoreCase) || b.Folder.Contains(q, StringComparison.CurrentCultureIgnoreCase));
        if (f != RecentFilter) items = items.OrderBy(b => b.SortOrder).ThenByDescending(b => b.CreatedAt);
        Visible.Clear();
        foreach (var b in items.Take(1000)) Visible.Add(b);
        BuildSections(f != RecentFilter && q.Length == 0 && f.Payload is not string);
        OnPropertyChanged(nameof(IsEmpty));
    }

    private BookmarkGroupStyle? GroupStyle(string name) =>
        _groups.FirstOrDefault(g => g.Name.Trim().Equals(name.Trim(), StringComparison.CurrentCultureIgnoreCase));

    /// <summary>
    /// The visible bookmarks in parts: by group (folders in your order, then the ones without a group — empty groups show
    /// too, so you can drop cards in), by site, by tag, or all together.
    /// </summary>
    private void BuildSections(bool withEmptyGroups)
    {
        Sections.Clear();
        var mode = GroupBy;
        if (mode == "none" || Visible.Count == 0 && !(mode == "folder" && withEmptyGroups && _groups.Count > 0))
        {
            var all = new BookmarkSection { Key = "*", Title = "", HasHeader = false, IsGroup = mode == "folder" };
            foreach (var b in Visible) all.Items.Add(b);
            if (Visible.Count > 0) Sections.Add(all);
            return;
        }
        switch (mode)
        {
            case "site":
                foreach (var g in Visible.GroupBy(b => b.Domain, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
                    Sections.Add(Section(g.Key, g.Key, "slate", Glyphs.Globe, false, g));
                break;
            case "tag":
                var tagged = Visible.SelectMany(b => b.TagList.Select(t => (Tag: t, B: b))).GroupBy(x => x.Tag, StringComparer.CurrentCultureIgnoreCase)
                    .OrderBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase);
                foreach (var g in tagged) Sections.Add(Section("#" + g.Key, "#" + g.Key, "teal", Glyphs.Tag, false, g.Select(x => x.B)));
                var untagged = Visible.Where(b => b.TagList.Count == 0).ToList();
                if (untagged.Count > 0) Sections.Add(Section("", "No tags", "slate", Glyphs.Tag, false, untagged));
                break;
            default:
                var names = Visible.Select(b => b.Folder.Trim()).Where(x => x.Length > 0);
                if (withEmptyGroups) names = names.Concat(_groups.Select(g => g.Name.Trim()).Where(x => x.Length > 0));
                foreach (var name in names.Distinct(StringComparer.CurrentCultureIgnoreCase)
                             .OrderBy(x => GroupStyle(x)?.Order ?? double.MaxValue).ThenBy(x => x, StringComparer.CurrentCultureIgnoreCase))
                {
                    var style = GroupStyle(name);
                    Sections.Add(Section(name, name, style?.Color ?? "sky", style?.Icon is { Length: > 0 } i ? i : Glyphs.Folder, true,
                        Visible.Where(b => b.Folder.Trim().Equals(name, StringComparison.CurrentCultureIgnoreCase)), style?.Collapsed ?? false));
                }
                var loose = Visible.Where(b => b.Folder.Trim().Length == 0).ToList();
                if (loose.Count > 0 || (withEmptyGroups && Sections.Count > 0)) Sections.Add(Section("", Sections.Count == 0 ? "Bookmarks" : "Not in a group", "slate", Glyphs.Bookmark, true, loose));
                if (Sections.Count == 1 && Sections[0].IsUngrouped)
                {
                    // nothing grouped yet: no header needed
                    var only = Sections[0];
                    Sections.Clear();
                    var all = new BookmarkSection { Key = "", Title = "", HasHeader = false, IsGroup = true };
                    foreach (var b in only.Items) all.Items.Add(b);
                    Sections.Add(all);
                }
                break;
        }
    }

    private static BookmarkSection Section(string key, string title, string color, string icon, bool isGroup, IEnumerable<Bookmark> items, bool collapsed = false)
    {
        var s = new BookmarkSection { Key = key, Title = title, Color = color, Icon = icon, IsGroup = isGroup, HasHeader = true, IsCollapsed = collapsed };
        foreach (var b in items) s.Items.Add(b);
        return s;
    }

    private Task SaveGroupsAsync() => _store.SetSecureAsync(GroupsKey, JsonSerializer.Serialize(_groups));

    private BookmarkGroupStyle EnsureGroup(string name)
    {
        if (GroupStyle(name) is { } had) return had;
        var g = new BookmarkGroupStyle { Name = name.Trim(), Order = _groups.Count == 0 ? 0 : _groups.Max(x => x.Order) + 1, Color = Palettes.Tags[_groups.Count % Palettes.Tags.Count].Key };
        _groups.Add(g);
        return g;
    }

    // ----- groups (1.4.9) -----

    [RelayCommand]
    private async Task NewGroup()
    {
        var dialog = new ViewModels.Dialogs.CategoryDialogViewModel("New group", "A group of links on the page — drag cards into it, or pick it in a bookmark's Group.",
            "e.g. Poker tools, News, Work", ViewModels.Dialogs.CategoryDialogViewModel.GroupIcons, color: Palettes.Tags[_groups.Count % Palettes.Tags.Count].Key,
            validate: n => GroupStyle(n) != null || _all.Any(b => b.Folder.Trim().Equals(n.Trim(), StringComparison.CurrentCultureIgnoreCase)) ? "There's a group with that name" : null);
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        var g = EnsureGroup(dialog.Name);
        g.Icon = dialog.Icon;
        g.Color = dialog.Color;
        await SaveGroupsAsync();
        if (GroupBy != "folder") GroupBy = "folder";
        RefreshSide();
        Apply();
    }

    [RelayCommand]
    private async Task EditGroup(BookmarkSection? section)
    {
        if (section is not { IsGroup: true, Key.Length: > 0 }) return;
        var old = section.Key;
        var style = GroupStyle(old);
        var dialog = new ViewModels.Dialogs.CategoryDialogViewModel("Group", "Its name, icon and colour.", "Name", ViewModels.Dialogs.CategoryDialogViewModel.GroupIcons,
            old, style?.Icon ?? Glyphs.Folder, style?.Color ?? section.Color, deleteText: "Delete the group",
            validate: n => !n.Equals(old, StringComparison.CurrentCultureIgnoreCase) && (GroupStyle(n) != null || _all.Any(b => b.Folder.Trim().Equals(n, StringComparison.CurrentCultureIgnoreCase))) ? "There's a group with that name" : null);
        var result = await _dialogs.ShowAsync(dialog);
        if (result is "delete") { await DeleteGroup(section); return; }
        if (result is not true) return;
        var g = EnsureGroup(old);
        g.Icon = dialog.Icon;
        g.Color = dialog.Color;
        if (!dialog.Name.Equals(old, StringComparison.CurrentCulture))
        {
            g.Name = dialog.Name.Trim();
            var changed = _all.Where(b => b.Folder.Trim().Equals(old, StringComparison.CurrentCultureIgnoreCase)).ToList();
            foreach (var b in changed) b.Folder = g.Name;
            if (changed.Count > 0) await _store.UpdateRangeAsync(changed);
        }
        await SaveGroupsAsync();
        RefreshSide();
        Apply();
    }

    [RelayCommand]
    private async Task DeleteGroup(BookmarkSection? section)
    {
        if (section is not { IsGroup: true, Key.Length: > 0 }) return;
        var name = section.Key;
        var inside = _all.Where(b => b.Folder.Trim().Equals(name, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (inside.Count > 0 && !await _dialogs.ConfirmAsync($"Delete the group “{name}”?", $"Its {inside.Count} link{(inside.Count == 1 ? "" : "s")} stay — they just won't be in a group.", "Delete the group")) return;
        foreach (var b in inside) b.Folder = "";
        if (inside.Count > 0) await _store.UpdateRangeAsync(inside);
        _groups.RemoveAll(g => g.Name.Trim().Equals(name, StringComparison.CurrentCultureIgnoreCase));
        await SaveGroupsAsync();
        if (SelectedFilter.Payload is string open && open.Equals(name, StringComparison.CurrentCultureIgnoreCase)) SelectedFilter = AllFilter;
        RefreshSide();
        Apply();
    }

    [RelayCommand]
    private async Task ToggleGroupCollapsed(BookmarkSection? section)
    {
        if (section == null) return;
        section.IsCollapsed = !section.IsCollapsed;
        if (section.IsGroup && section.Key.Length > 0)
        {
            EnsureGroup(section.Key).Collapsed = section.IsCollapsed;
            await SaveGroupsAsync();
        }
    }

    [RelayCommand] private Task MoveGroupUp(BookmarkSection? section) => MoveGroupAsync(section, -1);
    [RelayCommand] private Task MoveGroupDown(BookmarkSection? section) => MoveGroupAsync(section, 1);

    private async Task MoveGroupAsync(BookmarkSection? section, int by)
    {
        if (section is not { IsGroup: true, Key.Length: > 0 }) return;
        var order = Sections.Where(x => x.IsGroup && x.Key.Length > 0).Select(x => x.Key).ToList();
        int i = order.FindIndex(k => k.Equals(section.Key, StringComparison.CurrentCultureIgnoreCase));
        int j = i + by;
        if (i < 0 || j < 0 || j >= order.Count) return;
        (order[i], order[j]) = (order[j], order[i]);
        for (int k = 0; k < order.Count; k++) EnsureGroup(order[k]).Order = k;
        await SaveGroupsAsync();
        RefreshSide();
        Apply();
    }

    /// <summary>Every link of a group in the browser (asks first when there are many).</summary>
    [RelayCommand]
    private async Task OpenAll(BookmarkSection? section)
    {
        if (section == null || section.Items.Count == 0) return;
        if (section.Items.Count > 8 && !await _dialogs.ConfirmAsync($"Open {section.Items.Count} links?", "Each opens in your browser.", "Open them")) return;
        foreach (var b in section.Items.Take(40).ToList()) await Open(b);
    }

    /// <summary>A new bookmark straight into a group.</summary>
    [RelayCommand]
    private async Task AddToGroup(BookmarkSection? section)
    {
        var url = await _dialogs.PromptAsync("Add a bookmark", section?.Key is { Length: > 0 } g ? $"Into “{g}”." : null, "", "https://…", "Add");
        if (!string.IsNullOrWhiteSpace(url)) await AddUrlAsync(url, section?.Key ?? "");
    }

    /// <summary>Cards dragged: inside a group (a new order) or into another group (a new group for it).</summary>
    [RelayCommand]
    private async Task ReorderBookmarks(ReorderEventArgs? args)
    {
        if (args?.Item is not Bookmark moved) return;
        if (args.TargetTag is BookmarkSection target && target.IsGroup && GroupBy == "folder" && target.Key != "*"
            && !moved.Folder.Trim().Equals(target.Key, StringComparison.CurrentCultureIgnoreCase))
            moved.Folder = target.Key;
        // the order as shown, across the groups
        int i = 0;
        var shown = Sections.SelectMany(x => x.Items).ToList();
        foreach (var b in shown) b.SortOrder = i++;
        var rest = _all.Except(shown).OrderBy(b => b.SortOrder).ThenByDescending(b => b.CreatedAt).ToList();
        foreach (var b in rest) b.SortOrder = i++;
        await _store.RunAsync(db =>
        {
            foreach (var b in shown.Concat(rest))
            {
                db.Attach(b);
                db.Entry(b).Property(x => x.SortOrder).IsModified = true;
            }
            db.SaveChanges();
        });
        // the one moved: its group too
        _dirty.Remove(moved);
        moved.UpdatedAt = DateTime.Now;
        await _store.UpdateAsync(moved);
        foreach (var sct in Sections) sct.RaiseCount();
        RefreshSide();
    }

    /// <summary>The card's own look: style, colour, a badge, its picture, what shows on it.</summary>
    [RelayCommand]
    private async Task Customize(Bookmark? b)
    {
        b ??= Selected;
        if (b == null) return;
        var dialog = new ViewModels.Dialogs.BookmarkCardDialogViewModel(b, FolderNames.ToList(), CardStyle);
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        dialog.Apply(b);
        b.EffectiveStyle = b.CardStyle.Length > 0 ? b.CardStyle : CardStyle;
        _dirty.Add(b);
        await FlushAsync();
        if (dialog.RefetchImage && _web.IsAvailable) await FetchPreviewAsync(b);
        if (dialog.Folder.Trim().Length > 0) EnsureGroup(dialog.Folder.Trim());
        await SaveGroupsAsync();
        RefreshSide();
        Apply();
    }

    // ----- commands -----

    [RelayCommand] private void SelectFilter(SideFilter? filter) { if (filter != null) SelectedFilter = filter; }
    [RelayCommand] private void ShowCards() => IsCards = true;
    [RelayCommand] private void ShowList() => IsCards = false;
    [RelayCommand] private void ClearSearch() => Search = "";
    [RelayCommand] private void Select(Bookmark? b) => Selected = b;
    [RelayCommand] private void CloseDetail() => Selected = null;

    [RelayCommand]
    private async Task Open(Bookmark? b)
    {
        if (b == null) return;
        UiCommands.OpenUrl.Execute(b.Url);
        b.Visits++;
        b.LastVisitedAt = DateTime.Now;
        if (b.IsReadLater) b.IsReadLater = false;
        _dirty.Add(b);
        await FlushAsync();
        RefreshSide();
    }

    [RelayCommand]
    private void CopyLink(Bookmark? b)
    {
        if (b != null) Security.SecureClipboard.Copy(b.Url, sensitive: false, "Link copied");
    }

    [RelayCommand]
    private async Task Add()
    {
        var url = await _dialogs.PromptAsync("Add a bookmark", "Paste a web address. The title, description, icon and a preview image are fetched for you.", "", "https://…", "Add");
        if (!string.IsNullOrWhiteSpace(url)) await AddUrlAsync(url);
    }

    public async Task<Bookmark?> AddUrlAsync(string url, string folder = "")
    {
        url = url.Trim();
        if (!url.Contains("://")) url = "https://" + url;
        if (!Uri.TryCreate(url, UriKind.Absolute, out _)) { _toasts.Warning("That doesn't look like a web address"); return null; }
        if (_all.FirstOrDefault(b => b.Url.Equals(url, StringComparison.OrdinalIgnoreCase)) is { } existing)
        {
            _toasts.Info("You already have that bookmark");
            Selected = existing;
            return existing;
        }
        var b = new Bookmark
        {
            Url = url, Title = Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : url,
            Folder = folder.Length > 0 ? folder : SelectedFilter.Payload as string ?? "",
            IsFavorite = SelectedFilter == FavoritesFilter, IsReadLater = SelectedFilter == LaterFilter,
            // new ones first in their group
            SortOrder = _all.Count == 0 ? 0 : _all.Min(x => x.SortOrder) - 1,
            EffectiveStyle = CardStyle
        };
        await _store.AddAsync(b);
        _all.Add(b);
        RefreshSide();
        Apply();
        Selected = b;
        await FetchPreviewAsync(b);
        return b;
    }

    private async Task FetchPreviewAsync(Bookmark b)
    {
        if (!_web.IsAvailable) return;
        IsBusy = true;
        try
        {
            if (YouTube.VideoId(b.Url) is { } videoId)
            {
                var json = await _web.GetStringAsync($"https://www.youtube.com/oembed?url={Uri.EscapeDataString(YouTube.WatchUrl(videoId))}&format=json");
                if (json != null)
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(json);
                        if (doc.RootElement.TryGetProperty("title", out var t)) b.Title = t.GetString() ?? b.Title;
                        if (doc.RootElement.TryGetProperty("author_name", out var a)) b.Description = "YouTube · " + a.GetString();
                    }
                    catch (JsonException) { }
                }
                b.Image = await _web.GetImageAsync(YouTube.ThumbnailUrl(videoId), 480);
                b.Icon = await _web.GetImageAsync("https://www.youtube.com/favicon.ico", 64);
            }
            else
            {
                var preview = await _web.GetPreviewAsync(b.Url);
                if (preview != null)
                {
                    if (preview.Title.Length > 0) b.Title = preview.Title.Length > 160 ? preview.Title[..160] : preview.Title;
                    if (preview.Description.Length > 0) b.Description = preview.Description.Length > 300 ? preview.Description[..300] + "…" : preview.Description;
                    // a picture you picked yourself stays
                    if (preview.ImageUrl != null && !b.CustomImage) b.Image = await _web.GetImageAsync(preview.ImageUrl, 480);
                    if (preview.IconUrl != null) b.Icon = await _web.GetImageAsync(preview.IconUrl, 64);
                }
            }
            await _store.UpdateAsync(b);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RefreshPreview(Bookmark? b)
    {
        b ??= Selected;
        if (b == null) return;
        if (!_web.IsAvailable) { _toasts.Info("You're offline (or online features are off in Settings)"); return; }
        await FetchPreviewAsync(b);
    }

    [RelayCommand]
    private async Task Delete(Bookmark? b)
    {
        b ??= Selected;
        if (b == null) return;
        _dirty.Remove(b);
        await _store.DeleteAsync(b);
        _all.Remove(b);
        if (ReferenceEquals(Selected, b)) Selected = null;
        RefreshSide();
        Apply();
        _toasts.Show("Bookmark deleted", ToastKind.Info, "Undo", async () =>
        {
            b.Id = 0;
            await _store.AddAsync(b);
            _all.Add(b);
            RefreshSide();
            Apply();
        });
    }

    [RelayCommand] private void ToggleFavorite(Bookmark? b) { b ??= Selected; if (b != null) { b.IsFavorite = !b.IsFavorite; _dirty.Add(b); _ = FlushAsync(); RefreshSide(); } }
    [RelayCommand] private void ToggleLater(Bookmark? b) { b ??= Selected; if (b != null) { b.IsReadLater = !b.IsReadLater; _dirty.Add(b); _ = FlushAsync(); RefreshSide(); } }

    [RelayCommand]
    private async Task RenameFolder(SideFilter? filter)
    {
        if (filter?.Payload is not string folder) return;
        var name = await _dialogs.PromptAsync("Rename folder", null, folder, "Folder name", "Rename");
        if (string.IsNullOrWhiteSpace(name)) return;
        var changed = _all.Where(b => b.Folder.Trim().Equals(folder, StringComparison.CurrentCultureIgnoreCase)).ToList();
        foreach (var b in changed) b.Folder = name.Trim();
        await _store.UpdateRangeAsync(changed);
        RefreshSide();
        Apply();
    }

    [RelayCommand]
    private async Task MoveToFolder(Bookmark? b)
    {
        b ??= Selected;
        if (b == null) return;
        var name = await _dialogs.PromptAsync("Move to folder", "Type a folder name (new or existing). Leave empty for no folder.", b.Folder, "e.g. Work/Tools", "Move");
        if (name == null) return;
        b.Folder = name.Trim();
        _dirty.Add(b);
        await FlushAsync();
        RefreshSide();
        Apply();
    }

    // ----- import / export -----

    [RelayCommand]
    private async Task ImportFile()
    {
        var dialog = new OpenFileDialog { Title = "Import bookmarks", Filter = "Bookmark exports (*.html;*.htm;*.json)|*.html;*.htm;*.json|All files|*.*" };
        if (dialog.ShowDialog() != true) return;
        var text = await File.ReadAllTextAsync(dialog.FileName);
        var items = dialog.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? ParseChromium(text) : ParseNetscape(text);
        await ImportAsync(items, Path.GetFileNameWithoutExtension(dialog.FileName));
    }

    /// <summary>Reads Chrome's or Edge's bookmarks straight from this PC's browser profile (read-only).</summary>
    [RelayCommand]
    private async Task ImportBrowser(string? browser)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var path = browser switch
        {
            "edge" => Path.Combine(local, "Microsoft", "Edge", "User Data", "Default", "Bookmarks"),
            "brave" => Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data", "Default", "Bookmarks"),
            _ => Path.Combine(local, "Google", "Chrome", "User Data", "Default", "Bookmarks")
        };
        if (!File.Exists(path)) { _toasts.Info($"No {BrowserName(browser)} bookmarks found on this PC"); return; }
        string text;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(fs);
            text = await reader.ReadToEndAsync();
        }
        catch (IOException ex)
        {
            _toasts.Warning("Couldn't read the browser's bookmarks: " + ex.Message);
            return;
        }
        await ImportAsync(ParseChromium(text), BrowserName(browser));
    }

    private static string BrowserName(string? key) => key switch { "edge" => "Edge", "brave" => "Brave", _ => "Chrome" };

    private async Task ImportAsync(List<(string Url, string Title, string Folder, DateTime? Added)> items, string source)
    {
        var known = _all.Select(b => b.Url).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var fresh = items.Where(i => i.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase) && known.Add(i.Url))
            .Select(i => new Bookmark { Url = i.Url, Title = i.Title, Folder = i.Folder, CreatedAt = i.Added ?? DateTime.Now }).ToList();
        if (fresh.Count == 0) { _toasts.Info(items.Count == 0 ? "No bookmarks found in that file" : "Everything there is already in your bookmarks"); return; }
        if (!await _dialogs.ConfirmAsync($"Import {fresh.Count} bookmarks?", $"From {source}. Folders are kept. Previews are fetched when you open or refresh a bookmark.", "Import")) return;
        await _store.AddRangeAsync(fresh);
        _all.AddRange(fresh);
        RefreshSide();
        Apply();
        _toasts.Success($"Imported {fresh.Count} bookmarks");
    }

    [RelayCommand]
    private async Task Export()
    {
        var dialog = new SaveFileDialog { Title = "Export bookmarks", Filter = "Bookmarks file (*.html)|*.html", FileName = "satchel-bookmarks.html" };
        if (dialog.ShowDialog() != true) return;
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE NETSCAPE-Bookmark-file-1>");
        sb.AppendLine("<META HTTP-EQUIV=\"Content-Type\" CONTENT=\"text/html; charset=UTF-8\">");
        sb.AppendLine("<TITLE>Bookmarks</TITLE><H1>Bookmarks</H1><DL><p>");
        foreach (var group in _all.GroupBy(b => b.Folder.Trim()).OrderBy(g => g.Key))
        {
            bool folder = group.Key.Length > 0;
            if (folder) sb.AppendLine($"<DT><H3>{WebUtility.HtmlEncode(group.Key)}</H3><DL><p>");
            foreach (var b in group)
                sb.AppendLine($"<DT><A HREF=\"{WebUtility.HtmlEncode(b.Url)}\" ADD_DATE=\"{new DateTimeOffset(b.CreatedAt).ToUnixTimeSeconds()}\">{WebUtility.HtmlEncode(b.DisplayTitle)}</A>");
            if (folder) sb.AppendLine("</DL><p>");
        }
        sb.AppendLine("</DL><p>");
        await File.WriteAllTextAsync(dialog.FileName, sb.ToString(), Encoding.UTF8);
        _toasts.Success($"Exported {_all.Count} bookmarks (not encrypted)");
    }

    /// <summary>The bookmarks HTML every browser exports (Netscape format): folders from &lt;H3&gt;, links from &lt;A HREF&gt;.</summary>
    public static List<(string Url, string Title, string Folder, DateTime? Added)> ParseNetscape(string html)
    {
        var result = new List<(string, string, string, DateTime?)>();
        var folders = new Stack<string>();
        string? pendingFolder = null;
        foreach (Match m in NetscapeToken().Matches(html))
        {
            if (m.Groups["h3"].Success) pendingFolder = WebUtility.HtmlDecode(StripTags(m.Groups["h3"].Value)).Trim();
            else if (m.Value.StartsWith("<DL", StringComparison.OrdinalIgnoreCase)) { folders.Push(pendingFolder ?? ""); pendingFolder = null; }
            else if (m.Value.StartsWith("</DL", StringComparison.OrdinalIgnoreCase)) { if (folders.Count > 0) folders.Pop(); }
            else if (m.Groups["href"].Success)
            {
                var path = string.Join("/", folders.Reverse().Where(f => f.Length > 0 && !IsRootFolder(f)));
                DateTime? added = long.TryParse(m.Groups["add"].Value, out var unix) && unix > 0 ? DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime : null;
                result.Add((WebUtility.HtmlDecode(m.Groups["href"].Value), WebUtility.HtmlDecode(StripTags(m.Groups["title"].Value)).Trim(), path, added));
            }
        }
        return result;
    }

    /// <summary>Chrome / Edge / Brave "Bookmarks" JSON.</summary>
    public static List<(string Url, string Title, string Folder, DateTime? Added)> ParseChromium(string json)
    {
        var result = new List<(string, string, string, DateTime?)>();
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("roots", out var roots)) return result;
            void Walk(JsonElement node, string path)
            {
                var type = node.TryGetProperty("type", out var t) ? t.GetString() : null;
                var name = node.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                if (type == "url" && node.TryGetProperty("url", out var u))
                {
                    DateTime? added = node.TryGetProperty("date_added", out var d) && long.TryParse(d.GetString(), out var micro) && micro > 0
                        ? new DateTime(1601, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddTicks(micro * 10).ToLocalTime() : null;
                    result.Add((u.GetString() ?? "", name, path, added));
                }
                else if (node.TryGetProperty("children", out var children))
                {
                    var sub = IsRootFolder(name) || name.Length == 0 ? path : (path.Length == 0 ? name : path + "/" + name);
                    foreach (var c in children.EnumerateArray()) Walk(c, sub);
                }
            }
            foreach (var root in roots.EnumerateObject())
                if (root.Value.ValueKind == JsonValueKind.Object) Walk(root.Value, "");
        }
        catch (JsonException) { }
        return result;
    }

    private static bool IsRootFolder(string name) => name is "Bookmarks bar" or "Bookmarks Bar" or "Favorites bar" or "Other bookmarks" or "Other favorites" or "Mobile bookmarks" or "Bookmarks Toolbar" or "Bookmarks Menu";

    private static string StripTags(string s) => Regex.Replace(s, "<[^>]+>", "");

    [GeneratedRegex(@"<H3[^>]*>(?<h3>.*?)</H3>|<DL[^>]*>|</DL>|<A\s+[^>]*?HREF=""(?<href>[^""]*)""(?:[^>]*?ADD_DATE=""(?<add>\d+)"")?[^>]*>(?<title>.*?)</A>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex NetscapeToken();

    public void Dispose()
    {
        _saveTimer.Stop();
        if (Selected != null) Selected.PropertyChanged -= OnBookmarkChanged;
    }
}
