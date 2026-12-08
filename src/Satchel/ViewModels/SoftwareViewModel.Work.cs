using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

public sealed partial class SoftwareViewModel
{
    // ----- the open entry's panel -----

    public ObservableCollection<SoftwarePlaceRow> PlaceRows { get; } = [];
    public ObservableCollection<SoftwareItem> SelectedUses { get; } = [];
    public ObservableCollection<SoftwareItem> SelectedUsedBy { get; } = [];

    [ObservableProperty] private string _installText = "";
    /// <summary>1.5.14: how the open entry is updated ("" = it has no update command).</summary>
    [ObservableProperty] private string _updateText = "";
    [ObservableProperty] private string _checkText = "";
    [ObservableProperty] private string _runText = "";
    [ObservableProperty] private string _vaultText = "";
    [ObservableProperty] private string _vaultFileText = "";
    [ObservableProperty] private string _runOutput = "";
    [ObservableProperty] private string _runStatus = "";
    [ObservableProperty] private bool _isSelectedRunning;
    /// <summary>Checking everything at this place.</summary>
    [ObservableProperty] private bool _isChecking;
    [ObservableProperty] private string _checkProgress = "";

    /// <summary>It has an install command — or (1.5.11) a download link, which Install opens.</summary>
    public bool CanInstall => InstallText.Length > 0 || Selected?.HasDownload == true;
    public bool HasCheckCommand => CheckText.Length > 0;
    /// <summary>The usual commands, shown in the empty boxes for your own.</summary>
    public string InstallPlaceholder => Selected is { } s && InstallerFor(s) is { } kept ? $"Its installer on the drive ({kept.FileName}) — or your own"
        : Selected is { } t && SoftwareService.UsualInstallCommand(t) is { Length: > 0 } usual ? usual : "Your own, when there's no usual one";
    public string CheckPlaceholder => Selected is { } s && SoftwareService.UsualCheckCommand(s) is { Length: > 0 } usual ? usual : "e.g. python -c \"import requests\"";
    public bool HasVault => Selected?.VaultProfileId != null;
    public bool HasVaultFile => Selected?.VaultFileId != null;
    public bool HasUses => SelectedUses.Count > 0;

    // ----- 1.5.14: updating, and a script's requirements -----

    public bool CanUpdate => UpdateText.Length > 0;
    public string UpdatePlaceholder => Selected is { } s && SoftwareService.UsualUpdateCommand(s) is { Length: > 0 } usual ? usual : "e.g. pip install --upgrade name";
    /// <summary>What it needs that isn't installed here and has an install command.</summary>
    public IReadOnlyList<SoftwareItem> NeedsMissing => SelectedUses.Where(x => x.NeedsInstall).ToList();
    public bool HasNeedsMissing => NeedsMissing.Count > 0;
    public string InstallNeedsText => $"Install what's missing ({NeedsMissing.Count})";
    /// <summary>What it needs that can be updated (installed here, or not checked yet, with an update command).</summary>
    public IReadOnlyList<SoftwareItem> NeedsUpdatable => SelectedUses.Where(x => x.Kind != SoftwareKind.Script && x.HereState != SoftwareState.Missing
                                                                                && SoftwareService.UpdateCommandOf(x).Length > 0).ToList();
    public bool HasNeedsUpdatable => NeedsUpdatable.Count > 0;
    /// <summary>A script's "Needs" is its requirements list; others' is what they can't work without.</summary>
    public string NeedsLabel => Selected?.IsScript == true ? "Needs (its requirements)" : "Needs";

    /// <summary>Something the open entry needs is installed here now, or isn't: its buttons count again.</summary>
    private void NeedsChanged()
    {
        foreach (var n in new[] { nameof(NeedsMissing), nameof(HasNeedsMissing), nameof(InstallNeedsText), nameof(NeedsUpdatable), nameof(HasNeedsUpdatable) })
            OnPropertyChanged(n);
    }
    public bool HasUsedBy => SelectedUsedBy.Count > 0;
    public bool HasRunOutput => RunOutput.Length > 0 || IsSelectedRunning;
    public bool HasPlaces => Places.Count > 0;
    public IReadOnlyList<Choice<string>> FlavorChoices => Selected?.Kind == SoftwareKind.Script ? Languages : Managers;
    public IReadOnlyList<Choice<SoftwareDetect>> DetectChoices => Selected?.Kind == SoftwareKind.Library ? LibraryDetects : ProgramDetects;
    public string DetectNameLabel => Selected?.Kind == SoftwareKind.Library ? "Package name" : "Its name in Windows' list";
    public string DetectNameHint => Selected?.Kind == SoftwareKind.Library ? "If it isn't the same as the name above (pip install …)" : "If Windows lists it differently (\"Git\" finds \"Git version 2.47\")";
    public bool ShowDetectName => Selected is { } s && (s.Kind == SoftwareKind.Library || s.DetectBy == SoftwareDetect.WindowsList);
    public bool ShowCheckCommand => Selected is { DetectBy: SoftwareDetect.Command };
    public bool ShowDetectFile => Selected is { Kind: not SoftwareKind.Script, DetectBy: SoftwareDetect.File };
    /// <summary>"Installed at Home" / "Not checked at Home" for the panel's header.</summary>
    public string SelectedHereText => Selected is not { } s ? "" : ThisPlace == null ? "Say which place this computer is to keep track" : s.Kind == SoftwareKind.Script ? s.HereText
        : s.HereState switch
        {
            SoftwareState.Installed => $"Installed at {ThisPlace.Name}",
            SoftwareState.Missing => $"Not installed at {ThisPlace.Name}",
            SoftwareState.NotHere => $"Not meant for {ThisPlace.Name}",
            _ => $"Not checked at {ThisPlace.Name} yet"
        };

    partial void OnInstallTextChanged(string value) => OnPropertyChanged(nameof(CanInstall));
    partial void OnUpdateTextChanged(string value) => OnPropertyChanged(nameof(CanUpdate));
    partial void OnCheckTextChanged(string value) => OnPropertyChanged(nameof(HasCheckCommand));
    partial void OnRunOutputChanged(string value) => OnPropertyChanged(nameof(HasRunOutput));
    partial void OnIsSelectedRunningChanged(bool value) => OnPropertyChanged(nameof(HasRunOutput));
    partial void OnThisPlaceChanged(SoftwarePlace? value) => RebuildDetail();

    /// <summary>The panel made again for the open entry (another entry, another kind, the places changed).</summary>
    private void RebuildDetail()
    {
        PlaceRows.Clear();
        if (Selected is { } s)
            foreach (var p in Places) PlaceRows.Add(new SoftwarePlaceRow(this, s, p, ReferenceEquals(p, ThisPlace)));
        foreach (var n in new[] { nameof(FlavorChoices), nameof(DetectChoices), nameof(DetectNameLabel), nameof(DetectNameHint), nameof(HasPlaces), nameof(ShowPlaceChips) })
            OnPropertyChanged(n);
        UpdateDetail();
    }

    /// <summary>What the panel shows, worked out again (its rows stay: a box in them may be being typed in).</summary>
    private void UpdateDetail()
    {
        var s = Selected;
        foreach (var row in PlaceRows) row.Update();
        SelectedUses.Clear();
        SelectedUsedBy.Clear();
        if (s != null)
        {
            foreach (var id in s.Uses)
                if (_all.FirstOrDefault(x => x.Id == id) is { } used) SelectedUses.Add(used);
            foreach (var other in _all.Where(x => x.Uses.Contains(s.Id)).OrderBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase)) SelectedUsedBy.Add(other);
        }
        InstallText = s == null ? "" : CommandOf(s);
        // 2.0.0: its installers on the drive
        ShowInstallers();
        UpdateText = s is { Kind: not SoftwareKind.Script } ? SoftwareService.UpdateCommandOf(s) : "";
        CheckText = s == null ? "" : SoftwareService.CheckCommandOf(s);
        RunText = s is { Kind: SoftwareKind.Script } ? RunCommandFor(s) : "";
        // 2.0.0: the variables a script needs, set here or not
        RefreshSelectedVariables();
        _ = DescribeLinksAsync(s);
        ShowRun(s);
        RefreshSelectedLists();
        foreach (var n in new[] { nameof(HasUses), nameof(HasUsedBy), nameof(HasVault), nameof(HasVaultFile), nameof(ShowDetectName), nameof(ShowCheckCommand),
                     nameof(ShowDetectFile), nameof(SelectedHereText), nameof(InstallPlaceholder), nameof(CheckPlaceholder), nameof(HasSelectedLists), nameof(InstallTip),
                     nameof(CanInstall), nameof(InstallButtonText), nameof(PlacesSummary), nameof(UpdatePlaceholder), nameof(NeedsMissing), nameof(HasNeedsMissing),
                     nameof(InstallNeedsText), nameof(NeedsUpdatable), nameof(HasNeedsUpdatable), nameof(NeedsLabel) })
            OnPropertyChanged(n);
    }

    /// <summary>The open entry's run inside Satchel: running now, or how the last one went (the runner keeps both).</summary>
    private void ShowRun(SoftwareItem? s)
    {
        if (s != null && _runner.RunningOf(s.Id) is { } run)
        {
            IsSelectedRunning = true;
            RunOutput = run.Output;
            RunStatus = run.Status;
        }
        else if (s != null && _runner.LastOf(s.Id) is { } last)
        {
            IsSelectedRunning = false;
            RunOutput = last.Output;
            RunStatus = last.Status;
        }
        else
        {
            IsSelectedRunning = false;
            RunOutput = "";
            RunStatus = "";
        }
    }

    /// <summary>A run (from here or the dashboard) started, wrote something or ended.</summary>
    private void OnRunChanged(ScriptRun run)
    {
        if (_all.FirstOrDefault(x => x.Id == run.ItemId) is { } mine) mine.IsRunning = run.IsRunning;
        if (Selected?.Id == run.ItemId) ShowRun(Selected);
    }

    /// <summary>When an entry ran and how it ended, from a run of another copy of it (the dashboard's): this copy takes it over.</summary>
    private void OnRunRecorded(int itemId, int placeId, DateTime at, int? code)
    {
        if (_all.FirstOrDefault(x => x.Id == itemId) is not { } mine) return;
        // the same values on the same copy change nothing (nothing is saved twice)
        mine.SetAt(placeId, a => { a.RanAt = at; a.ExitCode = code; });
    }

    /// <summary>The Vault login and the File vault file the entry points at, by name.</summary>
    private async Task DescribeLinksAsync(SoftwareItem? s)
    {
        if (s == null)
        {
            VaultText = VaultFileText = "";
            SelectedKeys.Clear();
            OnPropertyChanged(nameof(HasSelectedKeys));
            return;
        }
        string vault = "", file = "";
        if (s.VaultProfileId is int pid)
            vault = (await _store.ListAsync<VaultProfile>(q => q.Where(p => p.Id == pid))).FirstOrDefault()?.Name ?? "A login in the Vault (private and hidden, or deleted)";
        if (s.VaultFileId is int fid) file = (await VaultDocuments.DescribeAsync(_vault, fid, "EUR")).Name;
        // 2.0.0: its keys, in Licences & keys
        var keys = await _store.RunAsync(db => db.LicenseKeys.Where(k => k.SoftwareItemId == s.Id).ToList());
        if (!ReferenceEquals(s, Selected)) return;
        VaultText = vault;
        VaultFileText = file;
        SelectedKeys.Clear();
        foreach (var k in keys.OrderBy(k => k.DisplayName, StringComparer.CurrentCultureIgnoreCase)) SelectedKeys.Add(k);
        OnPropertyChanged(nameof(HasSelectedKeys));
        OnPropertyChanged(nameof(CanKeepKeys));
    }

    /// <summary>The command line a script runs with here ("" = the file opens with its program).</summary>
    private static string RunCommandFor(SoftwareItem s) => SoftwareService.RunCommandAt(s, s.HerePath);

    // ----- checking -----

    private List<InstalledProgram>? _programs;
    private DateTime _programsAt;

    /// <summary>Windows' list of installed programs (read again when it's over a minute old).</summary>
    public async Task<List<InstalledProgram>> InstalledAsync(bool fresh = false)
    {
        if (fresh || _programs == null || DateTime.Now - _programsAt > TimeSpan.FromMinutes(1))
        {
            _programs = await Task.Run(SoftwareService.ReadInstalledPrograms);
            _programsAt = DateTime.Now;
        }
        return _programs;
    }

    private bool NeedThisPlace()
    {
        if (ThisPlace != null) return true;
        _toasts.Info("First say which place this computer is (at the top of the side panel)");
        return false;
    }

    [RelayCommand]
    private async Task CheckSelected()
    {
        if (Selected is not { } s || !NeedThisPlace()) return;
        if (s.DetectBy == SoftwareDetect.Hand && s.Kind != SoftwareKind.Script) { _toasts.Info($"{s.DisplayName} is ticked by hand — use Installed or Not installed below"); return; }
        var result = await CheckAsync(s, await InstalledAsync(fresh: true));
        if (result == null) _toasts.Warning($"Couldn't tell whether {s.DisplayName} is installed — the check command didn't answer");
        else _toasts.Show(result == true ? $"{s.DisplayName} is installed at {ThisPlace!.Name}" : $"{s.DisplayName} isn't installed at {ThisPlace!.Name}",
            result == true ? ToastKind.Success : ToastKind.Info, durationMs: 2500);
    }

    /// <summary>Finds out whether an entry is installed here (true / false; null = couldn't tell, nothing changed) and keeps it.</summary>
    public async Task<bool?> CheckAsync(SoftwareItem s, IReadOnlyList<InstalledProgram> programs, CancellationToken ct = default)
    {
        if (ThisPlace is not { } place) return null;
        bool? installed = null;
        string version = "";
        InstalledProgram? listed = null;
        var detect = s.Kind == SoftwareKind.Script ? SoftwareDetect.File : s.DetectBy;
        switch (detect)
        {
            case SoftwareDetect.WindowsList:
                listed = SoftwareService.FindIn(programs, s);
                installed = listed != null;
                version = listed?.Version ?? "";
                break;
            case SoftwareDetect.File:
                // 1.5.14: a flash drive's script on that drive, at its letter here
                var file = SoftwareService.FileAt(s, SoftwareService.DriveOf(s, place, Places) ?? place, Places);
                if (file.Length == 0) return null;
                installed = await Task.Run(() => SoftwareService.Exists(file), ct);
                ForgetFile(s);
                _exists[s] = new HereFile(file, installed == true);
                break;
            case SoftwareDetect.Command:
                var command = SoftwareService.CheckCommandOf(s);
                if (command.Length == 0) return null;
                installed = await SoftwareService.CheckAsync(command, ct);
                break;
            default:
                return null;
        }
        if (installed == null) return null;
        s.SetAt(place.Id, a =>
        {
            a.Installed = installed;
            a.CheckedAt = DateTime.Now;
            if (version.Length > 0) a.Version = version;
        });
        // a program found in Windows' list: its own icon — the first time, or a sharper one than 1.5.10's (32 px) for the tiles
        if (listed != null && listed.IconSpec.Length > 0 && (!s.HasIcon || SoftwareService.IconPixels(s.Icon) < 64)
            && await Task.Run(() => SoftwareService.IconPng(listed.IconSpec), ct) is { } png && (!s.HasIcon || SoftwareService.IconPixels(png) > SoftwareService.IconPixels(s.Icon)))
            s.Icon = png;
        return installed;
    }

    /// <summary>"Check everything here": every entry that can be checked, a few commands at a time.</summary>
    [RelayCommand]
    public Task CheckAll() => CheckItemsAsync(_all, null);

    /// <summary>Checks these entries at this place (the ones that can be checked); a list's name for the toast (1.5.11).</summary>
    private async Task CheckItemsAsync(IReadOnlyList<SoftwareItem> among, SoftwareList? list)
    {
        if (IsChecking || !NeedThisPlace()) return;
        IsChecking = true;
        try
        {
            var programs = await InstalledAsync(fresh: true);
            var items = among.Where(s => s.IsFor(ThisPlace!.Id) && (s.Kind == SoftwareKind.Script ? SoftwareService.PathAt(s, ThisPlace.Id).Length > 0 : s.DetectBy != SoftwareDetect.Hand)).ToList();
            int done = 0, yes = 0, no = 0, unsure = 0;
            using var gate = new SemaphoreSlim(3);
            var tasks = items.Select(async s =>
            {
                await gate.WaitAsync();
                try
                {
                    var r = await CheckAsync(s, programs);
                    if (r == true) yes++;
                    else if (r == false) no++;
                    else unsure++;
                }
                finally
                {
                    gate.Release();
                    done++;
                    CheckProgress = $"Checking {done} of {items.Count}…";
                }
            }).ToList();
            await Task.WhenAll(tasks);
            await FlushAsync();
            await RefreshHereAsync();
            var missing = list != null ? among.Count(s => s.HereState == SoftwareState.Missing) : _all.Count(s => s.MustHave && s.HereState == SoftwareState.Missing);
            var what = list != null ? $"Checked {items.Count} on “{list.DisplayName}” at {ThisPlace!.Name}" : $"Checked {items.Count} at {ThisPlace!.Name}";
            _toasts.Show($"{what}: {yes} there, {no} not" + (unsure > 0 ? $", {unsure} couldn't tell" : "")
                         + (missing > 0 ? list != null ? $" — {missing} missing" : $" — {missing} must-have missing" : ""), missing > 0 ? ToastKind.Warning : ToastKind.Success, durationMs: 5000);
        }
        finally
        {
            IsChecking = false;
            CheckProgress = "";
        }
    }

    // ----- Windows' list: bring programs in -----

    [RelayCommand]
    public async Task Scan()
    {
        var programs = await InstalledAsync(fresh: true);
        var tracked = _all.Where(s => s.Kind == SoftwareKind.Program).ToList();
        var dialog = new SoftwareScanDialogViewModel(programs, p => tracked.Any(t => SoftwareService.NameMatches(p.Name, string.IsNullOrWhiteSpace(t.DetectName) ? t.Name : t.DetectName)),
            ThisPlace?.Name, ThisComputer);
        if (await _dialogs.ShowAsync(dialog) is not List<InstalledProgram> chosen) return;
        await AddFromWindowsAsync(chosen);
    }

    /// <summary>Programs from Windows' list become entries (installed at this place), with their icons.</summary>
    public async Task AddFromWindowsAsync(IReadOnlyList<InstalledProgram> chosen)
    {
        if (chosen.Count == 0) return;
        var added = new List<SoftwareItem>();
        foreach (var p in chosen)
        {
            var s = new SoftwareItem
            {
                Kind = SoftwareKind.Program, Name = p.Name, Version = p.Version, DetectBy = SoftwareDetect.WindowsList,
                SortOrder = _all.Count == 0 ? 0 : _all.Max(x => x.SortOrder) + 1
            };
            if (ThisPlace is { } place) s.SetAt(place.Id, a => { a.Installed = true; a.CheckedAt = DateTime.Now; a.Version = p.Version; });
            await _store.AddAsync(s);
            s.PropertyChanged += OnItemChanged;
            _all.Add(s);
            added.Add(s);
        }
        _links.ItemsChanged();
        foreach (var s in added) Refresh(s);
        RefreshSide();
        Apply();
        _toasts.Success(added.Count == 1 ? $"{added[0].DisplayName} added — say what it's for" : $"{added.Count} programs added — say what each is for");
        // their icons, out of the way
        var icons = await Task.Run(() => chosen.Select(p => SoftwareService.IconPng(p.IconSpec)).ToList());
        for (int i = 0; i < added.Count; i++)
            if (icons[i] is { } png) added[i].Icon = png;
        await FlushAsync();
        // 2.0.0: from a view of its own (settings files, what starts with Windows): to the list, to see them
        if (!IsListShown) SelectedFilter = AllFilter;
        if (added.Count == 1) Selected = added[0];
    }

    // ----- installing -----

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task Install(SoftwareItem? s)
    {
        s ??= Selected;
        if (s == null) return;
        // 2.0.0: no command of your own — its newest installer on the drive, said as such
        if (string.IsNullOrWhiteSpace(s.InstallCommand) && InstallerFor(s) is { } kept)
        {
            await InstallFromDrive(kept);
            return;
        }
        var command = CommandOf(s);
        if (command.Length == 0)
        {
            // 1.5.11: no command, but where to download it
            if (s.HasDownload) OpenDownloadFor(s);
            else _toasts.Info($"There's no install command for {s.DisplayName} — add its winget id, your own command or a download link");
            return;
        }
        if (!await _dialogs.ConfirmAsync($"Install {s.DisplayName}?", $"A window opens and runs:\n\n{command}\n\nClose the window when it's done — Satchel checks again then.", "Install"))
            return;
        await RunAndCheckAsync(command, $"Installing {s.DisplayName}", [s]);
    }

    /// <summary>
    /// What's missing at this place and has an install command: the must-haves — or, with a list open (1.5.11), whatever is
    /// on the list.
    /// </summary>
    public IReadOnlyList<SoftwareItem> MissingWithInstall => ThisPlace == null ? []
        : _all.Where(s => (SelectedList is { } list ? list.Contains(s.Id) : s.MustHave) && s.Kind != SoftwareKind.Script && s.HereState == SoftwareState.Missing
                          && CommandOf(s).Length > 0).ToList();

    public int MissingHereCount => MissingWithInstall.Count;
    public bool CanInstallMissing => MissingHereCount > 0;
    public string InstallMissingText => $"Install what's missing ({MissingHereCount})";

    /// <summary>Installs every missing must-have (or the open list's) with an install command, one after the other in one window.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task InstallMissing()
    {
        var items = MissingWithInstall;
        if (items.Count == 0) { _toasts.Info("Nothing missing here has an install command"); return; }
        var list = string.Join("\n", items.Select(s => "• " + s.DisplayName + "  —  " + InstallLine(s)));
        var forList = SelectedList is { } open ? $" for “{open.DisplayName}”" : "";
        if (!await _dialogs.ConfirmAsync($"Install {items.Count} missing at {ThisPlace!.Name}{forList}?", $"One window installs them one after the other:\n\n{list}\n\nClose it when it's done — Satchel checks them again then.", "Install them"))
            return;
        var command = string.Join(" & ", items.Select(CommandOf));
        await RunAndCheckAsync(command, "Installing what's missing", items);
    }

    // ----- updating (1.5.14) -----

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task UpdateItem(SoftwareItem? s)
    {
        s ??= Selected;
        if (s == null) return;
        var command = SoftwareService.UpdateCommandOf(s);
        if (command.Length == 0)
        {
            _toasts.Info($"There's no update command for {s.DisplayName} — pick its package manager, add its winget id or your own update command");
            return;
        }
        if (!await _dialogs.ConfirmAsync($"Update {s.DisplayName}?", $"A window opens and runs:\n\n{command}\n\nClose the window when it's done — Satchel checks again then.", "Update"))
            return;
        await RunAndCheckAsync(command, $"Updating {s.DisplayName}", [s], updating: true);
    }

    // ----- a script's requirements (1.5.14) -----

    /// <summary>Installs what the open entry needs and isn't here, one after the other in one window.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task InstallNeeds()
    {
        if (Selected is not { } s || !NeedThisPlace()) return;
        var items = NeedsMissing;
        if (items.Count == 0) { _toasts.Info($"Everything {s.DisplayName} needs is installed at {ThisPlace!.Name} (as far as Satchel knows — Check them to be sure)"); return; }
        var list = string.Join("\n", items.Select(x => "• " + x.DisplayName + "  —  " + InstallLine(x)));
        if (!await _dialogs.ConfirmAsync($"Install what {s.DisplayName} needs?", $"One window installs them one after the other:\n\n{list}\n\nClose it when it's done — Satchel checks them again then.", "Install them"))
            return;
        await RunAndCheckAsync(string.Join(" & ", items.Select(CommandOf)), $"Installing what {s.DisplayName} needs", items);
    }

    /// <summary>Updates what the open entry needs (those with an update command), one after the other in one window.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task UpdateNeeds()
    {
        if (Selected is not { } s) return;
        var items = NeedsUpdatable;
        if (items.Count == 0) { _toasts.Info($"Nothing {s.DisplayName} needs has an update command"); return; }
        var list = string.Join("\n", items.Select(x => "• " + x.DisplayName + "  —  " + SoftwareService.UpdateCommandOf(x)));
        if (!await _dialogs.ConfirmAsync($"Update what {s.DisplayName} needs?", $"One window updates them one after the other:\n\n{list}\n\nClose it when it's done — Satchel checks them again then.", "Update them"))
            return;
        await RunAndCheckAsync(string.Join(" & ", items.Select(SoftwareService.UpdateCommandOf)), $"Updating what {s.DisplayName} needs", items, updating: true);
    }

    /// <summary>Checks whether what the open entry needs is installed here.</summary>
    [RelayCommand]
    private Task CheckNeeds() => Selected == null || SelectedUses.Count == 0 ? Task.CompletedTask : CheckItemsAsync(SelectedUses.ToList(), null);

    /// <summary>
    /// A requirements file (pip's requirements.txt) for the open script: each package is linked as something it needs — the
    /// library you have for it, else a new pip library made for it — then they're checked here.
    /// </summary>
    [RelayCommand]
    private async Task ImportRequirements()
    {
        if (Selected is not { } s) return;
        var dialog = new OpenFileDialog
        {
            Title = $"The requirements file for {s.DisplayName}",
            Filter = "Requirements|*.txt|All files|*.*",
            FileName = "requirements.txt"
        };
        try
        {
            var folder = Path.GetDirectoryName(s.HerePath);
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) dialog.InitialDirectory = folder;
        }
        catch (ArgumentException) { }
        if (dialog.ShowDialog() != true) return;
        string text;
        try { text = await File.ReadAllTextAsync(dialog.FileName); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _toasts.Warning("Couldn't read the file: " + ex.Message); return; }
        await LinkRequirementsAsync(s, SoftwareService.ReadRequirements(text), Path.GetFileName(dialog.FileName));
    }

    /// <summary>Links packages to a script as what it needs (made as pip libraries when you don't have them); then checks them here.</summary>
    public async Task LinkRequirementsAsync(SoftwareItem s, IReadOnlyList<string> names, string from)
    {
        if (names.Count == 0) { _toasts.Info($"No packages in {from}"); return; }
        var linked = new List<SoftwareItem>();
        int made = 0;
        foreach (var name in names)
        {
            var have = _all.FirstOrDefault(x => x.Kind == SoftwareKind.Library && x.Flavor is "pip" or "" && SoftwareService.SamePackage(SoftwareService.PackageName(x), name));
            if (have == null)
            {
                have = new SoftwareItem { Kind = SoftwareKind.Library, Name = name, Flavor = "pip", SortOrder = _all.Count == 0 ? 0 : _all.Max(x => x.SortOrder) + 1 };
                have.DetectBy = SoftwareService.DefaultDetect(have);
                await AddAsync(have);
                made++;
            }
            linked.Add(have);
        }
        int before = s.Uses.Count;
        s.SetUses(s.Uses.Concat(linked.Select(x => x.Id)));
        int added = s.Uses.Count - before;
        UpdateDetail();
        _toasts.Success($"{names.Count} from {from}: {added} added to what {s.DisplayName} needs" + (made > 0 ? $" ({made} new {(made == 1 ? "library" : "libraries")})" : "")
                        + (added < names.Count ? $", {names.Count - added} it had already" : ""));
        if (ThisPlace != null) await CheckItemsAsync(linked, null);
    }

    /// <summary>Runs a command in a window; when the window is closed, the entries are checked again.</summary>
    private async Task RunAndCheckAsync(string command, string title, IReadOnlyList<SoftwareItem> items, bool updating = false)
    {
        var process = SoftwareService.StartWindow(command, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), false, title);
        if (process == null) { _toasts.Warning("The window couldn't be opened"); return; }
        _toasts.Info($"{title} — close the window when it's done");
        try { await process.WaitForExitAsync(); }
        catch (InvalidOperationException) { }
        finally { process.Dispose(); }
        if (ThisPlace == null) return;
        var programs = await InstalledAsync(fresh: true);
        foreach (var s in items) await CheckAsync(s, programs);
        await FlushAsync();
        await RefreshHereAsync();
        var still = items.Where(s => s.HereState != SoftwareState.Installed).Select(s => s.DisplayName).ToList();
        // 1.5.14: an update can't be told from here — only that it's (still) installed
        if (still.Count == 0 && updating) _toasts.Success(items.Count == 1 ? $"The update ran — {items[0].DisplayName} is installed" : "The updates ran — all installed");
        else if (still.Count == 0) _toasts.Success(items.Count == 1 ? $"{items[0].DisplayName} is installed" : "All installed");
        else _toasts.Warning("Not installed yet: " + string.Join(", ", still));
    }

    // ----- running scripts (1.5.11: the runner's, shared with the dashboard) -----

    /// <summary>Runs a script here: in a window, or inside Satchel with its output beside it — that is waited for.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    public async Task Run(SoftwareItem? s)
    {
        s ??= Selected;
        if (s == null) return;
        await FlushAsync();
        // 1.5.14: a script for a flash drive runs from it (and is kept as run there) — not plugged in, it says so
        await _runner.RunAsync(s, SoftwareService.DriveOf(s, ThisPlace, Places) ?? ThisPlace, _all);
    }

    [RelayCommand]
    private void StopRun(SoftwareItem? s)
    {
        s ??= Selected;
        if (s != null) _runner.Stop(s.Id);
    }

    [RelayCommand]
    private void ClearOutput()
    {
        if (Selected is not { } s || _runner.IsRunning(s.Id)) return;
        _runner.ClearLast(s.Id);
        RunOutput = "";
        RunStatus = "";
    }

    // ----- downloading (1.5.11) -----

    /// <summary>The Install button's tip: what it runs, or that it opens the download link.</summary>
    public string InstallTip => Selected is { } s && string.IsNullOrWhiteSpace(s.InstallCommand) && InstallerFor(s) is { } kept
        ? $"Runs its installer from the drive: {kept.FileName}" + (kept.HasVersion ? $" ({kept.Version.Trim()})" : "")
        : InstallText.Length > 0 ? InstallText : Selected?.HasDownload == true ? "No install command — opens the download link" : "";

    /// <summary>2.0.0: how it's installed, said in a list: its command, or "from the drive: setup.exe".</summary>
    private string InstallLine(SoftwareItem s) =>
        string.IsNullOrWhiteSpace(s.InstallCommand) && InstallerFor(s) is { } kept ? "from the drive: " + kept.FileName : CommandOf(s);

    /// <summary>"Install" — or "Download" when all there is, is a download link.</summary>
    public string InstallButtonText => InstallText.Length == 0 && Selected?.HasDownload == true ? "Download" : "Install";

    [RelayCommand]
    private void OpenDownload() => OpenDownloadFor(Selected);

    private void OpenDownloadFor(SoftwareItem? s)
    {
        if (s?.DownloadUrl is not { Length: > 0 } url) return;
        url = url.Trim();
        UiCommands.OpenLink(url.Contains("://", StringComparison.Ordinal) ? url : "https://" + url);
        _toasts.Info($"The download link for {s.DisplayName} is open — once it's installed, Check now tells Satchel");
    }

    // ----- files -----

    [RelayCommand]
    private void PickFile()
    {
        if (Selected is not { } s) return;
        var file = AskForFile(s, s.HerePath);
        if (file == null) return;
        s.Path = SoftwareService.Shorten(file);
        Adopt(s, file);
    }

    /// <summary>A place's own file for an entry.</summary>
    public Task PickFileFor(SoftwareItem s, SoftwarePlace place)
    {
        var file = AskForFile(s, SoftwareService.FileAt(s, place, Places));
        if (file != null)
        {
            s.SetAt(place.Id, a => a.Path = SoftwareService.Shorten(file));
            Adopt(s, file);
        }
        return Task.CompletedTask;
    }

    private static string? AskForFile(SoftwareItem s, string current)
    {
        var dialog = new OpenFileDialog
        {
            Title = s.Kind == SoftwareKind.Script ? "Where is the script?" : "Where is it?",
            Filter = s.Kind == SoftwareKind.Script
                ? "Scripts|*.ps1;*.py;*.pyw;*.bat;*.cmd;*.js;*.mjs;*.cjs;*.sh;*.vbs;*.exe|All files|*.*"
                : "Programs|*.exe;*.com;*.bat;*.cmd|All files|*.*",
        };
        try
        {
            var folder = Path.GetDirectoryName(current);
            if (!string.IsNullOrEmpty(folder) && Directory.Exists(folder)) dialog.InitialDirectory = folder;
        }
        catch (ArgumentException) { }
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <summary>A file picked for an entry: a script gets its language and a name from it when it had none.</summary>
    private void Adopt(SoftwareItem s, string file)
    {
        if (s.Kind == SoftwareKind.Script && (s.Flavor.Length == 0 || s.Flavor == "powershell" && !file.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase)) && SoftwareFlavors.LanguageForFile(file) is { Length: > 0 } language)
            s.Flavor = language;
        if (string.IsNullOrWhiteSpace(s.Name)) s.Name = Path.GetFileNameWithoutExtension(file);
        ForgetFile(s);
        Refresh(s);
        UpdateDetail();
    }

    [RelayCommand]
    private void PickFolder()
    {
        if (Selected is not { } s) return;
        var dialog = new OpenFolderDialog { Title = "Where should it run?" };
        var current = SoftwareService.FolderFor(s, s.HerePath);
        if (Directory.Exists(current)) dialog.InitialDirectory = current;
        if (dialog.ShowDialog() == true) s.WorkingFolder = SoftwareService.Shorten(dialog.FolderName);
    }

    /// <summary>Opens the script to change it (its editor; Notepad when Windows has none) — never runs it.</summary>
    [RelayCommand]
    private void EditFile()
    {
        if (Selected is not { } s || !SoftwareService.Exists(s.HerePath)) { _toasts.Info("The file isn't there"); return; }
        try
        {
            Process.Start(new ProcessStartInfo(s.HerePath) { UseShellExecute = true, Verb = "edit" });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            try { Process.Start(new ProcessStartInfo("notepad.exe", $"\"{s.HerePath}\"") { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { _toasts.Warning("Couldn't open it"); }
        }
    }

    [RelayCommand]
    private void ShowInFolder()
    {
        if (Selected is not { } s) return;
        var path = s.HerePath;
        if (SoftwareService.Exists(path))
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { }
        else _toasts.Info("The file isn't there");
    }

    [RelayCommand]
    private void OpenWebsite()
    {
        if (Selected?.Website is { Length: > 0 } url) UiCommands.OpenLink(url.Contains("://", StringComparison.Ordinal) ? url : "https://" + url.Trim());
    }

    // ----- what it needs -----

    [RelayCommand]
    private async Task AddUse()
    {
        if (Selected is not { } s) return;
        var options = _all.Where(x => !ReferenceEquals(x, s) && !s.Uses.Contains(x.Id))
            .OrderBy(x => x.Kind == SoftwareKind.Script).ThenBy(x => x.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => new PickOption(x.DisplayName, string.Join(" · ", new[] { x.KindName, x.FlavorName, x.HereText }.Where(t => t.Length > 0)), x.KindGlyph, x,
                x.Kind switch { SoftwareKind.Library => "amber", SoftwareKind.Script => "slate", _ => "sky" }))
            .ToList();
        if (options.Count == 0) { _toasts.Info("Add the libraries and programs it needs first"); return; }
        if (await _dialogs.ShowAsync(new PickDialogViewModel($"What does {s.DisplayName} need?", "A library or a program it can't work without — the panel shows whether each is installed here.", options, "Search")) is not PickOption { Value: SoftwareItem used })
            return;
        s.SetUses(s.Uses.Append(used.Id));
    }

    [RelayCommand]
    private void RemoveUse(SoftwareItem? used)
    {
        if (Selected is { } s && used != null) s.SetUses(s.Uses.Where(i => i != used.Id));
    }

    // ----- the vaults -----

    [RelayCommand]
    private async Task LinkVault()
    {
        if (Selected is not { } s) return;
        var profiles = await _store.ListAsync<VaultProfile>(q => q.OrderBy(p => p.Name));
        if (profiles.Count == 0) { _toasts.Info("Add the licence or login to the Vault first"); return; }
        var options = profiles.OrderByDescending(p => p.Name.Contains(s.Name, StringComparison.CurrentCultureIgnoreCase) || s.Name.Contains(p.Name, StringComparison.CurrentCultureIgnoreCase))
            .Select(p => new PickOption(p.Name, string.IsNullOrWhiteSpace(p.Website) ? p.Category : p.Website, p.Icon, p, p.Color)).ToList();
        if (await _dialogs.ShowAsync(new PickDialogViewModel("Its licence or login", $"Which Vault profile has the licence key or the login for {s.DisplayName}?", options, "Search the vault")) is not PickOption { Value: VaultProfile profile })
            return;
        s.VaultProfileId = profile.Id;
        if (string.IsNullOrWhiteSpace(s.Website) && !string.IsNullOrWhiteSpace(profile.Website)) s.Website = profile.Website;
    }

    /// <summary>2.0.0: one of the program's keys, in Licences &amp; keys.</summary>
    [RelayCommand]
    private void OpenKey(LicenseKey? key)
    {
        if (key != null) _nav.NavigateTo("Licenses", key.Id);
    }

    /// <summary>2.0.0: a new key for the program, in Licences &amp; keys (its name and version filled in, it linked).</summary>
    [RelayCommand]
    private void AddKey()
    {
        if (Selected is { Id: > 0 } s) _nav.NavigateTo("Licenses", "new-key:" + s.Id);
    }

    [RelayCommand]
    private void OpenVault()
    {
        if (Selected?.VaultProfileId is int id) _nav.NavigateTo("Vault", id);
    }

    [RelayCommand]
    private void UnlinkVault()
    {
        if (Selected is { } s) s.VaultProfileId = null;
    }

    [RelayCommand]
    private async Task LinkVaultFile()
    {
        if (Selected is not { } s) return;
        var (id, problem) = await VaultDocuments.PickAsync(_dialogs, _vault, "EUR", $"The installer, a licence file or its manual for {s.DisplayName}. It stays in the File vault, encrypted.");
        if (problem != null) _toasts.Warning(problem);
        if (id is int fileId) s.VaultFileId = fileId;
    }

    [RelayCommand]
    private void OpenVaultFile()
    {
        if (Selected?.VaultFileId is int id) _nav.NavigateTo("Files", new VaultTarget(id));
    }

    [RelayCommand]
    private void UnlinkVaultFile()
    {
        if (Selected is { } s) s.VaultFileId = null;
    }

    // ----- the setup list -----

    /// <summary>Everything as one Markdown file: the must-haves first, with how to install each — for setting up a new computer.</summary>
    [RelayCommand]
    private async Task Export()
    {
        var dialog = new SaveFileDialog { FileName = "Software.md", Filter = "Markdown|*.md", Title = "Export the software list" };
        if (dialog.ShowDialog() != true) return;
        await FlushAsync();
        var sb = new StringBuilder("# Software\n\n");
        void Section(string title, IEnumerable<SoftwareItem> items)
        {
            var list = items.OrderBy(s => s.Category).ThenBy(s => s.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (list.Count == 0) return;
            sb.Append("## ").Append(title).Append("\n\n");
            foreach (var s in list) AppendEntry(sb, s);
            sb.Append('\n');
        }
        Section("Must have", _all.Where(s => s.MustHave));
        Section("Programs", _all.Where(s => !s.MustHave && s.Kind == SoftwareKind.Program));
        Section("Libraries", _all.Where(s => !s.MustHave && s.Kind == SoftwareKind.Library));
        Section("Scripts", _all.Where(s => s.Kind == SoftwareKind.Script));
        await WriteAsync(dialog.FileName, sb.ToString(), $"Exported {_all.Count} entries");
    }

    /// <summary>
    /// One entry as a Markdown checklist line (ticked when it's installed here): what it's for, its category and licence,
    /// then how to install it, where to download it, a script's file.
    /// </summary>
    private void AppendEntry(StringBuilder sb, SoftwareItem s)
    {
        bool here = ThisPlace != null && (s.Kind == SoftwareKind.Script ? s.HereState == SoftwareState.Installed : s.At(ThisPlace.Id)?.Installed == true);
        sb.Append("- [").Append(here ? "x" : " ").Append("] **").Append(s.DisplayName).Append("**");
        if (s.HasPurpose) sb.Append(" — ").Append(s.Purpose.Trim());
        var tags = new[] { s.Category.Trim(), s.LicenseName }.Where(t => t.Length > 0).ToList();
        if (tags.Count > 0) sb.Append(" *(").Append(string.Join(" · ", tags)).Append(")*");
        sb.Append('\n');
        var install = SoftwareService.InstallCommandOf(s);
        if (install.Length > 0) sb.Append("  - `").Append(install).Append("`\n");
        // 2.0.0: its installer on the drive
        if (InstallerFor(s) is { } kept) sb.Append("  - On the drive: ").Append(kept.FileName).Append(kept.HasVersion ? $" ({kept.Version.Trim()})" : "").Append('\n');
        if (s.HasDownload) sb.Append("  - Download: ").Append(s.DownloadUrl.Trim()).Append('\n');
        if (s.Kind == SoftwareKind.Script && s.Path.Length > 0) sb.Append("  - ").Append(s.Path).Append('\n');
    }

    private async Task WriteAsync(string file, string text, string done)
    {
        try
        {
            await File.WriteAllTextAsync(file, text);
            _toasts.Success(done);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _toasts.Warning("Couldn't write the file: " + ex.Message); }
    }
}
