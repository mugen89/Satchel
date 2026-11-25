using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Models;
using Satchel.Security;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>Opens a file in the File vault from another tab (1.5.0: Money's documents), with its preview when asked.</summary>
public sealed record VaultTarget(int FileId, bool Preview = false);

/// <summary>A group of files in the File vault's list (1.5.4) — by section, kind, document or month — that folds.</summary>
public sealed partial class FileGroup : ObservableObject
{
    public FileGroup(string key, string title, string glyph, string color, List<VaultFile> files, bool expanded)
    {
        Key = key;
        Title = title;
        Glyph = glyph;
        Color = color;
        Files = files;
        _isExpanded = expanded;
    }

    public string Key { get; }
    public string Title { get; }
    public string Glyph { get; }
    public string Color { get; }
    public List<VaultFile> Files { get; }
    public string CountText => Files.Count == 1 ? "1 file" : $"{Files.Count} files";
    [ObservableProperty] private bool _isExpanded;
}

/// <summary>
/// File vault: small files kept encrypted inside Satchel (VPN profiles, scans of documents, keys, contracts), each with a note.
/// They only come out through Satchel: a preview here, a copy saved where you choose, or a temporary copy opened in its app.
/// </summary>
public sealed partial class FilesViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly FileVault _vault;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly DispatcherTimer _saveTimer;
    private readonly HashSet<VaultFile> _dirty = [];
    /// <summary>Files changed while a reload was reading the database: the reload leaves them as they are (1.5.0 — it used to put back what it had read).</summary>
    private readonly HashSet<VaultFile> _touched = [];
    private List<VaultFile> _all = [];
    private bool _loaded, _disposed, _reloading;
    private int _previewRequest;

    private readonly Ledger _ledger;
    private List<VaultSection> _sections = [];

    public FilesViewModel(INavigator nav, FileVault vault, DialogService dialogs, ToastService toasts, SettingsService settings, Ledger ledger)
    {
        _nav = nav;
        _vault = vault;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _ledger = ledger;
        _ledger.Changed += OnLedgerChanged;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _saveTimer.Tick += async (_, _) => await FlushAsync();
        _vault.Changed += OnVaultChanged;
        MainFilters =
        [
            new SideFilter("all", "All files", Glyphs.ProtectedDocument),
            new SideFilter("favorites", "Favourites", Glyphs.Star),
            new SideFilter("expiring", "Expiring", Glyphs.Clock),
            new SideFilter("deleted", "Recently deleted", Glyphs.Delete),
        ];
        _filter = MainFilters[0];
        _filter.IsSelected = true;
    }

    public override string Title => "File vault";

    public ObservableCollection<SideFilter> MainFilters { get; }
    public ObservableCollection<SideFilter> KindFilters { get; } = [];
    /// <summary>Your sections for other files (1.5.0: the folders before), with their icon and colour.</summary>
    public ObservableCollection<SideFilter> Folders { get; } = [];
    /// <summary>"All invoices" and your sections for invoices and bills (1.5.0).</summary>
    public ObservableCollection<SideFilter> InvoiceFilters { get; } = [];
    /// <summary>"All documents" and each kind of document there is (1.5.4).</summary>
    public ObservableCollection<SideFilter> DocumentFilters { get; } = [];
    /// <summary>The list in folding groups (1.5.4), when it's grouped.</summary>
    public ObservableCollection<FileGroup> Groups { get; } = [];
    [ObservableProperty] private string _documentSummary = "";

    /// <summary>All documents, or one kind of them: the list shows each one's details and the cabinet groups them by kind.</summary>
    public bool IsDocumentView => Filter.Key is "documents" or "doctype";
    public bool IsSelectedDocument => Selected?.IsDocument == true;
    public IReadOnlyList<DocumentType> DocumentTypeList => DocumentTypes.All;
    public IReadOnlyList<Choice<int>> RemindChoices { get; } =
    [
        new(-1, "As usual for its kind"), new(0, "Never"), new(7, "A week before"), new(14, "Two weeks before"), new(30, "A month before"),
        new(60, "Two months before"), new(90, "Three months before"), new(180, "Six months before")
    ];
    public IReadOnlyList<Choice<int>> NoticeChoices { get; } =
        [new(0, "No notice"), new(14, "Two weeks"), new(30, "A month"), new(60, "Two months"), new(90, "Three months")];
    public IReadOnlyList<Choice<string>> GroupChoices { get; } =
        [new("none", "No groups"), new("section", "Section"), new("kind", "Kind of file"), new("document", "Kind of document"), new("month", "Month added")];
    /// <summary>The Money entries linked to the selected file (1.5.0).</summary>
    public ObservableCollection<LinkedMoneyEntry> LinkedEntries { get; } = [];
    public bool HasLinkedEntries => LinkedEntries.Count > 0;
    public bool HasInvoiceSections => _sections.Any(s => s.IsInvoices);
    [ObservableProperty] private string _invoiceSummary = "";
    public ObservableCollection<VaultFile> Visible { get; } = [];
    public ObservableCollection<VaultFileVersion> Versions { get; } = [];
    public List<string> FolderNames { get; private set; } = [];

    [ObservableProperty] private SideFilter _filter;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private VaultFile? _selected;
    [ObservableProperty] private string _totalText = "";
    [ObservableProperty] private bool _isBusy;

    // ----- the viewer -----
    [ObservableProperty] private bool _isPreviewOpen;
    [ObservableProperty] private VaultFile? _previewFile;
    [ObservableProperty] private FilePreview? _preview;
    [ObservableProperty] private bool _isPreviewLoading;

    public bool HasSelection => Selected != null;
    public bool HasAny => _all.Any(f => !f.IsTrashed);
    public bool IsEmpty => Visible.Count == 0;
    public bool IsTrashView => Filter.Key == "deleted";
    public bool HasTrash => _all.Any(f => f.IsTrashed);
    public bool IsVaultEmpty => !HasAny && !IsTrashView;
    public bool IsFilterEmpty => IsEmpty && !IsVaultEmpty;
    public string? CurrentFolder => Filter.Key == "folder" ? Filter.Payload as string : null;

    private VaultSection? SectionNamed(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : _sections.FirstOrDefault(s => string.Equals(s.Name.Trim(), name.Trim(), StringComparison.CurrentCultureIgnoreCase));

    /// <summary>All invoices, or a section for invoices: the list shows each one's invoice (who from, amount, due, paid).</summary>
    public bool IsInvoiceView => Filter.Key == "invoices" || (Filter.Key == "folder" && SectionNamed(Filter.Payload as string)?.IsInvoices == true);

    /// <summary>How the list is grouped: your choice — and All documents by kind of document when you chose none.</summary>
    public string GroupBy => Filter.Key == "deleted" ? "none"
        : Filter.Key == "documents" && _settings.Current.FilesGroupBy == "none" ? "document"
        : _settings.Current.FilesGroupBy;
    public bool IsGrouped => GroupBy != "none";
    public bool IsFlat => !IsGrouped;
    public string GroupText => GroupChoices.FirstOrDefault(c => c.Value == GroupBy)?.Label ?? "No groups";

    // the side panel's groups that are folded
    private HashSet<string> FoldedSide() => _settings.Current.FilesFoldedSide.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();
    public bool InvoicesFolded => FoldedSide().Contains("invoices");
    public bool SectionsFolded => FoldedSide().Contains("sections");
    public bool KindsFolded => FoldedSide().Contains("kinds");
    public bool DocumentsFolded => FoldedSide().Contains("documents");
    public bool IsSelectedInvoice => Selected?.IsInvoice == true;
    public string MaxSizeText => Format.Bytes(FileVault.MaxFileSize);
    /// <summary>The app's currency (an invoice without one of its own is in it).</summary>
    public string Currency => _settings.Current.Currency;

    public string EmptyText => IsTrashView ? "Nothing deleted lately. Deleted files wait here for 30 days."
        : Search.Length > 0 ? $"Nothing matches “{Search}”."
        : Filter.Key switch
        {
            "favorites" => "No favourites yet — star a file to keep it at hand.",
            "expiring" => "Nothing expires in the next 30 days. Give a file an expiry date (an ID, a certificate) and it shows up here in time.",
            "folder" => IsInvoiceView ? "No invoices here yet — drop them on this page (PDFs, scans, pictures) or use Add files." : "This section is empty — drop files here to add them to it.",
            "invoices" => "No invoices yet — open one of your invoice sections and drop them there.",
            "documents" => "No documents yet — drop scans here (an ID, a passport, a contract, a warranty), or pick a file and choose what kind of document it is on the right.",
            "doctype" => "None of these yet — drop them here and they come in as this kind of document.",
            _ => "No files of this kind."
        };

    public bool IsGrid
    {
        get => _settings.Current.FilesView != "List";
        set
        {
            _settings.Current.FilesView = value ? "Grid" : "List";
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsList));
        }
    }

    public bool IsList => !IsGrid;

    public string Sort => _settings.Current.FilesSort;

    public string SortText => Sort switch
    {
        "name" => "Name",
        "size" => "Size",
        "type" => "Type",
        "expiry" => "Expiry date",
        _ => "Newest"
    };

    partial void OnSelectedChanged(VaultFile? oldValue, VaultFile? newValue)
    {
        if (oldValue != null) { oldValue.PropertyChanged -= OnFileChanged; oldValue.IsSelectedCard = false; }
        if (newValue != null) { newValue.PropertyChanged += OnFileChanged; newValue.IsSelectedCard = true; }
        if (_renaming != null && !ReferenceEquals(_renaming, newValue)) CommitRename();
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(IsSelectedInvoice));
        OnPropertyChanged(nameof(IsSelectedDocument));
        _ = LoadVersionsAsync(newValue);
        _ = LoadLinkedAsync(newValue);
    }

    // ----- renaming on the card -----

    private VaultFile? _renaming;
    /// <summary>The name being typed on a card (your own name for the file).</summary>
    [ObservableProperty] private string _renameText = "";

    /// <summary>Click the name of the selected card (or F2): the name becomes a box to type in.</summary>
    public void BeginRename(VaultFile file)
    {
        if (file.IsTrashed) return;
        if (_renaming != null && !ReferenceEquals(_renaming, file)) CommitRename();
        Selected = file;
        _renaming = file;
        RenameText = file.HasCustomName ? file.Name : file.FileName;
        file.IsRenaming = true;
    }

    /// <summary>Keeps what was typed as your own name ("" or the file name itself = just the file name).</summary>
    public void CommitRename()
    {
        if (_renaming is not { } f) return;
        _renaming = null;
        f.IsRenaming = false;
        var text = RenameText.Trim();
        var name = string.Equals(text, f.FileName, StringComparison.Ordinal) ? "" : text;
        if (name == f.Name) return;
        if (!ReferenceEquals(f, Selected))
        {
            // Saved straight away when the card isn't the one being followed for changes.
            f.Name = name;
            _dirty.Add(f);
            _saveTimer.Stop();
            _saveTimer.Start();
        }
        else f.Name = name;
    }

    public void CancelRename()
    {
        if (_renaming is not { } f) return;
        _renaming = null;
        f.IsRenaming = false;
    }

    partial void OnSearchChanged(string value) => Refresh();

    partial void OnFilterChanged(SideFilter? oldValue, SideFilter newValue)
    {
        if (oldValue != null) oldValue.IsSelected = false;
        newValue.IsSelected = true;
        ApplySideFolding();
        Refresh();
    }

    private static readonly HashSet<string> Editable =
    [
        nameof(VaultFile.Name), nameof(VaultFile.Note), nameof(VaultFile.Tags), nameof(VaultFile.Folder), nameof(VaultFile.ExpiresAt), nameof(VaultFile.IsFavorite),
        nameof(VaultFile.InvoiceJson), nameof(VaultFile.DocumentJson)
    ];

    private void OnFileChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not VaultFile f || e.PropertyName == null || !Editable.Contains(e.PropertyName) || _reloading) return;
        _dirty.Add(f);
        _touched.Add(f);
        _saveTimer.Stop();
        _saveTimer.Start();
        if (e.PropertyName is nameof(VaultFile.Folder) or nameof(VaultFile.IsFavorite) or nameof(VaultFile.ExpiresAt)) RefreshSide();
        if (e.PropertyName == nameof(VaultFile.InvoiceJson) && IsInvoiceView) InvoiceSummary = SummaryOf(Visible);
        if (e.PropertyName == nameof(VaultFile.DocumentJson))
        {
            RefreshSide();
            if (IsDocumentView) DocumentSummary = DocumentSummaryOf(Visible);
            OnPropertyChanged(nameof(IsSelectedDocument));
        }
    }

    public override async Task FlushAsync()
    {
        _saveTimer.Stop();
        if (_dirty.Count == 0) return;
        var batch = _dirty.ToList();
        _dirty.Clear();
        foreach (var f in batch)
        {
            f.Name = f.Name.Trim();
            f.Folder = f.Folder.Trim();
            f.UpdatedAt = DateTime.Now;
        }
        await _vault.SaveAsync(batch);
    }

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded)
        {
            await _vault.PurgeTrashAsync();
            await LoadAsync();
            _loaded = true;
        }
        switch (parameter)
        {
            case int id when _all.FirstOrDefault(f => f.Id == id) is { } file:
                if (file.IsTrashed) SelectFilter(MainFilters.First(f => f.Key == "deleted"));
                else if (!Visible.Contains(file)) { Search = ""; SelectFilter(MainFilters[0]); }
                Selected = file;
                break;
            case VaultTarget target when _all.FirstOrDefault(f => f.Id == target.FileId) is { } shown:
                if (shown.IsTrashed) SelectFilter(MainFilters.First(f => f.Key == "deleted"));
                else if (!Visible.Contains(shown)) { Search = ""; SelectFilter(MainFilters[0]); }
                Selected = shown;
                if (target.Preview && !shown.IsTrashed) await OpenPreview(shown);
                break;
            case VaultTarget:
                _toasts.Info("That document isn't in the vault any more (or it's private and hidden)");
                break;
            case "add":
                await Add();
                break;
            case "paste":
                await Paste();
                break;
        }
    }

    public override void OnNewShortcut() => _ = Add();

    public override bool OnEscape()
    {
        if (_renaming != null) { CancelRename(); return true; }
        if (IsPreviewOpen) { ClosePreview(); return true; }
        if (Selected != null) { Selected = null; return true; }
        if (Search.Length > 0) { Search = ""; return true; }
        return false;
    }

    private void OnVaultChanged()
    {
        if (_disposed || !_loaded) return;
        Application.Current?.Dispatcher.BeginInvoke(async () => await LoadAsync());
    }

    /// <summary>
    /// Once (1.4.3): a name that is only the file name without its extension was the old automatic default, not a name you
    /// chose. Clear it, so the card shows the real file name and the name line is kept for names you give.
    /// </summary>
    private async Task ClearDefaultNamesAsync(List<VaultFile> files)
    {
        if (_settings.Current.VaultNamesCleared) return;
        var defaults = files.Where(f => f.Name.Length > 0 && (f.Name == Path.GetFileNameWithoutExtension(f.FileName) || f.Name == f.FileName)).ToList();
        foreach (var f in defaults) f.Name = "";
        if (defaults.Count > 0) await _vault.SaveAsync(defaults);
        _settings.Current.VaultNamesCleared = true;
        _settings.ScheduleSave();
    }

    private Task? _load;

    /// <summary>
    /// Reads the vault again. One at a time (1.5.0): a reload asked for while another runs waits for it, then reads again —
    /// two at once could put back what the first one had read over a change made in between.
    /// </summary>
    public async Task LoadAsync()
    {
        // (a finished load is passed at once: awaiting a done task carries straight on, so waiting for "no load set" spun forever)
        while (_load is { IsCompleted: false } running) await running;
        var run = LoadCoreAsync();
        _load = run;
        try { await run; }
        finally { if (ReferenceEquals(_load, run)) _load = null; }
    }

    private async Task LoadCoreAsync()
    {
        IsBusy = true;
        try
        {
            await FlushAsync();
            _touched.Clear();
            var files = await _vault.LoadAsync();
            var sections = await _vault.SectionsAsync();
            if (_disposed) return;
            await ClearDefaultNamesAsync(files);
            _sections = await AdoptFoldersAsync(sections, files);
            // Keep the same objects for files already shown, so the selection and the panel stay put.
            var byId = _all.ToDictionary(f => f.Id);
            _reloading = true;
            try
            {
                // a file changed while this was reading keeps your changes (they're saved next)
                foreach (var f in files)
                    if (byId.TryGetValue(f.Id, out var old) && !_touched.Contains(old)) Copy(f, old);
            }
            finally { _reloading = false; }
            _all = files.Select(f => byId.TryGetValue(f.Id, out var old) ? old : f).ToList();
            if (Selected != null && !_all.Contains(Selected)) Selected = null;
            RefreshSide();
            Refresh();
            if (Selected != null) await LoadVersionsAsync(Selected);
        }
        finally { IsBusy = false; }
    }

    private static void Copy(VaultFile from, VaultFile to)
    {
        to.Name = from.Name; to.FileName = from.FileName; to.Note = from.Note; to.Tags = from.Tags; to.Folder = from.Folder; to.Hash = from.Hash;
        to.Thumb = from.Thumb; to.Kind = from.Kind; to.Size = from.Size; to.Version = from.Version; to.ExpiresAt = from.ExpiresAt; to.OpenedAt = from.OpenedAt;
        to.FileModifiedAt = from.FileModifiedAt; to.IsFavorite = from.IsFavorite; to.TrashedAt = from.TrashedAt; to.SortOrder = from.SortOrder;
        to.IsPrivate = from.IsPrivate; to.VersionCount = from.VersionCount; to.UpdatedAt = from.UpdatedAt; to.InvoiceJson = from.InvoiceJson;
    }

    /// <summary>
    /// Every folder name a file has becomes a section of its own (1.5.0): the folders from before, and the ones other tabs
    /// put files in (Health's visits). Sections then stay, even when they're empty.
    /// </summary>
    private async Task<List<VaultSection>> AdoptFoldersAsync(List<VaultSection> sections, List<VaultFile> files)
    {
        var names = files.Select(f => f.Folder.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList();
        double order = sections.Count == 0 ? 0 : sections.Max(s => s.SortOrder) + 1;
        foreach (var name in names.Where(n => !sections.Any(s => string.Equals(s.Name.Trim(), n, StringComparison.CurrentCultureIgnoreCase))).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase))
        {
            var s = new VaultSection { Name = name, Icon = name == "Health" ? Glyphs.Health : "", Color = name == "Health" ? "rose" : "slate", SortOrder = order++ };
            await _vault.SaveSectionAsync(s);
            sections.Add(s);
        }
        return sections;
    }

    private void RefreshSide()
    {
        var live = _all.Where(f => !f.IsTrashed).ToList();
        foreach (var f in MainFilters)
            f.Count = f.Key switch
            {
                "all" => live.Count,
                "favorites" => live.Count(x => x.IsFavorite),
                "expiring" => live.Count(x => x.ExpiresSoon),
                "deleted" => _all.Count(x => x.IsTrashed),
                _ => 0
            };

        var kinds = FileKinds.Order.Where(k => live.Any(f => f.Kind == k)).ToList();
        Sync(KindFilters, kinds.Select(k => (Key: "kind:" + (int)k, Title: FileKinds.Name(k), Glyph: FileKinds.Glyph(k), Payload: (object)k, Color: FileKinds.Color(k), Count: live.Count(f => f.Kind == k))));

        // your sections (1.5.0): the invoice ones under "Invoices & bills", the rest under "Sections" — in your order
        var invoiceNames = _sections.Where(s => s.IsInvoices).Select(s => s.Name.Trim()).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        foreach (var f in _all) f.IsInvoice = invoiceNames.Contains(f.Folder.Trim());
        FolderNames = _sections.Select(s => s.Name.Trim()).Where(n => n.Length > 0).ToList();
        OnPropertyChanged(nameof(FolderNames));
        int CountIn(string name) => live.Count(f => string.Equals(f.Folder.Trim(), name, StringComparison.CurrentCultureIgnoreCase));
        // a section whose icon changed is made again (an entry's icon is fixed)
        foreach (var list in new[] { Folders, InvoiceFilters })
            for (int i = list.Count - 1; i >= 0; i--)
                if (list[i].Key == "folder" && (SectionNamed(list[i].Payload as string) is not { } sec || sec.Glyph != list[i].Glyph || sec.IsInvoices != ReferenceEquals(list, InvoiceFilters)))
                    list.RemoveAt(i);
        var invoiceSections = _sections.Where(s => s.IsInvoices).ToList();
        Sync(InvoiceFilters, (invoiceSections.Count == 0 ? [] : new[] { (Key: "invoices:", Title: "All invoices", Glyph: Glyphs.Slip, Payload: (object)"", Color: "amber", Count: live.Count(f => f.IsInvoice)) })
            .Concat(invoiceSections.Select(s => (Key: "folder:" + s.Name.Trim(), Title: s.Name.Trim(), Glyph: s.Glyph, Payload: (object)s.Name.Trim(), Color: s.Color, Count: CountIn(s.Name.Trim())))));
        Sync(Folders, _sections.Where(s => !s.IsInvoices).Select(s => (Key: "folder:" + s.Name.Trim(), Title: s.Name.Trim(), Glyph: s.Glyph, Payload: (object)s.Name.Trim(), Color: s.Color,
            Count: CountIn(s.Name.Trim()))));
        foreach (var f in InvoiceFilters.Concat(Folders))
            if (f.Key == "folder" && SectionNamed(f.Payload as string) is { } s) f.ColorKey = s.Color;
        OnPropertyChanged(nameof(HasInvoiceSections));

        // 1.5.4: documents — all of them, and each kind there is
        var docs = live.Where(f => f.IsDocument).ToList();
        Sync(DocumentFilters, new[] { (Key: "documents:", Title: "All documents", Glyph: Glyphs.ContactCard, Payload: (object)"", Color: "teal", Count: docs.Count) }
            .Concat(DocumentTypes.All.Where(t => docs.Any(f => f.Document.Type == t.Key))
                .Select(t => (Key: "doctype:" + t.Key, Title: t.Plural, Glyph: t.Glyph, Payload: (object)t.Key, Color: t.Color, Count: docs.Count(f => f.Document.Type == t.Key)))));

        long total = live.Sum(f => f.Size);
        TotalText = live.Count == 0 ? "Nothing stored yet" : $"{live.Count} file{(live.Count == 1 ? "" : "s")} · {Format.Bytes(total)}";
        OnPropertyChanged(nameof(HasAny));
        OnPropertyChanged(nameof(HasTrash));

        // The open filter may have gone (its last file moved away).
        if (Filter.Key is not ("all" or "favorites" or "expiring" or "deleted") && !KindFilters.Concat(Folders).Concat(InvoiceFilters).Concat(DocumentFilters).Contains(Filter))
        {
            var again = KindFilters.Concat(Folders).Concat(InvoiceFilters).Concat(DocumentFilters).FirstOrDefault(f => f.Title == Filter.Title && f.Key.Split(':')[0] == Filter.Key);
            Filter = again ?? (Filter.Key == "doctype" ? DocumentFilters.FirstOrDefault() : null) ?? MainFilters[0];
        }
        ApplySideFolding();
    }

    /// <summary>Entries of a folded side group step aside — all but the one that's open.</summary>
    private void ApplySideFolding()
    {
        var folded = FoldedSide();
        foreach (var (list, key) in new[] { (InvoiceFilters, "invoices"), (Folders, "sections"), (KindFilters, "kinds"), (DocumentFilters, "documents") })
            foreach (var f in list) f.IsFoldedAway = folded.Contains(key) && !f.IsSelected;
    }

    /// <summary>Folds a group of the side panel (or opens it) — remembered.</summary>
    [RelayCommand]
    private void ToggleSide(string? group)
    {
        if (string.IsNullOrEmpty(group)) return;
        var set = FoldedSide();
        if (!set.Remove(group)) set.Add(group);
        _settings.Current.FilesFoldedSide = string.Join(",", set.OrderBy(x => x, StringComparer.Ordinal));
        ApplySideFolding();
        OnPropertyChanged(nameof(InvoicesFolded));
        OnPropertyChanged(nameof(SectionsFolded));
        OnPropertyChanged(nameof(KindsFolded));
        OnPropertyChanged(nameof(DocumentsFolded));
    }

    /// <summary>Updates a side list in place (so the selected entry keeps its identity).</summary>
    private void Sync(ObservableCollection<SideFilter> target, IEnumerable<(string Key, string Title, string Glyph, object Payload, string Color, int Count)> items)
    {
        var list = items.ToList();
        for (int i = target.Count - 1; i >= 0; i--)
            if (!list.Any(x => x.Key == FullKey(target[i]))) target.RemoveAt(i);
        for (int i = 0; i < list.Count; i++)
        {
            var x = list[i];
            var existing = target.FirstOrDefault(t => FullKey(t) == x.Key);
            if (existing == null)
            {
                existing = new SideFilter(x.Key.Split(':')[0], x.Title, x.Glyph, x.Payload, x.Color);
                target.Insert(Math.Min(i, target.Count), existing);
            }
            else
            {
                int at = target.IndexOf(existing);
                if (at != i) target.Move(at, Math.Min(i, target.Count - 1));
            }
            existing.Count = x.Count;
            existing.IsSelected = ReferenceEquals(existing, Filter);
        }
    }

    private static string FullKey(SideFilter f) => f.Key + ":" + (f.Payload is FileKind k ? ((int)k).ToString() : f.Payload as string ?? "");

    public void Refresh()
    {
        IEnumerable<VaultFile> q = _all;
        q = Filter.Key switch
        {
            "deleted" => q.Where(f => f.IsTrashed),
            "favorites" => q.Where(f => !f.IsTrashed && f.IsFavorite),
            "expiring" => q.Where(f => !f.IsTrashed && f.ExpiresSoon),
            "kind" => q.Where(f => !f.IsTrashed && Filter.Payload is FileKind k && f.Kind == k),
            "folder" => q.Where(f => !f.IsTrashed && string.Equals(f.Folder.Trim(), Filter.Payload as string, StringComparison.CurrentCultureIgnoreCase)),
            "invoices" => q.Where(f => !f.IsTrashed && f.IsInvoice),
            "documents" => q.Where(f => !f.IsTrashed && f.IsDocument),
            "doctype" => q.Where(f => !f.IsTrashed && f.IsDocument && f.Document.Type == Filter.Payload as string),
            _ => q.Where(f => !f.IsTrashed)
        };
        bool invoices = IsInvoiceView;
        bool documents = IsDocumentView;
        var terms = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (terms.Length > 0)
            q = q.Where(f => terms.All(t => $"{f.DisplayName} {f.FileName} {f.Note} {f.Tags} {f.Folder} {f.KindName} {FileKinds.Singular(f.Kind)}{(f.IsInvoice ? $" {f.Invoice.Issuer} {f.Invoice.Number}" : "")}{(f.IsDocument ? $" {f.Document.Info.Name} {f.Document.Holder} {f.Document.Number} {f.Document.IssuedBy} {f.Document.Product}" : "")}"
                .Contains(t, StringComparison.CurrentCultureIgnoreCase)));
        q = Filter.Key == "deleted" ? q.OrderByDescending(f => f.TrashedAt) : Sort switch
        {
            "name" => q.OrderBy(f => f.DisplayName, StringComparer.CurrentCultureIgnoreCase),
            "size" => q.OrderByDescending(f => f.Size),
            "type" => q.OrderBy(f => FileKinds.Order.ToList().IndexOf(f.Kind)).ThenBy(f => f.DisplayName, StringComparer.CurrentCultureIgnoreCase),
            "expiry" => q.OrderBy(f => f.ExpiresAt ?? DateTime.MaxValue).ThenBy(f => f.DisplayName, StringComparer.CurrentCultureIgnoreCase),
            // invoices: the newest invoice first (by its date, else when it came in)
            _ when invoices => q.OrderByDescending(f => f.Invoice.IssuedOn ?? f.CreatedAt).ThenByDescending(f => f.CreatedAt),
            // documents: the one that runs out first on top (those without an end date after them)
            _ when documents => q.OrderBy(f => f.ExpiresAt ?? DateTime.MaxValue).ThenBy(f => f.DisplayName, StringComparer.CurrentCultureIgnoreCase),
            _ => q.OrderByDescending(f => f.IsFavorite).ThenByDescending(f => f.CreatedAt)
        };
        var list = q.ToList();
        // 1.5.4: in groups — and the list follows their order (the viewer's next and previous too)
        BuildGroups(list);
        if (IsGrouped) list = Groups.SelectMany(g => g.Files).ToList();
        Visible.Clear();
        foreach (var f in list) Visible.Add(f);
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsTrashView));
        OnPropertyChanged(nameof(IsVaultEmpty));
        OnPropertyChanged(nameof(IsFilterEmpty));
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(CurrentFolder));
        OnPropertyChanged(nameof(IsInvoiceView));
        OnPropertyChanged(nameof(IsDocumentView));
        OnPropertyChanged(nameof(IsGrouped));
        OnPropertyChanged(nameof(IsFlat));
        OnPropertyChanged(nameof(GroupBy));
        OnPropertyChanged(nameof(GroupText));
        InvoiceSummary = invoices ? SummaryOf(list) : "";
        DocumentSummary = documents ? DocumentSummaryOf(list) : "";
    }

    // ----- groups (1.5.4) -----

    private HashSet<string> FoldedGroups()
    {
        try { return System.Text.Json.JsonSerializer.Deserialize<HashSet<string>>(_settings.Current.FilesFoldedGroups) ?? []; }
        catch (System.Text.Json.JsonException) { return []; }
    }

    /// <summary>The files in groups by what's chosen, in a sensible order (no section / not a document last).</summary>
    private void BuildGroups(List<VaultFile> list)
    {
        Groups.Clear();
        if (!IsGrouped) return;
        var folded = FoldedGroups();
        var by = GroupBy;
        var made = new List<(int Order, string Sort, FileGroup Group)>();
        foreach (var g in list.GroupBy(f => by switch
                 {
                     "section" => f.Folder.Trim(),
                     "kind" => ((int)f.Kind).ToString(System.Globalization.CultureInfo.InvariantCulture),
                     "document" => f.IsDocument ? f.Document.Type : "",
                     "month" => f.CreatedAt.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture),
                     _ => ""
                 }, StringComparer.CurrentCultureIgnoreCase))
        {
            var key = g.Key;
            var files = g.ToList();
            (int order, string sort, string title, string glyph, string color) = by switch
            {
                "section" when key.Length == 0 => (int.MaxValue, "", "No section", Glyphs.ProtectedDocument, "slate"),
                "section" => SectionNamed(key) is { } sec ? (_sections.IndexOf(sec), "", sec.Name.Trim(), sec.Glyph, sec.Color) : (int.MaxValue - 1, key, key, Glyphs.Folder, "slate"),
                "kind" => (FileKinds.Order.ToList().IndexOf((FileKind)int.Parse(key, System.Globalization.CultureInfo.InvariantCulture)), "",
                           FileKinds.Name((FileKind)int.Parse(key, System.Globalization.CultureInfo.InvariantCulture)), FileKinds.Glyph((FileKind)int.Parse(key, System.Globalization.CultureInfo.InvariantCulture)),
                           FileKinds.Color((FileKind)int.Parse(key, System.Globalization.CultureInfo.InvariantCulture))),
                "document" when key.Length == 0 => (int.MaxValue, "", "Not a document", Glyphs.ProtectedDocument, "slate"),
                "document" => (DocumentTypes.All.ToList().FindIndex(t => t.Key == key), "", DocumentTypes.Of(key).Plural, DocumentTypes.Of(key).Glyph, DocumentTypes.Of(key).Color),
                // newest month first
                "month" => (int.TryParse(key.Replace("-", ""), out var ym) ? -ym : 0, "",
                            DateTime.TryParseExact(key, "yyyy-MM", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var m)
                                ? m.ToString("MMMM yyyy", System.Globalization.CultureInfo.CurrentCulture) : key, Glyphs.Calendar, "slate"),
                _ => (0, "", key, Glyphs.Folder, "slate")
            };
            made.Add((order, sort, new FileGroup(key, title, glyph, color, files, !folded.Contains(by + ":" + key))));
        }
        foreach (var (_, _, group) in made.OrderBy(x => x.Order).ThenBy(x => x.Sort, StringComparer.Ordinal).ThenBy(x => x.Group.Title, StringComparer.CurrentCultureIgnoreCase))
            Groups.Add(group);
    }

    /// <summary>Folds a group of the list (or opens it) — remembered for that grouping.</summary>
    [RelayCommand]
    private void ToggleGroup(FileGroup? group)
    {
        if (group == null) return;
        group.IsExpanded = !group.IsExpanded;
        var folded = FoldedGroups();
        var key = GroupBy + ":" + group.Key;
        if (group.IsExpanded) folded.Remove(key);
        else folded.Add(key);
        _settings.Current.FilesFoldedGroups = System.Text.Json.JsonSerializer.Serialize(folded.OrderBy(x => x, StringComparer.Ordinal));
    }

    /// <summary>Every group folded, or all open.</summary>
    [RelayCommand]
    private void FoldAllGroups()
    {
        bool fold = Groups.Any(g => g.IsExpanded);
        var folded = FoldedGroups();
        foreach (var g in Groups)
        {
            g.IsExpanded = !fold;
            var key = GroupBy + ":" + g.Key;
            if (fold) folded.Add(key);
            else folded.Remove(key);
        }
        _settings.Current.FilesFoldedGroups = System.Text.Json.JsonSerializer.Serialize(folded.OrderBy(x => x, StringComparer.Ordinal));
    }

    [RelayCommand]
    private void SetGroupBy(string? by)
    {
        _settings.Current.FilesGroupBy = by is "section" or "kind" or "document" or "month" ? by : "none";
        Refresh();
    }

    // ----- documents (1.5.4) -----

    /// <summary>"6 documents · 1 expired · Passport (Ana) runs out on 3 Feb 2027 · cancel the gym contract by 12 Dec".</summary>
    public string DocumentSummaryOf(IEnumerable<VaultFile> files)
    {
        var list = files.Where(f => !f.IsTrashed && f.IsDocument).ToList();
        if (list.Count == 0) return "";
        var parts = new List<string> { list.Count == 1 ? "1 document" : $"{list.Count} documents" };
        int expired = list.Count(f => f.IsExpired);
        if (expired > 0) parts.Add(expired == 1 ? "1 has run out" : $"{expired} have run out");
        string Who(VaultFile f) => f.Document.Holder.Trim().Length > 0 || f.Document.IssuedBy.Trim().Length > 0 ? f.Document.Title : f.DisplayName;
        if (list.Where(f => f.CancelBy is { } c && c.Date >= DateTime.Today).OrderBy(f => f.CancelBy).FirstOrDefault() is { CancelBy: { } cancel } contract
            && (cancel.Date - DateTime.Today).TotalDays <= 60)
            parts.Add($"cancel {Who(contract)} by {Format.Date(cancel)} if it shouldn't renew");
        if (list.Where(f => f.ExpiresAt is { } e && e.Date >= DateTime.Today).OrderBy(f => f.ExpiresAt).FirstOrDefault() is { ExpiresAt: { } end } next)
            parts.Add($"next to run out: {Who(next)} on {Format.Date(end)}");
        return string.Join(" · ", parts);
    }

    /// <summary>The chosen file becomes a document of this kind (its details stay when only the kind changes).</summary>
    [RelayCommand]
    private void MakeDocument(string? type)
    {
        if (Selected is not { } f || string.IsNullOrEmpty(type)) return;
        f.Document.Type = type;
        if (IsDocumentView) Refresh();
    }

    /// <summary>Not a document after all: its details go (Undo puts them back).</summary>
    [RelayCommand]
    private void ClearDocument()
    {
        if (Selected is not { IsDocument: true } f) return;
        var kept = f.DocumentJson;
        f.Document.Type = "";
        _toasts.Show($"“{f.DisplayName}” isn't a document any more", ToastKind.Info, "Undo", () =>
        {
            f.DocumentJson = kept;
            _dirty.Add(f);
            _saveTimer.Stop();
            _saveTimer.Start();
            RefreshSide();
            Refresh();
        });
        if (IsDocumentView) Refresh();
    }

    /// <summary>"7 invoices · €412.80 this year · 2 not paid (€96.10) · next due 20 Nov".</summary>
    public string SummaryOf(IEnumerable<VaultFile> files)
    {
        var list = files.Where(f => !f.IsTrashed).ToList();
        if (list.Count == 0) return "";
        string Sum(IEnumerable<VaultInvoice> invoices) => string.Join(" + ", invoices.Where(i => i.Amount != null)
            .GroupBy(i => i.Currency.Length > 0 ? i.Currency.ToUpperInvariant() : _settings.Current.Currency)
            .Select(g => Amounts.Exact(g.Sum(i => i.Amount!.Value), g.Key)));
        var parts = new List<string> { list.Count == 1 ? "1 invoice" : $"{list.Count} invoices" };
        var year = list.Select(f => f.Invoice).Where(i => (i.IssuedOn ?? DateTime.MinValue).Year == DateTime.Today.Year && i.Amount != null).ToList();
        if (year.Count > 0) parts.Add($"{Sum(year)} this year");
        var open = list.Select(f => f.Invoice).Where(i => !i.IsPaid && (i.Amount != null || i.DueOn != null)).ToList();
        if (open.Count > 0) parts.Add($"{open.Count} not paid" + (open.Any(i => i.Amount != null) ? $" ({Sum(open)})" : ""));
        if (open.Where(i => i.DueOn != null).OrderBy(i => i.DueOn).FirstOrDefault() is { DueOn: { } due } next)
            parts.Add(next.IsOverdue ? $"overdue since {Format.Date(due)}" : $"next due {Format.Date(due)}");
        return string.Join(" · ", parts);
    }

    // ----- side panel and view -----

    [RelayCommand]
    private void SelectFilter(SideFilter? filter)
    {
        if (filter == null) return;
        if (ReferenceEquals(filter, Filter)) { Refresh(); return; }
        Filter = filter;
        if (Selected != null && !Visible.Contains(Selected)) Selected = null;
    }

    [RelayCommand] private void ShowGrid() => IsGrid = true;
    [RelayCommand] private void ShowList() => IsGrid = false;

    [RelayCommand]
    private void SetSort(string? sort)
    {
        _settings.Current.FilesSort = sort ?? "newest";
        OnPropertyChanged(nameof(Sort));
        OnPropertyChanged(nameof(SortText));
        Refresh();
    }

    [RelayCommand] private void ClearSearch() => Search = "";

    [RelayCommand] private void Select(VaultFile? file) => Selected = file;

    [RelayCommand] private void CloseDetail() => Selected = null;

    // ----- adding -----

    [RelayCommand]
    private async Task Add()
    {
        var dialog = new OpenFileDialog { Title = "Add files to the vault", Multiselect = true, Filter = "All files|*.*" };
        if (dialog.ShowDialog() != true) return;
        await ImportFilesAsync(dialog.FileNames);
    }

    /// <summary>Files dropped on the page or chosen in the dialog. In a folder view they go into that folder.</summary>
    public async Task ImportFilesAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0) return;
        if (await TargetFolderAsync() is not { } folder) return;
        IsBusy = true;
        VaultImport result;
        try { result = await _vault.AddFilesAsync(paths, folder); }
        catch (Exception ex)
        {
            _toasts.Error("Couldn't add the files: " + ex.Message);
            return;
        }
        finally { IsBusy = false; }
        await AfterImportAsync(result.Added, result.Duplicates, result.Problems);
    }

    private async Task AfterImportAsync(IReadOnlyList<VaultFile> added, IReadOnlyList<VaultFile> duplicates, IReadOnlyList<string> problems)
    {
        await LoadAsync();
        // 1.5.4: dropped on a documents view: they come in as documents (of its kind, or "other" in All documents)
        if (added.Count > 0 && IsDocumentView)
        {
            var type = Filter.Key == "doctype" && Filter.Payload is string t ? t : "other";
            var docs = added.Select(a => _all.FirstOrDefault(f => f.Id == a.Id)).OfType<VaultFile>().ToList();
            foreach (var d in docs) d.Document.Type = type;
            await _vault.SaveAsync(docs);
            RefreshSide();
            Refresh();
        }
        if (added.Count > 0 && Filter.Key is "deleted" or "favorites" or "expiring") SelectFilter(MainFilters[0]);
        if (added.Count > 0 && Search.Length > 0) Search = "";
        var last = added.Count > 0 ? _all.FirstOrDefault(f => f.Id == added[^1].Id) : null;
        if (added.Count == 1 && last != null) Selected = last;
        if (added.Count > 0)
            _toasts.Success(added.Count == 1 ? $"“{added[0].DisplayName}” is in the vault" : $"{added.Count} files are in the vault");
        if (duplicates.Count > 0)
        {
            var d = duplicates[0];
            _toasts.Show(duplicates.Count == 1 ? $"“{d.DisplayName}” is already in the vault" : $"{duplicates.Count} files were already in the vault",
                ToastKind.Info, "Show", () =>
                {
                    var file = _all.FirstOrDefault(f => f.Id == d.Id);
                    if (file == null) return;
                    if (file.IsTrashed) SelectFilter(MainFilters.First(f => f.Key == "deleted"));
                    else if (!Visible.Contains(file)) SelectFilter(MainFilters[0]);
                    Selected = file;
                });
        }
        if (problems.Count > 0) _toasts.Warning(problems.Count == 1 ? problems[0] : $"{problems.Count} files couldn't be added — {problems[0]}");
    }

    /// <summary>Ctrl+V: files copied in Explorer, a picture or some text (kept as a .txt file).</summary>
    [RelayCommand]
    private async Task Paste()
    {
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                await ImportFilesAsync(Clipboard.GetFileDropList().Cast<string>().ToList());
                return;
            }
            var stamp = DateTime.Now.ToString("yyyy-MM-dd HH.mm");
            if (Clipboard.ContainsImage() && Clipboard.GetImage() is { } image)
            {
                var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                using var ms = new MemoryStream();
                png.Save(ms);
                await AddBytesAsync(ms.ToArray(), $"Pasted picture {stamp}.png");
                return;
            }
            if (Clipboard.ContainsText() && Clipboard.GetText() is { Length: > 0 } text)
            {
                var name = await _dialogs.PromptAsync("Keep the copied text as a file", "Name the file — a VPN profile or a key keeps working when you save it with its own extension (.ovpn, .conf, .pem).",
                    $"Pasted text {stamp}.txt", "name.txt", "Add to the vault");
                if (string.IsNullOrWhiteSpace(name)) return;
                await AddBytesAsync(Encoding.UTF8.GetBytes(text), FileVault.SafeFileName(name.Trim()));
                return;
            }
            _toasts.Info("Copy files in Explorer (or a picture, or some text), then paste them here");
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidDataException)
        {
            _toasts.Warning("Couldn't paste: " + ex.Message);
        }
    }

    /// <summary>
    /// Where new files go: the section that's open; in "All invoices", the invoices section to put them in (asked when
    /// there's more than one); "" = no section. Null = cancelled.
    /// </summary>
    private async Task<string?> TargetFolderAsync()
    {
        if (Filter.Key != "invoices") return CurrentFolder ?? "";
        var invoiceSections = _sections.Where(s => s.IsInvoices).ToList();
        if (invoiceSections.Count == 1) return invoiceSections[0].Name.Trim();
        var options = invoiceSections.Select(s => new PickOption(s.Name.Trim(), $"{_all.Count(f => !f.IsTrashed && string.Equals(f.Folder.Trim(), s.Name.Trim(), StringComparison.CurrentCultureIgnoreCase))} invoices",
            s.Glyph, s.Name.Trim(), s.Color)).ToList();
        return await _dialogs.ShowAsync(new PickDialogViewModel("Which invoices are they?", "They go into that section.", options)) is PickOption { Value: string name } ? name : null;
    }

    private async Task AddBytesAsync(byte[] bytes, string fileName)
    {
        if (await TargetFolderAsync() is not { } folder) return;
        var (file, isNew) = await _vault.AddBytesAsync(bytes, fileName, folder);
        await AfterImportAsync(isNew ? [file] : [], isNew ? [] : [file], []);
    }

    // ----- the viewer -----

    [RelayCommand]
    private async Task OpenPreview(VaultFile? file)
    {
        file ??= Selected;
        if (file == null) return;
        Selected = file;
        PreviewFile = file;
        IsPreviewOpen = true;
        Preview = null;
        IsPreviewLoading = true;
        int request = ++_previewRequest;
        try
        {
            var bytes = await _vault.ReadAsync(file);
            var preview = await Task.Run(() => FilePreviews.Build(file, bytes));
            if (request != _previewRequest || !IsPreviewOpen) return;
            Preview = preview;
        }
        catch (Exception ex)
        {
            if (request == _previewRequest) Preview = new FilePreview { Mode = PreviewMode.Error, Message = "Couldn't read the file: " + ex.Message };
        }
        finally
        {
            if (request == _previewRequest) IsPreviewLoading = false;
        }
    }

    [RelayCommand]
    private void ClosePreview()
    {
        _previewRequest++;
        IsPreviewOpen = false;
        Preview = null;
        PreviewFile = null;
        IsPreviewLoading = false;
    }

    [RelayCommand] private Task PreviewNext() => StepPreview(1);
    [RelayCommand] private Task PreviewPrevious() => StepPreview(-1);

    private async Task StepPreview(int delta)
    {
        if (PreviewFile == null || Visible.Count == 0) return;
        int i = Visible.IndexOf(PreviewFile);
        if (i < 0) return;
        i = (i + delta + Visible.Count) % Visible.Count;
        await OpenPreview(Visible[i]);
    }

    public bool CanStep => Visible.Count > 1;

    [RelayCommand]
    private void CopyText()
    {
        if (Preview is not { CanCopyText: true } p) return;
        // Copied like a password: Satchel clears it from the clipboard after a while.
        SecureClipboard.Copy(p.Text, sensitive: true, what: "The text");
    }

    // ----- taking files out -----

    [RelayCommand]
    private async Task SaveCopy(VaultFile? file)
    {
        file ??= PreviewFile ?? Selected;
        if (file == null) return;
        var ext = Path.GetExtension(file.FileName);
        var dialog = new SaveFileDialog
        {
            Title = "Save a copy",
            FileName = FileVault.SafeFileName(file.FileName.Length > 0 ? file.FileName : file.DisplayName),
            Filter = ext.Length > 0 ? $"{ext.TrimStart('.').ToUpperInvariant()} file|*{ext}|All files|*.*" : "All files|*.*"
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            await _vault.SaveCopyAsync(file, dialog.FileName);
            var folder = Path.GetDirectoryName(dialog.FileName) ?? "";
            _toasts.Show($"Saved a copy to {Path.GetFileName(folder.TrimEnd('\\'))}", ToastKind.Success, "Show it", () => ShowInFolder(dialog.FileName));
        }
        catch (Exception ex) { _toasts.Error("Couldn't save the copy: " + ex.Message); }
    }

    private static void ShowInFolder(string path)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
        catch { /* Explorer not available */ }
    }

    [RelayCommand]
    private async Task OpenExternal(VaultFile? file)
    {
        file ??= PreviewFile ?? Selected;
        if (file == null) return;
        try
        {
            if (await _vault.OpenAsync(file))
                _toasts.Show("Opened a temporary copy — it's wiped when Satchel locks or closes. If you change it, Satchel offers to keep the changes.", ToastKind.Info, durationMs: 6000);
        }
        catch (Exception ex) { _toasts.Error("Couldn't open it: " + ex.Message); }
    }

    /// <summary>A temporary copy for dragging a file out to Explorer or another app.</summary>
    public Task<string> TempCopyForDragAsync(VaultFile file) => _vault.TempCopyAsync(file);

    // ----- changing files -----

    [RelayCommand]
    private void ToggleFavorite(VaultFile? file)
    {
        file ??= Selected;
        if (file == null) return;
        file.IsFavorite = !file.IsFavorite;
        Refresh();
    }

    [RelayCommand]
    private async Task Rename(VaultFile? file)
    {
        file ??= Selected;
        if (file == null) return;
        var name = await _dialogs.PromptAsync("Name of your own",
            "Shown above the file name, only inside Satchel, to keep things organised. Saved and opened copies keep the real file name. Leave it empty to show just the file name.",
            file.Name, file.FileName, "Save", allowEmpty: true);
        if (name == null) return;
        file.Name = name.Trim();
    }

    [RelayCommand]
    private async Task RenameFile(VaultFile? file)
    {
        file ??= Selected;
        if (file == null) return;
        var name = await _dialogs.PromptAsync("File name", "The name a copy gets when you save or open it. Keep the extension (.pdf, .ovpn) so the right app opens it.",
            file.FileName, "name.ext", "Save");
        if (string.IsNullOrWhiteSpace(name)) return;
        file.FileName = FileVault.SafeFileName(name.Trim());
        await _vault.SaveAsync([file]);
    }

    [RelayCommand]
    private async Task MoveToFolder(VaultFile? file)
    {
        file ??= Selected;
        if (file == null) return;
        var options = new List<PickOption> { new("New section…", "Name it — Electricity bills, IDs, Car…", Glyphs.NewFolder, "\u0001new") };
        if (file.HasFolder) options.Add(new PickOption("No section", "Take it out of “" + file.Folder + "”", Glyphs.Close, ""));
        options.AddRange(_sections.Where(s => !string.Equals(s.Name.Trim(), file.Folder.Trim(), StringComparison.CurrentCultureIgnoreCase))
            .Select(s => new PickOption(s.Name.Trim(), $"{(s.IsInvoices ? "Invoices · " : "")}{_all.Count(f => !f.IsTrashed && string.Equals(f.Folder.Trim(), s.Name.Trim(), StringComparison.CurrentCultureIgnoreCase))} files",
                s.Glyph, s.Name.Trim(), s.Color)));
        if (await _dialogs.ShowAsync(new PickDialogViewModel("Move to a section", null, options, "Search sections")) is not PickOption { Value: string target }) return;
        if (target == "\u0001new")
        {
            if (await NewSectionCoreAsync(invoices: false) is not { } made) return;
            target = made.Name.Trim();
        }
        file.Folder = target;
        await FlushAsync();
        RefreshSide();
        Refresh();
        OnPropertyChanged(nameof(IsSelectedInvoice));
    }

    [RelayCommand]
    private async Task Replace(VaultFile? file)
    {
        file ??= Selected;
        if (file == null) return;
        var dialog = new OpenFileDialog { Title = $"Replace “{file.DisplayName}” with a newer file" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var info = new FileInfo(dialog.FileName);
            if (info.Length > FileVault.MaxFileSize) { _toasts.Warning($"Too big: the vault takes files up to {MaxSizeText}"); return; }
            var bytes = await File.ReadAllBytesAsync(dialog.FileName);
            if (FileVault.Hash(bytes) == file.Hash) { _toasts.Info("That's the same file as the one in the vault"); return; }
            await _vault.ReplaceAsync(file, bytes, info.Name, "Replaced");
            _toasts.Success($"Replaced — this is version {file.Version}; earlier ones are under Versions");
            await LoadVersionsAsync(file);
        }
        catch (Exception ex) { _toasts.Error("Couldn't replace it: " + ex.Message); }
    }

    [RelayCommand]
    private void CopyHash(VaultFile? file)
    {
        file ??= Selected;
        if (file == null || file.Hash.Length == 0) return;
        SecureClipboard.Copy(file.Hash, sensitive: false, what: "The SHA-256 checksum");
    }

    // ----- deleting -----

    [RelayCommand]
    private async Task Delete(VaultFile? file)
    {
        file ??= Selected;
        if (file == null) return;
        if (file.IsTrashed) { await DeleteForever(file); return; }
        if (ReferenceEquals(PreviewFile, file)) ClosePreview();
        await FlushAsync();
        await _vault.TrashAsync([file]);
        if (ReferenceEquals(Selected, file)) Selected = null;
        _toasts.Show($"“{file.DisplayName}” moved to Recently deleted", ToastKind.Info, "Undo", async () => await _vault.TrashAsync([file], trashed: false), durationMs: 6000);
    }

    [RelayCommand]
    private async Task Restore(VaultFile? file)
    {
        file ??= Selected;
        if (file == null) return;
        await _vault.TrashAsync([file], trashed: false);
        _toasts.Success($"“{file.DisplayName}” is back");
    }

    [RelayCommand]
    private async Task DeleteForever(VaultFile? file)
    {
        file ??= Selected;
        if (file == null) return;
        if (!await _dialogs.ConfirmAsync("Delete for good?", $"“{file.DisplayName}” and all its versions will be removed from the vault. This can't be undone.", "Delete for good", danger: true)) return;
        if (ReferenceEquals(Selected, file)) Selected = null;
        await _vault.DeleteForeverAsync([file]);
        _toasts.Success("Deleted for good");
    }

    [RelayCommand]
    private async Task EmptyTrash()
    {
        var trashed = _all.Where(f => f.IsTrashed).ToList();
        if (trashed.Count == 0) return;
        if (!await _dialogs.ConfirmAsync("Empty Recently deleted?", $"{trashed.Count} file{(trashed.Count == 1 ? "" : "s")} and their versions will be removed for good.",
                "Delete for good", danger: true)) return;
        Selected = null;
        await _vault.DeleteForeverAsync(trashed);
    }

    // ----- sections of your own (1.5.0) -----

    private string? SectionNameProblem(string name, VaultSection? except) =>
        _sections.Any(s => !ReferenceEquals(s, except) && string.Equals(s.Name.Trim(), name.Trim(), StringComparison.CurrentCultureIgnoreCase))
            ? $"You already have a section called “{name.Trim()}”." : null;

    [RelayCommand] private async Task NewSection() => await NewSectionCoreAsync(invoices: false, open: true);
    [RelayCommand] private async Task NewInvoiceSection() => await NewSectionCoreAsync(invoices: true, open: true);

    private async Task<VaultSection?> NewSectionCoreAsync(bool invoices, bool open = false)
    {
        var colors = invoices ? new[] { "amber", "orange", "teal", "sky", "green", "rose" } : new[] { "slate", "teal", "sky", "green", "amber", "rose" };
        var dialog = new CategoryDialogViewModel(invoices ? "New section for invoices" : "New section",
            invoices ? "One for each kind of bill — Anthropic bills, Electricity bills, Phone… Each invoice in it keeps who it's from, the amount, the dates and whether it's paid."
                     : "Name it after what goes in it — IDs, Car, Work, VPN…",
            invoices ? "e.g. Electricity bills" : "e.g. IDs", CategoryDialogViewModel.VaultIcons, icon: invoices ? Glyphs.Slip : Glyphs.Folder,
            color: colors[_sections.Count(s => s.IsInvoices == invoices) % colors.Length], validate: name => SectionNameProblem(name, null));
        if (await _dialogs.ShowAsync(dialog) is not true) return null;
        var section = new VaultSection
        {
            Name = dialog.Name.Trim(), Icon = dialog.Icon, Color = dialog.Color, IsInvoices = invoices,
            SortOrder = _sections.Count == 0 ? 0 : _sections.Max(s => s.SortOrder) + 1
        };
        await _vault.SaveSectionAsync(section);
        _sections.Add(section);
        RefreshSide();
        if (open && InvoiceFilters.Concat(Folders).FirstOrDefault(f => f.Key == "folder" && Equals(f.Payload, section.Name)) is { } filter) SelectFilter(filter);
        _toasts.Success(invoices ? $"“{section.Name}” is ready — drop its invoices on the page" : $"“{section.Name}” is ready — drop files on the page to add them");
        return section;
    }

    [RelayCommand]
    private async Task EditSection(SideFilter? filter)
    {
        if (SectionNamed(filter?.Payload as string) is not { } s) return;
        var oldName = s.Name.Trim();
        var dialog = new CategoryDialogViewModel(s.IsInvoices ? "Edit the invoices section" : "Edit the section", "Deleting it keeps its files in the vault, in no section.",
            "Section name", CategoryDialogViewModel.VaultIcons, s.Name, s.Glyph, s.Color, "Delete section", name => SectionNameProblem(name, s));
        var result = await _dialogs.ShowAsync(dialog);
        if (result is "delete") { await DeleteSection(filter); return; }
        if (result is not true) return;
        await FlushAsync();
        s.Name = dialog.Name.Trim();
        s.Icon = dialog.Icon;
        s.Color = dialog.Color;
        var files = _all.Where(f => string.Equals(f.Folder.Trim(), oldName, StringComparison.CurrentCultureIgnoreCase)).ToList();
        _touched.UnionWith(files);
        await _vault.RenameSectionAsync(s, oldName, files);
        bool wasOpen = ReferenceEquals(filter, Filter);
        RefreshSide();
        if (wasOpen && InvoiceFilters.Concat(Folders).FirstOrDefault(f => f.Key == "folder" && Equals(f.Payload, s.Name)) is { } again) SelectFilter(again);
        Refresh();
    }

    [RelayCommand]
    private async Task DeleteSection(SideFilter? filter)
    {
        if (SectionNamed(filter?.Payload as string) is not { } s) return;
        var files = _all.Where(f => string.Equals(f.Folder.Trim(), s.Name.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (_settings.Current.ConfirmDeletes && !await _dialogs.ConfirmAsync($"Delete the section “{s.Name}”?",
                files.Count == 0 ? "It's empty; nothing else changes." : $"Its {(files.Count == 1 ? "file stays" : $"{files.Count} files stay")} in the vault, in no section — nothing is deleted.",
                "Delete section", danger: true)) return;
        await FlushAsync();
        _touched.UnionWith(files);
        await _vault.DeleteSectionAsync(s, files);
        _sections.Remove(s);
        if (ReferenceEquals(filter, Filter)) SelectFilter(MainFilters[0]);
        RefreshSide();
        Refresh();
    }

    /// <summary>A section for invoices, or for other files (the invoices' details stay with each file either way).</summary>
    [RelayCommand]
    private async Task ToggleInvoiceSection(SideFilter? filter)
    {
        if (SectionNamed(filter?.Payload as string) is not { } s) return;
        bool wasOpen = ReferenceEquals(filter, Filter);
        s.IsInvoices = !s.IsInvoices;
        if (s.Icon == Glyphs.Folder && s.IsInvoices) s.Icon = Glyphs.Slip;
        else if (s.Icon == Glyphs.Slip && !s.IsInvoices) s.Icon = Glyphs.Folder;
        await _vault.SaveSectionAsync(s);
        RefreshSide();
        if (wasOpen && InvoiceFilters.Concat(Folders).FirstOrDefault(f => f.Key == "folder" && Equals(f.Payload, s.Name.Trim())) is { } again) SelectFilter(again);
        Refresh();
        OnPropertyChanged(nameof(IsSelectedInvoice));
        _toasts.Info(s.IsInvoices ? $"“{s.Name}” is a section for invoices now" : $"“{s.Name}” is a section for other files now");
    }

    [RelayCommand] private Task MoveSectionUp(SideFilter? filter) => MoveSectionAsync(filter, -1);
    [RelayCommand] private Task MoveSectionDown(SideFilter? filter) => MoveSectionAsync(filter, +1);

    /// <summary>Up or down among the sections of its kind.</summary>
    private async Task MoveSectionAsync(SideFilter? filter, int delta)
    {
        if (SectionNamed(filter?.Payload as string) is not { } s) return;
        var same = _sections.Where(x => x.IsInvoices == s.IsInvoices).OrderBy(x => x.SortOrder).ToList();
        int i = same.IndexOf(s), j = i + delta;
        if (i < 0 || j < 0 || j >= same.Count) return;
        (same[i], same[j]) = (same[j], same[i]);
        var order = _sections.Where(x => x.IsInvoices != s.IsInvoices).OrderBy(x => x.SortOrder).ToList();
        var all = s.IsInvoices ? same.Concat(order).ToList() : order.Concat(same).ToList();
        for (int k = 0; k < all.Count; k++)
        {
            all[k].SortOrder = k;
            await _vault.SaveSectionAsync(all[k]);
        }
        _sections = all;
        RefreshSide();
    }

    /// <summary>Files dropped on a section in the side panel move into it.</summary>
    public async Task MoveToSectionAsync(VaultFile file, string section)
    {
        if (string.Equals(file.Folder.Trim(), section, StringComparison.CurrentCultureIgnoreCase)) return;
        file.Folder = section;
        _dirty.Add(file);
        _touched.Add(file);
        await FlushAsync();
        RefreshSide();
        Refresh();
        _toasts.Success($"Moved to “{section}”");
    }

    // ----- invoices and Money (1.5.0) -----

    [RelayCommand]
    private void MarkPaid(VaultFile? file)
    {
        file ??= Selected;
        if (file == null) return;
        file.Invoice.PaidOn = file.Invoice.IsPaid ? null : DateTime.Today;
    }

    private void OnLedgerChanged()
    {
        if (_disposed || Selected == null) return;
        Application.Current?.Dispatcher.BeginInvoke(async () => await LoadLinkedAsync(Selected));
    }

    /// <summary>The Money entries that point at this file.</summary>
    private async Task LoadLinkedAsync(VaultFile? file)
    {
        if (file == null) { LinkedEntries.Clear(); OnPropertyChanged(nameof(HasLinkedEntries)); return; }
        List<LinkedMoneyEntry> found;
        try { found = await _ledger.EntriesForDocumentAsync(file.Id); }
        catch { found = []; }
        if (!ReferenceEquals(file, Selected)) return;
        LinkedEntries.Clear();
        foreach (var e in found) LinkedEntries.Add(e);
        OnPropertyChanged(nameof(HasLinkedEntries));
        // the payment recorded from this invoice ("Record the payment in Money"): the invoice is paid that day
        if (_recordingFor == file.Id && found.Count > 0)
        {
            _recordingFor = null;
            if (file.IsInvoice && !file.Invoice.IsPaid) file.Invoice.PaidOn = found[0].Date;
        }
    }

    /// <summary>The invoice whose payment is being recorded in Money (it's marked paid once the entry is saved).</summary>
    private int? _recordingFor;

    /// <summary>"Record the payment in Money": Money's entry opens filled in from the invoice, linked to this file.</summary>
    [RelayCommand]
    private async Task RecordInMoney(VaultFile? file)
    {
        file ??= Selected;
        if (file == null) return;
        await FlushAsync();
        var inv = file.Invoice;
        var payee = inv.Issuer.Length > 0 ? inv.Issuer : file.IsInvoice ? file.Folder.Trim() : "";
        var note = inv.Number.Length > 0 ? $"Invoice {inv.Number}" : file.DisplayName;
        _recordingFor = file.Id;
        _nav.NavigateTo("Money", new MoneyDocumentEntry(file.Id, inv.Amount, inv.PaidOn ?? DateTime.Today, payee, note));
    }

    [RelayCommand]
    private void OpenLinkedEntry(LinkedMoneyEntry? entry)
    {
        if (entry != null) _nav.NavigateTo("Money", new MoneyTarget("Entries", entry.EntryId));
    }

    /// <summary>An entry already in Money gets this file as its document (the closest ones by amount and date come first).</summary>
    [RelayCommand]
    private async Task LinkMoneyEntry(VaultFile? file)
    {
        file ??= Selected;
        if (file == null) return;
        var candidates = await _ledger.EntriesNearAsync(file.Invoice.Amount, file.Invoice.PaidOn ?? file.Invoice.IssuedOn ?? file.CreatedAt);
        if (candidates.Count == 0) { _toasts.Info("No entries in Money yet"); return; }
        var options = candidates.Select(c => new PickOption(c.Title, c.Detail, Glyphs.Card, c.EntryId, c.HasDocument ? "amber" : "slate")).ToList();
        if (await _dialogs.ShowAsync(new PickDialogViewModel($"Link “{file.DisplayName}” to an entry", "The closest by amount and date come first.", options, "Search entries"))
            is not PickOption { Value: int id }) return;
        await _ledger.SetDocumentAsync(id, file.Id);
        await LoadLinkedAsync(file);
        _toasts.Success("Linked — the entry shows a 📎 in Money");
    }

    [RelayCommand]
    private async Task UnlinkMoneyEntry(LinkedMoneyEntry? entry)
    {
        if (entry == null) return;
        await _ledger.SetDocumentAsync(entry.EntryId, null);
        await LoadLinkedAsync(Selected);
    }

    // ----- versions -----

    private async Task LoadVersionsAsync(VaultFile? file)
    {
        Versions.Clear();
        if (file == null || file.VersionCount <= 1) return;
        var list = await _vault.VersionsAsync(file.Id);
        if (!ReferenceEquals(file, Selected)) return;
        Versions.Clear();
        foreach (var v in list) Versions.Add(v);
    }

    public bool IsCurrentVersion(VaultFileVersion v) => Selected != null && v.Number == Selected.Version;

    [RelayCommand]
    private async Task SaveVersion(VaultFileVersion? version)
    {
        if (version == null || Selected is not { } file) return;
        var name = version.FileName.Length > 0 ? version.FileName : file.FileName;
        var dialog = new SaveFileDialog
        {
            Title = $"Save version {version.Number}",
            FileName = Path.GetFileNameWithoutExtension(name) + $" (v{version.Number})" + Path.GetExtension(name),
            Filter = "All files|*.*"
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            await _vault.SaveCopyAsync(file, dialog.FileName, version.Number);
            _toasts.Show("Saved a copy of that version", ToastKind.Success, "Show it", () => ShowInFolder(dialog.FileName));
        }
        catch (Exception ex) { _toasts.Error("Couldn't save it: " + ex.Message); }
    }

    [RelayCommand]
    private async Task RestoreVersion(VaultFileVersion? version)
    {
        if (version == null || Selected is not { } file || version.Number == file.Version) return;
        await _vault.RestoreVersionAsync(file, version);
        _toasts.Success($"Version {version.Number} is the current one again (as version {file.Version})");
        await LoadVersionsAsync(file);
    }

    [RelayCommand]
    private async Task DeleteVersion(VaultFileVersion? version)
    {
        if (version == null || Selected is not { } file || version.Number == file.Version) return;
        if (!await _dialogs.ConfirmAsync("Delete this version?", $"Version {version.Number} ({Format.Bytes(version.Size)}) will be removed for good.", "Delete", danger: true)) return;
        await _vault.DeleteVersionAsync(file, version);
        await LoadVersionsAsync(file);
    }

    public void Dispose()
    {
        _disposed = true;
        _saveTimer.Stop();
        _vault.Changed -= OnVaultChanged;
        _ledger.Changed -= OnLedgerChanged;
        if (Selected != null) Selected.PropertyChanged -= OnFileChanged;
        Preview = null;
        Visible.Clear();
        _all.Clear();
    }
}
