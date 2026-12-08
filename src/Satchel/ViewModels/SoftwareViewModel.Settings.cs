using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>
/// 2.0.0: Software's settings files — the config files you care about, kept with copies from each place: how the file here
/// stands (the same, changed here, an older copy, not here), a copy kept by itself when it changes, what changed line by
/// line, the newest (or any) copy put here — the file there before kept first, with Undo — and all of them at once on a
/// new computer.
/// </summary>
public sealed partial class SoftwareViewModel
{
    private List<SettingsVersion> _settingsCopies = [];
    private readonly Dictionary<int, string> _settingsHereHash = [];
    private readonly SemaphoreSlim _settingsGate = new(1, 1);

    public SideFilter SettingsFilesFilter { get; }
    public ObservableCollection<SettingsFile> SettingsList { get; } = [];
    public ObservableCollection<SettingsCopyRow> SettingsCopyRows { get; } = [];
    [ObservableProperty] private SettingsFile? _selectedSettings;

    public bool IsSettingsOpen => ReferenceEquals(SelectedFilter, SettingsFilesFilter);
    public bool IsListShown => !IsSettingsOpen && !IsStartupOpen && !IsEnvironmentOpen;
    public bool HasSettingsFiles => SettingsList.Count > 0;
    public bool HasSettingsSelection => SelectedSettings != null;
    public bool HasSettingsCopies => SettingsCopyRows.Count > 0;
    private IEnumerable<SettingsFile> SettingsToPut => SettingsList.Where(f => f.HereState is "missing" or "older" or "different");
    public int SettingsToPutCount => SettingsToPut.Count();
    public bool CanPutAllSettings => SettingsToPutCount > 0;
    /// <summary>"Put Windows Terminal here" — or, for more than one, "Put the newest copies here (3)".</summary>
    public string PutAllSettingsText => SettingsToPut.ToList() is { Count: 1 } one ? $"Put {one[0].DisplayName} here" : $"Put the newest copies here ({SettingsToPutCount})";

    /// <summary>"3 settings files · 1 changed here · 2 to put here".</summary>
    public string SettingsCaption
    {
        get
        {
            if (SettingsList.Count == 0) return "None kept yet";
            var parts = new List<string> { SettingsList.Count == 1 ? "1 settings file" : $"{SettingsList.Count} settings files" };
            int changed = SettingsList.Count(f => f.HereState == "changed"), put = SettingsToPutCount;
            if (changed > 0) parts.Add($"{changed} changed here");
            if (put > 0) parts.Add($"{put} to put here");
            return string.Join(" · ", parts) + (ThisPlace is { } place ? $" — at {place.Name}" : $" — on {SoftwareService.ThisComputer}");
        }
    }

    public bool CanKeepSettingsCopy => SelectedSettings?.HereState is "changed" or "different" or "none" or "older";
    public bool CanPutSettingsHere => SelectedSettings?.HereState is "missing" or "older" or "different" or "changed";
    public bool CanCompareSettings => SelectedSettings?.HereState is "changed" or "older" or "different";

    private int HereId => ThisPlace?.Id ?? 0;

    private string PlaceNameOf(SettingsVersion v) =>
        v.PlaceId != 0 && Places.FirstOrDefault(p => p.Id == v.PlaceId) is { } p ? p.Name : v.Computer.Length > 0 ? v.Computer : "Somewhere";

    private List<SettingsVersion> CopiesOf(SettingsFile f) => _settingsCopies.Where(c => c.FileId == f.Id).ToList();

    /// <summary>The settings files and their copies, read again — and (<paramref name="look"/>) each file here looked at.</summary>
    private async Task LoadSettingsFilesAsync(bool look = true)
    {
        var selected = SelectedSettings?.Id;
        var files = await _store.ListAsync<SettingsFile>(q => q.OrderBy(f => f.SortOrder));
        _settingsCopies = await SettingsFiles.CopiesAsync(_store);
        SettingsList.Clear();
        foreach (var f in files) SettingsList.Add(f);
        SelectedSettings = SettingsList.FirstOrDefault(f => f.Id == selected) ?? SettingsList.FirstOrDefault();
        if (look) await LookAtSettingsAsync(keep: true);
        RaiseSettings();
    }

    /// <summary>Opened from elsewhere (Recently changed or deleted, a pin): the file, or the file a copy is of.</summary>
    private async Task OpenSettingsByIdAsync(int? fileId, int? copyId)
    {
        // made in another window, or put back from Recently deleted: read again
        if ((fileId is int f0 && SettingsList.All(x => x.Id != f0)) || (copyId is int c0 && _settingsCopies.All(c => c.Id != c0)))
            await LoadSettingsFilesAsync(look: false);
        Search = "";
        SelectedFilter = SettingsFilesFilter;
        var id = fileId ?? _settingsCopies.FirstOrDefault(c => c.Id == copyId)?.FileId;
        if (SettingsList.FirstOrDefault(x => x.Id == id) is { } file) SelectedSettings = file;
    }

    /// <summary>Each file here against its copies — and one changed here since its last copy from here kept by itself.</summary>
    public async Task LookAtSettingsAsync(bool keep)
    {
        // one look at a time: one asked for meanwhile waits, then sees what the first kept (a change isn't kept twice)
        await _settingsGate.WaitAsync();
        try { await LookAtSettingsCoreAsync(keep); }
        finally { _settingsGate.Release(); }
    }

    private async Task LookAtSettingsCoreAsync(bool keep)
    {
        int kept = 0;
        foreach (var f in SettingsList.ToList())
        {
            var path = SoftwareService.Expand(f.Path);
            var (bytes, problem) = await Task.Run(() => SettingsFiles.Read(path));
            var copies = CopiesOf(f);
            var (state, text) = SettingsFiles.StateOf(bytes, problem, copies, HereId, PlaceNameOf);
            if (keep && f.AutoKeep && state == "changed" && bytes != null)
            {
                try
                {
                    await KeepCopyAsync(f, bytes, "auto");
                    kept++;
                    copies = CopiesOf(f);
                    (state, text) = SettingsFiles.StateOf(bytes, problem, copies, HereId, PlaceNameOf);
                }
                catch (DbUpdateException)
                {
                    // deleted meanwhile (in another window): left as it is until the list is read again
                }
            }
            if (bytes != null) _settingsHereHash[f.Id] = SettingsFiles.Hash(bytes);
            else _settingsHereHash.Remove(f.Id);
            f.HerePath = path;
            f.HereState = state;
            f.HereText = text;
            int placesCount = copies.Select(c => c.PlaceId != 0 ? "p" + c.PlaceId : "c" + c.Computer.ToUpperInvariant()).Distinct().Count();
            f.CopiesText = copies.Count == 0 ? "No copies" : (copies.Count == 1 ? "1 copy" : $"{copies.Count} copies") + (placesCount > 1 ? $" from {placesCount} places" : "");
        }
        if (kept > 0) _toasts.Info(kept == 1 ? "A settings file changed here: a copy of it is kept" : $"{kept} settings files changed here: copies of them are kept");
        BuildSettingsCopies();
        RaiseSettings();
    }

    private async Task KeepCopyAsync(SettingsFile f, byte[] bytes, string reason)
    {
        var copy = new SettingsVersion
        {
            FileId = f.Id, PlaceId = HereId, Computer = SoftwareService.ThisComputer, TakenAt = DateTime.Now, Content = bytes,
            Hash = SettingsFiles.Hash(bytes), Size = bytes.Length, Reason = reason
        };
        if (reason.Length > 0)
        {
            // kept by itself (it changed here, or it was there before a copy was put in its place): not an edit of yours,
            // so not in Recently changed
            using (DataChanges.Upkeep()) await _store.AddAsync(copy);
        }
        else await _store.AddAsync(copy);
        // kept here without its contents (read again when it's needed)
        _settingsCopies.Insert(0, new SettingsVersion
        {
            Id = copy.Id, FileId = copy.FileId, PlaceId = copy.PlaceId, Computer = copy.Computer, TakenAt = copy.TakenAt, Hash = copy.Hash, Size = copy.Size,
            Reason = reason
        });
    }

    partial void OnSelectedSettingsChanged(SettingsFile? oldValue, SettingsFile? newValue)
    {
        if (oldValue != null) oldValue.IsOpen = false;
        if (newValue != null) newValue.IsOpen = true;
        BuildSettingsCopies();
        RaiseSettings();
    }

    private void BuildSettingsCopies()
    {
        SettingsCopyRows.Clear();
        if (SelectedSettings is { } f)
        {
            _settingsHereHash.TryGetValue(f.Id, out var here);
            var copies = CopiesOf(f);
            var newest = SettingsFiles.Newest(copies);
            foreach (var c in copies) SettingsCopyRows.Add(new SettingsCopyRow(c, PlaceNameOf(c), ReferenceEquals(c, newest), here != null && c.Hash == here));
        }
        OnPropertyChanged(nameof(HasSettingsCopies));
    }

    private void RaiseSettings()
    {
        SettingsFilesFilter.Count = SettingsList.Count;
        foreach (var n in new[]
                 {
                     nameof(IsSettingsOpen), nameof(IsListShown), nameof(HasSettingsFiles), nameof(HasSettingsSelection), nameof(SettingsToPutCount),
                     nameof(CanPutAllSettings), nameof(PutAllSettingsText), nameof(SettingsCaption), nameof(CanKeepSettingsCopy), nameof(CanPutSettingsHere),
                     nameof(CanCompareSettings), nameof(HasSettingsCopies)
                 })
            OnPropertyChanged(n);
    }

    [RelayCommand]
    private void OpenSettings(SettingsFile? f)
    {
        if (f != null) SelectedSettings = f;
    }

    [RelayCommand]
    private Task LookAtSettings() => LookAtSettingsAsync(keep: true);

    [RelayCommand]
    private async Task AddSettingsFile()
    {
        var dialog = new SettingsFileDialogViewModel(null);
        if (await _dialogs.ShowAsync(dialog) is not "save") return;
        var f = new SettingsFile { SortOrder = SettingsList.Count == 0 ? 1 : SettingsList.Max(x => x.SortOrder) + 1 };
        dialog.ApplyTo(f);
        await _store.AddAsync(f);
        SettingsList.Add(f);
        // the first copy, when it's here
        var (bytes, _) = await Task.Run(() => SettingsFiles.Read(SoftwareService.Expand(f.Path)));
        if (bytes != null) await KeepCopyAsync(f, bytes, "");
        await LookAtSettingsAsync(keep: false);
        SelectedSettings = f;
        _toasts.Success(bytes != null ? $"{f.DisplayName} — a first copy is kept" : $"{f.DisplayName} added — it isn't on this computer");
    }

    [RelayCommand]
    private async Task EditSettingsFile(SettingsFile? f)
    {
        f ??= SelectedSettings;
        if (f == null) return;
        var dialog = new SettingsFileDialogViewModel(f);
        switch (await _dialogs.ShowAsync(dialog))
        {
            case "save":
                dialog.ApplyTo(f);
                f.Touch();
                await _store.UpdateAsync(f);
                await LookAtSettingsAsync(keep: false);
                break;
            case "delete":
                await DeleteSettingsFileAsync(f);
                break;
        }
    }

    private async Task DeleteSettingsFileAsync(SettingsFile f)
    {
        var bin = await _store.BinAsync(f, db =>
        {
            db.Remove(f);
            db.SaveChanges();
        });
        SettingsList.Remove(f);
        _settingsCopies.RemoveAll(c => c.FileId == f.Id);
        if (ReferenceEquals(SelectedSettings, f)) SelectedSettings = SettingsList.FirstOrDefault();
        RaiseSettings();
        if (bin is { } entry)
            _toasts.Show($"{f.DisplayName} deleted, with its copies (the file itself stays)", ToastKind.Info, "Undo", async () =>
            {
                await _store.RestoreFromBinAsync(entry);
                await LoadSettingsFilesAsync();
            }, durationMs: 6000);
    }

    [RelayCommand]
    private async Task KeepSettingsCopy()
    {
        if (SelectedSettings is not { } f) return;
        var (bytes, problem) = await Task.Run(() => SettingsFiles.Read(SoftwareService.Expand(f.Path)));
        if (bytes == null)
        {
            _toasts.Warning(problem == "missing" ? "It isn't on this computer" : problem == "too big" ? "It's too big to keep (more than 2 MB)" : "It couldn't be read: " + problem);
            return;
        }
        if (SettingsFiles.Newest(CopiesOf(f)) is { } newest && newest.Hash == SettingsFiles.Hash(bytes))
        {
            _toasts.Info("No change since the newest copy");
            return;
        }
        await KeepCopyAsync(f, bytes, "");
        await LookAtSettingsAsync(keep: false);
        _toasts.Success($"{f.DisplayName} — a copy is kept");
    }

    [RelayCommand]
    private async Task CompareSettings(SettingsCopyRow? row)
    {
        if (SelectedSettings is not { } f) return;
        var copy = row?.Copy ?? SettingsFiles.Newest(CopiesOf(f));
        if (copy == null) return;
        var (here, problem) = await Task.Run(() => SettingsFiles.Read(SoftwareService.Expand(f.Path)));
        var old = await SettingsFiles.ContentAsync(_store, copy.Id);
        if (old == null) return;
        string from = $"the copy from {PlaceNameOf(copy)}, {Format.DateAndTime(copy.TakenAt)}";
        if (here == null)
        {
            _toasts.Info(problem == "missing" ? "It isn't on this computer: nothing to compare with" : "It couldn't be read: " + problem);
            return;
        }
        List<DiffLine>? lines = SettingsFiles.IsText(old) && SettingsFiles.IsText(here) ? SettingsFiles.Compare(SettingsFiles.Text(old), SettingsFiles.Text(here)) : null;
        await _dialogs.ShowAsync(new SettingsCompareDialogViewModel(f.DisplayName, $"From {from} to the file here", lines,
            lines == null ? (SettingsFiles.IsText(old) && SettingsFiles.IsText(here) ? "Too long to compare line by line" : "Not a text file: no line-by-line comparison") : SettingsFiles.Summary(lines)));
    }

    [RelayCommand]
    private Task PutSettingsHere(SettingsCopyRow? row)
    {
        if (SelectedSettings is not { } f) return Task.CompletedTask;
        var copy = row?.Copy ?? SettingsFiles.Newest(CopiesOf(f));
        return copy == null ? Task.CompletedTask : PutAsync([(f, copy)], ask: true);
    }

    [RelayCommand]
    private Task PutAllSettingsHere() =>
        PutAsync(SettingsToPut.Select(f => (f, SettingsFiles.Newest(CopiesOf(f)))).Where(p => p.Item2 != null).Select(p => (p.f, p.Item2!)).ToList(), ask: true);

    /// <summary>
    /// Puts copies in place: the file there now is kept as a copy first when no copy has it; Undo puts back what was there
    /// (or takes away a file that wasn't).
    /// </summary>
    private async Task PutAsync(IReadOnlyList<(SettingsFile File, SettingsVersion Copy)> puts, bool ask)
    {
        if (puts.Count == 0) return;
        if (ask)
        {
            var (title, message) = puts.Count == 1
                ? ($"Put {puts[0].File.DisplayName} here?",
                    $"The copy from {PlaceNameOf(puts[0].Copy)}, {Format.DateAndTime(puts[0].Copy.TakenAt)}, goes to {SoftwareService.Expand(puts[0].File.Path)}. "
                    + "The file there now is kept as a copy first.")
                : ($"Put {puts.Count} settings files here?",
                    string.Join(", ", puts.Select(p => p.File.DisplayName)) + " — the newest copy of each. The files there now are kept as copies first.");
            if (!await _dialogs.ConfirmAsync(title, message, "Put here")) return;
        }
        var undo = new List<(string Name, string Path, byte[]? Before)>();
        var failed = new List<string>();
        foreach (var (f, copy) in puts)
        {
            var path = SoftwareService.Expand(f.Path);
            var bytes = await SettingsFiles.ContentAsync(_store, copy.Id);
            if (bytes == null) continue;
            var (before, _) = await Task.Run(() => SettingsFiles.Read(path));
            try
            {
                if (before != null && !CopiesOf(f).Any(c => c.Hash == SettingsFiles.Hash(before))) await KeepCopyAsync(f, before, "before");
                await Task.Run(() => SettingsFiles.Write(path, bytes));
                undo.Add((f.DisplayName, path, before));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                failed.Add($"{f.DisplayName}: {ex.Message}");
            }
        }
        await LookAtSettingsAsync(keep: false);
        if (failed.Count > 0) _toasts.Error("Not put here — " + string.Join("; ", failed));
        if (undo.Count == 0) return;
        _toasts.Show(undo.Count == 1 ? $"{undo[0].Name} — put here" : $"{undo.Count} settings files put here", ToastKind.Success, "Undo", async () =>
        {
            foreach (var (_, path, before) in undo)
            {
                try
                {
                    if (before != null) SettingsFiles.Write(path, before);
                    else File.Delete(path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _toasts.Error("Couldn't put it back: " + ex.Message);
                }
            }
            await LookAtSettingsAsync(keep: false);
        }, durationMs: 8000);
    }

    [RelayCommand]
    private async Task OpenSettingsCopy(SettingsCopyRow? row)
    {
        if (SelectedSettings is not { } f || row == null) return;
        var bytes = await SettingsFiles.ContentAsync(_store, row.Copy.Id);
        if (bytes == null) return;
        var dialog = new SettingsCopyDialogViewModel(f.DisplayName, row.Title, row.Detail,
            SettingsFiles.IsText(bytes) ? SettingsFiles.Text(bytes) : "(not a text file)", canCompare: _settingsHereHash.ContainsKey(f.Id) && !row.IsLikeHere,
            canPut: !row.IsLikeHere);
        switch (await _dialogs.ShowAsync(dialog))
        {
            case "put":
                await PutAsync([(f, row.Copy)], ask: true);
                break;
            case "compare":
                await CompareSettings(row);
                break;
            case "delete":
                await DeleteSettingsCopyAsync(row.Copy);
                break;
        }
    }

    [RelayCommand]
    private Task DeleteSettingsCopy(SettingsCopyRow? row) => row == null ? Task.CompletedTask : DeleteSettingsCopyAsync(row.Copy);

    private async Task DeleteSettingsCopyAsync(SettingsVersion copy)
    {
        // what Recently deleted calls it
        copy.FileName = SettingsList.FirstOrDefault(f => f.Id == copy.FileId)?.DisplayName ?? "";
        var bin = await _store.BinAsync(copy, db =>
        {
            db.SettingsVersions.Where(v => v.Id == copy.Id).ToList().ForEach(v => db.Remove(v));
            db.SaveChanges();
        });
        _settingsCopies.RemoveAll(c => c.Id == copy.Id);
        await LookAtSettingsAsync(keep: false);
        if (bin is { } entry)
            _toasts.Show($"The copy of {Format.DateAndTime(copy.TakenAt)} deleted", ToastKind.Info, "Undo", async () =>
            {
                await _store.RestoreFromBinAsync(entry);
                _settingsCopies = await SettingsFiles.CopiesAsync(_store);
                await LookAtSettingsAsync(keep: false);
            }, durationMs: 6000);
    }

    [RelayCommand]
    private void ShowSettingsInFolder()
    {
        if (SelectedSettings is not { } f) return;
        var path = SoftwareService.Expand(f.Path);
        if (File.Exists(path))
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { }
        else _toasts.Info("It isn't on this computer");
    }
}
