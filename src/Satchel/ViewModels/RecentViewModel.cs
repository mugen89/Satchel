using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>2.0.0: one row in "Recently changed": a thing, or a few of a kind saved together (an import, a few moved at once).</summary>
public sealed class RecentRow
{
    public required string Tab { get; init; }
    public required string TabTitle { get; init; }
    public required string Glyph { get; init; }
    public required string Title { get; init; }
    /// <summary>What it is: "task", "12 bookmarks".</summary>
    public required string What { get; init; }
    public DateTime ChangedAt { get; init; }
    /// <summary>Added in the time shown, not only changed.</summary>
    public bool IsNew { get; init; }
    /// <summary>How many things the row is (one, or a few saved together).</summary>
    public int Count { get; init; } = 1;
    public string When => Format.Time(ChangedAt);
    /// <summary>What opens it in its tab (null: the tab alone).</summary>
    internal object? Open { get; init; }
}

/// <summary>2.0.0: what was changed on one day.</summary>
public sealed class RecentDay(string title, IReadOnlyList<RecentRow> rows)
{
    public string Title { get; } = title;
    public IReadOnlyList<RecentRow> Rows { get; } = rows;
}

/// <summary>
/// 2.0.0: "Recently changed" — what you added and changed in any tab lately, newest first: a click opens it where it is.
/// Noted as it's saved (<see cref="RecentInterceptor"/>); refreshes, syncs and the like aren't anybody's edit and aren't here.
/// </summary>
public sealed partial class RecentViewModel : PageViewModel
{
    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private List<RecentRow> _all = [];
    private int _loads;

    public RecentViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
    }

    public override string Title => "Recently changed";
    public ObservableCollection<RecentDay> Days { get; } = [];
    public ObservableCollection<BinTab> Tabs { get; } = [];
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _tab = "";

    /// <summary>How far back, in days: 1 (today), 7 or 30.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsToday), nameof(IsWeek), nameof(IsMonth), nameof(EmptyTitle))]
    private int _period = 7;

    /// <summary>Nothing changed in the time shown.</summary>
    [ObservableProperty] private bool _isEmpty;
    /// <summary>Things here, but none that fit the search or the tab.</summary>
    [ObservableProperty] private bool _noMatch;
    [ObservableProperty] private bool _hasShown;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private bool _isLoading;

    public bool IsToday => Period == 1;
    public bool IsWeek => Period == 7;
    public bool IsMonth => Period >= 30;

    public string EmptyTitle => Period switch
    {
        1 => "Nothing changed today",
        7 => "Nothing changed this week",
        _ => "Nothing changed this month"
    };

    partial void OnSearchChanged(string value) => Apply();

    partial void OnTabChanged(string value)
    {
        foreach (var t in Tabs) t.IsSelected = t.Key == value;
        Apply();
    }

    partial void OnPeriodChanged(int value) => _ = LoadAsync();

    public override Task OnNavigatedToAsync(object? parameter) => LoadAsync();

    [RelayCommand]
    private void ShowPeriod(string? days)
    {
        if (int.TryParse(days, out var d) && d > 0) Period = d;
    }

    /// <summary>The first day shown: today, and the days before it.</summary>
    private DateTime Since => DateTime.Today.AddDays(1 - Math.Max(1, Period));

    [RelayCommand]
    public async Task LoadAsync()
    {
        int load = ++_loads;
        IsLoading = true;
        try
        {
            var since = Since;
            var changes = await _store.RecentAsync(since);
            // (a period chosen while this was read: that one's on its way)
            if (load != _loads) return;
            _all = Rows(changes, since);
            BuildTabs();
            Apply();
        }
        catch (Exception ex)
        {
            App.Log("Recently changed", ex);
            _toasts.Error("Recently changed couldn't be read.");
        }
        finally
        {
            if (load == _loads) IsLoading = false;
        }
    }

    /// <summary>Saved together (one save: an import, a few moved at once), three or more of a kind are one row.</summary>
    internal static List<RecentRow> Rows(IReadOnlyList<RecentChange> changes, DateTime since)
    {
        var rows = new List<RecentRow>(changes.Count);
        foreach (var batch in changes.GroupBy(c => (c.ItemType, c.ChangedAt)))
        {
            if (BinKinds.Listed(batch.Key.ItemType) is not { } kind) continue;
            var list = batch.ToList();
            // (the tab it was noted in: most kinds have one, a template's is the tab it makes things for)
            string TabOf(RecentChange c) => string.IsNullOrEmpty(c.Tab) ? kind.Tab : c.Tab;
            if (list.Count >= 3)
            {
                var tab = TabOf(list[0]);
                rows.Add(new RecentRow
                {
                    Tab = tab, TabTitle = TabTitle(tab), Glyph = TabGlyph(tab),
                    Title = $"{TitleOf(list[0], kind)}, {TitleOf(list[1], kind)} and {list.Count - 2:#,0} more",
                    What = kind.Text(list.Count), ChangedAt = batch.Key.ChangedAt, IsNew = list.All(c => IsNew(c, since)), Count = list.Count
                });
                continue;
            }
            foreach (var c in list)
            {
                var tab = TabOf(c);
                rows.Add(new RecentRow
                {
                    Tab = tab, TabTitle = TabTitle(tab), Glyph = TabGlyph(tab), Title = TitleOf(c, kind),
                    What = kind.One, ChangedAt = c.ChangedAt, IsNew = IsNew(c, since), Open = kind.Open?.Invoke(c.ItemId)
                });
            }
        }
        return rows;
    }

    private static string TitleOf(RecentChange c, BinKind kind) => string.IsNullOrWhiteSpace(c.Title) ? "Untitled " + kind.One : c.Title;

    /// <summary>Added in the time shown (it came on the list then, as something new).</summary>
    private static bool IsNew(RecentChange c, DateTime since) => c.Added && c.CreatedAt >= since;

    private static string TabTitle(string key) => BinViewModel.TabItems.TryGetValue(key, out var item) ? item.Title : key;
    private static string TabGlyph(string key) => BinViewModel.TabItems.TryGetValue(key, out var item) ? item.Glyph : Glyphs.History;

    private void BuildTabs()
    {
        var counts = _all.GroupBy(r => r.Tab).Select(g => (Key: g.Key, Count: g.Sum(r => r.Count)))
            .OrderBy(g => TabTitle(g.Key), StringComparer.CurrentCultureIgnoreCase).ToList();
        if (Tab.Length > 0 && !counts.Any(c => c.Key == Tab)) Tab = "";
        Tabs.Clear();
        if (counts.Count < 2) return;
        Tabs.Add(new BinTab("", "All", Glyphs.History, _all.Sum(r => r.Count)) { IsSelected = Tab.Length == 0 });
        foreach (var (key, count) in counts) Tabs.Add(new BinTab(key, TabTitle(key), TabGlyph(key), count) { IsSelected = Tab == key });
    }

    private IEnumerable<RecentRow> Shown()
    {
        var q = Search.Trim();
        return _all.Where(r => (Tab.Length == 0 || r.Tab == Tab)
                               && (q.Length == 0 || r.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                                   || r.What.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                                   || r.TabTitle.Contains(q, StringComparison.CurrentCultureIgnoreCase)));
    }

    private void Apply()
    {
        var shown = Shown().ToList();
        Days.Clear();
        foreach (var day in shown.GroupBy(r => r.ChangedAt.Date))
            Days.Add(new RecentDay(Format.FriendlyDay(day.Key), day.ToList()));
        IsEmpty = _all.Count == 0;
        NoMatch = !IsEmpty && shown.Count == 0;
        HasShown = shown.Count > 0;
        int count = _all.Sum(r => r.Count);
        Summary = IsEmpty ? "" : count == 1 ? "1 thing" : $"{count:#,0} things";
    }

    [RelayCommand]
    private void ShowTab(BinTab? tab) => Tab = tab?.Key ?? "";

    /// <summary>Opens it where it is (a few saved together: their tab).</summary>
    [RelayCommand]
    private void Open(RecentRow? row)
    {
        if (row != null) _nav.NavigateTo(row.Tab, row.Open);
    }

    /// <summary>Starts the list again from here (nothing that was changed changes back).</summary>
    [RelayCommand]
    private async Task Clear()
    {
        if (IsEmpty) return;
        if (!await _dialogs.ConfirmAsync("Clear Recently changed?",
                "The list starts again from now. Nothing you changed is undone or deleted.", "Clear")) return;
        try
        {
            await _store.ClearRecentAsync();
            await LoadAsync();
            _toasts.Success("Recently changed is cleared");
        }
        catch (Exception ex)
        {
            App.Log("Clearing Recently changed", ex);
            _toasts.Error("Recently changed couldn't be cleared.");
        }
    }
}
