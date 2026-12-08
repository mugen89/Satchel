using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>2.0.0: a line of "Starts with Windows" — what starts, and the Software entry it is (when there's one).</summary>
public sealed partial class StartupRow(StartupEntry entry, SoftwareItem? item) : ObservableObject
{
    public StartupEntry Entry { get; } = entry;
    [ObservableProperty] private SoftwareItem? _item = item;

    public string Title => Item?.DisplayName ?? Entry.Name;
    /// <summary>What it's for (the first line), from its Software entry.</summary>
    public string Purpose => Item == null ? "Not in Software"
        : Item.HasPurpose ? Item.Purpose.Trim().Split('\n')[0].Trim() : "In Software — what it's for isn't said yet";
    public bool IsInSoftware => Item != null;
    public bool IsOff => Entry.IsOff;
    public bool FileMissing => Entry.FileMissing;
    public string Command => Entry.Command;
    /// <summary>"Registry · your account" — with its name there when that isn't the title.</summary>
    public string Where => Entry.SourceText + (string.Equals(Entry.Name, Title, StringComparison.CurrentCultureIgnoreCase) ? "" : " · “" + Entry.Name + "”");

    partial void OnItemChanged(SoftwareItem? value)
    {
        foreach (var n in new[] { nameof(Title), nameof(Purpose), nameof(IsInSoftware), nameof(Where) }) OnPropertyChanged(n);
    }
}

/// <summary>
/// 2.0.0: Software's "Starts with Windows" — what Windows starts as you sign in on this PC (the Run keys, the Startup
/// folders and apps' startup tasks, with what's turned off), each with what it's for from its Software entry; one that
/// isn't in Software can be added. Only read: nothing on Windows is changed here.
/// </summary>
public sealed partial class SoftwareViewModel
{
    public SideFilter StartupFilter { get; }
    public ObservableCollection<StartupRow> StartupRows { get; } = [];
    private int _startupReads;

    public bool IsStartupOpen => ReferenceEquals(SelectedFilter, StartupFilter);
    public bool HasStartupRows => StartupRows.Count > 0;

    /// <summary>"9 start with Windows · 2 turned off · 4 in Software — on DESK-1".</summary>
    public string StartupCaption
    {
        get
        {
            int on = StartupRows.Count(r => !r.IsOff), off = StartupRows.Count(r => r.IsOff), known = StartupRows.Count(r => r.IsInSoftware);
            var parts = new List<string> { on == 1 ? "1 starts with Windows" : $"{on} start with Windows" };
            if (off > 0) parts.Add($"{off} turned off");
            if (StartupRows.Count > 0) parts.Add(known == StartupRows.Count ? "all in Software" : $"{known} in Software");
            return string.Join(" · ", parts) + $" — on {SoftwareService.ThisComputer}";
        }
    }

    /// <summary>The entry's file at this place, else the one written on it.</summary>
    private static string PathHere(SoftwareItem s) => s.HerePath.Length > 0 ? s.HerePath : s.Path.Length > 0 ? SoftwareService.Expand(s.Path) : "";

    /// <summary>Reads what starts with Windows here again (quick: a few registry keys and shortcuts, off the UI thread).</summary>
    public async Task LookAtStartupAsync()
    {
        int read = ++_startupReads;
        var entries = await Task.Run(StartupApps.Read);
        // a later look is on its way (Software opened again, the view picked): that one is shown
        if (read != _startupReads) return;
        var items = _all.ToList();
        StartupRows.Clear();
        foreach (var e in entries) StartupRows.Add(new StartupRow(e, StartupApps.MatchIn(items, e, PathHere)));
        StartupFilter.Count = entries.Count(e => !e.IsOff);
        RaiseStartup();
    }

    private void RaiseStartup()
    {
        foreach (var n in new[] { nameof(IsStartupOpen), nameof(IsListShown), nameof(HasStartupRows), nameof(StartupCaption) }) OnPropertyChanged(n);
    }

    [RelayCommand]
    private Task LookAtStartup() => LookAtStartupAsync();

    /// <summary>Its Software entry, in Everything.</summary>
    [RelayCommand]
    private void OpenStartupItem(StartupRow? row)
    {
        if (row?.Item is not { } item || !_all.Contains(item)) return;
        Search = "";
        SelectedFilter = AllFilter;
        if (!InPlaceView(item)) SetPlaceView(null);
        Selected = item;
    }

    /// <summary>One that isn't in Software becomes an entry: its name, its file (found by it), installed here, its icon.</summary>
    [RelayCommand]
    private async Task AddStartupToSoftware(StartupRow? row)
    {
        if (row == null || row.Item != null) return;
        var e = row.Entry;
        // read again since (the rows are new): already added from one of them
        if (StartupRows.Any(r => r.Item != null && r.Entry == e)) return;
        bool hasFile = e.ExePath.Length > 0 && !e.FileMissing;
        var s = new SoftwareItem
        {
            Kind = SoftwareKind.Program, Name = e.Name, Path = e.ExePath.Length > 0 ? SoftwareService.Shorten(e.ExePath) : "",
            DetectBy = e.ExePath.Length > 0 ? SoftwareDetect.File : SoftwareDetect.Hand, SortOrder = _all.Count == 0 ? 0 : _all.Max(x => x.SortOrder) + 1
        };
        if (ThisPlace is { } place && hasFile) s.SetAt(place.Id, a => { a.Installed = true; a.CheckedAt = DateTime.Now; });
        await _store.AddAsync(s);
        s.PropertyChanged += OnItemChanged;
        _all.Add(s);
        _links.ItemsChanged();
        Refresh(s);
        RefreshSide();
        Apply();
        // this row, and the one shown for it now if the list was read again meanwhile
        row.Item = s;
        foreach (var r in StartupRows.Where(r => r.Item == null && r.Entry == e)) r.Item = s;
        RaiseStartup();
        _toasts.Show($"{s.DisplayName} added to Software — say what it's for", ToastKind.Success, "Open", () => OpenStartupItem(row), durationMs: 5000);
        // its icon, out of the way
        if (hasFile && await Task.Run(() => SoftwareService.IconPng(e.ExePath)) is { } png)
        {
            s.Icon = png;
            await FlushAsync();
        }
    }

    /// <summary>Windows' own list, to turn one on or off (Satchel only reads it).</summary>
    [RelayCommand]
    private void OpenWindowsStartupSettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { _toasts.Info("Windows' Settings didn't open — Task Manager has the same list (Startup apps)"); }
    }
}
