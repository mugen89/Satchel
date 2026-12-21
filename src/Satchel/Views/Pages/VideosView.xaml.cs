using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Satchel.Controls;
using Satchel.Core;
using Satchel.ViewModels;

namespace Satchel.Views.Pages;

/// <summary>
/// The Videos grid's items: a video's card (after 1.6.2 its line, or its line with the description, by <see cref="Mode"/>),
/// or a block's header (grouped by channel, group or date).
/// </summary>
public sealed class VideoRowSelector : DataTemplateSelector
{
    public DataTemplate? Video { get; set; }
    public DataTemplate? Line { get; set; }
    public DataTemplate? Detail { get; set; }
    public DataTemplate? Header { get; set; }
    /// <summary>The view: "grid", "list" or "details" (<see cref="VideosViewModel.ViewMode"/>).</summary>
    public string Mode { get; set; } = "grid";

    public override DataTemplate? SelectTemplate(object? item, DependencyObject container) =>
        item is VideoSection ? Header : Mode switch { "list" => Line, "details" => Detail, _ => Video };
}

/// <summary>A link in a video's description (a chip in the details view): where it goes, and a short name for it.</summary>
public sealed record DescriptionLink(string Address, string Label);

/// <summary>
/// A video's description → its links as chips (at most 12 on a line; the parameter "all" gives them all), or with the parameter
/// "more" the words for the button that opens the whole description.
/// </summary>
public sealed class DescriptionLinksConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
    {
        var links = TextLinks.Links(value as string);
        return (parameter as string) switch
        {
            "more" => links.Count switch { 0 => "Full description", 1 => "Full description · 1 link", var n => $"Full description · {n} links" },
            "all" => links.Select(l => new DescriptionLink(l, TextLinks.Label(l, 60))).ToList(),
            _ => links.Take(12).Select(l => new DescriptionLink(l, TextLinks.Label(l, 34))).ToList()
        };
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// Hosts the in-app YouTube player (see <see cref="YouTubePlayer"/>) for the Videos page, its keyboard shortcuts, and the
/// layout that follows theater mode, full screen and the window's width.
/// </summary>
public partial class VideosView : UserControl
{
    private VideosViewModel? _vm;
    private LayoutState _layout = LayoutState.Current;

    public VideosView()
    {
        InitializeComponent();
        Player.TimeChanged += (time, duration) => _vm?.ReportPlayback(time, duration);
        Player.StateChanged += (state, time, duration) =>
        {
            _vm?.ReportState(state);
            _vm?.ReportPlayback(time, duration);
        };
        Player.ErrorOccurred += code =>
        {
            // A downloaded file that won't play: the page carries on from YouTube or the site (or explains, offline).
            if (code == YouTubePlayer.FileErrorCode && _vm != null) _vm.OnLocalFileError();
            // Another site's video that stopped: read again once, else explained (1.4.11).
            else if (code == YouTubePlayer.StreamErrorCode && _vm != null) _vm.OnStreamError();
            else ShowFallback(YouTubePlayer.ErrorText(code));
        };
        Player.FullScreenChanged += on => _vm?.OnPlayerFullScreen(on);
        Player.RateChanged += rate => _vm?.OnPlayerRateChanged(rate);
        PreviewKeyDown += OnPreviewKeyDown;
        Unloaded += (_, _) => _layout.PropertyChanged -= OnLayoutChanged;
        Loaded += (_, _) =>
        {
            // (the layout of the window it's in: the main one, or its own)
            _layout.PropertyChanged -= OnLayoutChanged;
            _layout = LayoutState.GetOf(this);
            _layout.PropertyChanged += OnLayoutChanged;
            UpdateColumns();
        };
        DataContextChanged += (_, e) =>
        {
            if (_vm != null)
            {
                _vm.PlayRequested -= OnPlayRequested;
                _vm.StreamRequested -= OnStreamRequested;
                _vm.StreamStatusChanged -= OnStreamStatus;
                _vm.SeekRequested -= OnSeekRequested;
                _vm.SpeedRequested -= OnSpeedRequested;
                _vm.ExitFullScreenRequested -= OnExitFullScreen;
                _vm.NoteFocusRequested -= OnNoteFocus;
                _vm.SearchRequested -= OnSearch;
                _vm.PlayerMessageRequested -= ShowFallback;
                _vm.PropertyChanged -= OnVmChanged;
            }
            _vm = e.NewValue as VideosViewModel;
            if (_vm == null) return;
            _vm.PlayRequested += OnPlayRequested;
            _vm.StreamRequested += OnStreamRequested;
            _vm.StreamStatusChanged += OnStreamStatus;
            _vm.SeekRequested += OnSeekRequested;
            _vm.SpeedRequested += OnSpeedRequested;
            _vm.ExitFullScreenRequested += OnExitFullScreen;
            _vm.NoteFocusRequested += OnNoteFocus;
            _vm.SearchRequested += OnSearch;
            _vm.PlayerMessageRequested += ShowFallback;
            _vm.PropertyChanged += OnVmChanged;
            ShowViewMode(keepPlace: false);
            UpdateColumns();
            if (_vm.PlayingStream is { } s) OnStreamRequested(s, _vm.CurrentTime);
            else if (_vm.Playing is { } v) OnPlayRequested(v.YoutubeId, _vm.CurrentTime, _vm.PlayingFile);
        };
    }

    private void OnVmChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(VideosViewModel.Playing) when _vm?.Playing == null:
                Player.Stop();
                break;
            case nameof(VideosViewModel.ShowNotesPanel) or nameof(VideosViewModel.IsFullscreen):
                UpdateColumns();
                break;
            // another list: from its top (a video going from the list, or new ones coming in, keep the place)
            case nameof(VideosViewModel.Section) or nameof(VideosViewModel.SelectedChannel) or nameof(VideosViewModel.SelectedGroup)
                or nameof(VideosViewModel.SelectedPlaylist) or nameof(VideosViewModel.CurrentTab) or nameof(VideosViewModel.Query)
                or nameof(VideosViewModel.Sort) or nameof(VideosViewModel.GroupBy):
                DescriptionPopup.IsOpen = false;
                Panel()?.SetVerticalOffset(0);
                break;
            case nameof(VideosViewModel.ViewMode):
                ShowViewMode(keepPlace: true);
                break;
        }
    }

    // ----- after 1.6.2: cards, a list, or details -----

    /// <summary>
    /// Makes the rows again in the view's design. With <paramref name="keepPlace"/> the video that was at the top stays in sight
    /// (the same list is twice as long as lines, ten times as long as cards…).
    /// </summary>
    private void ShowViewMode(bool keepPlace)
    {
        if (_vm == null || FindResource("VideoRows") is not VideoRowSelector rows) return;
        var mode = _vm.ViewMode;
        if (rows.Mode == mode && ReferenceEquals(VideoList.ItemTemplateSelector, rows)) return;
        DescriptionPopup.IsOpen = false;
        var top = keepPlace ? TopVideo() : null;
        rows.Mode = mode;
        // (a new selector makes every row again)
        VideoList.ItemTemplateSelector = null;
        VideoList.ItemTemplateSelector = rows;
        if (top == null) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            int index = VideoList.Items.IndexOf(top);
            if (index >= 0) Panel()?.ScrollNear(index, 8);
        });
    }

    /// <summary>The video at the top of the grid (the first one whose row starts in sight, or the one cut by the top edge).</summary>
    private Models.Video? TopVideo()
    {
        if (Panel() is not { } panel) return null;
        Models.Video? best = null;
        double bestTop = double.MaxValue;
        foreach (UIElement child in panel.Children)
        {
            if (child is not FrameworkElement row || VideoList.ItemContainerGenerator.ItemFromContainer(row) is not Models.Video v) continue;
            double y = row.TranslatePoint(new Point(0, 0), panel).Y;
            if (y + row.ActualHeight / 2 < 0 || y > panel.ActualHeight) continue;
            if (y < bestTop) (best, bestTop) = (v, y);
        }
        return best;
    }

    // the details view: a line in sight whose video has no description gets it from YouTube (the page decides when)
    private void OnDetailLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: Models.Video v }) _vm?.WantDescription(v, true);
    }

    private void OnDetailUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: Models.Video v }) _vm?.WantDescription(v, false);
    }

    private void OnDetailDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is Models.Video old) _vm?.WantDescription(old, false);
        if (e.NewValue is Models.Video v && sender is FrameworkElement { IsLoaded: true }) _vm?.WantDescription(v, true);
    }

    /// <summary>The details view's "Full description": the whole of it under its line, its links and times clickable.</summary>
    private void OnFullDescription(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is FrameworkElement { DataContext: Models.Video v } button) OpenDescription(v, button);
    }

    internal void OpenDescription(Models.Video video, UIElement at)
    {
        if (_vm == null) return;
        DescriptionPopup.DataContext = video;
        // a time plays the video from there (the popup goes, the player comes)
        FullDescription.TimeCommand = new CommunityToolkit.Mvvm.Input.RelayCommand<LinkedTime>(time =>
        {
            DescriptionPopup.IsOpen = false;
            _vm?.PlayFromCommand.Execute(time);
        });
        DescriptionPopup.PlacementTarget = at;
        DescriptionPopup.IsOpen = true;
        DescriptionScroll.ScrollToTop();
    }

    private void OnCloseDescription(object sender, RoutedEventArgs e) => DescriptionPopup.IsOpen = false;

    // the list moved: the line the description hangs from may show another video now
    private void OnGridScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.VerticalChange != 0 && DescriptionPopup.IsOpen) DescriptionPopup.IsOpen = false;
    }

    /// <summary>The grid's panel (it only makes the cards in sight).</summary>
    internal TilePanel? Panel() => FindPanel(VideoList);

    private static TilePanel? FindPanel(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is TilePanel panel) return panel;
            if (FindPanel(child) is { } found) return found;
        }
        return null;
    }

    // ----- a video's menu: one for every card -----

    private Models.Video? VideoAt(DependencyObject d) =>
        ItemsControl.ContainerFromElement(VideoList, d) is FrameworkElement c && VideoList.ItemContainerGenerator.ItemFromContainer(c) is Models.Video v ? v : null;

    private void OnVideoRightClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject d || VideoAt(d) is not { } video) return;
        OpenMenu(video, VideoList, PlacementMode.MousePoint);
        e.Handled = true;
    }

    // ----- after 1.6.2: picking several (a card's tick, Ctrl+click, Shift+click; while picking a click picks) -----

    private void OnVideoListMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_vm == null || e.OriginalSource is not DependencyObject d || VideoAt(d) is not { } video) return;
        var (tick, control) = ClickedOn(d);
        // a card's own buttons, a link in a description, a chip: they do their own thing
        if (control) return;
        var mods = Keyboard.Modifiers;
        if ((mods & ModifierKeys.Shift) != 0) _vm.PickRangeTo(video);
        else if (tick || (mods & ModifierKeys.Control) != 0 || _vm.IsPicking) _vm.TogglePick(video);
        else return;
        // (not played; the keys go to the page from the video clicked: Esc lets go, Del deletes, even after the search box)
        e.Handled = true;
        for (var x = d; x != null && !ReferenceEquals(x, VideoList); x = Up(x))
            if (x is ButtonBase { Name: "open" } open) { open.Focus(); break; }
    }

    /// <summary>What a click on a video landed on: its tick, or one of its own controls (a button on it, a link, a chip).</summary>
    private (bool Tick, bool Control) ClickedOn(DependencyObject d)
    {
        for (var x = d; x != null && !ReferenceEquals(x, VideoList); x = Up(x))
        {
            if (x is FrameworkElement { Name: "tick" }) return (true, false);
            if (x is System.Windows.Documents.Hyperlink || x is ButtonBase { Name: not "open" }) return (false, true);
        }
        return (false, false);
    }

    private static DependencyObject? Up(DependencyObject d) =>
        d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);

    /// <summary>The page's video menu, told which video it's about.</summary>
    internal ContextMenu? OpenMenu(Models.Video video, UIElement at, PlacementMode placement)
    {
        if (_vm == null || FindResource("VideoMenu") is not ContextMenu menu) return null;
        menu.Tag = _vm;
        menu.DataContext = video;
        menu.PlacementTarget = at;
        menu.Placement = placement;
        menu.IsOpen = true;
        return menu;
    }

    private void OnLayoutChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LayoutState.Width)) UpdateColumns();
    }

    /// <summary>
    /// The notes column: narrower on small windows, wider on big monitors, gone in theater mode and full screen (then the
    /// video gets everything — in full screen with no margins on a black background).
    /// </summary>
    private void UpdateColumns()
    {
        if (_vm == null) return;
        bool notes = _vm.ShowNotesPanel;
        double width = _layout.Width;
        NotesGap.Width = new GridLength(notes ? (width < 1100 ? 14 : 20) : 0);
        NotesColumn.Width = new GridLength(notes ? (width < 1100 ? 280 : width >= 1800 ? 380 : 330) : 0);
        bool full = _vm.IsFullscreen;
        PlayerArea.Margin = full ? new Thickness(0) : width < 1100 ? new Thickness(16, 0, 16, 12) : new Thickness(24, 0, 24, 16);
        Root.Background = full ? Brushes.Black : null;
    }

    private async void OnPlayRequested(string id, double start, string? file)
    {
        _status = false;
        Fallback.Visibility = Visibility.Collapsed;
        FallbackButton.Visibility = Visibility.Visible;
        Player.IsShown = true;
        if (_vm != null) Player.SetRate(_vm.Speed);
        if (file != null) Player.LoadFile(file, start);
        else Player.Load(id, start);
        // The page takes the keyboard, so Space, J/L, F, T, I work right away.
        _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => { if (!IsKeyboardFocusWithin) Focus(); });
        if (!await Player.EnsureAsync()) ShowFallback("The in-app player isn't available on this PC.");
    }

    /// <summary>Another site's video, played from the site (1.4.11).</summary>
    private async void OnStreamRequested(Services.Downloads.OtherSites.Stream stream, double start)
    {
        _status = false;
        Fallback.Visibility = Visibility.Collapsed;
        FallbackButton.Visibility = Visibility.Visible;
        Player.IsShown = true;
        if (_vm != null) Player.SetRate(_vm.Speed);
        Player.LoadStream(stream, start);
        _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => { if (!IsKeyboardFocusWithin) Focus(); });
        if (!await Player.EnsureAsync()) ShowFallback("The in-app player isn't available on this PC.");
    }

    private bool _status;

    /// <summary>"Getting the video from Dailymotion…" over the video's picture while yt-dlp looks it up; null when done.</summary>
    private void OnStreamStatus(string? message)
    {
        if (message != null)
        {
            _status = true;
            FallbackText.Text = message;
            FallbackButton.Visibility = Visibility.Collapsed;
            Fallback.Visibility = Visibility.Visible;
            Player.IsShown = false;
        }
        else if (_status)
        {
            _status = false;
            Fallback.Visibility = Visibility.Collapsed;
            FallbackButton.Visibility = Visibility.Visible;
        }
    }

    private void OnSeekRequested(double seconds) => Player.Seek(seconds);
    private void OnSpeedRequested(double speed) => Player.SetRate(speed);
    private void OnExitFullScreen() => Player.ExitFullScreen();
    private void OnNoteFocus() => NoteBox.Focus();

    private void OnSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void ShowFallback(string message)
    {
        _status = false;
        FallbackText.Text = message;
        FallbackButton.Visibility = Visibility.Visible;
        Fallback.Visibility = Visibility.Visible;
        Player.IsShown = false;
    }

    /// <summary>
    /// Player keys (while a video is open and you're not typing): Space / K play-pause, J / L ten seconds back / forward,
    /// ← / → five seconds, F full screen, T theater, I mini player, N a note, M mute, Shift+. / Shift+, speed.
    /// Inside the video itself YouTube's own keys work the same way.
    /// </summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
        // the menu key (or Shift+F10) on a card: its menu
        if (!e.Handled && (key == Key.Apps || key == Key.F10 && mods == ModifierKeys.Shift) && e.OriginalSource is FrameworkElement focused
            && VideoList.IsAncestorOf(focused) && VideoAt(focused) is { } video)
        {
            OpenMenu(video, focused, PlacementMode.Bottom);
            e.Handled = true;
            return;
        }
        // after 1.6.2, on the list (not in a text box): Ctrl+A picks every video, Esc lets them go, Del deletes them; on a video,
        // Ctrl+Space (or Space while picking) picks it or lets it go
        if (!e.Handled && _vm is { Playing: null } page && Keyboard.FocusedElement is not TextBoxBase && e.OriginalSource is not TextBoxBase)
        {
            if (key == Key.Space && (mods == ModifierKeys.Control || mods == ModifierKeys.None && page.IsPicking)
                && e.OriginalSource is DependencyObject on && VideoList.IsAncestorOf(on) && VideoAt(on) is { } picked) page.TogglePick(picked);
            else if (key == Key.A && mods == ModifierKeys.Control && page.Visible.Count > 0) page.PickAll();
            else if (key == Key.Escape && mods == ModifierKeys.None && page.IsPicking) page.ClearPick();
            else if (key == Key.Delete && mods == ModifierKeys.None && page.IsPicking) page.DeletePickedCommand.Execute(null);
            else return;
            e.Handled = true;
            return;
        }
        if (_vm?.Playing == null || Keyboard.FocusedElement is TextBoxBase || e.Handled) return;
        if (mods == ModifierKeys.Shift)
        {
            if (key == Key.OemPeriod) { _vm.StepSpeed(+1); e.Handled = true; }
            else if (key == Key.OemComma) { _vm.StepSpeed(-1); e.Handled = true; }
            return;
        }
        if (mods != ModifierKeys.None) return;
        switch (key)
        {
            case Key.Space or Key.K: Player.TogglePlay(); break;
            case Key.J: Player.Skip(-10); break;
            case Key.L: Player.Skip(10); break;
            case Key.Left: Player.Skip(-5); break;
            case Key.Right: Player.Skip(5); break;
            case Key.M: Player.ToggleMute(); break;
            case Key.F: _vm.ToggleFullscreenCommand.Execute(null); break;
            case Key.T: _vm.ToggleTheaterCommand.Execute(null); break;
            case Key.I: _vm.PopOutCommand.Execute(null); break;
            case Key.N:
                if (!_vm.ShowNotesPanel) _vm.IsTheater = false;
                _vm.SetSideTabCommand.Execute("Notes");
                _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () => NoteBox.Focus());
                break;
            default: return;
        }
        e.Handled = true;
    }
}
