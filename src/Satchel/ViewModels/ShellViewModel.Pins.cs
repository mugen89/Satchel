using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>2.0.0: a thing pinned to the sidebar, as the sidebar shows it.</summary>
public sealed partial class PinItem(SidebarPin pin) : ObservableObject
{
    public SidebarPin Pin { get; } = pin;

    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _glyph = pin.Glyph;
    [ObservableProperty] private string? _colorKey;

    /// <summary>On screen now (on either side).</summary>
    [ObservableProperty] private bool _isOpen;

    public bool HasColor => ColorKey != null;

    public string Tooltip => $"{Title} — the {Pin.KindText} (Ctrl+click: beside the open tab)";

    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(Tooltip));
    partial void OnColorKeyChanged(string? value) => OnPropertyChanged(nameof(HasColor));
}

/// <summary>2.0.0: things pinned to the sidebar — a note, a board, a spreadsheet, a playlist, a project or a cheat sheet, one click away.</summary>
public sealed partial class ShellViewModel
{
    /// <summary>What's pinned, in its order — what can be shown (not hidden with the private items, not in the trash).</summary>
    public ObservableCollection<PinItem> Pins { get; } = [];

    public bool HasPins => Pins.Count > 0;

    private PinService? _pinReader;
    private PinService PinReader => _pinReader ??= _services.GetRequiredService<PinService>();
    private int _pinsVersion;
    /// <summary>The pins are being changed from here (they're read again right after, so the setting's own change needn't).</summary>
    private bool _pinsWriting;
    private PageViewModel? _pinWatchMain, _pinWatchSide;
    /// <summary>What was open where, as the marks and the top bar's button last showed it.</summary>
    private (SidebarPin? Left, SidebarPin? Beside, SidebarPin? Active, bool ActivePinned) _pinMarks;

    /// <summary>The tables the pinned things live in: a write to one, and the titles are read again.</summary>
    private static readonly string[] PinTables = ["Notes", "Boards", "Spreadsheets", "MusicPlaylists", "Projects", "CheatSheets", "TagInfos"];

    public bool IsPinned(SidebarPin pin) => _settings.Current.Pins.Contains(pin);

    /// <summary>Pins it to the sidebar (at the end), or unpins it if it's pinned. True: pinned now.</summary>
    public async Task<bool> TogglePinAsync(SidebarPin pin)
    {
        if (_disposed || !pin.IsKnown) return false;
        var list = _settings.Current.Pins.ToList();
        bool pinned = !list.Remove(pin);
        if (pinned) list.Add(pin);
        SetPins(list);
        await RefreshPinsAsync();
        return pinned;
    }

    private void SetPins(List<SidebarPin> list)
    {
        _pinsWriting = true;
        try { _settings.Current.Pins = list; }
        finally { _pinsWriting = false; }
    }

    /// <summary>The pins' titles read again (unlocked, a pinned thing changed, private items shown or hidden…).</summary>
    public async Task RefreshPinsAsync()
    {
        if (_disposed) return;
        int version = ++_pinsVersion;
        var pins = _settings.Current.Pins.Where(p => p.IsKnown).Distinct().ToList();
        PinService.Result? result = null;
        if (pins.Count > 0)
        {
            try { result = await PinReader.ResolveAsync(pins); }
            catch (Exception ex)
            {
                App.Log("Reading the pinned items", ex);
                return;
            }
        }
        if (_disposed || version != _pinsVersion) return;
        // deleted for good: let go
        if (result is { Gone.Count: > 0 } read) SetPins(_settings.Current.Pins.Where(p => !read.Gone.Contains(p)).ToList());
        var shown = new List<(SidebarPin Pin, PinService.Found Found)>();
        foreach (var pin in pins)
        {
            if (result != null && result.Found.TryGetValue(pin, out var found) && !found.Trashed && CanOpen(pin.Page)) shown.Add((pin, found));
        }
        // the rows already there stay (no flicker), in the new order
        for (int i = 0; i < shown.Count; i++)
        {
            var (pin, found) = shown[i];
            int at = -1;
            for (int j = i; j < Pins.Count; j++)
            {
                if (Pins[j].Pin == pin) { at = j; break; }
            }
            PinItem item;
            if (at < 0)
            {
                item = new PinItem(pin);
                Pins.Insert(i, item);
            }
            else
            {
                item = Pins[at];
                if (at != i) Pins.Move(at, i);
            }
            item.Title = found.Title;
            item.Glyph = found.Glyph;
            item.ColorKey = found.ColorKey;
        }
        while (Pins.Count > shown.Count) Pins.RemoveAt(Pins.Count - 1);
        OnPropertyChanged(nameof(HasPins));
        UpdatePinMarks();
    }

    /// <summary>
    /// The pins changed (pinned, unpinned, moved, let go): the tabs' menus hear of it, and writes to the tables pinned things
    /// live in are only listened to while something is pinned.
    /// </summary>
    private void OnPinsSettingChanged()
    {
        if (_disposed) return;
        PinState.Set(_settings.Current.Pins);
        DataChanges.Pinned = _settings.Current.Pins.Count > 0;
        if (!_pinsWriting) _ = RefreshPinsAsync();
    }

    /// <summary>Something was written: if a pinned thing could be among it (renamed, trashed, restored), the titles are read again.</summary>
    private void OnPinsDataChanged(IReadOnlyDictionary<object, HashSet<string>> changes)
    {
        if (_disposed || _settings.Current.Pins.Count == 0) return;
        if (changes.Values.Any(tables => tables.Any(t => PinTables.Contains(t, StringComparer.OrdinalIgnoreCase)))) _ = RefreshPinsAsync();
    }

    // ----- opening -----

    /// <summary>A click on a pin: its tab opens it (Ctrl+click: beside the open tab).</summary>
    [RelayCommand]
    private Task OpenPin(PinItem? item)
    {
        if (item == null || _disposed || !CanOpen(item.Pin.Page)) return Task.CompletedTask;
        if (Keyboard.Modifiers == ModifierKeys.Control) return OpenPinBeside(item);
        return NavigateAsync(item.Pin.Page, item.Pin.Parameter);
    }

    /// <summary>Its tab beside the open one, showing it (two tabs side by side).</summary>
    [RelayCommand]
    private async Task OpenPinBeside(PinItem? item)
    {
        if (item == null || _disposed || !CanOpen(item.Pin.Page)) return;
        // its tab is the one open here: it opens it here (a tab can't be beside itself)
        if (FindNav(item.Pin.Page) is not { CanBeBeside: true } || (SelectedItem?.Key == item.Pin.Page && !IsBeside(item.Pin.Page)))
        {
            await NavigateAsync(item.Pin.Page, item.Pin.Parameter);
            return;
        }
        await OpenBesideAsync(item.Pin.Page, item.Pin.Parameter);
    }

    // ----- unpinning, the order -----

    [RelayCommand]
    private async Task Unpin(PinItem? item)
    {
        if (item != null && IsPinned(item.Pin)) await TogglePinAsync(item.Pin);
    }

    [RelayCommand]
    private Task MovePinUp(PinItem? item) => MovePinAsync(item, -1);

    [RelayCommand]
    private Task MovePinDown(PinItem? item) => MovePinAsync(item, +1);

    /// <summary>One place up or down among the pins on screen (pins hidden now keep theirs).</summary>
    private async Task MovePinAsync(PinItem? item, int by)
    {
        if (item == null || _disposed) return;
        int at = Pins.IndexOf(item);
        int to = at + by;
        if (at < 0 || to < 0 || to >= Pins.Count) return;
        await PlacePinAsync(item.Pin, Pins[to].Pin, after: by > 0);
    }

    /// <summary>A pin dragged onto another: it goes there (the lower half of a row: after it).</summary>
    [RelayCommand]
    private async Task DropOnPin(Behaviors.DropEventArgs? args)
    {
        if (args?.Data is not PinItem moved || args.Target is not PinItem target || ReferenceEquals(moved, target)) return;
        await PlacePinAsync(moved.Pin, target.Pin, after: args.Position.Y > 18); // the lower half of a 36 px row (as the tabs)
    }

    private async Task PlacePinAsync(SidebarPin moved, SidebarPin target, bool after)
    {
        var list = _settings.Current.Pins.ToList();
        if (!list.Remove(moved)) return;
        int at = list.IndexOf(target);
        if (at < 0) return;
        list.Insert(after ? at + 1 : at, moved);
        SetPins(list);
        await RefreshPinsAsync();
    }

    // ----- what's open (the top bar's pin button, the marks on the pins) -----

    /// <summary>What's open where your keys are, if it can be pinned.</summary>
    public SidebarPin? ActivePin => ActivePage?.PinTarget is { IsKnown: true } pin && CanOpen(pin.Page) ? pin : null;

    public bool CanPinActive => ActivePin != null;

    public bool IsActivePinned => ActivePin is { } pin && IsPinned(pin);

    public string PinActiveTip => ActivePin is not { } pin ? ""
        : IsPinned(pin) ? $"Unpin this {pin.KindText} from the sidebar"
        : $"Pin this {pin.KindText} to the sidebar — one click away, under the tabs";

    /// <summary>The top bar's button (and Ctrl+K): what's open pinned, or unpinned.</summary>
    [RelayCommand]
    private async Task TogglePinActive()
    {
        if (ActivePin is { } pin) await TogglePinAsync(pin);
    }

    /// <summary>The pages on screen, or which one has the keys, changed: the marks follow (and the top bar's pin button).</summary>
    private void OnShellChangedForPins(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CurrentPage) or nameof(SidePage) or nameof(ActivePage) or nameof(IsSplit)) WatchPinTargets();
    }

    private void WatchPinTargets()
    {
        Rewatch(ref _pinWatchMain, _disposed ? null : CurrentPage);
        Rewatch(ref _pinWatchSide, _disposed ? null : SidePage);
        UpdatePinMarks();
    }

    private void Rewatch(ref PageViewModel? watched, PageViewModel? page)
    {
        if (ReferenceEquals(watched, page)) return;
        if (watched != null) watched.PropertyChanged -= OnPageChangedForPins;
        watched = page;
        if (page != null) page.PropertyChanged += OnPageChangedForPins;
    }

    /// <summary>
    /// A page on screen changed something: it may show another note, board… now (what a page shows is worked out from what
    /// it has open, so any change is looked at — cheaply — rather than each page saying so).
    /// </summary>
    private void OnPageChangedForPins(object? sender, PropertyChangedEventArgs e)
    {
        if (!_disposed && !PinMarksNow().Equals(_pinMarks)) UpdatePinMarks();
    }

    private (SidebarPin?, SidebarPin?, SidebarPin?, bool) PinMarksNow() =>
        (CurrentPage?.PinTarget, IsSplit ? SidePage?.PinTarget : null, ActivePin, IsActivePinned);

    private void UpdatePinMarks()
    {
        _pinMarks = PinMarksNow();
        foreach (var item in Pins) item.IsOpen = item.Pin == _pinMarks.Left || item.Pin == _pinMarks.Beside;
        OnPropertyChanged(nameof(ActivePin));
        OnPropertyChanged(nameof(CanPinActive));
        OnPropertyChanged(nameof(IsActivePinned));
        OnPropertyChanged(nameof(PinActiveTip));
    }

    /// <summary>As the shell starts (unlocked): the menus can pin, and the pins are read.</summary>
    private Task StartPinsAsync()
    {
        PinState.Toggler = TogglePinAsync;
        PinState.Set(_settings.Current.Pins);
        DataChanges.Pinned = _settings.Current.Pins.Count > 0;
        PropertyChanged += OnShellChangedForPins;
        // (the first tab may be on its way already)
        WatchPinTargets();
        return RefreshPinsAsync();
    }

    private void StopPins()
    {
        if (PinState.Toggler == TogglePinAsync) PinState.Toggler = null;
        PropertyChanged -= OnShellChangedForPins;
        Rewatch(ref _pinWatchMain, null);
        Rewatch(ref _pinWatchSide, null);
        DataChanges.Pinned = false;
        Pins.Clear();
    }
}
