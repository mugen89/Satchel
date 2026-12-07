using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore.Storage;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;
using Satchel.ViewModels;

namespace Satchel.Services;

/// <summary>2.0.0: one thing with tags, as a tag's page lists it. A song in several playlists is one song (its copies are <see cref="Ids"/>).</summary>
public sealed class TagHit
{
    /// <summary>Its model's name ("Note", "TaskItem").</summary>
    public required string Type { get; init; }
    /// <summary>Its row — a song's copies in other playlists too (the first is the one that opens).</summary>
    public required IReadOnlyList<int> Ids { get; init; }
    public int Id => Ids[0];
    /// <summary>The tab it's in (a key: "Notes").</summary>
    public required string Tab { get; init; }
    /// <summary>What it is, in words ("note", "task").</summary>
    public required string Kind { get; init; }
    public required string Title { get; init; }
    public string Subtitle { get; init; } = "";
    /// <summary>Its own icon (null: its tab's).</summary>
    public string? Glyph { get; init; }
    /// <summary>What its tab opens it with (null: the tab alone).</summary>
    public object? Open { get; init; }
    public string? Color { get; init; }
    public DateTime UpdatedAt { get; init; }
    /// <summary>Its tags, as it spells them.</summary>
    public List<string> Tags { get; } = [];
    public string Key => Type + "/" + Id;
}

/// <summary>A tag as it's spelled most, and everything that has it (the latest changed first).</summary>
public sealed class TagEntry
{
    public TagEntry(string name, string key, IReadOnlyList<TagHit> hits)
    {
        Name = name;
        Key = key;
        Hits = hits;
        Tabs = hits.GroupBy(h => h.Tab).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => g.Key).ToList();
    }

    public string Name { get; }
    public string Key { get; }
    public IReadOnlyList<TagHit> Hits { get; }
    public int Count => Hits.Count;
    /// <summary>The tabs it's used in, the most first.</summary>
    public IReadOnlyList<string> Tabs { get; }
}

/// <summary>Every tag in every tab, as things were shown when it was read (private things and private tabs hidden as everywhere).</summary>
public sealed class TagIndex
{
    private readonly Dictionary<string, TagEntry> _byKey;

    internal TagIndex(List<TagEntry> tags, (bool, long) privacy, int things)
    {
        Tags = tags;
        Privacy = privacy;
        Things = things;
        _byKey = tags.ToDictionary(t => t.Key, StringComparer.Ordinal);
    }

    /// <summary>A–Z.</summary>
    public IReadOnlyList<TagEntry> Tags { get; }
    /// <summary>How many things have tags.</summary>
    public int Things { get; }
    public DateTime BuiltAt { get; } = DateTime.Now;
    internal (bool ShowPrivate, long Hidden) Privacy { get; }

    public TagEntry? Find(string? name) => _byKey.GetValueOrDefault(TagService.KeyOf(name));
}

/// <summary>
/// 2.0.0, Tags across tabs: one set of tags for everything that has them — notes, tasks, bookmarks, files, snippets, projects
/// and the other tabs' things — read from each thing's own Tags (encrypted, so in memory, as search does). A tag's page lists
/// what has it; a tag can be renamed (or merged into another), taken off everything (it waits in Recently deleted), or taken
/// off one thing. A tag is one tag: "Car", "car" and "#car" are the same.
/// </summary>
public sealed class TagService
{
    private readonly DataStore _store;
    private readonly SettingsService _settings;
    private readonly object _gate = new();
    private TagIndex? _index;
    private Task<TagIndex>? _building;
    private int _version, _buildingVersion = -1;
    /// <summary>The tables that hold tags (and the tags' own): known once an index has been read.</summary>
    private static volatile HashSet<string>? _tables;

    public TagService(DataStore store, SettingsService settings, SessionService session, PrivacyService privacy)
    {
        _store = store;
        _settings = settings;
        // the names are decrypted copies: they go when Satchel locks — and private things come and go with privacy
        session.Locked += Invalidate;
        privacy.VisibilityChanged += Invalidate;
        privacy.ItemChanged += _ => Invalidate();
        privacy.TabsChanged += Invalidate;
        // anything with tags written (a note saved, a file restored, an import): the index is read again when next asked for
        DataChanges.Wrote += tables =>
        {
            if (_tables is { } mine && tables.Overlaps(mine)) Invalidate();
        };
    }

    /// <summary>The tables what has tags is kept in (a page showing tags reads them all: <see cref="DataChanges.AlsoReads"/>).</summary>
    public static IReadOnlySet<string> Tables => _tables ?? [];

    /// <summary>Tags were renamed, taken off or put back here: what shows tags reads them again.</summary>
    public event Action? Changed;

    /// <summary>A tag shown somewhere asks for its page: (its name, beside the open tab).</summary>
    public event Action<string, bool>? OpenRequested;

    /// <summary>Opens a tag's page (the main window's shell does: <see cref="OpenRequested"/>).</summary>
    public void RequestOpen(string name, bool beside = false)
    {
        var clean = Clean(name);
        if (clean.Length > 0) OpenRequested?.Invoke(clean, beside);
    }

    // ----- what a tag is -----

    /// <summary>A tag as it's kept: no #, no commas, spaces tidied ("" when nothing's left).</summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        return string.Join(' ', text.Replace(',', ' ').Trim().TrimStart('#').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>What tags are told apart by: the same tag in any case, with or without the #.</summary>
    public static string KeyOf(string? text) => Clean(text).ToLowerInvariant();

    /// <summary>A thing's tags, tidied, each once ("car, #Car, home" → car, home).</summary>
    public static List<string> Split(string? tags)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(tags)) return list;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in tags.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var tag = Clean(part);
            if (tag.Length > 0 && seen.Add(tag.ToLowerInvariant())) list.Add(tag);
        }
        return list;
    }

    /// <summary>Whether the tags have that one.</summary>
    public static bool Has(string? tags, string key) => Split(tags).Any(t => KeyOf(t) == key);

    /// <summary>
    /// The tags with that one swapped for another (null: taken off). The others stay as they're written; each once.
    /// </summary>
    internal static string Replace(string? tags, string key, string? with)
    {
        var list = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in (tags ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var k = KeyOf(part);
            if (k.Length == 0) continue;
            var tag = part;
            if (k == key)
            {
                if (with == null) continue;
                tag = with;
                k = KeyOf(with);
            }
            if (seen.Add(k)) list.Add(tag);
        }
        return string.Join(", ", list);
    }

    // ----- the index -----

    /// <summary>The last index read, while it's still as things are shown (null: none, or privacy changed since).</summary>
    public TagIndex? Last
    {
        get
        {
            lock (_gate) return _index is { } index && index.Privacy == Privacy() ? index : null;
        }
    }

    /// <summary>
    /// Every tag in every tab, as things are shown just now: private ones and private tabs hidden as everywhere, nothing in a
    /// trash. The last one read is given while it's younger than <paramref name="maxAge"/> (null: it's read afresh).
    /// </summary>
    public Task<TagIndex> GetAsync(TimeSpan? maxAge = null)
    {
        lock (_gate)
        {
            if (maxAge is { } age && _index is { } known && known.Privacy == Privacy() && DateTime.Now - known.BuiltAt <= age)
                return Task.FromResult(known);
            if (_building != null && _buildingVersion == _version) return _building;
            _buildingVersion = _version;
            return _building = BuildAsync(_version);
        }
    }

    /// <summary>What was read goes: it's read again when it's next asked for.</summary>
    public void Invalidate()
    {
        lock (_gate)
        {
            _version++;
            _index = null;
        }
    }

    private async Task<TagIndex> BuildAsync(int version)
    {
        try
        {
            var currency = _settings.Current.Currency;
            var index = await _store.RunAsync(db => Build(db, currency)).ConfigureAwait(false);
            lock (_gate)
            {
                if (version == _version) _index = index;
            }
            return index;
        }
        finally
        {
            lock (_gate)
            {
                if (_buildingVersion == version)
                {
                    _building = null;
                    _buildingVersion = -1;
                }
            }
        }
    }

    private static (bool, long) Privacy() => (PrivacyState.ShowPrivate, PrivacyState.HiddenTabs);

    internal static TagIndex Build(AppDbContext db, string currency)
    {
        _tables ??= Sources.Select(s => TableOf(db, s.Type)).Append(TableOf(db, typeof(TagInfo))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var things = new List<TagHit>();
        foreach (var source in Sources)
        {
            var tagged = new List<(int Id, List<string> Tags)>();
            foreach (var row in source.Read(db))
            {
                var tags = Split(row.Tags);
                if (tags.Count > 0) tagged.Add((row.Id, tags));
            }
            if (tagged.Count == 0) continue;
            var shown = new Dictionary<int, Shown>();
            foreach (var (id, s) in source.Show(db, tagged.Select(t => t.Id).ToList(), currency)) shown[id] = s;
            var hits = new Dictionary<Shown, TagHit>(ReferenceEqualityComparer.Instance);
            foreach (var (id, tags) in tagged)
            {
                if (!shown.TryGetValue(id, out var s)) continue;
                if (!hits.TryGetValue(s, out var hit))
                {
                    hits[s] = hit = new TagHit
                    {
                        Type = source.Type.Name,
                        Ids = s.Ids.Count > 0 ? s.Ids : [id],
                        Tab = source.Tab,
                        Kind = source.Kind,
                        Title = string.IsNullOrWhiteSpace(s.Title) ? "Untitled " + source.Kind : OneLine(s.Title),
                        Subtitle = OneLine(s.Subtitle),
                        Glyph = string.IsNullOrEmpty(s.Glyph) ? null : s.Glyph,
                        Open = s.Open,
                        Color = string.IsNullOrWhiteSpace(s.Color) ? null : s.Color,
                        UpdatedAt = s.UpdatedAt
                    };
                    things.Add(hit);
                }
                foreach (var tag in tags)
                    if (!hit.Tags.Any(t => KeyOf(t) == KeyOf(tag))) hit.Tags.Add(tag);
            }
        }

        var byKey = new Dictionary<string, (Dictionary<string, int> Spellings, List<TagHit> Hits)>(StringComparer.Ordinal);
        foreach (var hit in things)
            foreach (var tag in hit.Tags)
            {
                var key = KeyOf(tag);
                if (!byKey.TryGetValue(key, out var e)) byKey[key] = e = (new Dictionary<string, int>(StringComparer.Ordinal), []);
                e.Spellings[tag] = e.Spellings.GetValueOrDefault(tag) + 1;
                e.Hits.Add(hit);
            }
        var entries = byKey.Select(kv => new TagEntry(
                kv.Value.Spellings.OrderByDescending(s => s.Value).ThenBy(s => s.Key, StringComparer.Ordinal).First().Key, kv.Key,
                kv.Value.Hits.OrderByDescending(h => h.UpdatedAt).ThenBy(h => h.Title, StringComparer.CurrentCultureIgnoreCase).ToList()))
            .OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(e => e.Key, StringComparer.Ordinal).ToList();
        return new TagIndex(entries, (db.ShowPrivate, db.HiddenTabs), things.Count);
    }

    /// <summary>The tags something to be seen has (as this context shows things): for the sidebar's pinned tags.</summary>
    internal static HashSet<string> VisibleKeys(AppDbContext db)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in Sources)
            foreach (var row in source.Read(db))
                foreach (var tag in Split(row.Tags)) keys.Add(KeyOf(tag));
        return keys;
    }

    // ----- changing tags -----

    /// <summary>What a change did: how many rows it changed (a song's copies each), and how to take it back (null: nothing to).</summary>
    public sealed record TagChange(int Count, Func<Task>? Undo, int? BinEntry = null);

    /// <summary>
    /// Renames a tag on everything that has it — private things and what's in a trash too: a tag is one tag. To a name another
    /// tag has, it's merged into that one. Not anybody's edit of the things themselves (Recently changed leaves it out).
    /// </summary>
    public async Task<TagChange> RenameAsync(INavigator? nav, string from, string to)
    {
        var key = KeyOf(from);
        var name = Clean(to);
        if (key.Length == 0 || name.Length == 0 || name == Clean(from)) return new TagChange(0, null);
        var tabs = await TabsOfAsync(key);
        await ForgetAsync(nav, tabs);
        (List<Written> Rows, List<(int Id, string Old)> Infos, List<TagInfo> Merged, int? Into) done;
        using (DataChanges.Upkeep())
        {
            done = await _store.RunAsync(db =>
            {
                using var transaction = db.Database.BeginTransaction();
                var rows = new List<Written>();
                foreach (var held in Holding(db, key))
                {
                    var now = Replace(held.Tags, key, name);
                    if (now == held.Tags) continue;
                    Write(db, held.Table, held.Id, now);
                    rows.Add(new Written(held.Source, held.Table, held.Id, held.Tags, now));
                }
                // its own row follows the name (a pin keeps pointing at it); renamed to a tag with a row of its own, the two are one
                var infos = db.TagInfos.IgnoreQueryFilters().AsTracking().AsEnumerable().ToList();
                var into = KeyOf(name) == key ? null : infos.FirstOrDefault(t => KeyOf(t.Name) == KeyOf(name));
                var renamed = new List<(int, string)>();
                var merged = new List<TagInfo>();
                foreach (var info in infos.Where(t => KeyOf(t.Name) == key))
                {
                    if (into != null)
                    {
                        // (kept as it was, for Undo)
                        merged.Add(new TagInfo { Id = info.Id, Name = info.Name, IsPrivate = info.IsPrivate, CreatedAt = info.CreatedAt, UpdatedAt = info.UpdatedAt });
                        db.TagInfos.Remove(info);
                    }
                    else
                    {
                        renamed.Add((info.Id, info.Name));
                        info.Name = name;
                    }
                }
                db.SaveChanges();
                transaction.Commit();
                return (rows, renamed, merged, into?.Id);
            });
        }
        // a merged tag's pins point at the one it went into
        List<SidebarPin>? pinsBefore = null, pinsAfter = null;
        if (done.Merged.Count > 0 && done.Into is int target)
        {
            pinsBefore = _settings.Current.Pins.ToList();
            MovePins(done.Merged.Select(m => m.Id).ToList(), target);
            pinsAfter = _settings.Current.Pins.ToList();
            if (pinsAfter.SequenceEqual(pinsBefore)) pinsBefore = pinsAfter = null;
        }
        Invalidate();
        Changed?.Invoke();
        var count = done.Rows.Count;
        if (count == 0 && done.Infos.Count == 0 && done.Merged.Count == 0) return new TagChange(0, null);
        var written = done.Rows;
        var infosBefore = done.Infos;
        var mergedRows = done.Merged;
        return new TagChange(count, async () =>
        {
            await ForgetAsync(nav, tabs);
            using (DataChanges.Upkeep())
            {
                await _store.RunAsync(db =>
                {
                    using var transaction = db.Database.BeginTransaction();
                    PutBack(db, written);
                    // its own row's name goes back, unless it's been renamed again since
                    foreach (var (id, old) in infosBefore)
                        if (db.TagInfos.IgnoreQueryFilters().AsTracking().FirstOrDefault(t => t.Id == id) is { } info && info.Name == name) info.Name = old;
                    // a tag put together with another: its own row comes back (a pin's with it)
                    foreach (var row in mergedRows)
                        if (!db.TagInfos.IgnoreQueryFilters().Any(t => t.Id == row.Id))
                            db.TagInfos.Add(new TagInfo { Id = row.Id, Name = row.Name, IsPrivate = row.IsPrivate, CreatedAt = row.CreatedAt, UpdatedAt = row.UpdatedAt });
                    db.SaveChanges();
                    transaction.Commit();
                });
            }
            // and its pins, unless they've been changed since
            if (pinsBefore != null && _settings.Current.Pins.SequenceEqual(pinsAfter!)) _settings.Current.Pins = pinsBefore;
            Invalidate();
            Changed?.Invoke();
        });
    }

    /// <summary>
    /// Takes a tag off everything that has it (private things and what's in a trash too). The tag waits in Recently deleted for
    /// 30 days: putting it back puts it back on what had it (where it hasn't been changed since).
    /// </summary>
    public async Task<TagChange> RemoveAsync(INavigator? nav, string tag)
    {
        var key = KeyOf(tag);
        if (key.Length == 0) return new TagChange(0, null);
        var tabs = await TabsOfAsync(key);
        await ForgetAsync(nav, tabs);
        // Recently deleted keeps it as a thing of its own
        var info = await EnsureInfoAsync(Clean(tag));
        var rows = new List<Written>();
        var entry = await _store.BinAsync(info, db =>
        {
            foreach (var held in Holding(db, key))
            {
                var now = Replace(held.Tags, key, null);
                Write(db, held.Table, held.Id, now);
                rows.Add(new Written(held.Source, held.Table, held.Id, held.Tags, now));
            }
            var ids = db.TagInfos.IgnoreQueryFilters().Select(t => new { t.Id, t.Name }).AsEnumerable().Where(t => KeyOf(t.Name) == key).Select(t => t.Id).ToList();
            db.TagInfos.IgnoreQueryFilters().Where(t => ids.Contains(t.Id)).ExecuteDelete();
        });
        Invalidate();
        Changed?.Invoke();
        if (entry is not int kept) return new TagChange(rows.Count, null);
        return new TagChange(rows.Count, async () =>
        {
            var back = await _store.RestoreFromBinAsync(kept);
            if (back.Problem == null && nav != null) await nav.RestoredAsync(back.Tables);
            Invalidate();
            Changed?.Invoke();
        }, kept);
    }

    /// <summary>Takes a tag off one thing (a song: off its copies in other playlists too). An edit of it, as in its own tab.</summary>
    public async Task<TagChange> TakeOffAsync(INavigator? nav, TagHit hit, string tag)
    {
        var key = KeyOf(tag);
        var source = Sources.FirstOrDefault(s => s.Type.Name == hit.Type);
        if (key.Length == 0 || source == null) return new TagChange(0, null);
        if (nav != null) await nav.ForgetPageAsync(hit.Tab);
        var before = await _store.RunAsync(db =>
        {
            var old = new List<(int Id, string Tags, string Now)>();
            foreach (var id in hit.Ids)
            {
                if (source.Load(db, id) is not { } thing) continue;
                var tags = db.Entry(thing).Property(TagsColumn).CurrentValue as string ?? "";
                if (!Has(tags, key)) continue;
                var now = Replace(tags, key, null);
                db.Entry(thing).Property(TagsColumn).CurrentValue = now;
                thing.UpdatedAt = DateTime.Now;
                old.Add((id, tags, now));
            }
            if (old.Count > 0) db.SaveChanges();
            return old;
        });
        Invalidate();
        Changed?.Invoke();
        if (before.Count == 0) return new TagChange(0, null);
        return new TagChange(1, async () =>
        {
            if (nav != null) await nav.ForgetPageAsync(hit.Tab);
            await _store.RunAsync(db =>
            {
                bool any = false;
                foreach (var (id, tags, now) in before)
                {
                    if (source.Load(db, id) is not { } thing) continue;
                    var entry = db.Entry(thing).Property(TagsColumn);
                    if ((entry.CurrentValue as string ?? "") != now) continue;
                    entry.CurrentValue = tags;
                    any = true;
                }
                if (any) db.SaveChanges();
            });
            Invalidate();
            Changed?.Invoke();
        });
    }

    /// <summary>The tag's own row (made now if it has none): what a pin and Recently deleted keep. Not anybody's edit.</summary>
    public async Task<TagInfo> EnsureInfoAsync(string name)
    {
        var key = KeyOf(name);
        using (DataChanges.Upkeep())
        {
            return await _store.RunAsync(db =>
            {
                if (db.TagInfos.IgnoreQueryFilters().AsEnumerable().FirstOrDefault(t => KeyOf(t.Name) == key) is { } found) return found;
                var info = new TagInfo { Name = Clean(name) };
                db.TagInfos.Add(info);
                db.SaveChanges();
                return info;
            });
        }
    }

    /// <summary>The tag's own row, if it has one (null: none yet).</summary>
    public Task<TagInfo?> FindInfoAsync(string name)
    {
        var key = KeyOf(name);
        return _store.RunAsync(db => db.TagInfos.AsEnumerable().FirstOrDefault(t => KeyOf(t.Name) == key));
    }

    /// <summary>A tag's own row by its id (a pin's, Recently deleted's): its name, or null when it's gone or hidden.</summary>
    public Task<string?> NameOfAsync(int id) =>
        _store.RunAsync(db => db.TagInfos.Where(t => t.Id == id).Select(t => t.Name).AsEnumerable().Select(n => (string?)Clean(n)).FirstOrDefault());

    // ----- underneath -----

    private const string TagsColumn = "Tags";

    /// <summary>A row written: its tags before and after.</summary>
    private sealed record Written(Source Source, string Table, int Id, string Old, string New);

    private sealed record Held(Source Source, string Table, int Id, string Tags);

    /// <summary>
    /// The tabs anything with the tag is in — private things and what's in a trash too (a kept page may hold one, and save its
    /// old copy over the change later): their kept pages are let go before it's changed.
    /// </summary>
    private async Task<IReadOnlyList<string>> TabsOfAsync(string key)
    {
        try
        {
            return await _store.RunAsync(db => Holding(db, key).Select(h => h.Source.Tab).Distinct().ToList());
        }
        catch (Exception ex)
        {
            App.Log("Tags: which tabs have a tag", ex);
            return [];
        }
    }

    /// <summary>
    /// Pages kept from earlier (not on screen) let go before their tables are written, or they'd save their old copies over it
    /// later; a page on screen keeps in step by itself.
    /// </summary>
    private static async Task ForgetAsync(INavigator? nav, IReadOnlyList<string> tabs)
    {
        if (nav == null) return;
        foreach (var tab in tabs) await nav.ForgetPageAsync(tab);
    }

    /// <summary>Every row that has the tag, in every table: private ones too, and what's in a trash.</summary>
    private static List<Held> Holding(AppDbContext db, string key)
    {
        var held = new List<Held>();
        foreach (var source in Sources)
        {
            var table = TableOf(db, source.Type);
            foreach (var (id, tags) in Stored(db, table, null))
                if (Has(tags, key)) held.Add(new Held(source, table, id, tags));
        }
        return held;
    }

    /// <summary>The rows' tags as they're stored (past the filters), decrypted.</summary>
    private static List<(int Id, string Tags)> Stored(AppDbContext db, string table, IReadOnlyCollection<int>? ids)
    {
        db.Database.OpenConnection();
        var connection = db.Database.GetDbConnection();
        using var command = connection.CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = "SELECT \"Id\", \"" + TagsColumn + "\" FROM \"" + table + "\"" + (ids == null ? "" : " WHERE \"Id\" IN (" + string.Join(",", ids) + ")") + ";";
        var list = new List<(int, string)>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var cipher = reader.IsDBNull(1) ? "" : reader.GetString(1);
            try { list.Add((reader.GetInt32(0), Crypto.DecryptString(cipher))); }
            catch (Exception ex) { App.Log($"Tags: reading {table} {reader.GetInt32(0)}", ex); }
        }
        return list;
    }

    /// <summary>A row's tags written (through EF, so other windows hear of it, and Recently deleted can note it).</summary>
    private static void Write(AppDbContext db, string table, int id, string tags)
    {
        var sql = "UPDATE \"" + table + "\" SET \"" + TagsColumn + "\" = {0} WHERE \"Id\" = {1};";
        db.Database.ExecuteSqlRaw(sql, Crypto.EncryptString(tags), id);
    }

    /// <summary>Rows' tags put back as they were, where nothing has changed them since.</summary>
    private static void PutBack(AppDbContext db, List<Written> rows)
    {
        foreach (var table in rows.GroupBy(r => r.Table))
        {
            var now = Stored(db, table.Key, table.Select(r => r.Id).ToList()).ToDictionary(r => r.Id, r => r.Tags);
            foreach (var row in table)
                if (now.TryGetValue(row.Id, out var tags) && tags == row.New) Write(db, row.Table, row.Id, row.Old);
        }
    }

    private static string TableOf(AppDbContext db, Type type) => db.Model.FindEntityType(type)?.GetTableName() ?? type.Name + "s";

    /// <summary>A tag's pins (2.0.0) moved to the tag it was merged into (one pin each).</summary>
    private void MovePins(List<int> from, int to)
    {
        var pins = _settings.Current.Pins;
        if (!pins.Any(p => p.Kind == SidebarPin.Tag && from.Contains(p.Id))) return;
        var target = new SidebarPin(SidebarPin.Tag, to);
        var list = new List<SidebarPin>();
        foreach (var pin in pins)
        {
            var moved = pin.Kind == SidebarPin.Tag && from.Contains(pin.Id) ? target : pin;
            if (!list.Contains(moved)) list.Add(moved);
        }
        _settings.Current.Pins = list;
    }

    private static string OneLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length > 100 ? line[..99].TrimEnd() + "…" : line;
    }

    private static string Snip(string? text, int max)
    {
        var line = OneLine(text);
        return line.Length > max ? line[..max].TrimEnd() + "…" : line;
    }

    private static string Host(string? url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host.Replace("www.", "") : url ?? "";

    private static string? First(params string?[] texts) => texts.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));

    private static string Join(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));

    // ----- the kinds of things with tags -----

    private readonly record struct Raw(int Id, string Tags);

    /// <summary>How a thing is shown on a tag's page (a song's copies share one).</summary>
    private sealed class Shown
    {
        public string Title { get; init; } = "";
        public string Subtitle { get; init; } = "";
        public string? Glyph { get; init; }
        public object? Open { get; init; }
        public string? Color { get; init; }
        public DateTime UpdatedAt { get; init; }
        public List<int> Ids { get; } = [];
    }

    /// <summary>A kind of thing with tags: its rows' tags as things are shown (<see cref="Read"/>), and how those with tags are shown.</summary>
    private sealed class Source
    {
        public required Type Type { get; init; }
        public required string Tab { get; init; }
        public required string Kind { get; init; }
        public required Func<AppDbContext, List<Raw>> Read { get; init; }
        public required Func<AppDbContext, List<int>, string, IEnumerable<(int Id, Shown Shown)>> Show { get; init; }
        /// <summary>One of them, to be changed (tracked).</summary>
        public required Func<AppDbContext, int, Entity?> Load { get; init; }
    }

    private static Source S<T>(string tab, Func<AppDbContext, List<Raw>> read, Func<AppDbContext, List<int>, string, IEnumerable<(int, Shown)>> show)
        where T : Entity => new()
        {
            Type = typeof(T),
            Tab = tab,
            Kind = BinKinds.Listed(typeof(T))?.One ?? typeof(T).Name.ToLowerInvariant(),
            Read = read,
            Show = show,
            Load = (db, id) => db.Set<T>().AsTracking().FirstOrDefault(x => x.Id == id)
        };

    private static readonly Source[] Sources =
    [
        S<Note>("Notes",
            db => db.Notes.Where(n => !n.IsTrashed).Select(n => new Raw(n.Id, n.Tags)).ToList(),
            (db, ids, _) => db.Notes.Where(n => ids.Contains(n.Id)).Select(n => new { n.Id, n.Title, n.Type, n.JournalDate, n.UpdatedAt }).AsEnumerable()
                .Select(n => (n.Id, new Shown
                {
                    // (a note's colour is its card's pastel, not one for an icon)
                    Title = new Note { Title = n.Title, Type = n.Type, JournalDate = n.JournalDate }.DisplayTitle, Glyph = Note.GlyphFor(n.Type), Open = n.Id,
                    UpdatedAt = n.UpdatedAt
                }))),
        S<TaskItem>("Tasks",
            db => db.Tasks.Select(t => new Raw(t.Id, t.Tags)).ToList(),
            (db, ids, _) => db.Tasks.Where(t => ids.Contains(t.Id)).Select(t => new { t.Id, t.Title, t.State, t.DueDate, t.UpdatedAt }).AsEnumerable()
                .Select(t => (t.Id, new Shown
                {
                    Title = t.Title, Subtitle = t.State == TaskState.Done ? "Done" : t.DueDate is { } due ? "Due " + Format.Date(due) : "",
                    Glyph = t.State == TaskState.Done ? Glyphs.CheckboxChecked : Glyphs.Checkbox, Open = t.Id, UpdatedAt = t.UpdatedAt
                }))),
        S<Bookmark>("Bookmarks",
            db => db.Bookmarks.Select(b => new Raw(b.Id, b.Tags)).ToList(),
            (db, ids, _) => db.Bookmarks.Where(b => ids.Contains(b.Id)).Select(b => new { b.Id, b.Title, b.Url, b.Color, b.UpdatedAt }).AsEnumerable()
                .Select(b => (b.Id, new Shown
                {
                    Title = string.IsNullOrWhiteSpace(b.Title) ? b.Url : b.Title, Subtitle = Host(b.Url), Glyph = Glyphs.Bookmark, Open = b.Id, Color = b.Color, UpdatedAt = b.UpdatedAt
                }))),
        S<VaultFile>("Files",
            db => db.VaultFiles.Where(f => f.TrashedAt == null).Select(f => new Raw(f.Id, f.Tags)).ToList(),
            (db, ids, _) => db.VaultFiles.Where(f => ids.Contains(f.Id)).Select(f => new { f.Id, f.Name, f.FileName, f.Kind, f.Size, f.Folder, f.UpdatedAt }).AsEnumerable()
                .Select(f => (f.Id, new Shown
                {
                    Title = string.IsNullOrWhiteSpace(f.Name) ? f.FileName : f.Name, Subtitle = Join(FileKinds.Singular(f.Kind), Format.Bytes(f.Size), f.Folder),
                    Glyph = FileKinds.Glyph(f.Kind), Open = f.Id, Color = FileKinds.Color(f.Kind), UpdatedAt = f.UpdatedAt
                }))),
        S<Snippet>("Snippets",
            db => db.Snippets.Select(s => new Raw(s.Id, s.Tags)).ToList(),
            (db, ids, _) => db.Snippets.Where(s => ids.Contains(s.Id)).Select(s => new { s.Id, s.Title, s.Body, s.Kind, s.Language, s.Color, s.UpdatedAt }).AsEnumerable()
                .Select(s => (s.Id, new Shown
                {
                    Title = string.IsNullOrWhiteSpace(s.Title) ? Snip(s.Body, 60) : s.Title, Subtitle = Join(Snippet.KindTitle(s.Kind), s.Language),
                    Glyph = Snippet.Glyph(s.Kind), Open = s.Id, Color = s.Color, UpdatedAt = s.UpdatedAt
                }))),
        S<Project>("Projects",
            db => db.Projects.Select(p => new Raw(p.Id, p.Tags)).ToList(),
            (db, ids, _) => db.Projects.Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.Name, p.Status, p.Icon, p.Color, p.UpdatedAt }).AsEnumerable()
                .Select(p => (p.Id, new Shown
                {
                    Title = p.Name, Subtitle = ProjectStatusName(p.Status), Glyph = string.IsNullOrEmpty(p.Icon) ? Glyphs.Projects : p.Icon, Open = p.Id, Color = p.Color,
                    UpdatedAt = p.UpdatedAt
                }))),
        S<Recipe>("Recipes",
            db => db.Recipes.Select(r => new Raw(r.Id, r.Tags)).ToList(),
            (db, ids, _) => db.Recipes.Where(r => ids.Contains(r.Id)).Select(r => new { r.Id, r.Title, r.Course, r.Cuisine, r.Color, r.UpdatedAt }).AsEnumerable()
                .Select(r => (r.Id, new Shown { Title = r.Title, Subtitle = Join(r.Course, r.Cuisine), Glyph = Glyphs.Food, Open = r.Id, Color = r.Color, UpdatedAt = r.UpdatedAt }))),
        S<MusicTrack>("Music",
            db => db.MusicTracks.Select(t => new Raw(t.Id, t.Tags)).ToList(),
            (db, ids, _) =>
            {
                var playlists = db.MusicPlaylists.Select(p => new { p.Id, p.Name }).ToList().ToDictionary(p => p.Id, p => p.Name);
                var rows = db.MusicTracks.Where(t => ids.Contains(t.Id))
                    .Select(t => new { t.Id, t.PlaylistId, t.YoutubeId, t.Title, t.Artist, t.CustomTitle, t.CustomArtist, t.UpdatedAt }).ToList();
                var shown = new List<(int, Shown)>();
                // a song in several playlists is one song (its id is encrypted: grouped here)
                foreach (var song in rows.GroupBy(t => string.IsNullOrEmpty(t.YoutubeId) ? "#" + t.Id : t.YoutubeId))
                {
                    var t = song.OrderBy(x => x.Id).First();
                    var artist = First(t.CustomArtist, t.Artist);
                    var lists = song.Select(x => playlists.GetValueOrDefault(x.PlaylistId)).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList();
                    var s = new Shown
                    {
                        Title = First(t.CustomTitle, t.Title) ?? "YouTube track", Subtitle = Join(artist, string.Join(", ", lists)), Glyph = Glyphs.Music,
                        Open = new ItemRef(t.PlaylistId, t.Id), UpdatedAt = song.Max(x => x.UpdatedAt)
                    };
                    s.Ids.AddRange(song.OrderBy(x => x.Id).Select(x => x.Id));
                    foreach (var copy in song) shown.Add((copy.Id, s));
                }
                return shown;
            }),
        S<Contact>("Contacts",
            db => db.Contacts.Select(c => new Raw(c.Id, c.Tags)).ToList(),
            (db, ids, _) => db.Contacts.Where(c => ids.Contains(c.Id))
                .Select(c => new { c.Id, c.FirstName, c.LastName, c.Nickname, c.Company, c.JobTitle, c.Color, c.UpdatedAt }).AsEnumerable()
                .Select(c => (c.Id, new Shown
                {
                    Title = new Contact { FirstName = c.FirstName, LastName = c.LastName, Nickname = c.Nickname, Company = c.Company }.FullName,
                    Subtitle = Join(c.JobTitle, c.Company), Glyph = Glyphs.Contact, Open = c.Id, Color = c.Color, UpdatedAt = c.UpdatedAt
                }))),
        S<VaultProfile>("Vault",
            db => db.Profiles.Select(p => new Raw(p.Id, p.Tags)).ToList(),
            (db, ids, _) => db.Profiles.Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.Name, p.Website, p.Category, p.Icon, p.Color, p.UpdatedAt }).AsEnumerable()
                .Select(p => (p.Id, new Shown
                {
                    Title = p.Name, Subtitle = string.IsNullOrWhiteSpace(p.Website) ? p.Category : Host(p.Website), Glyph = p.Icon, Open = p.Id, Color = p.Color, UpdatedAt = p.UpdatedAt
                }))),
        S<VaultAccount>("Vault",
            db => db.Accounts.Select(a => new Raw(a.Id, a.Tags)).ToList(),
            (db, ids, _) =>
            {
                var rows = db.Accounts.Where(a => ids.Contains(a.Id)).Select(a => new { a.Id, a.ProfileId, a.Kind, a.Label, a.Username, a.Email, a.UpdatedAt }).ToList();
                var parents = rows.Select(a => a.ProfileId).Distinct().ToList();
                var profiles = db.Profiles.Where(p => parents.Contains(p.Id)).Select(p => new { p.Id, p.Name, p.Color }).ToList().ToDictionary(p => p.Id);
                return rows.Select(a =>
                {
                    profiles.TryGetValue(a.ProfileId, out var parent);
                    var name = new VaultAccount { Kind = a.Kind, Label = a.Label, Username = a.Username, Email = a.Email }.DisplayName;
                    return (a.Id, new Shown
                    {
                        Title = parent == null ? name : $"{parent.Name} · {name}", Subtitle = First(a.Username, a.Email) ?? "", Glyph = VaultAccount.KindGlyph(a.Kind),
                        Open = "account:" + a.Id, Color = parent?.Color, UpdatedAt = a.UpdatedAt
                    });
                });
            }),
        S<Course>("Learning",
            db => db.Courses.Select(c => new Raw(c.Id, c.Tags)).ToList(),
            (db, ids, _) => db.Courses.Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Title, c.Provider, c.Status, c.Color, c.UpdatedAt }).AsEnumerable()
                .Select(c => (c.Id, new Shown
                {
                    Title = c.Title, Subtitle = Join(Course.StatusName(c.Status), c.Provider), Glyph = Glyphs.Learn, Open = c.Id, Color = c.Color, UpdatedAt = c.UpdatedAt
                }))),
        S<MoneyEntry>("Money",
            db => db.MoneyEntries.Select(e => new Raw(e.Id, e.Tags)).ToList(),
            (db, ids, currency) =>
            {
                var rows = db.MoneyEntries.Where(e => ids.Contains(e.Id))
                    .Select(e => new { e.Id, e.Date, e.AmountText, e.Direction, e.Kind, e.CategoryId, e.PayeeId, e.ItemName, e.Note, e.UpdatedAt }).ToList();
                var payees = db.MoneyPayees.Select(x => new { x.Id, x.Name }).ToList().ToDictionary(x => x.Id, x => x.Name);
                var categories = db.MoneyCategories.Select(x => new { x.Id, x.Name, x.Color }).ToList().ToDictionary(x => x.Id);
                return rows.Select(e =>
                {
                    var payee = e.PayeeId is int pid ? payees.GetValueOrDefault(pid) : null;
                    var category = e.CategoryId is int cid ? categories.GetValueOrDefault(cid) : null;
                    decimal.TryParse(e.AmountText, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount);
                    var sign = e.Kind == EntryKind.Transfer ? "" : e.Direction == EntryDirection.Income ? "+" : "−";
                    return (e.Id, new Shown
                    {
                        Title = First(e.ItemName, payee, e.Note, category?.Name) ?? "Entry", Subtitle = Join(sign + Amounts.Format(amount, currency), Format.Date(e.Date), category?.Name),
                        Glyph = Glyphs.Card, Open = new MoneyTarget("Entries", e.Id), Color = category?.Color, UpdatedAt = e.UpdatedAt
                    });
                });
            }),
        S<GambleEntry>("Gamble",
            db => db.GambleEntries.Select(g => new Raw(g.Id, g.Tags)).ToList(),
            (db, ids, _) => db.GambleEntries.Where(g => ids.Contains(g.Id)).Select(g => new { g.Id, g.Kind, g.Title, g.Venue, g.Date, g.UpdatedAt }).AsEnumerable()
                .Select(g => (g.Id, new Shown
                {
                    Title = First(g.Title, g.Venue) ?? GambleEntry.KindName(g.Kind), Subtitle = Join(GambleEntry.KindName(g.Kind), Format.Date(g.Date)),
                    Glyph = GambleEntry.KindGlyph(g.Kind), Open = new GambleTarget(GambleEntry.KindName(g.Kind), g.Id), UpdatedAt = g.UpdatedAt
                }))),
        S<LibraryDoc>("Library",
            db => db.LibraryDocs.Select(d => new Raw(d.Id, d.Tags)).ToList(),
            (db, ids, _) => db.LibraryDocs.Where(d => ids.Contains(d.Id)).Select(d => new { d.Id, d.Title, d.UpdatedAt }).AsEnumerable()
                .Select(d => (d.Id, new Shown { Title = d.Title, Glyph = Glyphs.Document, Open = d.Id, UpdatedAt = d.UpdatedAt }))),
        S<CheatSheet>("Cheats",
            db => db.CheatSheets.Select(c => new Raw(c.Id, c.Tags)).ToList(),
            (db, ids, _) => db.CheatSheets.Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.Title, c.Description, c.Icon, c.Color, c.UpdatedAt }).AsEnumerable()
                .Select(c => (c.Id, new Shown
                {
                    Title = c.Title, Subtitle = Snip(c.Description, 80), Glyph = string.IsNullOrEmpty(c.Icon) ? Glyphs.CheatSheet : c.Icon, Open = c.Id, Color = c.Color,
                    UpdatedAt = c.UpdatedAt
                }))),
        S<Photo>("Photos",
            db => db.Photos.Select(p => new Raw(p.Id, p.Tags)).ToList(),
            (db, ids, _) => db.Photos.Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.Caption, p.FileName, p.TakenAt, p.UpdatedAt }).AsEnumerable()
                .Select(p => (p.Id, new Shown
                {
                    Title = string.IsNullOrWhiteSpace(p.Caption) ? First(p.FileName) ?? "Photo" : Snip(p.Caption, 70), Subtitle = Format.Date(p.TakenAt), Glyph = Glyphs.Photo,
                    Open = p.Id, UpdatedAt = p.UpdatedAt
                }))),
        S<Flashcard>("Flashcards",
            db => db.Flashcards.Select(c => new Raw(c.Id, c.Tags)).ToList(),
            (db, ids, _) =>
            {
                var decks = db.Decks.Select(d => new { d.Id, d.Name, d.Color }).ToList().ToDictionary(d => d.Id);
                return db.Flashcards.Where(c => ids.Contains(c.Id)).Select(c => new { c.Id, c.DeckId, c.Front, c.UpdatedAt }).AsEnumerable().Select(c =>
                {
                    decks.TryGetValue(c.DeckId, out var deck);
                    return (c.Id, new Shown
                    {
                        Title = Snip(c.Front, 70), Subtitle = deck?.Name ?? "", Glyph = Glyphs.Education, Open = new ItemRef(c.DeckId, c.Id), Color = deck?.Color,
                        UpdatedAt = c.UpdatedAt
                    });
                });
            }),
        S<Game>("Games",
            db => db.Games.Select(g => new Raw(g.Id, g.Tags)).ToList(),
            (db, ids, _) => db.Games.Where(g => ids.Contains(g.Id)).Select(g => new { g.Id, g.Title, g.Platform, g.Color, g.UpdatedAt }).AsEnumerable()
                .Select(g => (g.Id, new Shown { Title = g.Title, Subtitle = g.Platform, Glyph = Glyphs.Game, Open = g.Id, Color = g.Color, UpdatedAt = g.UpdatedAt }))),
        S<Book>("Reading",
            db => db.Books.Select(b => new Raw(b.Id, b.Tags)).ToList(),
            (db, ids, _) => db.Books.Where(b => ids.Contains(b.Id)).Select(b => new { b.Id, b.Title, b.Author, b.Color, b.UpdatedAt }).AsEnumerable()
                .Select(b => (b.Id, new Shown { Title = b.Title, Subtitle = b.Author, Glyph = Glyphs.Book, Open = b.Id, Color = b.Color, UpdatedAt = b.UpdatedAt }))),
        S<WatchItem>("Watching",
            db => db.WatchItems.Select(w => new Raw(w.Id, w.Tags)).ToList(),
            (db, ids, _) => db.WatchItems.Where(w => ids.Contains(w.Id)).Select(w => new { w.Id, w.Title, w.Kind, w.Year, w.Color, w.UpdatedAt }).AsEnumerable()
                .Select(w => (w.Id, new Shown
                {
                    Title = w.Title, Subtitle = Join(w.Kind == WatchKind.Show ? "Show" : "Movie", w.Year > 0 ? w.Year.ToString(CultureInfo.InvariantCulture) : null),
                    Glyph = Glyphs.Monitor, Open = w.Id, Color = w.Color, UpdatedAt = w.UpdatedAt
                }))),
        S<Sketch>("Sketch",
            db => db.Sketches.Select(s => new Raw(s.Id, s.Tags)).ToList(),
            (db, ids, _) => db.Sketches.Where(s => ids.Contains(s.Id)).Select(s => new { s.Id, s.Title, s.UpdatedAt }).AsEnumerable()
                .Select(s => (s.Id, new Shown { Title = s.Title, Glyph = Glyphs.Pen, Open = s.Id, UpdatedAt = s.UpdatedAt }))),
        S<Stock>("Stocks",
            db => db.Stocks.Select(s => new Raw(s.Id, s.Tags)).ToList(),
            (db, ids, _) => db.Stocks.Where(s => ids.Contains(s.Id)).Select(s => new { s.Id, s.Symbol, s.Name, s.UpdatedAt }).AsEnumerable()
                .Select(s => (s.Id, new Shown { Title = First(s.Name, s.Symbol) ?? "Stock", Subtitle = s.Symbol, Open = new StockTarget("", s.Id), UpdatedAt = s.UpdatedAt }))),
        S<StockTrade>("Stocks",
            db => db.StockTrades.Select(t => new Raw(t.Id, t.Tags)).ToList(),
            (db, ids, _) =>
            {
                var rows = db.StockTrades.Where(t => ids.Contains(t.Id)).Select(t => new { t.Id, t.StockId, t.Kind, t.Date, t.UpdatedAt }).ToList();
                var stockIds = rows.Where(t => t.StockId != null).Select(t => t.StockId!.Value).Distinct().ToList();
                var symbols = db.Stocks.Where(s => stockIds.Contains(s.Id)).Select(s => new { s.Id, s.Symbol }).ToList().ToDictionary(s => s.Id, s => s.Symbol);
                return rows.Select(t => (t.Id, new Shown
                {
                    Title = Join(StockTrade.KindName(t.Kind), t.StockId is int sid ? symbols.GetValueOrDefault(sid) : null).Replace(" · ", " "), Subtitle = Format.Date(t.Date),
                    Glyph = StockTrade.KindGlyph(t.Kind), Open = new StockTarget("Trades", TradeId: t.Id), UpdatedAt = t.UpdatedAt
                }));
            }),
        S<WorldPage>("Worlds",
            db => db.WorldPages.Select(p => new Raw(p.Id, p.Tags)).ToList(),
            (db, ids, _) =>
            {
                var worlds = db.Worlds.Select(w => new { w.Id, w.Name }).ToList().ToDictionary(w => w.Id, w => w.Name);
                return db.WorldPages.Where(p => ids.Contains(p.Id)).Select(p => new { p.Id, p.WorldId, p.Kind, p.Title, p.UpdatedAt }).AsEnumerable().Select(p =>
                {
                    var kind = WorldKinds.Of(p.Kind);
                    return (p.Id, new Shown
                    {
                        Title = p.Title, Subtitle = Join(kind.Name, worlds.GetValueOrDefault(p.WorldId)), Glyph = kind.Glyph, Open = $"page:{p.Id}", Color = kind.Color,
                        UpdatedAt = p.UpdatedAt
                    });
                });
            }),
        S<TrackerItem>("Collections",
            db => db.TrackerItems.Select(i => new Raw(i.Id, i.Tags)).ToList(),
            (db, ids, _) =>
            {
                var trackers = db.Trackers.Select(t => new { t.Id, t.Name, t.Color }).ToList().ToDictionary(t => t.Id);
                return db.TrackerItems.Where(i => ids.Contains(i.Id)).Select(i => new { i.Id, i.TrackerId, i.Title, i.UpdatedAt }).AsEnumerable().Select(i =>
                {
                    trackers.TryGetValue(i.TrackerId, out var tracker);
                    return (i.Id, new Shown
                    {
                        Title = i.Title, Subtitle = tracker?.Name ?? "", Glyph = Glyphs.Grid9, Open = new ItemRef(i.TrackerId, i.Id), Color = tracker?.Color, UpdatedAt = i.UpdatedAt
                    });
                });
            }),
    ];

    private static string ProjectStatusName(ProjectStatus status) => status switch
    {
        ProjectStatus.Idea => "Idea",
        ProjectStatus.Planning => "Planning",
        ProjectStatus.Active => "Active",
        ProjectStatus.OnHold => "On hold",
        _ => "Done"
    };

    /// <summary>The tabs a tag can be in (a key each), in the order they're listed.</summary>
    public static IReadOnlyList<string> TabKeys { get; } = Sources.Select(s => s.Tab).Distinct().ToList();
}

/// <summary>2.0.0: a tag shown anywhere opens its page, with everything that has it (Ctrl+click: beside the open tab).</summary>
public static class TagCommands
{
    public static IRelayCommand<object?> Open { get; } = new RelayCommand<object?>(tag =>
    {
        if (tag?.ToString() is { } name && TagService.KeyOf(name).Length > 0)
            App.Services.GetRequiredService<TagService>().RequestOpen(name, Keyboard.Modifiers == ModifierKeys.Control);
    });
}
