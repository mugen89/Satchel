using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using Microsoft.EntityFrameworkCore;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>A world on the shelf, with how many pages of each kind it has.</summary>
public sealed class WorldCard
{
    public required World World { get; init; }
    public int Pages { get; init; }
    public IReadOnlyList<(WorldKind Kind, int Count)> Counts { get; init; } = [];
    public bool HasDesign { get; init; }

    public string CountsText => Counts.Count == 0
        ? "No pages yet"
        : string.Join(" · ", Counts.Select(c => $"{c.Count} {(c.Count == 1 ? c.Kind.Name : c.Kind.Plural).ToLowerInvariant()}"));
}

/// <summary>
/// Worlds (1.5.6): reading and writing worlds, their pages and relations; the design document's template, the example world,
/// and a world exported to the Library as one document. Pages from the list don't carry their rich text or big picture, so
/// saves name the columns they write (<see cref="SaveAsync{T}"/>) — a list copy can never blank a page's text.
/// </summary>
public sealed class WorldService
{
    private readonly DataStore _store;

    public WorldService(DataStore store) => _store = store;

    public static readonly string[] PageColumns =
        [nameof(WorldPage.Title), nameof(WorldPage.Summary), nameof(WorldPage.Kind), nameof(WorldPage.FieldsJson), nameof(WorldPage.Tags), nameof(Entity.UpdatedAt)];
    public static readonly string[] BodyColumns = [nameof(WorldPage.Content), nameof(WorldPage.Text)];
    public static readonly string[] PictureColumns = [nameof(WorldPage.Picture), nameof(WorldPage.Thumb)];
    public static readonly string[] WorldColumns =
        [nameof(World.Name), nameof(World.Pitch), nameof(World.Genre), nameof(World.Color), nameof(World.Icon), nameof(Entity.UpdatedAt)];

    // ----- reading -----

    /// <summary>The shelf: every world (moved ones by their order, the rest newest first), its pages counted by kind.</summary>
    public Task<List<WorldCard>> ShelfAsync() => _store.RunAsync(db =>
    {
        var worlds = db.Worlds.ToList();
        var kinds = db.WorldPages.Select(p => new { p.WorldId, p.Kind }).ToList();
        return worlds.OrderBy(w => w.SortOrder).ThenByDescending(w => w.UpdatedAt).Select(w =>
        {
            var mine = kinds.Where(k => k.WorldId == w.Id).ToList();
            var content = mine.Where(k => k.Kind != WorldPageKind.Design).ToList();
            return new WorldCard
            {
                World = w,
                Pages = content.Count,
                HasDesign = mine.Count != content.Count,
                Counts = WorldKinds.All.Where(k => k.Kind != WorldPageKind.Design)
                    .Select(k => (k, content.Count(c => c.Kind == k.Kind))).Where(x => x.Item2 > 0).ToList()
            };
        }).ToList();
    });

    /// <summary>A world's pages for the cards: all but the rich text and the big picture (<see cref="BodyAsync"/> reads those).</summary>
    public Task<List<WorldPage>> PagesAsync(int worldId) => _store.RunAsync(db => db.WorldPages.Where(p => p.WorldId == worldId)
        .Select(p => new WorldPage
        {
            Id = p.Id, WorldId = p.WorldId, Kind = p.Kind, Title = p.Title, Summary = p.Summary, Text = p.Text, FieldsJson = p.FieldsJson,
            Tags = p.Tags, Thumb = p.Thumb, SortOrder = p.SortOrder, CreatedAt = p.CreatedAt, UpdatedAt = p.UpdatedAt, IsPrivate = p.IsPrivate
        }).ToList()
        .OrderBy(p => p.SortOrder).ThenBy(p => p.CreatedAt).ToList());

    /// <summary>A page's rich text and big picture.</summary>
    public Task<(string Content, byte[]? Picture)> BodyAsync(int pageId) => _store.RunAsync(db =>
        db.WorldPages.Where(p => p.Id == pageId).Select(p => new { p.Content, p.Picture }).ToList()
            .Select(x => (x.Content, x.Picture)).FirstOrDefault());

    /// <summary>The world a page is in (null: no such page, or it's hidden).</summary>
    public Task<int?> WorldOfAsync(int pageId) =>
        _store.RunAsync(db => db.WorldPages.Where(p => p.Id == pageId).Select(p => (int?)p.WorldId).FirstOrDefault());

    public Task<List<WorldRelation>> RelationsAsync(int worldId) =>
        _store.RunAsync(db => db.WorldRelations.Where(r => r.WorldId == worldId).ToList());

    // ----- writing -----

    /// <summary>Saves only these columns (a page from the list hasn't read its rich text or picture).</summary>
    public Task SaveAsync<T>(T entity, IEnumerable<string> columns) where T : Entity
    {
        var names = columns.Distinct().ToList();
        if (entity.Id == 0 || names.Count == 0) return Task.CompletedTask;
        return _store.RunAsync(db =>
        {
            db.Attach(entity);
            foreach (var name in names) db.Entry(entity).Property(name).IsModified = true;
            db.SaveChanges();
        });
    }

    /// <summary>A new world — with the game design document to fill in, unless asked not to.</summary>
    public async Task<World> CreateAsync(string name, bool designDocument = true)
    {
        var world = new World { Name = name.Trim() };
        await _store.AddAsync(world);
        if (designDocument) await AddDesignAsync(world);
        return world;
    }

    public async Task<WorldPage> AddDesignAsync(World world)
    {
        var (content, text) = WorldTemplates.DesignDocument(world.Pitch);
        var page = new WorldPage { WorldId = world.Id, Kind = WorldPageKind.Design, Title = "Game design document", Content = content, Text = text };
        await _store.AddAsync(page);
        return page;
    }

    public async Task<WorldPage> AddPageAsync(int worldId, WorldPageKind kind, string title = "", double sortOrder = 0)
    {
        var page = new WorldPage { WorldId = worldId, Kind = kind, Title = title, SortOrder = sortOrder };
        await _store.AddAsync(page);
        return page;
    }

    public async Task<WorldRelation> AddRelationAsync(int worldId, int fromId, int toId, string label)
    {
        var relation = new WorldRelation { WorldId = worldId, FromId = fromId, ToId = toId, Label = label.Trim() };
        await _store.AddAsync(relation);
        return relation;
    }

    public Task DeleteRelationAsync(WorldRelation relation) =>
        _store.RunAsync(db => db.WorldRelations.IgnoreQueryFilters().Where(r => r.Id == relation.Id).ExecuteDelete());

    /// <summary>Deletes a page and its relations; returns them whole, for Undo.</summary>
    public Task<(WorldPage Page, List<WorldRelation> Relations)> DeletePageAsync(WorldPage page) => _store.BinAsync(page, db =>
    {
        var whole = db.WorldPages.IgnoreQueryFilters().AsNoTracking().FirstOrDefault(p => p.Id == page.Id) ?? page;
        var relations = db.WorldRelations.IgnoreQueryFilters().AsNoTracking().Where(r => r.FromId == page.Id || r.ToId == page.Id).ToList();
        db.WorldRelations.IgnoreQueryFilters().Where(r => r.FromId == page.Id || r.ToId == page.Id).ExecuteDelete();
        db.WorldPages.IgnoreQueryFilters().Where(p => p.Id == page.Id).ExecuteDelete();
        return (whole, relations);
    });

    /// <summary>Undo: the page back with its id (so links to it work again) and its relations.</summary>
    public Task RestorePageAsync(WorldPage page, List<WorldRelation> relations) => _store.RunAsync(db =>
    {
        db.WorldPages.Add(page);
        db.WorldRelations.AddRange(relations);
        db.SaveChanges();
    });

    /// <summary>Deletes a world with its pages and relations; returns them whole, for Undo.</summary>
    public Task<(World World, List<WorldPage> Pages, List<WorldRelation> Relations)> DeleteWorldAsync(World world) => _store.BinAsync(world, db =>
    {
        var whole = db.Worlds.IgnoreQueryFilters().AsNoTracking().FirstOrDefault(w => w.Id == world.Id) ?? world;
        var pages = db.WorldPages.IgnoreQueryFilters().AsNoTracking().Where(p => p.WorldId == world.Id).ToList();
        var relations = db.WorldRelations.IgnoreQueryFilters().AsNoTracking().Where(r => r.WorldId == world.Id).ToList();
        db.WorldRelations.IgnoreQueryFilters().Where(r => r.WorldId == world.Id).ExecuteDelete();
        db.WorldPages.IgnoreQueryFilters().Where(p => p.WorldId == world.Id).ExecuteDelete();
        db.Worlds.IgnoreQueryFilters().Where(w => w.Id == world.Id).ExecuteDelete();
        return (whole, pages, relations);
    });

    public Task RestoreWorldAsync(World world, List<WorldPage> pages, List<WorldRelation> relations) => _store.RunAsync(db =>
    {
        db.Worlds.Add(world);
        db.SaveChanges();
        db.WorldPages.AddRange(pages);
        db.WorldRelations.AddRange(relations);
        db.SaveChanges();
    });

    // ----- the example -----

    /// <summary>A small made-up world to look around in: a design document, characters, places, an item, a faction, a
    /// creature, lore and a quest, linked with [[ and with relations.</summary>
    public async Task<World> CreateExampleAsync()
    {
        var world = new World
        {
            Name = "Lanterns of Vell", Genre = "Cozy adventure", Color = "amber", Icon = Glyphs.Lightbulb,
            Pitch = "A cozy exploration game about relighting the lanterns of a sleeping island town before the long night."
        };
        await _store.AddAsync(world);
        var design = await AddDesignAsync(world);
        var order = 0;
        async Task<WorldPage> Add(WorldPageKind kind, string title, string summary, params (string Name, string Value)[] fields)
        {
            var page = new WorldPage { WorldId = world.Id, Kind = kind, Title = title, Summary = summary, SortOrder = order++ };
            foreach (var (name, value) in fields) page.SetField(name, value);
            await _store.AddAsync(page);
            return page;
        }
        var wren = await Add(WorldPageKind.Character, "Wren", "The lamplighter's apprentice",
            ("Role", "Hero"), ("Species", "Human"), ("Age", "14"), ("Goal", "Relight every lantern before the long night"),
            ("Flaw", "Afraid of the dark water"), ("Look", "An oilskin coat and a hook too big for her"));
        var tamsin = await Add(WorldPageKind.Character, "Old Tamsin", "The last lamplighter",
            ("Role", "Mentor"), ("Species", "Human"), ("Age", "71"), ("Goal", "See the town lit once more"), ("Flaw", "Won't speak of the lighthouse"));
        var harbour = await Add(WorldPageKind.Place, "Vell Harbour", "An island town of four hundred lanterns",
            ("Type", "Island town"), ("Climate", "Damp and windy"), ("Who lives there", "Fisherfolk and lamplighters"), ("Known for", "Its lanterns"));
        var lighthouse = await Add(WorldPageKind.Place, "The Drowned Lighthouse", "Where the first lantern burned",
            ("Type", "Ruin"), ("Located in", "Off Vell Harbour"), ("Known for", "The first lantern"));
        var jar = await Add(WorldPageKind.Item, "Ember jar", "Carries a flame from one lantern to the next",
            ("Type", "Tool"), ("Rarity", "One of a kind"), ("Effect", "Keeps a flame alive in wind and rain"), ("Owner", "Wren"));
        var guild = await Add(WorldPageKind.Faction, "Lamplighters' Guild", "Keepers of the lights, two members left",
            ("Leader", "Old Tamsin"), ("Goal", "Keep the lights burning"), ("Base", "Vell Harbour"));
        var hush = await Add(WorldPageKind.Creature, "The Hush", "A sea fog that eats light",
            ("Habitat", "Sea fog"), ("Danger", "Puts lanterns out"), ("Weakness", "Ember light"), ("Behaviour", "Drifts in at dusk and follows the tide"));
        var night = await Add(WorldPageKind.Lore, "The Long Night", "Once a century the sun stays down for a week",
            ("Era", "Every hundred years"), ("Kind", "Legend"), ("True or myth?", "Both"));
        var quest = await Add(WorldPageKind.Quest, "Light the first lantern", "The tutorial: the harbour's own lantern",
            ("Given by", "Old Tamsin"), ("Goal", "Relight the harbour lantern"), ("Reward", "The Ember jar"), ("Where", "Vell Harbour"));

        object L(WorldPage p) => (p.Title, LinkService.UriOf("page", p.Id));
        void Body(WorldPage p, params object[] parts) => (p.Content, p.Text) = WorldTemplates.Rich(parts);
        Body(wren, "Apprentice to ", L(tamsin), ". She carries the ", L(jar), " through the lanes of ", L(harbour),
            " and keeps away from the water, where ", L(hush), " gathers at dusk.");
        Body(tamsin, "Kept the lights of ", L(harbour), " for fifty years and leads what is left of the ", L(guild),
            ". She was there the night the ", L(lighthouse), " went dark.");
        Body(hush, "Rises from the sea when ", L(night), " comes. Every lantern it reaches goes out; only the ", L(jar), "'s ember holds.");
        Body(quest, L(tamsin), " shows ", L(wren), " how to relight the harbour's own lantern — the player's first hour.");
        Body(night, "The town's oldest story: the lights must be lit before it, or ", L(hush), " keeps them out for good.");
        foreach (var p in new[] { wren, tamsin, hush, quest, night })
            await SaveAsync(p, BodyColumns);

        var relations = new (WorldPage From, string Label, WorldPage To)[]
        {
            (wren, "apprentice of", tamsin), (wren, "lives in", harbour), (wren, "owns", jar), (tamsin, "leads", guild),
            (guild, "based in", harbour), (hush, "haunts", lighthouse), (hush, "part of", night), (quest, "happens in", harbour),
            (lighthouse, "part of", harbour)
        };
        foreach (var (from, label, to) in relations) await AddRelationAsync(world.Id, from.Id, to.Id, label);

        // the design document, started
        var (content, text) = WorldTemplates.DesignDocument(world.Pitch, (wren.Title, LinkService.UriOf("page", wren.Id)), (harbour.Title, LinkService.UriOf("page", harbour.Id)));
        design.Content = content;
        design.Text = text;
        await SaveAsync(design, BodyColumns);
        return world;
    }

    // ----- the Library -----

    /// <summary>The world as one Library document in a "Worlds" folder: the design document, then the pages by kind with their
    /// details, pictures, relations and text. Exporting again updates the same document. Returns its id.</summary>
    public async Task<int> ExportAsync(World world)
    {
        var (pages, relations) = await _store.RunAsync(db =>
            (db.WorldPages.Where(p => p.WorldId == world.Id).ToList(), db.WorldRelations.Where(r => r.WorldId == world.Id).ToList()));
        var assets = new List<DocAsset>();
        var markdown = WorldExport.ToMarkdown(world, pages, relations, assets);
        int? previous = world.ExportDocId;
        var id = await _store.RunAsync(db =>
        {
            var folder = db.LibraryFolders.ToList().FirstOrDefault(f => f.ParentId == null && string.Equals(f.Name.Trim(), "Worlds", StringComparison.OrdinalIgnoreCase));
            if (folder == null)
            {
                folder = new LibraryFolder { Name = "Worlds" };
                db.LibraryFolders.Add(folder);
                db.SaveChanges();
            }
            // tracked: the context reads without tracking by default, and an untracked document's changes would never be saved
            var doc = previous is int docId ? db.LibraryDocs.AsTracking().FirstOrDefault(d => d.Id == docId) : null;
            if (doc == null)
            {
                doc = new LibraryDoc { FolderId = folder.Id, Collection = "Worlds" };
                db.LibraryDocs.Add(doc);
            }
            doc.Title = world.DisplayName;
            doc.Markdown = markdown;
            doc.UpdatedAt = DateTime.Now;
            db.SaveChanges();
            db.DocAssets.Where(a => a.DocId == doc.Id).ExecuteDelete();
            foreach (var a in assets) a.DocId = doc.Id;
            db.DocAssets.AddRange(assets);
            db.SaveChanges();
            db.Worlds.Where(w => w.Id == world.Id).ExecuteUpdate(s => s.SetProperty(w => w.ExportDocId, doc.Id));
            return doc.Id;
        });
        world.ExportDocId = id;
        return id;
    }
}

/// <summary>The design document's template, and rich text built in code.</summary>
public static class WorldTemplates
{
    /// <summary>Rich text from pieces: strings are text, (text, uri) pairs are links.</summary>
    public static (string Content, string Text) Rich(params object[] parts)
    {
        var doc = new FlowDocument();
        var p = new Paragraph();
        foreach (var part in parts)
        {
            if (part is (string text, string uri)) p.Inlines.Add(new Hyperlink(new Run(text)) { NavigateUri = new Uri(uri) });
            else p.Inlines.Add(new Run(part?.ToString() ?? ""));
        }
        doc.Blocks.Add(p);
        return RichTextEditor.SerializeDocument(doc);
    }

    /// <summary>The game design document: a heading per part with a question to answer, and the milestones as a checklist.
    /// <paramref name="mentions"/> (title, uri) are linked from "World and story".</summary>
    public static (string Content, string Text) DesignDocument(string? pitch, params (string Title, string Uri)[] mentions)
    {
        var doc = new FlowDocument();
        void Heading(string text) => doc.Blocks.Add(new Paragraph(new Run(text)) { FontSize = 19, FontWeight = FontWeights.SemiBold });
        void Ask(string text) => doc.Blocks.Add(new Paragraph(new Italic(new Run(text))));
        void Line(string text) => doc.Blocks.Add(new Paragraph(new Run(text)));

        Heading("The game in one breath");
        Ask("What is it, who is it for, and why will they love it?");
        if (!string.IsNullOrWhiteSpace(pitch)) Line(pitch.Trim());
        Heading("Pillars");
        Ask("Three ideas every decision is checked against.");
        Heading("Core loop");
        Ask("What does the player do every 30 seconds? Every 10 minutes? Every session?");
        Heading("Mechanics and controls");
        Ask("The verbs — move, jump, build, trade… — and how each one feels.");
        Heading("Progression and rewards");
        Ask("What gets better, what opens up, and why come back tomorrow?");
        Heading("World and story");
        Ask("The setting in a few lines. Characters, places and lore have their own pages — type [[ to link them here.");
        if (mentions.Length > 0)
        {
            var p = new Paragraph(new Run("Start with "));
            for (int i = 0; i < mentions.Length; i++)
            {
                if (i > 0) p.Inlines.Add(new Run(i == mentions.Length - 1 ? " and " : ", "));
                p.Inlines.Add(new Hyperlink(new Run(mentions[i].Title)) { NavigateUri = new Uri(mentions[i].Uri) });
            }
            p.Inlines.Add(new Run("."));
            doc.Blocks.Add(p);
        }
        Heading("Levels and places");
        Ask("Where the game happens, and in what order.");
        Heading("Art direction");
        Ask("Mood, colours, references.");
        Heading("Sound and music");
        Ask("What it sounds like, and when the music changes.");
        Heading("Interface");
        Ask("What's on the screen, the menus, accessibility.");
        Heading("Platforms and audience");
        Ask("Where it runs, who plays it, how long a session lasts.");
        Heading("Business model");
        Ask("Bought once, free with extras, a demo first…");
        Heading("Scope and milestones");
        foreach (var step in new[] { "Prototype the core loop", "First playable", "Vertical slice", "Content complete", "Release" })
            doc.Blocks.Add(RichTextEditor.CheckItem(step, false));
        Heading("Open questions");
        Ask("What isn't decided yet.");
        return RichTextEditor.SerializeDocument(doc);
    }
}

/// <summary>Rich text (the editor's format) as Markdown: headings, bold and italic, links, lists and checklist lines.</summary>
public static class RichMarkdown
{
    /// <param name="heading">The level the text's big headings become (its smaller ones one below).</param>
    public static string FromRich(string? content, int heading = 2)
    {
        if (string.IsNullOrWhiteSpace(content)) return "";
        var doc = RichTextEditor.LoadDocument(content);
        var sb = new StringBuilder();
        foreach (var block in doc.Blocks) Block(sb, block, heading, 0);
        return Regex.Replace(sb.ToString().Replace("\r\n", "\n"), @"\n{3,}", "\n\n").Trim();
    }

    private static void Block(StringBuilder sb, Block block, int heading, int depth)
    {
        switch (block)
        {
            case Paragraph p:
            {
                var text = Inlines(p.Inlines).TrimEnd();
                var plain = new TextRange(p.ContentStart, p.ContentEnd).Text.Trim();
                if (plain.Length == 0) { sb.Append('\n'); return; }
                var size = p.ReadLocalValue(TextElement.FontSizeProperty) is double s ? s : 0;
                if (size >= 22 || size >= 17)
                {
                    var level = Math.Min(6, size >= 22 ? heading : heading + 1);
                    sb.Append(new string('#', level)).Append(' ').Append(Unstyled(plain)).Append("\n\n");
                }
                else if (plain.StartsWith('☐') || plain.StartsWith('☑'))
                {
                    var indent = (int)Math.Round(p.Margin.Left / 24);
                    var item = Regex.Replace(text.TrimStart(), "^[☐☑]\\s*", "");
                    sb.Append(new string(' ', indent * 2)).Append(plain.StartsWith('☑') ? "- [x] " : "- [ ] ").Append(item).Append('\n');
                }
                else sb.Append(text.Trim()).Append("\n\n");
                break;
            }
            case List list:
            {
                int n = list.StartIndex;
                foreach (var item in list.ListItems)
                {
                    bool first = true;
                    foreach (var b in item.Blocks)
                    {
                        if (b is List nested) { Block(sb, nested, heading, depth + 1); continue; }
                        var text = b is Paragraph para ? Inlines(para.Inlines).Trim() : "";
                        var marker = list.MarkerStyle == TextMarkerStyle.Decimal ? $"{n++}. " : "- ";
                        sb.Append(new string(' ', depth * 2)).Append(first ? marker : new string(' ', marker.Length)).Append(text).Append('\n');
                        first = false;
                    }
                }
                if (depth == 0) sb.Append('\n');
                break;
            }
            case Section section:
                foreach (var b in section.Blocks) Block(sb, b, heading, depth);
                break;
            case Table table:
                foreach (var group in table.RowGroups)
                    foreach (var row in group.Rows)
                        sb.Append("| ").Append(string.Join(" | ", row.Cells.Select(c => new TextRange(c.ContentStart, c.ContentEnd).Text.Trim().Replace("|", "\\|")))).Append(" |\n");
                sb.Append('\n');
                break;
        }
    }

    private static string Inlines(InlineCollection inlines)
    {
        var sb = new StringBuilder();
        foreach (var inline in inlines) Inline(sb, inline);
        return sb.ToString();
    }

    private static void Inline(StringBuilder sb, Inline inline)
    {
        switch (inline)
        {
            case Hyperlink link when link.NavigateUri != null:
                sb.Append('[').Append(Escape(new TextRange(link.ContentStart, link.ContentEnd).Text)).Append("](").Append(link.NavigateUri.OriginalString).Append(')');
                break;
            case Run run:
                sb.Append(Styled(Escape(run.Text), run));
                break;
            case Span span:
            {
                var inner = new StringBuilder();
                foreach (var i in span.Inlines) Inline(inner, i);
                sb.Append(Styled(inner.ToString(), span));
                break;
            }
            case LineBreak:
                sb.Append("  \n");
                break;
        }
    }

    /// <summary>Bold and italic marks around the words (spaces stay outside them).</summary>
    private static string Styled(string text, TextElement element)
    {
        var core = text.Trim();
        if (core.Length == 0) return text;
        bool bold = element is Bold || (element.ReadLocalValue(TextElement.FontWeightProperty) is FontWeight w && w.ToOpenTypeWeight() >= 600);
        bool italic = element is Italic || (element.ReadLocalValue(TextElement.FontStyleProperty) is FontStyle st && st == FontStyles.Italic);
        if (bold) core = "**" + core + "**";
        if (italic) core = "*" + core + "*";
        return text[..(text.Length - text.TrimStart().Length)] + core + text[text.TrimEnd().Length..];
    }

    private static string Escape(string text) => text.Replace("\\", "\\\\").Replace("*", "\\*").Replace("_", "\\_");

    private static string Unstyled(string text) => Escape(text);
}

/// <summary>A world written out as Markdown (for the Library).</summary>
public static class WorldExport
{
    public static string ToMarkdown(World world, IReadOnlyList<WorldPage> pages, IReadOnlyList<WorldRelation> relations, List<DocAsset> assets)
    {
        var sb = new StringBuilder();
        sb.Append("# ").Append(world.DisplayName).Append("\n\n");
        if (!string.IsNullOrWhiteSpace(world.Pitch)) sb.Append('*').Append(world.Pitch.Trim()).Append("*\n\n");
        if (!string.IsNullOrWhiteSpace(world.Genre)) sb.Append("**Genre:** ").Append(world.Genre.Trim()).Append("\n\n");
        var byId = pages.ToDictionary(p => p.Id);
        string Link(WorldPage p) => $"[{p.DisplayTitle}]({LinkService.UriOf("page", p.Id)})";

        foreach (var design in pages.Where(p => p.Kind == WorldPageKind.Design))
        {
            sb.Append("## ").Append(design.DisplayTitle).Append("\n\n");
            // its parts (the editor's smaller headings) come out one level under it
            sb.Append(RichMarkdown.FromRich(design.Content, 2)).Append("\n\n");
        }
        foreach (var kind in WorldKinds.All.Where(k => k.Kind != WorldPageKind.Design))
        {
            var mine = pages.Where(p => p.Kind == kind.Kind).OrderBy(p => p.SortOrder).ThenBy(p => p.CreatedAt).ToList();
            if (mine.Count == 0) continue;
            sb.Append("## ").Append(kind.Plural).Append("\n\n");
            foreach (var page in mine)
            {
                sb.Append("### ").Append(page.DisplayTitle).Append("\n\n");
                if (page.CardPicture is { Length: > 0 } picture)
                {
                    var name = $"{Slug(page.DisplayTitle)}-{page.Id}.png";
                    assets.Add(new DocAsset { Name = name, Data = ImageService.Resize(page.Picture ?? picture, 480, photo: true) ?? picture });
                    sb.Append("![").Append(page.DisplayTitle).Append("](").Append(name).Append(")\n\n");
                }
                if (!string.IsNullOrWhiteSpace(page.Summary)) sb.Append('*').Append(page.Summary.Trim()).Append("*\n\n");
                var values = page.Fields;
                var filled = page.Info.Fields.Where(f => values.TryGetValue(f, out var v) && !string.IsNullOrWhiteSpace(v)).ToList();
                foreach (var f in filled) sb.Append("- **").Append(f).Append(":** ").Append(values[f].Trim()).Append('\n');
                if (filled.Count > 0) sb.Append('\n');
                var rel = relations.Where(r => (r.FromId == page.Id || r.ToId == page.Id) && byId.ContainsKey(r.FromId) && byId.ContainsKey(r.ToId)).ToList();
                if (rel.Count > 0)
                {
                    sb.Append("**Relations:** ").Append(string.Join("; ", rel.Select(r => r.FromId == page.Id
                        ? $"{r.Label} {Link(byId[r.ToId])}"
                        : $"{Link(byId[r.FromId])} {r.Label} {page.DisplayTitle}"))).Append("\n\n");
                }
                var body = RichMarkdown.FromRich(page.Content, 4);
                if (body.Length > 0) sb.Append(body).Append("\n\n");
            }
        }
        return Regex.Replace(sb.ToString(), @"\n{3,}", "\n\n").TrimEnd() + "\n";
    }

    private static string Slug(string text)
    {
        var slug = Regex.Replace(text.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        return slug.Length == 0 ? "picture" : slug.Length > 40 ? slug[..40] : slug;
    }
}
