using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>
/// 2.0.0: any tab in its own window. The tab's page moves there (the same page, not a copy) and the main window shows the
/// one before it; the sidebar marks the tab, and opening it — a click, its keys, search, a link — brings its window forward.
/// What's changed in one window shows in the others (<see cref="DataChanges"/>).
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>The page moving into its own window: the main window doesn't "leave" it (it isn't gone).</summary>
    private PageViewModel? _moving;
    private readonly Dictionary<PageViewModel, int> _loading = [];
    private readonly Dictionary<PageViewModel, HashSet<string>> _loadAgain = [];
    private readonly Dictionary<PageViewModel, HashSet<string>> _stale = [];
    /// <summary>Pages kept for later (not on screen) that something they show changed under: they catch up as they're shown again.</summary>
    private readonly Dictionary<PageViewModel, HashSet<string>> _behind = [];
    private readonly Dictionary<PageViewModel, long> _inStepAt = [];
    private readonly HashSet<PageViewModel> _inStepWaiting = [];

    private PageViewModel CreatePage(NavItem item) => (PageViewModel)ActivatorUtilities.CreateInstance(_services, item.PageType, this);

    /// <summary>The tab is in its own window.</summary>
    public bool IsOut(string key) => _tabWindows.IsOut(key);

    /// <summary>The window a tab is in (tests).</summary>
    internal Views.TabWindow? WindowOf(string key) => _tabWindows.WindowOf(key);

    /// <summary>
    /// The tab in its own window: its page moves there, and the main window shows the one before it. Already out: its window
    /// comes forward (to where the tab was dropped, if it was dragged out again).
    /// </summary>
    /// <param name="activate">False when the windows open again by themselves (unlocking, starting): the main window keeps the keyboard.</param>
    public async Task PopOutAsync(string key, Point? dropAt = null, bool activate = true)
    {
        if (_disposed || FindNav(key) is not { CanPopOut: true } item || !CanOpen(key)) return;
        if (_tabWindows.WindowOf(key) is { } open)
        {
            if (dropAt is { } at) open.MoveTo(at);
            open.BringForward();
            return;
        }
        // a switch of tabs halfway through finishes first
        for (int i = 0; i < 100 && (_navigating || _sideMoving); i++) await Task.Delay(30);
        if (_disposed || _tabWindows.IsOut(key)) return;
        object? again = null;
        bool shownHere = ReferenceEquals(SelectedItem, item) && CurrentPage != null;
        _pages.TryGetValue(key, out var page);
        if (shownHere && page != null)
        {
            // where you were in it goes along (the open note, the video and its place)
            try { again = page.ReloadParameter; } catch { /* it opens as it starts */ }
        }
        // side by side: the tab beside leaves its side (one tab again), and where you were in it goes along
        if (IsBeside(key) && page != null && ReferenceEquals(SidePage, page))
        {
            try { again = page.ReloadParameter; } catch { /* it opens as it starts */ }
            await CloseSide();
            if (_disposed || _tabWindows.IsOut(key)) return;
        }
        item.IsOut = true;
        _back.RemoveAll(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
        _forward.RemoveAll(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
        if (shownHere)
        {
            // The main window shows the one before it straight away (and loads it meanwhile); the page leaves once it's off
            // screen there, so a playing video isn't handed to the mini player on its way.
            _moving = page;
            Task main;
            try { main = NavigateCoreAsync(MainFallback(key), null, history: false); }
            finally { _moving = null; }
            _ = main;
            if (page != null)
            {
                try { await page.OnNavigatedFromAsync(); } catch (Exception ex) { App.Log($"Moving {key} into its own window", ex); }
            }
        }
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoForward));
        if (_disposed) return;
        // kept since you last had it open, and something it shows changed meanwhile
        HashSet<string>? missed = null;
        if (!shownHere && page != null && _pages.TryGetValue(key, out var kept) && ReferenceEquals(kept, page)) missed = await CatchUpAsync(key, page);
        if (_disposed) return;
        if (page == null || !_pages.TryGetValue(key, out var still) || !ReferenceEquals(still, page))
        {
            page = CreatePage(item);
            _pages[key] = page;
        }
        _tabWindows.Open(this, item, page, dropAt, activate);
        await LoadAsync(page, again, key);
        if (missed != null && !_disposed) await RefreshInStepAsync(page, key, missed);
    }

    /// <summary>The tab back into the main window — and shown there (show), or only back in the sidebar.</summary>
    public async Task DockBackAsync(string key, bool show = true)
    {
        if (_tabWindows.WindowOf(key) is not { } window) return;
        var page = window.Page;
        object? again = null;
        try { again = page.ReloadParameter; } catch { /* it opens as it starts */ }
        bool fromThere = WindowPlaces.Current != null;
        _tabWindows.Close(key, remember: false);
        if (FindNav(key) is { } item) item.IsOut = false;
        try { await page.OnNavigatedFromAsync(); } catch (Exception ex) { App.Log($"Moving {key} back into the main window", ex); }
        if (!show || _disposed) return;
        if (fromThere) TabWindowService.ShowMain();
        await NavigateCoreAsync(key, again, history: true);
    }

    /// <summary>You closed a tab's window: the tab is back in the sidebar (the main window stays as it is).</summary>
    private async void OnTabWindowClosed(string key)
    {
        if (FindNav(key) is { } item) item.IsOut = false;
        if (_pages.TryGetValue(key, out var page))
        {
            try { await page.OnNavigatedFromAsync(); } catch (Exception ex) { App.Log($"Closing {key}'s window", ex); }
        }
    }

    /// <summary>A sidebar tab dragged out of the window and let go there: it opens in its own window, where you let go.</summary>
    private bool OnDroppedOutside(object data, Point at)
    {
        if (_disposed || data is not NavItem { CanPopOut: true } item || !ReferenceEquals(FindNav(item.Key), item)) return false;
        _ = PopOutAsync(item.Key, at);
        return true;
    }

    /// <summary>
    /// What the main window shows when its tab goes into its own window: the tab before it, else the dashboard, the start page
    /// or the first tab still in the main window (Settings, when every tab is out).
    /// </summary>
    private string MainFallback(string leaving, IReadOnlyCollection<string>? alsoOut = null)
    {
        bool Fits(string k) => !string.Equals(k, leaving, StringComparison.OrdinalIgnoreCase) && !IsElsewhere(k) && alsoOut?.Contains(k) != true
            && CanOpen(k) && (k == SettingsItem.Key || FindNav(k) != null);
        for (int i = _back.Count - 1; i >= 0; i--)
        {
            if (!Fits(_back[i])) continue;
            var key = _back[i];
            _back.RemoveRange(i, _back.Count - i);
            return key;
        }
        if (Fits("Dashboard")) return "Dashboard";
        if (Fits(_settings.Current.StartPage)) return _settings.Current.StartPage;
        return NavItems.FirstOrDefault(n => Fits(n.Key))?.Key ?? SettingsItem.Key;
    }

    /// <summary>The sidebar shows the main window's tab as the open one (a click on a tab in its own window doesn't change that).</summary>
    private void ResyncSidebar()
    {
        foreach (var n in AllNavItems) n.Resync();
        SettingsItem.Resync();
    }

    // ----- loading, and keeping in step -----

    /// <summary>A page loads (shown, opened again, or in step with a change made elsewhere); a failure goes to the log. Gives the tables it read.</summary>
    private async Task<IReadOnlySet<string>> LoadAsync(PageViewModel page, object? parameter, string key, bool quiet = false, Func<Task>? load = null)
    {
        _loading[page] = _loading.GetValueOrDefault(page) + 1;
        try
        {
            return await DataChanges.LoadAsync(page, quiet, load ?? (() => page.OnNavigatedToAsync(parameter)));
        }
        catch (Exception ex)
        {
            App.Log($"Opening {key}", ex);
            return new HashSet<string>();
        }
        finally
        {
            if (_loading[page] <= 1) _loading.Remove(page);
            else _loading[page]--;
            // something changed while it loaded: once more
            if (!_loading.ContainsKey(page) && _loadAgain.Remove(page, out var changed) && !_disposed && ShownKey(page) is { } shown)
                _ = RefreshInStepAsync(page, shown, changed);
        }
    }

    /// <summary>The pages on screen: the main window's (two, side by side), and each tab's in its own window.</summary>
    private IEnumerable<(string Key, PageViewModel Page, Window? Window)> ShownPages()
    {
        if (CurrentPage != null && SelectedItem != null) yield return (SelectedItem.Key, CurrentPage, Application.Current?.MainWindow);
        if (SidePage != null && SideItem != null) yield return (SideItem.Key, SidePage, Application.Current?.MainWindow);
        foreach (var w in _tabWindows.Windows) yield return (w.TabKey, w.Page, w);
    }

    private string? ShownKey(PageViewModel page) => ShownPages().FirstOrDefault(s => ReferenceEquals(s.Page, page)).Key;

    /// <summary>The page shown in this window (what you click or type there is its doing).</summary>
    public PageViewModel? PageIn(Window? window) =>
        window is Views.TabWindow tab ? tab.Page : WindowPlaces.IsMain(window) ? ActivePage : null;

    /// <summary>
    /// Something was written: a page on screen that read any of it — and didn't write it itself — loads again, so the tabs in
    /// their own windows and the main window show the same things. Only while a tab is in its own window (or two are side by side).
    /// </summary>
    private void OnDataChanged(IReadOnlyDictionary<object, HashSet<string>> changes)
    {
        // 2.0.0: a pinned thing renamed, trashed or restored
        OnPinsDataChanged(changes);
        if (_disposed || (_tabWindows.Count == 0 && SidePage == null)) return;
        foreach (var gone in _inStepAt.Keys.Where(p => !_pages.ContainsValue(p)).ToList()) _inStepAt.Remove(gone);
        foreach (var gone in _behind.Keys.Where(p => !_pages.ContainsValue(p)).ToList()) _behind.Remove(gone);
        var shown = ShownPages().ToList();
        foreach (var (key, page, _) in shown)
        {
            if (key == SettingsItem.Key || Hit(page) is not { } hit) continue;
            if (_stale.TryGetValue(page, out var before)) before.UnionWith(hit);
            else _stale[page] = hit;
        }
        // the pages kept for later: they catch up when they're shown again (CatchUpAsync)
        foreach (var (key, page) in _pages)
        {
            if (key == SettingsItem.Key || shown.Any(s => ReferenceEquals(s.Page, page)) || Hit(page) is not { } hit) continue;
            if (_behind.TryGetValue(page, out var before)) before.UnionWith(hit);
            else _behind[page] = hit;
        }
        ReloadStale();

        // what others changed that this page has read (its own writes aren't news to it)
        HashSet<string>? Hit(PageViewModel page)
        {
            var reads = DataChanges.ReadsOf(page);
            if (reads.Count == 0) return null;
            var hit = changes.Where(c => !ReferenceEquals(c.Key, page)).SelectMany(c => c.Value).Where(reads.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return hit.Count > 0 ? hit : null;
        }
    }

    /// <summary>
    /// A page kept for later is about to be shown, and something it shows changed in another window meanwhile. One that can read
    /// itself again in place keeps where you were and does that once it's shown (this gives what changed); any other is let go,
    /// so a fresh one opens. (One with something half-done stays as it is.)
    /// </summary>
    private async Task<HashSet<string>?> CatchUpAsync(string key, PageViewModel page)
    {
        if (!_behind.Remove(page, out var changed) || page.KeepOnRefresh) return null;
        if (RefreshesInPlace(page)) return changed;
        try { await page.FlushAsync(); } catch (Exception ex) { App.Log($"Saving {key}", ex); }
        if (_pages.TryGetValue(key, out var still) && ReferenceEquals(still, page) && !ReferenceEquals(CurrentPage, page) && !ReferenceEquals(SidePage, page) && !_tabWindows.IsOut(key))
        {
            _pages.Remove(key);
            (page as IDisposable)?.Dispose();
        }
        return null;
    }

    private static bool RefreshesInPlace(PageViewModel page) =>
        page.GetType().GetMethod(nameof(PageViewModel.RefreshInPlaceAsync))?.DeclaringType != typeof(PageViewModel);

    /// <summary>Pages that are behind load again — except while you're typing in their window (then as you leave it).</summary>
    public void ReloadStale()
    {
        if (_disposed || _stale.Count == 0) return;
        foreach (var (page, changed) in _stale.ToList())
        {
            var shown = ShownPages().FirstOrDefault(s => ReferenceEquals(s.Page, page));
            if (shown.Page == null)
            {
                _stale.Remove(page);
                continue;
            }
            if (shown.Window is { IsActive: true } window && IsTypingIn(window, page)) continue;
            _stale.Remove(page);
            _ = RefreshInStepAsync(page, shown.Key, changed);
        }
    }

    /// <summary>
    /// 2.0.0: something was saved from outside the tabs (quick capture) into these tables: the pages that read them catch up —
    /// on screen now (in place if they can, else a fresh one where you were; not while you're typing in their window), kept
    /// for later as they're shown again. With or without tabs in their own windows.
    /// </summary>
    public void OutsideChange(params string[] tables) => OutsideChange(null, tables);

    /// <inheritdoc cref="OutsideChange(string[])"/>
    /// <param name="except">The page that did it (it knows: it isn't loaded again).</param>
    public void OutsideChange(PageViewModel? except, IReadOnlyCollection<string> tables)
    {
        if (_disposed) return;
        var shown = ShownPages().ToList();
        foreach (var (key, page) in _pages)
        {
            if (key == SettingsItem.Key || ReferenceEquals(page, except)) continue;
            var reads = DataChanges.ReadsOf(page);
            var hit = tables.Where(reads.Contains).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (hit.Count == 0) continue;
            var into = shown.Any(s => ReferenceEquals(s.Page, page)) ? _stale : _behind;
            if (into.TryGetValue(page, out var before)) before.UnionWith(hit);
            else into[page] = hit;
        }
        ReloadStale();
    }

    /// <summary>You're typing in this window — side by side, on this page's side (typing on one side doesn't hold the other up).</summary>
    private static bool IsTypingIn(Window window, PageViewModel? page = null)
    {
        if (Keyboard.FocusedElement is not DependencyObject focus || focus is not (TextBoxBase or PasswordBox or Controls.SheetGrid) || !ReferenceEquals(Window.GetWindow(focus), window)) return false;
        return page == null || Controls.PageHost.HostOf(page) is not { } host || Controls.PageHost.HostAt(focus) is not { } at || ReferenceEquals(host, at);
    }

    /// <summary>
    /// A page on screen catches up with a change made elsewhere: saved first, then loaded again in place if it can do that
    /// (<see cref="PageViewModel.RefreshInPlaceAsync"/>), else a fresh one opens where you were, as F5 does. Quietly (what it
    /// writes as it loads sets nothing else off), and at most every 1.5 s. Not while it's busy (a video playing).
    /// </summary>
    private async Task RefreshInStepAsync(PageViewModel page, string key, HashSet<string> changed)
    {
        if (_disposed) return;
        if (_loading.ContainsKey(page))
        {
            if (_loadAgain.TryGetValue(page, out var more)) more.UnionWith(changed);
            else _loadAgain[page] = [.. changed];
            return;
        }
        if (_inStepAt.TryGetValue(page, out var last) && Environment.TickCount64 - last < 1500)
        {
            // not again so soon: once more in a moment, with everything that changed meanwhile
            if (_stale.TryGetValue(page, out var waiting)) waiting.UnionWith(changed);
            else _stale[page] = [.. changed];
            if (!_inStepWaiting.Add(page)) return;
            await Task.Delay((int)Math.Max(50, 1500 - (Environment.TickCount64 - last)));
            _inStepWaiting.Remove(page);
            ReloadStale();
            return;
        }
        if (page.IsBusyForInStep || page.KeepOnRefresh) return;
        for (int i = 0; i < 100 && _navigating; i++) await Task.Delay(30);
        if (_disposed || ShownKey(page) != key) return;
        _inStepAt[page] = Environment.TickCount64;
        try { await page.FlushAsync(); } catch (Exception ex) { App.Log($"Saving {key}", ex); }
        if (_disposed || ShownKey(page) != key) return;
        bool inPlace = false;
        var read = await LoadAsync(page, null, key, quiet: true, load: async () => inPlace = await page.RefreshInPlaceAsync());
        // it read again everything that changed: it's caught up
        if (inPlace && changed.All(read.Contains)) return;
        await ReloadShownAsync(page, key);
    }

    /// <summary>A fresh page in place of one on screen, opened where you were (<see cref="PageViewModel.ReloadParameter"/>).</summary>
    private async Task ReloadShownAsync(PageViewModel page, string key)
    {
        if (_disposed || FindNav(key) is not { } item || !_pages.TryGetValue(key, out var still) || !ReferenceEquals(still, page)) return;
        var window = _tabWindows.WindowOf(key);
        bool beside = window == null && ReferenceEquals(SidePage, page);
        if (window == null && !beside && !ReferenceEquals(CurrentPage, page)) return;
        object? again = null;
        try { again = page.ReloadParameter; } catch { /* it opens as it starts */ }
        try { await page.FlushAsync(); } catch (Exception ex) { App.Log($"Saving {key}", ex); }
        if (_disposed || !_pages.TryGetValue(key, out still) || !ReferenceEquals(still, page)) return;
        if (window != null ? !ReferenceEquals(_tabWindows.WindowOf(key), window) : beside ? !ReferenceEquals(SidePage, page) : !ReferenceEquals(CurrentPage, page)) return;
        var fresh = CreatePage(item);
        _pages[key] = fresh;
        if (window != null) window.SetPage(fresh);
        else if (beside) SidePage = fresh;
        else CurrentPage = fresh;
        (page as IDisposable)?.Dispose();
        _inStepAt[fresh] = Environment.TickCount64;
        await LoadAsync(fresh, again, key, quiet: true);
    }
}
