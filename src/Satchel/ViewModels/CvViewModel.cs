using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>
/// CV builder: CVs written once and printed beautifully. Your details, a profile and sections (jobs, schools, skills, languages…)
/// on the left; a live preview of the page on the right in one of four templates; a PDF to send.
/// </summary>
public sealed partial class CvViewModel : PageViewModel, IDisposable
{
    private readonly INavigator _nav;
    private readonly DataStore _store;
    private readonly DialogService _dialogs;
    private readonly ToastService _toasts;
    private readonly SettingsService _settings;
    private readonly DispatcherTimer _saveTimer;
    private readonly DispatcherTimer _renderTimer;
    private bool _loaded, _dirty, _disposed, _structureChanged;

    public CvViewModel(INavigator nav, DataStore store, DialogService dialogs, ToastService toasts, SettingsService settings)
    {
        _nav = nav;
        _store = store;
        _dialogs = dialogs;
        _toasts = toasts;
        _settings = settings;
        _saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _saveTimer.Tick += async (_, _) => await FlushAsync();
        _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _renderTimer.Tick += (_, _) =>
        {
            _renderTimer.Stop();
            if (_disposed) return;
            PreviewChanged?.Invoke(_structureChanged);
            _structureChanged = false;
        };
    }

    public override string Title => "CV builder";

    public ObservableCollection<Resume> Resumes { get; } = [];
    public IReadOnlyList<CvTemplate> Templates => CvRenderer.Templates;
    public IReadOnlyList<ColorOption> Accents => CvRenderer.Accents;
    public IReadOnlyList<string> LanguageLevels => CvSections.LanguageLevels;

    [ObservableProperty] private Resume? _current;
    [ObservableProperty] private CvContent? _content;
    [ObservableProperty] private bool _isNarrow;

    /// <summary>The preview needs new content: true = reload the page, false = swap the content in.</summary>
    public event Action<bool>? PreviewChanged;

    public bool HasCurrent => Current != null;
    public bool IsEmpty => Resumes.Count == 0;
    public bool ShowEditor => !IsNarrow || _settings.Current.CvPane != "preview";
    public bool ShowPreview => !IsNarrow || _settings.Current.CvPane == "preview";
    public bool IsEditPane => _settings.Current.CvPane != "preview";
    public bool IsPreviewPane => _settings.Current.CvPane == "preview";
    public string PaperText => Current?.Paper == "Letter" ? "US Letter" : "A4";

    /// <summary>Kinds you can add (each once; "More" any number of times).</summary>
    public IReadOnlyList<PickOption> AddableSections => Content == null ? [] : CvSections.All
        .Where(k => k == CvSectionKind.Custom || Content.Sections.All(s => s.Kind != k))
        .Select(k => new PickOption(CvSections.Name(k), k == CvSectionKind.Custom ? "A section of your own" : "", CvSections.Glyph(k), k)).ToList();

    partial void OnIsNarrowChanged(bool value) => RaisePanes();

    private void RaisePanes()
    {
        OnPropertyChanged(nameof(ShowEditor));
        OnPropertyChanged(nameof(ShowPreview));
        OnPropertyChanged(nameof(IsEditPane));
        OnPropertyChanged(nameof(IsPreviewPane));
    }

    [RelayCommand]
    private void SetPane(string? pane)
    {
        _settings.Current.CvPane = pane == "preview" ? "preview" : "edit";
        RaisePanes();
        if (ShowPreview) PreviewChanged?.Invoke(true);
    }

    public override object? ReloadParameter => Current?.Id;

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (!_loaded)
        {
            var list = await _store.RunAsync(db => db.Resumes.OrderBy(r => r.SortOrder).ThenBy(r => r.CreatedAt).ToList());
            foreach (var r in list) Resumes.Add(r);
            _loaded = true;
            OnPropertyChanged(nameof(IsEmpty));
            var start = parameter is int id ? Resumes.FirstOrDefault(r => r.Id == id) : Resumes.FirstOrDefault(r => r.Id == _settings.Current.CvLastId);
            Open(start ?? Resumes.FirstOrDefault());
            return;
        }
        if (parameter is int pick && Resumes.FirstOrDefault(r => r.Id == pick) is { } r2) { await FlushAsync(); Open(r2); }
        else if (parameter is "new") await NewCv();
    }

    public override void OnNewShortcut() => _ = NewCv();

    // ----- opening and watching for edits -----

    private void Open(Resume? cv)
    {
        Detach();
        Current = cv;
        Content = cv == null ? null : CvContent.Parse(cv.ContentJson);
        if (cv != null) _settings.Current.CvLastId = cv.Id;
        Attach();
        OnPropertyChanged(nameof(HasCurrent));
        OnPropertyChanged(nameof(AddableSections));
        OnPropertyChanged(nameof(PaperText));
        PreviewChanged?.Invoke(true);
    }

    [RelayCommand]
    private async Task Select(Resume? cv)
    {
        if (cv == null || ReferenceEquals(cv, Current)) return;
        await FlushAsync();
        Open(cv);
    }

    private void Attach()
    {
        if (Current != null) Current.PropertyChanged += OnLookChanged;
        if (Content == null) return;
        Content.PropertyChanged += OnChanged;
        Content.Person.PropertyChanged += OnChanged;
        Content.Sections.CollectionChanged += OnSectionsChanged;
        foreach (var s in Content.Sections) Watch(s);
    }

    private void Detach()
    {
        if (Current != null) Current.PropertyChanged -= OnLookChanged;
        if (Content == null) return;
        Content.PropertyChanged -= OnChanged;
        Content.Person.PropertyChanged -= OnChanged;
        Content.Sections.CollectionChanged -= OnSectionsChanged;
        foreach (var s in Content.Sections) Unwatch(s);
    }

    private void Watch(CvSection s)
    {
        s.PropertyChanged += OnChanged;
        s.Entries.CollectionChanged += OnEntriesChanged;
        foreach (var e in s.Entries) e.PropertyChanged += OnChanged;
    }

    private void Unwatch(CvSection s)
    {
        s.PropertyChanged -= OnChanged;
        s.Entries.CollectionChanged -= OnEntriesChanged;
        foreach (var e in s.Entries) e.PropertyChanged -= OnChanged;
    }

    private void OnSectionsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems != null) foreach (CvSection s in e.OldItems) Unwatch(s);
        if (e.NewItems != null) foreach (CvSection s in e.NewItems) Watch(s);
        OnPropertyChanged(nameof(AddableSections));
        Changed(render: true);
    }

    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems != null) foreach (CvEntry x in e.OldItems) x.PropertyChanged -= OnChanged;
        if (e.NewItems != null) foreach (CvEntry x in e.NewItems) x.PropertyChanged += OnChanged;
        Changed(render: true);
    }

    private static readonly HashSet<string> NotContent =
    [
        "", nameof(CvEntry.SectionKind), nameof(CvEntry.Heading), nameof(CvEntry.DatesText), nameof(CvEntry.TitleHint), nameof(CvEntry.OrgHint),
        nameof(CvEntry.ShowLocation), nameof(CvEntry.ShowEnd), nameof(CvEntry.ShowLink), nameof(CvEntry.StartHint), nameof(CvEntry.DescriptionHint),
        nameof(CvSection.Glyph), nameof(CvSection.KindName), nameof(CvSection.HasLevels), nameof(CvSection.HasDetails)
    ];

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == null || NotContent.Contains(e.PropertyName)) return;
        // Opening or closing a card in the editor is remembered, but the page doesn't change.
        Changed(render: e.PropertyName is not (nameof(CvEntry.IsExpanded) or nameof(CvSection.IsExpanded)));
    }

    private void OnLookChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Resume.Template) or nameof(Resume.Accent) or nameof(Resume.Font) or nameof(Resume.Paper) or nameof(Resume.ShowPhoto) or nameof(Resume.Photo))
        {
            _structureChanged = true;
            Changed(render: true);
            OnPropertyChanged(nameof(PaperText));
        }
        else if (e.PropertyName is nameof(Resume.Name)) Changed(render: false);
    }

    private void Changed(bool render)
    {
        _dirty = true;
        _saveTimer.Stop();
        _saveTimer.Start();
        if (!render) return;
        _renderTimer.Stop();
        _renderTimer.Start();
    }

    public override async Task FlushAsync()
    {
        _saveTimer.Stop();
        if (!_dirty || Current is not { } cv || Content is not { } content) return;
        _dirty = false;
        cv.ContentJson = content.Serialize();
        cv.Touch();
        await _store.UpdateAsync(cv);
    }

    // ----- the preview -----

    public string PreviewPage() => Current != null && Content != null ? CvRenderer.Page(Current, Content) : "";
    public string PreviewCss() => Current != null ? CvRenderer.Css(Current) : "";
    public string PreviewBody() => Current != null && Content != null ? CvRenderer.Body(Current, Content) : "";

    /// <summary>The width of a page on screen, in WPF pixels (A4 = 210 mm).</summary>
    public double PageWidthPx => (Current?.Paper == "Letter" ? 215.9 : 210) / 25.4 * 96;

    // ----- CVs -----

    [RelayCommand]
    private async Task NewCv()
    {
        await FlushAsync();
        // A new CV starts with the details from the last one you worked on (photo too).
        var source = Resumes.OrderByDescending(r => r.UpdatedAt).FirstOrDefault();
        var person = source != null ? CvContent.Parse(source.ContentJson).Person : null;
        var cv = new Resume
        {
            Name = Resumes.Count == 0 ? "My CV" : $"CV {Resumes.Count + 1}",
            Template = source?.Template ?? "modern",
            Accent = source?.Accent ?? "teal",
            Font = source?.Font ?? "sans",
            Paper = source?.Paper ?? "A4",
            Photo = source?.Photo,
            ShowPhoto = source?.ShowPhoto ?? true,
            ContentJson = CvContent.Starter(person).Serialize(),
            SortOrder = (Resumes.Count == 0 ? 0 : Resumes.Max(r => r.SortOrder)) + 1
        };
        await _store.AddAsync(cv);
        Resumes.Add(cv);
        OnPropertyChanged(nameof(IsEmpty));
        Open(cv);
    }

    [RelayCommand]
    private async Task Duplicate(Resume? cv)
    {
        cv ??= Current;
        if (cv == null) return;
        await FlushAsync();
        var copy = new Resume
        {
            Name = cv.DisplayName + " (copy)", ContentJson = cv.ContentJson, Photo = cv.Photo, Template = cv.Template, Accent = cv.Accent, Font = cv.Font, Paper = cv.Paper,
            ShowPhoto = cv.ShowPhoto, IsPrivate = cv.IsPrivate, SortOrder = cv.SortOrder + 0.5
        };
        await _store.AddAsync(copy);
        Resumes.Insert(Resumes.IndexOf(cv) + 1, copy);
        Open(copy);
        _toasts.Success("Copied — tailor this one for the job");
    }

    [RelayCommand]
    private async Task Rename(Resume? cv)
    {
        cv ??= Current;
        if (cv == null) return;
        var name = await _dialogs.PromptAsync("Rename the CV", "Only you see this name (the printed CV shows yours).", cv.DisplayName, "Developer — short", "Rename");
        if (string.IsNullOrWhiteSpace(name)) return;
        cv.Name = name.Trim();
        await _store.UpdateAsync(cv);
    }

    [RelayCommand]
    private async Task Delete(Resume? cv)
    {
        cv ??= Current;
        if (cv == null) return;
        if (_settings.Current.ConfirmDeletes && !await _dialogs.ConfirmAsync("Delete this CV?", $"“{cv.DisplayName}” will be deleted.", "Delete", danger: true)) return;
        if (ReferenceEquals(cv, Current)) { _dirty = false; Detach(); }
        await _store.DeleteAsync(cv);
        int i = Resumes.IndexOf(cv);
        Resumes.Remove(cv);
        OnPropertyChanged(nameof(IsEmpty));
        if (ReferenceEquals(cv, Current) || Current == null) Open(Resumes.Count == 0 ? null : Resumes[Math.Clamp(i, 0, Resumes.Count - 1)]);
        _toasts.Info("CV deleted");
    }

    // ----- the look -----

    [RelayCommand] private void SetTemplate(string? key) { if (Current != null && key != null) Current.Template = key; }
    [RelayCommand] private void SetAccent(string? key) { if (Current != null && key != null) Current.Accent = key; }
    [RelayCommand] private void SetFont(string? font) { if (Current != null && font != null) Current.Font = font; }
    [RelayCommand] private void SetPaper(string? paper) { if (Current != null && paper != null) Current.Paper = paper; }

    [RelayCommand]
    private async Task ChoosePhoto()
    {
        if (Current is not { } cv) return;
        if (await PictureGallery.PickAsync(480, true, "CV") is { } bytes)
        {
            cv.Photo = bytes;
            cv.ShowPhoto = true;
        }
    }

    [RelayCommand] private void RemovePhoto() { if (Current != null) Current.Photo = null; }

    // ----- sections and entries -----

    [RelayCommand]
    private void AddSection(PickOption? option)
    {
        if (Content == null || option?.Value is not CvSectionKind kind) return;
        var section = CvSection.Create(kind);
        section.Entries.Add(new CvEntry { SectionKind = kind });
        // Short sections go after the long ones; "More" at the end.
        Content.Sections.Add(section);
    }

    [RelayCommand]
    private async Task RemoveSection(CvSection? section)
    {
        if (Content == null || section == null) return;
        bool hasContent = section.Entries.Any(e => e.Title.Trim().Length > 0 || e.Description.Trim().Length > 0);
        if (hasContent && !await _dialogs.ConfirmAsync("Remove this section?", $"“{section.Title}” and everything in it will be removed from this CV.", "Remove", danger: true)) return;
        Content.Sections.Remove(section);
    }

    [RelayCommand] private void MoveSectionUp(CvSection? s) => MoveSection(s, -1);
    [RelayCommand] private void MoveSectionDown(CvSection? s) => MoveSection(s, 1);

    private void MoveSection(CvSection? s, int delta)
    {
        if (Content == null || s == null) return;
        int i = Content.Sections.IndexOf(s), j = i + delta;
        if (i < 0 || j < 0 || j >= Content.Sections.Count) return;
        Content.Sections.Move(i, j);
    }

    [RelayCommand]
    private void AddEntry(CvSection? section)
    {
        if (section == null) return;
        foreach (var e in section.Entries.Where(e => section.HasDetails)) e.IsExpanded = false;
        var entry = new CvEntry { SectionKind = section.Kind };
        // The newest job or school usually goes first.
        if (section.Kind is CvSectionKind.Experience or CvSectionKind.Education or CvSectionKind.Projects or CvSectionKind.Volunteering) section.Entries.Insert(0, entry);
        else section.Entries.Add(entry);
        section.IsExpanded = true;
    }

    private CvSection? SectionOf(CvEntry entry) => Content?.Sections.FirstOrDefault(s => s.Entries.Contains(entry));

    [RelayCommand]
    private void RemoveEntry(CvEntry? entry)
    {
        if (entry != null) SectionOf(entry)?.Entries.Remove(entry);
    }

    [RelayCommand] private void MoveEntryUp(CvEntry? entry) => MoveEntry(entry, -1);
    [RelayCommand] private void MoveEntryDown(CvEntry? entry) => MoveEntry(entry, 1);

    private void MoveEntry(CvEntry? entry, int delta)
    {
        if (entry == null || SectionOf(entry) is not { } s) return;
        int i = s.Entries.IndexOf(entry), j = i + delta;
        if (j < 0 || j >= s.Entries.Count) return;
        s.Entries.Move(i, j);
    }

    [RelayCommand] private void ToggleEntry(CvEntry? entry) { if (entry != null) entry.IsExpanded = !entry.IsExpanded; }
    [RelayCommand] private void ToggleSection(CvSection? s) { if (s != null) s.IsExpanded = !s.IsExpanded; }

    [RelayCommand]
    private void SetSkillLevel(object? parameter)
    {
        if (parameter is object[] { Length: 2 } a && a[0] is CvEntry entry && int.TryParse(a[1]?.ToString(), out var level))
            entry.Level = entry.Level == level ? 0 : level;
    }

    /// <summary>Projects from the Portfolio become entries (title, client, dates, the pitch, the first link).</summary>
    [RelayCommand]
    private async Task ImportFromPortfolio(CvSection? section)
    {
        if (Content == null) return;
        var items = await _store.RunAsync(db => db.PortfolioItems.Where(i => i.Status != PortfolioStatus.Archived).ToList());
        if (items.Count == 0) { _toasts.Info("Your portfolio is empty — add work there first"); return; }
        var options = items.OrderByDescending(i => i.EndDate ?? i.StartDate ?? i.CreatedAt)
            .Select(i => new PickOption(i.DisplayTitle, i.MetaText, Glyphs.Work, i, i.Color)).ToList();
        if (await _dialogs.ShowAsync(new PickDialogViewModel("Add from your portfolio", "It's copied in — change it here as you like.", options, "Search your work")) is not PickOption { Value: PortfolioItem item }) return;
        section ??= Content.Sections.FirstOrDefault(s => s.Kind == CvSectionKind.Projects);
        if (section == null)
        {
            section = CvSection.Create(CvSectionKind.Projects);
            Content.Sections.Add(section);
        }
        static string M(DateTime? d) => d is { } x ? x.ToString("MMM yyyy", System.Globalization.CultureInfo.CurrentCulture) : "";
        var description = string.Join("\n", new[] { item.Subtitle.Trim(), item.SkillList.Count > 0 ? "- " + string.Join(", ", item.SkillList) : "" }.Where(x => x.Length > 0));
        foreach (var e in section.Entries.Where(e => e.Title.Trim().Length == 0 && e.Description.Trim().Length == 0).ToList()) section.Entries.Remove(e);
        section.Entries.Insert(0, new CvEntry
        {
            SectionKind = section.Kind, Title = item.Title, Org = item.Client, Start = M(item.StartDate), End = M(item.EndDate), Description = description,
            Link = item.Links.FirstOrDefault()?.Url ?? "", IsExpanded = true
        });
        section.IsExpanded = true;
        _toasts.Success($"“{item.DisplayTitle}” added to {section.Title}");
    }

    // ----- export -----

    private string FileBase => FileVault.SafeFileName((Content?.Person.FullName.Trim() is { Length: > 0 } n ? n + " CV" : Current?.DisplayName) ?? "CV");

    [RelayCommand]
    private async Task ExportPdf()
    {
        if (Current is not { } cv || Content is not { } content) return;
        await FlushAsync();
        var dialog = new SaveFileDialog { Title = "Save the CV as a PDF", FileName = FileBase + ".pdf", Filter = "PDF|*.pdf" };
        if (dialog.ShowDialog() != true) return;
        IsLoading = true;
        try
        {
            if (await HtmlPdf.SaveAsync(CvRenderer.Page(cv, content, forPrint: true), dialog.FileName, cv.Paper))
            {
                cv.ExportedAt = DateTime.Now;
                await _store.UpdateAsync(cv);
                _toasts.Show($"Saved {Path.GetFileName(dialog.FileName)}", ToastKind.Success, "Open it", () => UiOpen(dialog.FileName));
            }
            else _toasts.Error("The PDF couldn't be made");
        }
        catch (Exception ex) { _toasts.Error("The PDF couldn't be made: " + ex.Message); }
        finally { IsLoading = false; }
    }

    /// <summary>Writes the PDF without asking where (tests and the palette's quick export).</summary>
    public async Task<bool> ExportPdfToAsync(string path)
    {
        if (Current is not { } cv || Content is not { } content) return false;
        await FlushAsync();
        return await HtmlPdf.SaveAsync(CvRenderer.Page(cv, content, forPrint: true), path, cv.Paper);
    }

    [RelayCommand]
    private async Task ExportHtml()
    {
        if (Current is not { } cv || Content is not { } content) return;
        var dialog = new SaveFileDialog { Title = "Save the CV as a web page", FileName = FileBase + ".html", Filter = "Web page|*.html" };
        if (dialog.ShowDialog() != true) return;
        await File.WriteAllTextAsync(dialog.FileName, CvRenderer.Page(cv, content).Replace("<script>", "<!--").Replace("</script>", "-->"));
        _toasts.Success("Saved the web page");
    }

    [RelayCommand]
    private async Task ExportMarkdown()
    {
        if (Content is not { } content) return;
        var dialog = new SaveFileDialog { Title = "Save the CV as text", FileName = FileBase + ".md", Filter = "Markdown|*.md|Text|*.txt" };
        if (dialog.ShowDialog() != true) return;
        await File.WriteAllTextAsync(dialog.FileName, CvRenderer.Markdown(content));
        _toasts.Success("Saved as text");
    }

    [RelayCommand]
    private void CopyText()
    {
        if (Content is { } content) SecureClipboard.Copy(CvRenderer.Markdown(content), sensitive: false, what: "The CV text");
    }

    private static void UiOpen(string path)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); }
        catch { /* no PDF viewer */ }
    }

    public void Dispose()
    {
        _disposed = true;
        _saveTimer.Stop();
        _renderTimer.Stop();
        Detach();
    }
}
