using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel.Data;

/// <summary>2.0.0: one kind of thing "Recently deleted" keeps: what it's called, the tab it's in, how its title reads.</summary>
public sealed class BinKind
{
    public required Type Type { get; init; }
    /// <summary>The tab it's deleted from (a key: "Board").</summary>
    public required string Tab { get; init; }
    public required string One { get; init; }
    public required string Many { get; init; }
    /// <summary>The privacy bits of its tab(s): hidden with them, as the thing itself is.</summary>
    public long Bits { get; init; }
    /// <summary>2.0.0: a kind whose things belong to different tabs (a template: Notes, Projects or Board).</summary>
    internal Func<object, string>? TabOf { get; init; }

    /// <summary>The tab this one belongs to.</summary>
    public string TabFor(object item) => TabOf?.Invoke(item) ?? Tab;

    /// <summary>The privacy bits of the tab this one belongs to.</summary>
    public long BitsFor(object item) => TabOf == null ? Bits : TabBits.Of(TabFor(item));
    internal Func<object, string?>? TitleOf { get; init; }
    /// <summary>Whether it's to be seen with private items hidden (its own flag, and what it belongs to: the tables' filters).</summary>
    internal Func<AppDbContext, int, bool> Visible { get; init; } = (_, _) => true;
    /// <summary>What opens it in its tab, by id (null: the tab alone).</summary>
    public Func<int, object?>? Open { get; init; }
    /// <summary>2.0.0, Recently changed: these rows as they're stored, private ones too (that context keeps track of them).</summary>
    internal Func<AppDbContext, List<int>, List<Entity>> Stored { get; init; } = (_, _) => [];
    /// <summary>… and which of them are still there, out of any trash, and to be seen as things are shown just now.</summary>
    internal Func<AppDbContext, List<int>, List<int>> Live { get; init; } = (_, _) => [];

    /// <summary>"board", "3 boards".</summary>
    public string Text(int count) => count == 1 ? One : $"{count} {Many}";

    /// <summary>Its title as the list shows it: one line, not too long.</summary>
    public string Title(object item)
    {
        var text = TitleOf?.Invoke(item) ?? BinKinds.ByConvention(item);
        if (string.IsNullOrWhiteSpace(text)) return "Untitled " + One;
        text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length > 90 ? text[..89].TrimEnd() + "…" : text;
    }
}

/// <summary>
/// 2.0.0: what goes to "Recently deleted" when it's deleted (<see cref="DataStore.DeleteAsync"/>, <see cref="DataStore.BinAsync"/>).
/// Things not here are deleted for good, as before: notes (they have their own trash), the File vault's files (theirs too),
/// strings between sticky notes and the like, and what's kept up to date by itself (mail, posts, holidays, news).
/// </summary>
public static class BinKinds
{
    private static readonly Dictionary<Type, BinKind> ByType = [];
    private static readonly Dictionary<string, BinKind> ByName = new(StringComparer.Ordinal);
    private static readonly Dictionary<Type, BinKind> ListedByType = [];
    private static readonly Dictionary<string, BinKind> ListedByName = new(StringComparer.Ordinal);

    static BinKinds()
    {
        K<Notebook>("Notes", "notebook", "notebooks");
        K<TaskItem>("Tasks", "task", "tasks", open: id => id);
        K<TaskList>("Tasks", "list", "lists");
        K<CalendarEvent>("Calendar", "event", "events");
        K<CalendarCategory>("Calendar", "calendar", "calendars");
        K<Project>("Projects", "project", "projects", open: id => id);
        K<Milestone>("Projects", "milestone", "milestones");
        K<ProjectResource>("Projects", "resource", "resources");
        K<ProjectUpdate>("Projects", "update", "updates");
        K<VaultProfile>("Vault", "profile", "profiles", open: id => id);
        K<VaultAccount>("Vault", "account", "accounts");
        K<VaultSection>("Files", "section", "sections");
        K<Contact>("Contacts", "contact", "contacts", open: id => id);
        K<GiftIdea>("Contacts", "gift idea", "gift ideas", g => g.Text);
        K<Subscription>("Money", "bill", "bills");
        K<Payment>("Money", "payment", "payments", p => $"Payment of {p.AmountText}, {Format.Date(p.Date)}");
        K<MoneyAccount>("Money", "account", "accounts", open: _ => new MoneyTarget("Accounts"));
        K<MoneyCategory>("Money", "category", "categories");
        K<MoneyPayee>("Money", "payee", "payees");
        K<MoneyItem>("Money", "item", "items");
        K<MoneyEntry>("Money", "transaction", "transactions",
            e => string.Join(" · ", new[] { First(e.Note, e.ItemName), e.AmountText, Format.Date(e.Date) }.Where(s => !string.IsNullOrWhiteSpace(s))));
        K<MoneyBudget>("Money", "budget", "budgets", b => $"Budget of {b.AmountText}");
        K<MoneyRule>("Money", "rule", "rules", r => $"Rule “{r.Keyword}”");
        K<MoneyGoal>("Money", "goal", "goals", open: _ => new MoneyTarget("Goals"));
        K<MoneyLoan>("Money", "loan", "loans", open: id => new MoneyTarget("Loans", id));
        K<LoanPayment>("Money", "loan payment", "loan payments", p => $"Loan payment of {p.AmountText}, {Format.Date(p.Date)}");
        K<InvoiceParty>("Invoices", "client", "clients");
        K<Invoice>("Invoices", "invoice", "invoices");
        K<HomeItem>("HomeCar", "thing", "things");
        K<HomeJob>("HomeCar", "job", "jobs");
        K<HomeLog>("HomeCar", "log entry", "log entries", l => $"{l.KindTitle}, {Format.Date(l.Date)}");
        K<StockPortfolio>("Stocks", "portfolio", "portfolios");
        K<Stock>("Stocks", "stock", "stocks");
        K<StockTrade>("Stocks", "trade", "trades", t => $"{StockTrade.KindName(t.Kind)} {t.QuantityText} at {t.PriceText}, {Format.Date(t.Date)}");
        K<GambleEntry>("Gamble", "session", "sessions", g => First(g.Title, g.Venue) is { } t ? $"{t}, {Format.Date(g.Date)}" : $"Session, {Format.Date(g.Date)}");
        K<PokerGame>("Gamble", "game", "games", g => string.Join(" · ", new[] { g.Site, g.Format, g.BuyInText }.Where(s => !string.IsNullOrWhiteSpace(s))));
        K<SpinBankroll>("Gamble", "bankroll", "bankrolls");
        K<SpinBankrollMove>("Gamble", "move", "moves", m => $"{SpinBankrollMove.KindName(m.Kind)} of {m.AmountText}, {Format.Date(m.Date)}");
        K<Bookmark>("Bookmarks", "bookmark", "bookmarks", open: id => id);
        K<Recipe>("Recipes", "recipe", "recipes", open: id => id);
        K<RecipeCook>("Recipes", "time cooked", "times cooked", c => $"Cooked {Format.Date(c.Date)}");
        K<MealEntry>("Meals", "meal", "meals", m => $"{m.DisplayTitle}, {Format.Date(m.Date)}");
        // 2.0.0: Habits (a habit's days go and come back with it)
        K<Habit>("Habits", "habit", "habits", h => h.DisplayName, open: id => id);
        K<UtilityMeter>("Meters", "meter", "meters", m => m.DisplayName, open: id => id);
        K<MeterReading>("Meters", "meter reading", "meter readings", r => $"A meter reading, {Format.Date(r.Date)}", open: id => "reading:" + id);
        K<LicenseKey>("Licenses", "key", "keys", k => k.DisplayName, open: id => id);
        K<Trip>("Travel", "trip", "trips", t => t.DisplayName, open: id => id);
        K<TripItem>("Travel", "plan or booking", "plans and bookings", i => i.DisplayTitle, open: id => "item:" + id);
        K<Board>("Board", "board", "boards", open: id => id);
        K<StickyNote>("Board", "sticky note", "sticky notes");
        K<World>("Worlds", "world", "worlds", open: id => $"world:{id}");
        K<WorldPage>("Worlds", "page", "pages");
        K<Sketch>("Sketch", "sketch", "sketches", open: id => id);
        K<Sprite>("Pixels", "sprite", "sprites", open: id => id);
        K<LibraryFolder>("Library", "folder", "folders");
        K<LibraryDoc>("Library", "document", "documents", open: id => id);
        K<DocHighlight>("Library", "highlight", "highlights", h => h.Quote);
        K<Spreadsheet>("Sheets", "spreadsheet", "spreadsheets", open: id => id);
        K<Album>("Photos", "album", "albums");
        K<Photo>("Photos", "photo", "photos", open: id => id);
        K<Resume>("CV", "CV", "CVs", open: id => id);
        K<PortfolioItem>("Portfolio", "work", "works", open: id => id);
        K<PortfolioImage>("Portfolio", "picture", "pictures");
        K<Book>("Reading", "book", "books", open: id => id);
        K<BookQuote>("Reading", "quote", "quotes");
        K<Course>("Learning", "course", "courses", open: id => id);
        K<StudySession>("Learning", "study session", "study sessions", s => $"{s.MinutesText}, {Format.Date(s.Date)}");
        K<Skill>("Skills", "skill", "skills", open: id => id);
        K<SkillPractice>("Skills", "practice", "practices");
        K<SkillMilestone>("Skills", "milestone", "milestones");
        K<Game>("Games", "game", "games", open: id => id);
        K<GameCategory>("Games", "category", "categories");
        K<WatchItem>("Watching", "title", "titles");
        K<WatchCategory>("Watching", "section", "sections");
        K<Tracker>("Collections", "collection", "collections", open: id => new ItemRef(id, 0));
        K<TrackerItem>("Collections", "item", "items");
        K<BucketItem>("Bucket", "thing to do", "things to do", open: id => id);
        // a countdown is Clock's, and a Bucket list's thing can count down to one: hidden with either
        K<Countdown>("Clock", "countdown", "countdowns", bits: TabBits.Clock | TabBits.Bucket);
        K<HealthEntry>("Health", "entry", "entries", e => First(e.Summary, e.Label) is { } t ? $"{t}, {Format.Date(e.Date)}" : null);
        K<Medication>("Health", "medicine", "medicines", open: id => new HealthTarget("Medication", id));
        K<HealthVisit>("Health", "doctor visit", "doctor visits");
        K<Video>("Videos", "video", "videos", open: id => id);
        K<VideoChannel>("Videos", "channel", "channels");
        K<VideoGroup>("Videos", "group", "groups");
        K<VideoTab>("Videos", "tab", "tabs");
        K<VideoPlaylist>("Videos", "playlist", "playlists");
        K<VideoNote>("Videos", "video note", "video notes");
        K<MusicPlaylist>("Music", "playlist", "playlists", open: id => new ItemRef(id, 0));
        K<MusicTrack>("Music", "song", "songs");
        K<Audiobook>("Music", "audiobook", "audiobooks", b => b.DisplayTitle, open: id => "book:" + id);
        K<Feed>("Feeds", "feed", "feeds");
        K<Deck>("Flashcards", "deck", "decks", open: id => new ItemRef(id, 0));
        K<Flashcard>("Flashcards", "card", "cards");
        K<Snippet>("Snippets", "snippet", "snippets");
        K<CheatSheet>("Cheats", "cheat sheet", "cheat sheets", open: id => id);
        K<SoftwareItem>("Software", "program", "programs");
        K<SoftwarePlace>("Software", "place", "places");
        K<SoftwareList>("Software", "list", "lists", open: id => "list:" + id);
        K<SoftwareCategory>("Software", "category", "categories");
        K<SettingsFile>("Software", "settings file", "settings files", f => f.DisplayName, open: id => "settings:" + id);
        // 2.0.0: an installer kept on the drive (its file waits with it)
        K<SoftwareInstaller>("Software", "installer", "installers", i => i.FileName, open: id => "installer:" + id);
        K<SettingsVersion>("Software", "copy of a settings file", "copies of settings files",
            v => v.FileName.Length > 0 ? $"{v.FileName}, {Format.DateAndTime(v.TakenAt)}" : Format.DateAndTime(v.TakenAt), open: id => "settings-copy:" + id);
        // 2.0.0: a tag taken off everything (what it was on comes back with it)
        K<TagInfo>("Tags", "tag", "tags", t => "#" + t.Name, open: id => id);
        // 2.0.0: a template of your own, in the tab it makes things for (opening it shows the templates)
        K<TemplateItem>("Notes", "template", "templates", t => t.Name, open: _ => "templates", tabOf: t => Services.TemplateService.TabOf(t.Kind));

        // 2.0.0, Recently changed lists these too (they aren't the bin's: deleted, they wait in trashes of their own)
        K<Note>("Notes", "note", "notes", open: id => id, live: n => !n.IsTrashed, bin: false);
        K<VaultFile>("Files", "file", "files", open: id => id, live: f => f.TrashedAt == null, bin: false);
    }

    private static void K<T>(string tab, string one, string many, Func<T, string?>? title = null, Func<int, object?>? open = null, long? bits = null,
        Expression<Func<T, bool>>? live = null, bool bin = true, Func<T, string>? tabOf = null)
        where T : Entity
    {
        var kind = new BinKind
        {
            Type = typeof(T),
            Tab = tab,
            One = one,
            Many = many,
            Bits = bits ?? TabBits.Of(tab),
            TitleOf = title == null ? null : item => title((T)item),
            TabOf = tabOf == null ? null : item => tabOf((T)item),
            Visible = (db, id) => db.Set<T>().Any(x => x.Id == id),
            Open = open,
            Stored = (db, ids) => db.Set<T>().IgnoreQueryFilters().AsTracking().Where(x => ids.Contains(x.Id)).AsEnumerable().Cast<Entity>().ToList(),
            Live = (db, ids) =>
            {
                var q = db.Set<T>().Where(x => ids.Contains(x.Id));
                if (live != null) q = q.Where(live);
                return q.Select(x => x.Id).ToList();
            }
        };
        ListedByType[typeof(T)] = kind;
        ListedByName[typeof(T).Name] = kind;
        if (!bin) return;
        ByType[typeof(T)] = kind;
        ByName[typeof(T).Name] = kind;
    }

    public static BinKind? Of(Type type) => ByType.GetValueOrDefault(type);

    /// <summary>By the name a <see cref="BinEntry.ItemType"/> keeps.</summary>
    public static BinKind? Of(string name) => ByName.GetValueOrDefault(name);

    public static IEnumerable<BinKind> All => ByType.Values;

    /// <summary>2.0.0: what "Recently changed" lists — what the bin keeps, and notes and the File vault's files.</summary>
    public static BinKind? Listed(Type type) => ListedByType.GetValueOrDefault(type);

    /// <inheritdoc cref="Listed(Type)"/>
    public static BinKind? Listed(string name) => ListedByName.GetValueOrDefault(name);

    public static IEnumerable<BinKind> AllListed => ListedByType.Values;

    private static string? First(params string?[] texts) => texts.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));

    // ----- a title by convention: the first of these that says something -----

    private static readonly string[] TitleNames =
        ["DisplayTitle", "DisplayName", "FullName", "Title", "Name", "Heading", "Caption", "Text", "Front", "Quote", "Description"];

    private static readonly ConcurrentDictionary<Type, PropertyInfo[]> TitleProps = new();

    internal static string? ByConvention(object item)
    {
        var props = TitleProps.GetOrAdd(item.GetType(), t => TitleNames
            .Select(n => t.GetProperty(n, BindingFlags.Public | BindingFlags.Instance))
            .Where(p => p != null && p.PropertyType == typeof(string) && p.GetIndexParameters().Length == 0)
            .ToArray()!);
        foreach (var p in props)
        {
            try
            {
                if (p.GetValue(item) is string s && !string.IsNullOrWhiteSpace(s)) return s;
            }
            catch (TargetInvocationException) { }
        }
        return null;
    }
}
