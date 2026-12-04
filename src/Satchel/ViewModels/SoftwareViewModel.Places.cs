using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>
/// An entry at one place, in the panel (1.5.10): is it meant for that place, installed there or not, its file there when
/// that isn't the usual one, and when it was last checked or run there.
/// </summary>
public sealed partial class SoftwarePlaceRow : ObservableObject
{
    private readonly SoftwareViewModel _owner;

    public SoftwarePlaceRow(SoftwareViewModel owner, SoftwareItem item, SoftwarePlace place, bool isThis)
    {
        _owner = owner;
        Item = item;
        Place = place;
        IsThis = isThis;
    }

    public SoftwareItem Item { get; }
    public SoftwarePlace Place { get; }
    /// <summary>The place this computer is at.</summary>
    public bool IsThis { get; }
    public string Name => IsThis ? Place.Name + " · this computer" : Place.IsDrive ? $"{Place.Name} · {DriveNow}" : Place.Name;

    /// <summary>1.5.14: "F:" / "not plugged in" for a drive place.</summary>
    private string DriveNow => SoftwareDrives.RootOf(Place) is { } root ? "on " + root + " here" : "not plugged in";

    /// <summary>Meant for this place (an entry is for every place until you leave one out).</summary>
    public bool IsFor
    {
        get => Item.IsFor(Place.Id);
        set
        {
            if (value == IsFor) return;
            var ids = (Item.OnlyAt.Length == 0 ? _owner.Places.Select(p => p.Id) : Item.OnlyAtIds).ToHashSet();
            if (value) ids.Add(Place.Id);
            else ids.Remove(Place.Id);
            // 1.5.12: it's for one place at least (taking the last one away made it "every place" — every switch on again)
            if (!_owner.Places.Any(p => ids.Contains(p.Id)))
            {
                _owner.SayOnePlaceAtLeast(Item, Place);
                // the switch goes back on once the click is over
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(() => OnPropertyChanged(nameof(IsFor)));
                return;
            }
            // every place again: back to "everywhere" (a place added later counts too)
            if (_owner.Places.All(p => ids.Contains(p.Id))) Item.OnlyAt = "";
            else Item.SetOnlyAt(ids);
            OnPropertyChanged();
            OnPropertyChanged(nameof(ChipTip));
        }
    }

    /// <summary>The place's chip at the top of the panel (1.5.12).</summary>
    public string ChipTip => IsFor ? $"For {Place.Name} — click: not for {Place.Name}" : $"Not for {Place.Name} — click: for {Place.Name} too";

    public SoftwareState State => !IsFor ? SoftwareState.NotHere : Item.At(Place.Id)?.Installed switch
    {
        true => SoftwareState.Installed,
        false => SoftwareState.Missing,
        _ => SoftwareState.Unknown
    };

    public bool IsInstalled => State == SoftwareState.Installed;
    public bool IsMissing => State == SoftwareState.Missing;
    public bool IsUnknown => State == SoftwareState.Unknown;

    /// <summary>The file at this place when it isn't the usual one ("" = the usual one).</summary>
    public string Path
    {
        get => Item.At(Place.Id)?.Path ?? "";
        set
        {
            var v = (value ?? "").Trim();
            if (v == Path) return;
            Item.SetAt(Place.Id, a => a.Path = v);
            OnPropertyChanged();
        }
    }

    public string PathPlaceholder => string.IsNullOrWhiteSpace(Item.Path) ? "Its file at " + Place.Name : "The usual file — or another one here";

    /// <summary>"Checked 3 days ago · 2.47.1 · ran yesterday (code 0)".</summary>
    public string Info
    {
        get
        {
            var at = Item.At(Place.Id);
            if (at == null) return "";
            var parts = new List<string>();
            if (at.CheckedAt is { } c) parts.Add("checked " + Format.Relative(c));
            if (at.Version.Length > 0) parts.Add(at.Version);
            if (at.RanAt is { } r) parts.Add($"ran {Format.Relative(r)}" + (at.ExitCode is int code ? $" (code {code})" : ""));
            return string.Join(" · ", parts);
        }
    }

    [RelayCommand] private void SetInstalled() => _owner.SetState(Item, Place, true);
    [RelayCommand] private void SetMissing() => _owner.SetState(Item, Place, false);
    [RelayCommand] private void SetUnknown() => _owner.SetState(Item, Place, null);

    [RelayCommand] private Task PickFile() => _owner.PickFileFor(Item, Place);

    /// <summary>Shows what the entry is like now (after a check, a run, another tick).</summary>
    public void Update()
    {
        foreach (var n in new[] { nameof(IsFor), nameof(State), nameof(IsInstalled), nameof(IsMissing), nameof(IsUnknown), nameof(Info), nameof(PathPlaceholder), nameof(ChipTip), nameof(Name) })
            OnPropertyChanged(n);
        // the path only when it really changed (its box may be the one being typed in)
        OnPropertyChanged(nameof(Path));
    }
}

public sealed partial class SoftwareViewModel
{
    public ObservableCollection<SoftwarePlace> Places { get; } = [];

    /// <summary>The place this computer is at (null: not said yet).</summary>
    [ObservableProperty][NotifyPropertyChangedFor(nameof(HasThisPlace), nameof(NeedsPlace), nameof(ThisPlaceText), nameof(HereName))] private SoftwarePlace? _thisPlace;

    public string ThisComputer => SoftwareService.ThisComputer;
    public bool HasThisPlace => ThisPlace != null;
    /// <summary>There are places, but this computer isn't one of them yet.</summary>
    public bool NeedsPlace => ThisPlace == null;
    public string ThisPlaceText => ThisPlace != null ? $"This computer ({ThisComputer}) is at {ThisPlace.Name}" : $"Which place is this computer ({ThisComputer})?";
    /// <summary>"Home" — or "here" before a place is chosen.</summary>
    public string HereName => ThisPlace?.Name ?? "here";

    /// <summary>Icons for places.</summary>
    public static IReadOnlyList<string> PlaceIcons { get; } =
    [
        Glyphs.Home, Glyphs.Work, Glyphs.Laptop, Glyphs.Monitor, Glyphs.Server, Glyphs.Globe, Glyphs.Education, Glyphs.Car, Glyphs.Airplane, Glyphs.Game,
        Glyphs.Code, Glyphs.Shield, Glyphs.Star, Glyphs.Folder, Glyphs.Usb
    ];

    private async Task LoadPlacesAsync()
    {
        var places = await _store.ListAsync<SoftwarePlace>(q => q.OrderBy(p => p.SortOrder));
        // the first time: Home and Work (rename them, add more, or delete one)
        if (places.Count == 0 && !_settings.Current.SoftwarePlacesMade)
        {
            places =
            [
                new SoftwarePlace { Name = "Home", Icon = Glyphs.Home, Color = "teal", SortOrder = 0 },
                new SoftwarePlace { Name = "Work", Icon = Glyphs.Work, Color = "sky", SortOrder = 1 }
            ];
            await _store.AddRangeAsync(places);
            _settings.Current.SoftwarePlacesMade = true;
        }
        // 1.5.14: the drives plugged in, looked at out of the way (a disk waking up can take a moment)
        if (places.Any(p => p.IsDrive)) await Task.Run(() => SoftwareDrives.Connected(fresh: true));
        Places.Clear();
        foreach (var p in places)
        {
            p.DriveText = SoftwareDrives.Describe(p);
            Places.Add(p);
        }
        // a computer is never at a drive (1.5.14)
        ThisPlace = places.FirstOrDefault(p => !p.IsDrive && p.Has(ThisComputer));
        OnPropertyChanged(nameof(ShowPlaceStates));
        OnPropertyChanged(nameof(ComputerPlaces));
    }

    /// <summary>The places a computer can be at (1.5.14: not the drives).</summary>
    public IReadOnlyList<SoftwarePlace> ComputerPlaces => Places.Where(p => !p.IsDrive).ToList();

    /// <summary>"This computer is at Home": the computer's name moves to that place (from any other).</summary>
    [RelayCommand]
    public async Task SetThisPlace(SoftwarePlace? place)
    {
        if (place == null) return;
        if (place.IsDrive)
        {
            _toasts.Info($"{place.Name} is a drive — its scripts run on whichever computer it's plugged into. Pick where this computer is: {string.Join(", ", ComputerPlaces.Select(p => p.Name))}");
            return;
        }
        var changed = new List<SoftwarePlace>();
        foreach (var p in Places.Where(p => !ReferenceEquals(p, place) && p.Has(ThisComputer)))
        {
            p.RemoveComputer(ThisComputer);
            changed.Add(p);
        }
        place.AddComputer(ThisComputer);
        changed.Add(place);
        await _store.UpdateRangeAsync(changed);
        ThisPlace = place;
        _toasts.Success($"This computer is at {place.Name} now");
        await RefreshHereAsync();
    }

    [RelayCommand]
    private Task AddPlace() => AddPlaceAsync(thisComputer: false);

    /// <summary>A new place; this computer goes there when it had none yet — or when asked (1.5.11: "Change" → a new place).</summary>
    private async Task AddPlaceAsync(bool thisComputer)
    {
        var dialog = new CategoryDialogViewModel("New place", "Where some of your computers are: Home, Work, a laptop you travel with… Each entry can be installed at one and not the other, and a script's file can be somewhere else at each.",
            "Home, Work, Laptop…", PlaceIcons, color: "amber",
            validate: n => Places.Any(p => p.Name.Equals(n, StringComparison.CurrentCultureIgnoreCase)) ? "There's a place with that name already" : null);
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        var place = new SoftwarePlace { Name = dialog.Name, Icon = dialog.Icon, Color = dialog.Color, SortOrder = Places.Count == 0 ? 0 : Places.Max(p => p.SortOrder) + 1 };
        await _store.AddAsync(place);
        Places.Add(place);
        // a new place counts for the entries that are "everywhere" already
        if (ThisPlace == null || thisComputer) await SetThisPlace(place);
        else await RefreshHereAsync();
        OnPropertyChanged(nameof(ShowPlaceStates));
    }

    [RelayCommand]
    private async Task EditPlace(SoftwarePlace? place)
    {
        if (place == null) return;
        var dialog = new CategoryDialogViewModel("Place", "Its name, icon and colour.", "Home, Work, Laptop…", PlaceIcons, place.Name, place.Icon, place.Color, "Delete place",
            n => Places.Any(p => !ReferenceEquals(p, place) && p.Name.Equals(n, StringComparison.CurrentCultureIgnoreCase)) ? "There's a place with that name already" : null);
        var result = await _dialogs.ShowAsync(dialog);
        if (result is "delete")
        {
            await DeletePlace(place);
            return;
        }
        if (result is not true) return;
        place.Name = dialog.Name;
        place.Icon = dialog.Icon;
        place.Color = dialog.Color;
        await _store.UpdateAsync(place);
        await RefreshHereAsync();
    }

    private async Task DeletePlace(SoftwarePlace place)
    {
        if (!await _dialogs.ConfirmAsync($"Delete {place.Name}?", $"What Satchel knows about {place.Name} — what's installed there, scripts' files there — is forgotten. The entries stay.", "Delete", danger: true))
            return;
        await FlushAsync();
        // its ticks and paths go with it; an entry only for this place becomes an entry for every place
        var touched = _all.Where(s => s.At(place.Id) != null || (s.OnlyAt.Length > 0 && s.OnlyAtIds.Contains(place.Id))).ToList();
        foreach (var s in _all)
        {
            if (s.At(place.Id) != null) s.SetAt(place.Id, a => { a.Installed = null; a.Path = ""; a.Version = ""; a.CheckedAt = null; a.RanAt = null; a.ExitCode = null; });
            if (s.OnlyAt.Length > 0 && s.OnlyAtIds.Contains(place.Id)) s.SetOnlyAt(s.OnlyAtIds.Where(i => i != place.Id));
        }
        // one entry in Recently deleted: putting the place back puts back what was known there
        await _store.BinAsync(place, db =>
        {
            if (touched.Count > 0) db.UpdateRange(touched);
            db.Remove(place);
            db.SaveChanges();
        });
        await FlushAsync();
        Places.Remove(place);
        if (ReferenceEquals(ThisPlace, place)) ThisPlace = null;
        await RefreshHereAsync();
        OnPropertyChanged(nameof(ShowPlaceStates));
        _toasts.Info($"{place.Name} deleted");
    }

    // ----- 1.5.14: places that are drives -----

    /// <summary>
    /// "This place is a drive…": pick the drive (a USB flash drive, an external disk) from those plugged in now — it's found by
    /// its serial number and name from then on, whatever its letter — or make it a place of computers again.
    /// </summary>
    [RelayCommand]
    public async Task MakeDrive(SoftwarePlace? place)
    {
        if (place == null) return;
        var drives = await Task.Run(SoftwareDrives.Pickable);
        var options = drives.Select(d => new PickOption(d.Title, d.Line, Glyphs.Usb, d, d.Type == System.IO.DriveType.Removable ? "amber" : "slate")).ToList();
        if (place.IsDrive) options.Add(new PickOption("Not a drive — computers are there", "Like Home or Work: the computers you say are there", Glyphs.Laptop, "computers", "slate"));
        if (options.Count == 0)
        {
            _toasts.Info("No drive is plugged in but the one Windows is on — plug the flash drive in, then try again");
            return;
        }
        var message = $"Pick the drive {place.Name} is. Satchel finds it by its serial number and name, so its scripts run from it on any computer, " +
                      "whatever letter it gets there (E: at home, G: at work…). Paths you saved with the old letter keep working.";
        if (await _dialogs.ShowAsync(new PickDialogViewModel($"Which drive is {place.Name}?", message, options, "Search the drives")) is not PickOption { Value: var picked })
            return;
        if (picked is "computers")
        {
            place.IsDrive = false;
            place.DriveLabel = place.DriveSerial = place.DriveLetters = "";
            place.DriveText = "";
            await _store.UpdateAsync(place);
            _toasts.Info($"{place.Name} is a place of computers again");
        }
        else if (picked is DriveSeen drive)
        {
            place.IsDrive = true;
            place.DriveLabel = drive.Label;
            place.DriveSerial = drive.Serial;
            place.DriveLetters = "";
            // computers aren't at a drive: one that said it was is at no place now
            bool hadThis = ReferenceEquals(ThisPlace, place);
            place.Computers = "";
            if (place.Icon == Glyphs.Home) place.Icon = Glyphs.Usb;
            place.DriveText = SoftwareDrives.Describe(place);
            await _store.UpdateAsync(place);
            if (hadThis) ThisPlace = null;
            _toasts.Success($"{place.Name} is the drive {drive.Title.Trim()} — found by itself on any computer"
                            + (hadThis ? $". This computer was at {place.Name}: say where it is now, at the top of the side panel" : ""));
        }
        OnPropertyChanged(nameof(ComputerPlaces));
        OnPropertyChanged(nameof(ShowPlaceStates));
        await RefreshHereAsync();
    }

    /// <summary>
    /// "Its letter on this computer…": the drive is at a letter you pick here (when it can't be found by itself — another
    /// drive with the same name, a copy of it), or found by itself again.
    /// </summary>
    [RelayCommand]
    public async Task SetDriveLetter(SoftwarePlace? place)
    {
        if (place is not { IsDrive: true }) return;
        var drives = await Task.Run(SoftwareDrives.Pickable);
        var found = SoftwareDrives.FindIn(new SoftwarePlace { IsDrive = true, DriveLabel = place.DriveLabel, DriveSerial = place.DriveSerial }, drives, ThisComputer);
        var name = place.DriveLabel.Length > 0 ? $"“{place.DriveLabel}”" : "its serial number";
        var options = new List<PickOption>
        {
            new("Find it by itself", found != null ? $"By {name} — it's at {found} now" : $"By {name} — not plugged in now", Glyphs.Search, "auto", "teal")
        };
        options.AddRange(drives.Select(d => new PickOption("Always " + d.Root + " on this computer", d.Title.Trim() + " · " + d.Line, Glyphs.Usb, d.Root, "amber")));
        if (await _dialogs.ShowAsync(new PickDialogViewModel($"{place.Name} on this computer ({ThisComputer})",
                "Where its scripts are on this computer. Each computer keeps its own letter; the others still find the drive by itself.", options, "Search")) is not PickOption { Value: string pick })
            return;
        place.SetLetterOn(ThisComputer, pick == "auto" ? "" : SoftwareDrives.Letter(pick));
        place.DriveText = SoftwareDrives.Describe(place);
        await _store.UpdateAsync(place);
        _toasts.Success(pick == "auto" ? $"{place.Name} is found by itself on this computer" : $"{place.Name} is {SoftwareDrives.Letter(pick)} on this computer");
        await RefreshHereAsync();
    }

    /// <summary>The last place an entry is for was switched off (1.5.12): it stays — an entry is for one place at least.</summary>
    public void SayOnePlaceAtLeast(SoftwareItem item, SoftwarePlace place) =>
        _toasts.Info($"{item.DisplayName} is for {place.Name} only — switch another place on first, then {place.Name} off");

    /// <summary>Installed (true), not installed (false) or not known (null) at a place — set by hand.</summary>
    public void SetState(SoftwareItem item, SoftwarePlace place, bool? installed)
    {
        item.SetAt(place.Id, a =>
        {
            a.Installed = installed;
            a.CheckedAt = installed == null ? null : DateTime.Now;
        });
    }
}
