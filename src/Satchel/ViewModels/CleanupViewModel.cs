using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>2.0.0: one stale thing on the clean-up page.</summary>
public sealed partial class StaleRow(StaleThing thing) : ObservableObject
{
    public StaleThing Thing { get; } = thing;
    public string Title => Thing.Title;
    public string Caption => Thing.Where.Length > 0 ? $"{Thing.Why} · {Thing.Where}" : Thing.Why;
    public string Glyph => CleanupViewModel.GlyphOf(Thing.Kind);
    public string PutAwayText => CleanupService.PutAwayText(Thing);
    public string PutAwayTip => CleanupService.PutAwayTip(Thing);
    public bool CanDelete => CleanupService.CanDelete(Thing.Kind);
    public string DeleteTip => Thing.Kind == StaleKind.Note ? "Move it to the Notes trash" : "Delete it (Recently deleted keeps it for 30 days)";
    /// <summary>Something is being done to it just now (its buttons wait).</summary>
    [ObservableProperty] private bool _isBusy;
}

/// <summary>2.0.0: the stale things of one kind.</summary>
public sealed partial class StaleGroup(StaleKind kind) : ObservableObject
{
    public StaleKind Kind { get; } = kind;
    public string Title => CleanupViewModel.TitleOf(Kind);
    public string Rule => CleanupViewModel.RuleOf(Kind);
    public string PutAwayAllText => Kind switch
    {
        StaleKind.Task => "Take all the dates off",
        StaleKind.Feed or StaleKind.Channel => "Unfollow all",
        _ => "Archive all"
    };
    public ObservableCollection<StaleRow> Rows { get; } = [];
    [ObservableProperty] private int _count;
}

/// <summary>
/// 2.0.0: "Clean-up" — what went stale in Tasks, Feeds, Videos, Bookmarks and Notes, the longest stale first: keep each (it isn't
/// asked about again for half a year) or put it away in one click; every one with Undo. Once a month the bell says how many
/// there are (<see cref="CleanupService.CheckMonthlyAsync"/>).
/// </summary>
public sealed partial class CleanupViewModel : PageViewModel, IDisposable
{
    private readonly CleanupService _cleanup;
    private readonly INavigator _nav;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private List<StaleThing> _all = [];
    private int _loads;
    private bool _disposed;

    public CleanupViewModel(CleanupService cleanup, INavigator nav, DialogService dialogs, ToastService toasts, SettingsService settings)
    {
        _cleanup = cleanup;
        _nav = nav;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
    }

    public override string Title => "Clean-up";
    public ObservableCollection<StaleGroup> Groups { get; } = [];
    public ObservableCollection<BinTab> Kinds { get; } = [];
    /// <summary>The kind shown ("" = all of them).</summary>
    [ObservableProperty] private string _kind = "";
    [ObservableProperty] private bool _isEmpty;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _hasShown;
    [ObservableProperty] private string _summary = "";
    /// <summary>When the bell says it again: "Once a month: next around 7 January" (or that it's off).</summary>
    [ObservableProperty] private string _monthlyText = "";

    public static string GlyphOf(StaleKind kind) => kind switch
    {
        StaleKind.Task => Glyphs.Tasks,
        StaleKind.Feed => Glyphs.Feed,
        StaleKind.Channel => Glyphs.Video,
        StaleKind.Bookmark => Glyphs.Bookmark,
        _ => Glyphs.Notes
    };

    public static string TitleOf(StaleKind kind) => kind switch
    {
        StaleKind.Task => "Tasks overdue for weeks",
        StaleKind.Feed => "Feeds you don't read",
        StaleKind.Channel => "Channels you stopped watching",
        StaleKind.Bookmark => "Bookmarks never opened",
        _ => "Notes untouched for a year"
    };

    public static string RuleOf(StaleKind kind) => kind switch
    {
        StaleKind.Task => "Not done, and due three weeks ago or more.",
        StaleKind.Feed => "Followed for two months: five posts or more and none read — or nothing new for half a year.",
        StaleKind.Channel => "Followed for three months: three videos or more in that time, and none watched.",
        StaleKind.Bookmark => "Saved half a year ago or more and never opened (favourites aren't asked about).",
        _ => "Not changed for a year (pinned notes, journal pages and the archive aren't asked about)."
    };

    private static string ChipTitle(StaleKind kind) => kind switch
    {
        StaleKind.Task => "Tasks",
        StaleKind.Feed => "Feeds",
        StaleKind.Channel => "Channels",
        StaleKind.Bookmark => "Bookmarks",
        _ => "Notes"
    };

    partial void OnKindChanged(string value)
    {
        foreach (var k in Kinds) k.IsSelected = k.Key == value;
        Apply();
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        // looking at the page is the month's pass: the bell waits another month
        _cleanup.MarkPassed();
        await LoadAsync();
    }

    [RelayCommand]
    public async Task LoadAsync()
    {
        int load = ++_loads;
        IsLoading = true;
        try
        {
            await _cleanup.PurgeMarksAsync();
            var stale = await _cleanup.ScanAsync();
            if (load != _loads || _disposed) return;
            _all = stale;
            BuildKinds();
            Apply();
        }
        catch (Exception ex)
        {
            App.Log("Clean-up", ex);
            _toasts.Error("The clean-up couldn't look at your things.");
        }
        finally
        {
            if (load == _loads) IsLoading = false;
        }
    }

    private void BuildKinds()
    {
        var counts = _all.GroupBy(t => t.Kind).OrderBy(g => g.Key).Select(g => (g.Key, Count: g.Count())).ToList();
        if (Kind.Length > 0 && !counts.Any(c => CleanupService.Word(c.Key) == Kind)) Kind = "";
        Kinds.Clear();
        if (counts.Count < 2) return;
        Kinds.Add(new BinTab("", "All", Glyphs.Sparkle, _all.Count) { IsSelected = Kind.Length == 0 });
        foreach (var (key, count) in counts)
            Kinds.Add(new BinTab(CleanupService.Word(key), ChipTitle(key), GlyphOf(key), count) { IsSelected = Kind == CleanupService.Word(key) });
    }

    private void Apply()
    {
        Groups.Clear();
        foreach (var kind in _all.GroupBy(t => t.Kind).OrderBy(g => g.Key))
        {
            if (Kind.Length > 0 && CleanupService.Word(kind.Key) != Kind) continue;
            var group = new StaleGroup(kind.Key);
            foreach (var thing in kind) group.Rows.Add(new StaleRow(thing));
            group.Count = group.Rows.Count;
            Groups.Add(group);
        }
        Counts();
    }

    /// <summary>The summary and the empty state, from what's still listed.</summary>
    private void Counts()
    {
        IsEmpty = _all.Count == 0;
        HasShown = Groups.Count > 0;
        Summary = IsEmpty ? "" : CleanupService.Summary(_all);
        MonthlyText = _cleanup.NextNote is { } next
            ? $"Once a month the bell says what went stale — next around {next.ToString("d MMMM", CultureInfo.CurrentCulture)} (Settings → General)."
            : "The monthly note in the bell is off (Settings → General).";
    }

    [RelayCommand]
    private void ShowKind(BinTab? chip) => Kind = chip?.Key ?? "";

    /// <summary>Opens it where it is.</summary>
    [RelayCommand]
    private void Open(StaleRow? row)
    {
        if (row == null) return;
        var thing = row.Thing;
        object? parameter = thing.Kind switch
        {
            StaleKind.Task or StaleKind.Bookmark or StaleKind.Note => thing.Id,
            _ => new ItemRef(thing.Id, 0)
        };
        _nav.NavigateTo(CleanupService.TabOf(thing.Kind), parameter);
    }

    [RelayCommand]
    private Task Keep(StaleRow? row) => row == null ? Task.CompletedTask : KeepRowsAsync([row]);

    [RelayCommand]
    private Task KeepAll(StaleGroup? group) => group == null ? Task.CompletedTask : KeepRowsAsync(group.Rows.ToList());

    private async Task KeepRowsAsync(IReadOnlyList<StaleRow> rows)
    {
        if (rows.Count == 0 || rows.Any(r => r.IsBusy)) return;
        foreach (var r in rows) r.IsBusy = true;
        try
        {
            var undo = await _cleanup.KeepAsync(rows.Select(r => r.Thing).ToList());
            Remove(rows);
            var what = rows.Count == 1 ? $"“{rows[0].Title}” is kept" : $"{rows.Count} things are kept";
            _toasts.Show(what + " — not asked about again for half a year", ToastKind.Success, "Undo", () => _ = UndoAsync(undo, null), 7000);
        }
        catch (Exception ex)
        {
            foreach (var r in rows) r.IsBusy = false;
            App.Log("Clean-up: keeping", ex);
            _toasts.Error("That couldn't be kept.");
        }
    }

    [RelayCommand]
    private async Task PutAway(StaleRow? row)
    {
        if (row == null || row.IsBusy) return;
        row.IsBusy = true;
        try
        {
            var undo = await _cleanup.PutAwayAsync(row.Thing);
            Remove([row]);
            await _nav.ForgetPageAsync(CleanupService.TabOf(row.Thing.Kind));
            _toasts.Show(Done(row.Thing, row.Title), ToastKind.Success, undo == null ? null : "Undo",
                undo == null ? null : () => _ = UndoAsync(undo, row.Thing.Kind), 8000);
        }
        catch (Exception ex)
        {
            row.IsBusy = false;
            App.Log("Clean-up: putting away", ex);
            _toasts.Error("That couldn't be put away.");
        }
    }

    [RelayCommand]
    private async Task PutAwayAll(StaleGroup? group)
    {
        if (group == null || group.Rows.Count == 0) return;
        var rows = group.Rows.Where(r => !r.IsBusy).ToList();
        if (rows.Count == 0) return;
        var (title, message, button) = group.Kind switch
        {
            StaleKind.Task => ($"Take the dates off {Things(rows.Count, "task")}?",
                rows.Any(r => r.Thing.Repeats) ? "They stay in their lists, no longer overdue. The ones that repeat move on to their next date from today."
                    : "They stay in their lists, no longer overdue.", "Take them off"),
            StaleKind.Feed => ($"Unfollow {Things(rows.Count, "feed")}?", "Their posts go with them, starred ones too. Recently deleted keeps them for 30 days.", "Unfollow"),
            StaleKind.Channel => ($"Unfollow {Things(rows.Count, "channel")}?",
                "Videos you saved, downloaded or put in a playlist stay. Recently deleted keeps the rest for 30 days.", "Unfollow"),
            StaleKind.Bookmark => ($"Archive {Things(rows.Count, "bookmark")}?", $"They move into the “{CleanupService.ArchiveGroup}” group of Bookmarks.", "Archive"),
            _ => ($"Archive {Things(rows.Count, "note")}?", "They move to the Notes archive.", "Archive")
        };
        if (!await _dialogs.ConfirmAsync(title, message, button)) return;
        foreach (var r in rows) r.IsBusy = true;
        var undos = new List<Func<Task>>();
        try
        {
            foreach (var row in rows)
            {
                if (await _cleanup.PutAwayAsync(row.Thing) is { } undo) undos.Add(undo);
            }
        }
        catch (Exception ex)
        {
            App.Log("Clean-up: putting away all", ex);
            _toasts.Error("Not all of them could be put away.");
        }
        await LoadAsync();
        await _nav.ForgetPageAsync(CleanupService.TabOf(group.Kind));
        if (undos.Count == 0) return;
        var kind = group.Kind;
        _toasts.Show(DoneAll(kind, undos.Count), ToastKind.Success, "Undo", () => _ = UndoAsync(async () =>
        {
            foreach (var undo in Enumerable.Reverse(undos)) await undo();
        }, kind), 9000);
    }

    [RelayCommand]
    private async Task Delete(StaleRow? row)
    {
        if (row == null || row.IsBusy || !row.CanDelete) return;
        row.IsBusy = true;
        try
        {
            var undo = await _cleanup.DeleteAsync(row.Thing);
            Remove([row]);
            await _nav.ForgetPageAsync(CleanupService.TabOf(row.Thing.Kind));
            var what = row.Thing.Kind == StaleKind.Note ? $"“{row.Title}” is in the Notes trash" : $"“{row.Title}” is in Recently deleted";
            _toasts.Show(what, ToastKind.Success, undo == null ? null : "Undo", undo == null ? null : () => _ = UndoAsync(undo, row.Thing.Kind), 8000);
        }
        catch (Exception ex)
        {
            row.IsBusy = false;
            App.Log("Clean-up: deleting", ex);
            _toasts.Error("That couldn't be deleted.");
        }
    }

    private static string Things(int n, string one) => n == 1 ? "1 " + one : $"{n.ToString("#,0", CultureInfo.CurrentCulture)} {one}s";

    private static string Done(StaleThing thing, string title) => thing.Kind switch
    {
        StaleKind.Task when thing.Repeats => $"“{title}” is caught up: on to its next date",
        StaleKind.Task => $"“{title}” has no date now",
        StaleKind.Feed or StaleKind.Channel => $"You don't follow “{title}” any more",
        StaleKind.Bookmark => $"“{title}” is in the {CleanupService.ArchiveGroup} group",
        _ => $"“{title}” is archived"
    };

    private static string DoneAll(StaleKind kind, int n) => kind switch
    {
        StaleKind.Task => n == 1 ? "1 task isn't overdue any more" : $"{Things(n, "task")} aren't overdue any more",
        StaleKind.Feed => $"You don't follow {Things(n, "feed")} any more",
        StaleKind.Channel => $"You don't follow {Things(n, "channel")} any more",
        StaleKind.Bookmark => $"{Things(n, "bookmark")} {(n == 1 ? "is" : "are")} in the {CleanupService.ArchiveGroup} group",
        _ => $"{Things(n, "note")} {(n == 1 ? "is" : "are")} archived"
    };

    /// <summary>Takes rows off the page (the things are kept or put away).</summary>
    private void Remove(IReadOnlyCollection<StaleRow> rows)
    {
        var things = rows.Select(r => r.Thing).ToHashSet();
        _all.RemoveAll(things.Contains);
        foreach (var group in Groups.ToList())
        {
            foreach (var row in group.Rows.Where(r => things.Contains(r.Thing)).ToList()) group.Rows.Remove(row);
            group.Count = group.Rows.Count;
            if (group.Rows.Count == 0) Groups.Remove(group);
        }
        BuildKinds();
        if (Kind.Length > 0 && Groups.Count == 0) { Kind = ""; return; }
        Counts();
    }

    private async Task UndoAsync(Func<Task> undo, StaleKind? kind)
    {
        try
        {
            await undo();
            if (kind is { } k) await _nav.ForgetPageAsync(CleanupService.TabOf(k));
            if (!_disposed) await LoadAsync();
        }
        catch (Exception ex)
        {
            App.Log("Clean-up: undo", ex);
            _toasts.Error("That couldn't be undone.");
        }
    }

    public void Dispose() => _disposed = true;
}
