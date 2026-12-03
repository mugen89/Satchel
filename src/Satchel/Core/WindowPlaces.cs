using System.Windows;

namespace Satchel.Core;

/// <summary>
/// Satchel's windows with pages in them (2.0.0): the main window and the tabs in their own windows. A dialog or a toast
/// opens in the one you used last.
/// </summary>
public static class WindowPlaces
{
    /// <summary>The tab window you used last, while it's open; null = the main window.</summary>
    public static Window? Current { get; private set; }

    /// <summary>How many tabs are in their own windows (none: everything is as it was with one window).</summary>
    public static int Open { get; private set; }

    public static void Used(Window window) => Current = IsMain(window) ? null : window;

    public static void Opened() => Open++;

    public static void Closed(Window window)
    {
        Open = Math.Max(0, Open - 1);
        if (ReferenceEquals(Current, window)) Current = null;
    }

    public static bool IsMain(Window? window) => window == null || ReferenceEquals(window, Application.Current?.MainWindow);

    /// <summary>2.0.0: Satchel is in the tray — its window was closed and is hidden (and the tabs in their own windows with it).</summary>
    public static bool MainHidden { get; set; }

    /// <summary>2.0.0: toasts shown by the tray's clock while Satchel's windows are hidden (<see cref="Satchel.Views.CornerToastWindow"/>).</summary>
    public static readonly object Corner = new();

    /// <summary>Where a toast shows: by the clock while Satchel is in the tray, else the window you used last (null = the main window).</summary>
    public static object? ToastPlace => MainHidden ? Corner : Current;

    /// <summary>A window as the place of a dialog or a toast: null for the main window.</summary>
    public static object? PlaceOf(Window? window) => IsMain(window) ? null : window;
}
