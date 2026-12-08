using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>
/// 2.0.0 Highlights: a cheat sheet's rows marked for Highlights (right-click a row: Mark it for Highlights) — a mark at their
/// left; they come back on Today now and then, like the Library's highlights and Reading's quotes. Satchel's own sheet and a
/// ready-made one not yet yours can't be marked; with Highlights hidden, nothing can.
/// </summary>
public sealed partial class CheatSheetsViewModel
{
    private readonly HighlightService _highlights;
    private List<HighlightMark> _marks = [];

    /// <summary>The marked rows ("sheet id \u0001 line"); null with Highlights hidden: rows can't be marked.</summary>
    [ObservableProperty] private IReadOnlySet<string>? _rowMarks;

    private async Task LoadMarksAsync()
    {
        if (PrivacyState.IsTabHidden("Highlights"))
        {
            _marks = [];
            RowMarks = null;
            return;
        }
        _marks = await _highlights.RowMarksAsync();
        SetMarks();
    }

    private void SetMarks() => RowMarks = _marks.Select(m => HighlightMath.RowKey(m.ItemId, m.Row)).ToHashSet(StringComparer.Ordinal);

    /// <summary>Marked for Highlights — or, marked already, not any more (Undo either way).</summary>
    [RelayCommand]
    private async Task MarkRow(CheatRowAt? at)
    {
        if (at?.Section.Owner is not { Id: > 0 } sheet || RowMarks == null) return;
        var line = at.Row.Line;
        if (_marks.FirstOrDefault(m => m.ItemId == sheet.Id && m.Row == line) is { } had)
        {
            await _highlights.UnmarkRowAsync(had);
            _marks.Remove(had);
            SetMarks();
            _toasts.Show("Not marked any more", ToastKind.Success, "Undo", async () =>
            {
                await _highlights.PutBackAsync(had);
                _marks.Add(had);
                SetMarks();
            });
            return;
        }
        var mark = await _highlights.MarkRowAsync(sheet.Id, line);
        _marks.Add(mark);
        SetMarks();
        _toasts.Show("Marked — it's in Highlights, and comes back on Today now and then", ToastKind.Success, "Undo", async () =>
        {
            await _highlights.UnmarkRowAsync(mark);
            _marks.Remove(mark);
            SetMarks();
        });
    }
}
