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

    /// <summary>The window's bounds in pixels.</summary>
    public static RECT? Bounds(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        return hwnd != IntPtr.Zero && GetWindowRect(hwnd, out var r) ? r : null;
    }
}
