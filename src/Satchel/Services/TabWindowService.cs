using System.Windows;
using Satchel.Core;
using Satchel.ViewModels;

namespace Satchel.Services;

/// <summary>
/// Tabs in their own windows (2.0.0). A tab's window shows the tab's own page (the main window lets it go meanwhile); the
/// windows remember their places, close while Satchel is locked and open again when it's unlocked (and with Satchel, if they
/// were open when it closed). The shell decides what goes where (<see cref="ShellViewModel.PopOutAsync"/>); this keeps the
/// windows and their places.
/// </summary>
public sealed class TabWindowService
{
    private readonly SettingsService _settings;
    private readonly Dictionary<string, Views.TabWindow> _open = new(StringComparer.OrdinalIgnoreCase);
    private bool _exiting;
    /// <summary>Windows is signing out or shutting down: a window it closes wasn't put back by you.</summary>
    private bool _sessionEnding;

    public TabWindowService(SettingsService settings)
    {
        _settings = settings;
        if (Application.Current is { } app) app.SessionEnding += (_, _) => _sessionEnding = true;
    }

    /// <summary>How many tabs are in their own windows.</summary>
    public int Count => _open.Count;

    public bool IsOut(string key) => _open.ContainsKey(key);

    public Views.TabWindow? WindowOf(string key) => _open.GetValueOrDefault(key);

    public IReadOnlyCollection<Views.TabWindow> Windows => _open.Values;

    /// <summary>You closed a tab's window (its close button, Alt+F4, the taskbar): the tab is back in the main window.</summary>
    public event Action<string>? ClosedByYou;

    /// <summary>The tabs whose windows were open when Satchel was locked or closed: they open again.</summary>
    public IReadOnlyList<string> RememberedOpen => _settings.Current.TabWindows.Where(t => t.Open && t.Key.Length > 0).Select(t => t.Key).ToList();

    /// <summary>Opens the tab's window with its page (the shell has let it go from the main window).</summary>
    /// <param name="activate">False: it opens without taking the keyboard (the windows opening again as Satchel is unlocked).</param>
    public Views.TabWindow Open(ShellViewModel shell, NavItem item, PageViewModel page, Point? dropAt = null, bool activate = true)
    {
        var window = new Views.TabWindow(this, shell, item, page, dropAt) { ShowActivated = activate };
        _open[item.Key] = window;
        WindowPlaces.Opened();
        DataChanges.TabWindowsOpen = true;
        window.Closed += OnClosed;
        SetOpen(item.Key, true);
        window.Show();
        return window;
    }

    /// <summary>Closes a tab's window. remember: it opens again later (Satchel locks or closes).</summary>
    public void Close(string key, bool remember)
    {
        if (!_open.Remove(key, out var window)) return;
        window.Closed -= OnClosed;
        Gone(window);
        if (!remember) SetOpen(key, false);
        // (it keeps its place as it closes)
        window.Close();
    }

    public void CloseAll(bool remember)
    {
        foreach (var key in _open.Keys.ToList()) Close(key, remember);
    }

    /// <summary>Satchel is closing: the windows go, and open again next time.</summary>
    public void CloseForExit()
    {
        _exiting = true;
        CloseAll(remember: true);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (sender is not Views.TabWindow window) return;
        window.Closed -= OnClosed;
        if (!_open.TryGetValue(window.TabKey, out var known) || !ReferenceEquals(known, window)) return;
        _open.Remove(window.TabKey);
        Gone(window);
        // Windows closing it as it signs out isn't you putting the tab back
        if (_sessionEnding || _exiting) return;
        SetOpen(window.TabKey, false);
        ClosedByYou?.Invoke(window.TabKey);
    }

    /// <summary>The window's dialogs and toasts go with it.</summary>
    private void Gone(Views.TabWindow window)
    {
        var services = App.Services;
        (services.GetService(typeof(DialogService)) as DialogService)?.CancelIn(window);
        (services.GetService(typeof(ToastService)) as ToastService)?.DismissIn(window);
        WindowPlaces.Closed(window);
        DataChanges.TabWindowsOpen = _open.Count > 0;
    }

    // ----- places -----

    internal WindowPlacement? PlacementOf(string key) => Entry(key)?.Place;

    internal void SavePlacement(string key, WindowPlacement place)
    {
        Entry(key, create: true)!.Place = place;
        _settings.ScheduleSave();
    }

    private void SetOpen(string key, bool open)
    {
        var entry = Entry(key, create: true)!;
        if (entry.Open == open) return;
        entry.Open = open;
        _settings.ScheduleSave();
    }

    private TabWindowPlacement? Entry(string key, bool create = false)
    {
        var list = _settings.Current.TabWindows;
        var entry = list.FirstOrDefault(t => string.Equals(t.Key, key, StringComparison.OrdinalIgnoreCase));
        if (entry == null && create) list.Add(entry = new TabWindowPlacement { Key = key });
        return entry;
    }

    /// <summary>Every window of Satchel's with pages in it is minimized ("lock when minimized" waits for that).</summary>
    public bool AllMinimized() =>
        Application.Current?.MainWindow is not { WindowState: not WindowState.Minimized } && _open.Values.All(w => w.WindowState == WindowState.Minimized);

    /// <summary>The main window comes forward (something opens there from a tab's window — or Satchel comes back from the tray).</summary>
    public static void ShowMain() => (Application.Current?.MainWindow as MainWindow)?.BringToFront();

    private readonly List<Views.TabWindow> _hidden = [];

    /// <summary>2.0.0: Satchel goes to the tray — the tabs' windows go with the main window (they stay open, out of sight).</summary>
    public void HideAll()
    {
        foreach (var w in _open.Values.Where(w => w.IsVisible))
        {
            _hidden.Add(w);
            w.Hide();
        }
    }

    /// <summary>2.0.0: Satchel is back from the tray — so are the tabs' windows (without taking the keyboard from the main window).</summary>
    public void ShowHidden()
    {
        foreach (var w in _hidden.Where(w => _open.Values.Contains(w)))
        {
            w.ShowActivated = false;
            w.Show();
        }
        _hidden.Clear();
    }

    /// <summary>The tabs' windows out of sight with Satchel in the tray.</summary>
    public int HiddenCount => _hidden.Count(w => _open.Values.Contains(w));
}
