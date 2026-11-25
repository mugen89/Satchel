using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>Something a link can point at: a note, a project, a book, a board, a Library document (1.5.5), a world or a
/// world's page (1.5.6) — and since 1.5.9 a task, a contact, a video, a bill or subscription, a vault account or a File vault
/// file. <paramref name="Label"/> names its kind when the kind's own name says too little ("Character", "Subscription").</summary>
public sealed record LinkItem(string Kind, int Id, string Title, string Subtitle, string Glyph, string Color, string? Label = null)
{
    public string Uri => LinkService.UriOf(Kind, Id);
    public string KindName => Label ?? LinkService.KindName(Kind);
    public string Key => Kind + "/" + Id;
}

/// <summary>
/// Links between everything (1.5.5): <c>[[</c> in a note (or a board note) links to a note, a project, a book, a board or a
/// Library document; a Library document links with <c>[[Title]]</c>. A link is a hyperlink to <c>satchel://kind/id</c>
/// inside the text, so it survives renames. What links where is read from the text itself — cached per item until it
/// changes — so "linked from" and the graph need nothing stored beside it. Private items stay out while they're hidden
/// (the database's filters see to it).
/// </summary>
public sealed partial class LinkService
{
    public const string Scheme = "satchel://";
    public static readonly string[] Kinds = ["note", "project", "book", "board", "doc", "world", "page", "task", "contact", "video", "bill", "account", "file", "software"];

    /// <summary>
    /// Kinds that are only linked TO (1.5.9): nothing inside them links out, and there can be thousands (every video of every
    /// channel), so "Unlinked too" in the Links tab leaves out the ones nothing links to.
    /// </summary>
    public static readonly IReadOnlySet<string> TargetKinds = new HashSet<string>(StringComparer.Ordinal) { "task", "contact", "video", "bill", "account", "file", "software" };

    private readonly DataStore _store;
    private List<LinkItem>? _items;
    private DateTime _itemsAt;
    /// <summary>Links out of each source ("note/12"), with when it last changed. Read and written under <see cref="_outLock"/>.</summary>
    private readonly Dictionary<string, (DateTime Updated, List<string> Targets)> _out = new(StringComparer.Ordinal);
    private readonly object _outLock = new();
    /// <summary>One index update at a time (a note opening while the Links tab reads).</summary>
    private readonly SemaphoreSlim _indexGate = new(1, 1);
    /// <summary>The titles the documents' [[Title]] links were read with: when they change, the documents are read again.</summary>
    private long _titlesSeen;

    public LinkService(DataStore store, SessionService session, PrivacyService privacy)
    {
        _store = store;
        // titles are decrypted copies: they go when Satchel locks — and private items come and go with privacy
        session.Locked += Reset;
        privacy.VisibilityChanged += Reset;
        privacy.ItemChanged += _ => Reset();
        privacy.TabsChanged += Reset;
    }

    /// <summary>A link asks to be opened: (page, what to open there — see <see cref="ParameterOf"/>).</summary>
    public event Action<string, object>? OpenRequested;

    public static string UriOf(string kind, int id) => $"{Scheme}{kind}/{id}";

    public static bool TryParse(string? uri, out string kind, out int id)
    {
        kind = "";
        id = 0;
        if (uri == null) return false;
        var m = UriPattern().Match(uri.Trim());
        if (!m.Success || !int.TryParse(m.Groups[2].Value, out id)) return false;
        kind = m.Groups[1].Value.ToLowerInvariant();
        return Kinds.Contains(kind);
    }

    public static string KindName(string kind) => kind switch
    {
        "note" => "Note",
        "project" => "Project",
        "book" => "Book",
        "board" => "Board",
        "doc" => "Document",
        "world" => "World",
        "page" => "World page",
        "task" => "Task",
        "contact" => "Contact",
        "video" => "Video",
        "bill" => "Bill",
        "account" => "Vault account",
        "file" => "File",
        "software" => "Software",
        _ => "Item"
    };

    public static string PageOf(string kind) => kind switch
    {
        "note" => "Notes",
        "project" => "Projects",
        "book" => "Reading",
        "board" => "Board",
        "doc" => "Library",
        "world" or "page" => "Worlds",
        "task" => "Tasks",
        "contact" => "Contacts",
        "video" => "Videos",
        "bill" => "Money",
        "account" => "Vault",
        "file" => "Files",
        "software" => "Software",
        _ => "Dashboard"
    };

    /// <summary>
    /// What the page is opened with: the id — or "world:5" / "page:12" for Worlds, which opens both, and "account:7" for the
    /// Vault (it opens the account's profile with that account in view). A bill's id opens Money → Bills at it.
    /// </summary>
    public static object ParameterOf(string kind, int id) => kind switch
    {
        "world" => $"world:{id}",
        "page" => $"page:{id}",
        "account" => $"account:{id}",
        _ => id
    };

    public static string GlyphOf(string kind) => kind switch
    {
        "note" => Glyphs.Notes,
        "project" => Glyphs.Projects,
        "book" => Glyphs.Book,
        "board" => Glyphs.Tiles,
        "doc" => Glyphs.Document,
        "world" => Glyphs.World,
        "page" => Glyphs.Contact,
        "task" => Glyphs.Checkbox,
        "contact" => Glyphs.People,
        "video" => Glyphs.Video,
        "bill" => Glyphs.Card,
        "account" => Glyphs.Shield,
        "file" => Glyphs.ProtectedDocument,
        "software" => Glyphs.Package,
        _ => Glyphs.Link
    };

    public static string ColorOf(string kind) => kind switch
    {
        "note" => "amber",
        "project" => "teal",
        "book" => "orange",
        "board" => "rose",
        "doc" => "blue",
        "world" => "teal",
        "page" => "sky",
        "task" => "lime",
        "contact" => "cyan",
        "video" => "red",
        "bill" => "green",
        "account" => "slate",
        "file" => "brown",
        "software" => "sky",
        _ => "slate"
    };

    /// <summary>Opens what a link points at (in its tab).</summary>
    public void Open(string? uri)
    {
        if (TryParse(uri, out var kind, out var id)) OpenRequested?.Invoke(PageOf(kind), ParameterOf(kind, id));
    }

    public void Open(LinkItem item) => OpenRequested?.Invoke(PageOf(item.Kind), ParameterOf(item.Kind, item.Id));

    /// <summary>Forget what was read (after a lock, or when the titles may have changed a lot).</summary>
    public void Reset()
    {
        _items = null;
        lock (_outLock) _out.Clear();
    }

    /// <summary>Something was added, renamed or deleted: read the titles again next time (the index stays).</summary>
    public void ItemsChanged() => _items = null;

    /// <summary>What the index holds right now, to read without holding it.</summary>
    private List<KeyValuePair<string, (DateTime Updated, List<string> Targets)>> Index()
    {
        lock (_outLock) return _out.ToList();
    }

    /// <summary>
    /// Which titles a document's [[Title]] can point at — in any order (editing a note moves it to the top of the list, which
    /// changes nothing here). Tasks, videos… don't count (1.5.9): [[Title]] doesn't look for them, and a new video arriving
    /// from a feed shouldn't mean reading every document again.
    /// </summary>
    private static long TitlesSignature(IReadOnlyList<LinkItem> items)
    {
        long sum = 0;
        foreach (var i in items)
            if (!TargetKinds.Contains(i.Kind)) sum += HashCode.Combine(i.Key, i.Title) + 1;
        return sum;
    }

    // ----- what can be linked -----

    /// <summary>What was read last (a few seconds old at most when in use; null before the first read).</summary>
    public IReadOnlyList<LinkItem>? CachedItems => _items;

    /// <summary>Everything that can be linked, newest first within each kind — read again when it's older than a few seconds.</summary>
    public async Task<List<LinkItem>> ItemsAsync(bool fresh = false)
    {
        if (!fresh && _items != null && DateTime.Now - _itemsAt < TimeSpan.FromSeconds(8)) return _items;
        // only the columns a title needs: a note's text (with its pictures) or a document's Markdown isn't read for this
        var items = await _store.RunAsync(db =>
        {
            var list = new List<LinkItem>();
            foreach (var n in db.Notes.Where(n => !n.IsTrashed).OrderByDescending(n => n.UpdatedAt)
                         .Select(n => new { n.Id, n.Title, n.Type, n.JournalDate, n.IsArchived }).ToList())
                list.Add(new LinkItem("note", n.Id, new Note { Title = n.Title, Type = n.Type, JournalDate = n.JournalDate }.DisplayTitle,
                    n.IsArchived ? "Note · archived" : "Note", Note.GlyphFor(n.Type), ColorOf("note")));
            foreach (var p in db.Projects.OrderByDescending(p => p.UpdatedAt).Select(p => new { p.Id, p.Name, p.Color }).ToList())
                list.Add(new LinkItem("project", p.Id, string.IsNullOrWhiteSpace(p.Name) ? "Untitled project" : p.Name, "Project", Glyphs.Projects, p.Color));
            foreach (var b in db.Books.OrderByDescending(b => b.UpdatedAt).Select(b => new { b.Id, b.Title, b.Author }).ToList())
                list.Add(new LinkItem("book", b.Id, string.IsNullOrWhiteSpace(b.Title) ? "Untitled book" : b.Title, string.IsNullOrWhiteSpace(b.Author) ? "Book" : "Book · " + b.Author,
                    Glyphs.Book, ColorOf("book")));
            foreach (var b in db.Boards.OrderByDescending(b => b.UpdatedAt).Select(b => new { b.Id, b.Name }).ToList())
                list.Add(new LinkItem("board", b.Id, string.IsNullOrWhiteSpace(b.Name) ? "Untitled board" : b.Name, "Board", Glyphs.Tiles, ColorOf("board")));
            foreach (var d in db.LibraryDocs.OrderByDescending(d => d.UpdatedAt).Select(d => new { d.Id, d.Title }).ToList())
                list.Add(new LinkItem("doc", d.Id, string.IsNullOrWhiteSpace(d.Title) ? "Untitled document" : d.Title, "Document", Glyphs.Document, ColorOf("doc")));
            // 1.5.6: worlds and their pages (a page says which world it's in)
            var worlds = db.Worlds.OrderByDescending(w => w.UpdatedAt).Select(w => new { w.Id, w.Name, w.Color, w.Icon }).ToList();
            var worldNames = worlds.ToDictionary(w => w.Id, w => string.IsNullOrWhiteSpace(w.Name) ? "Untitled world" : w.Name);
            foreach (var w in worlds)
                list.Add(new LinkItem("world", w.Id, worldNames[w.Id], "World", string.IsNullOrWhiteSpace(w.Icon) ? Glyphs.World : w.Icon, w.Color));
            foreach (var p in db.WorldPages.OrderByDescending(p => p.UpdatedAt).Select(p => new { p.Id, p.Title, p.Kind, p.WorldId }).ToList())
            {
                var kind = WorldKinds.Of(p.Kind);
                list.Add(new LinkItem("page", p.Id, string.IsNullOrWhiteSpace(p.Title) ? "Untitled " + kind.Name.ToLowerInvariant() : p.Title,
                    kind.Name + " · " + worldNames.GetValueOrDefault(p.WorldId, "a world"), kind.Glyph, kind.Color, kind.Name));
            }
            AddTargets(db, list);
            return list;
        });
        _items = items;
        _itemsAt = DateTime.Now;
        return items;
    }

    /// <summary>
    /// 1.5.9: what can be linked to beyond notes and documents — tasks, contacts, videos, bills and subscriptions, vault accounts
    /// and File vault files. Only the columns a title needs (never a password, a picture or a file's bytes).
    /// </summary>
    private static void AddTargets(AppDbContext db, List<LinkItem> list)
    {
        foreach (var t in db.Tasks.OrderByDescending(t => t.UpdatedAt).Select(t => new { t.Id, t.Title, t.State, t.DueDate }).ToList())
        {
            bool done = t.State == TaskState.Done;
            list.Add(new LinkItem("task", t.Id, string.IsNullOrWhiteSpace(t.Title) ? "Untitled task" : t.Title,
                done ? "Task · done" : t.DueDate is { } due ? "Task · due " + Format.Date(due) : "Task",
                done ? Glyphs.CheckboxChecked : Glyphs.Checkbox, ColorOf("task")));
        }
        foreach (var c in db.Contacts.Select(c => new { c.Id, c.FirstName, c.LastName, c.Nickname, c.Company, c.JobTitle, c.Color }).ToList()
                     .Select(c => (c.Id, Name: new Contact { FirstName = c.FirstName, LastName = c.LastName, Nickname = c.Nickname, Company = c.Company }.FullName, c.Company, c.JobTitle, c.Color))
                     .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            var about = string.Join(" · ", new[] { c.JobTitle, c.Company }.Where(s => !string.IsNullOrWhiteSpace(s) && s != c.Name));
            list.Add(new LinkItem("contact", c.Id, c.Name, about.Length > 0 ? "Contact · " + about : "Contact", Glyphs.Contact,
                string.IsNullOrWhiteSpace(c.Color) ? ColorOf("contact") : c.Color));
        }
        foreach (var v in db.Videos.OrderByDescending(v => v.PublishedAt ?? v.CreatedAt).Select(v => new { v.Id, v.Title, v.Author }).ToList())
            list.Add(new LinkItem("video", v.Id, string.IsNullOrWhiteSpace(v.Title) ? "Untitled video" : v.Title,
                string.IsNullOrWhiteSpace(v.Author) ? "Video" : "Video · " + v.Author, Glyphs.Video, ColorOf("video")));
        foreach (var s in db.Subscriptions.OrderBy(s => s.SortOrder).Select(s => new { s.Id, s.Name, s.Kind, s.IsActive, s.Category }).ToList())
        {
            var kind = s.Kind == MoneyKind.Subscription ? "Subscription" : "Bill";
            var about = string.Join(" · ", new[] { kind, s.Category, s.IsActive ? "" : "cancelled" }.Where(x => !string.IsNullOrWhiteSpace(x)));
            list.Add(new LinkItem("bill", s.Id, string.IsNullOrWhiteSpace(s.Name) ? "Untitled " + kind.ToLowerInvariant() : s.Name, about, Glyphs.Card, ColorOf("bill"), kind));
        }
        var profiles = db.Profiles.Select(p => new { p.Id, p.Name, p.Color }).ToList().ToDictionary(p => p.Id);
        foreach (var a in db.Accounts.OrderBy(a => a.SortOrder).Select(a => new { a.Id, a.ProfileId, a.Kind, a.Label, a.Username, a.Email }).ToList())
        {
            var profile = profiles.GetValueOrDefault(a.ProfileId);
            var name = string.IsNullOrWhiteSpace(profile?.Name) ? "Vault" : profile.Name;
            // "Google · Work" — or just "Netflix" when the account has no name of its own
            var own = !string.IsNullOrWhiteSpace(a.Label) ? a.Label : !string.IsNullOrWhiteSpace(a.Username) ? a.Username : a.Email;
            list.Add(new LinkItem("account", a.Id, string.IsNullOrWhiteSpace(own) ? name : $"{name} · {own}", "Vault · " + VaultAccount.KindName(a.Kind),
                VaultAccount.KindGlyph(a.Kind), string.IsNullOrWhiteSpace(profile?.Color) ? ColorOf("account") : profile.Color, "Vault account"));
        }
        foreach (var f in db.VaultFiles.Where(f => f.TrashedAt == null).OrderByDescending(f => f.UpdatedAt).Select(f => new { f.Id, f.Name, f.FileName, f.Kind, f.Folder }).ToList())
            list.Add(new LinkItem("file", f.Id, !string.IsNullOrWhiteSpace(f.Name) ? f.Name : string.IsNullOrWhiteSpace(f.FileName) ? "Untitled file" : f.FileName,
                "File vault · " + (string.IsNullOrWhiteSpace(f.Folder) ? FileKinds.Singular(f.Kind) : f.Folder), FileKinds.Glyph(f.Kind), FileKinds.Color(f.Kind), "File"));
        // 1.5.10: Software — programs, libraries and scripts
        foreach (var sw in db.SoftwareItems.OrderBy(x => x.SortOrder).Select(x => new { x.Id, x.Kind, x.Name, x.Purpose }).ToList())
        {
            var kind = SoftwareItem.KindTitle(sw.Kind);
            list.Add(new LinkItem("software", sw.Id, string.IsNullOrWhiteSpace(sw.Name) ? "Untitled " + kind.ToLowerInvariant() : sw.Name,
                string.IsNullOrWhiteSpace(sw.Purpose) ? kind : kind + " · " + sw.Purpose, SoftwareItem.GlyphOf(sw.Kind), ColorOf("software"), kind));
        }
    }

    /// <summary>For the <c>[[</c> picker: titles that start with what's typed first, then the ones that contain it; newest first.</summary>
    public async Task<List<LinkItem>> SearchAsync(string query, int max = 12, string? exclude = null)
    {
        var items = await ItemsAsync();
        var q = (query ?? "").Trim();
        IEnumerable<LinkItem> list = items.Where(i => i.Key != exclude);
        if (q.Length == 0) return list.Take(max).ToList();
        var words = q.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return list.Where(i => words.All(w => i.Title.Contains(w, StringComparison.CurrentCultureIgnoreCase)))
            .OrderByDescending(i => i.Title.StartsWith(q, StringComparison.CurrentCultureIgnoreCase))
            .ThenByDescending(i => i.Title.Length == q.Length)
            .Take(max).ToList();
    }

    /// <summary>
    /// The item with this title (a Library <c>[[Title]]</c>): an exact title first, a document or note before the rest. Only
    /// notes, documents, projects, books, boards and worlds are found by title — a task or a video is linked with the [[ picker
    /// in a note (or a satchel:// link in the Markdown).
    /// </summary>
    public static LinkItem? ByTitle(IEnumerable<LinkItem> items, string title)
    {
        var t = title.Trim();
        return items.Where(i => !TargetKinds.Contains(i.Kind) && string.Equals(i.Title.Trim(), t, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(i => i.Kind switch { "doc" => 0, "note" => 1, "page" => 2, "project" => 3, "book" => 4, _ => 5 })
            .FirstOrDefault();
    }

    // ----- what links where -----

    /// <summary>Reads the links out of every note, board note and Library document that changed since last time.</summary>
    private async Task UpdateIndexAsync()
    {
        await _indexGate.WaitAsync();
        try
        {
            var items = await ItemsAsync();
            // what changed: (key, updated) first; the text only of those
            var stamps = await _store.RunAsync(db =>
                db.Notes.Where(n => !n.IsTrashed).Select(n => new { n.Id, n.UpdatedAt }).ToList().Select(x => ("note/" + x.Id, x.UpdatedAt))
                    .Concat(db.Stickies.Select(s => new { s.Id, s.BoardId, s.UpdatedAt }).ToList().Select(x => ($"sticky/{x.Id}/{x.BoardId}", x.UpdatedAt)))
                    .Concat(db.LibraryDocs.Select(d => new { d.Id, d.UpdatedAt }).ToList().Select(x => ("doc/" + x.Id, x.UpdatedAt)))
                    .Concat(db.WorldPages.Select(p => new { p.Id, p.UpdatedAt }).ToList().Select(x => ("page/" + x.Id, x.UpdatedAt)))
                    .ToList());
            var live = stamps.Select(s => s.Item1).ToHashSet(StringComparer.Ordinal);
            // a document's [[Title]] points wherever that title is now: a new or renamed note means reading the documents again
            var titles = TitlesSignature(items);
            List<(string, DateTime)> stale;
            lock (_outLock)
            {
                if (titles != _titlesSeen)
                {
                    foreach (var doc in _out.Keys.Where(k => k.StartsWith("doc/", StringComparison.Ordinal)).ToList()) _out.Remove(doc);
                    _titlesSeen = titles;
                }
                foreach (var gone in _out.Keys.Where(k => !live.Contains(k)).ToList()) _out.Remove(gone);
                stale = stamps.Where(s => !_out.TryGetValue(s.Item1, out var c) || c.Updated != s.Item2).ToList();
            }
            if (stale.Count == 0) return;
            var noteIds = stale.Where(s => s.Item1.StartsWith("note/", StringComparison.Ordinal)).Select(s => int.Parse(s.Item1[5..])).ToHashSet();
            var stickyIds = stale.Where(s => s.Item1.StartsWith("sticky/", StringComparison.Ordinal)).Select(s => int.Parse(s.Item1.Split('/')[1])).ToHashSet();
            var docIds = stale.Where(s => s.Item1.StartsWith("doc/", StringComparison.Ordinal)).Select(s => int.Parse(s.Item1[4..])).ToHashSet();
            var pageIds = stale.Where(s => s.Item1.StartsWith("page/", StringComparison.Ordinal)).Select(s => int.Parse(s.Item1[5..])).ToHashSet();
            var texts = await _store.RunAsync(db => (
                Notes: db.Notes.Where(n => noteIds.Contains(n.Id)).Select(n => new { n.Id, n.Content, n.UpdatedAt }).ToList(),
                Stickies: db.Stickies.Where(s => stickyIds.Contains(s.Id)).Select(s => new { s.Id, s.BoardId, s.Content, s.UpdatedAt }).ToList(),
                Docs: db.LibraryDocs.Where(d => docIds.Contains(d.Id)).Select(d => new { d.Id, d.Markdown, d.UpdatedAt }).ToList(),
                Pages: db.WorldPages.Where(p => pageIds.Contains(p.Id)).Select(p => new { p.Id, p.Content, p.UpdatedAt }).ToList()));
            // read in the background, kept in one go
            var read = await Task.Run(() =>
                texts.Notes.Select(n => ("note/" + n.Id, n.UpdatedAt, LinksInRich(n.Content)))
                    .Concat(texts.Stickies.Select(s => ($"sticky/{s.Id}/{s.BoardId}", s.UpdatedAt, LinksInRich(s.Content))))
                    .Concat(texts.Docs.Select(d => ("doc/" + d.Id, d.UpdatedAt, LinksInMarkdown(d.Markdown, items))))
                    .Concat(texts.Pages.Select(p => ("page/" + p.Id, p.UpdatedAt, LinksInRich(p.Content))))
                    .ToList());
            lock (_outLock)
                foreach (var (key, updated, targets) in read) _out[key] = (updated, targets);
        }
        finally { _indexGate.Release(); }
    }

    /// <summary>The item a source stands for: a note or a document itself; a board note → its board.</summary>
    private static string SourceItem(string source) =>
        source.StartsWith("sticky/", StringComparison.Ordinal) ? "board/" + source.Split('/')[2] : source;

    /// <summary>What links to an item — each linking item once.</summary>
    public async Task<List<LinkItem>> BacklinksAsync(string kind, int id)
    {
        await UpdateIndexAsync();
        var items = (await ItemsAsync()).ToDictionary(i => i.Key, StringComparer.Ordinal);
        var target = kind + "/" + id;
        return Index().Where(kv => kv.Value.Targets.Contains(target)).Select(kv => SourceItem(kv.Key)).Where(k => k != target).Distinct()
            .Select(k => items.GetValueOrDefault(k)).OfType<LinkItem>().OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>What an item links to (a board: what its notes link to).</summary>
    public async Task<List<LinkItem>> LinksFromAsync(string kind, int id)
    {
        await UpdateIndexAsync();
        var items = (await ItemsAsync()).ToDictionary(i => i.Key, StringComparer.Ordinal);
        var me = kind + "/" + id;
        return Index().Where(kv => SourceItem(kv.Key) == me).SelectMany(kv => kv.Value.Targets).Where(t => t != me).Distinct()
            .Select(t => items.GetValueOrDefault(t)).OfType<LinkItem>().OrderBy(i => i.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>What each of these items links to (their keys), from one look at the index (a world's pages, 1.5.6).</summary>
    public async Task<Dictionary<string, List<string>>> TargetsOfAsync(IReadOnlyCollection<string> keys)
    {
        await UpdateIndexAsync();
        var want = keys.ToHashSet(StringComparer.Ordinal);
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (source, (_, targets)) in Index())
        {
            var from = SourceItem(source);
            if (!want.Contains(from)) continue;
            if (!result.TryGetValue(from, out var list)) result[from] = list = [];
            list.AddRange(targets.Where(t => t != from && !list.Contains(t)));
        }
        return result;
    }

    /// <summary>Every item with a link in or out, and the links between them (each pair once, one way).</summary>
    public async Task<(List<LinkItem> Nodes, List<(LinkItem From, LinkItem To)> Edges)> GraphAsync(bool everything = false)
    {
        await UpdateIndexAsync();
        var items = await ItemsAsync();
        var byKey = items.ToDictionary(i => i.Key, StringComparer.Ordinal);
        var edges = new List<(LinkItem, LinkItem)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (source, (_, targets)) in Index())
        {
            var from = SourceItem(source);
            if (!byKey.TryGetValue(from, out var a)) continue;
            foreach (var t in targets)
            {
                if (t == from || !byKey.TryGetValue(t, out var b)) continue;
                if (seen.Add(from + ">" + t)) edges.Add((a, b));
            }
        }
        var linked = edges.SelectMany(e => new[] { e.Item1.Key, e.Item2.Key }).ToHashSet(StringComparer.Ordinal);
        // everything: the unlinked notes, documents… too — but a task, a video or a vault account only when something links to it
        var nodes = items.Where(i => linked.Contains(i.Key) || everything && !TargetKinds.Contains(i.Kind)).ToList();
        return (nodes, edges);
    }

    // ----- reading links out of text -----

    /// <summary>The <c>satchel://kind/id</c> links in rich text (a base64 XamlPackage — a small zip with the document's XAML inside).</summary>
    public static List<string> LinksInRich(string? content)
    {
        var found = new List<string>();
        if (string.IsNullOrEmpty(content) || content.Length < 8) return found;
        try
        {
            var bytes = Convert.FromBase64String(content);
            using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)))
            {
                using var reader = new StreamReader(entry.Open());
                foreach (Match m in XamlLink().Matches(reader.ReadToEnd()))
                    if (TryParse(m.Groups[1].Value, out var kind, out var id)) found.Add(kind + "/" + id);
            }
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException or IOException) { }
        return found.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>Links in Markdown: <c>[[Title]]</c> (found by title) and <c>(satchel://kind/id)</c>.</summary>
    public static List<string> LinksInMarkdown(string? markdown, IReadOnlyList<LinkItem> items)
    {
        var found = new List<string>();
        if (string.IsNullOrEmpty(markdown)) return found;
        foreach (Match m in WikiLink().Matches(markdown))
            if (ByTitle(items, m.Groups[1].Value) is { } item) found.Add(item.Key);
        foreach (Match m in UriPattern().Matches(markdown))
            if (TryParse(m.Value, out var kind, out var id)) found.Add(kind + "/" + id);
        return found.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>Library Markdown with <c>[[Title]]</c> turned into ordinary links (to <c>satchel://</c>) the reader can open; titles not found stay as they were.</summary>
    public static string ResolveWikiLinks(string markdown, IReadOnlyList<LinkItem> items) =>
        string.IsNullOrEmpty(markdown) || !markdown.Contains("[[", StringComparison.Ordinal) ? markdown
            : WikiLink().Replace(markdown, m => ByTitle(items, m.Groups[1].Value) is { } item ? $"[{m.Groups[1].Value.Trim()}]({item.Uri})" : m.Value);

    [GeneratedRegex(@"satchel://([a-z]+)/(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex UriPattern();
    [GeneratedRegex(@"NavigateUri=""(satchel://[a-zA-Z]+/\d+)/?""")]
    private static partial Regex XamlLink();
    [GeneratedRegex(@"\[\[([^\[\]\r\n|]{1,200})\]\]")]
    private static partial Regex WikiLink();
}
