using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>2.0.0 Highlights: the tab a highlight is kept in.</summary>
public enum HighlightKind { Library = 0, Reading = 1, Video = 2, Cheat = 3 }

/// <summary>
/// 2.0.0 Highlights: what the Highlights tab keeps about one highlight of another tab — the day it comes back on Today next
/// (spaced like flashcards: further apart each time, nearer for a starred one), starred, resting (never back), the flashcard
/// made from it. A cheat sheet's row is marked here too: the row is only a line of its sheet's text, so the mark holds the
/// line. Made the first time it's needed (on Today, starred, put to rest, a card made, a row marked).
/// </summary>
public partial class HighlightMark : Entity
{
    [ObservableProperty] private HighlightKind _kind;
    /// <summary>The highlight's own id (the Library's highlight, a book's quote, a video's note); a cheat sheet's row: its sheet's.</summary>
    [ObservableProperty] private int _itemId;
    /// <summary>A cheat sheet's row: the row as one line (<see cref="CheatRow.Line"/>).</summary>
    [ObservableProperty][property: Encrypted] private string _row = "";
    /// <summary>The day it comes back on Today next; null: it hasn't been on Today yet.</summary>
    [ObservableProperty] private DateTime? _dueOn;
    /// <summary>The day it was on Today last.</summary>
    [ObservableProperty] private DateTime? _shownOn;
    /// <summary>How many times it was on Today.</summary>
    [ObservableProperty] private int _shown;
    /// <summary>A good one: it comes back sooner.</summary>
    [ObservableProperty] private bool _isStarred;
    /// <summary>"Not again": it stays in Highlights but doesn't come back on Today.</summary>
    [ObservableProperty] private bool _isResting;
    /// <summary>The flashcard made from it.</summary>
    [ObservableProperty] private int? _cardId;
}
