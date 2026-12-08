using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>
/// 2.0.0: a program's installers kept on the drive, in Satchel's data. One is kept from a file (picked, or dropped on the
/// panel) — copied, with the version it installs read from it and its signature checked; the same installer isn't kept
/// twice. Install runs the newest one from there (before winget: what you keep is what you meant), and so does Install
/// what's missing on a new computer; each one can be installed, changed (its version, its switches), shown in File
/// Explorer or deleted — into Recently deleted, its file with it.
/// </summary>
public sealed partial class SoftwareViewModel
{
    private Dictionary<int, List<SoftwareInstaller>> _installers = [];
    private CancellationTokenSource? _keepCts;

    /// <summary>The open program's installers, the newest first.</summary>
    public ObservableCollection<SoftwareInstaller> SelectedInstallers { get; } = [];
    public bool HasSelectedInstallers => SelectedInstallers.Count > 0;
    /// <summary>One is being copied to the drive.</summary>
    [ObservableProperty] private bool _isKeeping;
    [ObservableProperty] private double _keepProgress;
    [ObservableProperty] private string _keepText = "";

#if DEBUG
    /// <summary>Tests: the file "picked" by Keep an installer… (null = nothing picked), instead of Windows' picker.</summary>
    internal static Func<string?>? InstallerPickCatcher { get; set; }
#endif

    /// <summary>"On Local drive D: · 2 kept, 412 MB · 1.2 GB free" — or how to keep one.</summary>
    public string InstallersCaption
    {
        get
        {
            var free = SoftwareInstallers.FreeSpace() is long f ? $" · {Format.Bytes(f)} free" : "";
            if (SelectedInstallers.Count == 0)
                return "None kept — Keep an installer… (or drop one here) copies it into Satchel's data on this drive, to install it from there on any computer.";
            var size = Format.Bytes(SelectedInstallers.Sum(i => i.Size));
            return $"In Satchel's data on {AppPaths.DriveLabel} · {(SelectedInstallers.Count == 1 ? "1 kept" : $"{SelectedInstallers.Count} kept")}, {size}{free}";
        }
    }

    /// <summary>Every program's installers, read again (with whether each file is there).</summary>
    private async Task LoadInstallersAsync()
    {
        var rows = await _store.ListAsync<SoftwareInstaller>(q => q.OrderBy(i => i.Id));
        await Task.Run(() =>
        {
            foreach (var r in rows) r.IsHere = File.Exists(SoftwareInstallers.PathOf(r));
        });
        _installers = rows.GroupBy(r => r.ItemId).ToDictionary(g => g.Key, g => g.ToList());
        ShowInstallers();
        // the files of those gone for good go too (out of sight: it's only tidying)
        _ = Task.Run(async () =>
        {
            try { await SoftwareInstallers.SweepAsync(_store); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Data.Common.DbException) { App.Log("Installers: tidying up", ex); }
        });
    }

    /// <summary>The newest installer of these whose file is there (by version; the one kept last when that doesn't tell).</summary>
    public static SoftwareInstaller? Newest(IEnumerable<SoftwareInstaller> list) =>
        list.Where(i => i.IsHere).OrderBy(i => i, Comparer<SoftwareInstaller>.Create(OlderFirst)).LastOrDefault();

    private static int OlderFirst(SoftwareInstaller a, SoftwareInstaller b) => SoftwareInstallers.CompareVersions(a.Version, b.Version) is int c and not 0 ? c : a.Id.CompareTo(b.Id);

    /// <summary>The installer Install runs for a program: its newest one on the drive (null = none kept, or not here).</summary>
    public SoftwareInstaller? InstallerFor(SoftwareItem s) =>
        s.Kind == SoftwareKind.Program && _installers.TryGetValue(s.Id, out var list) ? Newest(list) : null;

    /// <summary>
    /// How it's installed: your own install command — else (2.0.0) its newest installer on the drive — else the usual
    /// command (winget, its package manager) — "" = none.
    /// </summary>
    public string CommandOf(SoftwareItem s)
    {
        if (!string.IsNullOrWhiteSpace(s.InstallCommand)) return s.InstallCommand.Trim();
        if (InstallerFor(s) is { } kept) return SoftwareInstallers.CommandFor(kept);
        return SoftwareService.UsualInstallCommand(s);
    }

    /// <summary>The open program's installers on the panel, each against the version installed here.</summary>
    private void ShowInstallers()
    {
        SelectedInstallers.Clear();
        if (Selected is { Kind: SoftwareKind.Program } s && _installers.TryGetValue(s.Id, out var list))
        {
            var newest = Newest(list);
            var here = ThisPlace is { } p && s.At(p.Id) is { Installed: true } at ? at.Version : null;
            foreach (var i in list.OrderBy(i => i, Comparer<SoftwareInstaller>.Create(OlderFirst)).Reverse())
            {
                i.IsNewest = list.Count > 1 && ReferenceEquals(i, newest);
                i.CompareText = here == null ? "" : SoftwareInstallers.CompareVersions(i.Version, here) switch
                {
                    > 0 => $"Newer than the one installed here ({here})",
                    0 => "The version installed here",
                    < 0 => $"Older than the one installed here ({here})",
                    _ => ""
                };
                SelectedInstallers.Add(i);
            }
        }
        OnPropertyChanged(nameof(HasSelectedInstallers));
        OnPropertyChanged(nameof(InstallersCaption));
    }

    // ----- keeping one -----

    [RelayCommand]
    private async Task KeepInstaller()
    {
        if (Selected is not { Kind: SoftwareKind.Program } s) return;
        string? file;
#if DEBUG
        if (InstallerPickCatcher is { } catcher) file = catcher();
        else
#endif
        {
            var dialog = new OpenFileDialog { Title = $"{s.DisplayName}'s installer", Filter = SoftwareInstallers.PickerFilter };
            file = dialog.ShowDialog() == true ? dialog.FileName : null;
        }
        if (file != null) await KeepInstallerFromAsync(file, s);
    }

    [RelayCommand]
    private void CancelKeep() => _keepCts?.Cancel();

    /// <summary>
    /// Keeps a file as a program's installer (the open one's when none is given): copied into Satchel's data on the drive,
    /// then looked at — the version it installs, who signed it. Null when it wasn't kept (said why).
    /// </summary>
    public async Task<SoftwareInstaller?> KeepInstallerFromAsync(string path, SoftwareItem? into = null)
    {
        var s = into ?? Selected;
        if (s is not { Kind: SoftwareKind.Program }) return null;
        if (IsKeeping) { _toasts.Info("An installer is being copied — one at a time"); return null; }
        FileInfo info;
        try { info = new FileInfo(path); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or UnauthorizedAccessException)
        {
            _toasts.Warning("That isn't a file Satchel can read");
            return null;
        }
        if (Directory.Exists(path)) { _toasts.Info("That's a folder — keep the installer inside it"); return null; }
        if (!info.Exists) { _toasts.Warning($"{info.Name} isn't there any more"); return null; }
        var root = Path.GetFullPath(SoftwareInstallers.Root).TrimEnd('\\') + "\\";
        if (info.FullName.StartsWith(root, StringComparison.OrdinalIgnoreCase)) { _toasts.Info($"{info.Name} is one Satchel keeps already"); return null; }

        var name = SoftwareInstallers.KeptName(info.Name);
        string? incoming = null;
        SoftwareInstaller? added = null;
        _keepCts = new CancellationTokenSource();
        IsKeeping = true;
        KeepProgress = 0;
        KeepText = $"Looking at {name}…";
        try
        {
            // the same installer again (here or on another program): not kept twice
            var sameSize = _installers.Values.SelectMany(l => l).Where(i => i.Size == info.Length).ToList();
            if (sameSize.Count > 0)
            {
                var hash = await SoftwareInstallers.HashAsync(info.FullName, _keepCts.Token);
                if (sameSize.FirstOrDefault(i => string.Equals(i.Hash, hash, StringComparison.OrdinalIgnoreCase)) is { } same)
                {
                    var owner = _all.FirstOrDefault(x => x.Id == same.ItemId);
                    _toasts.Info(owner == null || owner.Id == s.Id ? $"{same.FileName} is kept already" : $"{same.FileName} is kept already — for {owner.DisplayName}");
                    return null;
                }
            }
            // room on the drive
            if (SoftwareInstallers.FreeSpace() is long free && free - info.Length < SoftwareInstallers.Margin)
            {
                _toasts.Warning($"There isn't room for it on the drive: it's {Format.Bytes(info.Length)}, and {Format.Bytes(Math.Max(0, free))} is free");
                return null;
            }
            KeepText = $"Copying {name}…";
            incoming = SoftwareInstallers.IncomingFolder();
            var target = Path.Combine(incoming, name);
            var progress = new Progress<double>(p =>
            {
                if (!IsKeeping) return;
                KeepProgress = p;
                KeepText = $"Copying {name}… {p:P0}";
            });
            var copied = await SoftwareInstallers.CopyAsync(info.FullName, target, progress, _keepCts.Token);
            KeepText = $"Looking at {name}…";
            var facts = await Task.Run(() => SoftwareInstallers.Read(target));
            added = new SoftwareInstaller
            {
                ItemId = s.Id, FileName = name, Version = facts.Version, Size = info.Length, Hash = copied, FileDate = info.LastWriteTime,
                Sign = facts.Sign, Signer = facts.Signer
            };
            await _store.AddAsync(added);
            SoftwareInstallers.Settle(incoming, added.Id);
            incoming = null;
            if (!_installers.TryGetValue(s.Id, out var list)) _installers[s.Id] = list = [];
            list.Add(added);
            if (ReferenceEquals(Selected, s)) UpdateDetail();
            _toasts.Success($"{name} is kept on the drive" + (facts.Version.Length > 0 ? $" — it installs {s.DisplayName} {facts.Version}" : ""));
            return added;
        }
        catch (OperationCanceledException)
        {
            _toasts.Info($"{name} wasn't kept — the copy was stopped");
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            App.Log("Software: keeping an installer", ex);
            // saved, but its file couldn't move in: it goes again
            if (added is { Id: > 0 } && incoming != null)
            {
                await _store.DeleteForGoodAsync(added);
                added = null;
            }
            _toasts.Warning($"{name} couldn't be kept: {ex.Message}");
            return null;
        }
        finally
        {
            SoftwareInstallers.Drop(incoming);
            IsKeeping = false;
            KeepText = "";
            _keepCts?.Dispose();
            _keepCts = null;
        }
    }

    // ----- using one -----

    /// <summary>Runs this installer from the drive (asked first), in a window that waits for it; then checks again.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task InstallFromDrive(SoftwareInstaller? i)
    {
        if (i == null || _all.FirstOrDefault(x => x.Id == i.ItemId) is not { } s) return;
        if (!await ReadyAsync(i)) return;
        if (!await _dialogs.ConfirmAsync($"Install {s.DisplayName}{(i.HasVersion ? " " + i.Version.Trim() : "")} from the drive?", InstallWords(i), i.IsSignWarning ? "Install anyway" : "Install"))
            return;
        await RunAndCheckAsync(SoftwareInstallers.CommandFor(i), $"Installing {s.DisplayName}", [s]);
    }

    /// <summary>What the question before an installer runs says: which file, who signed it, and a warning when that's not right.</summary>
    private static string InstallWords(SoftwareInstaller i)
    {
        var sign = i.Sign switch
        {
            InstallerSign.Changed => "\n\nCareful: it has changed since it was signed — it may not be what it says it is.",
            InstallerSign.NotTrusted => $"\n\nCareful: {i.SignText.ToLowerInvariant()} — Windows doesn't trust its certificate.",
            InstallerSign.NotSigned => "\n\nIt isn't signed: Windows may ask whether to run it.",
            _ => ""
        };
        var signer = i.IsSigned ? $" ({i.SignText})" : "";
        var args = i.HasArguments ? $" {i.Arguments.Trim()}" : "";
        return $"Its installer runs from Satchel's data on this drive:\n\n{i.FileName}{args}{signer}{sign}\n\nA window waits for it — close the window when it's done, and Satchel checks again.";
    }

    /// <summary>Its file is there and as it was kept (one that changed size is looked at again first). False = said why.</summary>
    private async Task<bool> ReadyAsync(SoftwareInstaller i)
    {
        var path = SoftwareInstallers.PathOf(i);
        var info = await Task.Run(() => { var f = new FileInfo(path); return f.Exists ? f : null; });
        i.IsHere = info != null;
        if (info == null)
        {
            _toasts.Warning($"{i.FileName} isn't in Satchel's data any more — was it deleted from the drive?");
            ShowInstallers();
            return false;
        }
        if (info.Length != i.Size)
        {
            var facts = await Task.Run(() => SoftwareInstallers.Read(path));
            i.Sign = facts.Sign == InstallerSign.Signed ? InstallerSign.Signed : facts.Sign == InstallerSign.NotSigned && i.Sign != InstallerSign.NotSigned ? InstallerSign.Changed : facts.Sign;
            i.Signer = facts.Signer.Length > 0 ? facts.Signer : i.Signer;
            i.Size = info.Length;
            await _store.SaveColumnsAsync(i, [nameof(SoftwareInstaller.Sign), nameof(SoftwareInstaller.Signer), nameof(SoftwareInstaller.Size)]);
        }
        return true;
    }

    [RelayCommand]
    private void ShowInstaller(SoftwareInstaller? i)
    {
        if (i == null) return;
        var path = SoftwareInstallers.PathOf(i);
        if (File.Exists(path)) SoftwareInstallers.ShowInFolder(path);
        else _toasts.Warning($"{i.FileName} isn't in Satchel's data any more");
    }

    /// <summary>Its version and the switches it runs with.</summary>
    [RelayCommand]
    private async Task EditInstaller(SoftwareInstaller? i)
    {
        if (i == null) return;
        var program = _all.FirstOrDefault(x => x.Id == i.ItemId)?.DisplayName ?? "";
        if (await _dialogs.ShowAsync<InstallerEdit>(new InstallerDialogViewModel(i, program)) is not { } edit) return;
        i.Version = edit.Version;
        i.Arguments = edit.Arguments;
        i.Touch();
        await _store.SaveColumnsAsync(i, [nameof(SoftwareInstaller.Version), nameof(SoftwareInstaller.Arguments), nameof(SoftwareInstaller.UpdatedAt)]);
        UpdateDetail();
    }

    /// <summary>Into Recently deleted — its file stays on the drive until that lets it go (Undo puts it back).</summary>
    [RelayCommand]
    private async Task DeleteInstaller(SoftwareInstaller? i)
    {
        if (i == null) return;
        var bin = await _store.BinAsync(i, db =>
        {
            db.Remove(i);
            db.SaveChanges();
        });
        foreach (var list in _installers.Values) list.Remove(i);
        UpdateDetail();
        if (bin is { } entry)
            _toasts.Show($"{i.FileName} deleted — its file waits in Recently deleted", ToastKind.Info, "Undo", async () =>
            {
                await _store.RestoreFromBinAsync(entry);
                await LoadInstallersAsync();
                UpdateDetail();
            }, durationMs: 6000);
    }

    /// <summary>Opened from elsewhere (Recently changed or deleted): its program, with the installer on its panel.</summary>
    private async Task OpenInstallerAsync(int id)
    {
        if (!_installers.Values.SelectMany(l => l).Any(i => i.Id == id)) await LoadInstallersAsync();
        var owner = _installers.Values.SelectMany(l => l).FirstOrDefault(i => i.Id == id)?.ItemId;
        if (owner is not int itemId || _all.FirstOrDefault(s => s.Id == itemId) is not { } item) return;
        if (!Visible(item))
        {
            Search = "";
            if (!InPlaceView(item)) SetPlaceView(null);
            if (!Visible(item)) SelectedFilter = AllFilter;
        }
        Selected = item;
    }
}
