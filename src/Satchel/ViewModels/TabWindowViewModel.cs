using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>
/// A tab in its own window (2.0.0): the tab, its page (the one the main window would show — it lets it go meanwhile), its side
/// panel's button, and the dialogs and toasts that open in this window.
/// </summary>
public sealed partial class TabWindowViewModel : ObservableObject, IDisposable
{
    private readonly ShellViewModel _shell;
    private readonly SidePaneService _panes;

    public TabWindowViewModel(ShellViewModel shell, NavItem item, PageViewModel page, object place, DialogService dialogs, ToastService toasts,
        SidePaneService panes, SettingsService settings)
    {
        _shell = shell;
        _panes = panes;
        Item = item;
        _page = page;
        Settings = settings.Current;
        Dialogs = new ListCollectionView(dialogs.Dialogs) { Filter = o => o is DialogViewModel d && ReferenceEquals(d.Place, place) };
        Toasts = new ListCollectionView(toasts.Toasts) { Filter = o => o is ToastViewModel t && ReferenceEquals(t.Place, place) };
        _panes.Changed += OnPanesChanged;
        _panes.ShownChanged += OnPanesChanged;
    }

    public NavItem Item { get; }
    public AppSettings Settings { get; }

    /// <summary>The page (a fresh one after every tab reloads, F5 or private items shown or hidden).</summary>
    [ObservableProperty] private PageViewModel _page;

    public ICollectionView Dialogs { get; }
    public ICollectionView Toasts { get; }

    /// <summary>The taskbar's text: the tab, then Satchel.</summary>
    public string WindowTitle => $"{Item.Title} — {Core.AppInfo.Name}";

    public bool HasSidePane => _panes.HasPane(Item.Key);
    public bool IsSidePaneFolded => _panes.IsFolded(Item.Key);
    public string SidePaneTip => Controls.SidePane.Tip(IsSidePaneFolded ? "Show the side panel" : "Fold the side panel away");

    private void OnPanesChanged()
    {
        OnPropertyChanged(nameof(HasSidePane));
        OnPropertyChanged(nameof(IsSidePaneFolded));
        OnPropertyChanged(nameof(SidePaneTip));
    }

    [RelayCommand]
    public void ToggleSidePane()
    {
        if (_panes.HasPane(Item.Key)) _panes.Toggle(Item.Key);
    }

    /// <summary>Back into the main window, and shown there.</summary>
    [RelayCommand]
    private Task DockBack() => _shell.DockBackAsync(Item.Key);

    public void Dispose()
    {
        _panes.Changed -= OnPanesChanged;
        _panes.ShownChanged -= OnPanesChanged;
        (Dialogs as ListCollectionView)?.DetachFromSourceCollection();
        (Toasts as ListCollectionView)?.DetachFromSourceCollection();
    }
}
