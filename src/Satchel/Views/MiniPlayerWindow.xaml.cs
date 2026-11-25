using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.Views;

/// <summary>
/// The mini player's window: a title bar with the controls, the video, and a note line. It keeps the video's shape while
/// you resize it, remembers where it was, and stays on screen when the monitor setup changes.
/// </summary>
public partial class MiniPlayerWindow : Window
{
    private const double VideoRatio = 16.0 / 9.0;
    private readonly MiniPlayerService _service;
    private bool _placed;

    public MiniPlayerWindow(MiniPlayerService service)
    {
        _service = service;
        InitializeComponent();
        DataContext = service;
        ApplyOnTop(service.OnTop);
        var settings = App.Services.GetRequiredService<SettingsService>();
        ApplyScale(settings.Current.UiScale);
        settings.Changed += OnSettingChanged;
        Closed += (_, _) => settings.Changed -= OnSettingChanged;

        Player.TimeChanged += (time, duration) => _service.Report(time, duration);
        Player.StateChanged += (state, time, duration) => _service.Report(time, duration, state);
        Player.RateChanged += _service.OnRateChanged;
        Player.ErrorOccurred += code => Player.ShowMessage(YouTubePlayer.ErrorText(code));

        SourceInitialized += OnSourceInitialized;
        PreviewKeyDown += OnPreviewKeyDown;
        service.PropertyChanged += OnServiceChanged;
        Closed += (_, _) => service.PropertyChanged -= OnServiceChanged;
    }

    public void Load(string videoId, double start, bool autoplay, double speed, string? localFile = null, Services.Downloads.OtherSites.Stream? stream = null)
    {
        Player.IsShown = true;
        Player.SetRate(speed);
        if (localFile != null) Player.LoadFile(localFile, start, autoplay);
        else if (stream != null) Player.LoadStream(stream, start, autoplay);
        else Player.Load(videoId, start, autoplay);
    }

    public void ApplyOnTop(bool onTop)
    {
        Topmost = onTop;
        // Not on top, it can end up behind other windows: then it gets a taskbar button to find it again.
        ShowInTaskbar = !onTop;
    }

    public void FocusNote() => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
    {
        Activate();
        NoteBox.Focus();
    });

    private void OnSettingChanged(string name)
    {
        if (name == nameof(AppSettings.UiScale)) ApplyScale(App.Services.GetRequiredService<SettingsService>().Current.UiScale);
    }

    /// <summary>The bar and the note line follow Satchel's interface size (the video just fills the rest).</summary>
    private void ApplyScale(double scale)
    {
        var transform = new ScaleTransform(scale, scale);
        Bar.LayoutTransform = transform;
        NoteRow.LayoutTransform = transform;
        BarRow.Height = new GridLength(34 * scale);
        if (WindowChrome.GetWindowChrome(this) is { } chrome) chrome.CaptionHeight = 34 * scale;
    }

    private void OnServiceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MiniPlayerService.IsNoteOpen) || !IsLoaded) return;
        // The note line adds to the window instead of squeezing the video.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            NoteRow.UpdateLayout();
            double row = _service.IsNoteOpen ? NoteRow.ActualHeight : -_lastNoteRowHeight;
            if (_service.IsNoteOpen) _lastNoteRowHeight = NoteRow.ActualHeight;
            if (Math.Abs(row) > 0.5) Height = Math.Max(MinHeight, Height + row);
        });
    }

    private double _lastNoteRowHeight;

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
        if (_placed) return;
        _placed = true;
        if (_service.Placement is { Width: >= 200, Height: >= 120 } p)
        {
            Left = p.Left;
            Top = p.Top;
            Width = p.Width;
            Height = p.Height;
            WindowFit.EnsureOnScreen(this);
        }
        else
        {
            // First time: the bottom-right corner of the screen Satchel is on.
            var main = MiniPlayerService.MainWindow;
            WindowFit.PlaceInCorner(this, main == null ? IntPtr.Zero : new WindowInteropHelper(main).Handle);
        }
    }

    public void SavePlacement()
    {
        if (!IsLoaded || WindowState != WindowState.Normal) return;
        _service.Placement = new WindowPlacement { Left = Left, Top = Top, Width = ActualWidth, Height = ActualHeight };
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBoxBase)
        {
            if (e.Key == Key.Escape) { _service.IsNoteOpen = false; e.Handled = true; }
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        switch (e.Key)
        {
            case Key.Space or Key.K: Player.TogglePlay(); break;
            case Key.J: Player.Skip(-10); break;
            case Key.L: Player.Skip(10); break;
            case Key.Left: Player.Skip(-5); break;
            case Key.Right: Player.Skip(5); break;
            case Key.M: Player.ToggleMute(); break;
            case Key.N: _service.IsNoteOpen = true; FocusNote(); break;
            case Key.Escape when _service.IsNoteOpen: _service.IsNoteOpen = false; break;
            default: return;
        }
        e.Handled = true;
    }

    #region Keep the video's shape while resizing; double-click the bar to go back to Satchel

    private const int WmSizing = 0x0214, WmNcLButtonDblClk = 0x00A3, WmSysCommand = 0x0112;
    private const int ScMaximize = 0xF030;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WmNcLButtonDblClk:
                handled = true;
                _ = _service.Expand();
                break;
            case WmSysCommand when (wParam.ToInt32() & 0xFFF0) == ScMaximize:
                handled = true;
                break;
            case WmSizing:
                KeepRatio(wParam.ToInt32(), lParam);
                handled = true;
                return new IntPtr(1);
        }
        return IntPtr.Zero;
    }

    private void KeepRatio(int edge, IntPtr lParam)
    {
        var r = Marshal.PtrToStructure<RECT>(lParam);
        double scale = WindowFit.Scale(this);
        // Everything that isn't video: the bar and, when open, the note line.
        double chrome = (BarRow.ActualHeight + (NoteRow.IsVisible ? NoteRow.ActualHeight : 0)) * scale;
        int minW = (int)(MinWidth * scale);
        int width = Math.Max(minW, r.Right - r.Left), height = r.Bottom - r.Top;
        // WMSZ_*: which edge or corner is being dragged.
        const int EdgeLeft = 1, EdgeTop = 3, EdgeTopLeft = 4, EdgeTopRight = 5, EdgeBottom = 6, EdgeBottomLeft = 7;
        if (edge is EdgeTop or EdgeBottom)
        {
            // Dragging the top or bottom edge: the height decides, the width follows.
            width = Math.Max(minW, (int)Math.Round((height - chrome) * VideoRatio));
        }
        height = (int)Math.Round(width / VideoRatio + chrome);
        if (edge is EdgeLeft or EdgeTopLeft or EdgeBottomLeft) r.Left = r.Right - width;
        else r.Right = r.Left + width;
        if (edge is EdgeTop or EdgeTopLeft or EdgeTopRight) r.Top = r.Bottom - height;
        else r.Bottom = r.Top + height;
        Marshal.StructureToPtr(r, lParam, false);
    }

    #endregion
}
