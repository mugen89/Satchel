using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>
/// Software 1.5.11: lists of what a task needs (at hand whenever you do it again, with what's missing where you are), the
/// tiles view with icons and pictures of your own, and saying which place this computer is.
/// </summary>
public sealed partial class SoftwareViewModel
{
    // ===== lists =====

    public ObservableCollection<SoftwareList> Lists { get; } = [];
    public ObservableCollection<SideFilter> ListFilters { get; } = [];
    /// <summary>The lists the open entry is on.</summary>
    public ObservableCollection<SoftwareList> SelectedLists { get; } = [];
    private readonly HashSet<SoftwareList> _dirtyLists = [];

    /// <summary>The list open in the middle (null: another view).</summary>
    public SoftwareList? SelectedList => SelectedFilter.Payload as SoftwareList;
    public bool IsListOpen => SelectedList != null;
    public bool HasLists => Lists.Count > 0;
    public bool HasSelectedLists => SelectedLists.Count > 0;

    public static IReadOnlyList<string> ListIcons { get; } =
    [
        Glyphs.Checklist, Glyphs.List, Glyphs.Code, Glyphs.Terminal, Glyphs.Video, Glyphs.Photo, Glyphs.Music, Glyphs.Game, Glyphs.Work, Glyphs.Home,
        Glyphs.Laptop, Glyphs.Database, Glyphs.Cloud, Glyphs.Globe, Glyphs.Tools, Glyphs.Shield, Glyphs.Education, Glyphs.Pen, Glyphs.Box, Glyphs.Flag
    ];

    private async Task LoadListsAsync()
    {
        foreach (var l in Lists) l.PropertyChanged -= OnListChanged;
        var lists = await _store.ListAsync<SoftwareList>(q => q.OrderBy(l => l.SortOrder));
        Lists.Clear();
        foreach (var l in lists)
        {
            Lists.Add(l);
            l.PropertyChanged += OnListChanged;
        }
        RebuildListFilters();
    }

    /// <summary>The lists in the side panel, made again (another name, icon or colour, one more or one fewer); the open one stays open.</summary>
    private void RebuildListFilters()
    {
        var selectedKey = SelectedFilter.Key;
        ListFilters.Clear();
        foreach (var l in Lists.OrderBy(l => l.SortOrder))
        {
            var f = new SideFilter("list:" + l.Id, l.DisplayName, l.Icon, l, l.Color);
            ListFilters.Add(f);
#pragma warning disable MVVMTK0034 // the same list after a rebuild: swap its filter without filtering again
            if (f.Key == selectedKey && !ReferenceEquals(f, SelectedFilter))
            {
                _selectedFilter.IsSelected = false;
                _selectedFilter = f;
                f.IsSelected = true;
                OnPropertyChanged(nameof(SelectedFilter));
            }
#pragma warning restore MVVMTK0034
        }
        if (selectedKey.StartsWith("list:", StringComparison.Ordinal) && ListFilters.All(f => f.Key != selectedKey)) SelectedFilter = AllFilter;
        CountLists();
        OnPropertyChanged(nameof(HasLists));
        OnPropertyChanged(nameof(ListTitle));
    }

    /// <summary>How many entries each list has (the ones you can see).</summary>
    private void CountLists()
    {
        var ids = _all.Select(s => s.Id).ToHashSet();
        foreach (var f in ListFilters)
            if (f.Payload is SoftwareList l) f.Count = l.ItemIds.Count(ids.Contains);
    }

    private void RefreshSelectedLists()
    {
        SelectedLists.Clear();
        if (Selected is { } s)
            foreach (var l in Lists.Where(l => l.Contains(s.Id)).OrderBy(l => l.SortOrder)) SelectedLists.Add(l);
        OnPropertyChanged(nameof(HasSelectedLists));
    }

    /// <summary>Another view was picked (a list, or not one).</summary>
    private void ListSelectionChanged()
    {
        foreach (var n in new[] { nameof(SelectedList), nameof(IsListOpen), nameof(ListCaption), nameof(MissingHereCount), nameof(CanInstallMissing), nameof(InstallMissingText) })
            OnPropertyChanged(n);
        // 2.0.0: the settings files' view, in or out
        RaiseSettings();
        RaiseStartup();
        RaiseEnvironment();
    }

    private void OnListChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not SoftwareList l || e.PropertyName is not (nameof(SoftwareList.Name) or nameof(SoftwareList.Notes) or nameof(SoftwareList.Icon)
                or nameof(SoftwareList.Color) or nameof(SoftwareList.ItemsJson) or nameof(SoftwareList.SortOrder)))
            return;
        _dirtyLists.Add(l);
        _saveTimer.Stop();
        _saveTimer.Start();
        if (e.PropertyName == nameof(SoftwareList.Name) && ListFilters.FirstOrDefault(f => ReferenceEquals(f.Payload, l)) is { } filter)
        {
            filter.Title = l.DisplayName;
            if (ReferenceEquals(l, SelectedList)) OnPropertyChanged(nameof(ListTitle));
        }
        if (e.PropertyName == nameof(SoftwareList.ItemsJson))
        {
            CountLists();
            if (ReferenceEquals(l, SelectedList)) Apply();
            RefreshSelectedLists();
        }
    }

    private CategoryDialogViewModel ListDialog(string heading, string hint, SoftwareList? list = null) =>
        new(heading, hint, "Edit a video, Python data work, A new PC…", ListIcons, list?.Name ?? "", list?.Icon ?? Glyphs.Checklist, list?.Color ?? "teal",
            list == null ? null : "Delete list",
            n => Lists.Any(x => !ReferenceEquals(x, list) && x.Name.Trim().Equals(n.Trim(), StringComparison.CurrentCultureIgnoreCase)) ? "There's a list with that name already" : null);

    private async Task<SoftwareList> AddListAsync(SoftwareList list)
    {
        list.SortOrder = Lists.Count == 0 ? 0 : Lists.Max(l => l.SortOrder) + 1;
        await _store.AddAsync(list);
        list.PropertyChanged += OnListChanged;
        Lists.Add(list);
        RebuildListFilters();
        return list;
    }

    private void Open(SoftwareList list)
    {
        Search = "";
        if (ListFilters.FirstOrDefault(f => ReferenceEquals(f.Payload, list)) is { } f) SelectedFilter = f;
    }

    /// <summary>A new list: its name, icon and colour — then tick what's on it.</summary>
    [RelayCommand]
    public async Task NewList()
    {
        var dialog = ListDialog("New list", "What a task needs — “Edit a video”, “Python data work”, “A new PC”. Then tick what's on it: the list shows what's missing wherever you are.");
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        var list = await AddListAsync(new SoftwareList { Name = dialog.Name.Trim(), Icon = dialog.Icon, Color = dialog.Color });
        Open(list);
        if (_all.Count > 0) await EditListItems(list);
    }

    /// <summary>A list of what's shown now (a category, a search, Must have…).</summary>
    [RelayCommand]
    private async Task NewListFromShown()
    {
        var ids = Groups.SelectMany(g => g.Items).Select(s => s.Id).ToList();
        if (ids.Count == 0) { _toasts.Info("Nothing is shown to make a list of"); return; }
        var dialog = ListDialog("New list", ids.Count == 1 ? "A list with the entry shown now — add more later." : $"A list of the {ids.Count} entries shown now — add more, or take some off, later.");
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        var list = new SoftwareList { Name = dialog.Name.Trim(), Icon = dialog.Icon, Color = dialog.Color };
        list.SetItems(ids);
        Open(await AddListAsync(list));
        _toasts.Success(ids.Count == 1 ? $"“{list.DisplayName}” has 1 entry" : $"“{list.DisplayName}” has {ids.Count} entries");
    }

    /// <summary>Ticks what's on a list (and unticks what isn't).</summary>
    [RelayCommand]
    public async Task EditListItems(SoftwareList? list)
    {
        list ??= SelectedList;
        if (list == null) return;
        if (_all.Count == 0) { _toasts.Info("Add programs, libraries or scripts first — then put them on the list"); return; }
        var dialog = new SoftwarePickDialogViewModel($"What's on “{list.DisplayName}”",
            "Tick what the task needs: programs, libraries, scripts. The list shows what's missing at the place you're at.", _all, list.ItemIds, "Save");
        if (await _dialogs.ShowAsync(dialog) is not List<int> ids) return;
        list.SetItems(ids);
        await FlushAsync();
    }

    [RelayCommand]
    private async Task EditList(SoftwareList? list)
    {
        list ??= SelectedList;
        if (list == null) return;
        var dialog = ListDialog("List", "Its name, icon and colour.", list);
        var result = await _dialogs.ShowAsync(dialog);
        if (result is "delete")
        {
            await DeleteList(list);
            return;
        }
        if (result is not true) return;
        list.Name = dialog.Name.Trim();
        list.Icon = dialog.Icon;
        list.Color = dialog.Color;
        await FlushAsync();
        RebuildListFilters();
    }

    /// <summary>A copy to change for another task (the same entries and notes).</summary>
    [RelayCommand]
    private async Task DuplicateList(SoftwareList? list)
    {
        list ??= SelectedList;
        if (list == null) return;
        await FlushAsync();
        var copy = new SoftwareList { Name = list.DisplayName + " (copy)", Notes = list.Notes, Icon = list.Icon, Color = list.Color, ItemsJson = list.ItemsJson, IsPrivate = list.IsPrivate };
        Open(await AddListAsync(copy));
        _toasts.Success($"“{copy.DisplayName}” — change it to fit the other task");
    }

    [RelayCommand]
    private async Task DeleteList(SoftwareList? list)
    {
        list ??= SelectedList;
        if (list == null) return;
        await FlushAsync();
        list.PropertyChanged -= OnListChanged;
        Lists.Remove(list);
        await _store.DeleteAsync(list);
        RebuildListFilters();
        RefreshSelectedLists();
        _toasts.Show($"“{list.DisplayName}” deleted — its entries stay in Software", ToastKind.Info, "Undo", async () =>
        {
            list.Id = 0;
            await _store.AddAsync(list);
            list.PropertyChanged += OnListChanged;
            Lists.Add(list);
            RebuildListFilters();
            RefreshSelectedLists();
        }, durationMs: 6000);
    }

    /// <summary>Puts an entry on a list — or on a new one.</summary>
    [RelayCommand]
    private async Task AddToList(SoftwareItem? s)
    {
        s ??= Selected;
        if (s == null) return;
        var options = Lists.Where(l => !l.Contains(s.Id)).OrderBy(l => l.SortOrder)
            .Select(l => new PickOption(l.DisplayName, l.ItemIds.Count == 1 ? "1 entry" : $"{l.ItemIds.Count} entries", l.Icon, l, l.Color)).ToList();
        options.Add(new PickOption("A new list…", "Name it — this is the first thing on it", Glyphs.Add, "new", "slate"));
        if (await _dialogs.ShowAsync(new PickDialogViewModel($"Put {s.DisplayName} on a list", "A list of what a task needs.", options, "Search the lists")) is not PickOption picked)
            return;
        var list = picked.Value as SoftwareList;
        if (picked.Value is "new")
        {
            var dialog = ListDialog("New list", $"What a task needs — {s.DisplayName} is the first thing on it.");
            if (await _dialogs.ShowAsync(dialog) is not true) return;
            list = await AddListAsync(new SoftwareList { Name = dialog.Name.Trim(), Icon = dialog.Icon, Color = dialog.Color });
        }
        if (list == null) return;
        list.SetItems(list.ItemIds.Append(s.Id));
        await FlushAsync();
        _toasts.Success($"{s.DisplayName} is on “{list.DisplayName}”");
    }

    /// <summary>Takes an entry off the open list (right-click in the list).</summary>
    [RelayCommand]
    private Task RemoveFromList(SoftwareItem? s)
    {
        s ??= Selected;
        return s != null && SelectedList is { } list ? TakeOffAsync(s, list) : Task.CompletedTask;
    }

    /// <summary>Takes the open entry off one of its lists (the × on its chip).</summary>
    [RelayCommand]
    private Task RemoveFromThisList(SoftwareList? list) => Selected is { } s && list != null ? TakeOffAsync(s, list) : Task.CompletedTask;

    private async Task TakeOffAsync(SoftwareItem s, SoftwareList list)
    {
        if (!list.Contains(s.Id)) return;
        list.SetItems(list.ItemIds.Where(i => i != s.Id));
        await FlushAsync();
        _toasts.Show($"{s.DisplayName} is off “{list.DisplayName}”", ToastKind.Info, "Undo", async () =>
        {
            list.SetItems(list.ItemIds.Append(s.Id));
            await FlushAsync();
        }, durationMs: 5000);
    }

    [RelayCommand]
    private void OpenList(SoftwareList? list)
    {
        if (list != null) Open(list);
    }

    /// <summary>Checks the open list's entries at this place.</summary>
    [RelayCommand]
    private Task CheckList() => SelectedList is { } list ? CheckItemsAsync(_all.Where(s => list.Contains(s.Id)).ToList(), list) : Task.CompletedTask;

    /// <summary>The list as a Markdown checklist: its notes, then each entry (ticked when it's installed here).</summary>
    public string ListMarkdown(SoftwareList list)
    {
        var sb = new StringBuilder("# ").Append(list.DisplayName).Append("\n\n");
        if (list.Notes.Trim().Length > 0) sb.Append(list.Notes.Trim()).Append("\n\n");
        foreach (var s in _all.Where(s => list.Contains(s.Id)).OrderBy(s => s.Kind).ThenBy(s => s.DisplayName, StringComparer.CurrentCultureIgnoreCase)) AppendEntry(sb, s);
        return sb.ToString();
    }

    [RelayCommand]
    private async Task ExportList()
    {
        if (SelectedList is not { } list) return;
        var dialog = new SaveFileDialog { FileName = FileVault.SafeFileName(list.DisplayName) + ".md", Filter = "Markdown|*.md", Title = "Export the list" };
        if (dialog.ShowDialog() != true) return;
        await FlushAsync();
        await WriteAsync(dialog.FileName, ListMarkdown(list), $"Exported “{list.DisplayName}”");
    }

    // ===== the view: rows or tiles =====

    public bool IsIconView => _settings.Current.SoftwareLayout == "icons";
    public string TileSize => _settings.Current.SoftwareTileSize is "small" or "large" ? _settings.Current.SoftwareTileSize : "medium";
    public double TileWidth => TileSize switch { "small" => 88, "large" => 140, _ => 112 };
    public double TileIconSize => TileSize switch { "small" => 32, "large" => 64, _ => 46 };
    public bool IsSmallTiles => TileSize == "small";
    public bool IsMediumTiles => TileSize == "medium";
    public bool IsLargeTiles => TileSize == "large";

    [RelayCommand]
    private void SetLayout(string? layout)
    {
        var value = layout == "icons" ? "icons" : "list";
        if (_settings.Current.SoftwareLayout != value) _settings.Current.SoftwareLayout = value;
        OnPropertyChanged(nameof(IsIconView));
    }

    [RelayCommand]
    private void SetTileSize(string? size)
    {
        var value = size is "small" or "large" ? size : "medium";
        if (_settings.Current.SoftwareTileSize != value) _settings.Current.SoftwareTileSize = value;
        foreach (var n in new[] { nameof(TileSize), nameof(TileWidth), nameof(TileIconSize), nameof(IsSmallTiles), nameof(IsMediumTiles), nameof(IsLargeTiles) })
            OnPropertyChanged(n);
    }

    // ===== an entry's icon: a picture of your own, one of Satchel's icons, a colour =====

    [RelayCommand]
    private async Task ChangeIcon(SoftwareItem? s)
    {
        s ??= Selected;
        if (s == null) return;
        var dialog = new SoftwareIconDialogViewModel(s);
        if (await _dialogs.ShowAsync(dialog) is true) dialog.ApplyTo(s);
    }

    /// <summary>A file dropped on its icon: the picture in it, or the icon inside a program (.exe, .dll, .ico).</summary>
    public bool SetPictureFromFile(SoftwareItem s, string path)
    {
        var png = SoftwareService.PictureFromFile(path);
        if (png == null)
        {
            _toasts.Info($"{Path.GetFileName(path)} has no picture or icon in it");
            return false;
        }
        s.Picture = png;
        return true;
    }

    // ===== which place this computer is =====

    /// <summary>"Change": this computer is at another place (or a new one).</summary>
    [RelayCommand]
    private async Task ChangePlace()
    {
        // 1.5.14: drives aren't places a computer is at
        var options = ComputerPlaces.Select(p => new PickOption(p.Name, ReferenceEquals(p, ThisPlace) ? "This computer is here now"
                : p.ComputerList.Count switch { 0 => "No computer yet", 1 => "1 computer", var n => $"{n} computers" }, p.Icon, p, p.Color))
            .ToList();
        options.Add(new PickOption("A new place…", "Home, Work, a laptop you travel with…", Glyphs.Add, "new", "slate"));
        if (await _dialogs.ShowAsync(new PickDialogViewModel($"Which place is this computer ({ThisComputer})?",
                "What's installed, and where your scripts are, is kept for each place.", options)) is not PickOption picked)
            return;
        if (picked.Value is SoftwarePlace place)
        {
            if (!ReferenceEquals(place, ThisPlace)) await SetThisPlace(place);
        }
        else if (picked.Value is "new") await AddPlaceAsync(thisComputer: true);
    }
}
