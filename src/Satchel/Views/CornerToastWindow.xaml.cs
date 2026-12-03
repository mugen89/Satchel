using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.Views;

/// <summary>
/// 2.0.0: while Satchel is in the tray its toasts (a reminder, a timer, mail) show by the clock, in the bottom-right corner of
/// the main screen — on top, without taking the keyboard from the app you're in. The window is there only while it has some.
/// </summary>
public partial class CornerToastWindow : Window
{
    private static ToastService? _toasts;
    private static CornerToastWindow? _window;
    private static bool _closing;
    private readonly ListCollectionView _view;

    private CornerToastWindow(ToastService toasts)
    {
        InitializeComponent();
        _view = new ListCollectionView(toasts.Toasts) { Filter = o => o is ToastViewModel t && ReferenceEquals(t.Place, WindowPlaces.Corner) };
        DataContext = _view;
        var settings = App.Services.GetRequiredService<SettingsService>();
        ApplyScale(settings.Current.UiScale);
        SourceInitialized += (_, _) =>
        {
            // not in Alt+Tab, and a click on a toast doesn't take the keyboard from the app you're in
            var hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLong(hwnd, -20 /* GWL_EXSTYLE */, GetWindowLong(hwnd, -20) | 0x08000000 /* WS_EX_NOACTIVATE */ | 0x80 /* WS_EX_TOOLWINDOW */);
            Place();
        };
        // it grows upwards as toasts come, and shrinks down as they go
        SizeChanged += (_, _) => Place();
        Closed += (_, _) => _view.DetachFromSourceCollection();
    }

    /// <summary>The window now (tests).</summary>
    internal static CornerToastWindow? Shown => _window;

    /// <summary>Its toasts (tests).</summary>
    internal IEnumerable<ToastViewModel> Items => _view.Cast<ToastViewModel>();

    /// <summary>Watches the toasts: a toast for the corner opens the window, the last one gone closes it.</summary>
    public static void Attach(ToastService toasts)
    {
        _toasts = toasts;
        toasts.Toasts.CollectionChanged += OnToastsChanged;
    }

    private static bool AnyHere => _toasts?.Toasts.Any(t => ReferenceEquals(t.Place, WindowPlaces.Corner)) == true;

    private static void OnToastsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_toasts == null) return;
        if (AnyHere && _window == null)
        {
            _window = new CornerToastWindow(_toasts);
            _window.Show();
        }
        else if (!AnyHere && _window != null && !_closing)
        {
            // not while the toasts are telling their lists what changed (its own list would hear it after it let go)
            _closing = true;
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                _closing = false;
                if (_window == null || AnyHere) return;
                var w = _window;
                _window = null;
                w.Close();
            });
        }
    }

    /// <summary>Bottom-right of the main screen: roughly at once (before it shows), to the pixel once Windows knows its new size.</summary>
    private void Place()
    {
        var work = SystemParameters.WorkArea;
        if (ActualWidth > 0)
        {
            Left = work.Right - ActualWidth;
            Top = work.Bottom - ActualHeight;
        }
        else
        {
            Left = work.Right;
            Top = work.Bottom;
        }
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { if (IsVisible) WindowFit.PlaceByTray(this, 0); });
    }

    private void ApplyScale(double scale) =>
        List.LayoutTransform = Math.Abs(scale - 1) < 0.01 ? Transform.Identity : new ScaleTransform(scale, scale);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    private static int GetWindowLong(IntPtr hwnd, int index) => (int)(long)GetWindowLongPtr(hwnd, index);
    private static void SetWindowLong(IntPtr hwnd, int index, int value) => SetWindowLongPtr(hwnd, index, new IntPtr(value));
}
