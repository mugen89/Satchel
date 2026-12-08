using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Models;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel.Views.Pages;

/// <summary>A song's template or a group's.</summary>
public sealed class MusicRowSelector : DataTemplateSelector
{
    public DataTemplate? Song { get; set; }
    public DataTemplate? Group { get; set; }
    public override DataTemplate? SelectTemplate(object? item, DependencyObject container) => item is MusicGroup ? Group : Song;
}

public partial class MusicView : UserControl
{
    /// <summary>Below this height the now-playing card takes one line.</summary>
    private const double ShortHeight = 600;

    private MusicViewModel? _vm;
    private Rect _lastSlot = Rect.Empty;

    public MusicView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (_vm != null)
            {
                _vm.VideoModeChanged -= UpdateVideo;
                _vm.Player.PropertyChanged -= OnPlayerChanged;
                _vm.PropertyChanged -= OnVmChanged;
                _vm.ScrollToTopRequested -= OnScrollToTop;
                _vm.SearchFocusRequested -= OnSearchFocus;
            }
            _vm = e.NewValue as MusicViewModel;
            if (_vm == null) return;
            _vm.VideoModeChanged += UpdateVideo;
            _vm.Player.PropertyChanged += OnPlayerChanged;
            _vm.PropertyChanged += OnVmChanged;
            _vm.ScrollToTopRequested += OnScrollToTop;
            _vm.SearchFocusRequested += OnSearchFocus;
            UpdateVideo();
        };
        Loaded += (_, _) =>
        {
            UpdateVideo();
            DnD.BadgeOf = data => data is MusicRow { IsSelected: true } && _vm is { SelectedCount: > 1 } vm ? vm.SelectedCount.ToString("#,0") : null;
        };
        Unloaded += (_, _) =>
        {
            // Leaving the page: the player goes back to being invisible (music keeps playing).
            if (MainWindow.MusicHost is { } host) host.IsShown = false;
            _lastSlot = Rect.Empty;
            DnD.BadgeOf = null;
        };
        SizeChanged += (_, e) => { if (_vm != null && e.HeightChanged) _vm.IsShort = ActualHeight < ShortHeight; };
        VideoSlot.LayoutUpdated += (_, _) => PlaceVideo();
        PreviewKeyDown += OnKey;
        // a click on the page takes the keyboard, so its keys work (a click in a box keeps it there)
        PreviewMouseDown += (_, e) =>
        {
            if (!IsKeyboardFocusWithin && !(e.OriginalSource is DependencyObject d && Inside<TextBoxBase>(d))) Focus();
        };
    }

    private static bool Inside<T>(DependencyObject? d) where T : DependencyObject
    {
        for (; d != null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is T) return true;
        return false;
    }

    private void OnPlayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Services.MusicService.HasTrack)) Dispatcher.BeginInvoke(UpdateVideo);
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MusicViewModel.IsCardSlim)) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, UpdateVideo);
    }

    private void OnSearchFocus() => Ui.FocusLater(SearchBox);

    private void OnScrollToTop() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Scroll?.ScrollToTop());

    private ScrollViewer? Scroll => SongList.Template?.FindName("Scroll", SongList) as ScrollViewer;

    private void UpdateVideo()
    {
        _lastSlot = Rect.Empty;
        PlaceVideo();
    }

    /// <summary>Moves the window-level music player over the video slot (it can't live inside the page: it must survive page changes).</summary>
    private void PlaceVideo()
    {
        if (MainWindow.MusicHost is not { } host || DnD.Root is not { } root) return;
        // 2.0.0: the player lives in the main window; Music in its own window shows the song's picture instead
        bool here = Core.WindowPlaces.IsMain(Window.GetWindow(this));
        bool show = here && _vm is { ShowVideo: true } && _vm.Player is { HasTrack: true, IsBook: false } && IsLoaded && VideoSlot.IsVisible && VideoSlot.ActualWidth > 0;
        if (!show)
        {
            if (host.IsShown) host.IsShown = false;
            return;
        }
        Point origin;
        try { origin = VideoSlot.TranslatePoint(new Point(0, 0), root); }
        catch (InvalidOperationException) { return; }
        var rect = new Rect(origin, new Size(VideoSlot.ActualWidth, VideoSlot.ActualHeight));
        if (rect == _lastSlot && host.IsShown) return;
        _lastSlot = rect;
        host.Margin = new Thickness(rect.X, rect.Y, 0, 0);
        host.Width = rect.Width;
        host.Height = rect.Height;
        host.IsShown = true;
    }

    // ----- keys -----

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (_vm == null || Keyboard.FocusedElement is TextBoxBase or ComboBox or ComboBoxItem) return;
        switch (e.Key)
        {
            case Key.A when Keyboard.Modifiers == ModifierKeys.Control: _vm.SelectAll(); break;
            case Key.Delete when Keyboard.Modifiers == ModifierKeys.None && _vm.HasSelection: _vm.RemoveCommand.Execute(null); break;
            case Key.F2 when Keyboard.Modifiers == ModifierKeys.None: RenameWithKey(); break;
            default: return;
        }
        e.Handled = true;
    }

    /// <summary>F2: the songs selected, else the one under the mouse, else the open playlist.</summary>
    private void RenameWithKey()
    {
        if (_vm == null) return;
        if (_vm.HasSelection) _vm.EditCommand.Execute(null);
        else if (Mouse.DirectlyOver is DependencyObject d && RowAt(d) is { } row) _vm.EditCommand.Execute(row);
        else if (_vm.IsPlaylist) _vm.RenamePlaylistCommand.Execute(null);
    }

    // ----- a song's menu -----

    private MusicRow? RowAt(DependencyObject d) =>
        ItemsControl.ContainerFromElement(SongList, d) is FrameworkElement c && SongList.ItemContainerGenerator.ItemFromContainer(c) is MusicRow row ? row : null;

    private void OnSongRightClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject d || RowAt(d) is not { } row) return;
        OpenMenu(row, SongList, PlacementMode.MousePoint);
        e.Handled = true;
    }

    private void OnSongMore(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: MusicRow row } button) OpenMenu(row, button, PlacementMode.Bottom);
    }

    /// <summary>One menu for every song: it's told which one it's about as it opens.</summary>
    internal ContextMenu? OpenMenu(MusicRow row, UIElement at, PlacementMode placement)
    {
        if (_vm == null || FindResource("SongMenu") is not ContextMenu menu) return null;
        // a song that isn't selected is meant on its own
        if (!row.IsSelected && _vm.HasSelection) _vm.ClearSelectionCommand.Execute(null);
        _vm.MenuRow = row;
        menu.Tag = _vm;
        menu.DataContext = row;
        menu.PlacementTarget = at;
        menu.Placement = placement;
        menu.IsOpen = true;
        return menu;
    }

    private static MusicTarget? TargetOf(object sender) => (sender as FrameworkElement)?.DataContext as MusicTarget;

    private void OnMoveTo(object sender, RoutedEventArgs e) => _vm?.MoveToCommand.Execute(TargetOf(sender));
    private void OnCopyTo(object sender, RoutedEventArgs e) => _vm?.CopyToCommand.Execute(TargetOf(sender));
    private void OnMoveSelectedTo(object sender, RoutedEventArgs e) => _vm?.MoveSelectedToCommand.Execute(TargetOf(sender));
    private void OnCopySelectedTo(object sender, RoutedEventArgs e) => _vm?.CopySelectedToCommand.Execute(TargetOf(sender));

    private void OnPlaylistColor(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { DataContext: ColorOption color } item || ItemsControl.ItemsControlFromItemContainer(item) is not MenuItem { DataContext: MusicPlaylist playlist }) return;
        _vm?.SetPlaylistColorCommand.Execute(new object[] { playlist, color.Key });
    }
}
