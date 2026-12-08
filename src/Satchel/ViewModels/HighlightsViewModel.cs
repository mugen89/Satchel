using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels;

/// <summary>
/// 2.0.0 Highlights: every highlight and quote in one place — the Library's highlights (and a PDF's page notes), Reading's
/// quotes, the notes on videos' moments and cheat sheets' marked rows — each opened where it's kept. A few come back on Today
/// each day (spaced like flashcards, sooner for a starred one; "Not again" puts one to rest), and any one becomes a flashcard
/// in a click. Lists on the side: today's, all, starred, each tab's, resting; a filter.
/// </summary>
public sealed partial class HighlightsViewModel(INavigator nav, HighlightService highlights, ToastService toasts) : PageViewModel
{
    public override string Title => "Highlights";

    private List<HighlightRow> _all = [];
    private List<HighlightRow> _today = [];

    public ObservableCollection<HighlightRow> Rows { get; } = [];

    /// <summary>"today", "all", "starred", "Library", "Reading", "Videos", "Cheats", "resting".</summary>
    [ObservableProperty] private string _show = "all";
    [ObservableProperty] private string _search = "";

    [ObservableProperty] private int _allCount;
    [ObservableProperty] private int _todayCount;
    [ObservableProperty] private int _starredCount;
    [ObservableProperty] private int _libraryCount;
    [ObservableProperty] private int _readingCount;
    [ObservableProperty] private int _videosCount;
    [ObservableProperty] private int _cheatsCount;
    [ObservableProperty] private int _restingCount;
    [ObservableProperty] private string _caption = "";

    public bool HasAny => _all.Count > 0;
    public bool IsListEmpty => HasAny && Rows.Count == 0;
    /// <summary>Flashcards hidden (a private tab): no cards from here.</summary>
    public bool CanCard => !PrivacyState.IsTabHidden("Flashcards");

    public string ShowTitle => Show switch
    {
        "today" => "Today's",
        "starred" => "Starred",
        "Library" => "From the Library",
        "Reading" => "From Reading",
        "Videos" => "From videos",
        "Cheats" => "From cheat sheets",
        "resting" => "Resting",
        _ => "All highlights"
    };

    public string ShowCaption => Show switch
    {
        "today" => "The few back on Today — each comes back again later, further apart each time (a starred one sooner).",
        "starred" => "The good ones: they come back on Today more often.",
        "resting" => "Put to rest with “Not again”: kept here, not back on Today.",
        "Cheats" => "Rows you marked in your cheat sheets (right-click a row: Mark it for Highlights).",
        "Videos" => "The notes you wrote at a video's moments.",
        _ => "Newest first — each opens where it's kept."
    };

    public string EmptyListText => Search.Trim().Length > 0 ? "None of these match." : Show switch
    {
        "today" => "None due back today — and none new. More come back in a day or two.",
        "starred" => "None starred yet — star a good one and it comes back more often.",
        "resting" => "None resting.",
        _ => "None here yet."
    };

    public override async Task OnNavigatedToAsync(object? parameter)
    {
        if (parameter is "today") Show = "today";
        else if (parameter is string s && s.Length > 0 && s != "new") Show = s;
        await LoadAsync();
    }

    public override bool OnEscape()
    {
        if (Search.Length == 0) return false;
        Search = "";
        return true;
    }

    public async Task LoadAsync()
    {
        _all = await highlights.LoadAsync();
        _today = PrivacyState.IsTabHidden("Highlights") ? [] : await highlights.TodayAsync(DateTime.Today);
        // the day's few are the same rows as the rest
        var byKey = _all.ToDictionary(r => r.Key);
        _today = _today.Select(r => byKey.GetValueOrDefault(r.Key) is { } same ? Adopt(same, r) : r).ToList();
        Fill();
    }

    /// <summary>The row of the whole list gets the mark the day's pick saved.</summary>
    private static HighlightRow Adopt(HighlightRow row, HighlightRow picked)
    {
        if (!ReferenceEquals(row.Mark, picked.Mark)) row.Mark = picked.Mark;
        row.Refresh(DateTime.Today);
        return row;
    }

    partial void OnShowChanged(string value) => Fill();
    partial void OnSearchChanged(string value) => Fill();

    private void Fill()
    {
        var terms = Search.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        IEnumerable<HighlightRow> list = Show switch
        {
            "today" => _today.Where(r => !r.IsResting),
            "starred" => _all.Where(r => r.IsStarred && !r.IsResting),
            "Library" => _all.Where(r => r.Kind == HighlightKind.Library),
            "Reading" => _all.Where(r => r.Kind == HighlightKind.Reading),
            "Videos" => _all.Where(r => r.Kind == HighlightKind.Video),
            "Cheats" => _all.Where(r => r.Kind == HighlightKind.Cheat),
            "resting" => _all.Where(r => r.IsResting),
            _ => _all
        };
        var rows = list.Where(r => HighlightMath.Matches(r, terms)).ToList();
        if (!rows.SequenceEqual(Rows))
        {
            Rows.Clear();
            foreach (var r in rows) Rows.Add(r);
        }
        Count();
        OnPropertyChanged(nameof(ShowTitle));
        OnPropertyChanged(nameof(ShowCaption));
        OnPropertyChanged(nameof(EmptyListText));
        OnPropertyChanged(nameof(HasAny));
        OnPropertyChanged(nameof(IsListEmpty));
        OnPropertyChanged(nameof(CanCard));
    }

    private void Count()
    {
        AllCount = _all.Count;
        TodayCount = _today.Count(r => !r.IsResting);
        StarredCount = _all.Count(r => r.IsStarred && !r.IsResting);
        LibraryCount = _all.Count(r => r.Kind == HighlightKind.Library);
        ReadingCount = _all.Count(r => r.Kind == HighlightKind.Reading);
        VideosCount = _all.Count(r => r.Kind == HighlightKind.Video);
        CheatsCount = _all.Count(r => r.Kind == HighlightKind.Cheat);
        RestingCount = _all.Count(r => r.IsResting);
        int cards = _all.Count(r => r.HasCard);
        Caption = string.Join(" · ", new[]
        {
            AllCount == 1 ? "1 highlight" : $"{AllCount} highlights",
            StarredCount > 0 ? $"{StarredCount} starred" : "",
            cards == 1 ? "1 flashcard" : cards > 1 ? $"{cards} flashcards" : ""
        }.Where(s => s.Length > 0));
    }

    // ----- commands -----

    [RelayCommand] private void SetShow(string? show) => Show = show ?? "all";

    /// <summary>Opened where it's kept: the highlight in its document, the book, the video at that moment, the sheet.</summary>
    [RelayCommand]
    private void Open(HighlightRow? row)
    {
        if (row == null) return;
        nav.NavigateTo(HighlightMath.PageOf(row.Kind), HighlightMath.OpenParameter(row));
    }

    [RelayCommand]
    private async Task Star(HighlightRow? row)
    {
        if (row == null) return;
        await highlights.SetStarredAsync(row, !row.IsStarred);
        toasts.Show(row.IsStarred ? "Starred — it comes back on Today sooner" : "Not starred any more", ToastKind.Success);
        Fill();
    }

    /// <summary>"Not again": it stays here, but doesn't come back on Today (Undo).</summary>
    [RelayCommand]
    private async Task Rest(HighlightRow? row)
    {
        if (row == null || row.IsResting) return;
        await highlights.SetRestingAsync(row, true);
        Fill();
        toasts.Show("It won't come back on Today — it's under Resting", ToastKind.Success, "Undo", async () =>
        {
            await highlights.SetRestingAsync(row, false);
            Fill();
        });
    }

    /// <summary>Back from rest: it comes back on Today again.</summary>
    [RelayCommand]
    private async Task Wake(HighlightRow? row)
    {
        if (row == null || !row.IsResting) return;
        await highlights.SetRestingAsync(row, false);
        Fill();
        toasts.Show("It comes back on Today again", ToastKind.Success);
    }

    /// <summary>A flashcard from it (in the Highlights deck) — or, made already, the card opened.</summary>
    [RelayCommand]
    private async Task Card(HighlightRow? row)
    {
        if (row == null || !CanCard) return;
        if (row.HasCard && row.Mark?.CardId is int had)
        {
            if (await highlights.DeckOfCardAsync(had) is int deckId) nav.NavigateTo("Flashcards", new ItemRef(deckId, had));
            return;
        }
        var (deck, card) = await highlights.MakeCardAsync(row);
        Count();
        toasts.Show($"A flashcard in {deck.Name}", ToastKind.Success, "Change it", () => nav.NavigateTo("Flashcards", new ItemRef(deck.Id, card.Id)));
    }
}
