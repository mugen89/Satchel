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
        }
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
        if (_vm?.Playing == null || Keyboard.FocusedElement is TextBoxBase || e.Handled) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;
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
