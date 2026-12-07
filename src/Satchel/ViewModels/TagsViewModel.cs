using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>2.0.0: a tag in the Tags page's list.</summary>
public sealed partial class TagListItem(string name, string key, int count, IReadOnlyList<string> tabs) : ObservableObject
{
    public string Name { get; } = name;
    public string Key { get; } = key;
    public int Count { get; } = count;
    /// <summary>The tabs it's in, the most first ("Notes, Tasks and 2 more").</summary>
    public string TabsText { get; } = TabsOf(tabs);

    /// <summary>"Notes", "Notes and Tasks", "Notes, Tasks and 2 more".</summary>
    public static string TabsOf(IReadOnlyList<string> tabs) => tabs.Count switch
    {
        0 => "",
        1 => TagsViewModel.TabTitle(tabs[0]),
        2 => $"{TagsViewModel.TabTitle(tabs[0])} and {TagsViewModel.TabTitle(tabs[1])}",
        _ => $"{TagsViewModel.TabTitle(tabs[0])}, {TagsViewModel.TabTitle(tabs[1])} and {tabs.Count - 2} more"
    };
    public string Title => "#" + Name;
    public string Badge => Count.ToString("#,0", CultureInfo.CurrentCulture);
    [ObservableProperty] private bool _isSelected;
}

/// <summary>2.0.0: something with the tag, on the tag's page.</summary>
public sealed class TagRow
{
    public required TagHit Hit { get; init; }
    public string Title => Hit.Title;
    public required string Glyph { get; init; }
    public required string TabTitle { get; init; }
    /// <summary>"task · Due 3 May · changed yesterday".</summary>
    public required string Caption { get; init; }
    /// <summary>Its other tags: a click opens that tag's page.</summary>
    public required IReadOnlyList<string> Others { get; init; }
    public string? Color => Hit.Color;
    public bool HasColor => !string.IsNullOrEmpty(Hit.Color);
    public string TakeOffTip { get; init; } = "";
}

/// <summary>2.0.0: what has the tag in one tab.</summary>
public sealed class TagGroup(string title, string glyph, IReadOnlyList<TagRow> rows)
{
    public string Title { get; } = title;
    public string Glyph { get; } = glyph;
    public IReadOnlyList<TagRow> Rows { get; } = rows;
}

/// <summary>
/// 2.0.0, Tags across tabs: every tag in every tab, and a page per tag with everything that has it — a note, a task, a file,
/// a bookmark… — to open where it is. A tag can be renamed (or put together with another), pinned to the sidebar, taken off
/// one thing or off everything (it waits in Recently deleted).
/// </summary>
public sealed partial class TagsViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly TagService _tags;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private TagIndex? _index;
    private int _loads;
    private bool _disposed;
    /// <summary>This page is changing tags itself: it reads them again once it's done (not each time it hears of it).</summary>
    private int _own;

    public TagsViewModel(INavigator nav, TagService tags, DialogService dialogs, ToastService toasts)
    {
        _nav = nav;
        _tags = tags;
        _dialogs = dialogs;
        _toasts = toasts;
        _tags.Changed += OnTagsChanged;
        PinState.StaticPropertyChanged += OnPinsChanged;
    }

    public override string Title => "Tags";

    /// <summary>Every tag, A–Z (those that fit what's typed in the side panel).</summary>
    public ObservableCollection<TagListItem> List { get; } = [];
    /// <summary>The overview: every tag, the most used first.</summary>
    public ObservableCollection<TagListItem> Cloud { get; } = [];
    /// <summary>The tag's page: the tabs it's in.</summary>
    public ObservableCollection<BinTab> Tabs { get; } = [];
    /// <summary>The tag's page: what has it, by tab.</summary>
    public ObservableCollection<TagGroup> Groups { get; } = [];

    /// <summary>Finds a tag in the side panel's list.</summary>
    [ObservableProperty] private string _find = "";

    /// <summary>The tag whose page is open ("" = the overview).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOverview), nameof(HasTag), nameof(TagTitle))]
    private string _tag = "";

    /// <summary>The tab chosen on the tag's page ("" = all of them).</summary>
    [ObservableProperty] private string _tab = "";

    /// <summary>The tag's own row (null until it's pinned or the like): what the sidebar pins.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PinTarget), nameof(IsPinned), nameof(PinText))]
    private TagInfo? _info;

    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _tagSummary = "";
    /// <summary>Nothing has a tag at all.</summary>
    [ObservableProperty] private bool _isEmpty;
    /// <summary>The tag's page, and nothing to be seen has the tag (taken off, or it's on private things only).</summary>
    [ObservableProperty] private bool _tagIsGone;
    [ObservableProperty] private bool _noneFound;

    public bool IsOverview => Tag.Length == 0;
    public bool HasTag => Tag.Length > 0;
    public string TagTitle => "#" + Tag;

    public override SidebarPin? PinTarget => Info is { Id: > 0 } info && HasTag ? new SidebarPin(SidebarPin.Tag, info.Id) : null;
    public bool IsPinned => PinState.IsPinned(PinTarget);
    public string PinText => IsPinned ? "Unpin" : "Pin";

    public override object? ReloadParameter => HasTag ? Tag : null;

    internal static string TabTitle(string key) => BinViewModel.TabItems.TryGetValue(key, out var item) ? item.Title : key;
    private static string TabGlyph(string key) => BinViewModel.TabItems.TryGetValue(key, out var item) ? item.Glyph : Glyphs.Tag;

    partial void OnFindChanged(string value) => FillList();

    partial void OnTabChanged(string value)
    {
        foreach (var t in Tabs) t.IsSelected = t.Key == value;
        FillGroups();
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        switch (parameter)
        {
            case string name when TagService.KeyOf(name).Length > 0:
                ShowTag(name);
                break;
            case int id:
                // a pin, or Recently deleted: the tag's own row says which
                if (await _tags.NameOfAsync(id) is { Length: > 0 } named) ShowTag(named);
                break;
        }
        await LoadAsync();
    }

    public override async Task<bool> RefreshInPlaceAsync()
    {
        await LoadAsync();
        return true;
    }

    private void OnTagsChanged()
    {
        if (_disposed || _own > 0) return;
        System.Windows.Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (!_disposed) _ = LoadAsync();
        });
    }

    private void OnPinsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(IsPinned));
        OnPropertyChanged(nameof(PinText));
    }

    /// <summary>Every tag read again (fresh: what was tagged in other tabs since is there).</summary>
    [RelayCommand]
    public async Task LoadAsync()
    {
        int load = ++_loads;
        IsLoading = true;
        try
        {
            var index = await _tags.GetAsync();
            // (it reads through an index others share: a change to anything with tags brings it up to date, beside or later)
            DataChanges.AlsoReads(this, TagService.Tables);
            if (load != _loads || _disposed) return;
            _index = index;
            Summary = index.Tags.Count == 0 ? ""
                : $"{Count(index.Tags.Count, "tag", "tags")} on {Count(index.Things, "thing", "things")} in {Count(index.Tags.SelectMany(t => t.Tabs).Distinct().Count(), "tab", "tabs")}";
            IsEmpty = index.Tags.Count == 0;
            FillList();
            FillCloud();
            await ShowPageAsync();
        }
        catch (Exception ex)
        {
            App.Log("Tags", ex);
            _toasts.Error("The tags couldn't be read.");
        }
        finally
        {
            if (load == _loads) IsLoading = false;
        }
    }

    private static string Count(int n, string one, string many) => n == 1 ? "1 " + one : $"{n.ToString("#,0", CultureInfo.CurrentCulture)} {many}";

    private void FillList()
    {
        var q = TagService.KeyOf(Find);
        var key = TagService.KeyOf(Tag);
        List.Clear();
        foreach (var t in _index?.Tags ?? [])
            if (q.Length == 0 || t.Key.Contains(q, StringComparison.Ordinal))
                List.Add(new TagListItem(t.Name, t.Key, t.Count, t.Tabs) { IsSelected = t.Key == key });
        NoneFound = q.Length > 0 && List.Count == 0 && !IsEmpty;
    }

    private void FillCloud()
    {
        Cloud.Clear();
        foreach (var t in (_index?.Tags ?? []).OrderByDescending(t => t.Count).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase))
            Cloud.Add(new TagListItem(t.Name, t.Key, t.Count, t.Tabs));
    }

    private void ShowTag(string name)
    {
        var clean = TagService.Clean(name);
        if (TagService.KeyOf(clean) != TagService.KeyOf(Tag)) Tab = "";
        Tag = clean;
    }

    /// <summary>The tag's page as the index has it (its name as it's spelled most), and its own row, if it has one.</summary>
    private async Task ShowPageAsync()
    {
        var key = TagService.KeyOf(Tag);
        foreach (var item in List) item.IsSelected = item.Key == key;
        var entry = key.Length == 0 ? null : _index?.Find(key);
        if (entry != null && entry.Name != Tag) Tag = entry.Name;
        TagIsGone = key.Length > 0 && entry == null;
        TagSummary = entry == null ? ""
            : $"{Count(entry.Count, "thing", "things")} in {Count(entry.Tabs.Count, "tab", "tabs")}";
        BuildTabs(entry);
        FillGroups();
        var info = key.Length == 0 ? null : await _tags.FindInfoAsync(Tag);
        if (TagService.KeyOf(Tag) == key) Info = info;
    }

    private TagEntry? Entry => HasTag ? _index?.Find(Tag) : null;

    private void BuildTabs(TagEntry? entry)
    {
        Tabs.Clear();
        if (entry == null) return;
        if (Tab.Length > 0 && !entry.Tabs.Contains(Tab)) Tab = "";
        if (entry.Tabs.Count < 2) return;
        Tabs.Add(new BinTab("", "All", Glyphs.Tag, entry.Count) { IsSelected = Tab.Length == 0 });
        foreach (var tab in entry.Tabs) Tabs.Add(new BinTab(tab, TabTitle(tab), TabGlyph(tab), entry.Hits.Count(h => h.Tab == tab)) { IsSelected = Tab == tab });
    }

    private void FillGroups()
    {
        Groups.Clear();
        if (Entry is not { } entry) return;
        var key = entry.Key;
        foreach (var tab in entry.Tabs)
        {
            if (Tab.Length > 0 && tab != Tab) continue;
            var rows = entry.Hits.Where(h => h.Tab == tab).Select(h => new TagRow
            {
                Hit = h,
                Glyph = h.Glyph ?? TabGlyph(h.Tab),
                TabTitle = TabTitle(h.Tab),
                Caption = string.Join(" · ", new[] { h.Kind, h.Subtitle, "changed " + Format.Relative(h.UpdatedAt) }.Where(s => !string.IsNullOrWhiteSpace(s))),
                Others = h.Tags.Where(t => TagService.KeyOf(t) != key).ToList(),
                TakeOffTip = $"Take #{entry.Name} off this {h.Kind}"
            }).ToList();
            if (rows.Count > 0) Groups.Add(new TagGroup(TabTitle(tab), TabGlyph(tab), rows));
        }
    }

    // ----- commands -----

    [RelayCommand]
    private Task Select(object? tag)
    {
        var name = tag switch
        {
            TagListItem item => item.Name,
            string s => s,
            _ => ""
        };
        if (TagService.KeyOf(name).Length == 0) return Task.CompletedTask;
        ShowTag(name);
        return ShowPageAsync();
    }

    /// <summary>Esc on a tag's page: back to every tag.</summary>
    public override bool OnEscape()
    {
        if (!HasTag) return false;
        _ = ShowAll();
        return true;
    }

    /// <summary>Back to every tag.</summary>
    [RelayCommand]
    private Task ShowAll()
    {
        Tag = "";
        Tab = "";
        return ShowPageAsync();
    }

    [RelayCommand]
    private void ShowTab(BinTab? tab) => Tab = tab?.Key ?? "";

    /// <summary>Opens it where it is (Ctrl+click: beside this tab).</summary>
    [RelayCommand]
    private async Task Open(TagRow? row)
    {
        if (row == null) return;
        var hit = row.Hit;
        if (Keyboard.Modifiers == ModifierKeys.Control && _nav is ShellViewModel shell && shell.FindNav(hit.Tab) is { CanBeBeside: true })
            await shell.OpenBesideAsync(hit.Tab, hit.Open);
        else _nav.NavigateTo(hit.Tab, hit.Open);
    }

    /// <summary>Takes the tag off this one thing (as its own tab would).</summary>
    [RelayCommand]
    private async Task TakeOff(TagRow? row)
    {
        if (row == null || !HasTag) return;
        var name = Tag;
        _own++;
        try
        {
            var change = await _tags.TakeOffAsync(_nav, row.Hit, name);
            if (change.Count == 0) return;
            await LoadAsync();
            _toasts.Show($"#{name} is off “{row.Title}”", ToastKind.Success, "Undo", () => _ = UndoAsync(change), 6000);
        }
        catch (Exception ex)
        {
            App.Log("Tags: taking one off", ex);
            _toasts.Error("The tag couldn't be taken off.");
        }
        finally
        {
            _own--;
        }
    }

    /// <summary>Renames the tag on everything that has it — or puts it together with another one of that name.</summary>
    [RelayCommand]
    private async Task Rename()
    {
        if (!HasTag) return;
        var from = Tag;
        var entry = Entry;
        var where = entry == null ? "" : $" — {TagSummary}";
        var typed = await _dialogs.PromptAsync($"Rename #{from}",
            $"On everything that has it{where}, in every tab. A name another tag has puts the two together.", from, "A tag", "Rename");
        if (typed == null) return;
        var to = TagService.Clean(typed);
        if (to.Length == 0 || to == from) return;
        var into = _index?.Find(to);
        var merging = into != null && into.Key != TagService.KeyOf(from);
        _own++;
        try
        {
            var change = await _tags.RenameAsync(_nav, from, to);
            ShowTag(merging ? into!.Name : to);
            await LoadAsync();
            if (change.Undo == null) return;
            var what = entry == null ? "" : $" on {Count(entry.Count, "thing", "things")}";
            _toasts.Show(merging ? $"#{from} is part of #{into!.Name} now{what}" : $"#{from} is #{to} now{what}", ToastKind.Success, "Undo",
                () => _ = UndoAsync(change, from), 8000);
        }
        catch (Exception ex)
        {
            App.Log("Tags: renaming", ex);
            _toasts.Error("The tag couldn't be renamed.");
        }
        finally
        {
            _own--;
        }
    }

    /// <summary>Takes the tag off everything; it waits in Recently deleted for 30 days.</summary>
    [RelayCommand]
    private async Task Remove()
    {
        if (!HasTag) return;
        var name = Tag;
        var entry = Entry;
        var what = entry == null ? "everything that has it" : TagSummary;
        if (!await _dialogs.ConfirmAsync($"Take #{name} off everything?",
                $"It comes off {what}. The things themselves stay as they are. Recently deleted keeps the tag for 30 days, to put it back.",
                "Take it off", danger: true)) return;
        _own++;
        try
        {
            var change = await _tags.RemoveAsync(_nav, name);
            await LoadAsync();
            _toasts.Show($"#{name} is off everything — it's in Recently deleted", ToastKind.Success, change.Undo == null ? null : "Undo",
                change.Undo == null ? null : () => _ = UndoAsync(change, name), 8000);
        }
        catch (Exception ex)
        {
            App.Log("Tags: taking one off everything", ex);
            _toasts.Error("The tag couldn't be taken off.");
        }
        finally
        {
            _own--;
        }
    }

    /// <summary>Pins the tag's page to the sidebar (or unpins it).</summary>
    [RelayCommand]
    private async Task TogglePin()
    {
        if (!HasTag || PinState.Toggler is not { } toggle) return;
        try
        {
            var name = Tag;
            var info = Info ?? await _tags.EnsureInfoAsync(name);
            if (TagService.KeyOf(Tag) != TagService.KeyOf(name)) return;
            Info = info;
            await toggle(new SidebarPin(SidebarPin.Tag, info.Id));
            OnPropertyChanged(nameof(IsPinned));
            OnPropertyChanged(nameof(PinText));
        }
        catch (Exception ex)
        {
            App.Log("Tags: pinning", ex);
            _toasts.Error("The tag couldn't be pinned.");
        }
    }

    private async Task UndoAsync(TagService.TagChange change, string? show = null)
    {
        if (change.Undo == null) return;
        _own++;
        try
        {
            await change.Undo();
            if (_disposed) return;
            if (show != null) ShowTag(show);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            App.Log("Tags: undo", ex);
            _toasts.Error("That couldn't be undone.");
        }
        finally
        {
            _own--;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _tags.Changed -= OnTagsChanged;
        PinState.StaticPropertyChanged -= OnPinsChanged;
    }
}
