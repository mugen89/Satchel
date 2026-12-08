#if DEBUG
using System.IO;
using System.Text;
using System.Windows.Documents;
using Microsoft.EntityFrameworkCore;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for Highlights (<c>--debug-v200-only Highlight</c>): the spacing (further apart each time, sooner when
/// starred), the day's three (those on Today already, the ones due — the longest waiting first — with room for a new one;
/// never a resting one), what's said, where each is from, a flashcard's two sides, where each opens; the tab — a cheat
/// sheet's row marked (and Undo; not Satchel's own sheet), every highlight together, each tab's list, a search, starred,
/// put to rest and back, a flashcard (the deck made; Change it; not made twice), opened in Reading, Cheat sheets and the
/// Library (scrolled to the highlight), a private book's quotes left out; Today — the same three all day, starred there,
/// put to rest and back, a card, none on another day, others tomorrow; the look, light and dark, Today's card and the
/// marked row. Made-up books, videos and sheets; no video plays.
/// </summary>
internal static partial class DebugAutomation
{
    private const string HlDoc200 = "Notes on joinery";
    private const string HlBook200 = "The Patient Craft";
    private const string HlBook2200 = "Letters from the Coast";
    private const string HlVideo200 = "Sharpening a chisel, start to finish";
    private const string HlSheet200 = "Workshop keys";
    private static readonly string[] HlTitles200 = [HlDoc200, HlBook200, HlBook2200, HlVideo200, HlSheet200];

    private sealed record HlSeed200(LibraryDoc Doc, DocHighlight Measure, DocHighlight Chisel, Book Book, BookQuote Slow, BookQuote Hands, Video Video,
        VideoNote Angle, CheatSheet Sheet);

    private static async Task HighlightClean200Async()
    {
        var store = Svc<DataStore>();
        foreach (var m in store.Run(db => db.HighlightMarks.IgnoreQueryFilters().ToList())) await store.DeleteForGoodAsync(m);
        foreach (var d in store.Run(db => db.LibraryDocs.AsEnumerable().Where(d => d.Title == HlDoc200).ToList()))
        {
            foreach (var h in store.Run(db => db.DocHighlights.Where(h => h.DocId == d.Id).ToList())) await store.DeleteForGoodAsync(h);
            await store.DeleteForGoodAsync(d);
        }
        foreach (var b in store.Run(db => db.Books.AsEnumerable().Where(b => b.Title == HlBook200 || b.Title == HlBook2200).ToList()))
        {
            foreach (var q in store.Run(db => db.BookQuotes.Where(q => q.BookId == b.Id).ToList())) await store.DeleteForGoodAsync(q);
            await store.DeleteForGoodAsync(b);
        }
        foreach (var v in store.Run(db => db.Videos.AsEnumerable().Where(v => v.Title == HlVideo200).ToList()))
        {
            foreach (var n in store.Run(db => db.VideoNotes.Where(n => n.VideoId == v.Id).ToList())) await store.DeleteForGoodAsync(n);
            await store.DeleteForGoodAsync(v);
        }
        foreach (var s in store.Run(db => db.CheatSheets.AsEnumerable().Where(s => s.Title == HlSheet200).ToList())) await store.DeleteForGoodAsync(s);
        foreach (var deck in store.Run(db => db.Decks.AsEnumerable().Where(d => d.Name == HighlightMath.DeckName).ToList()))
        {
            foreach (var c in store.Run(db => db.Flashcards.Where(c => c.DeckId == deck.Id).ToList())) await store.DeleteForGoodAsync(c);
            await store.DeleteForGoodAsync(deck);
        }
    }

    /// <summary>A long document (one highlight far down), a book with two quotes (one a favourite), a video with a note, a sheet.</summary>
    private static async Task<HlSeed200> HighlightSeed200Async()
    {
        var store = Svc<DataStore>();
        var text = new StringBuilder("# Notes on joinery\n\n");
        for (int i = 1; i <= 140; i++) text.Append($"Paragraph {i}: the grain runs one way, and patience runs the other.\n\n");
        text.Append("Measure twice, cut once — and mark the waste side.\n\n");
        for (int i = 141; i <= 150; i++) text.Append($"Paragraph {i}: a little more about the bench.\n\n");
        text.Append("A sharp chisel is a safe chisel.\n");
        var doc = new LibraryDoc { Title = HlDoc200, Markdown = text.ToString() };
        await store.AddAsync(doc);
        var measure = new DocHighlight { DocId = doc.Id, Quote = "Measure twice, cut once — and mark the waste side.", Color = "green", Note = "The marking gauge matters more than the saw." };
        await store.AddAsync(measure);
        var chisel = new DocHighlight { DocId = doc.Id, Quote = "A sharp chisel is a safe chisel.", Color = "amber" };
        await store.AddAsync(chisel);
        var book = new Book { Title = HlBook200, Author = "Oriel Fenwick" };
        await store.AddAsync(book);
        var slow = new BookQuote { BookId = book.Id, Text = "Slow is smooth, and smooth is fast.", Page = 42, IsFavorite = true };
        await store.AddAsync(slow);
        var hands = new BookQuote { BookId = book.Id, Text = "The work teaches the hands before it teaches the head.", Page = 118, Note = "Chapter 7" };
        await store.AddAsync(hands);
        var video = new Video { YoutubeId = "hl200000001", Title = HlVideo200, Author = "Bench Notes", IsSaved = true };
        await store.AddAsync(video);
        var angle = new VideoNote { VideoId = video.Id, Seconds = 754, Text = "Hold the angle with the guide until it's muscle memory." };
        await store.AddAsync(angle);
        var sheet = new CheatSheet
        {
            Title = HlSheet200, Color = "sky",
            Content = "# Router\nCtrl+R | Start the router\nCtrl+Shift+R | Stop at once\n\n# Notes\n> Clamp the work before you start.\n"
        };
        await store.AddAsync(sheet);
        return new HlSeed200(doc, measure, chisel, book, slow, hands, video, angle, sheet);
    }

    // ===== the spacing and the words =====

    private static void HighlightMath200(StringBuilder log)
    {
        var day = new DateTime(2026, 12, 8);
        Check(log, HighlightMath.Interval(1, false) == 4 && HighlightMath.Interval(2, false) == 10 && HighlightMath.Interval(6, false) == 365 && HighlightMath.Interval(9, false) == 365
                   && HighlightMath.Interval(1, true) == 3 && HighlightMath.Interval(2, true) == 6 && HighlightMath.Interval(9, true) == 180,
            "further apart each time: 4 days, 10 … a year; a starred one sooner: 3, 6 … half a year");
        var mark = new HighlightMark();
        HighlightMath.Shown(mark, day);
        var first = mark.DueOn;
        HighlightMath.Shown(mark, day.AddDays(4));
        Check(log, first == day.AddDays(4) && mark.Shown == 2 && mark.ShownOn == day.AddDays(4) && mark.DueOn == day.AddDays(14), "on Today: back in 4 days, then 10 after that");
        mark.IsStarred = true;
        HighlightMath.Restar(mark);
        var starred = mark.DueOn;
        mark.IsStarred = false;
        HighlightMath.Restar(mark);
        Check(log, starred == day.AddDays(10) && mark.DueOn == day.AddDays(14), "starred afterwards: 6 days from its last time, not 10; not any more: 10 again");

        HighlightRow Row(int id, HighlightMark? m = null) => new() { Kind = HighlightKind.Reading, Id = id, ParentId = 1, Text = $"Words {id}", Mark = m };
        HighlightMark Due(int id, DateTime due, bool star = false) => new() { Id = id, DueOn = due, ShownOn = due.AddDays(-4), Shown = 1, IsStarred = star };

        var fresh = Enumerable.Range(1, 6).Select(i => Row(i)).ToList();
        var a = HighlightMath.Pick(fresh, day).Select(r => r.Id).ToList();
        var b = HighlightMath.Pick(fresh, day).Select(r => r.Id).ToList();
        Check(log, a.Count == 3 && a.SequenceEqual(b) && a.Distinct().Count() == 3, $"six new ones: three, the same all day ({string.Join(", ", a)})");

        var rows = new List<HighlightRow>
        {
            Row(1, Due(1, day.AddDays(-5))), Row(2, Due(2, day.AddDays(-1))), Row(3, Due(3, day.AddDays(-1), star: true)), Row(4, Due(4, day.AddDays(2))),
            Row(5, new HighlightMark { Id = 5, IsResting = true }), Row(6), Row(7)
        };
        var picked = HighlightMath.Pick(rows, day).Select(r => r.Id).ToList();
        Check(log, picked.Count == 3 && picked[0] == 1 && picked[1] == 3 && picked[2] is 6 or 7,
            $"due ones first — the longest waiting, a starred one before the others of its day — and room for a new one: {string.Join(", ", picked)}");
        var dueOnly = HighlightMath.Pick(rows.Where(r => r.Id <= 5).ToList(), day).Select(r => r.Id).ToList();
        Check(log, dueOnly.SequenceEqual([1, 3, 2]), $"none new: the due ones ({string.Join(", ", dueOnly)}) — not one due later, never a resting one");
        var shownToday = new List<HighlightRow>
        {
            Row(11, new HighlightMark { Id = 11, ShownOn = day, DueOn = day.AddDays(4), Shown = 1 }),
            Row(12, new HighlightMark { Id = 12, ShownOn = day, DueOn = day.AddDays(4), Shown = 1 }),
            Row(13, new HighlightMark { Id = 13, ShownOn = day, DueOn = day.AddDays(4), Shown = 1 }),
            Row(14, Due(14, day.AddDays(-3))), Row(15)
        };
        Check(log, HighlightMath.Pick(shownToday, day).Select(r => r.Id).SequenceEqual([11, 12, 13]), "three on Today already that day: the same three, nothing more");
        Check(log, HighlightMath.Pick([Row(21, Due(21, day.AddDays(1)))], day).Count == 0, "none due and none new: none");

        Check(log, HighlightMath.NextText(null, day) == "New — on Today one of these days"
                   && HighlightMath.NextText(new HighlightMark { ShownOn = day, DueOn = day.AddDays(4) }, day) == "On Today now — back in 4 days"
                   && HighlightMath.NextText(new HighlightMark { ShownOn = day.AddDays(-3), DueOn = day.AddDays(1) }, day) == "Back on Today tomorrow"
                   && HighlightMath.NextText(new HighlightMark { ShownOn = day.AddDays(-3), DueOn = day.AddDays(7) }, day) == "Back on Today in 7 days"
                   && HighlightMath.NextText(new HighlightMark { ShownOn = day.AddDays(-9), DueOn = day.AddDays(-1) }, day) == "Due back on Today"
                   && HighlightMath.NextText(new HighlightMark { IsResting = true, DueOn = day }, day) == "Resting — it doesn't come back on Today",
            "said: new, on Today now, back tomorrow, in 7 days, due, resting");
        var longText = string.Join(" ", Enumerable.Repeat("patience", 80));
        var cut = HighlightMath.Shorten(longText, 420);
        Check(log, cut.EndsWith("patience…", StringComparison.Ordinal) && cut.Length <= 421 && HighlightMath.Shorten("Short words.", 420) == "Short words.",
            $"a long one shortened where a word ends ({cut.Length} letters)");

        var quote = new HighlightRow { Kind = HighlightKind.Reading, Id = 1, ParentId = 2, Text = "Slow is smooth.", Note = "Chapter 7", Title = HlBook200, Byline = "Oriel Fenwick", Where = "p. 42" };
        var video = new HighlightRow { Kind = HighlightKind.Video, Id = 3, ParentId = 4, Text = "Hold the angle.", Title = HlVideo200, Byline = "Bench Notes", Where = "12:34", Seconds = 754 };
        var keys = CheatSheetParser.ParseRow("Ctrl+Shift+R | Stop at once");
        var cheat = new HighlightRow { Kind = HighlightKind.Cheat, Id = 5, ParentId = 6, Text = keys.Line, Title = HlSheet200, Where = "Router", Row = keys };
        var (qf, qb) = HighlightMath.CardSides(quote);
        var (cf, cb) = HighlightMath.CardSides(cheat);
        Check(log, quote.Source == "The Patient Craft — Oriel Fenwick · p. 42" && video.Source == "Sharpening a chisel, start to finish — Bench Notes · 12:34"
                   && cheat.Source == "Workshop keys · Router", $"where each is from: {quote.Source} / {video.Source} / {cheat.Source}");
        Check(log, qf == "Slow is smooth." && qb == "The Patient Craft — Oriel Fenwick · p. 42\n\nChapter 7" && cf == "Stop at once" && cb == "Ctrl+Shift+R",
            $"a flashcard: the words, then where they're from (and the note); a cheat sheet's row: what it does, then the keys ({cf} → {cb})");
        Check(log, HighlightMath.OpenParameter(video) is VideoResume { VideoId: 4, Start: 754.0 } && HighlightMath.OpenParameter(quote) is 2
                   && HighlightMath.OpenParameter(new HighlightRow { Kind = HighlightKind.Library, Id = 7, ParentId = 8, Text = "x" }) is ItemRef { ParentId: 8, Id: 7 }
                   && HighlightMath.OpenParameter(cheat) is 6,
            "opened where it's kept: the highlight in its document, the book, the video at its moment, the sheet");
        Check(log, HighlightMath.Matches(quote, ["oriel", "SMOOTH"]) && HighlightMath.Matches(quote, ["chapter"]) && !HighlightMath.Matches(quote, ["chisel"]),
            "found by its words, its note, where it's from — not by what isn't there");
    }

    // ===== the tab =====

    private static async Task HighlightTab200Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        var settings = Svc<SettingsService>().Current;
        string Said() => string.Join(" | ", toasts.Toasts.Select(t => t.Message));
        var layout = settings.ReaderLayout;
        var showPrivate = PrivacyState.ShowPrivate;
        await SplitReset200(vm);
        await HighlightClean200Async();
        var s = await HighlightSeed200Async();
        try
        {
            // ----- a cheat sheet's row, marked -----
            var cheats = await PageAsync<CheatSheetsViewModel>(vm, "Cheats", s.Sheet.Id);
            await Until(() => cheats.Selected?.Id == s.Sheet.Id && cheats.RowMarks != null && cheats.Sections.Count > 0, 50);
            var router = cheats.Sections.FirstOrDefault(x => x.Title == "Router");
            var stop = router?.Rows.FirstOrDefault(r => r.Left == "Ctrl+Shift+R");
            var go = router?.Rows.FirstOrDefault(r => r.Left == "Ctrl+R");
            if (router == null || stop == null || go == null)
            {
                Check(log, false, "the sheet's rows: " + string.Join(", ", cheats.Sections.Select(x => x.Title)));
                return;
            }
            toasts.Toasts.Clear();
            await cheats.MarkRowCommand.ExecuteAsync(new CheatRowAt(router, stop));
            var stopKey = HighlightMath.RowKey(s.Sheet.Id, stop.Line);
            CheatBoard? Board() => FindVisuals<CheatBoard>(window).FirstOrDefault(x => x.IsVisible);
            await Until(() => Board()?.Marks?.Contains(stopKey) == true, 30);
            Check(log, cheats.RowMarks?.Contains(stopKey) == true && Board()?.Marks?.Contains(stopKey) == true
                       && Said().Contains("Marked — it's in Highlights", StringComparison.Ordinal)
                       && store.Run(db => db.HighlightMarks.Count(m => m.Kind == HighlightKind.Cheat && m.ItemId == s.Sheet.Id)) == 1,
                $"a row marked (its menu): kept, and marked on the sheet — said: {Said()}");
            await cheats.MarkRowCommand.ExecuteAsync(new CheatRowAt(router, go));
            toasts.Toasts.LastOrDefault()?.ActCommand.Execute(null);
            var goKey = HighlightMath.RowKey(s.Sheet.Id, go.Line);
            await Until(() => cheats.RowMarks?.Contains(goKey) == false && store.Run(db => db.HighlightMarks.Count(m => m.Kind == HighlightKind.Cheat)) == 1, 40);
            Check(log, cheats.RowMarks?.Contains(goKey) == false && cheats.RowMarks?.Contains(stopKey) == true
                       && store.Run(db => db.HighlightMarks.Count(m => m.Kind == HighlightKind.Cheat)) == 1, "another one marked, then Undo: not marked");
            int before = store.Run(db => db.HighlightMarks.Count());
            var own = CheatSectionView.Of("satchel", CheatSheetParser.Parse("# Keys\nCtrl+K | Search"), cheats.SatchelSheet);
            await cheats.MarkRowCommand.ExecuteAsync(new CheatRowAt(own[0], own[0].Rows[0]));
            Check(log, store.Run(db => db.HighlightMarks.Count()) == before, "a row of Satchel's own sheet: can't be marked");

            // ----- every highlight together -----
            var page = await PageAsync<HighlightsViewModel>(vm, "Highlights", "all");
            List<HighlightRow> Mine() => page.Rows.Where(r => HlTitles200.Contains(r.Title)).ToList();
            await Until(() => Mine().Count == 6, 50);
            var mine = Mine();
            Check(log, mine.Count == 6 && mine.Count(r => r.Kind == HighlightKind.Library) == 2 && mine.Count(r => r.Kind == HighlightKind.Reading) == 2
                       && mine.Count(r => r.Kind == HighlightKind.Video) == 1 && mine.Count(r => r.Kind == HighlightKind.Cheat) == 1 && mine[0].Kind == HighlightKind.Cheat,
                $"all together: the Library's two, Reading's two, a video's note, the marked row (the newest, first) — {page.Caption}");
            var measure = mine.First(r => r.Kind == HighlightKind.Library && r.Id == s.Measure.Id);
            var slow = mine.First(r => r.Kind == HighlightKind.Reading && r.Id == s.Slow.Id);
            var angle = mine.First(r => r.Kind == HighlightKind.Video);
            var row = mine.First(r => r.Kind == HighlightKind.Cheat);
            Check(log, measure is { Note: "The marking gauge matters more than the saw.", Color: "green", HasNote: true } && measure.Source == HlDoc200
                       && slow is { IsStarred: true, Where: "p. 42" } && slow.Source == "The Patient Craft — Oriel Fenwick · p. 42"
                       && angle.Source == "Sharpening a chisel, start to finish — Bench Notes · 12:34" && row.Source == "Workshop keys · Router" && row.Row?.Left == "Ctrl+Shift+R",
                $"each with where it's from: {measure.Source} / {slow.Source} (a favourite in Reading: starred) / {angle.Source} / {row.Source}");
            Check(log, HighlightMath.OpenParameter(angle) is VideoResume { Start: 754.0 } resume && resume.VideoId == s.Video.Id,
                "a video's note opens the video at its moment (not played here: no sound in tests)");

            page.SetShowCommand.Execute("Reading");
            Check(log, page.Rows.Count > 0 && page.Rows.All(r => r.Kind == HighlightKind.Reading) && page.Rows.Count == page.ReadingCount && page.ShowTitle == "From Reading",
                $"Reading's only: {page.ReadingCount}");
            page.SetShowCommand.Execute("Cheats");
            Check(log, page.Rows.All(r => r.Kind == HighlightKind.Cheat) && page.Rows.Contains(row), "the cheat sheets' marked rows");
            page.SetShowCommand.Execute("today");
            Check(log, page.Rows.Count == page.TodayCount && page.TodayCount == 3 && page.Rows.All(r => r.Mark?.ShownOn == DateTime.Today),
                $"Today's: the day's three ({string.Join(" / ", page.Rows.Select(r => r.Source))})");
            page.SetShowCommand.Execute("all");

            page.Search = "chisel";
            Check(log, page.Rows.Any(r => r.Kind == HighlightKind.Library && r.Id == s.Chisel.Id) && page.Rows.Any(r => r.Kind == HighlightKind.Video && r.ParentId == s.Video.Id)
                       && !page.Rows.Contains(slow), "found: “chisel” — the highlight, and the video's note (by its title); not the rest");
            Check(log, page.OnEscape() && page.Search == "" && !page.OnEscape(), "Esc: the search cleared; again: nothing to do");

            // ----- starred, put to rest -----
            toasts.Toasts.Clear();
            await page.StarCommand.ExecuteAsync(angle);
            Check(log, angle.IsStarred && store.Run(db => db.HighlightMarks.Count(m => m.Kind == HighlightKind.Video && m.ItemId == s.Angle.Id && m.IsStarred)) == 1
                       && Said().Contains("Starred — it comes back on Today sooner", StringComparison.Ordinal), $"starred: kept — said: {Said()}");
            await page.StarCommand.ExecuteAsync(angle);
            Check(log, !angle.IsStarred && store.Run(db => db.HighlightMarks.Count(m => m.Kind == HighlightKind.Video && m.ItemId == s.Angle.Id)) == 1, "not any more (one mark, not two)");
            toasts.Toasts.Clear();
            await page.RestCommand.ExecuteAsync(measure);
            page.SetShowCommand.Execute("resting");
            Check(log, measure.IsResting && page.Rows.Contains(measure) && page.RestingCount >= 1 && measure.NextText == "Resting — it doesn't come back on Today",
                $"Not again: under Resting — said: {Said()}");
            toasts.Toasts.LastOrDefault()?.ActCommand.Execute(null);
            await Until(() => !measure.IsResting && !page.Rows.Contains(measure), 100);
            Check(log, !measure.IsResting && !page.Rows.Contains(measure), $"Undo: back (resting {measure.IsResting}, under Resting {page.Rows.Contains(measure)})");
            await page.RestCommand.ExecuteAsync(measure);
            await page.WakeCommand.ExecuteAsync(measure);
            Check(log, !measure.IsResting && !store.Run(db => db.HighlightMarks.First(m => m.Kind == HighlightKind.Library && m.ItemId == s.Measure.Id).IsResting),
                "put to rest again, then Bring it back: back");
            page.SetShowCommand.Execute("all");

            // ----- a flashcard -----
            toasts.Toasts.Clear();
            await page.CardCommand.ExecuteAsync(row);
            var deck = store.Run(db => db.Decks.AsEnumerable().FirstOrDefault(d => d.Name == HighlightMath.DeckName));
            var card = deck == null ? null : store.Run(db => db.Flashcards.Where(c => c.DeckId == deck.Id).OrderByDescending(c => c.Id).FirstOrDefault());
            Check(log, card is { Front: "Stop at once", Back: "Ctrl+Shift+R" } && row.HasCard && Said().Contains("A flashcard in Highlights", StringComparison.Ordinal),
                $"a flashcard from the row: “{card?.Front}” → “{card?.Back}”, in the Highlights deck (made) — said: {Said()}");
            toasts.Toasts.LastOrDefault()?.ActCommand.Execute(null);
            await Until(() => vm.Shell!.CurrentPage is FlashcardsViewModel { Editing: { } e } && e.Id == card?.Id, 60);
            Check(log, vm.Shell!.CurrentPage is FlashcardsViewModel { Editing: { } editing, SelectedDeck: { } shown } && editing.Id == card?.Id && shown.Id == deck?.Id,
                "Change it: Flashcards, the card open");
            page = await PageAsync<HighlightsViewModel>(vm, "Highlights", "all");
            await Until(() => Mine().Count == 6, 50);
            var marked = Mine().First(r => r.Kind == HighlightKind.Cheat);
            Check(log, marked.HasCard, "back here: it has its card");
            await page.CardCommand.ExecuteAsync(marked);
            await Until(() => vm.Shell!.CurrentPage is FlashcardsViewModel { Editing: not null }, 60);
            Check(log, vm.Shell!.CurrentPage is FlashcardsViewModel { Editing: { } again } && again.Id == card?.Id && store.Run(db => db.Flashcards.Count(c => c.DeckId == deck!.Id)) == 1,
                "its card again: opened, not made twice");
            page = await PageAsync<HighlightsViewModel>(vm, "Highlights", "all");
            await Until(() => Mine().Count == 6, 50);
            await page.CardCommand.ExecuteAsync(Mine().First(r => r.Kind == HighlightKind.Reading && r.Id == s.Hands.Id));
            var handsCard = store.Run(db => db.Flashcards.Where(c => c.DeckId == deck!.Id).OrderByDescending(c => c.Id).FirstOrDefault());
            Check(log, handsCard?.Front == s.Hands.Text && handsCard?.Back == "The Patient Craft — Oriel Fenwick · p. 118\n\nChapter 7",
                "a quote's card: the words, then the book (and the note)");

            // ----- opened where it's kept -----
            page.OpenCommand.Execute(Mine().First(r => r.Kind == HighlightKind.Reading && r.Id == s.Slow.Id));
            await Until(() => vm.Shell!.CurrentPage is ReadingViewModel { Selected: { } b } && b.Id == s.Book.Id, 60);
            Check(log, vm.Shell!.CurrentPage is ReadingViewModel { Selected: { } book } && book.Id == s.Book.Id, "a quote: its book, in Reading");
            page = await PageAsync<HighlightsViewModel>(vm, "Highlights", "all");
            await Until(() => Mine().Count == 6, 50);
            page.OpenCommand.Execute(Mine().First(r => r.Kind == HighlightKind.Cheat));
            await Until(() => vm.Shell!.CurrentPage is CheatSheetsViewModel { Selected: { } sh } && sh.Id == s.Sheet.Id, 60);
            Check(log, vm.Shell!.CurrentPage is CheatSheetsViewModel { Selected: { } sheet } && sheet.Id == s.Sheet.Id, "a marked row: its sheet");

            settings.ReaderLayout = "scroll";
            page = await PageAsync<HighlightsViewModel>(vm, "Highlights", "all");
            await Until(() => Mine().Count == 6, 50);
            page.OpenCommand.Execute(Mine().First(r => r.Kind == HighlightKind.Library && r.Id == s.Measure.Id));
            LibraryViewModel? lib = null;
            await Until(() => vm.Shell!.CurrentPage is LibraryViewModel l && (lib = l).SelectedDoc?.Id == s.Doc.Id && l.Highlights.Any(h => h.Id == s.Measure.Id), 80);
            double? top = null;
            bool InSight()
            {
                var view = FindVisuals<LibraryView>(window).FirstOrDefault(v => v.IsVisible);
                var reader = FindVisuals<System.Windows.Controls.FlowDocumentScrollViewer>(window).FirstOrDefault(r => r.Name == "Reader" && r.IsVisible);
                var h = lib?.Highlights.FirstOrDefault(x => x.Id == s.Measure.Id);
                if (view == null || reader == null || h == null || view.HighlightStart(h) is not { } at) return false;
                var rect = at.GetCharacterRect(LogicalDirection.Forward);
                top = rect.IsEmpty ? null : rect.Top;
                return top is >= 0 && top < reader.ActualHeight;
            }
            await Until(InSight, 100);
            Check(log, InSight(), $"a highlight: its document, in the Library, scrolled to it (far down the document: {top:0} px from the top of what's shown)");

            // ----- privacy -----
            PrivacyState.ShowPrivate = false;
            await Svc<PrivacyService>().SetAsync(new Book { Id = s.Book.Id }, true, quiet: true);
            page = await PageAsync<HighlightsViewModel>(vm, "Highlights", "all");
            await Until(() => Mine().Count == 4, 50);
            Check(log, Mine().Count == 4 && !Mine().Any(r => r.Kind == HighlightKind.Reading), "a private book: its quotes left out while private things are hidden");
            await Svc<PrivacyService>().SetAsync(new Book { Id = s.Book.Id }, false, quiet: true);
        }
        finally
        {
            settings.ReaderLayout = layout;
            PrivacyState.ShowPrivate = showPrivate;
        }
    }

    // ===== Today =====

    private static async Task HighlightToday200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        var highlights = Svc<HighlightService>();
        var today = DateTime.Today;
        await SplitReset200(vm);
        await HighlightClean200Async();
        var s = await HighlightSeed200Async();
        await highlights.MarkRowAsync(s.Sheet.Id, CheatSheetParser.ParseRow("Ctrl+Shift+R | Stop at once").Line);

        var page = await PageAsync<TodayViewModel>(vm, "Today");
        await Until(() => page.HasHighlightsToday, 60);
        var keys = page.HighlightsToday.Select(r => r.Key).ToList();
        Check(log, page.HighlightsToday.Count == 3 && page.HighlightsToday.All(r => r.Mark?.ShownOn == today && r.NextText.StartsWith("On Today now — back in ", StringComparison.Ordinal)),
            $"Today: three of them — {string.Join(" / ", page.HighlightsToday.Select(r => r.Source))}");
        var again = await highlights.TodayAsync(today);
        Check(log, again.Select(r => r.Key).SequenceEqual(keys), "asked again (Highlights, or Today opened again): the same three");

        var plain = page.HighlightsToday.FirstOrDefault(r => !r.IsStarred);
        if (plain != null)
        {
            await page.StarHighlightCommand.ExecuteAsync(plain);
            var stored = store.Run(db => db.HighlightMarks.First(m => m.Id == plain.Mark!.Id));
            Check(log, stored.IsStarred && stored.DueOn == today.AddDays(3) && plain.NextText == "On Today now — back in 3 days",
                $"starred on Today: back in 3 days, not 4 — {plain.NextText}");
        }
        else Check(log, false, "one not starred on Today");
        toasts.Toasts.Clear();
        var rest = page.HighlightsToday[^1];
        await page.RestHighlightCommand.ExecuteAsync(rest);
        Check(log, page.HighlightsToday.Count == 2 && !page.HighlightsToday.Contains(rest) && rest.IsResting, "Not again: off Today");
        toasts.Toasts.LastOrDefault()?.ActCommand.Execute(null);
        await Until(() => page.HighlightsToday.Contains(rest) && !rest.IsResting, 30);
        Check(log, page.HighlightsToday.Count == 3 && !rest.IsResting, "Undo: back on Today");
        if (plain != null)
        {
            await page.CardHighlightCommand.ExecuteAsync(plain);
            Check(log, plain.HasCard && plain.Mark?.CardId is int cardId && store.Run(db => db.Flashcards.Count(c => c.Id == cardId)) == 1, "a flashcard from Today");
        }

        page.Date = today.AddDays(-1);
        await Until(() => !page.HasHighlightsToday, 40);
        Check(log, !page.HasHighlightsToday, "another day shown: none");
        page.Date = today;
        await Until(() => page.HasHighlightsToday, 40);
        Check(log, page.HighlightsToday.Select(r => r.Key).SequenceEqual(keys), "today again: the same three");
        var tomorrow = await highlights.TodayAsync(today.AddDays(1));
        Check(log, tomorrow.Count > 0 && !tomorrow.Any(r => keys.Contains(r.Key)), $"tomorrow: others ({tomorrow.Count}), not today's three");
    }

    // ===== the look =====

    private static async Task HighlightLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        var store = Svc<DataStore>();
        var highlights = Svc<HighlightService>();
        try
        {
            await SplitReset200(vm);
            await HighlightClean200Async();
            var s = await HighlightSeed200Async();
            var letters = new Book { Title = HlBook2200, Author = "Ines Marlowe" };
            await store.AddAsync(letters);
            await store.AddAsync(new BookQuote { BookId = letters.Id, Text = "The tide keeps no calendar, and yet it is never late.", Page = 9 });
            await store.AddAsync(new BookQuote
            {
                BookId = letters.Id, Text = "We mended the nets by lamplight and talked about nothing, which is to say about everything.", Page = 63,
                Note = "Read this one aloud to Mara."
            });
            await highlights.MarkRowAsync(s.Sheet.Id, CheatSheetParser.ParseRow("Ctrl+Shift+R | Stop at once").Line);
            Svc<ToastService>().Toasts.Clear();

            var page = await PageAsync<HighlightsViewModel>(vm, "Highlights", "all");
            await Until(() => page.Rows.Count(r => HlTitles200.Contains(r.Title)) == 8, 50);
            var slow = page.Rows.FirstOrDefault(r => r.Kind == HighlightKind.Reading && r.Id == s.Slow.Id);
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "highlights.png"));
            Check(log, page.Rows.Count(r => HlTitles200.Contains(r.Title)) == 8 && slow?.IsStarred == true, $"the look: {page.Caption}");

            page.SetShowCommand.Execute("today");
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "highlights-dark.png"));
            Check(log, page.TodayCount == 3 && page.Rows.Count == 3, $"today's, in the dark: {page.ShowTitle}");
            settings.Theme = theme;

            var today = await PageAsync<TodayViewModel>(vm, "Today");
            await Until(() => today.HasHighlightsToday, 60);
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "today-highlights.png"));
            Check(log, today.HighlightsToday.Count == 3, "Today's card: three");

            // (the sheet was made again for this part — another id — and the page had read the one before: wait for the board to
            // draw the mark itself)
            var cheats = await PageAsync<CheatSheetsViewModel>(vm, "Cheats", s.Sheet.Id);
            CheatBoard? Shown() => FindVisuals<CheatBoard>(window).FirstOrDefault(b => b.Name == "Board" && b.IsVisible);
            await Until(() => cheats.Selected?.Id == s.Sheet.Id && cheats.Sections.Count > 0 && cheats.Sections.All(x => x.Owner?.Id == s.Sheet.Id)
                              && Shown()?.MarkedShown == 1, 100);
            await Task.Delay(400);
            Capture(window, Path.Combine(dir, "cheat-marked.png"));
            Check(log, cheats.RowMarks?.Contains(HighlightMath.RowKey(s.Sheet.Id, "Ctrl+Shift+R — Stop at once")) == true && Shown()?.MarkedShown == 1,
                $"the marked row on its sheet (made again: the page reads its sheets again), drawn with its mark ({Shown()?.MarkedShown})");
        }
        finally
        {
            settings.Theme = theme;
        }
    }
}
#endif
