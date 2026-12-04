using System.Windows;
using System.Windows.Documents;
using CommunityToolkit.Mvvm.Input;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>
/// 1.4.3: several notes at once — Ctrl+click or drag a box around them (Ctrl+A for all) to move, colour or delete them
/// together; a board (or the selected notes) can become a checklist in Notes; and checklist notes on the board.
/// </summary>
public sealed partial class BoardViewModel
{
    public List<StickyNote> SelectedStickies => Stickies.Where(s => s.IsSelected).ToList();
    public int SelectionCount => Stickies.Count(s => s.IsSelected);
    public bool HasSelection => Stickies.Any(s => s.IsSelected);
    public string SelectionText => SelectionCount == 1 ? "1 note selected" : $"{SelectionCount} notes selected";
    /// <summary>Colour only applies to text notes.</summary>
    public bool SelectionHasText => Stickies.Any(s => s.IsSelected && s.IsText);

    /// <summary>The page asks the board view to write what's being typed into the notes (before reading them).</summary>
    public event Action? FlushEditorsRequested;

    private void NotifySelection()
    {
        OnPropertyChanged(nameof(SelectedStickies));
        OnPropertyChanged(nameof(SelectionCount));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(SelectionHasText));
        OnPropertyChanged(nameof(CanAlign));
        OnPropertyChanged(nameof(CanDistribute));
    }

    public void SetSelected(StickyNote sticky, bool selected)
    {
        if (sticky.IsSelected == selected) return;
        sticky.IsSelected = selected;
        NotifySelection();
    }

    public void ToggleSelected(StickyNote sticky) => SetSelected(sticky, !sticky.IsSelected);

    /// <summary>Exactly these notes are selected (plus the ones already selected when <paramref name="add"/>).</summary>
    public void Select(IEnumerable<StickyNote> stickies, bool add = false)
    {
        var wanted = stickies.ToHashSet();
        bool changed = false;
        foreach (var s in Stickies)
        {
            bool on = wanted.Contains(s) || (add && s.IsSelected);
            if (s.IsSelected == on) continue;
            s.IsSelected = on;
            changed = true;
        }
        if (changed) NotifySelection();
    }

    [RelayCommand]
    public void ClearSelection()
    {
        if (!HasSelection) return;
        foreach (var s in Stickies) s.IsSelected = false;
        NotifySelection();
    }

    [RelayCommand]
    public void SelectAll() => Select(Stickies);

    /// <summary>Moves the selected notes together, as far as the board's edges allow (they keep their places to each other).</summary>
    public void MoveSelected(double dx, double dy)
    {
        var group = SelectedStickies;
        if (group.Count == 0) return;
        dx = Math.Clamp(dx, -group.Min(s => s.X), CanvasWidth - group.Max(s => s.X + s.Width));
        dy = Math.Clamp(dy, -group.Min(s => s.Y), CanvasHeight - group.Max(s => s.Y + s.Height));
        if (dx == 0 && dy == 0) return;
        foreach (var s in group)
        {
            s.X += dx;
            s.Y += dy;
        }
    }

    // ----- align and distribute (1.4.5) -----

    public bool CanAlign => SelectionCount >= 2;
    public bool CanDistribute => SelectionCount >= 3;

    /// <summary>
    /// Lines the selected notes up: "left", "center", "right" (their left edges, middles or right edges in a column) or "top",
    /// "middle", "bottom" (in a row). They glide there; one Undo puts them back.
    /// </summary>
    [RelayCommand]
    private void AlignSelected(string? how)
    {
        var group = SelectedStickies;
        if (group.Count < 2 || how == null) return;
        var targets = new Dictionary<StickyNote, (double X, double Y)>();
        double left = group.Min(s => s.X), right = group.Max(s => s.X + s.Width);
        double top = group.Min(s => s.Y), bottom = group.Max(s => s.Y + s.Height);
        // The middle of the group as it is (not of the board).
        double cx = (left + right) / 2, cy = (top + bottom) / 2;
        foreach (var s in group)
            targets[s] = how switch
            {
                "left" => (left, s.Y),
                "center" => (cx - s.Width / 2, s.Y),
                "right" => (right - s.Width, s.Y),
                "top" => (s.X, top),
                "middle" => (s.X, cy - s.Height / 2),
                "bottom" => (s.X, bottom - s.Height),
                _ => (s.X, s.Y)
            };
        GlideTo(targets, how switch { "left" => "Lined up on the left", "center" => "Lined up in the middle", "right" => "Lined up on the right",
            "top" => "Lined up along the top", "middle" => "Lined up across the middle", _ => "Lined up along the bottom" });
    }

    /// <summary>
    /// Spaces the selected notes evenly, side by side ("h") or one under another ("v"): the outer two stay, the gaps between
    /// all of them become the same.
    /// </summary>
    [RelayCommand]
    private void DistributeSelected(string? axis)
    {
        var group = SelectedStickies;
        if (group.Count < 3) return;
        bool horizontal = axis != "v";
        var ordered = horizontal ? group.OrderBy(s => s.X + s.Width / 2).ToList() : group.OrderBy(s => s.Y + s.Height / 2).ToList();
        double start = horizontal ? ordered.Min(s => s.X) : ordered.Min(s => s.Y);
        double end = horizontal ? ordered.Max(s => s.X + s.Width) : ordered.Max(s => s.Y + s.Height);
        double sizes = ordered.Sum(s => horizontal ? s.Width : s.Height);
        // Overlapping notes get a small gap rather than a negative one.
        double gap = Math.Max(16, (end - start - sizes) / (ordered.Count - 1));
        var targets = new Dictionary<StickyNote, (double X, double Y)>();
        double at = start;
        foreach (var s in ordered)
        {
            targets[s] = horizontal ? (at, s.Y) : (s.X, at);
            at += (horizontal ? s.Width : s.Height) + gap;
        }
        GlideTo(targets, horizontal ? "Spaced evenly side by side" : "Spaced evenly one under another");
    }

    private System.Windows.Threading.DispatcherTimer? _glide;

    /// <summary>Moves notes to new places (kept on the board) with a short glide, and offers to undo it.</summary>
    private void GlideTo(Dictionary<StickyNote, (double X, double Y)> targets, string message)
    {
        _glide?.Stop();
        var from = targets.Keys.ToDictionary(s => s, s => (s.X, s.Y));
        var to = targets.ToDictionary(t => t.Key, t => (
            Math.Round(Math.Clamp(t.Value.X, 0, Math.Max(0, CanvasWidth - t.Key.Width))),
            Math.Round(Math.Clamp(t.Value.Y, 0, Math.Max(0, CanvasHeight - t.Key.Height)))));
        if (to.All(t => from[t.Key] == t.Value)) { _toasts.Info("They're already like that"); return; }
        void Place(double f)
        {
            foreach (var (s, (x, y)) in to)
            {
                var (x0, y0) = from[s];
                s.X = x0 + (x - x0) * f;
                s.Y = y0 + (y - y0) * f;
            }
        }
        if (!Anim.Enabled) Place(1);
        else
        {
            var started = DateTime.Now;
            _glide = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
            _glide.Tick += (_, _) =>
            {
                double t = Math.Min(1, (DateTime.Now - started).TotalMilliseconds / 240);
                Place(1 - Math.Pow(1 - t, 3)); // ease out
                if (t >= 1) _glide?.Stop();
            };
            _glide.Start();
        }
        _toasts.Show(message, ToastKind.Success, "Undo", () =>
        {
            _glide?.Stop();
            foreach (var (s, (x, y)) in from) { s.X = x; s.Y = y; }
        }, durationMs: 5000);
    }

    [RelayCommand]
    private void ColorSelected(string? color)
    {
        if (string.IsNullOrEmpty(color)) return;
        foreach (var s in SelectedStickies.Where(s => s.IsText)) s.Color = color;
    }

    /// <summary>Deletes the selected notes (and their strings) — one Undo brings them all back.</summary>
    [RelayCommand]
    private async Task DeleteSelected()
    {
        var doomed = SelectedStickies;
        if (doomed.Count == 0) return;
        if (doomed.Count == 1)
        {
            doomed[0].IsSelected = false;
            NotifySelection();
            await DeleteSticky(doomed[0]);
            return;
        }
        var ids = doomed.Select(s => s.Id).ToHashSet();
        var removedLinks = Links.Where(l => ids.Contains(l.FromId) || ids.Contains(l.ToId)).ToList();
        foreach (var l in removedLinks) Links.Remove(l);
        if (SelectedLink != null && removedLinks.Contains(SelectedLink)) SelectedLink = null;
        foreach (var s in doomed)
        {
            s.PropertyChanged -= OnStickyChanged;
            _dirty.Remove(s);
            s.IsSelected = false;
            Stickies.Remove(s);
        }
        await _store.DeleteRangeAsync(doomed); // their strings go with them (cascade); one entry in Recently deleted
        NotifySelection();
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasVideoCards));
        _toasts.Show($"{doomed.Count} notes removed", ToastKind.Info, "Undo", async () =>
        {
            var newIds = new Dictionary<int, int>();
            foreach (var s in doomed)
            {
                int old = s.Id;
                s.Id = 0;
                await _store.AddAsync(s);
                newIds[old] = s.Id;
                if (SelectedBoard?.Id != s.BoardId) continue;
                s.PropertyChanged += OnStickyChanged;
                Stickies.Add(s);
            }
            foreach (var l in removedLinks)
            {
                l.Id = 0;
                if (newIds.TryGetValue(l.FromId, out var from)) l.FromId = from;
                if (newIds.TryGetValue(l.ToId, out var to)) l.ToId = to;
            }
            await _store.AddRangeAsync(removedLinks);
            foreach (var l in removedLinks.Where(l => l.BoardId == SelectedBoard?.Id)) Links.Add(l);
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(HasVideoCards));
        });
    }

    /// <summary>A note that starts as a checklist (sub-items with Tab; ticking an item ticks the ones under it).</summary>
    [RelayCommand]
    private async Task AddChecklist()
    {
        var doc = new FlowDocument();
        doc.Blocks.Add(RichTextEditor.CheckItem("", false));
        var content = RichTextEditor.SerializeDocument(doc).Content;
        await AddAsync(ViewCenter, StickyKind.Text, s =>
        {
            s.Color = NextColor();
            s.Content = content;
            s.Height = 220;
        });
    }

    /// <summary>
    /// The board — or the notes selected on it — as a checklist or list in Notes: connected notes go under the note
    /// they are connected to, so a mind map becomes an outline. The board itself stays as it is.
    /// </summary>
    [RelayCommand]
    private async Task TurnIntoNote()
    {
        if (SelectedBoard is not { } board) return;
        if (Stickies.Count == 0)
        {
            _toasts.Info("Nothing on this board to turn into a checklist yet");
            return;
        }
        FlushEditorsRequested?.Invoke();
        var notebooks = await _store.ListAsync<Notebook>(q => q.OrderBy(n => n.SortOrder));
        var dialog = new BoardToNoteDialogViewModel(board.Name, Stickies.ToList(), Links.ToList(), SelectedStickies, notebooks);
        if (await _dialogs.ShowAsync(dialog) is not BoardToNoteResult result) return;
        var used = dialog.OnlySelected && dialog.HasSelection ? SelectedStickies : Stickies.ToList();
        var note = await CreateNoteAsync(result, board.IsPrivate || used.Any(s => s.IsPrivate));
        _toasts.Show($"“{note.Title}” is in Notes — {result.Items.Count} items", ToastKind.Success, "Open", () => _nav.NavigateTo("Notes", note.Id), 6000);
    }

    /// <summary>Saves the note made from a board (first in Notes' custom order). Private when anything it came from is private.</summary>
    public async Task<Note> CreateNoteAsync(BoardToNoteResult result, bool isPrivate)
    {
        double first = await _store.RunAsync(db => db.Notes.Select(n => (double?)n.SortOrder).Min() ?? 0);
        var note = new Note
        {
            Type = result.Type,
            Title = result.Title,
            NotebookId = result.NotebookId,
            Content = Note.SerializeItems(result.Items),
            PlainText = string.Join("\n", result.Items.Select(i => i.Text)),
            SortOrder = first - 1,
            IsPrivate = isPrivate
        };
        await _store.AddAsync(note);
        return note;
    }
}
