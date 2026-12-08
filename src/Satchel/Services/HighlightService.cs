using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>2.0.0 Highlights: a highlight, a quote, a video's note or a cheat sheet's marked row, as Highlights and Today show it.</summary>
public sealed partial class HighlightRow : ObservableObject
{
    public required HighlightKind Kind { get; init; }
    /// <summary>The highlight's own id (a cheat sheet's row: its mark's).</summary>
    public required int Id { get; init; }
    /// <summary>Where it's kept: the document, the book, the video, the sheet.</summary>
    public required int ParentId { get; init; }
    public required string Text { get; init; }
    public string Note { get; init; } = "";
    /// <summary>The document's, book's, video's or sheet's name.</summary>
    public string Title { get; init; } = "";
    /// <summary>A book's author, a video's channel.</summary>
    public string Byline { get; init; } = "";
    /// <summary>"p. 42", "page 3" (a PDF's note), "12:34", a cheat sheet's section.</summary>
    public string Where { get; init; } = "";
    public string Color { get; init; } = "amber";
    public DateTime CreatedAt { get; init; }
    /// <summary>A video's note: the second it's at.</summary>
    public double Seconds { get; init; }
    /// <summary>A cheat sheet's row: the row (its two sides make a flashcard); null when it isn't in the sheet any more.</summary>
    public CheatRow? Row { get; init; }
    /// <summary>A cheat sheet's marked row that isn't in its sheet any more (its words were changed).</summary>
    public bool IsGone { get; init; }
    /// <summary>A quote that's a favourite in Reading: starred from the start.</summary>
    public bool StarredAtFirst { get; init; }
    /// <summary>The flashcard made from it is still there.</summary>
    public bool CardThere { get; set; }

    /// <summary>What Highlights keeps about it (null until it's needed).</summary>
    [ObservableProperty] private HighlightMark? _mark;
    /// <summary>When it comes back on Today, said.</summary>
    [ObservableProperty] private string _nextText = "";

    public bool IsStarred => Mark?.IsStarred ?? StarredAtFirst;
    public bool IsResting => Mark?.IsResting == true;
    public bool HasCard => Mark?.CardId != null && CardThere;
    public bool HasNote => Note.Length > 0;
    public string Glyph => HighlightMath.GlyphOf(Kind);
    public string KindName => HighlightMath.KindName(Kind);
    /// <summary>"Dune — Frank Herbert · p. 42", "Sharpening a chisel · 12:34".</summary>
    public string Source => HighlightMath.SourceOf(this);
    /// <summary>The words, shorter on Today.</summary>
    public string Short => HighlightMath.Shorten(Text, 420);
    public string Key => HighlightMath.Key(Kind, Id);

    partial void OnMarkChanged(HighlightMark? value) => Refresh(DateTime.Today);

    /// <summary>Its mark changed (starred, resting, a card, on Today): said again.</summary>
    public void Refresh(DateTime today)
    {
        OnPropertyChanged(nameof(IsStarred));
        OnPropertyChanged(nameof(IsResting));
        OnPropertyChanged(nameof(HasCard));
        NextText = IsGone ? "Not in its sheet any more — its words were changed" : HighlightMath.NextText(Mark, today);
    }
}

/// <summary>
/// 2.0.0 Highlights: when a highlight comes back on Today — like flashcards, further apart each time it's been there (4 days,
/// then 10, 25, 60, 150, a year), nearer for a starred one (3, 6, 12, 25, 50, 100, 180); three a day, the ones waiting longest
/// first with room for one that hasn't been there yet. And the words around it: its source, a flashcard's two sides.
/// </summary>
public static class HighlightMath
{
    /// <summary>How many come back on Today each day.</summary>
    public const int PerDay = 3;
    /// <summary>The deck a highlight's flashcard goes to (made the first time).</summary>
    public const string DeckName = "Highlights";
    /// <summary>The days until it comes back after its first, second… time on Today.</summary>
    public static readonly int[] Steps = [4, 10, 25, 60, 150, 365];
    /// <summary>The same for a starred one.</summary>
    public static readonly int[] StarredSteps = [3, 6, 12, 25, 50, 100, 180];

    public static int Interval(int shown, bool starred)
    {
        var steps = starred ? StarredSteps : Steps;
        return steps[Math.Clamp(shown - 1, 0, steps.Length - 1)];
    }

    /// <summary>On Today that day: once more, and the day it comes back next.</summary>
    public static void Shown(HighlightMark mark, DateTime day)
    {
        mark.Shown++;
        mark.ShownOn = day.Date;
        mark.DueOn = day.Date.AddDays(Interval(mark.Shown, mark.IsStarred));
    }

    /// <summary>Starred or not any more after it was on Today: its next day worked out again from that day.</summary>
    public static void Restar(HighlightMark mark)
    {
        if (mark.ShownOn is { } on && mark.Shown > 0) mark.DueOn = on.Date.AddDays(Interval(mark.Shown, mark.IsStarred));
    }

    /// <summary>
    /// The day's few: those on Today already that day (the same all day), then the ones due back — the longest waiting first, a
    /// starred one before others of its day — with room kept for one that hasn't been on Today yet, then those in an order of
    /// the day's own (a starred one first). Resting ones never; none due and none new: none.
    /// </summary>
    public static List<HighlightRow> Pick(IReadOnlyList<HighlightRow> rows, DateTime day, int perDay = PerDay)
    {
        day = day.Date;
        var live = rows.Where(r => !r.IsResting).ToList();
        var picked = live.Where(r => r.Mark?.ShownOn == day).OrderBy(r => r.Mark!.Id).ToList();
        if (picked.Count >= perDay) return picked;
        var due = live.Where(r => r.Mark is { DueOn: { } d } m && d.Date <= day && m.ShownOn != day)
            .OrderBy(r => r.Mark!.DueOn).ThenByDescending(r => r.IsStarred).ThenBy(r => r.Mark!.Id).ToList();
        var fresh = live.Where(r => r.Mark?.DueOn == null).OrderByDescending(r => r.IsStarred).ThenBy(r => Shuffle(r, day)).ToList();
        int room = perDay - picked.Count;
        int fromDue = Math.Min(due.Count, fresh.Count > 0 ? Math.Max(room - 1, 0) : room);
        picked.AddRange(due.Take(fromDue));
        picked.AddRange(fresh.Take(perDay - picked.Count));
        if (picked.Count < perDay) picked.AddRange(due.Skip(fromDue).Take(perDay - picked.Count));
        return picked;
    }

    /// <summary>A number of the day's own for each highlight (the same all day, another tomorrow).</summary>
    public static uint Shuffle(HighlightRow row, DateTime day)
    {
        unchecked
        {
            uint x = (uint)row.Id * 73856093u ^ (uint)((int)row.Kind + 1) * 19349663u ^ (uint)DateOnly.FromDateTime(day).DayNumber * 83492791u;
            x ^= x >> 16;
            x *= 0x7feb352du;
            x ^= x >> 15;
            x *= 0x846ca68bu;
            x ^= x >> 16;
            return x;
        }
    }

    /// <summary>"New — on Today one of these days", "On Today now — back in 10 days", "Back on Today in 6 days", "Due back on Today"…</summary>
    public static string NextText(HighlightMark? mark, DateTime today)
    {
        today = today.Date;
        if (mark?.IsResting == true) return "Resting — it doesn't come back on Today";
        if (mark?.DueOn is not { } due) return "New — on Today one of these days";
        int days = (due.Date - today).Days;
        if (mark.ShownOn == today) return $"On Today now — back {In(days)}";
        return days <= 0 ? "Due back on Today" : $"Back on Today {In(days)}";
    }

    private static string In(int days) => days <= 1 ? "tomorrow" : $"in {days} days";

    public static string KindName(HighlightKind kind) => kind switch
    {
        HighlightKind.Library => "Library",
        HighlightKind.Reading => "Reading",
        HighlightKind.Video => "Videos",
        _ => "Cheat sheets"
    };

    public static string GlyphOf(HighlightKind kind) => kind switch
    {
        HighlightKind.Library => Glyphs.Library,
        HighlightKind.Reading => Glyphs.Quote,
        HighlightKind.Video => Glyphs.Video,
        _ => Glyphs.CheatSheet
    };

    /// <summary>The tab it's kept in.</summary>
    public static string PageOf(HighlightKind kind) => kind switch
    {
        HighlightKind.Library => "Library",
        HighlightKind.Reading => "Reading",
        HighlightKind.Video => "Videos",
        _ => "Cheats"
    };

    public static string SourceOf(HighlightRow row)
    {
        var title = row.Title.Length > 0 ? row.Title : "Untitled";
        if (row.Byline.Length > 0) title += " — " + row.Byline;
        return row.Where.Length > 0 ? $"{title} · {row.Where}" : title;
    }

    /// <summary>At most so many letters, cut where a word ends.</summary>
    public static string Shorten(string text, int max)
    {
        if (text.Length <= max) return text;
        int cut = text.LastIndexOf(' ', max - 1);
        return text[..(cut > max / 2 ? cut : max)].TrimEnd(' ', ',', ';', ':', '.') + "…";
    }

    public static string Key(HighlightKind kind, int id) => $"{(int)kind}:{id}";

    /// <summary>A cheat sheet's marked row: its sheet and its line.</summary>
    public static string RowKey(int sheetId, string line) => $"{sheetId}\u0001{line}";

    /// <summary>Every word found in its words, its note or where it's from.</summary>
    public static bool Matches(HighlightRow row, IReadOnlyList<string> terms)
    {
        if (terms.Count == 0) return true;
        var all = $"{row.Text} {row.Note} {row.Title} {row.Byline} {row.Where}";
        return terms.All(t => all.Contains(t, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>
    /// A flashcard's two sides: a cheat sheet's row asks what it does and answers with the keys, the command or the term; the
    /// rest show the words and answer with where they're from (and the note).
    /// </summary>
    public static (string Front, string Back) CardSides(HighlightRow row)
    {
        if (row.Row is { IsNote: false } r && r.Left.Trim().Length > 0 && r.RightText.Trim().Length > 0)
            return (r.RightText.Trim(), r.Left.Trim());
        var back = SourceOf(row);
        if (row.HasNote) back += "\n\n" + row.Note;
        return (row.Text, back);
    }

    /// <summary>The parameter that opens it where it's kept: the highlight in its document, the book, the video at that moment, the sheet.</summary>
    public static object OpenParameter(HighlightRow row) => row.Kind switch
    {
        HighlightKind.Library => new ItemRef(row.ParentId, row.Id),
        HighlightKind.Video => new ViewModels.VideoResume(row.ParentId, row.Seconds),
        _ => row.ParentId
    };
}

/// <summary>
/// 2.0.0 Highlights: every highlight and quote read together from the tabs they're kept in (each tab's own privacy and hidden
/// tabs hold), the day's few for Today (saved, so they stay the same all day), stars, rest, flashcards, cheat sheets' marks.
/// </summary>
public sealed class HighlightService(DataStore store)
{
    private readonly SemaphoreSlim _picking = new(1, 1);

    /// <summary>Everything, newest first.</summary>
    public Task<List<HighlightRow>> LoadAsync() => store.RunAsync(db =>
    {
        var today = DateTime.Today;
        var marks = db.HighlightMarks.ToList();
        var byItem = marks.Where(m => m.Kind != HighlightKind.Cheat).GroupBy(m => (m.Kind, m.ItemId)).ToDictionary(g => g.Key, g => g.OrderBy(m => m.Id).First());
        var rows = new List<HighlightRow>();

        var docs = db.LibraryDocs.Select(d => new { d.Id, d.Title }).ToList().ToDictionary(d => d.Id, d => d.Title);
        foreach (var h in db.DocHighlights.ToList())
        {
            if (!docs.TryGetValue(h.DocId, out var title)) continue;
            var quote = h.Quote.Trim();
            var text = quote.Length > 0 ? quote : h.Note.Trim();
            if (text.Length == 0) continue;
            rows.Add(new HighlightRow
            {
                Kind = HighlightKind.Library, Id = h.Id, ParentId = h.DocId, Text = text, Note = quote.Length > 0 ? h.Note.Trim() : "",
                Title = title.Trim(), Where = h.Page > 0 ? $"page {h.Page}" : "", Color = h.Color, CreatedAt = h.CreatedAt,
                Mark = byItem.GetValueOrDefault((HighlightKind.Library, h.Id))
            });
        }

        var books = db.Books.Select(b => new { b.Id, b.Title, b.Author }).ToList().ToDictionary(b => b.Id);
        foreach (var q in db.BookQuotes.ToList())
        {
            if (!books.TryGetValue(q.BookId, out var book) || q.Text.Trim().Length == 0) continue;
            rows.Add(new HighlightRow
            {
                Kind = HighlightKind.Reading, Id = q.Id, ParentId = q.BookId, Text = q.Text.Trim(), Note = q.Note.Trim(), Title = book.Title.Trim(),
                Byline = book.Author.Trim(), Where = q.Page > 0 ? $"p. {q.Page}" : "", Color = "teal", CreatedAt = q.CreatedAt, StarredAtFirst = q.IsFavorite,
                Mark = byItem.GetValueOrDefault((HighlightKind.Reading, q.Id))
            });
        }

        var videos = db.Videos.Select(v => new { v.Id, v.Title, v.Author }).ToList().ToDictionary(v => v.Id);
        foreach (var n in db.VideoNotes.ToList())
        {
            if (!videos.TryGetValue(n.VideoId, out var video) || n.Text.Trim().Length == 0) continue;
            rows.Add(new HighlightRow
            {
                Kind = HighlightKind.Video, Id = n.Id, ParentId = n.VideoId, Text = n.Text.Trim(), Title = video.Title.Trim(), Byline = video.Author.Trim(),
                Where = n.TimeText, Seconds = n.Seconds, Color = "red", CreatedAt = n.CreatedAt, Mark = byItem.GetValueOrDefault((HighlightKind.Video, n.Id))
            });
        }

        var rowMarks = marks.Where(m => m.Kind == HighlightKind.Cheat).ToList();
        if (rowMarks.Count > 0)
        {
            var ids = rowMarks.Select(m => m.ItemId).Distinct().ToList();
            var sheets = db.CheatSheets.Where(s => ids.Contains(s.Id)).Select(s => new { s.Id, s.Title, s.Content, s.Color }).ToList().ToDictionary(s => s.Id);
            var read = new Dictionary<int, List<CheatSection>>();
            foreach (var m in rowMarks)
            {
                if (!sheets.TryGetValue(m.ItemId, out var sheet)) continue;
                if (!read.TryGetValue(sheet.Id, out var sections)) read[sheet.Id] = sections = CheatSheetParser.Parse(sheet.Content);
                var section = sections.FirstOrDefault(s => s.Rows.Any(r => r.Line == m.Row));
                rows.Add(new HighlightRow
                {
                    Kind = HighlightKind.Cheat, Id = m.Id, ParentId = sheet.Id, Text = m.Row, Title = sheet.Title.Trim().Length > 0 ? sheet.Title.Trim() : "Untitled sheet",
                    Where = section?.Title ?? "", Color = sheet.Color, CreatedAt = m.CreatedAt, Row = section?.Rows.First(r => r.Line == m.Row),
                    IsGone = section == null, Mark = m
                });
            }
        }

        var cardIds = rows.Where(r => r.Mark?.CardId != null).Select(r => r.Mark!.CardId!.Value).ToList();
        if (cardIds.Count > 0)
        {
            var there = db.Flashcards.Where(c => cardIds.Contains(c.Id)).Select(c => c.Id).ToHashSet();
            foreach (var r in rows) r.CardThere = r.Mark?.CardId is int id && there.Contains(id);
        }
        foreach (var r in rows) r.Refresh(today);
        return rows.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).ToList();
    });

    /// <summary>
    /// The day's few for Today, picked once a day and saved — the same all day, whichever page asks. Each time one comes back
    /// it's further away next time.
    /// </summary>
    public async Task<List<HighlightRow>> TodayAsync(DateTime day)
    {
        day = day.Date;
        await _picking.WaitAsync();
        try
        {
            var picked = HighlightMath.Pick(await LoadAsync(), day);
            var added = new List<(HighlightRow Row, HighlightMark Mark)>();
            var changed = new List<HighlightMark>();
            foreach (var r in picked)
            {
                if (r.Mark?.ShownOn == day) continue;
                if (r.Mark is { } had)
                {
                    HighlightMath.Shown(had, day);
                    changed.Add(had);
                }
                else
                {
                    var mark = NewMark(r);
                    HighlightMath.Shown(mark, day);
                    added.Add((r, mark));
                }
            }
            if (added.Count > 0) await store.AddRangeAsync(added.Select(a => a.Mark));
            if (changed.Count > 0) await store.UpdateRangeAsync(changed);
            foreach (var (row, mark) in added) row.Mark = mark;
            foreach (var r in picked) r.Refresh(day);
            // in the order they'll have all day (those on Today already come first, by their marks)
            picked.Sort((a, b) => a.Mark!.Id.CompareTo(b.Mark!.Id));
            return picked;
        }
        finally
        {
            _picking.Release();
        }
    }

    private static HighlightMark NewMark(HighlightRow row) => new()
    {
        Kind = row.Kind, ItemId = row.Kind == HighlightKind.Cheat ? row.ParentId : row.Id, IsStarred = row.StarredAtFirst
    };

    /// <summary>
    /// Its mark, changed and saved — made the first time (unless another page made it meanwhile: Today picking the day's few
    /// while this page was open).
    /// </summary>
    private async Task<HighlightMark> MarkOfAsync(HighlightRow row, Action<HighlightMark> change)
    {
        await _picking.WaitAsync();
        try
        {
            var mark = row.Mark;
            if (mark == null && row.Kind != HighlightKind.Cheat)
                mark = (await store.ListAsync<HighlightMark>(q => q.Where(m => m.Kind == row.Kind && m.ItemId == row.Id).OrderBy(m => m.Id))).FirstOrDefault();
            if (mark != null)
            {
                change(mark);
                await store.UpdateAsync(mark);
            }
            else
            {
                mark = NewMark(row);
                change(mark);
                await store.AddAsync(mark);
            }
            if (!ReferenceEquals(row.Mark, mark)) row.Mark = mark;
            row.Refresh(DateTime.Today);
            return mark;
        }
        finally
        {
            _picking.Release();
        }
    }

    /// <summary>The deck a flashcard is in (null: it's gone).</summary>
    public Task<int?> DeckOfCardAsync(int cardId) => store.RunAsync(db => db.Flashcards.Where(c => c.Id == cardId).Select(c => (int?)c.DeckId).FirstOrDefault());

    /// <summary>A good one (it comes back sooner), or not.</summary>
    public Task SetStarredAsync(HighlightRow row, bool starred) => MarkOfAsync(row, m =>
    {
        m.IsStarred = starred;
        HighlightMath.Restar(m);
    });

    /// <summary>"Not again" (it stays here, but doesn't come back on Today) — or back again.</summary>
    public Task SetRestingAsync(HighlightRow row, bool resting) => MarkOfAsync(row, m => m.IsResting = resting);

    /// <summary>A flashcard from it, in the Highlights deck (made the first time).</summary>
    public async Task<(Deck Deck, Flashcard Card)> MakeCardAsync(HighlightRow row)
    {
        var (front, back) = HighlightMath.CardSides(row);
        var made = await store.RunAsync(db =>
        {
            var decks = db.Decks.ToList();
            var deck = decks.FirstOrDefault(d => string.Equals(d.Name.Trim(), HighlightMath.DeckName, StringComparison.CurrentCultureIgnoreCase));
            if (deck == null)
            {
                deck = new Deck
                {
                    Name = HighlightMath.DeckName, Description = "Flashcards made from your highlights and quotes", Color = "amber",
                    SortOrder = decks.Count == 0 ? 0 : decks.Max(d => d.SortOrder) + 1
                };
                db.Decks.Add(deck);
                db.SaveChanges();
            }
            var card = new Flashcard { DeckId = deck.Id, Front = front, Back = back, Tags = "highlight", SortOrder = db.Flashcards.Count(c => c.DeckId == deck.Id) };
            db.Flashcards.Add(card);
            db.SaveChanges();
            return (deck, card);
        });
        row.CardThere = true;
        await MarkOfAsync(row, m => m.CardId = made.card.Id);
        return made;
    }

    // ----- cheat sheets' marked rows -----

    /// <summary>The cheat sheets' marked rows.</summary>
    public Task<List<HighlightMark>> RowMarksAsync() => store.ListAsync<HighlightMark>(q => q.Where(m => m.Kind == HighlightKind.Cheat));

    public async Task<HighlightMark> MarkRowAsync(int sheetId, string line)
    {
        var mark = new HighlightMark { Kind = HighlightKind.Cheat, ItemId = sheetId, Row = line };
        await store.AddAsync(mark);
        return mark;
    }

    /// <summary>Not marked any more (its days on Today, star and card with it — Undo puts it back as it was).</summary>
    public Task UnmarkRowAsync(HighlightMark mark) => store.DeleteForGoodAsync(mark);

    /// <summary>Undo: the mark back as it was.</summary>
    public Task PutBackAsync(HighlightMark mark) => store.AddAsync(mark);
}
