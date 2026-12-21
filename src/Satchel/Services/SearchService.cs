using System.Globalization;
using System.Text.Json;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>Points at an item inside a parent (a card in a deck, a song in a playlist…). Id 0 = the parent itself.</summary>
public sealed record ItemRef(int ParentId, int Id);

public sealed record SearchResult(string Kind, string Title, string Subtitle, string Glyph, string Page, object? Parameter, string Haystack, string? ColorKey = null)
{
    public int Score { get; init; }
}

/// <summary>
/// Global search. Content is encrypted in the database, so the index is built in memory
/// (decrypted) when the palette opens and filtered as you type.
/// </summary>
public sealed class SearchService
{
    private readonly DataStore _store;
    private readonly SettingsService _settings;

    public SearchService(DataStore store, SettingsService settings)
    {
        _store = store;
        _settings = settings;
    }

    public Task<List<SearchResult>> BuildIndexAsync() => _store.RunAsync(db =>
    {
        var list = new List<SearchResult>();

        foreach (var n in db.Notes.Where(n => !n.IsTrashed).ToList())
            list.Add(new SearchResult("Note", n.DisplayTitle, Snip(n.Type == NoteType.Code ? n.Content : n.PlainText), n.TypeGlyph, "Notes", n.Id,
                $"{n.Title} {n.PlainText} {n.Tags}", n.Color == "default" ? null : n.Color));

        foreach (var t in db.Tasks.ToList())
            list.Add(new SearchResult("Task", t.Title, t.IsDone ? "Completed" : (t.HasDue ? $"Due {t.DueText}" : "Task"), t.IsDone ? Glyphs.CheckboxChecked : Glyphs.Checkbox,
                "Tasks", t.Id, $"{t.Title} {t.Notes} {t.Tags}"));

        foreach (var e in db.Events.ToList())
            list.Add(new SearchResult("Event", e.Title, (e.IsRecurring ? "Repeats · " : "") + (e.IsAllDay ? Format.Date(e.Start) : Format.DateAndTime(e.Start)),
                Glyphs.Calendar, "Calendar", e.Start.Date, $"{e.Title} {e.Location} {e.Description}"));

        var profiles = db.Profiles.ToList();
        var byId = profiles.ToDictionary(p => p.Id);
        foreach (var p in profiles)
            list.Add(new SearchResult("Profile", p.Name, string.IsNullOrWhiteSpace(p.Website) ? p.Category : p.Website, p.Icon, "Vault", p.Id,
                $"{p.Name} {p.Website} {p.Category} {p.Tags} {p.Notes}", p.Color));

        foreach (var a in db.Accounts.ToList())
        {
            byId.TryGetValue(a.ProfileId, out var parent);
            var fields = string.Join(' ', CustomField.Parse(a.Fields).Where(f => !CustomField.IsSecretType(f.Type)).Select(f => $"{f.Label} {f.Value}"));
            list.Add(new SearchResult("Account", $"{parent?.Name} · {a.DisplayName}", a.Subtitle, VaultAccount.KindGlyph(a.Kind), "Vault", a.ProfileId,
                $"{parent?.Name} {a.Label} {a.Username} {a.Email} {a.Url} {a.Tags} {fields}", parent?.Color));
        }

        foreach (var c in db.Contacts.ToList())
            list.Add(new SearchResult("Contact", c.FullName, c.Subtitle, Glyphs.Contact, "Contacts", c.Id,
                $"{c.FullName} {c.Company} {c.Emails} {c.Phones} {c.Tags} {c.Notes}", c.Color));

        var boards = db.Boards.ToList().ToDictionary(b => b.Id, b => b.Name);
        foreach (var s in db.Stickies.ToList())
        {
            var text = s.Kind == StickyKind.Text ? s.Text : s.Caption;
            if (string.IsNullOrWhiteSpace(text)) continue;
            list.Add(new SearchResult(s.Kind == StickyKind.Link ? "Board link" : s.Kind == StickyKind.Image ? "Board image" : "Sticky", Snip(text, 60),
                boards.GetValueOrDefault(s.BoardId, "Board"), s.Kind == StickyKind.Link ? Glyphs.Link : s.Kind == StickyKind.Image ? Glyphs.Picture : Glyphs.Tiles,
                "Board", s.BoardId, text + " " + s.Url + " " + s.Subtitle));
        }

        foreach (var p in db.Projects.ToList())
            list.Add(new SearchResult("Project", p.Name, Snip(p.Description), Glyphs.Projects, "Projects", p.Id, p.Name + " " + p.Description + " " + p.Tags, p.Color));

        foreach (var m in db.Milestones.ToList())
            list.Add(new SearchResult("Milestone", m.Title, m.DueDate.HasValue ? $"Due {Format.Date(m.DueDate.Value)}" : "Milestone", Glyphs.Flag, "Projects", m.ProjectId, m.Title));

        foreach (var d in db.LibraryDocs.ToList())
            list.Add(new SearchResult("Document", d.Title, LibraryDoc.MakeExcerpt(d.Markdown), Glyphs.Document, "Library", d.Id, d.Title + " " + d.Markdown));

        foreach (var b in db.Books.ToList())
            list.Add(new SearchResult("Book", b.Title, string.IsNullOrWhiteSpace(b.Author) ? "Book" : b.Author, Glyphs.Book, "Reading", b.Id, b.Title + " " + b.Author + " " + b.Notes + " " + b.Tags));

        foreach (var q in db.BookQuotes.ToList())
            list.Add(new SearchResult("Quote", Snip(q.Text, 70), $"p. {q.Page}", Glyphs.Quote, "Reading", q.BookId, q.Text + " " + q.Note));

        foreach (var g in db.Games.ToList())
            list.Add(new SearchResult("Game", g.Title, string.IsNullOrWhiteSpace(g.Platform) ? "Game" : g.Platform, Glyphs.Game, "Games", g.Id, g.Title + " " + g.Platform + " " + g.Genre + " " + g.Notes));

        foreach (var sk in db.Sketches.ToList())
            list.Add(new SearchResult("Sketch", sk.Title, "Sketch", Glyphs.Pen, "Sketch", sk.Id, sk.Title + " " + sk.Tags));
        // 1.5.7: sprites (names only — the pixels stay unread)
        foreach (var sp in db.Sprites.Select(s => new { s.Id, s.Name, s.Width, s.Height, s.FrameCount }).ToList())
            list.Add(new SearchResult("Sprite", string.IsNullOrWhiteSpace(sp.Name) ? "Untitled sprite" : sp.Name, $"Pixel studio · {sp.Width} × {sp.Height}",
                Glyphs.Grid, "Pixels", sp.Id, sp.Name + " sprite pixel"));

        // 1.5.10: Software — programs, libraries and scripts (not their icons)
        foreach (var sw in db.SoftwareItems.Select(s => new { s.Id, s.Kind, s.Name, s.Purpose, s.Notes, s.Category, s.Path, s.WingetId, s.DetectName }).ToList())
            list.Add(new SearchResult(SoftwareItem.KindTitle(sw.Kind), string.IsNullOrWhiteSpace(sw.Name) ? "Untitled " + SoftwareItem.KindTitle(sw.Kind).ToLowerInvariant() : sw.Name,
                string.IsNullOrWhiteSpace(sw.Purpose) ? "Software" : "Software · " + sw.Purpose, SoftwareItem.GlyphOf(sw.Kind), "Software", sw.Id,
                $"{sw.Name} {sw.Purpose} {sw.Notes} {sw.Category} {sw.Path} {sw.WingetId} {sw.DetectName} software"));
        // 1.5.11: Software's lists (what a task needs)
        foreach (var sl in db.SoftwareLists.Select(l => new { l.Id, l.Name, l.Notes, l.Icon, l.Color }).ToList())
            list.Add(new SearchResult("Software list", string.IsNullOrWhiteSpace(sl.Name) ? "Untitled list" : sl.Name, "Software · what a task needs", sl.Icon, "Software", "list:" + sl.Id,
                $"{sl.Name} {sl.Notes} software list task setup", sl.Color));

        // Spreadsheets: titles and file names only (the cells stay unread until one is opened).
        foreach (var s in db.Spreadsheets.Select(s => new { s.Id, s.Title, s.FileName, s.SheetCount }).ToList())
            list.Add(new SearchResult("Spreadsheet", s.Title, s.SheetCount == 1 ? "Spreadsheet" : $"Spreadsheet · {s.SheetCount} sheets", Glyphs.Sheet, "Sheets", s.Id, s.Title + " " + s.FileName));

        // (text only: thousands of videos' pictures and descriptions aren't read for this)
        foreach (var v in db.Videos.Select(v => new { v.Id, v.Title, v.Author, v.Notes }).ToList())
            list.Add(new SearchResult("Video", v.Title, v.Author, Glyphs.Video, "Videos", v.Id, v.Title + " " + v.Author + " " + v.Notes));

        foreach (var vn in db.VideoNotes.ToList())
            list.Add(new SearchResult("Video note", Snip(vn.Text, 70), vn.TimeText, Glyphs.Clock, "Videos", vn.VideoId, vn.Text));

        // Newer modules: text columns only, so photos, posters and thumbnails are never loaded for search.
        foreach (var b in db.Bookmarks.Select(b => new { b.Id, b.Title, b.Url, b.Description, b.Folder, b.Tags, b.Notes, b.Color }).ToList())
            list.Add(new SearchResult("Bookmark", string.IsNullOrWhiteSpace(b.Title) ? b.Url : b.Title, Host(b.Url), Glyphs.Bookmark, "Bookmarks", b.Id,
                $"{b.Title} {b.Url} {b.Description} {b.Folder} {b.Tags} {b.Notes}", b.Color));

        foreach (var s in db.Subscriptions.Select(s => new { s.Id, s.Name, s.Category, s.AmountText, s.Currency, s.Notes, s.Kind, s.Color }).ToList())
        {
            decimal.TryParse(s.AmountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount);
            list.Add(new SearchResult(s.Kind == MoneyKind.Bill ? "Bill" : "Subscription", s.Name, Subscription.FormatMoney(amount, s.Currency) + (string.IsNullOrWhiteSpace(s.Category) ? "" : " · " + s.Category),
                Glyphs.Card, "Money", s.Id, $"{s.Name} {s.Category} {s.Notes}", s.Color));
        }

        // The Money ledger (the most recent entries; names are looked up in memory, everything is encrypted).
        var payees = db.MoneyPayees.Select(x => new { x.Id, x.Name }).ToList().ToDictionary(x => x.Id, x => x.Name);
        var ledgerCategories = db.MoneyCategories.Select(x => new { x.Id, x.Name, x.Color }).ToList().ToDictionary(x => x.Id);
        foreach (var e in db.MoneyEntries.OrderByDescending(e => e.Date).Take(5000)
                     .Select(e => new { e.Id, e.Date, e.AmountText, e.Direction, e.Kind, e.CategoryId, e.PayeeId, e.ItemName, e.Note, e.Tags }).ToList())
        {
            var payee = e.PayeeId is int pid && payees.TryGetValue(pid, out var pn) ? pn : "";
            var category = e.CategoryId is int cid && ledgerCategories.TryGetValue(cid, out var c) ? c : null;
            var title = e.ItemName.Length > 0 ? e.ItemName : payee.Length > 0 ? payee : e.Note.Length > 0 ? e.Note : category?.Name ?? "Entry";
            decimal.TryParse(e.AmountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount);
            var sign = e.Kind == EntryKind.Transfer ? "" : e.Direction == EntryDirection.Income ? "+" : "−";
            list.Add(new SearchResult(e.Direction == EntryDirection.Income ? "Income" : e.Kind == EntryKind.Transfer ? "Transfer" : "Expense", title,
                $"{sign}{Amounts.Format(amount, _settings.Current.Currency)} · {Format.Date(e.Date)}{(category != null ? " · " + category.Name : "")}",
                Glyphs.Card, "Money", new ViewModels.MoneyTarget("Entries", e.Id), $"{title} {payee} {e.ItemName} {e.Note} {e.Tags} {category?.Name}", category?.Color));
        }
        foreach (var a in db.MoneyAccounts.Select(a => new { a.Id, a.Name, a.Type, a.Color, a.Note }).ToList())
            list.Add(new SearchResult("Account", a.Name, MoneyAccount.TypeName(a.Type), Glyphs.Bank, "Money", new ViewModels.MoneyTarget("Accounts"), $"{a.Name} {a.Note}", a.Color));
        foreach (var g in db.MoneyGoals.Select(g => new { g.Id, g.Name, g.Note, g.Color }).ToList())
            list.Add(new SearchResult("Goal", g.Name, "Saving for it", Glyphs.Flag, "Money", new ViewModels.MoneyTarget("Goals"), $"{g.Name} {g.Note}", g.Color));
        foreach (var l in db.MoneyLoans.Select(l => new { l.Id, l.Name, l.Lender, l.Note, l.Color }).ToList())
            list.Add(new SearchResult("Loan", l.Name, l.Lender, Glyphs.Bank, "Money", new ViewModels.MoneyTarget("Loans", l.Id), $"{l.Name} {l.Lender} {l.Note}", l.Color));

        foreach (var w in db.WatchItems.Select(w => new { w.Id, w.Title, w.Kind, w.Status, w.Year, w.Network, w.Genres, w.Notes, w.Tags, w.Color }).ToList())
            list.Add(new SearchResult(w.Kind == WatchKind.Show ? "Show" : "Movie", w.Title, (w.Year > 0 ? w.Year + " · " : "") + w.Status, Glyphs.Monitor, "Watching", w.Id,
                $"{w.Title} {w.Network} {w.Genres} {w.Notes} {w.Tags}", w.Color));

        var feedNames = new Dictionary<int, string>();
        foreach (var f in db.Feeds.Select(f => new { f.Id, f.Title, f.Description, f.Url, f.Kind, f.Color }).ToList())
        {
            feedNames[f.Id] = f.Title;
            list.Add(new SearchResult(f.Kind == FeedKind.Podcast ? "Podcast" : "Feed", f.Title, Snip(f.Description), Glyphs.Feed, "Feeds", new ItemRef(f.Id, 0), $"{f.Title} {f.Description} {f.Url}", f.Color));
        }
        foreach (var i in db.FeedItems.OrderByDescending(i => i.PublishedAt).Take(800).Select(i => new { i.Id, i.FeedId, i.Title, i.Summary, i.IsStarred }).ToList())
            list.Add(new SearchResult("Post", i.Title, feedNames.GetValueOrDefault(i.FeedId, "Feed"), i.IsStarred ? Glyphs.StarFilled : Glyphs.Feed, "Feeds", new ItemRef(i.FeedId, i.Id),
                i.Title + " " + Snip(i.Summary, 400)));

        var trackers = db.Trackers.Select(t => new { t.Id, t.Name, t.Description, t.Icon, t.Color }).ToList();
        foreach (var t in trackers)
            list.Add(new SearchResult("Collection", t.Name, string.IsNullOrWhiteSpace(t.Description) ? "Collection" : Snip(t.Description), t.Icon, "Collections", new ItemRef(t.Id, 0), $"{t.Name} {t.Description}", t.Color));
        var trackerNames = trackers.ToDictionary(t => t.Id, t => t.Name);
        foreach (var it in db.TrackerItems.Select(i => new { i.Id, i.TrackerId, i.Title, i.ValuesJson, i.Notes, i.Tags }).ToList())
            list.Add(new SearchResult("Collection item", it.Title, trackerNames.GetValueOrDefault(it.TrackerId, "Collection"), Glyphs.Grid9, "Collections", new ItemRef(it.TrackerId, it.Id),
                $"{it.Title} {it.Notes} {it.Tags} {JsonValues(it.ValuesJson)}"));

        var decks = db.Decks.Select(d => new { d.Id, d.Name, d.Description, d.Color }).ToList();
        foreach (var d in decks)
            list.Add(new SearchResult("Deck", d.Name, string.IsNullOrWhiteSpace(d.Description) ? "Flashcard deck" : Snip(d.Description), Glyphs.Education, "Flashcards", new ItemRef(d.Id, 0), $"{d.Name} {d.Description}", d.Color));
        var deckNames = decks.ToDictionary(d => d.Id, d => d.Name);
        foreach (var c in db.Flashcards.Select(c => new { c.Id, c.DeckId, c.Front, c.Back, c.Tags }).ToList())
            list.Add(new SearchResult("Flashcard", Snip(c.Front, 70), deckNames.GetValueOrDefault(c.DeckId, "Deck") + " · " + Snip(c.Back, 50), Glyphs.Education, "Flashcards", new ItemRef(c.DeckId, c.Id),
                $"{c.Front} {c.Back} {c.Tags}"));

        foreach (var p in db.Photos.Select(p => new { p.Id, p.Caption, p.FileName, p.Tags, p.TakenAt }).ToList())
            list.Add(new SearchResult("Photo", string.IsNullOrWhiteSpace(p.Caption) ? (string.IsNullOrWhiteSpace(p.FileName) ? "Photo" : p.FileName) : Snip(p.Caption, 70), Format.Date(p.TakenAt),
                Glyphs.Photo, "Photos", p.Id, $"{p.Caption} {p.FileName} {p.Tags}"));

        var playlists = db.MusicPlaylists.Select(p => new { p.Id, p.Name, p.Color }).ToList();
        foreach (var p in playlists)
            list.Add(new SearchResult("Playlist", p.Name, "Music", Glyphs.Music, "Music", new ItemRef(p.Id, 0), p.Name, p.Color));
        var playlistNames = playlists.ToDictionary(p => p.Id, p => p.Name);
        // 1.5.15: by the name you gave it, and YouTube's; by its tags
        foreach (var t in db.MusicTracks.Select(t => new { t.Id, t.PlaylistId, t.Title, t.Artist, t.CustomTitle, t.CustomArtist, t.Tags }).ToList())
        {
            var artist = t.CustomArtist.Length > 0 ? t.CustomArtist : t.Artist;
            list.Add(new SearchResult("Song", t.CustomTitle.Length > 0 ? t.CustomTitle : string.IsNullOrWhiteSpace(t.Title) ? "YouTube track" : t.Title,
                (string.IsNullOrWhiteSpace(artist) ? "" : artist + " · ") + playlistNames.GetValueOrDefault(t.PlaylistId, "Music"), Glyphs.Music, "Music", new ItemRef(t.PlaylistId, t.Id),
                $"{t.CustomTitle} {t.Title} {t.CustomArtist} {t.Artist} {t.Tags}"));
        }
        // 2.0.0: audiobooks (Music → Audiobooks), by title and author
        foreach (var b in db.Audiobooks.Select(b => new { b.Id, b.Title, b.Author }).ToList())
            list.Add(new SearchResult("Audiobook", string.IsNullOrWhiteSpace(b.Title) ? "Untitled book" : b.Title.Trim(),
                (string.IsNullOrWhiteSpace(b.Author) ? "" : b.Author.Trim() + " · ") + "Audiobooks", Glyphs.Book, "Music", "book:" + b.Id, $"{b.Title} {b.Author}"));

        foreach (var c in db.Countdowns.Select(c => new { c.Title, c.Emoji, c.Date, c.Color }).ToList())
            list.Add(new SearchResult("Countdown", (c.Emoji + " " + c.Title).Trim(), Format.Date(c.Date), Glyphs.CalendarClock, "Bucket", null, c.Title, c.Color));

        // 1.4.4: mail (the copy on this PC — subjects, senders, snippets), snippets, recipes, cheat sheets, the bucket list, courses.
        var mailAccounts = db.MailAccounts.Select(a => new { a.Id, a.Email, a.Color }).ToList().ToDictionary(a => a.Id);
        foreach (var m in db.MailMessages.Where(m => !m.Labels.Contains(",TRASH,") && !m.Labels.Contains(",SPAM,")).OrderByDescending(m => m.Date).Take(3000)
                     .Select(m => new { m.AccountId, m.RemoteId, m.From, m.Subject, m.Snippet, m.Date }).ToList())
            list.Add(new SearchResult("Mail", string.IsNullOrWhiteSpace(m.Subject) ? "(no subject)" : m.Subject, $"{MailAddress.DisplayName(m.From)} · {Format.MailDate(m.Date)}", Glyphs.Mail, "Mail",
                new MailTarget(m.AccountId, m.RemoteId), $"{m.Subject} {m.From} {m.Snippet}", mailAccounts.TryGetValue(m.AccountId, out var acc) ? acc.Color : null));
        foreach (var s in db.Snippets.Select(s => new { s.Id, s.Title, s.Body, s.Description, s.Tags, s.Kind, s.Language, s.Color }).ToList())
            list.Add(new SearchResult(Snippet.KindTitle(s.Kind) switch { "Prompt" => "Prompt", "Command" => "Command", _ => "Snippet" }, string.IsNullOrWhiteSpace(s.Title) ? Snip(s.Body, 60) : s.Title,
                string.IsNullOrWhiteSpace(s.Description) ? Snip(s.Body, 70) : Snip(s.Description), Snippet.Glyph(s.Kind), "Snippets", s.Id, $"{s.Title} {s.Description} {s.Tags} {s.Language} {Snip(s.Body, 600)}"));
        foreach (var r in db.Recipes.Select(r => new { r.Id, r.Title, r.Course, r.Cuisine, r.Tags, r.Ingredients, r.Color }).ToList())
            list.Add(new SearchResult("Recipe", string.IsNullOrWhiteSpace(r.Title) ? "Untitled recipe" : r.Title, string.Join(" · ", new[] { r.Course, r.Cuisine }.Where(x => !string.IsNullOrWhiteSpace(x))),
                Glyphs.Food, "Recipes", r.Id, $"{r.Title} {r.Course} {r.Cuisine} {r.Tags} {Snip(r.Ingredients, 600)}", r.Color));
        foreach (var c in db.CheatSheets.Select(c => new { c.Id, c.Title, c.Description, c.Content, c.Color }).ToList())
            list.Add(new SearchResult("Cheat sheet", string.IsNullOrWhiteSpace(c.Title) ? "Untitled sheet" : c.Title, Snip(c.Description), Glyphs.CheatSheet, "Cheats", c.Id,
                $"{c.Title} {c.Description} {Snip(c.Content, 30000)}", c.Color));
        foreach (var b in db.BucketItems.Select(b => new { b.Id, b.Title, b.Category, b.Notes, b.Status, b.Emoji, b.Color }).ToList())
            list.Add(new SearchResult("Bucket list", (b.Emoji + " " + b.Title).Trim(), BucketItem.StatusName(b.Status) + (string.IsNullOrWhiteSpace(b.Category) ? "" : " · " + b.Category),
                Glyphs.FlagFilled, "Bucket", b.Id, $"{b.Title} {b.Category} {b.Notes}", b.Color));
        foreach (var c in db.Courses.Select(c => new { c.Id, c.Title, c.Provider, c.Skill, c.Tags, c.Status, c.Color }).ToList())
            list.Add(new SearchResult("Course", string.IsNullOrWhiteSpace(c.Title) ? "Untitled course" : c.Title, Course.StatusName(c.Status) + (string.IsNullOrWhiteSpace(c.Provider) ? "" : " · " + c.Provider),
                Glyphs.Learn, "Learning", c.Id, $"{c.Title} {c.Provider} {c.Skill} {c.Tags}", c.Color));
        // 1.4.5: Health (medicine and visits — readings are numbers, not worth searching) and Skills.
        foreach (var m in db.Medications.Select(m => new { m.Id, m.Name, m.Dose, m.Purpose, m.Note, m.IsActive, m.Color }).ToList())
            list.Add(new SearchResult("Medicine", string.IsNullOrWhiteSpace(m.Name) ? "Medicine" : m.Name, string.Join(" · ", new[] { m.Dose, m.Purpose, m.IsActive ? "" : "stopped" }.Where(x => !string.IsNullOrWhiteSpace(x))),
                Glyphs.Drop, "Health", new HealthTarget("Medication", m.Id), $"{m.Name} {m.Dose} {m.Purpose} {m.Note}", m.Color));
        foreach (var v in db.HealthVisits.ToList())
            list.Add(new SearchResult("Doctor visit", v.DisplayTitle, $"{v.KindText} · {v.WhenText}{(v.WhoText.Length > 0 ? " · " + v.WhoText : "")}", v.Glyph, "Health",
                new HealthTarget("Visits", v.Id), $"{v.Title} {v.KindText} {v.Doctor} {v.Place} {v.Notes} {v.Results}", "rose"));
        foreach (var k in db.Skills.Select(k => new { k.Id, k.Name, k.Description, k.NextStep, k.Emoji, k.Color }).ToList())
            list.Add(new SearchResult("Skill", (k.Emoji + " " + (string.IsNullOrWhiteSpace(k.Name) ? "New skill" : k.Name)).Trim(), Snip(string.IsNullOrWhiteSpace(k.NextStep) ? k.Description : "Next: " + k.NextStep),
                Glyphs.Target, "Skills", k.Id, $"{k.Name} {k.Description} {k.NextStep}", k.Color));
        // 2.0.0: Habits
        foreach (var h in db.Habits.ToList())
            list.Add(new SearchResult("Habit", h.DisplayName, h.IsPaused ? "Paused" : h.ScheduleText, Glyphs.Habit, "Habits", h.Id, $"{h.Name} {h.Notes}", h.Color));
        // 2.0.0: Meters
        foreach (var m in db.UtilityMeters.ToList())
            list.Add(new SearchResult("Meter", m.DisplayName, UtilityMeter.KindName(m.Kind) + (m.Number.Length > 0 ? " · No. " + m.Number : ""), m.Glyph, "Meters", m.Id,
                $"{m.Name} {m.Number} {m.Notes} {UtilityMeter.KindName(m.Kind)}", m.Color));
        // 2.0.0: Licences & keys (never by the key itself)
        foreach (var k in db.LicenseKeys.ToList())
            list.Add(new SearchResult("Key", k.DisplayName, string.Join(" · ", new[] { LicenseKey.KindName(k.Kind), k.Store,
                    k.State == LicenseState.ToRedeem ? "to redeem" : k.State == LicenseState.GivenAway ? "given away" : "" }.Where(s => s.Length > 0)),
                k.Glyph, "Licenses", k.Id, $"{k.Name} {k.Store} {k.Account} {k.Version} {k.From} {k.GivenTo} {k.Notes}", k.Color));
        // 2.0.0: Travel — trips, and their plans, bookings and costs (never by a booking's code)
        var tripNames = new Dictionary<int, string>();
        foreach (var t in db.Trips.ToList())
        {
            tripNames[t.Id] = t.DisplayName;
            list.Add(new SearchResult("Trip", t.DisplayName, TravelMath.WhenText(t) + (t.Name.Trim().Length > 0 && t.Place.Trim().Length > 0 ? " · " + t.Place.Trim() : ""),
                Glyphs.Airplane, "Travel", t.Id, $"{t.Name} {t.Place} {t.With} {t.Notes}", t.Color));
        }
        foreach (var i in db.TripItems.ToList())
        {
            if (!tripNames.TryGetValue(i.TripId, out var tripName)) continue;
            var kind = i.Kind switch { TripItemKind.Plan => "Trip plan", TripItemKind.Cost => "Trip cost", _ => TripItem.KindName(i.Kind) };
            list.Add(new SearchResult(kind, i.DisplayTitle, tripName + (i.Title.Trim().Length > 0 && i.Place.Trim().Length > 0 ? " · " + i.Place.Trim() : ""),
                i.Glyph, "Travel", "item:" + i.Id, $"{i.Title} {i.Place} {i.Notes}"));
        }

        // 1.5.6: Worlds and their pages (the text, not its formatting).
        var worldNames = new Dictionary<int, string>();
        foreach (var w in db.Worlds.Select(w => new { w.Id, w.Name, w.Pitch, w.Genre, w.Color, w.Icon }).ToList())
        {
            var name = string.IsNullOrWhiteSpace(w.Name) ? "Untitled world" : w.Name;
            worldNames[w.Id] = name;
            list.Add(new SearchResult("World", name, Snip(w.Pitch), string.IsNullOrWhiteSpace(w.Icon) ? Glyphs.World : w.Icon, "Worlds", $"world:{w.Id}",
                $"{w.Name} {w.Pitch} {w.Genre}", w.Color));
        }
        foreach (var p in db.WorldPages.Select(p => new { p.Id, p.WorldId, p.Kind, p.Title, p.Summary, p.Text, p.FieldsJson }).ToList())
        {
            var kind = WorldKinds.Of(p.Kind);
            list.Add(new SearchResult(kind.Name, string.IsNullOrWhiteSpace(p.Title) ? "Untitled " + kind.Name.ToLowerInvariant() : p.Title,
                $"{worldNames.GetValueOrDefault(p.WorldId, "A world")}{(string.IsNullOrWhiteSpace(p.Summary) ? "" : " · " + p.Summary)}", kind.Glyph, "Worlds", $"page:{p.Id}",
                $"{p.Title} {p.Summary} {p.FieldsJson} {Snip(p.Text, 600)}", kind.Color));
        }

        // 1.4.2: the File vault (names and notes only — the files' bytes are never read for search), CVs, the portfolio, Gamble.
        foreach (var f in db.VaultFiles.Where(f => f.TrashedAt == null).Select(f => new { f.Id, f.Name, f.FileName, f.Note, f.Tags, f.Folder, f.Kind, f.Size }).ToList())
            list.Add(new SearchResult("File", string.IsNullOrWhiteSpace(f.Name) ? f.FileName : f.Name,
                $"{FileKinds.Singular(f.Kind)} · {Format.Bytes(f.Size)}{(string.IsNullOrWhiteSpace(f.Folder) ? "" : " · " + f.Folder)}", FileKinds.Glyph(f.Kind), "Files", f.Id,
                $"{f.Name} {f.FileName} {f.Note} {f.Tags} {f.Folder}", FileKinds.Color(f.Kind)));
        foreach (var r in db.Resumes.Select(r => new { r.Id, r.Name, r.ContentJson }).ToList())
        {
            var content = CvContent.Parse(r.ContentJson);
            list.Add(new SearchResult("CV", string.IsNullOrWhiteSpace(r.Name) ? "Untitled CV" : r.Name, content.Person.Headline, Glyphs.ContactInfo, "CV", r.Id,
                $"{r.Name} {content.Person.FullName} {content.Person.Headline} {string.Join(' ', content.Sections.SelectMany(s => s.Entries).Select(e => e.Title + " " + e.Org))}"));
        }
        // 2.0.0: Invoicing — invoices by number, client, lines and notes; clients and issuers by name and ids.
        foreach (var i in db.Invoices.Select(i => new { i.Id, i.Kind, i.Number, i.ClientName, i.IssuedOn, i.Currency, i.TotalText, i.ContentJson }).ToList())
        {
            var content = InvoiceContent.Parse(i.ContentJson);
            var kind = InvoiceKinds.Title(i.Kind);
            var total = Amounts.ReadOptional(i.TotalText) is { } t ? " · " + Amounts.Exact(i.Kind == InvoiceKind.CreditNote ? -t : t, i.Currency) : "";
            list.Add(new SearchResult(kind, string.IsNullOrWhiteSpace(i.Number) ? kind + " (no number)" : $"{kind} {i.Number.Trim()}",
                $"{(string.IsNullOrWhiteSpace(i.ClientName) ? "No client" : i.ClientName)} · {Format.Date(i.IssuedOn)}{total}", Glyphs.Invoice, "Invoices", i.Id,
                $"{i.Number} {i.ClientName} {string.Join(' ', content.Lines.Select(l => l.Description))} {Snip(content.Notes, 300)}"));
        }
        foreach (var p in db.InvoiceParties.Select(p => new { p.Id, p.Role, p.Name, p.CompanyId, p.VatId, p.Person, p.Email, p.Color }).ToList())
        {
            bool issuer = p.Role == InvoicePartyRole.Issuer;
            list.Add(new SearchResult(issuer ? "Issuer" : "Client", string.IsNullOrWhiteSpace(p.Name) ? "Unnamed" : p.Name,
                string.Join(" · ", new[] { p.CompanyId, p.Person }.Where(s => !string.IsNullOrWhiteSpace(s))), issuer ? Glyphs.Work : Glyphs.Contact, "Invoices",
                (issuer ? "issuer:" : "client:") + p.Id, $"{p.Name} {p.CompanyId} {p.VatId} {p.Person} {p.Email}", p.Color));
        }
        // 2.0.0: Home & car — things by name, brand, model, serial number and place; vehicles by plate and VIN; jobs by name.
        var homeItems = db.HomeItems.Select(h => new { h.Id, h.Kind, h.Name, h.Place, h.Brand, h.Model, h.Serial, h.Plate, h.Vin, h.BoughtAt, h.Notes, h.IsGone }).ToList();
        var homeNames = new Dictionary<int, string>();
        foreach (var h in homeItems)
        {
            bool vehicle = h.Kind == HomeItemKind.Vehicle;
            var name = string.IsNullOrWhiteSpace(h.Name) ? (vehicle ? "A vehicle" : "A thing") : h.Name.Trim();
            homeNames[h.Id] = name;
            var detail = string.Join(" · ", new[] { vehicle ? h.Plate : h.Place, $"{h.Brand} {h.Model}".Trim(), h.IsGone ? "gone" : "" }.Where(s => !string.IsNullOrWhiteSpace(s)));
            list.Add(new SearchResult(vehicle ? "Vehicle" : "Thing", name, detail, vehicle ? Glyphs.Car : Glyphs.Box, "HomeCar", new HomeTarget("Item", h.Id),
                $"{h.Name} {h.Place} {h.Brand} {h.Model} {h.Serial} {h.Plate} {h.Vin} {h.BoughtAt} {Snip(h.Notes, 300)}"));
        }
        foreach (var j in db.HomeJobs.Select(j => new { j.Id, j.ItemId, j.Kind, j.Title, j.DueOn, j.Notes }).ToList())
        {
            var title = string.IsNullOrWhiteSpace(j.Title) ? HomeMath.KindTitle(j.Kind) : j.Title.Trim();
            var forWhat = homeNames.GetValueOrDefault(j.ItemId, "Home");
            list.Add(new SearchResult("Job", title, forWhat + (j.DueOn is { } due ? " · due " + Format.Date(due) : ""), HomeMath.KindGlyph(j.Kind), "HomeCar",
                new HomeTarget("Job", j.Id), $"{title} {forWhat} {Snip(j.Notes, 200)}"));
        }
        foreach (var p in db.PortfolioItems.Select(p => new { p.Id, p.Title, p.Subtitle, p.Client, p.Category, p.Skills, p.Description, p.Color }).ToList())
            list.Add(new SearchResult("Work", string.IsNullOrWhiteSpace(p.Title) ? "Untitled work" : p.Title, string.Join(" · ", new[] { p.Category, p.Client }.Where(s => !string.IsNullOrWhiteSpace(s))),
                Glyphs.Work, "Portfolio", p.Id, $"{p.Title} {p.Subtitle} {p.Client} {p.Category} {p.Skills} {Snip(p.Description, 400)}", p.Color));
        // Gamble switched off (Settings → Sidebar & online) keeps its entries out of search too.
        bool gambleOff = PrivacyState.ParseTabs(_settings.Current.HiddenTabs).Contains("Gamble");
        if (!gambleOff)
        foreach (var g in db.GambleEntries.OrderByDescending(g => g.Date).Take(3000).Select(g => new { g.Id, g.Kind, g.Title, g.Venue, g.Note, g.Tags, g.Date }).ToList())
            list.Add(new SearchResult(g.Kind == GambleKind.Sports ? "Bet" : GambleEntry.KindName(g.Kind) + " session", string.IsNullOrWhiteSpace(g.Title) ? GambleEntry.KindName(g.Kind) : g.Title,
                $"{(string.IsNullOrWhiteSpace(g.Venue) ? "" : g.Venue + " · ")}{Format.Date(g.Date)}", GambleEntry.KindGlyph(g.Kind), "Gamble",
                new ViewModels.GambleTarget(GambleEntry.KindName(g.Kind), g.Id), $"{g.Title} {g.Venue} {g.Note} {g.Tags}", GambleEntry.KindColor(g.Kind)));

        // 1.4.6: Stocks — what you follow or own (ticker, name, your notes), and trades you wrote a reason for.
        var stockNames = new Dictionary<int, string>();
        foreach (var s in db.Stocks.Select(s => new { s.Id, s.Symbol, s.Name, s.Note, s.Tags, s.Exchange, s.Color, s.IsWatched }).ToList())
        {
            stockNames[s.Id] = s.Symbol;
            list.Add(new SearchResult(s.IsWatched ? "Watchlist" : "Stock", string.IsNullOrWhiteSpace(s.Name) ? s.Symbol : $"{s.Symbol} · {s.Name}",
                string.Join(" · ", new[] { s.Exchange, Snip(s.Note) }.Where(x => !string.IsNullOrWhiteSpace(x))), Glyphs.Market, "Stocks",
                new ViewModels.StockTarget("", s.Id), $"{s.Symbol} {s.Name} {s.Note} {s.Tags}", s.Color));
        }
        foreach (var t in db.StockTrades.Select(t => new { t.Id, t.Kind, t.StockId, t.Date, t.Note, t.Tags }).ToList().Where(t => !string.IsNullOrWhiteSpace(t.Note)))
        {
            var symbol = t.StockId is int sid ? stockNames.GetValueOrDefault(sid, "") : "";
            list.Add(new SearchResult("Trade", $"{StockTrade.KindName(t.Kind)} {symbol}".Trim(), $"{Format.Date(t.Date)} · {Snip(t.Note)}", StockTrade.KindGlyph(t.Kind), "Stocks",
                new ViewModels.StockTarget("Trades", TradeId: t.Id), $"{symbol} {t.Note} {t.Tags}", StockTrade.KindColor(t.Kind)));
        }

        return list;
    });

    public static List<SearchResult> Filter(IEnumerable<SearchResult> index, string query, int max = 40)
    {
        var terms = query.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length == 0) return [];
        var results = new List<SearchResult>();
        foreach (var r in index)
        {
            int score = 0;
            bool all = true;
            foreach (var term in terms)
            {
                int s = 0;
                if (r.Title.StartsWith(term, StringComparison.OrdinalIgnoreCase)) s = 100;
                else if (r.Title.Contains(term, StringComparison.OrdinalIgnoreCase)) s = 60;
                else if (r.Haystack.Contains(term, StringComparison.OrdinalIgnoreCase)) s = 20;
                if (s == 0) { all = false; break; }
                score += s;
            }
            if (all) results.Add(r with { Score = score });
        }
        return results.OrderByDescending(r => r.Score).ThenBy(r => r.Title.Length).Take(max).ToList();
    }

    private static string Host(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : url;

    /// <summary>The values of a collection item's fields, for searching.</summary>
    private static string JsonValues(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return "";
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return "";
            return string.Join(" ", doc.RootElement.EnumerateObject().Select(p => p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() : p.Value.ToString()));
        }
        catch (JsonException)
        {
            return "";
        }
    }

    private static string Snip(string? text, int max = 90)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var line = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return line.Length > max ? line[..max] + "…" : line;
    }
}
