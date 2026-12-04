using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;

namespace Satchel.ViewModels;

public interface INavigator
{
    void NavigateTo(string pageKey, object? parameter = null);
    void ShowPalette();

    /// <summary>
    /// A page that isn't on screen saves what it has pending and is let go, so it reads everything fresh when it opens next
    /// (1.5.1: a dashboard widget changed something the page kept its own copy of).
    /// </summary>
    Task ForgetPageAsync(string pageKey) => Task.CompletedTask;

    /// <summary>
    /// 2.0.0: something came back from Recently deleted, written past the watch on what changes: the pages that show these
    /// tables read again (not <paramref name="from"/>, the page that did it), and the pins look again.
    /// </summary>
    Task RestoredAsync(IReadOnlyCollection<string> tables, PageViewModel? from = null) => Task.CompletedTask;
}

/// <summary>Base for top-level pages hosted by the shell.</summary>
public abstract partial class PageViewModel : ObservableObject
{
    public abstract string Title { get; }

    [ObservableProperty] private bool _isLoading;

    /// <summary>Called every time the page becomes visible. Parameter may identify an item to open.</summary>
    public virtual Task OnNavigatedToAsync(object? parameter) => Task.CompletedTask;

    /// <summary>Called when leaving the page (save pending edits).</summary>
    public virtual Task OnNavigatedFromAsync() => FlushAsync();

    /// <summary>Persist any pending edits immediately (before lock / exit).</summary>
    public virtual Task FlushAsync() => Task.CompletedTask;

    /// <summary>Ctrl+N on this page.</summary>
    public virtual void OnNewShortcut() { }

    /// <summary>Ctrl+F on this page.</summary>
    public virtual void OnSearchShortcut() => SearchFocusRequested?.Invoke();

    /// <summary>Esc with no dialog or palette open. Return true when the page used it (e.g. to leave an editing mode).</summary>
    public virtual bool OnEscape() => false;

    /// <summary>
    /// When pages reload (private items shown or hidden), the fresh page is opened with this parameter, so it can come back
    /// where you were — Settings at the same section, Videos with the same video.
    /// </summary>
    public virtual object? ReloadParameter => null;

    /// <summary>
    /// 2.0.0: the note, board, spreadsheet, playlist, project or cheat sheet open on this page — what the top bar's pin button
    /// pins to the sidebar (null: nothing that can be pinned). Worked out from what the page has open: the shell looks at it
    /// again whenever the page changes something.
    /// </summary>
    public virtual SidebarPin? PinTarget => null;

    /// <summary>
    /// Something half-done that reading the page again would throw away (a mail being written, 1.5.0): F5 leaves this page
    /// as it is. Showing or hiding private items still reloads it.
    /// </summary>
    public virtual bool KeepOnRefresh => false;

    /// <summary>
    /// 2.0.0: something this page shows was changed in another window (a tab in its own window, or the main one): load it again
    /// in place, keeping where you are, and say true. False (the default): it can't — a fresh page opens instead, where you
    /// were (<see cref="ReloadParameter"/>), as F5 does.
    /// </summary>
    public virtual Task<bool> RefreshInPlaceAsync() => Task.FromResult(false);

    /// <summary>2.0.0: busy with something a reload would interrupt (a video playing): changes made elsewhere wait for it.</summary>
    public virtual bool IsBusyForInStep => false;

    public event Action? SearchFocusRequested;
}

public sealed partial class NavItem : ObservableObject
{
    public NavItem(string key, string title, string glyph, Type pageType, string section = "", string shortcut = "")
    {
        Key = key;
        Title = title;
        Glyph = glyph;
        PageType = pageType;
        DefaultSection = section;
        _section = section;
        _shortcut = shortcut;
    }

    public string Key { get; }
    public string Title { get; }
    public string Glyph { get; }
    public Type PageType { get; }
    /// <summary>The built-in sidebar group ("Organize", "Keep"…); "" = the top, above the groups.</summary>
    public string DefaultSection { get; }
    /// <summary>The group the tab is in now (yours, or the built-in one).</summary>
    [ObservableProperty] private string _section;
    /// <summary>"Move to group" menu entries (filled by the shell).</summary>
    [ObservableProperty] private IReadOnlyList<GroupMove> _groupMoves = [];
    public string Tooltip
    {
        get
        {
            var keys = string.Join(" · ", new[] { CustomKeys, Shortcut }.Where(k => !string.IsNullOrEmpty(k)));
            var tip = keys.Length == 0 ? Title : $"{Title}  ({keys})";
            return IsOut ? tip + " — in its own window" : IsBeside ? tip + " — beside" : tip;
        }
    }

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private string? _badge;
    [ObservableProperty] private string _shortcut;
    /// <summary>Your own key for this tab (Settings → Key bindings), if any.</summary>
    [ObservableProperty] private string? _customKeys;
    /// <summary>Hidden because its sidebar section is collapsed (the open page always stays visible).</summary>
    [ObservableProperty] private bool _isFoldedAway;
    /// <summary>A private tab (it's only in the sidebar while private items are shown).</summary>
    [ObservableProperty] private bool _isPrivate;
    /// <summary>In its own window (2.0.0): its sidebar entry brings that window forward.</summary>
    [ObservableProperty] private bool _isOut;
    /// <summary>Beside the open tab in the main window (2.0.0, side by side): its sidebar entry gives that side the keys.</summary>
    [ObservableProperty] private bool _isBeside;

    /// <summary>Settings stays in the main window; every other tab can have its own.</summary>
    public bool CanPopOut => Key != "Settings";
    public string WindowMenuText => IsOut ? "Back into the main window" : "Open in its own window";
    public string WindowMenuGlyph => IsOut ? Core.Glyphs.BackToWindow : Core.Glyphs.OpenInWindow;

    /// <summary>Settings stays on the left; every other tab can be beside another (2.0.0).</summary>
    public bool CanBeBeside => Key != "Settings";
    public string BesideMenuText => IsBeside ? "Close beside (one tab again)" : "Open beside (Ctrl+click)";
    public string BesideMenuGlyph => IsBeside ? Core.Glyphs.Close : Core.Glyphs.SideBySide;

    /// <summary>Its sidebar button shows it as selected or not again (a click on a tab in its own window doesn't select it).</summary>
    public void Resync() => OnPropertyChanged(nameof(IsSelected));

    partial void OnIsOutChanged(bool value)
    {
        OnPropertyChanged(nameof(WindowMenuText));
        OnPropertyChanged(nameof(WindowMenuGlyph));
        OnPropertyChanged(nameof(Tooltip));
    }

    partial void OnIsBesideChanged(bool value)
    {
        OnPropertyChanged(nameof(BesideMenuText));
        OnPropertyChanged(nameof(BesideMenuGlyph));
        OnPropertyChanged(nameof(Tooltip));
    }

    /// <summary>The dashboard is home and Settings is where privacy is switched, so neither can be private.</summary>
    public bool CanBePrivate => Key is not ("Dashboard" or "Settings");
    public bool CanHide => Key is not ("Dashboard" or "Settings");
    public string PrivateMenuText => IsPrivate ? "Make this tab not private" : "Make this tab private";

    partial void OnShortcutChanged(string value) => OnPropertyChanged(nameof(Tooltip));
    partial void OnCustomKeysChanged(string? value) => OnPropertyChanged(nameof(Tooltip));
    partial void OnIsPrivateChanged(bool value) => OnPropertyChanged(nameof(PrivateMenuText));
}

/// <summary>A "Move to group" menu entry for a sidebar tab.</summary>
public sealed record GroupMove(NavItem Tab, string Group, string Title, bool IsCurrent, System.Windows.Input.ICommand Command);

/// <summary>Section header row in the sidebar; click it to collapse or expand its tabs.</summary>
public sealed partial class NavSection(string title) : ObservableObject
{
    public string Title { get; } = title;
    /// <summary>The group's own icon and colour (1.4.5), or empty.</summary>
    public string Icon { get; init; } = "";
    public string Color { get; init; } = "";
    public bool HasIcon => Icon.Length > 0;
    public bool HasColor => Color.Length > 0;
    [ObservableProperty] private bool _isCollapsed;
    /// <summary>Tabs hidden while collapsed.</summary>
    [ObservableProperty] private int _hiddenCount;
    /// <summary>A hidden tab has a badge (new videos, unread posts…).</summary>
    [ObservableProperty] private bool _hasHiddenBadge;

    public string Tooltip => (IsCollapsed ? $"{Title}: {HiddenCount} tab{(HiddenCount == 1 ? "" : "s")} hidden — click to show" : $"{Title} — click to collapse")
                             + " · right-click to rename, move or remove the group";

    partial void OnIsCollapsedChanged(bool value) => OnPropertyChanged(nameof(Tooltip));
    partial void OnHiddenCountChanged(int value) => OnPropertyChanged(nameof(Tooltip));
}
