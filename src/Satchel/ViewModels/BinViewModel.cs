using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>2.0.0: one thing in "Recently deleted".</summary>
public sealed class BinRow
{
    /// <summary>Where it waits: the bin itself, the Notes trash, or the File vault's.</summary>
    public const string Kept = "bin", TrashedNote = "note", TrashedFile = "file";

    public required string Source { get; init; }
    /// <summary>The entry's id (in the bin), or the note's or file's.</summary>
    public int Id { get; init; }
    public required string Tab { get; init; }
    public required string TabTitle { get; init; }
    public required string Glyph { get; init; }
    public required string Title { get; init; }
    /// <summary>What it was: "board, and 12 things with it".</summary>
    public required string What { get; init; }
    public DateTime DeletedAt { get; init; }
    /// <summary>"30 days left", "Goes for good today", "Waits in the Notes trash until it's emptied".</summary>
    public required string Left { get; init; }
    /// <summary>Three days or less to go.</summary>
    public bool Soon { get; init; }
    public string When => Format.Time(DeletedAt);
    internal BinEntry? Entry { get; init; }
}

/// <summary>2.0.0: the things deleted on one day.</summary>
public sealed class BinDay(string title, IReadOnlyList<BinRow> rows)
{
    public string Title { get; } = title;
    public IReadOnlyList<BinRow> Rows { get; } = rows;
}

/// <summary>2.0.0: a tab to show only what was deleted from it ("" = all).</summary>
public sealed partial class BinTab(string key, string title, string glyph, int count) : ObservableObject
{
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Glyph { get; } = glyph;
    public int Count { get; } = count;
    [ObservableProperty] private bool _isSelected;
}

/// <summary>
/// 2.0.0: "Recently deleted" — what was deleted in any tab, for 30 days: put it back as it was, or let it go for good. The
/// Notes trash and the File vault's are shown here too, as they are (notes wait until the trash is emptied).
/// </summary>
public sealed partial class BinViewModel : PageViewModel
{
    /// <summary>The tabs as the sidebar names them (the shell sets it): what each row was deleted from.</summary>
    internal static IReadOnlyDictionary<string, NavItem> TabItems { get; set; } = new Dictionary<string, NavItem>();

    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly FileVault _vault;
    private List<BinRow> _all = [];
    private bool _busy;

    public BinViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, FileVault vault)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _vault = vault;
    }

    public override string Title => "Recently deleted";
    public ObservableCollection<BinDay> Days { get; } = [];
    public ObservableCollection<BinTab> Tabs { get; } = [];
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _tab = "";
    /// <summary>Nothing deleted lately.</summary>
    [ObservableProperty] private bool _isEmpty;
    /// <summary>Things here, but none that fit the search or the tab.</summary>
    [ObservableProperty] private bool _noMatch;
    [ObservableProperty] private bool _hasShown;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private bool _isLoading;

    partial void OnSearchChanged(string value) => Apply();

    partial void OnTabChanged(string value)
    {
        foreach (var t in Tabs) t.IsSelected = t.Key == value;
        Apply();
    }

    public override async Task OnNavigatedToAsync(object? parameter) => await LoadAsync();

    [RelayCommand]
    public async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            await _store.PurgeBinAsync();
            var (entries, notes, files) = await _store.RunAsync(db => (
                db.BinEntries.AsNoTracking().OrderByDescending(e => e.DeletedAt).ToList(),
                db.Notes.AsNoTracking().Where(n => n.IsTrashed)
                    .Select(n => new TrashedNote(n.Id, n.Title, n.Type, n.JournalDate, n.TrashedAt, n.UpdatedAt)).ToList(),
                db.VaultFiles.AsNoTracking().Where(f => f.TrashedAt != null)
                    .Select(f => new TrashedFile(f.Id, f.Name, f.FileName, f.TrashedAt!.Value)).ToList()));
            var rows = new List<BinRow>(entries.Count + notes.Count + files.Count);
            foreach (var e in entries) rows.Add(RowOf(e));
            foreach (var n in notes)
            {
                var shown = new Note { Title = n.Title, Type = n.Type, JournalDate = n.JournalDate };
                rows.Add(new BinRow
                {
                    Source = BinRow.TrashedNote, Id = n.Id, Tab = "Notes", TabTitle = TabTitle("Notes"), Glyph = TabGlyph("Notes"),
                    Title = shown.DisplayTitle, What = "note, in the Notes trash", DeletedAt = n.TrashedAt ?? n.UpdatedAt,
                    Left = "Waits in the Notes trash until it's emptied"
                });
            }
            foreach (var f in files)
            {
                var (left, soon) = Left(f.TrashedAt, FileVault.TrashDays);
                rows.Add(new BinRow
                {
                    Source = BinRow.TrashedFile, Id = f.Id, Tab = "Files", TabTitle = TabTitle("Files"), Glyph = TabGlyph("Files"),
                    Title = string.IsNullOrWhiteSpace(f.Name) ? (string.IsNullOrWhiteSpace(f.FileName) ? "Untitled file" : f.FileName) : f.Name,
                    What = "file, in the File vault's trash", DeletedAt = f.TrashedAt, Left = left, Soon = soon
                });
            }
            _all = rows.OrderByDescending(r => r.DeletedAt).ToList();
            BuildTabs();
            Apply();
        }
        catch (Exception ex)
        {
            App.Log("Recently deleted", ex);
            _toasts.Error("Recently deleted couldn't be read.");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private sealed record TrashedNote(int Id, string Title, NoteType Type, DateTime? JournalDate, DateTime? TrashedAt, DateTime UpdatedAt);
    private sealed record TrashedFile(int Id, string Name, string FileName, DateTime TrashedAt);

    private static BinRow RowOf(BinEntry e)
    {
        var kind = BinKinds.Of(e.ItemType);
        string what = kind?.Text(e.Count) ?? (e.Count == 1 ? "item" : $"{e.Count} items");
        int more = e.Rows - e.Count;
        if (more > 0) what += more == 1 ? ", and 1 thing with it" : $", and {more:#,0} things with it";
        if (e.Size >= 256 * 1024) what += " · " + Format.Bytes(e.Size);
        var (left, soon) = Left(e.DeletedAt, Bin.Days);
        return new BinRow
        {
            Source = BinRow.Kept, Id = e.Id, Tab = e.Tab, TabTitle = TabTitle(e.Tab), Glyph = TabGlyph(e.Tab),
            Title = string.IsNullOrWhiteSpace(e.Title) ? "Untitled " + (kind?.One ?? "item") : e.Title,
            What = what, DeletedAt = e.DeletedAt, Left = left, Soon = soon, Entry = e
        };
    }

    /// <summary>By the calendar: "30 days left" (deleted today), "1 day left" (goes tomorrow), "Goes for good today".</summary>
    private static (string Text, bool Soon) Left(DateTime deletedAt, int days)
    {
        int whole = (deletedAt.AddDays(days).Date - DateTime.Today).Days;
        return whole switch
        {
            < 1 => ("Goes for good today", true),
            1 => ("1 day left", true),
            _ => ($"{whole} days left", whole <= 3)
        };
    }

    private static string TabTitle(string key) => TabItems.TryGetValue(key, out var item) ? item.Title : key;
    private static string TabGlyph(string key) => TabItems.TryGetValue(key, out var item) ? item.Glyph : Glyphs.Delete;

    private void BuildTabs()
    {
        var counts = _all.GroupBy(r => r.Tab).Select(g => (Key: g.Key, Count: g.Count())).OrderBy(g => TabTitle(g.Key), StringComparer.CurrentCultureIgnoreCase).ToList();
        if (Tab.Length > 0 && !counts.Any(c => c.Key == Tab)) Tab = "";
        Tabs.Clear();
        if (counts.Count < 2) return;
        Tabs.Add(new BinTab("", "All", Glyphs.Delete, _all.Count) { IsSelected = Tab.Length == 0 });
        foreach (var (key, count) in counts) Tabs.Add(new BinTab(key, TabTitle(key), TabGlyph(key), count) { IsSelected = Tab == key });
    }

    private IEnumerable<BinRow> Shown()
    {
        var q = Search.Trim();
        return _all.Where(r => (Tab.Length == 0 || r.Tab == Tab)
                               && (q.Length == 0 || r.Title.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                                   || r.What.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                                   || r.TabTitle.Contains(q, StringComparison.CurrentCultureIgnoreCase)));
    }

    private void Apply()
    {
        var shown = Shown().ToList();
        Days.Clear();
        foreach (var day in shown.GroupBy(r => r.DeletedAt.Date))
            Days.Add(new BinDay(Format.FriendlyDay(day.Key), day.ToList()));
        IsEmpty = _all.Count == 0;
        NoMatch = !IsEmpty && shown.Count == 0;
        HasShown = shown.Count > 0;
        long size = _all.Where(r => r.Entry != null).Sum(r => r.Entry!.Size);
        Summary = IsEmpty ? "" : $"{Count(_all.Count)}{(size >= 1024 * 1024 ? " · " + Format.Bytes(size) : "")}";
    }

    private static string Count(int n) => n == 1 ? "1 thing" : $"{n:#,0} things";

    [RelayCommand]
    private void ShowTab(BinTab? tab) => Tab = tab?.Key ?? "";

    [RelayCommand]
    private async Task Restore(BinRow? row)
    {
        if (row == null || _busy) return;
        _busy = true;
        try
        {
            switch (row.Source)
            {
                case BinRow.Kept:
                {
                    var back = await _store.RestoreFromBinAsync(row.Id);
                    if (back.Problem != null)
                    {
                        var also = back.Missing != null ? " If that's here too, put it back first." : "";
                        _toasts.Show($"“{row.Title}” can't come back: {Lower(back.Problem)}{also}", ToastKind.Warning, durationMs: 7000);
                        if (back.Entry == null) await LoadAsync();
                        return;
                    }
                    await _nav.RestoredAsync(back.Tables, this);
                    var kind = BinKinds.Of(row.Entry?.ItemType ?? "");
                    var ids = row.Entry?.Ids.ToList() ?? [];
                    var open = ids.Count == 1 ? kind?.Open?.Invoke(ids[0]) : null;
                    _toasts.Show($"“{row.Title}” is back in {row.TabTitle}", ToastKind.Success, "Open", () => _nav.NavigateTo(row.Tab, open), 6000);
                    break;
                }
                case BinRow.TrashedNote:
                    await _store.RunAsync(db => db.Notes.Where(n => n.Id == row.Id)
                        .ExecuteUpdate(s => s.SetProperty(n => n.IsTrashed, false).SetProperty(n => n.TrashedAt, (DateTime?)null)));
                    await _nav.RestoredAsync(["Notes"], this);
                    _toasts.Show($"“{row.Title}” is back in Notes", ToastKind.Success, "Open", () => _nav.NavigateTo("Notes", row.Id), 6000);
                    break;
                case BinRow.TrashedFile:
                    await _store.RunAsync(db => db.VaultFiles.Where(f => f.Id == row.Id).ExecuteUpdate(s => s.SetProperty(f => f.TrashedAt, (DateTime?)null)));
                    await _nav.RestoredAsync(["VaultFiles"], this);
                    _toasts.Show($"“{row.Title}” is back in the File vault", ToastKind.Success, "Open", () => _nav.NavigateTo("Files"), 6000);
                    break;
            }
            _all.Remove(row);
            BuildTabs();
            Apply();
        }
        catch (Exception ex)
        {
            App.Log("Putting back from Recently deleted", ex);
            _toasts.Error($"“{row.Title}” couldn't be put back.");
            await LoadAsync();
        }
        finally
        {
            _busy = false;
        }
    }

    private static string Lower(string text) => text.Length > 0 ? char.ToLowerInvariant(text[0]) + text[1..] : text;

    [RelayCommand]
    private async Task DeleteForGood(BinRow? row)
    {
        if (row == null || _busy) return;
        if (!await _dialogs.ConfirmAsync("Delete for good?", $"“{row.Title}” can't be put back after this.", "Delete for good", danger: true)) return;
        await ForgetAsync([row]);
    }

    [RelayCommand]
    private async Task Empty()
    {
        var rows = Shown().ToList();
        if (rows.Count == 0 || _busy) return;
        int notes = rows.Count(r => r.Source == BinRow.TrashedNote), files = rows.Count(r => r.Source == BinRow.TrashedFile);
        var also = (notes, files) switch
        {
            (> 0, > 0) => $" That's {Plural(notes, "note")} in the Notes trash and {Plural(files, "file")} in the File vault's trash too.",
            (> 0, _) => $" That's {Plural(notes, "note")} in the Notes trash too.",
            (_, > 0) => $" That's {Plural(files, "file")} in the File vault's trash too.",
            _ => ""
        };
        bool all = rows.Count == _all.Count;
        if (!await _dialogs.ConfirmAsync(all ? "Empty Recently deleted?" : "Delete these for good?",
                $"{(rows.Count == 1 ? "It" : $"All {rows.Count:#,0}")} can't be put back after this.{also}", "Delete for good", danger: true)) return;
        await ForgetAsync(rows);
    }

    private static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n:#,0} {word}s";

    /// <summary>Lets these go for good.</summary>
    private async Task ForgetAsync(IReadOnlyCollection<BinRow> rows)
    {
        _busy = true;
        try
        {
            var kept = rows.Where(r => r.Source == BinRow.Kept).Select(r => r.Id).ToList();
            var notes = rows.Where(r => r.Source == BinRow.TrashedNote).Select(r => r.Id).ToList();
            var files = rows.Where(r => r.Source == BinRow.TrashedFile).Select(r => r.Id).ToList();
            if (kept.Count > 0) await _store.DeleteFromBinAsync(kept);
            if (notes.Count > 0)
            {
                await _store.RunAsync(db => db.Notes.Where(n => n.IsTrashed && notes.Contains(n.Id)).ExecuteDelete());
                await _nav.RestoredAsync(["Notes"], this);
            }
            if (files.Count > 0)
            {
                await _vault.DeleteForeverAsync(files.Select(id => new VaultFile { Id = id }).ToList());
                await _nav.RestoredAsync(["VaultFiles"], this);
            }
            foreach (var r in rows) _all.Remove(r);
            BuildTabs();
            Apply();
            _toasts.Success(rows.Count == 1 ? "Deleted for good" : $"{rows.Count:#,0} things deleted for good");
        }
        catch (Exception ex)
        {
            App.Log("Recently deleted: deleting for good", ex);
            _toasts.Error("That couldn't be deleted.");
            await LoadAsync();
        }
        finally
        {
            _busy = false;
        }
    }
}
