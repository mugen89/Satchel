using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Satchel.Core;

/// <summary>
/// Keeps windows on screen when Satchel moves between PCs and monitors (it runs from a flash drive): a window saved on a
/// big monitor is shrunk and moved onto a laptop's screen instead of opening half off it. Works in physical pixels of the
/// monitor the window is on, so mixed DPI setups behave.
/// </summary>
public static class WindowFit
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int Size;
        public RECT Monitor;
        public RECT Work;
        public uint Flags;
    }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, ref RECT rect, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }

    /// <summary>Every monitor: its work area and its whole area, in pixels (2.0.0).</summary>
    public static List<(IntPtr Handle, RECT Work, RECT Monitor)> Monitors()
    {
        var list = new List<(IntPtr, RECT, RECT)>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr hdc, ref RECT rect, IntPtr data) =>
        {
            var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(monitor, ref info)) list.Add((monitor, info.Work, info.Monitor));
            return true;
        }, IntPtr.Zero);
        return list;
    }

    /// <summary>
    /// Moves a window onto another monitor than the one <paramref name="awayFrom"/> is on (the biggest other one), centred in its
    /// work area (2.0.0: a tab's own window goes to the second monitor the first time). False when there's only one monitor.
    /// </summary>
    /// <param name="steps">Windows already put there: this one goes that many steps lower and to the right, so none hides another.</param>
    public static bool CentreOnOtherMonitor(Window window, IntPtr awayFrom, int steps = 0)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return false;
        var mine = MonitorFromWindow(awayFrom != IntPtr.Zero ? awayFrom : hwnd, MonitorDefaultToNearest);
        var others = Monitors().Where(m => m.Handle != mine).OrderByDescending(m => (long)m.Work.Width * m.Work.Height).ToList();
        if (others.Count == 0) return false;
        var work = others[0].Work;
        const uint noSize = 0x0001;
        // onto that monitor first (its size follows that monitor's scale), then centred there
        SetWindowPos(hwnd, IntPtr.Zero, work.Left + 40, work.Top + 40, 0, 0, SwpNoZOrder | SwpNoActivate | noSize);
        if (!GetWindowRect(hwnd, out var r)) return true;
        int w = Math.Min(r.Width, work.Width), h = Math.Min(r.Height, work.Height);
        uint dpi = GetDpiForWindow(hwnd);
        int step = (int)Math.Round(Math.Max(0, steps) * 32 * (dpi > 0 ? dpi : 96) / 96.0);
        int x = Math.Min(work.Left + (work.Width - w) / 2 + step, work.Right - w), y = Math.Min(work.Top + (work.Height - h) / 2 + step, work.Bottom - h);
        SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, SwpNoZOrder | SwpNoActivate);
        return true;
    }

    /// <summary>
    /// WM_GETMINMAXINFO for a window with its own chrome: maximized, it fills its monitor's work area (or the whole monitor, for
    /// full-screen video) instead of overflowing it.
    /// </summary>
    public static void FillOnMaximize(IntPtr hwnd, IntPtr lParam, bool wholeMonitor)
    {
        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero) return;
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return;
        var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
        var area = wholeMonitor ? info.Monitor : info.Work;
        mmi.MaxPosition.X = area.Left - info.Monitor.Left;
        mmi.MaxPosition.Y = area.Top - info.Monitor.Top;
        mmi.MaxSize.X = area.Right - area.Left;
        mmi.MaxSize.Y = area.Bottom - area.Top;
        Marshal.StructureToPtr(mmi, lParam, true);
    }

    /// <summary>Puts a window exactly over its whole monitor (full-screen video).</summary>
    public static void CoverMonitor(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || MonitorOf(hwnd) is not { } m) return;
        SetWindowPos(hwnd, IntPtr.Zero, m.Monitor.Left, m.Monitor.Top, m.Monitor.Width, m.Monitor.Height, 0x0040 /* SWP_SHOWWINDOW */);
    }

    private const uint MonitorDefaultToNearest = 2;
    private const uint SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010;

    /// <summary>The work area (screen minus taskbar) and the full area of the monitor nearest to a window, in pixels.</summary>
    public static (RECT Work, RECT Monitor)? MonitorOf(IntPtr hwnd)
    {
        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero) return null;
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        return GetMonitorInfo(monitor, ref info) ? (info.Work, info.Monitor) : null;
    }

    /// <summary>Pixels per device-independent unit of the window's monitor.</summary>
    public static double Scale(Visual window)
    {
        try { return VisualTreeHelper.GetDpi(window).DpiScaleX; }
        catch { return 1; }
    }

    /// <summary>
    /// Moves the window fully onto its monitor's work area, shrinking it when it's bigger. A window that had to shrink is
    /// centred. Call once the window has a handle (SourceInitialized) and before it's shown, or any time after.
    /// </summary>
    /// <param name="outside">How much of the window may be off the screen on each side (a shadow's room, in units).</param>
    public static void EnsureOnScreen(Window window, double maxFraction = 1.0, bool overTaskbar = false, Thickness outside = default)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || MonitorOf(hwnd) is not { } m || !GetWindowRect(hwnd, out var r)) return;
        // a small window that stays on top may be kept over the taskbar
        var work = Wider(overTaskbar ? m.Monitor : m.Work, outside, Scale(window));
        int maxW = (int)(work.Width * maxFraction), maxH = (int)(work.Height * maxFraction);
        int w = Math.Min(r.Width, maxW), h = Math.Min(r.Height, maxH);
        int x = r.Left, y = r.Top;
        bool shrunk = w < r.Width || h < r.Height;
        if (shrunk)
        {
            x = work.Left + (work.Width - w) / 2;
            y = work.Top + (work.Height - h) / 2;
        }
        else
        {
            x = Math.Clamp(x, work.Left, work.Right - w);
            y = Math.Clamp(y, work.Top, work.Bottom - h);
        }
        if (x == r.Left && y == r.Top && w == r.Width && h == r.Height) return;
        SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, SwpNoZOrder | SwpNoActivate);
    }

    private static RECT Wider(RECT r, Thickness by, double scale) => new()
    {
        Left = r.Left - (int)(by.Left * scale), Top = r.Top - (int)(by.Top * scale), Right = r.Right + (int)(by.Right * scale), Bottom = r.Bottom + (int)(by.Bottom * scale)
    };

    /// <summary>Lowers the window's minimum size when its monitor is smaller (a laptop at 125–150 % scale), so it can always fit.</summary>
    public static void FitMinimumSize(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || MonitorOf(hwnd) is not { } m) return;
        double scale = Scale(window);
        double workW = m.Work.Width / scale, workH = m.Work.Height / scale;
        if (window.MinWidth > workW) window.MinWidth = Math.Max(320, workW);
        if (window.MinHeight > workH) window.MinHeight = Math.Max(240, workH);
    }

    /// <summary>Puts a window in a corner of another window's monitor (pixels from the edges of the work area).</summary>
    public static void PlaceInCorner(Window window, IntPtr nearWindow, int margin = 24)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var r)) return;
        var target = nearWindow != IntPtr.Zero ? nearWindow : hwnd;
        if (MonitorOf(target) is not { } m) return;
        var work = m.Work;
        int w = Math.Min(r.Width, work.Width - margin * 2), h = Math.Min(r.Height, work.Height - margin * 2);
        SetWindowPos(hwnd, IntPtr.Zero, work.Right - w - margin, work.Bottom - h - margin, w, h, SwpNoZOrder | SwpNoActivate);
    }

    /// <summary>
    /// Puts a window where another one was (a window that changes its looks): its corner nearest the screen's corner stays where
    /// it is, so one at the bottom right grows up and to the left.
    /// </summary>
    public static void PlaceOver(Window window, RECT old, Thickness outside = default)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;
        // first onto its monitor (the size may follow that monitor's scale)
        const uint noSize = 0x0001;
        SetWindowPos(hwnd, IntPtr.Zero, old.Left, old.Top, 0, 0, SwpNoZOrder | SwpNoActivate | noSize);
        if (MonitorOf(hwnd) is not { } m || !GetWindowRect(hwnd, out var r)) return;
        var area = Wider(m.Monitor, outside, Scale(window));
        bool right = area.Right - old.Right < old.Left - area.Left, bottom = area.Bottom - old.Bottom < old.Top - area.Top;
        int x = Math.Clamp(right ? old.Right - r.Width : old.Left, area.Left, Math.Max(area.Left, area.Right - r.Width));
        int y = Math.Clamp(bottom ? old.Bottom - r.Height : old.Top, area.Top, Math.Max(area.Top, area.Bottom - r.Height));
        SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SwpNoZOrder | SwpNoActivate | noSize);
    }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT point, uint flags);

    private static RECT? WorkAreaAt(POINT point, uint flags)
    {
        var monitor = MonitorFromPoint(point, flags);
        if (monitor == IntPtr.Zero) return null;
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        return GetMonitorInfo(monitor, ref info) ? info.Work : null;
    }

    /// <summary>2.0.0: a small window centred across the monitor the mouse is on, part of the way down (quick capture).</summary>
    public static void PlaceNearCursor(Window window, double fromTop = 0.24)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var r)) return;
        if (!GetCursorPos(out var p)) p = default;
        if (WorkAreaAt(p, MonitorDefaultToNearest) is not { } work) return;
        int x = work.Left + (work.Width - r.Width) / 2;
        int y = work.Top + Math.Max(0, (int)((work.Height - r.Height) * fromTop));
        SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0, SwpNoZOrder | SwpNoActivate | 0x0001 /* no size */);
    }

    /// <summary>2.0.0: a window in the bottom-right corner of the main monitor (by the tray's clock), so it grows upwards.</summary>
    public static void PlaceByTray(Window window, int margin = 12)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var r)) return;
        if (WorkAreaAt(default, 1 /* MONITOR_DEFAULTTOPRIMARY */) is not { } work) return;
        SetWindowPos(hwnd, IntPtr.Zero, work.Right - r.Width - margin, work.Bottom - r.Height - margin, 0, 0, SwpNoZOrder | SwpNoActivate | 0x0001);
    }

    /// <summary>The window's bounds in pixels.</summary>
    public static RECT? Bounds(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        return hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var r) ? r : null;
    }
}
