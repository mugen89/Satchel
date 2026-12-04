using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Import;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>
/// Cheat sheets from files and pasted text, and a sheet as a file (1.5.17). Whatever is brought in is shown first; bringing in
/// the same file again updates its sheet; every import can be undone.
/// </summary>
public sealed partial class CheatSheetsViewModel
{
    /// <summary>The open sheet, when it's one of yours.</summary>
    private CheatSheet? OpenSheet => CanEdit ? Selected : null;

    [RelayCommand]
    private async Task Import()
    {
        var dialog = new OpenFileDialog { Title = "Import cheat sheets", Filter = CheatSheetImport.DialogFilter, Multiselect = true };
        if (dialog.ShowDialog() != true) return;
        await ImportFilesAsync(dialog.FileNames);
    }

    [RelayCommand]
    private async Task Paste()
    {
        await EnsureLoadedAsync();
        await BringInAsync(new CheatImportDialogViewModel(_all, OpenSheet));
    }

    /// <summary>Files picked or dropped: read, shown, and brought in when that's confirmed.</summary>
    public async Task ImportFilesAsync(IEnumerable<string> paths)
    {
        await EnsureLoadedAsync();
        var files = paths.ToList();
        if (files.Count == 0) return;
        var items = new List<CheatImportItem>();
        foreach (var path in files)
        {
            var name = Path.GetFileName(path);
            // the file is read once; with or without its text, what it says is worked out from what was read
            byte[] bytes = [];
            CheatDraft? first = null;
            string? problem = null;
            try
            {
                bytes = await Task.Run(() => CheatSheetImport.Load(path));
                if (!CheatSheetImport.IsSupported(path) && bytes.AsSpan(0, Math.Min(bytes.Length, 2048)).Contains((byte)0)) throw new InvalidDataException("This kind of file can't be read as a cheat sheet.");
                first = await Task.Run(() => CheatSheetImport.Read(bytes, name));
            }
            catch (InvalidDataException ex) { problem = ex.Message; }
            catch (Exception ex)
            {
                App.Log("Cheat sheet import", ex);
                problem = ex is IOException or UnauthorizedAccessException ? "The file couldn't be opened." : "The file couldn't be read.";
            }
            items.Add(new CheatImportItem(name, keep => problem != null ? throw new InvalidDataException(problem) : keep && first != null ? first : CheatSheetImport.Read(bytes, name, keep), _all, OpenSheet));
        }
        if (items.All(i => !i.IsReady))
        {
            _toasts.Warning(items.Count == 1 ? $"{items[0].FileName}: {items[0].Problem}" : $"None of these {items.Count} files could be read as cheat sheets");
            return;
        }
        await BringInAsync(new CheatImportDialogViewModel(items));
    }

    private async Task BringInAsync(CheatImportDialogViewModel dialog)
    {
        if (await _dialogs.ShowAsync(dialog) is not List<CheatImportItem> { Count: > 0 } items) return;
        await ApplyAsync(items);
    }

    private sealed record Before(CheatSheet Sheet, string Title, string Description, string Content, string Icon, string Color, string Source);

    private async Task ApplyAsync(List<CheatImportItem> items)
    {
        await FlushAsync();
        IsEditing = false;
        var added = new List<CheatSheet>();
        var before = new List<Before>();
        CheatSheet? last = null;
        foreach (var item in items)
        {
            if (item.Draft is not { } draft) continue;
            if (item.Target is { Kind: not CheatTargetKind.New, Sheet: { } sheet } target && _all.Contains(sheet))
            {
                before.Add(new Before(sheet, sheet.Title, sheet.Description, sheet.Content, sheet.Icon, sheet.Color, sheet.Source));
                if (target.Kind == CheatTargetKind.Replace)
                {
                    sheet.Title = item.Title.Trim();
                    sheet.Description = item.Description.Trim();
                    sheet.Color = item.Color;
                    sheet.Content = draft.Content;
                    if (item.FileName.Length > 0) sheet.Source = item.FileName;
                }
                else sheet.Content = sheet.Content.TrimEnd().Length == 0 ? draft.Content : sheet.Content.TrimEnd() + "\n\n" + (draft.Content.StartsWith('#') ? "" : "#\n") + draft.Content;
                last = sheet;
                continue;
            }
            var made = new CheatSheet
            {
                Title = item.Title.Trim(), Description = item.Description.Trim(), Icon = item.Icon, Color = item.Color, Columns = draft.Columns,
                Content = draft.Content, Tags = draft.Tags, Source = item.FileName, SortOrder = NextOrder
            };
            await _store.AddAsync(made);
            _all.Add(made);
            added.Add(made);
            last = made;
        }
        _saveTimer.Stop();
        _dirty.Clear();
        var changed = before.Select(b => b.Sheet).Distinct().ToList();
        foreach (var s in changed) s.UpdatedAt = DateTime.Now;
        await _store.UpdateRangeAsync(changed);
        if (last == null) return;
        Search = "";
        SearchAll = false;
        RebuildList();
        Selected = last;
        Build();
        ScrollToTop?.Invoke();
        var rows = items.Sum(i => i.Draft?.Rows ?? 0);
        bool appended = items.Count == 1 && items[0].Target?.Kind == CheatTargetKind.Append;
        var text = added.Count + changed.Count > 1 ? $"{added.Count + changed.Count} sheets imported — {rows:N0} rows"
            : appended ? $"{(rows == 1 ? "1 row" : $"{rows:N0} rows")} added to “{last.DisplayTitle}”"
            : changed.Count == 1 ? $"“{last.DisplayTitle}” updated — {rows:N0} rows" : $"“{last.DisplayTitle}” imported — {rows:N0} rows";
        _toasts.Show(text, ToastKind.Success, "Undo", () => _ = UndoAsync(added, before), 9000);
    }

    private double NextOrder => _all.Count == 0 ? 0 : _all.Max(s => s.SortOrder) + 1;

    private async Task UndoAsync(List<CheatSheet> added, List<Before> before)
    {
        await FlushAsync();
        foreach (var sheet in added.Where(_all.Contains).ToList())
        {
            _all.Remove(sheet);
            await _store.DeleteForGoodAsync(sheet); // taking back an import: not for Recently deleted
        }
        // the last change of a sheet is taken back first
        foreach (var b in Enumerable.Reverse(before))
            if (_all.Contains(b.Sheet))
                (b.Sheet.Title, b.Sheet.Description, b.Sheet.Content, b.Sheet.Icon, b.Sheet.Color, b.Sheet.Source) = (b.Title, b.Description, b.Content, b.Icon, b.Color, b.Source);
        _saveTimer.Stop();
        _dirty.Clear();
        await _store.UpdateRangeAsync(before.Select(b => b.Sheet).Distinct().Where(_all.Contains).ToList());
        RebuildList();
        Build();
        _toasts.Success("The import was undone");
    }

    // ----- a sheet as a file -----

    [RelayCommand]
    private async Task SaveAsFile()
    {
        if (Selected == null) return;
        var dialog = new SaveFileDialog { FileName = FileVault.SafeFileName(Selected.DisplayTitle) + ".md", Filter = "Markdown (can be imported again)|*.md|Text|*.txt", Title = "Save the sheet as a file" };
        if (dialog.ShowDialog() != true) return;
        await SaveAsFileAsync(dialog.FileName);
    }

    public async Task<bool> SaveAsFileAsync(string path)
    {
        if (Selected is not { } sheet) return false;
        try
        {
            await File.WriteAllTextAsync(path, CheatSheetImport.Export(sheet, sheet.Content), new UTF8Encoding(false));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _toasts.Warning("The file couldn't be saved there");
            return false;
        }
        _toasts.Success("Saved — the file can be imported on any computer with Satchel");
        return true;
    }
}
