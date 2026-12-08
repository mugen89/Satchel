using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Text;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>A section of the open sheet, with the rows that match the search.</summary>
public sealed class CheatSectionView(string key, string title, IReadOnlyList<CheatRow> rows, IReadOnlyList<CheatRow> all, CheatSheet? from = null)
{
    /// <summary>The same section keeps its card while the sheet is searched or changed.</summary>
    public string Key { get; } = key;
    public string Title { get; } = title;
    public IReadOnlyList<CheatRow> Rows { get; } = rows;
    /// <summary>Every row of the section, whatever is searched for (its columns are as wide as these need).</summary>
    public IReadOnlyList<CheatRow> All { get; } = all;
    /// <summary>The sheet it's from (searching every sheet).</summary>
    public CheatSheet? SheetRef { get; } = from;
    /// <summary>2.0.0: the sheet it's from, always (its rows can be marked for Highlights).</summary>
    public CheatSheet? Owner { get; init; }
    public string Sheet => SheetRef?.DisplayTitle ?? "";
    public bool HasTitle => Title.Length > 0 || Sheet.Length > 0;
    public string Heading => Sheet.Length == 0 ? Title : Title.Length == 0 ? Sheet : $"{Sheet} · {Title}";

    /// <summary>The sections of a sheet's text, as they're shown.</summary>
    public static IReadOnlyList<CheatSectionView> Of(string sheet, IEnumerable<CheatSection> sections, CheatSheet? from = null)
    {
        var list = new List<CheatSectionView>();
        var seen = new Dictionary<string, int>();
        foreach (var s in sections)
        {
            if (s.Rows.Count == 0) continue;
            // two sections of a name: the second is another card
            int n = seen[s.Title] = seen.GetValueOrDefault(s.Title) + 1;
            list.Add(new CheatSectionView($"{sheet}/{s.Title}/{n}", s.Title, s.Rows, s.Rows, from) { Owner = from });
        }
        return list;
    }
}

/// <summary>
/// Cheat sheets: reference cards of your own (an app's keys, git / PowerShell / Docker commands, Excel formulas, poker),
/// in columns, searchable, printable on one page. Satchel's own keyboard shortcuts are the first sheet; ready-made sheets
/// are there to start from, and files and pasted text can be brought in (1.5.17).
/// <para>1.5.17: the sheet is drawn by one control (<see cref="Controls.CheatBoard"/>), what a sheet's text says is read once, and
/// the page's view is kept while you're on other tabs.</para>
/// </summary>
public sealed partial class CheatSheetsViewModel : PageViewModel, IDisposable, Controls.IKeepAlivePage
{
    public const string SatchelKey = "satchel";
    /// <summary>The most rows a search through every sheet shows.</summary>
    public const int MaxFound = 400;

    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly DispatcherTimer _saveTimer;
    private readonly HashSet<CheatSheet> _dirty = [];
    private readonly Dictionary<CheatSheet, (string Content, IReadOnlyList<CheatSectionView> Sections)> _read = [];
    private List<CheatSheet> _all = [];
    private bool _loaded;
    private Task? _loading;

    public CheatSheetsViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, HighlightService highlights)
    {
        _highlights = highlights;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _saveTimer.Tick += async (_, _) => await FlushAsync();
        SatchelSheet = new CheatSheet
        {
            Title = "Satchel", Description = "Every keyboard shortcut in Satchel (the F1 sheet)", TemplateKey = SatchelKey, Icon = Glyphs.Keyboard, Color = "teal", Columns = 3
        };
    }

    public override string Title => "Cheat sheets";

    public bool IsDisposed { get; private set; }

    /// <summary>Another sheet, or another search: the sheet shows from its top.</summary>
    public event Action? ScrollToTop;

    /// <summary>F5, or private items shown or hidden: the same sheet again.</summary>
    public override object? ReloadParameter => Selected is { Id: > 0 } s ? s.Id : IsBuiltIn ? "satchel" : null;

    /// <summary>2.0.0: the cheat sheet open (the top bar's pin button pins it to the sidebar); Satchel's own isn't one.</summary>
    public override SidebarPin? PinTarget => SidebarPin.For(Selected);

    /// <summary>Satchel's own shortcuts, always up to date (not saved, not editable).</summary>
    public CheatSheet SatchelSheet { get; }
    public ObservableCollection<CheatSheet> Sheets { get; } = [];
    public IReadOnlyList<CheatTemplate> Templates => CheatSheetTemplates.All;
    public static IReadOnlyList<int> ColumnChoices { get; } = [2, 3, 4];

    [ObservableProperty] private CheatSheet? _selected;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private bool _searchAll;
    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private string _matchText = "";
    /// <summary>The cards to show.</summary>
    [ObservableProperty] private IReadOnlyList<CheatSectionView> _sections = [];
    /// <summary>The words searched for.</summary>
    [ObservableProperty] private IReadOnlyList<string> _terms = [];

    public bool HasSelection => Selected != null;
    public bool IsBuiltIn => Selected?.TemplateKey == SatchelKey;
    public bool CanEdit => Selected != null && !IsBuiltIn;
    public bool IsEmpty => Sections.Count == 0;
    public bool IsSearching => Search.Trim().Length > 0;
    public bool IsNoMatch => IsEmpty && IsSearching && !IsEditing;

    partial void OnSelectedChanged(CheatSheet? oldValue, CheatSheet? newValue)
    {
        if (oldValue != null) oldValue.PropertyChanged -= OnSheetChanged;
        if (newValue != null) newValue.PropertyChanged += OnSheetChanged;
        if (newValue?.TemplateKey == SatchelKey) newValue.Content = CheatSheetParser.FromShortcuts(Shortcuts.All);
        IsEditing = false;
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(IsBuiltIn));
        OnPropertyChanged(nameof(CanEdit));
        Build();
        ScrollToTop?.Invoke();
    }

    partial void OnSearchChanged(string value)
    {
        OnPropertyChanged(nameof(IsSearching));
        Build();
        ScrollToTop?.Invoke();
    }

    partial void OnSearchAllChanged(bool value)
    {
        Build();
        ScrollToTop?.Invoke();
    }

    partial void OnIsEditingChanged(bool value) => OnPropertyChanged(nameof(IsNoMatch));

    private void OnSheetChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not CheatSheet s || s.TemplateKey == SatchelKey) return;
        if (e.PropertyName == nameof(CheatSheet.Content)) Build();
        else if (e.PropertyName == nameof(CheatSheet.DisplayTitle) && SearchAll && IsSearching) Build();
        if (e.PropertyName is nameof(CheatSheet.UpdatedAt) or nameof(CheatSheet.DisplayTitle) or nameof(CheatSheet.DisplayIcon) or nameof(CheatSheet.RowCount) or nameof(Entity.IsPrivate)) return;
        _dirty.Add(s);
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public override async Task FlushAsync()
    {
        _saveTimer.Stop();
        if (_dirty.Count == 0) return;
        var batch = _dirty.ToList();
        _dirty.Clear();
        foreach (var s in batch) s.UpdatedAt = DateTime.Now;
        await _store.UpdateRangeAsync(batch);
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        await EnsureLoadedAsync();
        // 2.0.0: opened for a sheet it hasn't got (brought back from the bin, say, since they were read): read them again
        if (parameter is int asked && asked > 0 && _all.All(s => s.Id != asked))
        {
            _loaded = false;
            await EnsureLoadedAsync();
        }
        // 2.0.0 Highlights: the rows marked (read each time: they may have changed in Highlights)
        await LoadMarksAsync();
        if (parameter is int id && Sheets.FirstOrDefault(s => s.Id == id) is { } sheet) Selected = sheet;
        else if (parameter is "new") await NewBlank();
        else if (parameter is "satchel") Selected = SatchelSheet;
        else if (parameter is "import") _ = ImportCommand.ExecuteAsync(null);
        else if (parameter is "paste") _ = PasteCommand.ExecuteAsync(null);
        // A ready-made sheet asked for by another tab (Stocks → Plan → the basics): yours if you have it, else made from the template.
        else if (parameter is string s && s.StartsWith("template:", StringComparison.Ordinal) && CheatSheetTemplates.Find(s[9..]) is { } template)
        {
            if (_all.FirstOrDefault(x => x.TemplateKey == template.Key) is { } mine) Selected = mine;
            else await NewFromTemplate(template);
        }
        else if (Selected == null) Selected = Sheets.FirstOrDefault();
    }

    public override void OnNewShortcut() => _ = NewBlank();

    public override bool OnEscape()
    {
        if (IsEditing) { IsEditing = false; return true; }
        if (Search.Length > 0) { Search = ""; return true; }
        return false;
    }

    /// <summary>The sheets, read once (an import may come before the page was ever opened).</summary>
    private Task EnsureLoadedAsync() => _loaded ? Task.CompletedTask : _loading ??= LoadAsync();

    private async Task LoadAsync()
    {
        try
        {
            _all = await _store.ListAsync<CheatSheet>(q => q.OrderBy(s => s.SortOrder).ThenBy(s => s.Id));
            _loaded = true;
        }
        finally { _loading = null; }
        RebuildList();
    }

    private void RebuildList()
    {
        var wanted = new List<CheatSheet> { SatchelSheet };
        wanted.AddRange(_all.OrderByDescending(s => s.IsFavorite).ThenBy(s => s.SortOrder).ThenBy(s => s.Title, StringComparer.CurrentCultureIgnoreCase));
        // the list changes where it changed (it was emptied and filled again)
        for (int i = Sheets.Count - 1; i >= 0; i--)
            if (!wanted.Contains(Sheets[i])) Sheets.RemoveAt(i);
        for (int i = 0; i < wanted.Count; i++)
        {
            int at = Sheets.IndexOf(wanted[i]);
            if (at < 0) Sheets.Insert(i, wanted[i]);
            else if (at != i) Sheets.Move(at, i);
        }
        foreach (var gone in _read.Keys.Where(s => s != SatchelSheet && !_all.Contains(s)).ToList()) _read.Remove(gone);
        if (Selected != null && !Sheets.Contains(Selected)) Selected = Sheets.FirstOrDefault();
    }

    /// <summary>A sheet's sections, read again only when its text has changed.</summary>
    private IReadOnlyList<CheatSectionView> Read(CheatSheet sheet)
    {
        if (_read.TryGetValue(sheet, out var had) && ReferenceEquals(had.Content, sheet.Content)) return had.Sections;
        var sections = CheatSectionView.Of(sheet.Id > 0 ? sheet.Id.ToString() : sheet.TemplateKey, CheatSheetParser.Parse(sheet.Content), sheet);
        _read[sheet] = (sheet.Content, sections);
        return sections;
    }

    /// <summary>The sections to show: the open sheet's (rows matching the search), or every sheet's matches.</summary>
    private void Build()
    {
        var terms = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        bool everywhere = SearchAll && terms.Length > 0;
        if (everywhere && SatchelSheet.Content.Length == 0) SatchelSheet.Content = CheatSheetParser.FromShortcuts(Shortcuts.All);
        int matches = 0, shown = 0;
        var list = new List<CheatSectionView>();
        IEnumerable<CheatSheet> sheets = everywhere ? Sheets : Selected == null ? [] : [Selected];
        foreach (var sheet in sheets)
        {
            foreach (var section in Read(sheet))
            {
                var rows = section.Rows;
                if (terms.Length > 0)
                {
                    rows = section.Rows.Where(r => CheatSheetParser.Matches(r, section.Title, terms)).ToList();
                    if (rows.Count == 0) continue;
                    if (rows.Count == section.Rows.Count) rows = section.Rows;
                }
                int count = 0;
                foreach (var r in rows) if (!r.IsNote) count++;
                matches += count;
                if (everywhere && shown >= MaxFound) continue;
                shown += count;
                list.Add(new CheatSectionView(section.Key, section.Title, rows, section.All, everywhere ? sheet : null) { Owner = sheet });
            }
        }
        Terms = terms;
        Sections = list;
        MatchText = terms.Length == 0 ? "" : shown < matches ? $"{matches:N0} matches — the first {shown:N0} shown" : matches == 1 ? "1 match" : $"{matches:N0} matches";
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsNoMatch));
    }

    // ----- commands -----

    [RelayCommand] private void Open(CheatSheet? s) { if (s != null) { Selected = s; if (SearchAll) SearchAll = false; } }
    [RelayCommand] private void ClearSearch() => Search = "";

    [RelayCommand]
    private void ToggleEdit()
    {
        if (!CanEdit) return;
        IsEditing = !IsEditing;
    }

    /// <summary>Clicking a card's name while every sheet is searched: that sheet, with the search still on.</summary>
    [RelayCommand]
    private void OpenFound(CheatSheet? sheet)
    {
        if (sheet == null) return;
        SearchAll = false;
        Selected = sheet;
    }

    /// <summary>Copies a row's command (or the keys, or the text).</summary>
    [RelayCommand]
    private void CopyRow(CheatRow? row)
    {
        if (row == null) return;
        SecureClipboard.Copy(row.Left.Trim(), sensitive: false, row.IsCommand ? "Copied" : "Copied: " + row.Left);
    }

    /// <summary>A row's menu: what it does, or the whole line.</summary>
    [RelayCommand]
    private void CopyWords(CheatRow? row)
    {
        if (row is { RightText.Length: > 0 }) SecureClipboard.Copy(row.RightText, sensitive: false, "Copied");
    }

    [RelayCommand]
    private void CopyLine(CheatRow? row)
    {
        if (row != null) SecureClipboard.Copy(row.Line, sensitive: false, "Copied");
    }

    [RelayCommand]
    private async Task NewBlank()
    {
        var sheet = new CheatSheet
        {
            Title = "New sheet", Color = "teal", Columns = 3,
            Content = "# A section\nCtrl+S | Save\ngit status | What changed\n> A note under the section\n\n# Another section\nA term | What it means\n"
        };
        await AddAsync(sheet);
        IsEditing = true;
    }

    [RelayCommand]
    private async Task NewFromTemplate(CheatTemplate? t)
    {
        if (t == null) return;
        var sheet = new CheatSheet
        {
            Title = t.Title, Description = t.Description, Icon = t.Icon, Color = t.Color, Columns = t.Columns, Content = t.Content.Trim() + "\n", TemplateKey = t.Key
        };
        await AddAsync(sheet);
        _toasts.Success($"“{t.Title}” added — it's yours to change (Edit)");
    }

    private async Task AddAsync(CheatSheet sheet)
    {
        sheet.SortOrder = NextOrder;
        await _store.AddAsync(sheet);
        _all.Add(sheet);
        RebuildList();
        Selected = sheet;
    }

    [RelayCommand]
    private async Task Duplicate()
    {
        if (Selected == null) return;
        await FlushAsync();
        var s = Selected;
        await AddAsync(new CheatSheet
        {
            Title = s.DisplayTitle + (IsBuiltIn ? "" : " (copy)"), Description = s.Description, Icon = s.Icon, Color = s.Color, Columns = s.Columns,
            Content = IsBuiltIn ? CheatSheetParser.FromShortcuts(Shortcuts.All) : s.Content, Tags = s.Tags
        });
    }

    [RelayCommand]
    private async Task ToggleFavorite()
    {
        if (!CanEdit || Selected == null) return;
        Selected.IsFavorite = !Selected.IsFavorite;
        await FlushAsync();
        RebuildList();
    }

    [RelayCommand]
    private async Task Look()
    {
        if (OpenSheet is not { } sheet) return;
        var dialog = new Dialogs.CategoryDialogViewModel("Name, icon and colour", "How the sheet looks in the list and on its page.", "Name", Dialogs.CategoryDialogViewModel.SheetIcons,
            sheet.Title, sheet.DisplayIcon, sheet.Color, saveText: "Save");
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        sheet.Title = dialog.Name;
        sheet.Icon = dialog.Icon == Glyphs.CheatSheet ? "" : dialog.Icon;
        sheet.Color = dialog.Color;
        await FlushAsync();
        RebuildList();
    }

    [RelayCommand]
    private void SetColumns(object? value)
    {
        if (!CanEdit || Selected == null) return;
        if (value is int n || (value is string text && int.TryParse(text, out n))) Selected.Columns = Math.Clamp(n, 1, 5);
    }

    [RelayCommand]
    private async Task Delete()
    {
        if (!CanEdit || Selected is not { } s) return;
        if (!await _dialogs.ConfirmAsync($"Delete “{s.DisplayTitle}”?", "The sheet and everything on it.", "Delete", danger: true)) return;
        await FlushAsync();
        _all.Remove(s);
        await _store.DeleteAsync(s);
        RebuildList();
        Selected = Sheets.FirstOrDefault();
    }

    [RelayCommand]
    private void CopyAsText()
    {
        if (Selected == null) return;
        var content = IsBuiltIn ? CheatSheetParser.FromShortcuts(Shortcuts.All) : Selected.Content;
        var sb = new StringBuilder(Selected.DisplayTitle).Append("\n\n");
        foreach (var section in CheatSheetParser.Parse(content))
        {
            if (section.HasTitle) sb.Append(section.Title).Append('\n');
            foreach (var r in section.Rows) sb.Append("  ").Append(r.IsNote || r.RightText.Length == 0 ? r.Line : $"{r.Left}  —  {r.RightText}").Append('\n');
            sb.Append('\n');
        }
        SecureClipboard.Copy(sb.ToString().TrimEnd(), sensitive: false, "The sheet is on the clipboard as text");
    }

    /// <summary>A PDF of the sheet on one page (landscape, in its columns; the text shrinks until it fits).</summary>
    [RelayCommand]
    private async Task Print()
    {
        if (Selected == null) return;
        var dialog = new SaveFileDialog { FileName = FileVault.SafeFileName(Selected.DisplayTitle) + ".pdf", Filter = "PDF|*.pdf", Title = "Save the sheet as a PDF" };
        if (dialog.ShowDialog() != true) return;
        var content = IsBuiltIn ? CheatSheetParser.FromShortcuts(Shortcuts.All) : Selected.Content;
        var html = PrintHtml(Selected, content);
        bool ok;
        try { ok = await HtmlPdf.SaveAsync(html, dialog.FileName, "A4", landscape: true); }
        catch (Exception ex) { App.Log("Cheat sheet PDF", ex); ok = false; }
        if (!ok) { _toasts.Warning("The PDF couldn't be made"); return; }
        _toasts.Show("Saved as a PDF", ToastKind.Success, "Open", () => Behaviors.UiCommands.OpenFile(dialog.FileName), 5000);
    }

    public static string PrintHtml(CheatSheet sheet, string content)
    {
        string E(string s) => WebUtility.HtmlEncode(s);
        // the words with their `code` and **bold**
        string Words(CheatRow r)
        {
            var text = r.RightText;
            if (r.RightSpans.Count == 0) return E(text);
            var html = new StringBuilder();
            int at = 0;
            foreach (var s in r.RightSpans.OrderBy(s => s.Start).ThenBy(s => s.IsCode ? 0 : 1))
            {
                if (s.Start < at || s.Start + s.Length > text.Length) continue;
                html.Append(E(text[at..s.Start])).Append(s.IsCode ? "<code>" : "<b>").Append(E(text.Substring(s.Start, s.Length))).Append(s.IsCode ? "</code>" : "</b>");
                at = s.Start + s.Length;
            }
            return html.Append(E(text[at..])).ToString();
        }
        var accent = ColorUtil.ToHex(Palettes.TagColor(sheet.Color, false));
        var sb = new StringBuilder();
        sb.Append($$"""
<!doctype html><html><head><meta charset="utf-8"><title>{{E(sheet.DisplayTitle)}}</title><style>
@page { size: A4 landscape; margin: 0 }
html,body{margin:0;background:#fff}
#page{width:1122px;height:793px;box-sizing:border-box;padding:26px 30px;overflow:hidden;font-family:"Segoe UI",system-ui,sans-serif;color:#1f2328}
h1{font-size:1.5em;margin:0 0 2px;color:{{accent}}}
.sub{color:#6a737d;font-size:.85em;margin-bottom:10px}
.cols{column-count:{{Math.Clamp(sheet.Columns, 1, 5)}};column-gap:22px}
.sec{break-inside:avoid;margin:0 0 10px}
h2{font-size:.95em;margin:0 0 4px;padding-bottom:2px;border-bottom:2px solid {{accent}}}
table{border-collapse:collapse;width:100%}
td{vertical-align:top;padding:2px 4px 2px 0;font-size:.8em;line-height:1.3}
td.l{white-space:nowrap;padding-right:10px}
code{font-family:Consolas,"Cascadia Mono",monospace;font-size:.95em;background:#f3f4f6;border-radius:3px;padding:0 3px;white-space:pre-wrap;word-break:break-word}
kbd{font-family:"Segoe UI",sans-serif;font-size:.85em;border:1px solid #c9ced6;border-bottom-width:2px;border-radius:4px;padding:0 4px;background:#fafbfc}
.sep{color:#8a929c;padding:0 2px;font-size:.85em}
.note{color:#6a737d;font-style:italic;font-size:.78em;padding:2px 0}
</style></head><body><div id="page"><h1>{{E(sheet.DisplayTitle)}}</h1>
""");
        if (!string.IsNullOrWhiteSpace(sheet.Description)) sb.Append($"<div class=\"sub\">{E(sheet.Description)}</div>");
        sb.Append("<div class=\"cols\" id=\"cols\">");
        foreach (var section in CheatSheetParser.Parse(content))
        {
            sb.Append("<div class=\"sec\">");
            if (section.HasTitle) sb.Append($"<h2>{E(section.Title)}</h2>");
            sb.Append("<table>");
            foreach (var r in section.Rows)
            {
                if (r.IsNote) { sb.Append($"<tr><td colspan=\"2\" class=\"note\">{Words(r)}</td></tr>"); continue; }
                string left = r.IsKeys ? string.Concat(r.Keys.Select(k => k.IsSeparator ? $"<span class=\"sep\">{E(k.Text)}</span>" : $"<kbd>{E(k.Text)}</kbd>"))
                    : r.IsCommand ? $"<code>{E(r.Left)}</code>" : $"<b>{E(r.Left)}</b>";
                bool wide = !r.IsKeys && r.Left.Length > 26;
                sb.Append(wide ? $"<tr><td colspan=\"2\">{left}<div>{Words(r)}</div></td></tr>" : $"<tr><td class=\"l\">{left}</td><td>{Words(r)}</td></tr>");
            }
            sb.Append("</table></div>");
        }
        sb.Append("""
</div></div><script>
// Shrink the text until everything fits on the one page.
(function(){
  const page = document.getElementById('page');
  let size = 15;
  page.style.fontSize = size + 'px';
  while ((page.scrollHeight > page.clientHeight + 1 || page.scrollWidth > page.clientWidth + 1) && size > 6) {
    size -= 0.25;
    page.style.fontSize = size + 'px';
  }
})();
</script></body></html>
""");
        return sb.ToString();
    }

    public void Dispose()
    {
        IsDisposed = true;
        _saveTimer.Stop();
        if (Selected != null) Selected.PropertyChanged -= OnSheetChanged;
    }
}
