using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

// ===== 1.5.11: the scripts you run often, one click away on the dashboard =====

/// <summary>A script on the Scripts widget: its icon, how its last run went at the place shown, running now.</summary>
public sealed partial class ScriptTile : ObservableObject
{
    public ScriptTile(SoftwareItem item, SoftwarePlace? place, bool fileHere, bool isAway = false)
    {
        Item = item;
        Place = place;
        FileHere = fileHere;
        IsAway = isAway;
    }

    public SoftwareItem Item { get; }
    /// <summary>The place whose file it runs with: the one the widget shows (1.5.12), else the one this computer is at.</summary>
    public SoftwarePlace? Place { get; }
    public int Id => Item.Id;
    public string Name => Item.DisplayName;
    /// <summary>Its file is where it should be at this place (or it runs without one).</summary>
    public bool FileHere { get; }
    /// <summary>The widget shows another place than the one this computer is at (1.5.12).</summary>
    public bool IsAway { get; }

    [ObservableProperty] private bool _isRunning;
    /// <summary>"Ran 5 min ago", "Running…", "Not found at Work".</summary>
    [ObservableProperty] private string _status = "";
    /// <summary>Its file isn't here, or its last run here didn't end well.</summary>
    [ObservableProperty] private bool _isWarning;

    public string Tip => (Item.HasPurpose ? $"{Item.DisplayName} — {Item.Purpose.Trim()}" : Item.DisplayName)
                         + (Item.HasPlaceTags ? $"\nFor {Item.PlacesText}" : "")
                         // 1.5.14: its notes too
                         + (Item.NotesTip is { } notes ? "\n\n" + notes : "");

    /// <summary>What it's doing now, or how it went last time at this place.</summary>
    public void Refresh(ScriptRunner? runner)
    {
        IsRunning = runner?.IsRunning(Id) == true;
        if (IsRunning)
        {
            Status = "Running…";
            IsWarning = false;
            return;
        }
        if (!FileHere)
        {
            Status = SoftwareService.PathAt(Item, Place?.Id).Length == 0 ? "No file yet"
                : Place is { IsDrive: true } && SoftwareDrives.RootOf(Place) == null ? $"{Place.Name} isn't plugged in"
                : IsAway ? "Not on this computer" : Place != null ? $"Not found at {Place.Name}" : "File not found";
            IsWarning = true;
            return;
        }
        var at = Place != null ? Item.At(Place.Id) : null;
        DateTime? ranAt = at?.RanAt;
        int? exit = at?.ExitCode;
        // a run this session that this copy (read from the database a moment before) doesn't have yet
        if (Place != null && runner?.RecordOf(Id, Place.Id) is { } record && (ranAt == null || record.At > ranAt))
        {
            ranAt = record.At;
            exit = record.Code;
        }
        // stopped the last time (inside Satchel): say so, not just that it ran
        if (runner?.LastOf(Id) is { WasStopped: true } stopped && (ranAt is not { } started || stopped.Started >= started.AddSeconds(-2)))
        {
            Status = "Stopped " + Format.Relative(stopped.Started);
            IsWarning = false;
            return;
        }
        if (ranAt is { } ran)
        {
            Status = "Ran " + Format.Relative(ran) + (exit is int code && code != 0 ? $" · code {code}" : ""); // (a tile breaks the line before "code", not inside it)
            IsWarning = exit is int failed && failed != 0;
        }
        else
        {
            Status = Item.HasPurpose ? Item.Purpose.Trim() : "Not run here yet";
            IsWarning = false;
        }
    }
}

/// <summary>A place on the Scripts widget's switch (1.5.12): the scripts for it — or every one you picked.</summary>
public sealed partial class ScriptPlaceChip : ObservableObject
{
    public ScriptPlaceChip(SoftwarePlace? place, bool isHere)
    {
        Place = place;
        IsHere = isHere;
    }

    /// <summary>null: every script picked.</summary>
    public SoftwarePlace? Place { get; }
    /// <summary>This computer is at this place.</summary>
    public bool IsHere { get; }
    /// <summary>What's kept for this computer: the place's id, or "all".</summary>
    public string Key => Place?.Id.ToString() ?? "all";
    public string Title => Place?.Name ?? "All";
    public string Icon => Place?.Icon ?? Glyphs.Globe;
    public string Color => Place?.Color ?? "slate";
    public string Tip => Place == null ? "Every script you picked, whichever place it's for"
        : IsHere ? $"{Place.Name}'s scripts — this computer is at {Place.Name}"
        // 1.5.14: a drive's scripts run from it, whatever letter it has here
        : Place.IsDrive ? $"{Place.Name}'s scripts, run from the drive on this computer"
        : $"{Place.Name}'s scripts, run with their files at {Place.Name}";

    [ObservableProperty] private bool _isSelected;
}

/// <summary>
/// Scripts (1.5.11): the scripts from Software you pick, in your order, to run in one click — as tiles with their icons, or as
/// rows. A script runs the way it's set up in Software (in a window, or inside Satchel — its output is in Software, where
/// "Show" on the toast goes), asking first when it should. Scripts not meant for the place shown stay out of sight; 1.5.12:
/// a switch picks the place (Home, Work… or all of them) — the one this computer is at until you pick another, kept for
/// each computer.
/// </summary>
public sealed partial class ScriptsWidget : WidgetViewModel
{
    private readonly ScriptRunner? _runner;
    /// <summary>The place this computer is at (null: not said in Software yet).</summary>
    private SoftwarePlace? _here;

    public ScriptsWidget(DashboardViewModel owner) : base(owner)
    {
        _runner = DashboardViewModel.Service<ScriptRunner>();
        if (_runner != null)
        {
            _runner.Changed += OnRunChanged;
            _runner.Recorded += OnRunRecorded;
        }
    }

    public override string Key => "scripts";
    public override string Title => "Scripts";
    public override string Glyph => Glyphs.Terminal;
    public override string ActionText => "Choose";
    public override bool HasOwnData => true;
    protected override int DefaultCapacity => 30;

    public ObservableCollection<ScriptTile> Items { get; } = [];
    /// <summary>1.5.12: All, then each place — when there are two places or more.</summary>
    public ObservableCollection<ScriptPlaceChip> PlaceChips { get; } = [];
    [ObservableProperty] private string _caption = "";
    /// <summary>Software has scripts to choose from.</summary>
    [ObservableProperty] private bool _hasScripts;

    public bool IsTiles => Owner.Settings.Current.DashboardScriptsLayout != "list";
    public bool HasCaption => Caption.Length > 0;
    /// <summary>The place switch: two places or more, and scripts picked.</summary>
    public bool ShowPlaces => PlaceChips.Count > 0 && !IsEmpty;
    partial void OnCaptionChanged(string value) => OnPropertyChanged(nameof(HasCaption));

    /// <summary>The place shown (null: every script picked).</summary>
    public SoftwarePlace? ShownPlace { get; private set; }

    /// <summary>The chosen scripts' ids, in order.</summary>
    public static List<int> Ids(string? setting) =>
        (setting ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => int.TryParse(s, out var id) ? id : 0).Where(id => id > 0).Distinct().ToList();

    /// <summary>The place picked on a computer ("3", "all"; null: none picked there) from "HOMEPC=3;WORKPC=all".</summary>
    public static string? PickedFor(string? setting, string computer)
    {
        foreach (var pair in (setting ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = pair.IndexOf('=');
            if (eq > 0 && pair[..eq].Equals(computer, StringComparison.OrdinalIgnoreCase)) return pair[(eq + 1)..];
        }
        return null;
    }

    /// <summary>The setting with a computer's pick changed (null: nothing picked there — it shows the place it's at).</summary>
    public static string WithPicked(string? setting, string computer, string? value)
    {
        var pairs = (setting ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p.IndexOf('=') is var eq && eq > 0 && !p[..eq].Equals(computer, StringComparison.OrdinalIgnoreCase)).ToList();
        if (value != null) pairs.Add(computer + "=" + value);
        return string.Join(";", pairs);
    }

    /// <summary>
    /// The place a computer's widget shows: the one picked there (null for "all"), else the place the computer is at (null
    /// when it isn't at one yet — every script then).
    /// </summary>
    public static SoftwarePlace? ShownFor(string? setting, string computer, IReadOnlyList<SoftwarePlace> places, SoftwarePlace? here)
    {
        if (places.Count < 2) return here;
        var picked = PickedFor(setting, computer);
        if (picked == "all") return null;
        if (int.TryParse(picked, out var id) && places.FirstOrDefault(p => p.Id == id) is { } place) return place;
        return here;
    }

    /// <summary>
    /// Where a script runs from (1.5.14): the place shown — or, for a script that's only for a drive, that drive (one plugged
    /// in here first; none plugged in: the tile says so).
    /// </summary>
    private static SoftwarePlace? RunPlace(SoftwareItem s, SoftwarePlace? place, IReadOnlyList<SoftwarePlace> places) =>
        SoftwareService.DriveOf(s, place, places) ?? place;

    private sealed record ScriptsData(List<SoftwareItem> Items, List<SoftwarePlace> Places, SoftwarePlace? Here, SoftwarePlace? Shown, HashSet<int> FileHere, int ScriptCount);

    public override object? Load(AppDbContext db, DashboardData data)
    {
        var ids = Ids(Owner.Settings.Current.DashboardScripts);
        int count = db.SoftwareItems.Count(s => s.Kind == SoftwareKind.Script);
        var items = ids.Count == 0 ? [] : db.SoftwareItems.Where(s => ids.Contains(s.Id) && s.Kind == SoftwareKind.Script).ToList();
        var places = items.Count == 0 ? [] : db.SoftwarePlaces.OrderBy(p => p.SortOrder).ToList();
        // a computer is never at a drive (1.5.14)
        var here = places.FirstOrDefault(p => !p.IsDrive && p.Has(SoftwareService.ThisComputer));
        var shown = ShownFor(Owner.Settings.Current.DashboardScriptsPlace, SoftwareService.ThisComputer, places, here);
        return new ScriptsData(items, places, here, shown, [], count);
    }

    /// <summary>
    /// Whether each script's file is here — at the place shown (1.5.12; with every place shown, at the one this computer is
    /// at) — looked for off the UI thread (a network drive can take a while).
    /// </summary>
    public override async Task<object?> LoadAsync(DashboardData data)
    {
        if (data.Get<ScriptsData>(Key) is not { Items.Count: > 0 } d) return null;
        var place = d.Shown ?? d.Here;
        // 1.5.14: a flash drive's scripts on that drive, at the letter it has on this computer (the drives looked at now)
        var here = await Task.Run(() => d.Items.Where(s =>
        {
            if (ReferenceEquals(s, d.Items[0]) && d.Places.Any(p => p.IsDrive)) SoftwareDrives.Connected(fresh: true);
            var file = SoftwareService.FileAt(s, RunPlace(s, place, d.Places), d.Places);
            return file.Length > 0 ? SoftwareService.Exists(file) : SoftwareService.RunCommandAt(s, file).Length > 0;
        }).Select(s => s.Id).ToHashSet());
        return d with { FileHere = here };
    }

    public override void Update(DashboardData data)
    {
        Items.Clear();
        PlaceChips.Clear();
        var d = data.Get<ScriptsData>(Key);
        _here = d?.Here;
        ShownPlace = d?.Shown;
        HasScripts = d?.ScriptCount > 0;
        OnPropertyChanged(nameof(IsTiles));
        if (d == null || d.Items.Count == 0)
        {
            Caption = "";
            IsEmpty = true;
            OnPropertyChanged(nameof(ShowPlaces));
            return;
        }
        // 1.5.12: the switch — every place, then each one
        if (d.Places.Count > 1)
        {
            PlaceChips.Add(new ScriptPlaceChip(null, false) { IsSelected = d.Shown == null });
            foreach (var p in d.Places) PlaceChips.Add(new ScriptPlaceChip(p, p.Id == d.Here?.Id) { IsSelected = p.Id == d.Shown?.Id });
        }
        var byId = d.Items.ToDictionary(s => s.Id);
        var chosen = Ids(Owner.Settings.Current.DashboardScripts).Where(byId.ContainsKey).Select(id => byId[id]).ToList();
        var shown = chosen.Where(s => d.Shown == null || s.IsFor(d.Shown.Id)).ToList();
        // run with the files at the place shown (every place shown: at the one this computer is at)
        var place = d.Shown ?? d.Here;
        // 1.5.14: a drive shown isn't "away" — its scripts run from it on this computer
        bool away = place is { IsDrive: false } && place.Id != d.Here?.Id;
        foreach (var s in shown.Take(Capacity))
        {
            s.PlaceTags = SoftwareService.PlaceTagsOf(s, d.Places);
            var at = RunPlace(s, place, d.Places);
            // a drive's script isn't "away": the drive is plugged in here, or it isn't
            var tile = new ScriptTile(s, at, d.FileHere.Contains(s.Id), away && at is not { IsDrive: true });
            tile.Refresh(_runner);
            Items.Add(tile);
        }
        var parts = new List<string>();
        int others = chosen.Count - shown.Count;
        if (d.Shown != null && shown.Count == 0) parts.Add($"None of the scripts picked are for {d.Shown.Name} — Choose adds some");
        else if (d.Shown != null && others > 0) parts.Add(others == 1 ? $"1 more isn't meant for {d.Shown.Name}" : $"{others} more aren't meant for {d.Shown.Name}");
        if (away && d.Here != null) parts.Add($"this computer is at {d.Here.Name}");
        // 1.5.14: where the drive shown is
        if (place is { IsDrive: true } drive)
            parts.Add(SoftwareDrives.RootOf(drive) is { } root ? $"{drive.Name} is {root} on this computer" : $"{drive.Name} isn't plugged in");
        var caption = string.Join(" · ", parts);
        Caption = caption.Length > 0 ? char.ToUpper(caption[0]) + caption[1..] : "";
        IsEmpty = false;
        OnPropertyChanged(nameof(ShowPlaces));
    }

    /// <summary>The switch (1.5.12): another place's scripts — kept for this computer (its own place needs no keeping).</summary>
    [RelayCommand]
    private async Task SetPlace(ScriptPlaceChip? chip)
    {
        if (chip == null) return;
        foreach (var c in PlaceChips) c.IsSelected = ReferenceEquals(c, chip);
        var value = chip.Place != null && chip.Place.Id == _here?.Id ? null : chip.Key;
        var setting = WithPicked(Owner.Settings.Current.DashboardScriptsPlace, SoftwareService.ThisComputer, value);
        if (Owner.Settings.Current.DashboardScriptsPlace != setting) Owner.Settings.Current.DashboardScriptsPlace = setting;
        await Owner.RefreshWidgetAsync(this);
    }

    /// <summary>"Ran 5 min ago" moves on.</summary>
    public override void OnClock(DateTime now)
    {
        if (now.Second != 0) return;
        foreach (var t in Items) t.Refresh(_runner);
    }

    private void OnRunChanged(ScriptRun run)
    {
        foreach (var t in Items.Where(t => t.Id == run.ItemId)) t.Refresh(_runner);
    }

    /// <summary>A run (from here or from Software) was kept: the tile's copy shows it.</summary>
    private void OnRunRecorded(int itemId, int placeId, DateTime at, int? code)
    {
        foreach (var t in Items.Where(t => t.Id == itemId))
        {
            t.Item.SetAt(placeId, a => { a.RanAt = at; a.ExitCode = code; });
            t.Refresh(_runner);
        }
    }

    public override void Detach()
    {
        if (_runner == null) return;
        _runner.Changed -= OnRunChanged;
        _runner.Recorded -= OnRunRecorded;
    }

    protected override bool OnAction()
    {
        _ = ChooseAsync();
        return true;
    }

    /// <summary>Runs it the way it's set up in Software; a running one opens in Software instead (its output is there).</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task Run(ScriptTile? tile)
    {
        if (tile == null || _runner == null) return;
        if (tile.IsRunning)
        {
            Owner.Navigator.NavigateTo("Software", tile.Id);
            return;
        }
        try
        {
            // 1.5.12: with its file at the place shown (the tile knows which)
            await _runner.RunAsync(tile.Item, tile.Place);
        }
        catch (Exception ex)
        {
            App.Log("Scripts widget: run", ex);
            Owner.Toasts.Warning($"{tile.Name} couldn't run");
        }
        tile.Refresh(_runner);
    }

    [RelayCommand]
    private void Stop(ScriptTile? tile)
    {
        if (tile != null) _runner?.Stop(tile.Id);
    }

    [RelayCommand]
    private void Open(ScriptTile? tile)
    {
        if (tile != null) Owner.Navigator.NavigateTo("Software", tile.Id);
    }

    [RelayCommand] private Task Choose() => ChooseAsync();

    [RelayCommand] private void AddScript() => Owner.Navigator.NavigateTo("Software", "new-script");

    /// <summary>Which scripts, in which order, as tiles or rows.</summary>
    public async Task ChooseAsync()
    {
        List<SoftwareItem> scripts;
        try
        {
            scripts = await Owner.Store.ListAsync<SoftwareItem>(q => q.Where(s => s.Kind == SoftwareKind.Script).OrderBy(s => s.SortOrder));
            // 1.5.12: which places each is for, beside its name
            var places = await Owner.Store.ListAsync<SoftwarePlace>(q => q.OrderBy(p => p.SortOrder));
            foreach (var s in scripts) s.PlaceTags = SoftwareService.PlaceTagsOf(s, places);
        }
        catch (Exception ex)
        {
            App.Log("Scripts widget: choose", ex);
            return;
        }
        if (scripts.Count == 0)
        {
            Owner.Toasts.Info("Add your scripts in Software first — then pick them here");
            Owner.Navigator.NavigateTo("Software", "new-script");
            return;
        }
        var dialog = new SoftwarePickDialogViewModel("Scripts on the dashboard",
            "Tick the ones to run from here, in the order you want them. Each runs the way it's set up in Software; the switch on the widget shows each place's (Home's, Work's…).",
            scripts, Ids(Owner.Settings.Current.DashboardScripts), "Save", canOrder: true, layout: IsTiles ? "tiles" : "list");
        if (await Owner.Dialogs.ShowAsync(dialog) is not List<int> ids) return;
        Owner.Settings.Current.DashboardScripts = ids.Count == 0 ? "" : "," + string.Join(",", ids) + ",";
        Owner.Settings.Current.DashboardScriptsLayout = dialog.Layout == "list" ? "list" : "tiles";
        OnPropertyChanged(nameof(IsTiles));
        await Owner.RefreshWidgetAsync(this);
    }
}
