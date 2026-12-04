using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;

namespace Satchel.Core;

/// <summary>
/// 2.0.0: what's pinned to the sidebar, for the tabs' own menus ("Pin to the sidebar" / "Unpin from the sidebar"). The
/// shell keeps it up to date and does the pinning.
/// </summary>
public static class PinState
{
    private static HashSet<SidebarPin> _pins = [];

    /// <summary>Goes up whenever the pins change: a menu binds to it to say "Pin" or "Unpin".</summary>
    public static int Version { get; private set; }

    public static event EventHandler<PropertyChangedEventArgs>? StaticPropertyChanged;

    /// <summary>The shell's: pins it, or unpins it (true: pinned now).</summary>
    public static Func<SidebarPin, Task<bool>>? Toggler { get; set; }

    public static bool IsPinned(SidebarPin? pin) => pin != null && _pins.Contains(pin);

    public static void Set(IEnumerable<SidebarPin> pins)
    {
        _pins = [.. pins];
        Version++;
        StaticPropertyChanged?.Invoke(null, new PropertyChangedEventArgs(nameof(Version)));
    }

    /// <summary>For a menu: its item (a note, a board, a spreadsheet, a playlist, a project or a cheat sheet) pinned or unpinned.</summary>
    public static ICommand Toggle { get; } = new RelayCommand<object?>(item =>
    {
        if (SidebarPin.For(item) is { } pin && Toggler is { } toggle) _ = toggle(pin);
    }, item => SidebarPin.For(item) != null);
}
