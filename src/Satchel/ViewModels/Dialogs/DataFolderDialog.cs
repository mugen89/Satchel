using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>A data folder in the gear's list (1.5.13): the usual one, or one used before.</summary>
public sealed partial class DataFolderRow : ObservableObject
{
    public DataFolderRow(string name, string folder, bool isDefault, bool isCurrent)
    {
        Name = name;
        Folder = folder;
        IsDefault = isDefault;
        IsCurrent = isCurrent;
        // only looked for here (whether it can be written to is found out when it's opened)
        bool there;
        try { there = isDefault || Directory.Exists(folder); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { there = false; }
        IsMissing = !there;
        Status = isCurrent ? "Open now" : !there ? "Not there now" : DataFolders.HasData(folder) ? "Has its data" : "Empty — a new Satchel";
    }

    public string Name { get; }
    /// <summary>The folder, made real.</summary>
    public string Folder { get; }
    public bool IsDefault { get; }
    public bool IsCurrent { get; }
    /// <summary>It isn't there (a drive not plugged in) or can't be written to.</summary>
    public bool IsMissing { get; }
    public string Status { get; }
    public bool CanOpen => !IsCurrent && !IsMissing;
    public bool CanForget => !IsDefault && !IsCurrent;
    public string Glyph => IsDefault ? Glyphs.Home : Glyphs.Folder;
}

/// <summary>
/// The gear on the sign-in window (1.5.13): which data folder Satchel opens. Each folder is a Satchel of its own — its own
/// password, notes, everything — so a folder is a profile: the usual one next to Satchel.exe, one made new ("Work"), or one
/// picked anywhere. Opening one closes Satchel and opens it again on that folder.
/// </summary>
public sealed partial class DataFolderDialogViewModel : DialogViewModel
{
    private readonly DialogService _dialogs;

    public DataFolderDialogViewModel(DialogService dialogs)
    {
        _dialogs = dialogs;
        Build();
    }

    public override double DialogWidth => 560;
    public ObservableCollection<DataFolderRow> Rows { get; } = [];
    public string CurrentName => DataFolders.CurrentName;
    public string CurrentFolder => AppPaths.DataDirectory;
    public bool IsDefault => DataFolders.IsDefault;
    public bool IsFixed => DataFolders.IsFixed;
    public bool CanSwitch => !DataFolders.IsFixed;

    [ObservableProperty] private string? _error;

    private void Build()
    {
        Rows.Clear();
        var book = DataFolders.Read();
        Rows.Add(new DataFolderRow(DataFolders.DefaultName, DataFolders.DefaultFolder, true, DataFolders.IsDefault));
        foreach (var f in book.Folders)
        {
            var folder = DataFolders.Expand(f.Path);
            if (folder.Length == 0 || DataFolders.Same(folder, DataFolders.DefaultFolder) || Rows.Any(r => DataFolders.Same(r.Folder, folder))) continue;
            Rows.Add(new DataFolderRow(DataFolders.NameOf(book, folder), folder, false, DataFolders.Same(folder, AppPaths.DataDirectory)));
        }
        // the one open now, when it isn't in the list (picked before 1.5.13 kept a list, or given another way)
        if (!Rows.Any(r => r.IsCurrent))
            Rows.Add(new DataFolderRow(DataFolders.NameOf(book, AppPaths.DataDirectory), AppPaths.DataDirectory, false, true));
    }

    private void Open(string folder, string? name = null)
    {
        Error = DataFolders.SwitchTo(folder, name);
        if (Error == null) Close(true);
    }

    [RelayCommand]
    private void OpenFolder(DataFolderRow? row)
    {
        if (row == null || row.IsCurrent) return;
        if (row.IsMissing) { Error = $"“{row.Name}” isn't there now ({row.Folder}) — plug its drive in, or forget it"; return; }
        Open(row.IsDefault ? "" : row.Folder);
    }

    [RelayCommand]
    private void BackToDefault() => Open("");

    /// <summary>A new, empty Satchel next to the usual one (Profiles\Name) — you make its password when it opens.</summary>
    [RelayCommand]
    private async Task NewProfile()
    {
        var name = await _dialogs.PromptAsync("New profile", "A Satchel of its own — its own password and everything in it. It's made next to the usual data folder.",
            "", "Work, Family, Testing…", "Make and open it");
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();
        // one profile per name (two "Work"s couldn't be told apart in the list)
        if (Rows.FirstOrDefault(r => r.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)) is { } taken)
        {
            Error = $"There's a data folder called “{taken.Name}” already — open it from the list, or pick another name";
            return;
        }
        var parent = Path.Combine(Path.GetDirectoryName(DataFolders.DefaultFolder.TrimEnd('\\', '/')) ?? AppPaths.AppDirectory, "Profiles");
        var safe = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c)).Trim(' ', '.');
        if (safe.Length == 0) safe = "Profile";
        var folder = Path.Combine(parent, safe);
        for (int i = 2; Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any(); i++) folder = Path.Combine(parent, $"{safe} {i}");
        try { Directory.CreateDirectory(folder); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Error = "The folder couldn't be made: " + ex.Message; return; }
        Open(folder, name);
    }

    /// <summary>Tests: the folder "Another folder…" picks (no folder picker opens).</summary>
    internal static Func<string?>? FolderCatcher { get; set; }

    /// <summary>Any folder: one with Satchel's data in it (a copy, another drive), or an empty one for a new Satchel.</summary>
    [RelayCommand]
    private async Task AddFolder()
    {
        string folder;
        if (FolderCatcher is { } pick)
        {
            if (pick() is not { Length: > 0 } picked) return;
            folder = picked;
        }
        else
        {
            var dialog = new OpenFolderDialog { Title = "Which data folder should Satchel open?" };
            if (dialog.ShowDialog() != true) return;
            folder = dialog.FolderName;
        }
        // Satchel's own folder picked (the one with Satchel.exe): its data folder is meant
        if (!DataFolders.HasData(folder) && DataFolders.HasData(Path.Combine(folder, "Data"))) folder = Path.Combine(folder, "Data");
        if (DataFolders.Same(folder, AppPaths.DataDirectory)) { Error = "That's the folder open now"; return; }
        // a folder with other things in it (Documents, a drive's root): Satchel's files go in a folder of their own there
        bool other;
        try { other = !DataFolders.HasData(folder) && Directory.EnumerateFileSystemEntries(folder).Any(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Error = "That folder can't be read: " + ex.Message; return; }
        if (other)
        {
            if (!await _dialogs.ConfirmAsync("That folder has other things in it",
                    "Satchel keeps its own files in its data folder (satchel.db, Backups, Logs…). Make a folder for them in there — “Satchel data” — and open that?",
                    "Make it and open it"))
                return;
            folder = Path.Combine(folder, "Satchel data");
            try { Directory.CreateDirectory(folder); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Error = "The folder couldn't be made: " + ex.Message; return; }
        }
        Open(folder);
    }

    [RelayCommand]
    private void Forget(DataFolderRow? row)
    {
        if (row is not { CanForget: true }) return;
        DataFolders.Forget(row.Folder);
        Build();
    }

    [RelayCommand]
    private async Task Rename(DataFolderRow? row)
    {
        if (row == null || row.IsDefault) return;
        var name = await _dialogs.PromptAsync("Its name", row.Folder, row.Name, "Work, Family, Testing…");
        if (string.IsNullOrWhiteSpace(name)) return;
        DataFolders.Rename(row.Folder, name);
        Build();
        OnPropertyChanged(nameof(CurrentName));
    }
}
