using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>A category of entries in the list (or, 1.5.12, a place), with its rows — and its icon and colour when it has them.</summary>
public sealed record SoftwareGroup(string Title, IReadOnlyList<SoftwareItem> Items, string? Glyph = null, string? Color = null)
{
    public string CountText => Items.Count.ToString();
    public bool HasGlyph => !string.IsNullOrEmpty(Glyph);
}

/// <summary>
/// Software (1.5.10): the programs, libraries and scripts on your computers and what each is for. Places (Home, Work…)
/// keep what's installed where and where a script's file is at each; Satchel knows which place it's at by the computer's
/// name. Programs are found in Windows' list of installed programs, libraries by a command, scripts by their file;
/// scripts run from here (in a window, or inside Satchel with their output beside them).
/// </summary>
public sealed partial class SoftwareViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly LinkService _links;
    private readonly FileVault _vault;
    private readonly ScriptRunner _runner;
    private readonly DispatcherTimer _saveTimer;
    private readonly HashSet<SoftwareItem> _dirty = [];
    private List<SoftwareItem> _all = [];
    private bool _loaded;

    /// <summary>The columns that are saved: a change to one of them is written (the rest are worked out by the page).</summary>
    private static readonly HashSet<string> Saved =
    [
        nameof(SoftwareItem.Kind), nameof(SoftwareItem.Name), nameof(SoftwareItem.Purpose), nameof(SoftwareItem.Notes), nameof(SoftwareItem.Category),
        nameof(SoftwareItem.Flavor), nameof(SoftwareItem.Website), nameof(SoftwareItem.Version), nameof(SoftwareItem.WingetId), nameof(SoftwareItem.InstallCommand),
        nameof(SoftwareItem.CheckCommand), nameof(SoftwareItem.DetectBy), nameof(SoftwareItem.DetectName), nameof(SoftwareItem.Path), nameof(SoftwareItem.Arguments),
        nameof(SoftwareItem.WorkingFolder), nameof(SoftwareItem.RunWith), nameof(SoftwareItem.Variables), nameof(SoftwareItem.RunInWindow), nameof(SoftwareItem.AskBeforeRun),
        nameof(SoftwareItem.RunAsAdmin), nameof(SoftwareItem.MustHave), nameof(SoftwareItem.OnlyAt), nameof(SoftwareItem.PlacesJson), nameof(SoftwareItem.UsesJson),
        nameof(SoftwareItem.VaultProfileId), nameof(SoftwareItem.VaultFileId), nameof(SoftwareItem.Icon), nameof(SoftwareItem.SortOrder),
        nameof(SoftwareItem.Picture), nameof(SoftwareItem.Glyph), nameof(SoftwareItem.Color), nameof(SoftwareItem.DownloadUrl), nameof(SoftwareItem.License),
        nameof(SoftwareItem.UpdateCommand)
    ];

    public SoftwareViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings, LinkService links, FileVault vault,
        ScriptRunner runner)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _links = links;
        _vault = vault;
        // 1.5.11: runs are the runner's — a script started from the dashboard shows here, running, with its output
        _runner = runner;
        _runner.Changed += OnRunChanged;
        _runner.Recorded += OnRunRecorded;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _saveTimer.Tick += async (_, _) => await FlushAsync();
        AllFilter = new SideFilter("all", "Everything", Glyphs.Package);
        ProgramsFilter = new SideFilter("programs", "Programs", Glyphs.AppIcon, SoftwareKind.Program);
        LibrariesFilter = new SideFilter("libraries", "Libraries", Glyphs.Puzzle, SoftwareKind.Library);
        ScriptsFilter = new SideFilter("scripts", "Scripts", Glyphs.Terminal, SoftwareKind.Script);
        MustHaveFilter = new SideFilter("must", "Must have", Glyphs.StarFilled);
        MissingFilter = new SideFilter("missing", "Missing here", Glyphs.Warning);
        UncheckedFilter = new SideFilter("unchecked", "Not checked here", Glyphs.Help);
        // 2.0.0: config files kept with copies from each place
        SettingsFilesFilter = new SideFilter("settings", "Settings files", Glyphs.Sliders);
        // 2.0.0: what Windows starts on this PC, with what each is for
        StartupFilter = new SideFilter("startup", "Starts with Windows", Glyphs.Power);
        // 2.0.0: PATH, the variables, and what scripts need set
        EnvironmentFilter = new SideFilter("environment", "PATH and variables", Glyphs.Braces);
        _selectedFilter = AllFilter;
        AllFilter.IsSelected = true;
    }

    public override string Title => "Software";

    public SideFilter AllFilter { get; }
    public SideFilter ProgramsFilter { get; }
    public SideFilter LibrariesFilter { get; }
    public SideFilter ScriptsFilter { get; }
    public SideFilter MustHaveFilter { get; }
    public SideFilter MissingFilter { get; }
    public SideFilter UncheckedFilter { get; }
    public IReadOnlyList<SideFilter> KindFilters => [AllFilter, ProgramsFilter, LibrariesFilter, ScriptsFilter];
    public IReadOnlyList<SideFilter> SetupFilters => [MustHaveFilter, MissingFilter, UncheckedFilter, SettingsFilesFilter, StartupFilter, EnvironmentFilter];
    public ObservableCollection<SideFilter> CategoryFilters { get; } = [];
    /// <summary>1.5.11: Free, Open source, Paid… — the ones in use.</summary>
    public ObservableCollection<SideFilter> LicenseFilters { get; } = [];
    /// <summary>2.0.0: the open program's keys, in Licences &amp; keys.</summary>
    public ObservableCollection<LicenseKey> SelectedKeys { get; } = [];
    public bool HasSelectedKeys => SelectedKeys.Count > 0;
    /// <summary>Licences &amp; keys can be opened (not a private tab, locked).</summary>
    public bool CanKeepKeys => !PrivacyState.IsTabHidden("Licenses");
    public ObservableCollection<SoftwareGroup> Groups { get; } = [];
    public ObservableCollection<string> CategoryNames { get; } = [];

    public static IReadOnlyList<Choice<string>> LicenseChoices { get; } =
        new[] { new Choice<string>("", "Not said") }.Concat(SoftwareLicenses.All.Select(l => new Choice<string>(l.Key, l.Name + " — " + l.Hint.ToLowerInvariant()))).ToList();

    public static IReadOnlyList<Choice<string>> Managers { get; } = SoftwareFlavors.Managers.Select(m => new Choice<string>(m.Key, m.Name)).ToList();
    public static IReadOnlyList<Choice<string>> Languages { get; } = SoftwareFlavors.Languages.Select(l => new Choice<string>(l.Key, l.Name)).ToList();
    public static IReadOnlyList<Choice<SoftwareDetect>> ProgramDetects { get; } =
    [
        new(SoftwareDetect.WindowsList, "By its name in Windows' list of programs"), new(SoftwareDetect.Command, "By a command"),
        new(SoftwareDetect.File, "By its file (a portable program)"), new(SoftwareDetect.Hand, "I tick it myself")
    ];
    public static IReadOnlyList<Choice<SoftwareDetect>> LibraryDetects { get; } =
    [
        new(SoftwareDetect.Command, "By a command (its package manager's)"), new(SoftwareDetect.WindowsList, "By its name in Windows' list of programs"),
        new(SoftwareDetect.File, "By a file"), new(SoftwareDetect.Hand, "I tick it myself")
    ];

    [ObservableProperty] private SideFilter _selectedFilter;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private SoftwareItem? _selected;

    public bool HasSelection => Selected != null;
    public bool IsEmpty => Groups.Count == 0;

    /// <summary>Why nothing is shown (1.5.12: the place picked, an empty category of yours).</summary>
    public string EmptyViewText =>
        PlaceView is { } place ? $"Nothing for {place.Name} in this view — “Every place” above shows the rest."
        : IsCategoryOpen ? "Nothing in this category yet — New makes an entry in it, or pick it on an entry."
        : "Nothing here in this view.";
    public bool HasAny => _all.Count > 0;
    public string ListTitle => SelectedFilter.Title;
    public int VisibleCount => Groups.Sum(g => g.Items.Count);

    public string ListCaption
    {
        get
        {
            var count = VisibleCount == 1 ? "1 entry" : $"{VisibleCount} entries";
            // 1.5.12: only one place's
            if (PlaceView is { } view) count += " for " + view.Name;
            if (SelectedList == null || ThisPlace is not { } place || VisibleCount == 0) return count;
            // a list: what's missing at this place, at a glance
            var shown = Groups.SelectMany(g => g.Items).ToList();
            int missing = shown.Count(s => s.HereState == SoftwareState.Missing), ready = shown.Count(s => s.HereState == SoftwareState.Installed);
            return count + " · " + (missing == 0 ? $"nothing missing at {place.Name}" : $"{missing} missing at {place.Name}") + (ready > 0 ? $" · {ready} ready" : "");
        }
    }
    /// <summary>The Must have view shows every place's tick on each row.</summary>
    public bool ShowPlaceStates => ReferenceEquals(SelectedFilter, MustHaveFilter) && Places.Count(p => !p.IsDrive) > 1;

    partial void OnSelectedFilterChanged(SideFilter? oldValue, SideFilter newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        newValue.IsSelected = true;
        _settings.Current.SoftwareFilter = newValue.Key;
        Apply();
        OnPropertyChanged(nameof(ListTitle));
        OnPropertyChanged(nameof(ShowPlaceStates));
        OnPropertyChanged(nameof(IsCategoryOpen));
        ListSelectionChanged();
        // 2.0.0: settings files have a view of their own — each file is looked at again as it opens
        if (IsSettingsOpen)
        {
            Selected = null;
            if (_loaded) _ = LookAtSettingsAsync(keep: true);
        }
        // and so has what starts with Windows — read again as it opens
        if (IsStartupOpen)
        {
            Selected = null;
            if (_loaded) _ = LookAtStartupAsync();
        }
        // and PATH and the variables
        if (IsEnvironmentOpen)
        {
            Selected = null;
            if (_loaded) _ = LookAtEnvironmentAsync();
        }
    }

    partial void OnSearchChanged(string value) => Apply();

    partial void OnSelectedChanged(SoftwareItem? oldValue, SoftwareItem? newValue)
    {
        if (oldValue != null) oldValue.IsOpen = false;
        if (newValue != null) newValue.IsOpen = true;
        OnPropertyChanged(nameof(HasSelection));
        RebuildDetail();
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded) await LoadAsync();
        else await RefreshHereAsync();
        // 2.0.0: opened for a program it hasn't read (made elsewhere a moment ago): read them again
        if (parameter is int asked && _all.All(s => s.Id != asked)) await LoadAsync();
        switch (parameter)
        {
            case int id when _all.FirstOrDefault(s => s.Id == id) is { } item:
                if (!Visible(item))
                {
                    Search = "";
                    if (!InPlaceView(item)) SetPlaceView(null);
                    if (!Visible(item)) SelectedFilter = AllFilter;
                }
                Selected = item;
                break;
            case "new-program": await New(SoftwareKind.Program); break;
            case "new-library": await New(SoftwareKind.Library); break;
            case "new-script": await New(SoftwareKind.Script); break;
            case "scan": await Scan(); break;
            // 1.5.11: lists
            case "new-list": await NewList(); break;
            case string key when key.StartsWith("list:", StringComparison.Ordinal) && ListFilters.FirstOrDefault(f => f.Key == key) is { } list:
                Search = "";
                SelectedFilter = list;
                break;
            // 2.0.0: settings files
            case "settings":
                Search = "";
                SelectedFilter = SettingsFilesFilter;
                break;
            case "new-settings":
                SelectedFilter = SettingsFilesFilter;
                await AddSettingsFile();
                break;
            case string fileKey when fileKey.StartsWith("settings:", StringComparison.Ordinal) && int.TryParse(fileKey[9..], out var fileId):
                await OpenSettingsByIdAsync(fileId, null);
                break;
            case string copyKey when copyKey.StartsWith("settings-copy:", StringComparison.Ordinal) && int.TryParse(copyKey[14..], out var copyId):
                await OpenSettingsByIdAsync(null, copyId);
                break;
            // 2.0.0: an installer on the drive (its program)
            case string installerKey when installerKey.StartsWith("installer:", StringComparison.Ordinal) && int.TryParse(installerKey[10..], out var installerId):
                await OpenInstallerAsync(installerId);
                break;
            // 2.0.0: what starts with Windows
            case "startup":
                Search = "";
                SelectedFilter = StartupFilter;
                break;
            case "environment":
                Search = "";
                SelectedFilter = EnvironmentFilter;
                break;
        }
    }

    public override void OnNewShortcut() => _ = IsSettingsOpen ? AddSettingsFile() : New(SelectedFilter.Payload is SoftwareKind k ? k : SoftwareKind.Program);

    public override bool OnEscape()
    {
        if (Selected != null) { Selected = null; return true; }
        if (Search.Length > 0) { Search = ""; return true; }
        return false;
    }

    public override async Task FlushAsync()
    {
        _saveTimer.Stop();
        if (_dirtyLists.Count > 0)
        {
            var lists = _dirtyLists.ToList();
            _dirtyLists.Clear();
            foreach (var l in lists) l.UpdatedAt = DateTime.Now;
            await _store.UpdateRangeAsync(lists);
        }
        if (_dirty.Count == 0) return;
        var batch = _dirty.ToList();
        _dirty.Clear();
        foreach (var s in batch) s.UpdatedAt = DateTime.Now;
        await _store.UpdateRangeAsync(batch);
    }

    public async Task LoadAsync()
    {
        // 2.0.0: what's waiting to be saved first — read again, the same entries are new objects, and the old ones saved beside
        // them made the save fail ("another instance with the same key")
        if (_loaded) await FlushAsync();
        IsLoading = true;
        // the view last open — read before anything below can change the view (and keep that instead)
        var remembered = _settings.Current.SoftwareFilter;
        try
        {
            await LoadPlacesAsync();
            foreach (var old in _all) old.PropertyChanged -= OnItemChanged;
            _all = await _store.ListAsync<SoftwareItem>(q => q.OrderBy(s => s.SortOrder));
            foreach (var s in _all)
            {
                // a script still running inside Satchel (started before this page was made again, or on the dashboard)
                s.IsRunning = _runner.IsRunning(s.Id);
                s.PropertyChanged += OnItemChanged;
            }
            await LoadListsAsync();
            // 2.0.0: programs' installers on the drive
            await LoadInstallersAsync();
            // 2.0.0 (each file here is looked at below, with the rest of this computer)
            await LoadSettingsFilesAsync(look: false);
            // 1.5.12: categories of your own (made from the names in use the first time); the place shown
            await LoadCategoriesAsync();
            RestorePlaceView();
            _loaded = true;
            // the side panel's categories and licences are there before the view last open is looked for among them
            RefreshSide();
            // 1.5.10–1.5.11 kept a category by its name
            if (remembered.StartsWith("cat:", StringComparison.Ordinal) && !int.TryParse(remembered[4..], out _) && CategoryNamed(remembered[4..]) is { } named)
                remembered = "cat:" + named.Id;
            if (KindFilters.Concat(SetupFilters).Concat(ListFilters).Concat(CategoryFilters).Concat(LicenseFilters).FirstOrDefault(f => f.Key == remembered) is { } f
                && !ReferenceEquals(f, SelectedFilter))
            {
#pragma warning disable MVVMTK0034 // set before the first Apply below
                SelectedFilter.IsSelected = false;
                _selectedFilter = f;
                f.IsSelected = true;
#pragma warning restore MVVMTK0034
                OnPropertyChanged(nameof(SelectedFilter));
                OnPropertyChanged(nameof(ListTitle));
                OnPropertyChanged(nameof(ShowPlaceStates));
                OnPropertyChanged(nameof(IsCategoryOpen));
                ListSelectionChanged();
            }
            // kept by its id now (a category), and kept as it is when something above changed the view on the way
            if (_settings.Current.SoftwareFilter != SelectedFilter.Key) _settings.Current.SoftwareFilter = SelectedFilter.Key;
            await RefreshHereAsync();
        }
        finally { IsLoading = false; }
    }

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not SoftwareItem s || e.PropertyName is not { } name || !Saved.Contains(name)) return;
        _dirty.Add(s);
        _saveTimer.Stop();
        _saveTimer.Start();
        if (name is nameof(SoftwareItem.Name)) _links.ItemsChanged();
        // 1.5.12: a category typed on an entry is one of yours from now on (or the one you have, written the same way)
        if (name is nameof(SoftwareItem.Category) && AdoptCategory(s)) return;
        // a new file — or (1.5.14) other places, which can mean a drive's file: look for it again
        if (name is nameof(SoftwareItem.Path) or nameof(SoftwareItem.PlacesJson) or nameof(SoftwareItem.OnlyAt) or nameof(SoftwareItem.Kind)) ForgetFile(s);
        // what the page works out from these
        if (name is nameof(SoftwareItem.Path) or nameof(SoftwareItem.PlacesJson) or nameof(SoftwareItem.OnlyAt) or nameof(SoftwareItem.UsesJson)
            or nameof(SoftwareItem.MustHave) or nameof(SoftwareItem.Kind) or nameof(SoftwareItem.DetectBy) or nameof(SoftwareItem.Flavor))
            Refresh(s);
        if (name is nameof(SoftwareItem.Kind) or nameof(SoftwareItem.Category) or nameof(SoftwareItem.MustHave) or nameof(SoftwareItem.OnlyAt) or nameof(SoftwareItem.License))
        {
            RefreshSide();
            Apply();
        }
        else if (name is nameof(SoftwareItem.PlacesJson) or nameof(SoftwareItem.Path)) RefreshSide();
        if (!ReferenceEquals(s, Selected)) return;
        // the open entry: a new kind changes the whole panel; anything else only updates what's shown (rebuilding the rows
        // would take the cursor out of a box you're typing in)
        if (name is nameof(SoftwareItem.Kind)) RebuildDetail();
        else if (name is nameof(SoftwareItem.UsesJson) or nameof(SoftwareItem.PlacesJson) or nameof(SoftwareItem.OnlyAt) or nameof(SoftwareItem.Flavor)
                 or nameof(SoftwareItem.WingetId) or nameof(SoftwareItem.InstallCommand) or nameof(SoftwareItem.CheckCommand) or nameof(SoftwareItem.DetectName)
                 or nameof(SoftwareItem.UpdateCommand)
                 or nameof(SoftwareItem.DetectBy) or nameof(SoftwareItem.Path) or nameof(SoftwareItem.VaultProfileId) or nameof(SoftwareItem.VaultFileId)
                 or nameof(SoftwareItem.RunWith) or nameof(SoftwareItem.Arguments) or nameof(SoftwareItem.MustHave) or nameof(SoftwareItem.DownloadUrl)
                 or nameof(SoftwareItem.Variables))
            UpdateDetail();
    }

    // ----- what each entry is like here -----

    /// <summary>Works out every entry's state at this place (the files are looked for off the UI thread).</summary>
    private async Task RefreshHereAsync()
    {
        var place = ThisPlace;
        var places = Places.ToList();
        // every entry with a file (a program's too: the list shows when it isn't there)
        var items = _all.Where(s => s.Kind == SoftwareKind.Script || s.DetectBy == SoftwareDetect.File || s.Path.Length > 0 || s.Places.Any(a => a.Path.Length > 0)).ToList();
        // 1.5.14: the drives plugged in now, and each file where it is on this computer (a flash drive's at its letter here) —
        // worked out here, out of the way: finding a file on a drive can mean looking for it (a network drive can take a while)
        bool drives = places.Any(p => p.IsDrive);
        int since = _fileChanges;
        _lookups++;
        Dictionary<SoftwareItem, HereFile> found;
        try
        {
            found = await Task.Run(() =>
            {
                if (drives) SoftwareDrives.Connected(fresh: true);
                return items.ToDictionary(s => s, s =>
                {
                    var path = SoftwareService.FileAt(s, SoftwareService.DriveOf(s, place, places) ?? place, places);
                    return new HereFile(path, path.Length > 0 && SoftwareService.Exists(path));
                });
            });
        }
        finally { _lookups--; }
        // 2.0.0: an entry whose file changed while they were looked for keeps what was found for it since — else a script's
        // path typed meanwhile was shown as "No file yet" until the next look
        foreach (var (s, at) in _fileChangedAt)
        {
            if (at <= since) continue;
            found.Remove(s);
            if (_exists.TryGetValue(s, out var now)) found[s] = now;
        }
        if (_lookups == 0) _fileChangedAt.Clear();
        _exists = found;
        foreach (var p in Places) p.DriveText = SoftwareDrives.Describe(p);
        OnPropertyChanged(nameof(ComputerPlaces));
        // 1.5.12: the places above the list (one added, renamed or deleted, this computer at another)
        RebuildPlaceChips();
        foreach (var s in _all) Refresh(s);
        RefreshSide();
        Apply();
        RebuildDetail();
        // 2.0.0: the settings files here, against their copies (one changed here is kept by itself)
        await LookAtSettingsAsync(keep: true);
        // 2.0.0: what starts with Windows here, against the entries (their files here); PATH, the variables, what scripts need
        await LookAtStartupAsync();
        await LookAtEnvironmentAsync();
    }

    /// <summary>An entry's file on this computer (filled in; 1.5.14: on a drive's letter here) and whether it's there.</summary>
    private sealed record HereFile(string Path, bool There);

    /// <summary>Each entry's file here and whether it was found, the last time it was looked for.</summary>
    private Dictionary<SoftwareItem, HereFile> _exists = [];

    /// <summary>2.0.0: when each entry's file last changed (a count), so a look started before it doesn't put back what it had.</summary>
    private readonly Dictionary<SoftwareItem, int> _fileChangedAt = [];
    private int _fileChanges, _lookups;

    /// <summary>Its file is looked for again, the next time it's needed.</summary>
    private void ForgetFile(SoftwareItem s)
    {
        _exists.Remove(s);
        _fileChangedAt[s] = ++_fileChanges;
    }

    /// <summary>
    /// The file here and whether it's there, as found the last time (all at once off the UI thread) — or, right after its file
    /// changed, looked for now.
    /// </summary>
    private HereFile FileHere(SoftwareItem s, SoftwarePlace? at)
    {
        if (_exists.TryGetValue(s, out var known)) return known;
        var path = SoftwareService.FileAt(s, at, Places);
        var here = new HereFile(path, path.Length > 0 && SoftwareService.Exists(path));
        _exists[s] = here;
        return here;
    }

    /// <summary>State at this place, the file here and what it needs, for one entry.</summary>
    private void Refresh(SoftwareItem s)
    {
        var place = ThisPlace;
        // 1.5.14: a script for a drive runs from it, when it's plugged in here — wherever this computer is
        var drive = SoftwareService.DriveOf(s, place, Places);
        var file = FileHere(s, drive ?? place);
        s.HerePath = file.Path;
        bool hasFile = s.HerePath.Length > 0;
        bool fileHere = hasFile && file.There;
        s.IsPathMissing = hasFile && !fileHere;
        if (s.Kind == SoftwareKind.Script && drive != null && SoftwareDrives.RootOf(drive) is { } root)
        {
            var where = $"{drive.Name} ({root})";
            s.HereState = !hasFile ? SoftwareState.Unknown : fileHere ? SoftwareState.Installed : SoftwareState.Missing;
            s.HereText = !hasFile ? "No file yet" : fileHere ? $"Ready on {where}" : $"Not found on {where}";
        }
        else if (s.Kind == SoftwareKind.Script && drive != null)
        {
            // its drive isn't plugged into this computer: nothing is missing here
            s.IsPathMissing = false;
            s.HereState = SoftwareState.NotHere;
            s.HereText = $"{drive.Name} isn't plugged in";
        }
        else if (s.Kind == SoftwareKind.Script && place != null && !s.IsFor(place.Id))
        {
            // 1.5.12: a script for other places isn't missing here (its file is where it's meant to be)
            s.IsPathMissing = false;
            s.HereState = SoftwareState.NotHere;
            s.HereText = $"Not for {place.Name}";
        }
        else if (s.Kind == SoftwareKind.Script)
        {
            s.HereState = !hasFile ? SoftwareState.Unknown : fileHere ? SoftwareState.Installed : SoftwareState.Missing;
            s.HereText = !hasFile ? "No file yet" : fileHere ? "Ready" : place != null ? $"Not found at {place.Name}" : "File not found";
        }
        else
        {
            s.HereState = StateAt(s, place);
            s.HereText = s.HereState switch
            {
                SoftwareState.Installed => "Installed",
                SoftwareState.Missing => "Not installed",
                SoftwareState.NotHere => place != null ? $"Not for {place.Name}" : "Not for here",
                _ => place == null ? "Which place is this?" : "Not checked"
            };
        }
        // 1.5.14: a script's Needs shows Install beside what isn't installed here
        s.NeedsInstall = s.Kind != SoftwareKind.Script && s.HereState == SoftwareState.Missing && CommandOf(s).Length > 0;
        // ... and the open entry's buttons for them count it again
        if (Selected is { } open && !ReferenceEquals(open, s) && open.Uses.Contains(s.Id)) NeedsChanged();
        // Must have: a tick for each place of computers (1.5.14: a drive isn't checked — no computer is at it)
        s.PlaceStates = Places.Where(p => !p.IsDrive).Select(p => new SoftwarePlaceState(p.Name, StateAt(s, p), p.Color)).ToList();
        // 1.5.12: which places it's for, on its row and tile
        var tags = SoftwareService.PlaceTagsOf(s, Places);
        if (!tags.SequenceEqual(s.PlaceTags)) s.PlaceTags = tags;
        var names = s.Uses.Select(id => _all.FirstOrDefault(x => x.Id == id)?.DisplayName).OfType<string>().ToList();
        s.UsesText = names.Count == 0 ? "" : "Needs " + string.Join(", ", names);
    }

    private static SoftwareState StateAt(SoftwareItem s, SoftwarePlace? place)
    {
        if (place == null) return SoftwareState.Unknown;
        if (!s.IsFor(place.Id)) return SoftwareState.NotHere;
        return s.At(place.Id)?.Installed switch { true => SoftwareState.Installed, false => SoftwareState.Missing, _ => SoftwareState.Unknown };
    }

    // ----- the side panel and the list -----

    private void RefreshSide()
    {
        AllFilter.Count = _all.Count;
        ProgramsFilter.Count = _all.Count(s => s.Kind == SoftwareKind.Program);
        LibrariesFilter.Count = _all.Count(s => s.Kind == SoftwareKind.Library);
        ScriptsFilter.Count = _all.Count(s => s.Kind == SoftwareKind.Script);
        MustHaveFilter.Count = _all.Count(s => s.MustHave);
        MissingFilter.Count = _all.Count(IsMissingHere);
        UncheckedFilter.Count = ThisPlace == null ? 0 : _all.Count(s => s.Kind != SoftwareKind.Script && s.HereState == SoftwareState.Unknown);
        var selectedKey = SelectedFilter.Key;
        // 1.5.12: your categories — the empty ones too (made, not used yet)
        RefreshCategoryFilters(selectedKey);
        // 1.5.11: by licence — the ones in use, in their usual order
        LicenseFilters.Clear();
        foreach (var lic in SoftwareLicenses.All)
        {
            int n = _all.Count(s => s.License == lic.Key);
            if (n == 0) continue;
            var f = new SideFilter("lic:" + lic.Key, lic.Name, Glyphs.Tag, lic.Key, lic.Color) { Count = n };
            LicenseFilters.Add(f);
#pragma warning disable MVVMTK0034 // as for the categories
            if (f.Key == selectedKey && !ReferenceEquals(f, SelectedFilter)) { _selectedFilter = f; f.IsSelected = true; }
#pragma warning restore MVVMTK0034
        }
        if (selectedKey.StartsWith("lic:", StringComparison.Ordinal) && LicenseFilters.All(f => f.Key != selectedKey)) SelectedFilter = AllFilter;
        // the category box offers your categories (1.5.12: no longer the built-in suggestions too — delete one and it's gone)
        NameList.Sync(CategoryNames, Categories.Select(c => c.DisplayName).Where(c => c.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase).ToList());
        CountLists();
        OnPropertyChanged(nameof(HasAny));
        OnPropertyChanged(nameof(MissingHereCount));
        OnPropertyChanged(nameof(CanInstallMissing));
        OnPropertyChanged(nameof(InstallMissingText));
    }

    /// <summary>
    /// The categories 1.5.10 and 1.5.11 offered; since 1.5.12 they're only where a category of that name gets its icon from
    /// (<see cref="CategoryLook"/>).
    /// </summary>
    public static IReadOnlyList<string> DefaultCategories { get; } =
        ["Development", "Browsers", "Utilities", "Media", "Office", "Communication", "Security", "Drivers", "Games", "Backups", "Maintenance"];

    /// <summary>A must-have that isn't installed at this place (or a script whose file isn't here).</summary>
    private bool IsMissingHere(SoftwareItem s) =>
        s.Kind == SoftwareKind.Script ? s.IsPathMissing : s.MustHave && s.HereState == SoftwareState.Missing;

    /// <summary>Shown: in the view picked in the side panel, matching the search, and (1.5.12) for the place picked above the list.</summary>
    private bool Visible(SoftwareItem s) => InPlaceView(s) && InView(s);

    /// <summary>In the side panel's view and the search — whatever the place picked above the list.</summary>
    private bool InView(SoftwareItem s)
    {
        var f = SelectedFilter;
        // 2.0.0: settings files are a view of their own
        if (ReferenceEquals(f, SettingsFilesFilter) || ReferenceEquals(f, StartupFilter) || ReferenceEquals(f, EnvironmentFilter)) return false;
        if (f.Payload is SoftwareKind kind && s.Kind != kind) return false;
        if (ReferenceEquals(f, MustHaveFilter) && !s.MustHave) return false;
        if (ReferenceEquals(f, MissingFilter) && !IsMissingHere(s)) return false;
        if (ReferenceEquals(f, UncheckedFilter) && (s.Kind == SoftwareKind.Script || s.HereState != SoftwareState.Unknown)) return false;
        if (f.Payload is SoftwareCategory cat && !SoftwareCategory.Same(s.Category, cat.Name)) return false;
        if (f.Payload is SoftwareList list && !list.Contains(s.Id)) return false;
        if (f.Key.StartsWith("lic:", StringComparison.Ordinal) && f.Payload is string lic && s.License != lic) return false;
        var words = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.All(w => s.Name.Contains(w, StringComparison.CurrentCultureIgnoreCase) || s.Purpose.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                              || s.Notes.Contains(w, StringComparison.CurrentCultureIgnoreCase) || s.Category.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                              || s.FlavorName.Contains(w, StringComparison.CurrentCultureIgnoreCase) || s.Path.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                              || s.WingetId.Contains(w, StringComparison.CurrentCultureIgnoreCase) || s.DetectName.Contains(w, StringComparison.CurrentCultureIgnoreCase)
                              || s.LicenseName.Contains(w, StringComparison.CurrentCultureIgnoreCase) || s.DownloadUrl.Contains(w, StringComparison.CurrentCultureIgnoreCase));
    }

    private void Apply()
    {
        // 1.5.12: what the view has at each place (the counts on the places above the list), then the place picked
        var inView = _all.Where(InView).ToList();
        CountPlaceViews(inView);
        var items = inView.Where(InPlaceView).ToList();
        List<SoftwareGroup> groups;
        if (SelectedList != null && ThisPlace is { } place)
        {
            // a list: what's missing at this place first — what you need to install (or find) before you start
            var order = new[] { SoftwareState.Missing, SoftwareState.Unknown, SoftwareState.Installed, SoftwareState.NotHere };
            groups = items.GroupBy(s => s.HereState).OrderBy(g => Array.IndexOf(order, g.Key))
                .Select(g => new SoftwareGroup(g.Key switch
                    {
                        SoftwareState.Missing => $"Missing at {place.Name}",
                        SoftwareState.Installed => $"Ready at {place.Name}",
                        SoftwareState.NotHere => $"Not for {place.Name}",
                        _ => $"Not checked at {place.Name}"
                    },
                    g.OrderBy(s => s.Kind).ThenBy(s => s.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList()))
                .ToList();
        }
        else if (SelectedList != null)
            groups = items.GroupBy(s => s.Kind).OrderBy(g => g.Key)
                .Select(g => new SoftwareGroup(g.Key switch { SoftwareKind.Library => "Libraries", SoftwareKind.Script => "Scripts", _ => "Programs" },
                    g.OrderBy(s => s.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList()))
                .ToList();
        else if (IsGroupedByPlace)
            groups = GroupByPlace(items);
        else
            // by category (the ones without one last), then by kind, then by name — with the category's icon and colour
            groups = items.GroupBy(s => string.IsNullOrWhiteSpace(s.Category) ? "" : s.Category.Trim(), StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(g => g.Key.Length == 0).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase)
                .Select(g =>
                {
                    var category = g.Key.Length == 0 ? null : CategoryNamed(g.Key);
                    return new SoftwareGroup(g.Key.Length == 0 ? "No category" : category?.DisplayName ?? g.Key,
                        g.OrderBy(s => s.Kind).ThenBy(s => s.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList(), category?.Icon, category?.Color);
                })
                .ToList();
        Groups.Clear();
        foreach (var g in groups) Groups.Add(g);
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyViewText));
        OnPropertyChanged(nameof(VisibleCount));
        OnPropertyChanged(nameof(ListCaption));
        OnPropertyChanged(nameof(MissingHereCount));
        OnPropertyChanged(nameof(CanInstallMissing));
        OnPropertyChanged(nameof(InstallMissingText));
    }

    /// <summary>Everything, for tests and the pickers.</summary>
    public IReadOnlyList<SoftwareItem> All => _all;

    // ----- commands: the list -----

    [RelayCommand] private void SelectFilter(SideFilter? filter) { if (filter != null) SelectedFilter = filter; }
    [RelayCommand] private void ClearSearch() => Search = "";
    [RelayCommand] private void Select(SoftwareItem? s) => Selected = s;
    [RelayCommand] private void CloseDetail() => Selected = null;

    [RelayCommand]
    public async Task New(object? kind)
    {
        var k = kind switch { SoftwareKind sk => sk, string text when Enum.TryParse<SoftwareKind>(text, out var parsed) => parsed, _ => SoftwareKind.Program };
        var s = new SoftwareItem
        {
            Kind = k,
            Category = SelectedFilter.Payload is SoftwareCategory cat ? cat.DisplayName : "",
            Flavor = k switch { SoftwareKind.Library => "pip", SoftwareKind.Script => "powershell", _ => "" },
            MustHave = ReferenceEquals(SelectedFilter, MustHaveFilter),
            SortOrder = _all.Count == 0 ? 0 : _all.Max(x => x.SortOrder) + 1
        };
        s.DetectBy = SoftwareService.DefaultDetect(s);
        // 1.5.12: made while one place is shown: it's for that place
        if (PlaceView is { } place && Places.Count > 1) s.SetOnlyAt([place.Id]);
        await AddAsync(s);
        // made while a list is open: it's on the list
        if (SelectedList is { } list)
        {
            list.SetItems(list.ItemIds.Append(s.Id));
            CountLists();
            Apply();
        }
        else if (SelectedFilter.Payload is SoftwareKind shown && shown != k) SelectedFilter = AllFilter;
        else if (SelectedFilter.Key.StartsWith("lic:", StringComparison.Ordinal)) SelectedFilter = AllFilter;
        // 2.0.0: settings files, what starts with Windows, PATH are views of their own (no list to show it in)
        else if (!IsListShown) SelectedFilter = AllFilter;
        Selected = s;
        NameFocusRequested?.Invoke();
    }

    /// <summary>The view puts the cursor in the name box (a new entry).</summary>
    public event Action? NameFocusRequested;

    private async Task AddAsync(SoftwareItem s)
    {
        await _store.AddAsync(s);
        s.PropertyChanged += OnItemChanged;
        _all.Add(s);
        _links.ItemsChanged();
        Refresh(s);
        RefreshSide();
        Apply();
    }

    [RelayCommand]
    private async Task Duplicate(SoftwareItem? s)
    {
        s ??= Selected;
        if (s == null) return;
        await FlushAsync();
        var copy = new SoftwareItem
        {
            Kind = s.Kind, Name = s.Name + " (copy)", Purpose = s.Purpose, Notes = s.Notes, Category = s.Category, Flavor = s.Flavor, Website = s.Website,
            Version = s.Version, WingetId = s.WingetId, InstallCommand = s.InstallCommand, UpdateCommand = s.UpdateCommand, CheckCommand = s.CheckCommand, DetectBy = s.DetectBy, DetectName = s.DetectName,
            Path = s.Path, Arguments = s.Arguments, WorkingFolder = s.WorkingFolder, RunWith = s.RunWith, Variables = s.Variables, RunInWindow = s.RunInWindow, AskBeforeRun = s.AskBeforeRun,
            RunAsAdmin = s.RunAsAdmin, MustHave = s.MustHave, OnlyAt = s.OnlyAt, UsesJson = s.UsesJson, VaultProfileId = s.VaultProfileId, VaultFileId = s.VaultFileId,
            Icon = s.Icon, Picture = s.Picture, Glyph = s.Glyph, Color = s.Color, DownloadUrl = s.DownloadUrl, License = s.License,
            IsPrivate = s.IsPrivate, SortOrder = s.SortOrder + 0.5
        };
        await AddAsync(copy);
        Selected = copy;
    }

    [RelayCommand]
    private async Task Delete(SoftwareItem? s)
    {
        s ??= Selected;
        if (s == null) return;
        await FlushAsync();
        s.PropertyChanged -= OnItemChanged;
        _all.Remove(s);
        if (ReferenceEquals(Selected, s)) Selected = null;
        // its lists let it go (Undo puts it back on them) — in the same entry of Recently deleted: putting it back puts it back on them
        var onLists = Lists.Where(l => l.Contains(s.Id)).ToList();
        foreach (var l in onLists) l.SetItems(l.ItemIds.Where(i => i != s.Id));
        var binned = await _store.BinAsync(s, db =>
        {
            db.Remove(s);
            foreach (var l in onLists)
            {
                db.Attach(l);
                db.Entry(l).Property(x => x.ItemsJson).IsModified = true;
            }
            db.SaveChanges();
        });
        await FlushAsync();
        _links.ItemsChanged();
        foreach (var x in _all) Refresh(x);
        RefreshSide();
        Apply();
        // 2.0.0: its installers on the drive went with it (their files wait)
        _installers.Remove(s.Id);
        _toasts.Show($"“{s.DisplayName}” deleted", ToastKind.Info, "Undo", async () =>
        {
            // 2.0.0: back from Recently deleted with its own id and what went with it (its installers on the drive)
            if (binned is int entry && (await _store.RestoreFromBinAsync(entry)).Problem == null)
            {
                s.PropertyChanged += OnItemChanged;
                _all.Add(s);
                _links.ItemsChanged();
                await LoadInstallersAsync();
                Refresh(s);
                RefreshSide();
                foreach (var l in onLists.Where(Lists.Contains).Where(l => !l.Contains(s.Id))) l.SetItems(l.ItemIds.Append(s.Id));
                await FlushAsync();
                CountLists();
                Apply();
                return;
            }
            s.Id = 0;
            await AddAsync(s);
            foreach (var l in onLists.Where(Lists.Contains)) l.SetItems(l.ItemIds.Append(s.Id));
            await FlushAsync();
            CountLists();
            Apply();
        }, durationMs: 6000);
    }

    public void Dispose()
    {
        _saveTimer.Stop();
        foreach (var s in _all) s.PropertyChanged -= OnItemChanged;
        foreach (var l in Lists) l.PropertyChanged -= OnListChanged;
        // scripts running inside Satchel go on (the runner has them): the page made again shows them
        _runner.Changed -= OnRunChanged;
        _runner.Recorded -= OnRunRecorded;
    }
}
