using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>
/// 2.0.0: what the things pinned to the sidebar are called now, read from the database once Satchel is unlocked. Private
/// items stay hidden while private items are hidden (the database's own filter), and a pin whose item was deleted for good
/// is let go.
/// </summary>
public sealed class PinService(DataStore store)
{
    /// <summary>A pin's item as it is now. Trashed: in the trash (the pin waits, hidden, in case it comes back).</summary>
    public sealed record Found(SidebarPin Pin, string Title, string Glyph, string? ColorKey, bool Trashed);

    public sealed record Result(IReadOnlyDictionary<SidebarPin, Found> Found, IReadOnlyList<SidebarPin> Gone);

    /// <summary>The pins' items as they are now, and the pins whose item is gone for good.</summary>
    public Task<Result> ResolveAsync(IReadOnlyList<SidebarPin> pins) => store.RunAsync(db =>
    {
        var found = new Dictionary<SidebarPin, Found>();
        List<int> Ids(string kind) => pins.Where(p => p.Kind == kind).Select(p => p.Id).Distinct().ToList();
        void Add(string kind, int id, string title, string? glyph, string? color, bool trashed = false)
        {
            var pin = new SidebarPin(kind, id);
            found[pin] = new Found(pin, string.IsNullOrWhiteSpace(title) ? "Untitled" : title.Trim(), string.IsNullOrEmpty(glyph) ? pin.Glyph : glyph,
                string.IsNullOrWhiteSpace(color) ? null : color, trashed);
        }

        // only what the sidebar shows is read (a note's text stays where it is); a note's colour tints its card, not an icon
        if (Ids(SidebarPin.Note) is { Count: > 0 } notes)
            foreach (var n in db.Notes.AsNoTracking().Where(n => notes.Contains(n.Id))
                         .Select(n => new { n.Id, n.Title, n.Type, n.JournalDate, n.IsTrashed }).ToList())
            {
                var shown = new Note { Title = n.Title, Type = n.Type, JournalDate = n.JournalDate };
                Add(SidebarPin.Note, n.Id, shown.DisplayTitle, shown.TypeGlyph, null, n.IsTrashed);
            }
        if (Ids(SidebarPin.Board) is { Count: > 0 } boards)
            foreach (var b in db.Boards.AsNoTracking().Where(b => boards.Contains(b.Id)).Select(b => new { b.Id, b.Name }).ToList())
                Add(SidebarPin.Board, b.Id, b.Name, null, null);
        if (Ids(SidebarPin.Sheet) is { Count: > 0 } sheets)
            foreach (var s in db.Spreadsheets.AsNoTracking().Where(s => sheets.Contains(s.Id)).Select(s => new { s.Id, s.Title }).ToList())
                Add(SidebarPin.Sheet, s.Id, s.Title, null, null);
        if (Ids(SidebarPin.Playlist) is { Count: > 0 } lists)
            foreach (var p in db.MusicPlaylists.AsNoTracking().Where(p => lists.Contains(p.Id)).Select(p => new { p.Id, p.Name, p.Color }).ToList())
                Add(SidebarPin.Playlist, p.Id, p.Name, null, p.Color);
        if (Ids(SidebarPin.Project) is { Count: > 0 } projects)
            foreach (var p in db.Projects.AsNoTracking().Where(p => projects.Contains(p.Id)).Select(p => new { p.Id, p.Name, p.Icon, p.Color }).ToList())
                Add(SidebarPin.Project, p.Id, p.Name, p.Icon, p.Color);
        if (Ids(SidebarPin.Cheat) is { Count: > 0 } cheats)
            foreach (var c in db.CheatSheets.AsNoTracking().Where(c => cheats.Contains(c.Id)).Select(c => new { c.Id, c.Title, c.Icon, c.Color }).ToList())
                Add(SidebarPin.Cheat, c.Id, string.IsNullOrWhiteSpace(c.Title) ? "Untitled sheet" : c.Title, c.Icon, c.Color);
        // a tag (2.0.0): its name is shown while something to be seen has it — with private items hidden, a tag only private
        // things have stays out of the sidebar, as they do
        if (Ids(SidebarPin.Tag) is { Count: > 0 } tags)
        {
            var rows = db.TagInfos.AsNoTracking().Where(t => tags.Contains(t.Id)).Select(t => new { t.Id, t.Name }).ToList();
            var seen = db.ShowPrivate ? null : TagService.VisibleKeys(db);
            foreach (var t in rows)
                if (seen == null || seen.Contains(TagService.KeyOf(t.Name))) Add(SidebarPin.Tag, t.Id, "#" + TagService.Clean(t.Name), Glyphs.Tag, null);
        }

        // not found: hidden (private, or its tab private, while private items are hidden), or deleted for good — only the
        // ids are read
        var gone = new List<SidebarPin>();
        foreach (var group in pins.Where(p => !found.ContainsKey(p)).GroupBy(p => p.Kind))
        {
            var ids = group.Select(p => p.Id).ToList();
            var there = group.Key switch
            {
                SidebarPin.Note => db.Notes.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).Select(x => x.Id).ToList(),
                SidebarPin.Board => db.Boards.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).Select(x => x.Id).ToList(),
                SidebarPin.Sheet => db.Spreadsheets.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).Select(x => x.Id).ToList(),
                SidebarPin.Playlist => db.MusicPlaylists.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).Select(x => x.Id).ToList(),
                SidebarPin.Project => db.Projects.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).Select(x => x.Id).ToList(),
                SidebarPin.Cheat => db.CheatSheets.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).Select(x => x.Id).ToList(),
                SidebarPin.Tag => db.TagInfos.IgnoreQueryFilters().Where(x => ids.Contains(x.Id)).Select(x => x.Id).ToList(),
                _ => ids, // a kind this version doesn't know (pinned by a newer one): kept, not shown
            };
            var missing = group.Where(p => !there.Contains(p.Id)).ToList();
            // 2.0.0: in Recently deleted it can come back — the pin waits, hidden, until it does (or goes for good)
            if (missing.Count > 0 && BinType(group.Key) is { } type)
            {
                var binned = db.BinEntries.IgnoreQueryFilters().Where(e => e.ItemType == type).Select(e => e.ItemIds).ToList();
                missing.RemoveAll(p => binned.Any(ids => ids.Contains("," + p.Id + ",", StringComparison.Ordinal)));
            }
            gone.AddRange(missing);
        }
        return new Result(found, gone);
    });

    /// <summary>What "Recently deleted" calls a pin's kind (notes have their own trash).</summary>
    private static string? BinType(string kind) => kind switch
    {
        SidebarPin.Board => nameof(Board),
        SidebarPin.Sheet => nameof(Spreadsheet),
        SidebarPin.Playlist => nameof(MusicPlaylist),
        SidebarPin.Project => nameof(Project),
        SidebarPin.Cheat => nameof(CheatSheet),
        SidebarPin.Tag => nameof(TagInfo),
        _ => null
    };
}
