using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>Edits a single note with debounced auto-save.</summary>
public sealed partial class NoteEditorViewModel : ObservableObject, IDisposable
{
    private static readonly HashSet<string> SavedProperties =
    [
        nameof(Note.Title), nameof(Note.Content), nameof(Note.PlainText), nameof(Note.Tags), nameof(Note.Color),
        nameof(Note.NotebookId), nameof(Note.IsPinned), nameof(Note.Language), nameof(Note.JournalDate), nameof(Note.Mood), nameof(Note.Type)
    ];

    private readonly DataStore _store;
    private readonly NotesViewModel _owner;
    private readonly DispatcherTimer _timer;
    private bool _dirty;
    private bool _syncing;
    /// <summary>The items changed since they were last written into the note (1.5.0: written when the note is saved, not per key).</summary>
    private bool _itemsDirty;
    /// <summary>Inside <see cref="Batch"/>: list changes wait and are dealt with once at the end.</summary>
    private int _batch;
    private bool _batchChanged;
    private string? _wordsFor;
    private int _words;

    public NoteEditorViewModel(Note note, NotesViewModel owner, DataStore store)
    {
        Note = note;
        _owner = owner;
        _store = store;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _timer.Tick += async (_, _) => await SaveAsync();

        if (note.IsItemList)
        {
            foreach (var item in Note.ParseItems(note.Content)) AddTracked(item, Items.Count);
            // Folded items open folded; the "2/3" counts are there from the start.
            Quietly(() =>
            {
                if (note.Type == NoteType.Checklist) ChecklistTree.UpdateProgress(Items);
                ChecklistTree.UpdateFolding(Items);
            });
        }
        Items.CollectionChanged += OnItemsChanged;
        Note.PropertyChanged += OnNoteChanged;
    }

    public Note Note { get; }
    public NotesViewModel Owner => _owner;
    public ObservableCollection<ChecklistItem> Items { get; } = [];
    public IReadOnlyList<Notebook> NotebookChoices => _owner.NotebookChoices;
    public static IReadOnlyList<string> Languages { get; } =
        ["Plain text", "C#", "JavaScript", "TypeScript", "Python", "PowerShell", "Bash", "SQL", "JSON", "XML", "HTML", "CSS", "Go", "Rust", "Java", "C++", "YAML", "Markdown"];

    public static IReadOnlyList<Choice<int>> Moods { get; } =
    [
        new(1, "😞"), new(2, "😕"), new(3, "😐"), new(4, "🙂"), new(5, "😄")
    ];

    public bool IsText => Note.Type is NoteType.Text or NoteType.Journal;
    public bool IsJournal => Note.Type == NoteType.Journal;
    public bool IsChecklist => Note.Type == NoteType.Checklist;
    public bool IsList => Note.IsItemList;
    public bool IsCode => Note.Type == NoteType.Code;

    [ObservableProperty] private string _newItemText = "";
    /// <summary>The level the next item is added at (Tab / Shift+Tab in the add box): 1 = under the last item.</summary>
    [ObservableProperty] private int _newItemIndent;
    [ObservableProperty] private bool _moveCheckedToBottom = true;
    [ObservableProperty] private bool _isExpanded;

    public Notebook? SelectedNotebook
    {
        get => NotebookChoices.FirstOrDefault(n => n.Id == (Note.NotebookId ?? 0));
        set
        {
            int? id = value == null || value.Id == 0 ? null : value.Id;
            if (Note.NotebookId == id) return;
            Note.NotebookId = id;
            OnPropertyChanged();
            _owner.RefreshCounts();
        }
    }

    public int CheckedCount => Items.Count(i => i.IsChecked);
    public double Progress => Items.Count == 0 ? 0 : (double)CheckedCount / Items.Count;
    public string ProgressText => Items.Count == 0 ? "No items yet" : $"{CheckedCount} of {Items.Count} done";

    public string StatsText
    {
        get
        {
            var edited = $"Edited {Format.Relative(Note.UpdatedAt)}";
            if (Note.IsItemList) return $"{Items.Count} items · {edited}";
            var text = Note.Type == NoteType.Code ? Note.Content : Note.PlainText;
            // the words are counted once per text (this is asked for after every change of the note)
            if (!ReferenceEquals(text, _wordsFor))
            {
                _wordsFor = text;
                _words = string.IsNullOrWhiteSpace(text) ? 0 : Regex.Count(text, @"\S+");
            }
            return $"{_words} words · {edited}";
        }
    }

    public string CreatedText => $"Created {Format.DateAndTime(Note.CreatedAt)}";

    public event Action<ChecklistItem>? FocusItemRequested;
    public event Action? Saved;

    private void OnNoteChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Note.UpdatedAt) || e.PropertyName == nameof(Note.PlainText) || e.PropertyName == nameof(Note.Content))
            OnPropertyChanged(nameof(StatsText));
        if (_syncing || e.PropertyName == null || !SavedProperties.Contains(e.PropertyName)) return;
        Schedule();
    }

    private void Schedule()
    {
        _dirty = true;
        _timer.Stop();
        _timer.Start();
    }

    /// <summary>Raised before saving so the view can push un-debounced edits (rich text) into the note.</summary>
    public event Action? FlushRequested;

    /// <summary>2.0.0: the view puts these lines in at the caret (a text note: text read from a picture).</summary>
    public event Action<IReadOnlyList<string>>? InsertLinesRequested;

    /// <summary>
    /// 2.0.0: lines into the note (text read from a picture) — at the caret in a text note, items at the end of a list, lines
    /// at the end of code. Says where.
    /// </summary>
    public string AddLines(IReadOnlyList<string> lines)
    {
        if (lines.Count == 0) return "";
        if (IsList)
        {
            NewItemIndent = 0;
            NewItemText = string.Join("\n", lines);
            AddItemCommand.Execute(null);
            return lines.Count == 1 ? "an item" : "as items";
        }
        if (IsCode)
        {
            var code = (Note.Content ?? "").TrimEnd('\r', '\n');
            Note.Content = (code.Length > 0 ? code + "\n" : "") + string.Join("\n", lines);
            return "at the end";
        }
        if (InsertLinesRequested != null)
        {
            InsertLinesRequested(lines);
            return "at the caret";
        }
        var (content, plain) = RichTextUtil.Append(Note.Content, lines);
        Note.Content = content;
        Note.PlainText = plain;
        return "at the end";
    }

    public async Task SaveAsync()
    {
        FlushRequested?.Invoke();
        PushItems();
        _timer.Stop();
        if (!_dirty) return;
        _dirty = false;
        Note.UpdatedAt = DateTime.Now;
        try
        {
            await _store.UpdateAsync(Note);
            Saved?.Invoke();
        }
        catch
        {
            _dirty = true; // retry on next change/flush
            throw;
        }
    }

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Note.Title) &&
        (Note.IsItemList ? Items.All(i => string.IsNullOrWhiteSpace(i.Text)) : string.IsNullOrWhiteSpace(Note.Type == NoteType.Code ? Note.Content : Note.PlainText)) &&
        Note.Type != NoteType.Journal;

    // ----- checklist / list -----

    private void AddTracked(ChecklistItem item, int index)
    {
        item.PropertyChanged += OnItemChanged;
        Items.Insert(index, item);
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems != null)
            foreach (ChecklistItem old in e.OldItems)
                if (e.Action == NotifyCollectionChangedAction.Remove) old.PropertyChanged -= OnItemChanged;
        SyncItems();
    }

    private bool _cascading;

    private void OnItemChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_cascading || e.PropertyName is nameof(ChecklistItem.SubProgress) or nameof(ChecklistItem.HasChildren) or nameof(ChecklistItem.IsFolded)) return;
        // Typing in an item changes nothing else on the page: the list is written into the note when it's saved.
        if (e.PropertyName == nameof(ChecklistItem.Text))
        {
            ItemsChanged(structure: false);
            return;
        }
        if (sender is ChecklistItem item && e.PropertyName == nameof(ChecklistItem.IsChecked) && IsChecklist)
        {
            // Sub-levels: everything under the item follows it, and the items above follow their children.
            var root = TopOf(item);
            bool rootWas = ReferenceEquals(root, item) ? !item.IsChecked : root.IsChecked;
            Quietly(() => ChecklistTree.Cascade(Items, item));
            // "Move done to bottom" moves whole top-level items (with everything under them), never single sub-items.
            if (MoveCheckedToBottom && root.IsChecked != rootWas && MoveBlock(root)) return; // the moves sync
        }
        SyncItems();
    }

    /// <summary>Changes item states without each change reacting on its own (one sync afterwards).</summary>
    private void Quietly(Action change)
    {
        _cascading = true;
        try { change(); }
        finally { _cascading = false; }
    }

    private ChecklistItem TopOf(ChecklistItem item)
    {
        int index = Items.IndexOf(item);
        while (index >= 0 && ChecklistTree.ParentIndex(Items, index) is var parent and >= 0) index = parent;
        return index >= 0 ? Items[index] : item;
    }

    /// <summary>
    /// Moves a top-level item and everything under it: below the open items when done, back up among them when not. Only
    /// the item and its sub-items move (1.5.0: before, every item they passed was moved one by one, each time writing the
    /// whole list — ticking an item near the top of a long list took a minute).
    /// </summary>
    private bool MoveBlock(ChecklistItem root)
    {
        int start = Items.IndexOf(root);
        if (start < 0) return false;
        int end = ChecklistTree.SubtreeEnd(Items, start);
        int size = end - start;
        // where the block goes among the others: past the open items when done, after the last open one when not
        var rest = Items.Take(start).Concat(Items.Skip(end)).ToList();
        int at = rest.Count;
        if (!root.IsChecked)
        {
            at = 0;
            for (int k = 0; k < rest.Count; k = ChecklistTree.SubtreeEnd(rest, k))
                if (!rest[k].IsChecked) at = ChecklistTree.SubtreeEnd(rest, k);
        }
        if (at == start) return false;
        Batch(() =>
        {
            // down: each of the block's items in turn goes after the ones it passes; up: each goes to its place above them
            if (at > start) for (int j = 0; j < size; j++) Items.Move(start, at + size - 1);
            else for (int j = 0; j < size; j++) Items.Move(start + j, at + j);
        });
        return true;
    }

    /// <summary>Several changes to the list at once: the counts, the folding and the note are brought up to date once, after them.</summary>
    private void Batch(Action change)
    {
        _batch++;
        try { change(); }
        finally
        {
            if (--_batch == 0 && _batchChanged)
            {
                _batchChanged = false;
                SyncItems();
            }
        }
    }

    /// <summary>The list changed: the "2/3" counts, the folding and the progress now; the note itself when it's saved.</summary>
    private void SyncItems() => ItemsChanged(structure: true);

    private void ItemsChanged(bool structure)
    {
        if (!Note.IsItemList) return;
        if (_batch > 0)
        {
            _batchChanged = true;
            return;
        }
        if (structure)
        {
            if (IsChecklist) ChecklistTree.UpdateProgress(Items);
            Quietly(() => ChecklistTree.UpdateFolding(Items));
            OnPropertyChanged(nameof(CheckedCount));
            OnPropertyChanged(nameof(Progress));
            OnPropertyChanged(nameof(ProgressText));
            OnPropertyChanged(nameof(StatsText));
            OnPropertyChanged(nameof(HasFoldable));
        }
        _itemsDirty = true;
        Schedule();
    }

    /// <summary>
    /// Writes the items into the note (its content and the plain text for search and previews). Done when the note is saved
    /// (700 ms after the last change) or before something reads the note — not on every key: that redrew the note's card in
    /// the list each time.
    /// </summary>
    public void PushItems()
    {
        if (!_itemsDirty || !Note.IsItemList) return;
        _itemsDirty = false;
        _syncing = true;
        try
        {
            Note.Content = Note.SerializeItems(Items);
            Note.PlainText = string.Join("\n", Items.Select(i => i.Text));
        }
        finally { _syncing = false; }
    }

    /// <summary>
    /// Adds what's typed in the add box. Several lines add several items; indents (tabs or spaces) become sub-levels and
    /// "- [ ]", "[x]", "☐", "☑", bullets or numbers in front are understood — paste a checklist from anywhere.
    /// </summary>
    [RelayCommand]
    private void AddItem()
    {
        var text = NewItemText;
        if (string.IsNullOrWhiteSpace(text)) return;
        int level = Math.Clamp(NewItemIndent, 0, MaxNewIndent);
        var items = ChecklistTree.Parse(text, level);
        if (items.Count == 0) return;
        int insertAt = Items.Count;
        // New top-level items go above the done ones when those sink to the bottom.
        if (IsChecklist && MoveCheckedToBottom && level == 0)
            for (int k = 0; k < Items.Count; k = ChecklistTree.SubtreeEnd(Items, k))
                if (Items[k].IsChecked) { insertAt = k; break; }
        int first = insertAt;
        Batch(() =>
        {
            foreach (var item in items) AddTracked(item, insertAt++);
            if (IsChecklist) Quietly(() => ChecklistTree.UpdateParents(Items, first)); // a new open sub-item re-opens a done parent
            _batchChanged = true;
        });
        NewItemText = "";
        NewItemIndent = level;
    }

    /// <summary>The add box can go one level under the last item, at most.</summary>
    public int MaxNewIndent => Math.Min(ChecklistTree.MaxIndent, Items.Count == 0 ? 0 : Items[^1].Indent + 1);

    public void ShiftNewItemIndent(int delta) => NewItemIndent = Math.Clamp(NewItemIndent + delta, 0, MaxNewIndent);

    /// <summary>Enter in an item: a new item under it when it has sub-items (as the first of them), else right after it.</summary>
    public ChecklistItem InsertAfter(ChecklistItem item)
    {
        var index = Items.IndexOf(item);
        bool hasChildren = ChecklistTree.HasChildren(Items, index);
        // A folded item: the new one goes after everything folded under it, at its level (it would be out of sight otherwise).
        bool folded = hasChildren && item.IsCollapsed;
        var created = new ChecklistItem { Indent = hasChildren && !folded ? item.Indent + 1 : item.Indent };
        Batch(() =>
        {
            AddTracked(created, folded ? ChecklistTree.SubtreeEnd(Items, index) : index + 1);
            if (IsChecklist) Quietly(() => ChecklistTree.UpdateParents(Items, Items.IndexOf(created)));
            _batchChanged = true;
        });
        FocusItemRequested?.Invoke(created);
        return created;
    }

    public void RemoveAndFocusPrevious(ChecklistItem item)
    {
        var index = Items.IndexOf(item);
        if (index < 0) return;
        RemoveKeepingChildren(item);
        if (Items.Count > 0) FocusItemRequested?.Invoke(Items[Math.Max(0, index - 1)]);
    }

    /// <summary>Removes one item; the items under it move up a level instead of landing under the item above.</summary>
    private void RemoveKeepingChildren(ChecklistItem item)
    {
        int index = Items.IndexOf(item);
        if (index < 0) return;
        int end = ChecklistTree.SubtreeEnd(Items, index);
        Batch(() =>
        {
            Quietly(() =>
            {
                for (int k = index + 1; k < end; k++) Items[k].Indent = Math.Max(0, Items[k].Indent - 1);
            });
            Items.RemoveAt(index);
        });
    }

    /// <summary>Tab / Shift+Tab: the item moves a level in or out together with everything under it.</summary>
    public void Indent(ChecklistItem item, int delta)
    {
        int index = Items.IndexOf(item);
        if (index < 0) return;
        int target = item.Indent + delta;
        int max = index == 0 ? 0 : Math.Min(ChecklistTree.MaxIndent, Items[index - 1].Indent + 1);
        if (target < 0 || (delta > 0 && target > max)) return;
        int end = ChecklistTree.SubtreeEnd(Items, index);
        Quietly(() =>
        {
            for (int k = index; k < end; k++) Items[k].Indent = Math.Clamp(Items[k].Indent + delta, 0, ChecklistTree.MaxIndent);
            if (IsChecklist) ChecklistTree.UpdateParents(Items, index);
            // Moved under a folded item: unfold it, so the item stays in sight.
            if (delta > 0 && ChecklistTree.ParentIndex(Items, index) is var parent and >= 0) Items[parent].IsCollapsed = false;
        });
        SyncItems();
    }

    /// <summary>Folds or unfolds the items under an item.</summary>
    [RelayCommand]
    private void ToggleFold(ChecklistItem? item)
    {
        if (item == null || !item.HasChildren) return;
        Quietly(() => item.IsCollapsed = !item.IsCollapsed);
        SyncItems();
    }

    /// <summary>Folds every item with sub-items, or unfolds them all.</summary>
    [RelayCommand]
    private void FoldAll(string? how)
    {
        bool fold = how != "unfold";
        Quietly(() =>
        {
            foreach (var i in Items) i.IsCollapsed = fold && i.HasChildren;
        });
        SyncItems();
    }

    public bool HasFoldable => Items.Any(i => i.HasChildren);

    [RelayCommand]
    private void RemoveItem(ChecklistItem? item)
    {
        if (item != null) RemoveKeepingChildren(item);
    }

    [RelayCommand]
    private void ClearCompleted()
    {
        Batch(() =>
        {
            foreach (var done in Items.Where(i => i.IsChecked).ToList()) Items.Remove(done);
        });
    }

    [RelayCommand]
    private void UncheckAll()
    {
        Quietly(() =>
        {
            foreach (var i in Items) i.IsChecked = false;
        });
        SyncItems();
    }

    /// <summary>A drag in the list: an item with sub-items takes them along (1.4.5).</summary>
    [RelayCommand]
    private void ReorderItems(ReorderEventArgs? args)
    {
        if (args?.Item is ChecklistItem moved && Items.Contains(moved))
        {
            var order = ChecklistTree.MoveWithChildren(Items, moved, args.OldIndex);
            Batch(() => Quietly(() =>
            {
                Reorder.Apply(Items, order);
                if (IsChecklist) ChecklistTree.UpdateAllParents(Items);
            }));
        }
        SyncItems();
    }

    // ----- misc -----

    [RelayCommand]
    private void CopyContent()
    {
        var text = Note.Type switch
        {
            NoteType.Code => Note.Content,
            NoteType.Checklist => ChecklistTree.ToText(Items, checkboxes: true),
            NoteType.List => ChecklistTree.ToText(Items, checkboxes: false),
            _ => Note.PlainText
        };
        SecureClipboard.Copy(text, sensitive: false, "Note copied to clipboard");
    }

    [RelayCommand]
    private void SetMood(int mood) => Note.Mood = Note.Mood == mood ? 0 : mood;

    [RelayCommand]
    private void ToggleExpanded() => IsExpanded = !IsExpanded;

    public void Dispose()
    {
        _timer.Stop();
        Note.PropertyChanged -= OnNoteChanged;
        Items.CollectionChanged -= OnItemsChanged;
        foreach (var i in Items) i.PropertyChanged -= OnItemChanged;
    }
}
