using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>What "Turn into a note" makes.</summary>
public sealed record BoardToNoteResult(string Title, NoteType Type, List<ChecklistItem> Items, int? NotebookId);

/// <summary>A line of the preview.</summary>
public sealed record OutlinePreviewLine(string Text, bool Done, int Indent, bool HasBox);

/// <summary>
/// A board (or the notes selected on it) → a checklist or list note in Notes, nested by the strings between the notes,
/// with a live preview of the outline.
/// </summary>
public sealed partial class BoardToNoteDialogViewModel : DialogViewModel
{
    private readonly IReadOnlyList<StickyNote> _all;
    private readonly IReadOnlyList<StickyNote> _selected;
    private readonly IReadOnlyList<BoardLink> _links;
    private List<ChecklistItem> _items = [];

    public BoardToNoteDialogViewModel(string boardName, IReadOnlyList<StickyNote> all, IReadOnlyList<BoardLink> links,
        IReadOnlyList<StickyNote> selected, IReadOnlyList<Notebook> notebooks)
    {
        _all = all;
        _links = links;
        _selected = selected;
        _title = boardName;
        _onlySelected = selected.Count > 1;
        Notebooks = [new Notebook { Name = "No notebook" }, .. notebooks];
        _notebook = Notebooks[0];
        Rebuild();
    }

    public override double DialogWidth => 720;

    public ObservableCollection<OutlinePreviewLine> Preview { get; } = [];
    public IReadOnlyList<Notebook> Notebooks { get; }
    public bool HasSelection => _selected.Count > 0;
    public string SelectionText => _selected.Count == 1 ? "Only the selected note" : $"Only the {_selected.Count} selected notes";

    [ObservableProperty] private string _title;
    /// <summary>"checklist" or "list".</summary>
    [ObservableProperty] private string _kind = "checklist";
    /// <summary>A note with several lines: "items" (each line an item) or "under" (the first line, the rest under it).</summary>
    [ObservableProperty] private string _lines = "items";
    /// <summary>"rows" or "columns".</summary>
    [ObservableProperty] private string _order = "rows";
    [ObservableProperty] private bool _onlySelected;
    [ObservableProperty] private Notebook _notebook;
    [ObservableProperty] private string _summary = "";

    partial void OnKindChanged(string value) => Rebuild();
    partial void OnLinesChanged(string value) => Rebuild();
    partial void OnOrderChanged(string value) => Rebuild();
    partial void OnOnlySelectedChanged(bool value) => Rebuild();

    /// <summary>The items it makes (also for tests).</summary>
    public IReadOnlyList<ChecklistItem> Items => _items;

    private void Rebuild()
    {
        var stickies = OnlySelected && HasSelection ? _selected : _all;
        _items = BoardOutline.Build(stickies, _links, Lines == "under", Order == "columns");
        bool boxes = Kind == "checklist";
        Preview.Clear();
        foreach (var i in _items) Preview.Add(new OutlinePreviewLine(i.Text, boxes && i.IsChecked, i.Indent, boxes));
        int used = BoardOutline.CountUsable(stickies);
        int nested = _items.Count(i => i.Indent > 0);
        Summary = _items.Count == 0
            ? "Nothing to turn into items: these notes are empty."
            : $"{_items.Count} item{(_items.Count == 1 ? "" : "s")} from {used} note{(used == 1 ? "" : "s")}" + (nested > 0 ? $" · {nested} nested" : "");
        CreateCommand.NotifyCanExecuteChanged();
    }

    private bool CanCreate => _items.Count > 0;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private void Create()
    {
        bool checklist = Kind == "checklist";
        var items = _items.Select(i => new ChecklistItem { Text = i.Text, IsChecked = checklist && i.IsChecked, Indent = i.Indent }).ToList();
        var title = string.IsNullOrWhiteSpace(Title) ? "Board" : Title.Trim();
        Close(new BoardToNoteResult(title, checklist ? NoteType.Checklist : NoteType.List, items, Notebook.Id == 0 ? null : Notebook.Id));
    }
}
