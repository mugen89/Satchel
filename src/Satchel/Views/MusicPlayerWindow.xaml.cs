using System.ComponentModel;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.Views;

/// <summary>
/// The detached music player's window (1.5.15). Its height follows what's folded out: the player alone is exactly as tall as
/// it needs to be; with Up next open the list takes what you give it. It remembers its place and size, stays on screen when
/// the monitors change, and takes the player's keys while it's the active window.
/// </summary>
public partial class MusicPlayerWindow : Window, IMusicWindow
{
    private const double SmallestQueue = 130, FirstQueue = 250;
    private readonly MusicWindowService _service;
    private double _scale = 1;
    private double _queueHeight = FirstQueue;
    private bool _placed, _fitting;

    public MusicPlayerWindow(MusicWindowService service)
    {
        _service = service;
        InitializeComponent();
        DataContext = service;
        ApplyOnTop(service.OnTop);
        ApplyScale(service.UiScale);
        service.Settings.Changed += OnSettingChanged;
        service.PropertyChanged += OnServiceChanged;
        Closed += (_, _) =>
        {
            service.Settings.Changed -= OnSettingChanged;
            service.PropertyChanged -= OnServiceChanged;
        };
        if (service.Placement is { Width: >= 200 } p)
        {
            Width = p.Width;
            if (p.Height > 0) _queueHeight = Math.Max(SmallestQueue, p.Height);
        }
        SourceInitialized += OnSourceInitialized;
        // however it's closed (its button, Alt+F4), its place is kept
        Closing += (_, _) => SavePlacement();
        PreviewKeyDown += OnPreviewKeyDown;
        // the mouse wheel anywhere on the player is the volume (the list and the options keep theirs)
        PlayerPart.PreviewMouseWheel += (_, e) => Wheel(e);
        Bar.PreviewMouseWheel += (_, e) => Wheel(e);
        PlayerPart.SizeChanged += (_, _) => Fit();
        OptionsPart.SizeChanged += (_, _) => Fit();
        SizeChanged += (_, _) => { if (!_fitting && _service.IsQueueOpen && IsLoaded) _queueHeight = Math.Max(SmallestQueue, ActualHeight - FixedHeight); };
        Loaded += (_, _) => Fit();
    }

    /// <summary>What isn't the list: the bar, the player and the options.</summary>
    private double FixedHeight => (32 + PlayerPart.ActualHeight + PlayerPart.Margin.Top + PlayerPart.Margin.Bottom + (OptionsPart.IsVisible ? OptionsPart.ActualHeight : 0)) * _scale;

    private void Wheel(MouseWheelEventArgs e)
    {
        _service.Player.ChangeVolume(e.Delta > 0 ? 5 : -5);
        e.Handled = true;
    }

    /// <summary>As tall as what's folded out: without the list, exactly that; with it, what the list was given.</summary>
    private void Fit()
    {
        if (!IsLoaded || _fitting || PlayerPart.ActualHeight < 1) return;
        _fitting = true;
        try
        {
            double fixedHeight = Math.Ceiling(FixedHeight);
            bool queue = _service.IsQueueOpen;
            double height = fixedHeight + (queue ? _queueHeight : 0);
            // the limits first open up, then close in: a height outside them is never asked for
            MinHeight = 0;
            MaxHeight = double.PositiveInfinity;
            Height = height;
            MinHeight = queue ? fixedHeight + SmallestQueue : fixedHeight;
            MaxHeight = queue ? double.PositiveInfinity : fixedHeight;
        }
        finally
        {
            _fitting = false;
        }
        // (no list: the height isn't yours to drag, only the width)
    }

    public void ApplyOnTop(bool onTop)
    {
        Topmost = onTop;
        // Not on top, it can end up behind other windows: then it gets a taskbar button to find it again.
        ShowInTaskbar = !onTop;
    }

    private void OnSettingChanged(string name)
    {
        if (name != nameof(AppSettings.UiScale)) return;
        ApplyScale(_service.UiScale);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Fit);
    }

    /// <summary>The player follows Satchel's interface size.</summary>
    private void ApplyScale(double scale)
    {
        _scale = scale;
        RootGrid.LayoutTransform = new ScaleTransform(scale, scale);
        MinWidth = 310 * scale;
        if (WindowChrome.GetWindowChrome(this) is { } chrome) chrome.CaptionHeight = 32 * scale;
    }

    private void OnServiceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MusicWindowService.IsQueueOpen) or nameof(MusicWindowService.IsOptionsOpen) or nameof(MusicWindowService.IsLocked))
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                UpdateLayout();
                Fit();
                KeepOnScreen();
            });
    }

    private void KeepOnScreen()
    {
        if (_placed) WindowFit.EnsureOnScreen(this);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
        if (_placed) return;
        // the height is only known once it's laid out
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            UpdateLayout();
            Fit();
            if (_service.OpensOver is { } old) WindowFit.PlaceOver(this, old);
            else if (_service.Placement is { Width: >= 200 } p)
            {
                Left = p.Left;
                Top = p.Top;
                WindowFit.EnsureOnScreen(this);
            }
            else
            {
                // First time: the bottom-right corner of the screen Satchel is on.
                var main = MusicWindowService.MainWindow;
                WindowFit.PlaceInCorner(this, main == null ? IntPtr.Zero : new WindowInteropHelper(main).Handle);
            }
            _placed = true;
        });
        if (_service.OpensOver is { } over) WindowFit.PlaceOver(this, over);
        else if (_service.Placement is { Width: >= 200 } at)
        {
            Left = at.Left;
            Top = at.Top;
        }
    }

    public void SavePlacement()
    {
        if (!IsLoaded || WindowState != WindowState.Normal || !_placed) return;
        // the height kept is the list's: the rest is always as tall as it needs to be
        _service.Placement = new WindowPlacement { Left = Left, Top = Top, Width = ActualWidth, Height = _queueHeight };
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (MusicKeys.Handle(_service, e)) { e.Handled = true; return; }
        if (Keyboard.Modifiers != ModifierKeys.None || Keyboard.FocusedElement is TextBoxBase or System.Windows.Controls.ComboBox or System.Windows.Controls.ComboBoxItem) return;
        switch (e.Key)
        {
            case Key.Q when !_service.IsLocked: _service.ShowQueue = !_service.ShowQueue; break;
            case Key.O when !_service.IsLocked: _service.ShowOptions = !_service.ShowOptions; break;
            case Key.H when !_service.IsLocked: _service.Player.ShowPlayed = !_service.Player.ShowPlayed; break;
            case Key.Escape when _service.IsQueueOpen || _service.IsOptionsOpen:
                _service.ShowQueue = false;
                _service.ShowOptions = false;
                break;
            default: return;
        }
        e.Handled = true;
    }

    #region Double-click the bar to go back into Satchel; never maximized

    private const int WmNcLButtonDblClk = 0x00A3, WmSysCommand = 0x0112;
    private const int ScMaximize = 0xF030;

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        switch (msg)
        {
            case WmNcLButtonDblClk:
                handled = true;
                Dispatcher.BeginInvoke(_service.Attach);
                break;
            case WmSysCommand when ((int)(wParam.ToInt64() & 0xFFF0)) == ScMaximize:
                handled = true;
                break;
        }
        return IntPtr.Zero;
    }

    #endregion
}
