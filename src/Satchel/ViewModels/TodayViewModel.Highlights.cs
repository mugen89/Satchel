using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>
/// 2.0.0 Highlights: a few highlights and quotes back on Today each day — picked once a day (the same all day), each coming
/// back again further apart, sooner when starred; "Not again" puts one to rest, a click makes a flashcard of it.
/// </summary>
public sealed partial class TodayViewModel
{
    private readonly HighlightService _highlights;

    public ObservableCollection<HighlightRow> HighlightsToday { get; } = [];
    public bool HasHighlightsToday => HighlightsToday.Count > 0;
    /// <summary>Flashcards hidden (a private tab): no cards from here.</summary>
    public bool CanCardHighlight => !PrivacyState.IsTabHidden("Flashcards");

    /// <summary>The day's few — today only (another day shown: none), and not with Highlights hidden.</summary>
    private async Task LoadHighlightsAsync(int version, DateTime date)
    {
        List<HighlightRow> rows = [];
        if (date == DateTime.Today && !PrivacyState.IsTabHidden("Highlights"))
        {
            try
            {
                rows = await _highlights.TodayAsync(date);
            }
            catch (Exception ex)
            {
                App.Log("Today: the day's highlights", ex);
            }
        }
        if (version != _version) return;
        Fill(HighlightsToday, rows);
        OnPropertyChanged(nameof(HasHighlightsToday));
        OnPropertyChanged(nameof(CanCardHighlight));
    }

    /// <summary>Opened where it's kept: the highlight in its document, the book, the video at that moment, the sheet.</summary>
    [RelayCommand]
    private void OpenHighlight(HighlightRow? row)
    {
        if (row != null) _nav.NavigateTo(HighlightMath.PageOf(row.Kind), HighlightMath.OpenParameter(row));
    }

    [RelayCommand]
    private async Task StarHighlight(HighlightRow? row)
    {
        if (row == null) return;
        await _highlights.SetStarredAsync(row, !row.IsStarred);
        _toasts.Show(row.IsStarred ? "Starred — it comes back sooner" : "Not starred any more", ToastKind.Success);
    }

    /// <summary>"Not again": off Today, and it doesn't come back (Undo).</summary>
    [RelayCommand]
    private async Task RestHighlight(HighlightRow? row)
    {
        if (row == null) return;
        await _highlights.SetRestingAsync(row, true);
        int at = HighlightsToday.IndexOf(row);
        HighlightsToday.Remove(row);
        OnPropertyChanged(nameof(HasHighlightsToday));
        _toasts.Show("It won't come back on Today — it's under Resting in Highlights", ToastKind.Success, "Undo", async () =>
        {
            await _highlights.SetRestingAsync(row, false);
            if (!HighlightsToday.Contains(row)) HighlightsToday.Insert(Math.Clamp(at, 0, HighlightsToday.Count), row);
            OnPropertyChanged(nameof(HasHighlightsToday));
        });
    }

    /// <summary>A flashcard from it (in the Highlights deck) — or, made already, the card opened.</summary>
    [RelayCommand]
    private async Task CardHighlight(HighlightRow? row)
    {
        if (row == null || !CanCardHighlight) return;
        if (row.HasCard && row.Mark?.CardId is int had)
        {
            if (await _highlights.DeckOfCardAsync(had) is int deckId) _nav.NavigateTo("Flashcards", new ItemRef(deckId, had));
            return;
        }
        var (deck, card) = await _highlights.MakeCardAsync(row);
        _toasts.Show($"A flashcard in {deck.Name}", ToastKind.Success, "Change it", () => _nav.NavigateTo("Flashcards", new ItemRef(deck.Id, card.Id)));
    }
}
