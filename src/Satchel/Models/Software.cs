using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;

namespace Satchel.Models;

/// <summary>What a Software entry is (1.5.10). Append-only: the numbers are stored.</summary>
public enum SoftwareKind { Program = 0, Library = 1, Script = 2 }

/// <summary>How Satchel finds out whether something is installed at a place (1.5.10). Append-only.</summary>
public enum SoftwareDetect
{
    /// <summary>You tick it yourself.</summary>
    Hand = 0,
    /// <summary>By its name in Windows' list of installed programs.</summary>
    WindowsList = 1,
    /// <summary>A command that ends with code 0 when it's there ("pip show requests").</summary>
    Command = 2,
    /// <summary>Its file is where it should be (a script, a portable program).</summary>
    File = 3
}

/// <summary>Installed at a place or not, as far as Satchel knows.</summary>
public enum SoftwareState { Unknown = 0, Installed = 1, Missing = 2, NotHere = 3 }

/// <summary>
/// An entry at one place (Home, Work…): whether it's installed there, its file there when that differs from the usual one,
/// and the last check and run. Kept as JSON in <see cref="SoftwareItem.PlacesJson"/>.
/// </summary>
public sealed class SoftwareAt
{
    public int Place { get; set; }
    /// <summary>null = not known yet.</summary>
    public bool? Installed { get; set; }
    /// <summary>The file at this place, when it isn't the usual one ("" = the usual one).</summary>
    public string Path { get; set; } = "";
    public string Version { get; set; } = "";
    public DateTime? CheckedAt { get; set; }
    public DateTime? RanAt { get; set; }
    public int? ExitCode { get; set; }
}

/// <summary>
/// A program, a library (a pip / npm / NuGet package, a PowerShell module, a runtime…) or a script on your computers, with
/// what it's for (1.5.10). Programs and libraries can be things every computer must have; scripts know where their file is
/// at each place and can be run from Satchel.
/// </summary>
public partial class SoftwareItem : Entity
{
    [ObservableProperty] private SoftwareKind _kind;
    [ObservableProperty][property: Encrypted] private string _name = "";
    /// <summary>What it's for, in a line.</summary>
    [ObservableProperty][property: Encrypted] private string _purpose = "";
    [ObservableProperty][property: Encrypted] private string _notes = "";
    [ObservableProperty][property: Encrypted] private string _category = "";
    /// <summary>A library's package manager ("pip", "npm"…) or a script's language ("powershell", "python"…); "" = not said.</summary>
    [ObservableProperty] private string _flavor = "";
    [ObservableProperty][property: Encrypted] private string _website = "";
    [ObservableProperty][property: Encrypted] private string _version = "";
    /// <summary>A program's id in winget ("Git.Git"): it can be installed and checked with it.</summary>
    [ObservableProperty][property: Encrypted] private string _wingetId = "";
    /// <summary>Your own install command ("" = the usual one for its kind, when there is one).</summary>
    [ObservableProperty][property: Encrypted] private string _installCommand = "";
    /// <summary>Your own check command: code 0 = installed ("" = the usual one for its kind).</summary>
    [ObservableProperty][property: Encrypted] private string _checkCommand = "";
    /// <summary>Your own update command (1.5.14; "" = the usual one for its kind, when there is one).</summary>
    [ObservableProperty][property: Encrypted] private string _updateCommand = "";
    [ObservableProperty] private SoftwareDetect _detectBy;
    /// <summary>Its name in Windows' list of installed programs when that isn't <see cref="Name"/> ("" = the same).</summary>
    [ObservableProperty][property: Encrypted] private string _detectName = "";
    /// <summary>
    /// The usual file (a script; a portable program's .exe). <c>{Satchel}</c> (Satchel's folder), <c>{Drive}</c> (its drive)
    /// and <c>%VARIABLES%</c> are filled in when it's used, so it keeps working when the drive letter or the user name
    /// changes. A place can have its own (<see cref="SoftwareAt.Path"/>).
    /// </summary>
    [ObservableProperty][property: Encrypted] private string _path = "";
    [ObservableProperty][property: Encrypted] private string _arguments = "";
    /// <summary>Where a script runs ("" = its own folder).</summary>
    [ObservableProperty][property: Encrypted] private string _workingFolder = "";
    /// <summary>Your own way to run it, with {file} and {args} ("" = by its language).</summary>
    [ObservableProperty][property: Encrypted] private string _runWith = "";
    /// <summary>2.0.0: the environment variables a script needs set, typed (names, by commas or spaces) — the ones its file uses are found by themselves.</summary>
    [ObservableProperty][property: Encrypted] private string _variables = "";
    /// <summary>In a console window that stays open (else inside Satchel, with the output beside it).</summary>
    [ObservableProperty] private bool _runInWindow = true;
    [ObservableProperty] private bool _askBeforeRun = true;
    [ObservableProperty] private bool _runAsAdmin;
    /// <summary>Every computer should have it (programs and libraries).</summary>
    [ObservableProperty] private bool _mustHave;
    /// <summary>Only for some places — their ids, ",3,5," ("" = every place).</summary>
    [ObservableProperty] private string _onlyAt = "";
    [ObservableProperty][property: Encrypted] private string _placesJson = "";
    /// <summary>What it needs — other entries' ids as JSON ("[4,9]"): a script's libraries, a library's program.</summary>
    [ObservableProperty][property: Encrypted] private string _usesJson = "";
    /// <summary>Its licence or login in the Vault (a profile).</summary>
    [ObservableProperty] private int? _vaultProfileId;
    /// <summary>Its installer or licence file in the File vault.</summary>
    [ObservableProperty] private int? _vaultFileId;
    /// <summary>A program's own icon (PNG), read from Windows when it was found there.</summary>
    [ObservableProperty][property: Encrypted] private byte[]? _icon;
    /// <summary>A picture of your own for it (1.5.11; PNG, at most 256 px): shown instead of any icon.</summary>
    [ObservableProperty][property: Encrypted] private byte[]? _picture;
    /// <summary>One of Satchel's icons for it (1.5.11; "" = the program's own icon, else its kind's).</summary>
    [ObservableProperty] private string _glyph = "";
    /// <summary>Its icon's colour (1.5.11; a palette key, "" = its kind's).</summary>
    [ObservableProperty] private string _color = "";
    /// <summary>Where to download it — the installer or its download page (1.5.11; "" = none).</summary>
    [ObservableProperty][property: Encrypted] private string _downloadUrl = "";
    /// <summary>Free, open source, paid… (1.5.11; a key of <see cref="SoftwareLicenses"/>, "" = not said).</summary>
    [ObservableProperty] private string _license = "";
    [ObservableProperty] private double _sortOrder;

    // ----- shown by the page (not saved) -----

    /// <summary>Installed at the place you're at, or not.</summary>
    [ObservableProperty][property: NotMapped] private SoftwareState _hereState;
    [ObservableProperty][property: NotMapped] private string _hereText = "";
    /// <summary>The file at the place you're at, filled in ("" = none).</summary>
    [ObservableProperty][property: NotMapped] private string _herePath = "";
    /// <summary>A file was set but isn't there at this place.</summary>
    [ObservableProperty][property: NotMapped] private bool _isPathMissing;
    /// <summary>Must-have status at every place (the Must have view).</summary>
    [ObservableProperty][property: NotMapped] private IReadOnlyList<SoftwarePlaceState> _placeStates = [];
    /// <summary>"Needs: requests, Python" for the list.</summary>
    [ObservableProperty][property: NotMapped] private string _usesText = "";
    [ObservableProperty][property: NotMapped] private bool _isRunning;
    /// <summary>It's the entry open in the panel (its tile is marked).</summary>
    [ObservableProperty][property: NotMapped] private bool _isOpen;
    /// <summary>
    /// 1.5.12: the places it's for, as tags ("Home", "Work") — empty when it's for every place (or there's only one place).
    /// </summary>
    [ObservableProperty][property: NotMapped][NotifyPropertyChangedFor(nameof(HasPlaceTags), nameof(PlacesText))] private IReadOnlyList<SoftwarePlaceTag> _placeTags = [];
    /// <summary>1.5.14: not installed here and it has an install command (a script's Needs shows Install beside it).</summary>
    [ObservableProperty][property: NotMapped] private bool _needsInstall;

    [NotMapped] public bool HasPlaceTags => PlaceTags.Count > 0;

    /// <summary>1.5.14: it has notes (shown when the mouse rests on its row or tile).</summary>
    [NotMapped] public bool HasNotes => !string.IsNullOrWhiteSpace(Notes);

    /// <summary>1.5.14: its notes for a row's tooltip (null = no tooltip), long ones cut short.</summary>
    [NotMapped] public string? NotesTip => HasNotes ? Shorter(Notes.Trim(), 700) : null;

    /// <summary>1.5.14: a tile's tooltip — what it's for (the tile has no room for it), then its notes.</summary>
    [NotMapped] public string TileTip => HasNotes ? Line + "\n\n" + Shorter(Notes.Trim(), 700) : Line;

    private static string Shorter(string text, int max) => text.Length <= max ? text : text[..max].TrimEnd() + "…";
    /// <summary>"Home · Work" ("" = every place).</summary>
    [NotMapped] public string PlacesText => string.Join(" · ", PlaceTags.Select(t => t.Name));

    [NotMapped] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "Untitled " + KindTitle(Kind).ToLowerInvariant() : Name;
    [NotMapped] public string KindName => KindTitle(Kind);
    [NotMapped] public string KindGlyph => GlyphOf(Kind);
    [NotMapped] public bool IsProgram => Kind == SoftwareKind.Program;
    [NotMapped] public bool IsLibrary => Kind == SoftwareKind.Library;
    [NotMapped] public bool IsScript => Kind == SoftwareKind.Script;
    [NotMapped] public bool HasIcon => Icon is { Length: > 0 };
    [NotMapped] public bool HasPicture => Picture is { Length: > 0 };
    [NotMapped] public bool HasGlyph => Glyph.Length > 0;
    [NotMapped] public bool HasColor => Color.Length > 0;
    /// <summary>A picture, an icon or a colour of your own (1.5.11).</summary>
    [NotMapped] public bool HasOwnLook => HasPicture || HasGlyph || HasColor;
    /// <summary>
    /// What its icon shows (1.5.11): "picture" (yours), "glyph" (one of Satchel's icons, on its colour), "own" (the program's
    /// own icon from Windows) or "kind" (its kind's icon).
    /// </summary>
    [NotMapped] public string IconMode => HasPicture ? "picture" : HasGlyph ? "glyph" : HasIcon ? "own" : "kind";
    /// <summary>The icon drawn when there's no picture: yours, else its kind's.</summary>
    [NotMapped] public string TileGlyph => HasGlyph ? Glyph : KindGlyph;
    [NotMapped] public bool HasPurpose => !string.IsNullOrWhiteSpace(Purpose);
    [NotMapped] public bool HasWebsite => !string.IsNullOrWhiteSpace(Website);
    [NotMapped] public bool HasDownload => !string.IsNullOrWhiteSpace(DownloadUrl);
    [NotMapped] public bool HasLicense => SoftwareLicenses.Of(License) != null;
    /// <summary>"Open source", "Paid"… ("" = not said).</summary>
    [NotMapped] public string LicenseName => SoftwareLicenses.Of(License)?.Name ?? "";
    [NotMapped] public string LicenseColor => SoftwareLicenses.Of(License)?.Color ?? "slate";
    [NotMapped] public string LicenseHint => SoftwareLicenses.Of(License)?.Hint ?? "";
    [NotMapped] public string FlavorName => SoftwareFlavors.Name(Kind, Flavor);
    [NotMapped] public bool HasFlavor => Flavor.Length > 0;
    /// <summary>The second line in the list: what it's for, else its kind and flavour.</summary>
    [NotMapped] public string Line => HasPurpose ? Purpose.Trim() : HasFlavor ? FlavorName : KindName;

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayName));
    partial void OnKindChanged(SoftwareKind value)
    {
        foreach (var n in new[] { nameof(KindName), nameof(KindGlyph), nameof(TileGlyph), nameof(IsProgram), nameof(IsLibrary), nameof(IsScript), nameof(DisplayName), nameof(FlavorName), nameof(Line), nameof(TileTip) })
            OnPropertyChanged(n);
    }
    partial void OnNotesChanged(string value)
    {
        OnPropertyChanged(nameof(HasNotes));
        OnPropertyChanged(nameof(NotesTip));
        OnPropertyChanged(nameof(TileTip));
    }
    partial void OnIconChanged(byte[]? value) => LookChanged();
    partial void OnPictureChanged(byte[]? value) => LookChanged();
    partial void OnGlyphChanged(string value) => LookChanged();
    partial void OnColorChanged(string value) => LookChanged();

    private void LookChanged()
    {
        foreach (var n in new[] { nameof(HasIcon), nameof(HasPicture), nameof(HasGlyph), nameof(HasColor), nameof(HasOwnLook), nameof(IconMode), nameof(TileGlyph) })
            OnPropertyChanged(n);
    }
    partial void OnPurposeChanged(string value)
    {
        OnPropertyChanged(nameof(HasPurpose));
        OnPropertyChanged(nameof(Line));
        OnPropertyChanged(nameof(TileTip));
    }
    partial void OnWebsiteChanged(string value) => OnPropertyChanged(nameof(HasWebsite));
    partial void OnDownloadUrlChanged(string value) => OnPropertyChanged(nameof(HasDownload));

    partial void OnLicenseChanged(string value)
    {
        foreach (var n in new[] { nameof(HasLicense), nameof(LicenseName), nameof(LicenseColor), nameof(LicenseHint) }) OnPropertyChanged(n);
    }
    partial void OnFlavorChanged(string value)
    {
        OnPropertyChanged(nameof(FlavorName));
        OnPropertyChanged(nameof(HasFlavor));
        OnPropertyChanged(nameof(Line));
        OnPropertyChanged(nameof(TileTip));
    }

    // ----- places -----

    private List<SoftwareAt>? _places;

    /// <summary>The entry at each place it has been seen or set up at.</summary>
    [NotMapped] public IReadOnlyList<SoftwareAt> Places => _places ??= ParsePlaces(PlacesJson);

    partial void OnPlacesJsonChanged(string value) => _places = null;

    public static List<SoftwareAt> ParsePlaces(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<SoftwareAt>>(json) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>The entry at a place (null when nothing is known there yet).</summary>
    public SoftwareAt? At(int place) => Places.FirstOrDefault(p => p.Place == place);

    /// <summary>Changes the entry at a place (made when missing) and stores the lot again (which saves it).</summary>
    public void SetAt(int place, Action<SoftwareAt> change)
    {
        var list = ParsePlaces(PlacesJson);
        var at = list.FirstOrDefault(p => p.Place == place);
        if (at == null) list.Add(at = new SoftwareAt { Place = place });
        change(at);
        // nothing worth keeping: drop it
        if (at.Installed == null && at.Path.Length == 0 && at.Version.Length == 0 && at.CheckedAt == null && at.RanAt == null) list.Remove(at);
        PlacesJson = list.Count == 0 ? "" : JsonSerializer.Serialize(list);
    }

    /// <summary>Is it meant for this place at all (an entry can be for Work only)?</summary>
    public bool IsFor(int place) => OnlyAt.Length == 0 || OnlyAt.Contains("," + place + ",", StringComparison.Ordinal);

    [NotMapped] public IReadOnlyList<int> OnlyAtIds => OnlyAt.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(s => int.TryParse(s, out var i) ? i : 0).Where(i => i > 0).ToList();

    public void SetOnlyAt(IEnumerable<int> places)
    {
        var ids = places.Distinct().OrderBy(i => i).ToList();
        OnlyAt = ids.Count == 0 ? "" : "," + string.Join(",", ids) + ",";
    }

    // ----- what it needs -----

    [NotMapped] public IReadOnlyList<int> Uses
    {
        get
        {
            if (string.IsNullOrWhiteSpace(UsesJson)) return [];
            try { return JsonSerializer.Deserialize<List<int>>(UsesJson) ?? []; }
            catch (JsonException) { return []; }
        }
    }

    public void SetUses(IEnumerable<int> ids)
    {
        var list = ids.Distinct().Where(i => i > 0 && i != Id).ToList();
        UsesJson = list.Count == 0 ? "" : JsonSerializer.Serialize(list);
    }

    public static string KindTitle(SoftwareKind kind) => kind switch
    {
        SoftwareKind.Library => "Library",
        SoftwareKind.Script => "Script",
        _ => "Program"
    };

    public static string GlyphOf(SoftwareKind kind) => kind switch
    {
        SoftwareKind.Library => Glyphs.Puzzle,
        SoftwareKind.Script => Glyphs.Terminal,
        _ => Glyphs.AppIcon
    };
}

/// <summary>A place an entry is for, as a small tag on its row or tile (1.5.12).</summary>
public sealed record SoftwarePlaceTag(int PlaceId, string Name, string Icon, string Color)
{
    /// <summary>Its tooltip (a StringFormat on ToolTip is ignored: ToolTip isn't a string).</summary>
    public string Tip => "For " + Name;
}

/// <summary>A must-have entry at one place, for the Must have view: "Home ✓", "Work ✗".</summary>
public sealed record SoftwarePlaceState(string Place, SoftwareState State, string Color)
{
    public string Glyph => State switch
    {
        SoftwareState.Installed => Glyphs.Check,
        SoftwareState.Missing => Glyphs.Close,
        SoftwareState.NotHere => Glyphs.Remove,
        _ => Glyphs.Help
    };

    public string Tip => State switch
    {
        SoftwareState.Installed => $"Installed at {Place}",
        SoftwareState.Missing => $"Not installed at {Place}",
        SoftwareState.NotHere => $"Not for {Place}",
        _ => $"Not checked at {Place} yet"
    };
}

/// <summary>
/// A place your computers are (1.5.10): Home, Work… An entry can be installed at one and not the other, and a script's
/// file can be somewhere else at each. Satchel knows which place it's at by the computer's name.
/// </summary>
public partial class SoftwarePlace : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    /// <summary>The computers that are this place (their Windows names, comma-separated).</summary>
    [ObservableProperty][property: Encrypted][NotifyPropertyChangedFor(nameof(SideText))] private string _computers = "";
    [ObservableProperty] private string _color = "teal";
    [ObservableProperty] private string _icon = Glyphs.Home;
    [ObservableProperty] private double _sortOrder;

    // ----- 1.5.14: a place that is a drive (a flash drive you carry), not computers -----

    /// <summary>
    /// The place is a drive — a USB flash drive, an external disk — that goes from computer to computer. Its scripts' files
    /// are found on that drive whatever letter it has on the computer it's plugged into.
    /// </summary>
    [ObservableProperty][NotifyPropertyChangedFor(nameof(SideText), nameof(IsComputers))] private bool _isDrive;
    /// <summary>The drive's name in Windows (its volume label, "DYNAMIC") — how it's found when there's no serial number.</summary>
    [ObservableProperty][property: Encrypted] private string _driveLabel = "";
    /// <summary>The drive's volume serial number ("1A2B-3C4D") — how it's found first ("" = by its name only).</summary>
    [ObservableProperty][property: Encrypted] private string _driveSerial = "";
    /// <summary>A letter of your own for the drive on some computers ("HOMEPC=F:;WORKPC=G:") — used instead of finding it.</summary>
    [ObservableProperty][property: Encrypted] private string _driveLetters = "";
    /// <summary>"F: · plugged in" / "Not plugged in" (worked out by the page, not saved).</summary>
    [ObservableProperty][property: NotMapped][NotifyPropertyChangedFor(nameof(SideText))] private string _driveText = "";

    [NotMapped] public bool IsComputers => !IsDrive;

    /// <summary>The side panel's note beside its name: the drive's letter now, else how many computers are there.</summary>
    [NotMapped] public string SideText => IsDrive ? DriveText : ComputerList.Count switch { 0 => "", 1 => "1 PC", var n => $"{n} PC" };

    /// <summary>The letter set for the drive on a computer ("F:"; "" = found by itself there).</summary>
    public string LetterOn(string computer)
    {
        foreach (var pair in DriveLetters.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = pair.IndexOf('=');
            if (eq > 0 && pair[..eq].Equals(computer, StringComparison.OrdinalIgnoreCase)) return pair[(eq + 1)..].Trim();
        }
        return "";
    }

    /// <summary>Sets (or with "" clears) the drive's letter on a computer; the other computers' letters stay.</summary>
    public void SetLetterOn(string computer, string letter)
    {
        var pairs = DriveLetters.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p.IndexOf('=') is var eq && eq > 0 && !p[..eq].Equals(computer, StringComparison.OrdinalIgnoreCase)).ToList();
        if (letter.Length > 0) pairs.Add(computer + "=" + letter);
        DriveLetters = string.Join(";", pairs);
    }

    [NotMapped] public IReadOnlyList<string> ComputerList => Computers.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public bool Has(string computer) => ComputerList.Contains(computer, StringComparer.OrdinalIgnoreCase);

    public void AddComputer(string computer)
    {
        if (!Has(computer)) Computers = string.Join(",", ComputerList.Append(computer));
    }

    public void RemoveComputer(string computer) =>
        Computers = string.Join(",", ComputerList.Where(c => !c.Equals(computer, StringComparison.OrdinalIgnoreCase)));
}

/// <summary>
/// A category of your own in Software (1.5.12): Development, Utilities, Backups… with an icon and a colour. Entries keep the
/// category's name (<see cref="SoftwareItem.Category"/>), so renaming one renames it on its entries; deleting one leaves its
/// entries without a category. Made the first time from the names in use; a name typed on an entry makes one too.
/// </summary>
public partial class SoftwareCategory : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty] private string _icon = Glyphs.Tag;
    [ObservableProperty] private string _color = "slate";
    [ObservableProperty] private double _sortOrder;

    [NotMapped] public string DisplayName => Name.Trim();

    /// <summary>The same category name (any case, spaces round it ignored).</summary>
    public static bool Same(string? a, string? b) => string.Equals((a ?? "").Trim(), (b ?? "").Trim(), StringComparison.CurrentCultureIgnoreCase);
}

/// <summary>
/// A list of what a task needs (1.5.11): "Edit a video", "Python data work", "A new PC" — programs, libraries and scripts
/// from Software. Made once, it's at hand whenever you do that task again: it shows what's missing at the place you're
/// at, and installs it.
/// </summary>
public partial class SoftwareList : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    /// <summary>What the task is, its steps, where to get things.</summary>
    [ObservableProperty][property: Encrypted] private string _notes = "";
    [ObservableProperty] private string _icon = Glyphs.Checklist;
    [ObservableProperty] private string _color = "teal";
    /// <summary>The entries' ids as JSON ("[4,9]"), in the order they were added.</summary>
    [ObservableProperty][property: Encrypted] private string _itemsJson = "";
    [ObservableProperty] private double _sortOrder;

    [NotMapped] public string DisplayName => string.IsNullOrWhiteSpace(Name) ? "Untitled list" : Name.Trim();

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayName));

    private List<int>? _ids;

    partial void OnItemsJsonChanged(string value) => _ids = null;

    [NotMapped] public IReadOnlyList<int> ItemIds => _ids ??= Parse(ItemsJson);

    private static List<int> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<int>>(json) ?? []; }
        catch (JsonException) { return []; }
    }

    public bool Contains(int id) => ItemIds.Contains(id);

    public void SetItems(IEnumerable<int> ids)
    {
        var list = ids.Where(i => i > 0).Distinct().ToList();
        ItemsJson = list.Count == 0 ? "" : JsonSerializer.Serialize(list);
    }
}

/// <summary>What using something costs (1.5.11): free, open source, paid… — shown as a tag on the entry.</summary>
public static class SoftwareLicenses
{
    public sealed record License(string Key, string Name, string Color, string Hint);

    public static IReadOnlyList<License> All { get; } =
    [
        new("free", "Free", "green", "Costs nothing"),
        new("opensource", "Open source", "teal", "Free, and its code is public"),
        new("freemium", "Freemium", "sky", "Free, with paid extras"),
        new("trial", "Trial", "amber", "Free for a while, then paid"),
        new("paid", "Paid", "orange", "Bought once"),
        new("subscription", "Subscription", "rose", "Paid every month or year"),
        new("company", "Company licence", "slate", "Licensed by your work"),
    ];

    public static License? Of(string? key) => string.IsNullOrEmpty(key) ? null : All.FirstOrDefault(l => l.Key == key);
}

/// <summary>Package managers for libraries and languages for scripts, with their usual commands (1.5.10).</summary>
public static class SoftwareFlavors
{
    /// <summary>
    /// A package manager: how a package ({name}) is installed, checked (code 0 = there) and (1.5.14) updated; "" = no usual
    /// command.
    /// </summary>
    public sealed record Manager(string Key, string Name, string Install, string Check, string Update = "");

    /// <summary>A script language: how a file is run ({file}, {args}), and the extensions that mean it.</summary>
    public sealed record Language(string Key, string Name, string Run, string[] Extensions);

    public static IReadOnlyList<Manager> Managers { get; } =
    [
        new("pip", "Python (pip)", "pip install {name}", "pip show {name}", "pip install --upgrade {name}"),
        new("npm", "Node.js (npm, global)", "npm install -g {name}", "npm ls -g {name} --depth=0", "npm update -g {name}"),
        new("dotnet-tool", ".NET tool", "dotnet tool install -g {name}", "dotnet tool list -g | findstr /i /c:\"{name}\"", "dotnet tool update -g {name}"),
        new("psmodule", "PowerShell module", "powershell -NoProfile -Command \"Install-Module '{name}' -Scope CurrentUser\"",
            "powershell -NoProfile -Command \"if (Get-Module -ListAvailable -Name '{name}') { exit 0 } else { exit 1 }\"",
            "powershell -NoProfile -Command \"Update-Module '{name}'\""),
        new("winget", "winget package", "winget install --id {name} -e", "winget list --id {name} -e", "winget upgrade --id {name} -e"),
        new("choco", "Chocolatey", "choco install {name} -y", "choco list {name} --exact", "choco upgrade {name} -y"),
        new("cargo", "Rust (cargo)", "cargo install {name}", "cargo install --list | findstr /b /c:\"{name} \"", "cargo install --force {name}"),
        new("gem", "Ruby gem", "gem install {name}", "gem list -i {name}", "gem update {name}"),
        new("go", "Go", "go install {name}@latest", "", "go install {name}@latest"),
        new("nuget", "NuGet package", "", ""),
        new("runtime", "Runtime or SDK", "", ""),
        new("other", "Other", "", ""),
    ];

    public static IReadOnlyList<Language> Languages { get; } =
    [
        new("powershell", "PowerShell", "powershell -NoProfile -ExecutionPolicy Bypass -File \"{file}\" {args}", [".ps1"]),
        new("pwsh", "PowerShell 7", "pwsh -NoProfile -ExecutionPolicy Bypass -File \"{file}\" {args}", []),
        new("python", "Python", "python \"{file}\" {args}", [".py", ".pyw"]),
        new("batch", "Batch (cmd)", "\"{file}\" {args}", [".bat", ".cmd"]),
        new("node", "Node.js", "node \"{file}\" {args}", [".js", ".mjs", ".cjs"]),
        new("bash", "Bash", "bash \"{file}\" {args}", [".sh"]),
        new("vbscript", "VBScript", "cscript //nologo \"{file}\" {args}", [".vbs"]),
        new("exe", "Program", "\"{file}\" {args}", [".exe", ".com"]),
        new("other", "Other (opens with its program)", "", []),
    ];

    public static Manager? ManagerOf(string key) => Managers.FirstOrDefault(m => m.Key == key);
    public static Language? LanguageOf(string key) => Languages.FirstOrDefault(l => l.Key == key);

    public static string Name(SoftwareKind kind, string key) => kind switch
    {
        SoftwareKind.Library => ManagerOf(key)?.Name ?? "",
        SoftwareKind.Script => LanguageOf(key)?.Name ?? "",
        _ => ""
    };

    /// <summary>A script's language from its file's extension ("" when unknown).</summary>
    public static string LanguageForFile(string? path)
    {
        var ext = System.IO.Path.GetExtension(path ?? "").ToLowerInvariant();
        return ext.Length == 0 ? "" : Languages.FirstOrDefault(l => l.Extensions.Contains(ext))?.Key ?? "";
    }
}
