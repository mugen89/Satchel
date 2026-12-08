using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Controls;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Import;

namespace Satchel.ViewModels;

/// <summary>
/// Highlights and margin notes in the Library (1.5.8): select words in a document and pick a colour — they're marked
/// wherever the document is shown, and listed beside it with a note each; a PDF gets notes for its pages instead. Notes
/// save as you type; a highlight can be deleted (Undo) and all of them copied into a note.
/// </summary>
public sealed partial class LibraryViewModel
{
    public ObservableCollection<DocHighlight> Highlights { get; } = [];
    public static IReadOnlyList<string> HighlightColors { get; } = ["amber", "green", "sky", "rose"];

    [ObservableProperty] private int _newNotePage = 1;
    [ObservableProperty] private string _newNoteText = "";

    private readonly HashSet<DocHighlight> _notesToSave = [];
    private DispatcherTimer? _noteTimer;

    public bool HasHighlights => Highlights.Count > 0;
    public string HighlightsTitle => SelectedDoc?.IsPdf == true ? "Page notes" : "Highlights";
    public string HighlightsCount => Highlights.Count == 0 ? "" : Highlights.Count.ToString();
    /// <summary>The panel beside the text: on, and something to show (a PDF always has the page-note box).</summary>
    public bool ShowNotesPanel => Settings.ReaderShowNotes && SelectedDoc != null && (HasHighlights || SelectedDoc.IsPdf);
    /// <summary>The PDF itself (its only asset).</summary>
    public byte[]? PdfBytes => SelectedDoc?.IsPdf == true ? _assets.FirstOrDefault(a => a.Name == PdfFile.AssetName)?.Data : null;

    /// <summary>The highlights changed: the view paints them again.</summary>
    public event Action? HighlightsChanged;
    /// <summary>Show this highlight (scroll to it), or this page of the PDF.</summary>
    public event Action<DocHighlight>? HighlightJumpRequested;

    private void SetHighlights(List<DocHighlight> list)
    {
        foreach (var h in Highlights) h.PropertyChanged -= OnHighlightEdited;
        Highlights.Clear();
        foreach (var h in list.OrderBy(h => h.Page).ThenBy(h => h.Offset).ThenBy(h => h.Id))
        {
            h.PropertyChanged += OnHighlightEdited;
            Highlights.Add(h);
        }
        NewNotePage = 1;
        NewNoteText = "";
        HighlightsUpdated();
    }

    private void HighlightsUpdated()
    {
        OnPropertyChanged(nameof(HasHighlights));
        OnPropertyChanged(nameof(HighlightsTitle));
        OnPropertyChanged(nameof(HighlightsCount));
        OnPropertyChanged(nameof(ShowNotesPanel));
    }

    private void Insert(DocHighlight h)
    {
        h.PropertyChanged += OnHighlightEdited;
        int at = 0;
        while (at < Highlights.Count && (Highlights[at].Page, Highlights[at].Offset).CompareTo((h.Page, h.Offset)) <= 0) at++;
        Highlights.Insert(at, h);
        HighlightsUpdated();
    }

    /// <summary>Marks the words chosen in the reader (the view works out where they are).</summary>
    public async Task<DocHighlight?> AddHighlightAsync(string quote, string before, int offset, string color)
    {
        if (SelectedDoc is not { IsText: true } doc || quote.Trim().Length == 0) return null;
        var h = new DocHighlight { DocId = doc.Id, Quote = quote, Before = before, Offset = offset, Color = HighlightColors.Contains(color) ? color : "amber" };
        await _store.AddAsync(h);
        if (!ReferenceEquals(SelectedDoc, doc)) return h;
        Insert(h);
        if (!Settings.ReaderShowNotes) Settings.ReaderShowNotes = true;
        HighlightsChanged?.Invoke();
        return h;
    }

    [RelayCommand]
    private async Task DeleteHighlight(DocHighlight? h)
    {
        if (h == null) return;
        await _store.DeleteAsync(h);
        h.PropertyChanged -= OnHighlightEdited;
        Highlights.Remove(h);
        _notesToSave.Remove(h);
        HighlightsUpdated();
        HighlightsChanged?.Invoke();
        var what = h.IsPageNote ? $"the note on page {h.Page}" : "the highlight";
        _toasts.Show($"Deleted {what}", ToastKind.Info, "Undo", () => _ = UndoDeleteHighlightAsync(h), 6000);
    }

    private async Task UndoDeleteHighlightAsync(DocHighlight h)
    {
        await _store.AddAsync(h);
        if (SelectedDoc?.Id != h.DocId) return;
        Insert(h);
        HighlightsChanged?.Invoke();
    }

    [RelayCommand]
    private void JumpToHighlight(DocHighlight? h)
    {
        if (h != null) HighlightJumpRequested?.Invoke(h);
    }

    // ----- 2.0.0 Highlights: opened for one of its highlights -----

    /// <summary>A highlight to show once its document is open and drawn.</summary>
    private int _jumpTo;

    private void JumpWhenDrawn(int highlightId)
    {
        if (Highlights.FirstOrDefault(h => h.Id == highlightId) is { } here) JumpLater(here);
        else _jumpTo = highlightId;
    }

    /// <summary>The document's highlights were read: the one it was opened for, shown.</summary>
    private void JumpIfAsked()
    {
        if (_jumpTo == 0 || Highlights.FirstOrDefault(h => h.Id == _jumpTo) is not { } jump) return;
        _jumpTo = 0;
        JumpLater(jump);
    }

    /// <summary>After the drawing and the reading place put back (queued before it, and sooner: those would undo the jump).</summary>
    private void JumpLater(DocHighlight h) =>
        Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => JumpToHighlight(h));

    /// <summary>A PDF's note for a page.</summary>
    [RelayCommand]
    private async Task AddPageNote()
    {
        if (SelectedDoc is not { IsPdf: true } doc || NewNoteText.Trim().Length == 0) return;
        int page = Math.Clamp(NewNotePage, 1, doc.PageCount > 0 ? doc.PageCount : 9999);
        var h = new DocHighlight { DocId = doc.Id, Page = page, Note = NewNoteText.Trim(), Color = "amber" };
        await _store.AddAsync(h);
        NewNoteText = "";
        if (!ReferenceEquals(SelectedDoc, doc)) return;
        Insert(h);
    }

    /// <summary>A note typed beside a highlight: saved a moment later (its own column only).</summary>
    private void OnHighlightEdited(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not DocHighlight h || e.PropertyName != nameof(DocHighlight.Note)) return;
        _notesToSave.Add(h);
        if (_noteTimer == null)
        {
            _noteTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
            _noteTimer.Tick += async (_, _) => { _noteTimer.Stop(); await SaveNotesAsync(); };
        }
        _noteTimer.Stop();
        _noteTimer.Start();
    }

    public async Task SaveNotesAsync()
    {
        _noteTimer?.Stop();
        foreach (var h in _notesToSave.ToList())
        {
            _notesToSave.Remove(h);
            h.UpdatedAt = DateTime.Now;
            await _store.SaveColumnsAsync(h, [nameof(DocHighlight.Note), nameof(Entity.UpdatedAt)]);
        }
    }

    /// <summary>All of a document's highlights (and their notes) as a note in Notes.</summary>
    [RelayCommand]
    private async Task ExportHighlights()
    {
        if (SelectedDoc is not { } doc || Highlights.Count == 0) return;
        await SaveNotesAsync();
        var flow = new FlowDocument();
        flow.Blocks.Add(new Paragraph(new Run(doc.IsPdf ? "Notes on " + doc.Title : "From " + doc.Title)) { FontWeight = FontWeights.SemiBold });
        foreach (var h in Highlights)
        {
            if (h.IsPageNote) flow.Blocks.Add(new Paragraph(new Run($"Page {h.Page}: {h.Note.Trim()}")));
            else
            {
                flow.Blocks.Add(new Paragraph(new Italic(new Run("“" + h.Quote.Trim() + "”"))));
                if (h.HasNote) flow.Blocks.Add(new Paragraph(new Run(h.Note.Trim())));
            }
        }
        var (content, plain) = RichTextEditor.SerializeDocument(flow);
        var note = new Note { Type = NoteType.Text, Title = $"Highlights — {doc.Title}", Content = content, PlainText = plain };
        await _store.AddAsync(note);
        LastHighlightsNoteId = note.Id;
        var id = note.Id;
        _toasts.Show($"{Highlights.Count} highlight{(Highlights.Count == 1 ? "" : "s")} copied into a note", ToastKind.Success, "Open", () => _nav.NavigateTo("Notes", id), 6000);
    }

    /// <summary>A PDF saved as a file again (it's kept encrypted inside Satchel).</summary>
    [RelayCommand]
    private async Task SavePdf()
    {
        if (SelectedDoc is not { IsPdf: true } doc || PdfBytes is not { } pdf) return;
        var name = string.Concat((string.IsNullOrWhiteSpace(doc.FileName) ? doc.Title + ".pdf" : doc.FileName)
            .Select(c => System.IO.Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "PDF|*.pdf", FileName = name, Title = "Save the PDF" };
        if (dialog.ShowDialog() != true) return;
        await System.IO.File.WriteAllBytesAsync(dialog.FileName, pdf);
        _toasts.Show("Saved (not encrypted)", ToastKind.Success, "Open", () => Behaviors.UiCommands.OpenFile(dialog.FileName), 5000);
    }

    /// <summary>Draw the document again (after its text was changed from outside — tests).</summary>
    public void RequestRender() => RenderRequested?.Invoke();

    /// <summary>The note the last export made (tests).</summary>
    public int? LastHighlightsNoteId { get; private set; }
}
