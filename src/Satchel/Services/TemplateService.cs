using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Documents;
using Microsoft.EntityFrameworkCore;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>2.0.0: a template to pick: a ready-made one (<see cref="ReadyKey"/>) or one of your own (<see cref="Item"/>).</summary>
public sealed record TemplateChoice(string Kind, string Name, string Summary, string Glyph, TemplateItem? Item, string? ReadyKey)
{
    public bool IsYours => Item != null;
}

/// <summary>
/// 2.0.0: templates for notes, projects and boards — ready-made ones (a weekly review, a game idea, a trip plan, meeting
/// notes…) and your own ("Save as a template"). Using one makes a new note, project (with its milestones, tasks, notes and
/// board) or board; in its words {date}, {weekday}, {week}, {month}, {year} and {time} become today's.
/// </summary>
public sealed class TemplateService
{
    public const string NoteKind = "note", ProjectKind = "project", BoardKind = "board";

    private readonly DataStore _store;

    public TemplateService(DataStore store) => _store = store;

    /// <summary>The tab a kind of template belongs to (its key).</summary>
    public static string TabOf(string kind) => kind switch { ProjectKind => "Projects", BoardKind => "Board", _ => "Notes" };

    public static string GlyphOf(string kind) => kind switch { ProjectKind => Glyphs.Projects, BoardKind => Glyphs.Tiles, _ => Glyphs.Notes };

    // ===== the words that become today's =====

    /// <summary>{date}, {weekday}, {week}, {month}, {year} and {time} as they are just now.</summary>
    public static string Fill(string? text, DateTime now)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains('{')) return text ?? "";
        return text
            .Replace("{date}", Format.Date(now), StringComparison.OrdinalIgnoreCase)
            .Replace("{weekday}", now.ToString("dddd", CultureInfo.CurrentCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{week}", ISOWeek.GetWeekOfYear(now).ToString(CultureInfo.CurrentCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{month}", now.ToString("MMMM", CultureInfo.CurrentCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{year}", now.Year.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{time}", Format.Time(now), StringComparison.OrdinalIgnoreCase);
    }

    // ===== listing =====

    /// <summary>The ready-made ones of a kind first, then yours (the last used first).</summary>
    public async Task<List<TemplateChoice>> ListAsync(string kind)
    {
        var yours = await _store.RunAsync(db => db.TemplateItems.AsNoTracking().Where(t => t.Kind == kind).ToList());
        var list = ReadyMade.Where(r => r.Kind == kind).Select(r => new TemplateChoice(kind, r.Name, r.Summary, r.Glyph, null, r.Key)).ToList();
        list.AddRange(yours.OrderByDescending(t => t.LastUsedAt ?? t.CreatedAt).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(t => new TemplateChoice(kind, t.Name, t.Summary, GlyphOf(kind), t, null)));
        return list;
    }

    /// <summary>A ready-made one by its key ("note-weekly").</summary>
    public static TemplateChoice? ReadyChoice(string key) =>
        ReadyMade.FirstOrDefault(r => r.Key == key) is { } r ? new TemplateChoice(r.Kind, r.Name, r.Summary, r.Glyph, null, r.Key) : null;

    private static T Body<T>(TemplateChoice choice) where T : class, new()
    {
        if (choice.Item is { } item)
        {
            try { return JsonSerializer.Deserialize<T>(item.Body) ?? new T(); }
            catch (JsonException) { return new T(); }
        }
        return ReadyMade.First(r => r.Key == choice.ReadyKey).Body() as T ?? new T();
    }

    /// <summary>One of yours was used: it comes first next time.</summary>
    private Task UsedAsync(TemplateChoice choice)
    {
        if (choice.Item is not { } item) return Task.CompletedTask;
        int id = item.Id;
        return _store.RunAsync(db => db.TemplateItems.Where(t => t.Id == id)
            .ExecuteUpdate(u => u.SetProperty(t => t.UseCount, t => t.UseCount + 1).SetProperty(t => t.LastUsedAt, DateTime.Now)));
    }

    // ===== using one =====

    /// <summary>
    /// A new note from it (not saved yet: the Notes tab adds it where it belongs). Call on the UI thread (rich text). From a
    /// private template (saved from a private note) it's private too.
    /// </summary>
    public Note MakeNote(TemplateChoice choice, DateTime? now = null)
    {
        var note = MakeNote(Body<TemplateNote>(choice), now ?? DateTime.Now);
        note.IsPrivate = choice.Item?.IsPrivate == true;
        _ = UsedQuietlyAsync(choice);
        return note;
    }

    private async Task UsedQuietlyAsync(TemplateChoice choice)
    {
        try { await UsedAsync(choice); }
        catch (Exception ex) { App.Log("Templates: noting a use", ex); }
    }

    private static Note MakeNote(TemplateNote body, DateTime now)
    {
        var note = new Note
        {
            Type = body.Type,
            Title = Fill(body.Title, now),
            Tags = body.Tags,
            Color = string.IsNullOrWhiteSpace(body.Color) ? "default" : body.Color,
            Language = body.Type == NoteType.Code ? body.Language ?? "Plain text" : body.Language,
            JournalDate = body.Type == NoteType.Journal ? now.Date : null
        };
        switch (body.Type)
        {
            case NoteType.Checklist or NoteType.List:
            {
                var items = body.Markup.Length > 0 ? ChecklistTree.Parse(Fill(body.Markup, now)) : Note.ParseItems(body.Content);
                foreach (var item in items)
                {
                    item.Text = Fill(item.Text, now);
                    item.IsChecked = false;
                }
                note.Content = Note.SerializeItems(items);
                note.PlainText = string.Join("\n", items.Select(i => i.Text));
                break;
            }
            case NoteType.Code:
                note.Content = Fill(body.Content, now);
                note.PlainText = note.Content;
                break;
            default:
            {
                var (content, plain) = body.Markup.Length > 0 ? Rich(Fill(body.Markup, now)) : FillRich(body.Content, now);
                note.Content = content;
                note.PlainText = plain;
                break;
            }
        }
        return note;
    }

    /// <summary>A new project from it, named so, with its own task list, notebook and board, started today. Call on the UI thread.</summary>
    public async Task<Project> MakeProjectAsync(TemplateChoice choice, string name, DateTime? now = null)
    {
        var at = now ?? DateTime.Now;
        var today = at.Date;
        var body = Body<TemplateProject>(choice);
        bool isPrivate = choice.Item?.IsPrivate == true;
        // (made here, on the UI thread: rich text needs it; the database work runs on a worker)
        var notes = body.Notes.Select(n => MakeNote(n, at)).ToList();
        var stickies = body.Board == null ? [] : MakeStickies(body.Board, at);
        var color = Palettes.Tags.Any(c => c.Key == body.Color) ? body.Color : Palettes.Tags[Random.Shared.Next(Math.Min(8, Palettes.Tags.Count))].Key;
        var project = await _store.RunAsync(db =>
        {
            // (a private project's list, notebook and board are private with it, as marking one private does)
            var list = new TaskList { Name = name, Color = color, Icon = Glyphs.Flag, SortOrder = 1000, IsPrivate = isPrivate };
            var notebook = new Notebook { Name = name, Color = color, SortOrder = 1000, IsPrivate = isPrivate };
            var board = new Board
            {
                Name = name, SortOrder = 1000, Background = body.Board?.Background ?? "dots", Style = body.Board?.Style ?? "", IsPrivate = isPrivate
            };
            db.AddRange(list, notebook, board);
            db.SaveChanges();
            var made = new Project
            {
                Name = name,
                Description = Fill(body.Description, at),
                Tags = body.Tags,
                Color = color,
                Icon = string.IsNullOrEmpty(body.Icon) ? Glyphs.Lightbulb : body.Icon,
                Status = ProjectStatus.Planning,
                StartDate = today,
                TaskListId = list.Id,
                NotebookId = notebook.Id,
                BoardId = board.Id,
                SortOrder = (db.Projects.IgnoreQueryFilters().Max(p => (double?)p.SortOrder) ?? -1) + 1,
                IsPrivate = isPrivate
            };
            db.Add(made);
            db.SaveChanges();
            int order = 0;
            foreach (var m in body.Milestones)
                db.Add(new Milestone { ProjectId = made.Id, Title = Fill(m.Title, at), DueDate = m.Days is int d ? today.AddDays(d) : null, SortOrder = order++ });
            order = 0;
            foreach (var t in body.Tasks) db.Add(MakeTask(t, list.Id, today, at, order++));
            order = 0;
            foreach (var n in notes)
            {
                n.NotebookId = notebook.Id;
                n.SortOrder = order++;
                db.Add(n);
            }
            db.SaveChanges();
            if (body.Board != null) AddStickies(db, board.Id, stickies, body.Board.Links);
            return made;
        });
        await UsedQuietlyAsync(choice);
        return project;
    }

    /// <summary>A new board from it, named so.</summary>
    public async Task<Board> MakeBoardAsync(TemplateChoice choice, string name, DateTime? now = null)
    {
        var at = now ?? DateTime.Now;
        var body = Body<TemplateBoard>(choice);
        var stickies = MakeStickies(body, at);
        var board = await _store.RunAsync(db =>
        {
            var made = new Board
            {
                Name = name, Background = string.IsNullOrEmpty(body.Background) ? "dots" : body.Background, Style = body.Style,
                SortOrder = (db.Boards.IgnoreQueryFilters().Max(b => (double?)b.SortOrder) ?? -1) + 1, IsPrivate = choice.Item?.IsPrivate == true
            };
            db.Add(made);
            db.SaveChanges();
            AddStickies(db, made.Id, stickies, body.Links);
            return made;
        });
        await UsedQuietlyAsync(choice);
        return board;
    }

    private static TaskItem MakeTask(TemplateTask t, int listId, DateTime today, DateTime now, int order) => new()
    {
        ListId = listId,
        Title = Fill(t.Title, now),
        Notes = Fill(t.Notes, now),
        Priority = t.Priority,
        Subtasks = Unticked(t.Subtasks),
        Tags = t.Tags,
        DueDate = t.Days is int d ? today.AddDays(d) : null,
        SortOrder = order
    };

    private static string Unticked(string subtasks)
    {
        if (string.IsNullOrWhiteSpace(subtasks)) return "";
        var items = TaskItem.ParseSubtasks(subtasks);
        foreach (var s in items) s.IsDone = false;
        return items.Count == 0 ? "" : TaskItem.SerializeSubtasks(items);
    }

    /// <summary>
    /// A board's notes as a template makes them (not saved yet). On the UI thread: rich text with {date} in it is rewritten (the
    /// rest is copied as it was; notes with only plain text get their rich text when the board first shows them).
    /// </summary>
    private static List<StickyNote> MakeStickies(TemplateBoard body, DateTime now) => body.Stickies.Select(s => new StickyNote
    {
        Kind = s.Kind, Text = Fill(s.Text, now),
        Content = s.Content.Length > 0 && s.Text.Contains('{') ? FillRich(s.Content, now).Content : s.Content,
        Url = s.Url, Caption = Fill(s.Caption, now), Subtitle = Fill(s.Subtitle, now), Color = string.IsNullOrEmpty(s.Color) ? "yellow" : s.Color,
        Pin = s.Pin, FontSize = s.FontSize, X = s.X, Y = s.Y, Width = s.Width, Height = s.Height, Rotation = s.Rotation, ZIndex = s.ZIndex
    }).ToList();

    private static void AddStickies(AppDbContext db, int boardId, List<StickyNote> made, List<TemplateLink> links)
    {
        foreach (var sticky in made)
        {
            sticky.BoardId = boardId;
            db.Add(sticky);
        }
        db.SaveChanges();
        foreach (var l in links)
        {
            if (l.From < 0 || l.To < 0 || l.From >= made.Count || l.To >= made.Count || l.From == l.To) continue;
            db.Add(new BoardLink { BoardId = boardId, FromId = made[l.From].Id, ToId = made[l.To].Id, Color = l.Color, Label = l.Label, Arrow = l.Arrow });
        }
        db.SaveChanges();
    }

    // ===== saving one =====

    /// <summary>A note as a template of yours (its ticks aren't kept). Private if the note is.</summary>
    public async Task<TemplateItem> SaveNoteAsync(Note note, string name)
    {
        var body = new TemplateNote
        {
            Type = note.Type, Title = note.Type == NoteType.Journal ? "" : note.Title, Content = note.Content, Tags = note.Tags, Color = note.Color, Language = note.Language
        };
        var kind = NotesKindName(note.Type);
        var first = Preview(note.PlainText);
        return await AddAsync(NoteKind, name, body, first.Length > 0 ? $"{kind} · {first}" : kind, note.IsPrivate);
    }

    /// <summary>A project as a template of yours: what it's about, its milestones and tasks (dates from its start), its notes and board.</summary>
    public async Task<TemplateItem> SaveProjectAsync(Project project, string name)
    {
        var (body, summary) = await _store.RunAsync(db =>
        {
            var start = (project.StartDate ?? project.CreatedAt).Date;
            int? Days(DateTime? due) => due is { } d ? Math.Max(0, (d.Date - start).Days) : null;
            var body = new TemplateProject { Description = project.Description, Tags = project.Tags, Color = project.Color, Icon = project.Icon };
            body.Milestones = db.Milestones.AsNoTracking().Where(m => m.ProjectId == project.Id).OrderBy(m => m.SortOrder).ToList()
                .Select(m => new TemplateStep { Title = m.Title, Days = Days(m.DueDate) }).ToList();
            if (project.TaskListId is int listId)
                body.Tasks = db.Tasks.AsNoTracking().Where(t => t.ListId == listId).OrderBy(t => t.SortOrder).ToList()
                    .Select(t => new TemplateTask { Title = t.Title, Notes = t.Notes, Priority = t.Priority, Subtasks = t.Subtasks, Tags = t.Tags, Days = Days(t.DueDate) }).ToList();
            if (project.NotebookId is int notebookId)
                body.Notes = db.Notes.AsNoTracking().Where(n => n.NotebookId == notebookId && !n.IsTrashed).OrderBy(n => n.SortOrder).ToList()
                    .Select(n => new TemplateNote { Type = n.Type, Title = n.Title, Content = n.Content, Tags = n.Tags, Color = n.Color, Language = n.Language }).ToList();
            if (project.BoardId is int boardId) body.Board = BoardBody(db, boardId);
            var parts = new List<string>();
            if (body.Milestones.Count > 0) parts.Add(Count(body.Milestones.Count, "milestone"));
            if (body.Tasks.Count > 0) parts.Add(Count(body.Tasks.Count, "task"));
            if (body.Notes.Count > 0) parts.Add(Count(body.Notes.Count, "note"));
            if (body.Board?.Stickies.Count > 0) parts.Add(Count(body.Board.Stickies.Count, "board note"));
            return (body, parts.Count > 0 ? string.Join(", ", parts) : "Just the project");
        });
        return await AddAsync(ProjectKind, name, body, summary, project.IsPrivate);
    }

    /// <summary>A board as a template of yours: its notes and links (not pictures or live cards).</summary>
    public async Task<TemplateItem> SaveBoardAsync(Board board, string name)
    {
        var body = await _store.RunAsync(db => BoardBody(db, board.Id));
        var summary = body.Stickies.Count == 0 ? "An empty board"
            : Count(body.Stickies.Count, "note") + (body.Links.Count > 0 ? ", " + Count(body.Links.Count, "line") : "");
        return await AddAsync(BoardKind, name, body, summary, board.IsPrivate);
    }

    /// <summary>A board's notes and links as a template keeps them: text and link cards (pictures and live cards stay out).</summary>
    private static TemplateBoard BoardBody(AppDbContext db, int boardId)
    {
        var board = db.Boards.AsNoTracking().FirstOrDefault(b => b.Id == boardId);
        var stickies = db.Stickies.AsNoTracking().Where(s => s.BoardId == boardId && (s.Kind == StickyKind.Text || s.Kind == StickyKind.Link))
            .OrderBy(s => s.ZIndex).ThenBy(s => s.Id).ToList();
        var index = stickies.Select((s, i) => (s.Id, i)).ToDictionary(p => p.Id, p => p.i);
        var links = db.BoardLinks.AsNoTracking().Where(l => l.BoardId == boardId).ToList()
            .Where(l => index.ContainsKey(l.FromId) && index.ContainsKey(l.ToId))
            .Select(l => new TemplateLink { From = index[l.FromId], To = index[l.ToId], Color = l.Color, Label = l.Label, Arrow = l.Arrow }).ToList();
        return new TemplateBoard
        {
            Background = board?.Background ?? "dots",
            Style = board?.Style ?? "",
            Stickies = stickies.Select(s => new TemplateSticky
            {
                Kind = s.Kind, Text = s.Text, Content = s.Content, Url = s.Url, Caption = s.Caption, Subtitle = s.Subtitle, Color = s.Color, Pin = s.Pin,
                FontSize = s.FontSize, X = s.X, Y = s.Y, Width = s.Width, Height = s.Height, Rotation = s.Rotation, ZIndex = s.ZIndex
            }).ToList(),
            Links = links
        };
    }

    private async Task<TemplateItem> AddAsync(string kind, string name, object body, string summary, bool isPrivate)
    {
        var item = new TemplateItem
        {
            Kind = kind, Name = name.Trim(), Body = JsonSerializer.Serialize(body, body.GetType()), Summary = summary, IsPrivate = isPrivate,
            SortOrder = 0
        };
        await _store.AddAsync(item);
        return item;
    }

    public Task RenameAsync(TemplateItem item, string name)
    {
        int id = item.Id;
        var clean = name.Trim();
        return _store.RunAsync(db =>
        {
            if (db.TemplateItems.AsTracking().FirstOrDefault(t => t.Id == id) is not { } row) return;
            row.Name = clean;
            row.UpdatedAt = DateTime.Now;
            db.SaveChanges();
        });
    }

    /// <summary>Into Recently deleted; gives what puts it back.</summary>
    public async Task<Func<Task>?> DeleteAsync(TemplateItem item)
    {
        int id = item.Id;
        var row = await _store.RunAsync(db => db.TemplateItems.AsNoTracking().FirstOrDefault(t => t.Id == id));
        if (row == null) return null;
        var entry = await _store.BinAsync(row, db => { db.Remove(row); db.SaveChanges(); });
        return entry is int e ? async () => { await _store.RestoreFromBinAsync(e); } : null;
    }

    private static string Count(int n, string one) => n == 1 ? "1 " + one : $"{n} {one}s";

    private static string NotesKindName(NoteType type) => type switch
    {
        NoteType.Checklist => "Checklist",
        NoteType.List => "List",
        NoteType.Code => "Code snippet",
        NoteType.Journal => "Journal entry",
        _ => "Note"
    };

    private static string Preview(string? plain)
    {
        var line = (plain ?? "").Replace("\r", "").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
        return line.Length > 60 ? line[..60].TrimEnd() + "…" : line;
    }

    // ===== rich text =====

    /// <summary>Rich text from a few lines: "# " a heading, "- " a bullet, an empty line ends a list, anything else a paragraph.</summary>
    public static (string Content, string Plain) Rich(string markup)
    {
        var doc = new FlowDocument();
        List? list = null;
        foreach (var raw in markup.Replace("\r\n", "\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                list = null;
                doc.Blocks.Add(new Paragraph(new Run(line[2..].Trim()))
                {
                    FontSize = 19, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, doc.Blocks.Count == 0 ? 0 : 14, 0, 4)
                });
            }
            else if (line == "-" || line.StartsWith("- ", StringComparison.Ordinal))
            {
                if (list == null)
                {
                    list = new List { MarkerStyle = TextMarkerStyle.Disc, Margin = new Thickness(0, 0, 0, 4) };
                    doc.Blocks.Add(list);
                }
                list.ListItems.Add(new ListItem(new Paragraph(new Run(line.Length > 2 ? line[2..] : ""))));
            }
            else if (line.Length == 0) list = null;
            else
            {
                list = null;
                doc.Blocks.Add(new Paragraph(new Run(line)));
            }
        }
        return RichTextEditor.SerializeDocument(doc);
    }

    /// <summary>Rich text (as notes keep it) with {date} and the rest made today's.</summary>
    private static (string Content, string Plain) FillRich(string content, DateTime now)
    {
        if (string.IsNullOrEmpty(content)) return ("", "");
        var doc = RichTextEditor.LoadDocument(content);
        var runs = new List<Run>();
        for (var p = doc.ContentStart; p != null && p.CompareTo(doc.ContentEnd) < 0; p = p.GetNextContextPosition(LogicalDirection.Forward))
            if (p.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.ElementStart && p.GetAdjacentElement(LogicalDirection.Forward) is Run run)
                runs.Add(run);
        foreach (var run in runs)
            if (run.Text.Contains('{')) run.Text = Fill(run.Text, now);
        return RichTextEditor.SerializeDocument(doc);
    }

    // ===== the ready-made ones =====

    private sealed record Ready(string Kind, string Key, string Name, string Summary, string Glyph, Func<object> Body);

    private static readonly IReadOnlyList<Ready> ReadyMade =
    [
        // notes
        new(NoteKind, "note-weekly", "Weekly review", "Wins, what didn't go to plan, what you learned, next week's three things", Glyphs.Calendar,
            () => new TemplateNote
            {
                Type = NoteType.Text, Title = "Week {week} review",
                Markup = "# Wins this week\n-\n\n# What didn't go to plan\n-\n\n# What I learned\n-\n\n# Next week: the three things that matter\n-\n-\n-\n\n# Loose ends to clear\n-"
            }),
        new(NoteKind, "note-game", "Game idea", "The pitch, the core loop, mechanics, look and sound, who it's for, the first prototype", Glyphs.Game,
            () => new TemplateNote
            {
                Type = NoteType.Text, Title = "Game idea", Tags = "game",
                Markup = "# The pitch\nOne sentence: who you play, what you do, and why it's fun.\n\n# The core loop\n-\n\n# Mechanics\n-\n\n# Look and sound\n-\n\n"
                         + "# Story and world\n-\n\n# Who it's for\n-\n\n# Games it's like\n-\n\n# The first prototype: what it has to prove\n-"
            }),
        new(NoteKind, "note-trip", "Trip plan", "A checklist: before you go, packing, the day before", Glyphs.Airplane,
            () => new TemplateNote
            {
                Type = NoteType.Checklist, Title = "Trip plan", Tags = "travel",
                Markup = "- [ ] Before you go\n  - [ ] Passport or ID valid for the whole trip\n  - [ ] Tickets booked\n  - [ ] Somewhere to stay booked\n"
                         + "  - [ ] Travel insurance\n  - [ ] Card fees and cash\n  - [ ] Someone to water the plants\n- [ ] Packing\n  - [ ] Documents, and copies of them\n"
                         + "  - [ ] Chargers and a plug adapter\n  - [ ] Medicine\n  - [ ] Clothes for the weather\n  - [ ] Something to read\n- [ ] The day before\n"
                         + "  - [ ] Check in online\n  - [ ] Check the weather\n  - [ ] Download offline maps\n  - [ ] Keys, wallet, phone"
            }),
        new(NoteKind, "note-meeting", "Meeting notes", "Who's there, the agenda, notes, decisions, action items", Glyphs.People,
            () => new TemplateNote
            {
                Type = NoteType.Text, Title = "Meeting — {date}",
                Markup = "# Who's there\n-\n\n# Agenda\n-\n\n# Notes\n-\n\n# Decisions\n-\n\n# Action items: who, what, by when\n-\n\n# Next meeting\n-"
            }),

        // projects
        new(ProjectKind, "project-trip", "Trip plan", "4 milestones, 7 tasks and a checklist for before you go", Glyphs.Airplane,
            () => new TemplateProject
            {
                Description = "Where, when, with whom, and the budget.", Color = "sky", Icon = Glyphs.Airplane, Tags = "travel",
                Milestones =
                [
                    new() { Title = "Dates and budget agreed", Days = 7 }, new() { Title = "Travel and a place to stay booked", Days = 21 },
                    new() { Title = "Packed and ready", Days = 55 }, new() { Title = "Back home, photos sorted", Days = 70 }
                ],
                Tasks =
                [
                    new() { Title = "Pick the dates", Days = 3 }, new() { Title = "Set a budget", Days = 5 }, new() { Title = "Book the travel", Days = 14 },
                    new() { Title = "Book somewhere to stay", Days = 14 }, new() { Title = "Travel insurance", Days = 21 },
                    new() { Title = "Plan the first day", Days = 45 }, new() { Title = "Pack", Days = 54 }
                ],
                Notes = [(TemplateNote)ReadyBody("note-trip")]
            }),
        new(ProjectKind, "project-game", "Game idea", "5 milestones from the pitch to a release, 6 tasks and a design note", Glyphs.Game,
            () => new TemplateProject
            {
                Description = "One sentence: who you play, what you do, and why it's fun.", Color = "orange", Icon = Glyphs.Game, Tags = "game",
                Milestones =
                [
                    new() { Title = "The idea written down", Days = 7 }, new() { Title = "A paper or grey-box prototype", Days = 21 },
                    new() { Title = "The first playtest", Days = 35 }, new() { Title = "A vertical slice", Days = 90 }, new() { Title = "Release" }
                ],
                Tasks =
                [
                    new() { Title = "Write the one-line pitch", Days = 2 }, new() { Title = "List the core mechanics", Days = 5 },
                    new() { Title = "Find three games it's like", Days = 5 }, new() { Title = "Build the smallest loop you can play", Days = 21 },
                    new() { Title = "Playtest with two people", Days = 35 }, new() { Title = "Decide: keep going or put it on the shelf", Days = 42 }
                ],
                Notes = [(TemplateNote)ReadyBody("note-game")],
                Board = (TemplateBoard)ReadyBody("board-game")
            }),
        new(ProjectKind, "project-move", "Moving house", "4 milestones and 8 tasks, from notice to the last box", Glyphs.Package,
            () => new TemplateProject
            {
                Description = "From the old place to the new one, with nothing forgotten.", Color = "brown", Icon = Glyphs.Package, Tags = "home",
                Milestones =
                [
                    new() { Title = "The new place found", Days = 30 }, new() { Title = "Moving day booked", Days = 40 },
                    new() { Title = "Moved in", Days = 60 }, new() { Title = "The last box unpacked", Days = 75 }
                ],
                Tasks =
                [
                    new() { Title = "Set a budget", Days = 3 }, new() { Title = "Give notice on the old place", Days = 7 },
                    new() { Title = "Book a van or movers", Days = 35 }, new() { Title = "Collect boxes and tape", Days = 40 },
                    new() { Title = "Change the address: bank, work, post", Days = 50 }, new() { Title = "Internet at the new place", Days = 50 },
                    new() { Title = "Meter readings on the day", Days = 60 }, new() { Title = "Clean the old place", Days = 61 }
                ]
            }),
        new(ProjectKind, "project-event", "An event", "A party, a workshop or a wedding: 4 milestones and 7 tasks", Glyphs.Star,
            () => new TemplateProject
            {
                Description = "What it's for, when and where, and who's coming.", Color = "rose", Icon = Glyphs.Star,
                Milestones =
                [
                    new() { Title = "The date and the place set", Days = 7 }, new() { Title = "Invitations out", Days = 21 },
                    new() { Title = "The day", Days = 45 }, new() { Title = "Thank-yous sent", Days = 52 }
                ],
                Tasks =
                [
                    new() { Title = "The guest list", Days = 5 }, new() { Title = "Set a budget", Days = 5 }, new() { Title = "Book the place", Days = 7 },
                    new() { Title = "Send the invitations", Days = 21 }, new() { Title = "Food and drink", Days = 35 }, new() { Title = "Music", Days = 35 },
                    new() { Title = "Thank-you notes", Days = 52 }
                ]
            }),

        // boards
        new(BoardKind, "board-weekly", "Weekly review", "Four columns: wins, stuck, learned, next week", Glyphs.Calendar,
            () => Columns(("Wins this week", "green"), ("Stuck or slipped", "orange"), ("What I learned", "blue"), ("Next week", "yellow"))),
        new(BoardKind, "board-game", "Game idea", "The pitch in the middle, with the core loop, mechanics, look, story, audience and more around it", Glyphs.Game,
            () => Spider("The pitch\nWho you play, what you do, why it's fun",
                ("Core loop", "orange"), ("Mechanics", "green"), ("Look and sound", "pink"), ("Story and world", "teal"),
                ("Who it's for", "blue"), ("Games it's like", "white"), ("The first prototype", "gray"))),
        new(BoardKind, "board-trip", "Trip plan", "Bookings, three days, packing, budget and ideas", Glyphs.Airplane,
            () => new TemplateBoard
            {
                Stickies =
                [
                    Sticky("Bookings\n• Travel:\n• Stay:\n• Insurance:", "blue", 60, 60),
                    Sticky("Day 1\n•", "yellow", 320, 60), Sticky("Day 2\n•", "yellow", 580, 60), Sticky("Day 3\n•", "yellow", 840, 60),
                    Sticky("Packing\n•", "green", 60, 320), Sticky("Budget\n• Travel:\n• Stay:\n• Food:\n• Fun:", "orange", 320, 320),
                    Sticky("Ideas and places to see\n•", "pink", 580, 320, width: 480)
                ]
            }),
        new(BoardKind, "board-meeting", "Meeting", "Agenda, notes, decisions, action items and a parking lot", Glyphs.People,
            () => Columns(("Agenda", "yellow"), ("Notes", "white"), ("Decisions", "green"), ("Action items", "orange"), ("Parking lot", "gray"))),
    ];

    private static object ReadyBody(string key) => ReadyMade.First(r => r.Key == key).Body();

    private static TemplateSticky Sticky(string text, string color, double x, double y, double width = 220, double height = 200, double size = 0) =>
        new() { Kind = StickyKind.Text, Text = text, Color = color, X = x, Y = y, Width = width, Height = height, FontSize = size };

    /// <summary>A heading note per column, and an empty one under each to start with.</summary>
    private static TemplateBoard Columns(params (string Title, string Color)[] columns)
    {
        var board = new TemplateBoard();
        for (int i = 0; i < columns.Length; i++)
        {
            double x = 60 + i * 260;
            board.Stickies.Add(Sticky(columns[i].Title, columns[i].Color, x, 60, height: 90, size: 18));
            board.Stickies.Add(Sticky("", columns[i].Color, x, 170));
        }
        return board;
    }

    /// <summary>One note in the middle, the others around it, each joined to it.</summary>
    private static TemplateBoard Spider(string middle, params (string Title, string Color)[] around)
    {
        var board = new TemplateBoard();
        const double cx = 620, cy = 380, rx = 430, ry = 280;
        board.Stickies.Add(Sticky(middle, "yellow", cx - 130, cy - 90, 260, 180, 17));
        for (int i = 0; i < around.Length; i++)
        {
            double angle = -Math.PI / 2 + i * 2 * Math.PI / around.Length;
            double x = cx + rx * Math.Cos(angle) - 110, y = cy + ry * Math.Sin(angle) - 80;
            board.Stickies.Add(Sticky(around[i].Title, around[i].Color, Math.Round(x), Math.Round(y), 220, 160));
            board.Links.Add(new TemplateLink { From = 0, To = i + 1 });
        }
        return board;
    }
}
