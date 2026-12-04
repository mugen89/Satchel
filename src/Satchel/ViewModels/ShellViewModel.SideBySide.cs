using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>
/// 2.0.0: two tabs side by side in the main window — Tasks beside the Calendar, Notes beside the Board. The tab beside is like a
/// tab in its own window, docked on the right: the sidebar marks it, and opening it (a click, its keys, search, a link) gives
/// that side the keys. The sidebar, Back and Forward stay with the tab on the left. What's changed on one side shows on the
/// other (<see cref="DataChanges"/>, as for tabs in their own windows). The split is there again after a lock or a restart.
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>The tab beside (null: one tab — or the picker, while you choose one).</summary>
    [ObservableProperty] private NavItem? _sideItem;

    /// <summary>Its page: the tab's own (the left side lets it go meanwhile); a fresh one after F5 or private items shown or hidden.</summary>
    [ObservableProperty] private PageViewModel? _sidePage;

    /// <summary>The window is split: a tab beside, or the picker for one.</summary>
    [ObservableProperty] private bool _isSplit;

    /// <summary>The side beside has the keys (you clicked or typed there last): Esc, Ctrl+N, Ctrl+F and Ctrl+Q go to its tab.</summary>
    [ObservableProperty] private bool _isSideActive;

    /// <summary>The window is too narrow for two tabs: only the side you're working in shows until it's wider (the view says so).</summary>
    [ObservableProperty] private bool _isSideSqueezed;

    /// <summary>The picker's "find a tab" box.</summary>
    [ObservableProperty] private string _sideFilter = "";

    /// <summary>A move beside (or the sides changing places) is halfway through.</summary>
    private bool _sideMoving;

    /// <summary>The split is open with no tab beside yet: the picker shows on that side (not while a tab is on its way there).</summary>
    public bool IsPicking => IsSplit && SideItem == null && !_sideMoving;

    /// <summary>The tabs the picker offers: the one beside last time first, then the sidebar's order.</summary>
    public ObservableCollection<NavItem> SideChoices { get; } = [];

    /// <summary>The name in the bar beside (while you choose one: what the picker is for).</summary>
    public string SideTitle => SideItem?.Title ?? "Side by side";

    public string SideGlyph => SideItem?.Glyph ?? Glyphs.SideBySide;

    public string PickerTitle => $"Which tab beside {SelectedItem?.Title ?? "this one"}?";

    /// <summary>How much of the window the tab beside takes.</summary>
    public double SideShare => Math.Clamp(_settings.Current.SideShare, 0.25, 0.75);

    /// <summary>The keyboard goes to a side (true: the one beside) — the view moves it there.</summary>
    public event Action<bool>? SideFocusRequested;

    public bool IsBeside(string key) => SideItem is { } side && string.Equals(side.Key, key, StringComparison.OrdinalIgnoreCase);

    /// <summary>Somewhere else than the left side: in its own window, or beside.</summary>
    private bool IsElsewhere(string key) => _tabWindows.IsOut(key) || IsBeside(key);

    /// <summary>The page your keys go to: the one beside while you work there, else the left one.</summary>
    public PageViewModel? ActivePage => IsSideActive && IsSplit ? SidePage : CurrentPage;

    /// <summary>The tab your keys go to.</summary>
    public string? ActiveKey => IsSideActive && SideItem != null ? SideItem.Key : SelectedItem?.Key;

    /// <summary>The page of what was clicked or typed in (its side), else the one your keys go to (2.0.0: changes are its doing).</summary>
    public PageViewModel? PageFor(System.Windows.DependencyObject? source)
    {
        var host = Controls.PageHost.HostAt(source);
        if (host?.Page is PageViewModel page && (ReferenceEquals(page, CurrentPage) || ReferenceEquals(page, SidePage))) return page;
        return ActivePage;
    }

    // ----- the side panel of the tab beside (its own fold button in its bar) -----

    public bool SideHasPane => _panes.HasPane(SideItem?.Key);
    public bool IsSideFolded => _panes.IsFolded(SideItem?.Key);
    public string SideFoldTip => Controls.SidePane.Tip(IsSideFolded ? "Show the side panel" : "Fold the side panel away");

    [RelayCommand]
    private void ToggleSideFold()
    {
        if (SideItem?.Key is { } key && _panes.HasPane(key)) _panes.Toggle(key);
    }

    private void OnSideFoldChanged()
    {
        OnPropertyChanged(nameof(SideHasPane));
        OnPropertyChanged(nameof(IsSideFolded));
        OnPropertyChanged(nameof(SideFoldTip));
    }

    // ----- the top bar's button, and the words around it -----

    /// <summary>The two tabs can change places (Settings stays on the left).</summary>
    public bool CanSwapSides => SideItem != null && SelectedItem is { CanBeBeside: true };

    public string SplitTip =>
        !IsSplit ? "Two tabs side by side — pick the one beside this one (or Ctrl+click a tab in the sidebar)"
        : IsSideSqueezed ? "The window is too narrow for two tabs side by side: the one you're working in fills it (F6 for the other) — make it wider to see both, or click for one tab again"
        : "One tab again (Ctrl+W) — the tab beside goes back to the sidebar";

    partial void OnSideItemChanged(NavItem? value) => OnSplitChanged();
    partial void OnIsSplitChanged(bool value) => OnSplitChanged();
    partial void OnIsSideSqueezedChanged(bool value) => OnPropertyChanged(nameof(SplitTip));

    partial void OnSideFilterChanged(string value) => RebuildSideChoices();

    private void OnSplitChanged()
    {
        OnPropertyChanged(nameof(IsPicking));
        OnPropertyChanged(nameof(SideTitle));
        OnPropertyChanged(nameof(SideGlyph));
        OnPropertyChanged(nameof(CanSwapSides));
        OnPropertyChanged(nameof(SplitTip));
        OnPropertyChanged(nameof(ActivePage));
        OnPropertyChanged(nameof(ActiveKey));
        OnSideFoldChanged();
    }

    partial void OnIsSideActiveChanged(bool value)
    {
        OnPropertyChanged(nameof(ActivePage));
        OnPropertyChanged(nameof(ActiveKey));
        // what changed on the side you were typing on catches up now you've left it
        ReloadStale();
    }

    /// <summary>You clicked or typed on a side (the view says which).</summary>
    public void SetActiveSide(bool beside) => IsSideActive = beside && IsSplit;

    /// <summary>The keys go to this side (true: beside), and the keyboard moves there (F6 goes back and forth).</summary>
    public void FocusSide(bool beside)
    {
        if (beside && !IsSplit) return;
        IsSideActive = beside;
        SideFocusRequested?.Invoke(beside);
    }

    // ----- opening, closing, changing places -----

    /// <summary>The top bar's button: the picker beside (one tab now), or one tab again (two now).</summary>
    [RelayCommand]
    private async Task ToggleSideBySide()
    {
        if (IsSplit) await CloseSide();
        else OpenPicker();
    }

    /// <summary>The split opens with the picker on the right: which tab beside?</summary>
    public void OpenPicker()
    {
        if (_disposed) return;
        if (IsSplit && SideItem != null) return;
        SideFilter = "";
        RebuildSideChoices();
        IsSplit = true;
        FocusSide(true);
    }

    private void RebuildSideChoices()
    {
        SideChoices.Clear();
        var last = _settings.Current.SideTabLast;
        var q = SideFilter.Trim();
        var fits = NavItems.Where(n => n.CanBeBeside && !ReferenceEquals(n, SelectedItem) && !IsBeside(n.Key) && CanOpen(n.Key)
            && (q.Length == 0 || n.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase)));
        foreach (var n in fits.OrderBy(n => string.Equals(n.Key, last, StringComparison.OrdinalIgnoreCase) ? 0 : 1)) SideChoices.Add(n);
    }

    [RelayCommand]
    private Task PickBeside(NavItem? item) => item == null ? Task.CompletedTask : OpenBesideAsync(item.Key);

    /// <summary>Enter in the picker's box: the first tab it shows.</summary>
    [RelayCommand]
    private Task PickFirstBeside() => SideChoices.FirstOrDefault() is { } first ? OpenBesideAsync(first.Key) : Task.CompletedTask;

    /// <summary>The sidebar's menu: open the tab beside, or (beside already) one tab again.</summary>
    [RelayCommand]
    private async Task ToggleBeside(NavItem? item)
    {
        if (item == null) return;
        if (IsBeside(item.Key)) await CloseSide();
        else await OpenBesideAsync(item.Key);
    }

    /// <summary>
    /// A tab beside the one on the left. Already beside: that side gets the keys (and opens what was asked for). The tab on the
    /// left: the sides change places if there's a tab beside, else the left shows the tab before it. In its own window: it
    /// comes out of it. The tab that was beside goes back to the sidebar (kept as you left it).
    /// </summary>
    /// <param name="focus">False as Satchel starts or is unlocked: the left side keeps the keys.</param>
    public async Task OpenBesideAsync(string key, object? parameter = null, bool focus = true)
    {
        if (_disposed || FindNav(key) is not { CanBeBeside: true } item || !CanOpen(key)) return;
        if (IsBeside(key))
        {
            if (IsSplit && SidePage is { } open)
            {
                ResyncSidebar();
                if (focus) FocusSide(true);
                if (parameter != null)
                {
                    // as if you'd gone to it: it leaves what it was showing, then opens what was asked for
                    try { await open.OnNavigatedFromAsync(); } catch (Exception ex) { App.Log($"Leaving {key}", ex); }
                    await LoadAsync(open, parameter, key);
                }
            }
            return;
        }
        if (ReferenceEquals(SelectedItem, item) && SideItem != null)
        {
            await SwapSides();
            return;
        }
        // a switch of tabs halfway through finishes first
        for (int i = 0; i < 100 && (_navigating || _sideMoving); i++) await Task.Delay(30);
        if (_disposed || IsBeside(key) || !CanOpen(key)) return;
        _sideMoving = true;
        PageViewModel? page;
        object? again = parameter;
        HashSet<string>? missed = null;
        try
        {
            _pages.TryGetValue(key, out page);
            if (_tabWindows.WindowOf(key) is { } window)
            {
                // in its own window: it comes out of it, where it was
                page = window.Page;
                if (again == null) { try { again = page.ReloadParameter; } catch { /* it opens as it starts */ } }
                _tabWindows.Close(key, remember: false);
                item.IsOut = false;
                try { await page.OnNavigatedFromAsync(); } catch (Exception ex) { App.Log($"Moving {key} beside", ex); }
            }
            else if (ReferenceEquals(SelectedItem, item) && CurrentPage != null)
            {
                // the tab on the left: the left shows the one before it (and loads it meanwhile); the page leaves once it's off screen there
                if (again == null) { try { again = page?.ReloadParameter; } catch { /* it opens as it starts */ } }
                _moving = page;
                Task left;
                try { left = NavigateCoreAsync(MainFallback(key), null, history: false); }
                finally { _moving = null; }
                _ = left;
                if (page != null)
                {
                    try { await page.OnNavigatedFromAsync(); } catch (Exception ex) { App.Log($"Moving {key} beside", ex); }
                }
            }
            _back.RemoveAll(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
            _forward.RemoveAll(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
            OnPropertyChanged(nameof(CanGoBack));
            OnPropertyChanged(nameof(CanGoForward));
            // the tab that was beside goes back to the sidebar
            await LeaveSideAsync();
            if (_disposed) return;
            // kept since you last had it open, and something it shows changed meanwhile
            if (page != null && _pages.TryGetValue(key, out var kept) && ReferenceEquals(kept, page) && !ReferenceEquals(page, CurrentPage)) missed = await CatchUpAsync(key, page);
            if (_disposed) return;
            if (page == null || !_pages.TryGetValue(key, out var still) || !ReferenceEquals(still, page))
            {
                page = CreatePage(item);
                _pages[key] = page;
            }
            item.IsBeside = true;
            SidePage = page;
            SideItem = item;
            IsSplit = true;
            _settings.Current.SideTab = item.Key;
            _settings.Current.SideTabLast = item.Key;
            DataChanges.SideBySide = true;
            ApplyFolding();
            ResyncSidebar();
            if (focus) FocusSide(true);
        }
        finally
        {
            _sideMoving = false;
            OnPropertyChanged(nameof(IsPicking));
        }
        await LoadAsync(page, again, key);
        if (missed != null && !_disposed) await RefreshInStepAsync(page, key, missed);
    }

    /// <summary>The tab beside goes back to the sidebar (its page leaves, kept for later); the split stays (for the next one).</summary>
    /// <param name="leave">False when its page was let go already (reloaded, or private and hidden now).</param>
    private async Task LeaveSideAsync(bool leave = true)
    {
        if (SideItem is not { } item) return;
        var page = SidePage;
        item.IsBeside = false;
        SideItem = null;
        SidePage = null;
        IsSideActive = false;
        ApplyFolding();
        if (page != null && leave)
        {
            try { await page.OnNavigatedFromAsync(); } catch (Exception ex) { App.Log($"Closing {item.Key} beside", ex); }
        }
    }

    /// <summary>One tab again: the tab beside goes back to the sidebar, as you left it (Ctrl+W, its bar's ×).</summary>
    [RelayCommand]
    public Task CloseSide() => CloseSideCoreAsync(leave: true);

    private async Task CloseSideCoreAsync(bool leave)
    {
        // a move beside (or a swap) halfway through finishes first
        for (int i = 0; i < 100 && _sideMoving; i++) await Task.Delay(30);
        if (!IsSplit) return;
        bool hadKeys = IsSideActive;
        IsSplit = false;
        _settings.Current.SideTab = "";
        await LeaveSideAsync(leave);
        DataChanges.SideBySide = false;
        if (hadKeys) SideFocusRequested?.Invoke(false);
    }

    /// <summary>The two tabs change places, each where you were in it; the keys stay with the tab you were working in.</summary>
    [RelayCommand]
    public async Task SwapSides()
    {
        if (_disposed) return;
        for (int i = 0; i < 100 && (_navigating || _sideMoving); i++) await Task.Delay(30);
        if (_disposed || SideItem is not { } side || SidePage is not { } sidePage || SelectedItem is not { CanBeBeside: true } left || CurrentPage is not { } leftPage) return;
        _sideMoving = true;
        object? sideAgain = null, leftAgain = null;
        try { sideAgain = sidePage.ReloadParameter; } catch { /* it opens as it starts */ }
        try { leftAgain = leftPage.ReloadParameter; } catch { /* it opens as it starts */ }
        bool wasBeside = IsSideActive;
        Task shown;
        try
        {
            // the tab beside leaves its side…
            side.IsBeside = false;
            SideItem = null;
            SidePage = null;
            try { await sidePage.OnNavigatedFromAsync(); } catch (Exception ex) { App.Log($"Moving {side.Key} to the left", ex); }
            // …and opens on the left (the left's tab doesn't leave it: it goes beside)
            _moving = leftPage;
            try { shown = NavigateCoreAsync(side.Key, sideAgain, history: false); }
            finally { _moving = null; }
            try { await leftPage.OnNavigatedFromAsync(); } catch (Exception ex) { App.Log($"Moving {left.Key} beside", ex); }
            _back.RemoveAll(k => string.Equals(k, left.Key, StringComparison.OrdinalIgnoreCase));
            _forward.RemoveAll(k => string.Equals(k, left.Key, StringComparison.OrdinalIgnoreCase));
            OnPropertyChanged(nameof(CanGoBack));
            OnPropertyChanged(nameof(CanGoForward));
            left.IsBeside = true;
            SidePage = leftPage;
            SideItem = left;
            _settings.Current.SideTab = left.Key;
            _settings.Current.SideTabLast = left.Key;
            ApplyFolding();
            FocusSide(!wasBeside);
        }
        finally
        {
            _sideMoving = false;
            OnPropertyChanged(nameof(IsPicking));
        }
        await shown;
        await LoadAsync(leftPage, leftAgain, left.Key);
    }

    /// <summary>The tab beside into its own window (the split closes).</summary>
    [RelayCommand]
    private async Task SideToWindow()
    {
        if (SideItem is { CanPopOut: true } item) await PopOutAsync(item.Key);
    }

    // ----- dragging a tab from the sidebar onto the page -----

    /// <summary>A sidebar tab let go over the right of the page: it opens beside.</summary>
    [RelayCommand]
    private async Task DropBeside(Behaviors.DropEventArgs? args)
    {
        if (args?.Data is NavItem item && ReferenceEquals(FindNav(item.Key), item)) await OpenBesideAsync(item.Key);
    }

    /// <summary>A sidebar tab let go over the left of the page: it opens there (the tab beside: the sides change places).</summary>
    [RelayCommand]
    private async Task DropHere(Behaviors.DropEventArgs? args)
    {
        if (args?.Data is not NavItem item || !ReferenceEquals(FindNav(item.Key), item) || !CanOpen(item.Key)) return;
        if (IsBeside(item.Key))
        {
            if (CanSwapSides) await SwapSides();
            return;
        }
        if (_tabWindows.IsOut(item.Key))
        {
            await DockBackAsync(item.Key);
            return;
        }
        IsSideActive = false;
        await NavigateAsync(item.Key, null);
    }

    // ----- starting, and the side's share of the window -----

    /// <summary>The tab beside when Satchel was locked or closed (not one that's in its own window now).</summary>
    private string? RememberedSide(IReadOnlyCollection<string> inWindows)
    {
        var side = _settings.Current.SideTab;
        if (string.IsNullOrEmpty(side) || inWindows.Contains(side, StringComparer.OrdinalIgnoreCase)) return null;
        return FindNav(side) is { CanBeBeside: true } && CanOpen(side) ? side : null;
    }

    /// <summary>The divider was dragged (or double-clicked: half and half).</summary>
    public void SetSideShare(double share)
    {
        _settings.Current.SideShare = Math.Round(Math.Clamp(share, 0.25, 0.75), 3);
        _settings.ScheduleSave();
        OnPropertyChanged(nameof(SideShare));
    }
}
