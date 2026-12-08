#if DEBUG
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Templates" (<c>--debug-v200-only Template</c>): the ready-made notes, projects and boards, and the words that
/// become today's; projects and boards made from them (dates from today, their notes, boards that don't overlap); your own — a
/// note, a checklist (unticked), a private note (what comes of it is private), a project (days from its start, tasks open again,
/// the trash and pictures left out), a board — used (noted), renamed, deleted into Recently deleted under the tab it makes things
/// for, with Undo, hidden with that tab; the picker and the menus in Notes, Projects and Board, Ctrl+K, Open from Recently
/// deleted; pictures. Made-up names.
/// </summary>
internal static partial class DebugAutomation
{
    /// <summary>The newest rows when a part starts: everything newer goes when it ends (made by the service or by the pages).</summary>
    private sealed record TmplMark200(int Project, int List, int Notebook, int Board, int Note, int Template, int Task, int Milestone, int Sticky,
        int Link, int Tag, DateTime At);

    private static TmplMark200 TmplMarkNow200() => store200().Run(db => new TmplMark200(
        db.Projects.IgnoreQueryFilters().Max(x => (int?)x.Id) ?? 0,
        db.TaskLists.IgnoreQueryFilters().Max(x => (int?)x.Id) ?? 0,
        db.Notebooks.IgnoreQueryFilters().Max(x => (int?)x.Id) ?? 0,
        db.Boards.IgnoreQueryFilters().Max(x => (int?)x.Id) ?? 0,
        db.Notes.IgnoreQueryFilters().Max(x => (int?)x.Id) ?? 0,
        db.TemplateItems.IgnoreQueryFilters().Max(x => (int?)x.Id) ?? 0,
        db.Tasks.IgnoreQueryFilters().Max(x => (int?)x.Id) ?? 0,
        db.Milestones.IgnoreQueryFilters().Max(x => (int?)x.Id) ?? 0,
        db.Stickies.IgnoreQueryFilters().Max(x => (int?)x.Id) ?? 0,
        db.BoardLinks.IgnoreQueryFilters().Max(x => (int?)x.Id) ?? 0,
        db.TagInfos.IgnoreQueryFilters().Max(x => (int?)x.Id) ?? 0,
        DateTime.Now.AddSeconds(-1)));

    private static async Task TmplReset200(TmplMark200 m)
    {
        foreach (var open in Svc<DialogService>().Dialogs.ToList()) open.Cancel();
        foreach (var t in Svc<ToastService>().Toasts.ToList()) t.Dismiss();
        await Task.Delay(200);
        await store200().RunAsync(db =>
        {
            db.BoardLinks.IgnoreQueryFilters().Where(x => x.Id > m.Link).ExecuteDelete();
            db.Stickies.IgnoreQueryFilters().Where(x => x.Id > m.Sticky).ExecuteDelete();
            db.Milestones.IgnoreQueryFilters().Where(x => x.Id > m.Milestone).ExecuteDelete();
            db.Tasks.IgnoreQueryFilters().Where(x => x.Id > m.Task).ExecuteDelete();
            db.Projects.IgnoreQueryFilters().Where(x => x.Id > m.Project).ExecuteDelete();
            db.Notes.IgnoreQueryFilters().Where(x => x.Id > m.Note).ExecuteDelete();
            db.TaskLists.IgnoreQueryFilters().Where(x => x.Id > m.List).ExecuteDelete();
            db.Notebooks.IgnoreQueryFilters().Where(x => x.Id > m.Notebook).ExecuteDelete();
            db.Boards.IgnoreQueryFilters().Where(x => x.Id > m.Board).ExecuteDelete();
            db.TemplateItems.IgnoreQueryFilters().Where(x => x.Id > m.Template).ExecuteDelete();
            db.TagInfos.IgnoreQueryFilters().Where(x => x.Id > m.Tag).ExecuteDelete();
        });
        var bins = BinEntries200().Where(e => e.CreatedAt >= m.At).Select(e => e.Id).ToList();
        if (bins.Count > 0) await store200().DeleteFromBinAsync(bins);
        await RecentReset200();
    }

    private static T? TmplRow200<T>(int id) where T : Entity =>
        store200().Run(db => db.Set<T>().IgnoreQueryFilters().AsNoTracking().FirstOrDefault(x => x.Id == id));

    private static string TmplRaw200(string sql) => store200().Run(db =>
    {
        using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToString(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) ?? "";
    });

    private sealed record TmplParts200(List<Milestone> Milestones, List<TaskItem> Tasks, List<Note> Notes, Board? Board, List<StickyNote> Stickies, List<BoardLink> Links);

    /// <summary>What a project has: its milestones, its list's tasks, its notebook's notes, its board's notes and lines.</summary>
    private static TmplParts200 TmplPartsOf200(Project p) => store200().Run(db =>
    {
        int list = p.TaskListId ?? -1, book = p.NotebookId ?? -1, board = p.BoardId ?? -1;
        return new TmplParts200(
            db.Milestones.IgnoreQueryFilters().AsNoTracking().Where(m => m.ProjectId == p.Id).OrderBy(m => m.SortOrder).ToList(),
            db.Tasks.IgnoreQueryFilters().AsNoTracking().Where(t => t.ListId == list).OrderBy(t => t.SortOrder).ToList(),
            db.Notes.IgnoreQueryFilters().AsNoTracking().Where(n => n.NotebookId == book).OrderBy(n => n.SortOrder).ToList(),
            db.Boards.IgnoreQueryFilters().AsNoTracking().FirstOrDefault(b => b.Id == board),
            db.Stickies.IgnoreQueryFilters().AsNoTracking().Where(s => s.BoardId == board).OrderBy(s => s.Id).ToList(),
            db.BoardLinks.IgnoreQueryFilters().AsNoTracking().Where(l => l.BoardId == board).OrderBy(l => l.Id).ToList());
    });

    private static (List<StickyNote> Stickies, List<BoardLink> Links) TmplBoardOf200(int boardId) => store200().Run(db => (
        db.Stickies.IgnoreQueryFilters().AsNoTracking().Where(s => s.BoardId == boardId).OrderBy(s => s.Id).ToList(),
        db.BoardLinks.IgnoreQueryFilters().AsNoTracking().Where(l => l.BoardId == boardId).OrderBy(l => l.Id).ToList()));

    /// <summary>Two of the notes on top of each other (or off the board's top or left), if any.</summary>
    private static string? TmplOverlap200(List<StickyNote> stickies)
    {
        foreach (var s in stickies)
            if (s.X < 0 || s.Y < 0) return $"“{s.Text}” at {s.X:0},{s.Y:0}";
        for (int i = 0; i < stickies.Count; i++)
            for (int j = i + 1; j < stickies.Count; j++)
            {
                var a = new Rect(stickies[i].X, stickies[i].Y, stickies[i].Width, stickies[i].Height);
                var b = new Rect(stickies[j].X, stickies[j].Y, stickies[j].Width, stickies[j].Height);
                if (a.IntersectsWith(b) && Rect.Intersect(a, b) is { Width: > 1, Height: > 1 }) return $"“{stickies[i].Text}” and “{stickies[j].Text}”";
            }
        return null;
    }

    private static async Task<TemplatePickerDialogViewModel?> TmplPicker200()
    {
        var picker = await Dialog1411<TemplatePickerDialogViewModel>();
        if (picker != null) await Until(() => picker.IsLoaded, 40);
        return picker;
    }

    private static async Task<PromptDialogViewModel?> TmplAnswer200(string? value)
    {
        var ask = await Dialog1411<PromptDialogViewModel>();
        if (ask == null) return null;
        if (value == null) ask.Cancel();
        else
        {
            ask.Value = value;
            ask.ConfirmCommand.Execute(null);
        }
        return ask;
    }

    // ===== the ready-made ones =====

    private static async Task TemplateReady200Async(StringBuilder log)
    {
        var svc = Svc<TemplateService>();
        static string Names(List<TemplateChoice> list) => string.Join(", ", list.Where(c => !c.IsYours).Select(c => c.Name));
        var notes = await svc.ListAsync(TemplateService.NoteKind);
        var projects = await svc.ListAsync(TemplateService.ProjectKind);
        var boards = await svc.ListAsync(TemplateService.BoardKind);
        Check(log, Names(notes) == "Weekly review, Game idea, Trip plan, Meeting notes", $"ready-made notes: {Names(notes)}");
        Check(log, Names(projects) == "Trip plan, Game idea, Moving house, An event", $"ready-made projects: {Names(projects)}");
        Check(log, Names(boards) == "Weekly review, Game idea, Trip plan, Meeting", $"ready-made boards: {Names(boards)}");
        Check(log, notes.Concat(projects).Concat(boards).All(c => c.Summary.Length > 0 && c.Glyph.Length > 0 && c.ReadyKey != null && !c.IsYours),
            "each has a line about it and an icon");

        // the words that become today's
        var day = new DateTime(2026, 3, 5, 14, 30, 0); // a Thursday in ISO week 10
        var filled = TemplateService.Fill("{date} {weekday}, week {week} of {year}, {month}, {time}; {Date} {unknown}", day);
        var expected = $"{Format.Date(day)} {day:dddd}, week 10 of 2026, {day:MMMM}, {Format.Time(day)}; {Format.Date(day)} {{unknown}}";
        Check(log, filled == expected, $"{{date}} and the rest: “{filled}”");
        Check(log, TemplateService.Fill("no braces", day) == "no braces" && TemplateService.Fill(null, day) == "", "text without them stays as it is");
        Check(log, TemplateService.Fill("{week}", new DateTime(2027, 1, 1)) == "53", "{week} is the ISO week (1 January 2027 is in week 53 of 2026)");

        // the ready-made notes
        var weekly = svc.MakeNote(TemplateService.ReadyChoice("note-weekly")!, day);
        Check(log, weekly is { Type: NoteType.Text, Title: "Week 10 review", Id: 0 } && weekly.PlainText.Contains("Wins this week") && weekly.PlainText.Contains("Loose ends to clear"),
            $"Weekly review: “{weekly.Title}” (made, not saved)");
        var doc = RichTextEditor.LoadDocument(weekly.Content);
        var heading = doc.Blocks.FirstOrDefault() as Paragraph;
        var lists = doc.Blocks.OfType<List>().ToList();
        Check(log, heading != null && new TextRange(heading.ContentStart, heading.ContentEnd).Text == "Wins this week" && heading.FontSize > 15 && heading.FontWeight == FontWeights.SemiBold
                   && lists.Count == 5 && lists[3].ListItems.Count == 3,
            $"its headings are big, each with a list under it ({lists.Count} lists, the third thing that matters: {(lists.Count > 3 ? lists[3].ListItems.Count : 0)} lines)");
        var game = svc.MakeNote(TemplateService.ReadyChoice("note-game")!, day);
        Check(log, game is { Type: NoteType.Text, Title: "Game idea", Tags: "game" } && game.PlainText.Contains("The core loop") && game.PlainText.Contains("One sentence: who you play"),
            "Game idea: the pitch, the core loop… tagged “game”");
        var trip = svc.MakeNote(TemplateService.ReadyChoice("note-trip")!, day);
        var items = Note.ParseItems(trip.Content);
        Check(log, trip is { Type: NoteType.Checklist, Title: "Trip plan", Tags: "travel" } && items.Count == 18 && items.Count(i => i.Indent == 0) == 3 && items.All(i => !i.IsChecked)
                   && items[0].Text == "Before you go" && items[1] is { Text: "Passport or ID valid for the whole trip", Indent: 1 } && trip.PlainText.StartsWith("Before you go\n", StringComparison.Ordinal),
            $"Trip plan: a checklist of {items.Count} ({items.Count(i => i.Indent == 0)} with their own under them), none ticked");
        var meeting = svc.MakeNote(TemplateService.ReadyChoice("note-meeting")!, day);
        Check(log, meeting.Title == "Meeting — " + Format.Date(day) && meeting.PlainText.Contains("Action items: who, what, by when"), $"Meeting notes: “{meeting.Title}”");
        Check(log, TemplateService.ReadyChoice("no-such-thing") == null, "an unknown key is nothing");
    }

    // ===== projects and boards made from them =====

    private static async Task TemplateUse200Async(StringBuilder log)
    {
        var mark = TmplMarkNow200();
        try
        {
            var svc = Svc<TemplateService>();
            var today = DateTime.Today;

            var trip = await svc.MakeProjectAsync(TemplateService.ReadyChoice("project-trip")!, "Harbour town weekend");
            var p = TmplPartsOf200(trip);
            Check(log, trip is { Name: "Harbour town weekend", Status: ProjectStatus.Planning, Color: "sky", Tags: "travel", IsPrivate: false } && trip.StartDate == today
                       && trip.Icon == Glyphs.Airplane && trip.Description.StartsWith("Where, when", StringComparison.Ordinal) && trip.Id > 0,
                "a trip: planning, started today, sky blue, a plane, what it's about");
            Check(log, p.Milestones.Select(m => m.Title).SequenceEqual(["Dates and budget agreed", "Travel and a place to stay booked", "Packed and ready", "Back home, photos sorted"])
                       && p.Milestones.Select(m => m.DueDate).SequenceEqual([today.AddDays(7), today.AddDays(21), today.AddDays(55), today.AddDays(70)]),
                $"4 milestones dated from today: {string.Join(", ", p.Milestones.Select(m => $"{m.Title} {m.DueDate:d}"))}");
            Check(log, p.Tasks.Count == 7 && p.Tasks[0] is { Title: "Pick the dates", State: TaskState.Todo } && p.Tasks[0].DueDate == today.AddDays(3)
                       && p.Tasks.All(t => t.DueDate != null && t.State == TaskState.Todo), $"7 tasks in its list, due from today: {string.Join(", ", p.Tasks.Select(t => t.Title))}");
            Check(log, p.Notes.Count == 1 && p.Notes[0] is { Title: "Trip plan", Type: NoteType.Checklist } && Note.ParseItems(p.Notes[0].Content).Count == 18,
                "a “Trip plan” checklist in its notebook");
            var names = store200().Run(db => (db.TaskLists.IgnoreQueryFilters().First(x => x.Id == trip.TaskListId).Name,
                db.Notebooks.IgnoreQueryFilters().First(x => x.Id == trip.NotebookId).Name, db.Boards.IgnoreQueryFilters().First(x => x.Id == trip.BoardId).Name));
            Check(log, names == ("Harbour town weekend", "Harbour town weekend", "Harbour town weekend") && p.Stickies.Count == 0,
                "its own task list, notebook and board, named after it (an empty board)");

            var game = await svc.MakeProjectAsync(TemplateService.ReadyChoice("project-game")!, "Lantern keeper");
            p = TmplPartsOf200(game);
            Check(log, p.Milestones.Count == 5 && p.Milestones[^1] is { Title: "Release", DueDate: null } && p.Tasks.Count == 6 && p.Notes.Count == 1 && p.Notes[0].Tags == "game",
                "a game idea: 5 milestones (the release without a date), 6 tasks, the design note");
            Check(log, p.Stickies.Count == 8 && p.Links.Count == 7 && p.Links.All(l => l.FromId == p.Stickies[0].Id) && p.Stickies[0].Text.StartsWith("The pitch", StringComparison.Ordinal)
                       && TmplOverlap200(p.Stickies) == null,
                $"its board: the pitch in the middle, joined to 7 around it, none on top of another ({TmplOverlap200(p.Stickies) ?? "ok"})");

            var move = await svc.MakeProjectAsync(TemplateService.ReadyChoice("project-move")!, "Flat on Willow Lane");
            var party = await svc.MakeProjectAsync(TemplateService.ReadyChoice("project-event")!, "Summer picnic");
            var pm = TmplPartsOf200(move);
            var pe = TmplPartsOf200(party);
            Check(log, move.Color == "brown" && pm is { Milestones.Count: 4, Tasks.Count: 8, Notes.Count: 0 } && party.Color == "rose" && pe is { Milestones.Count: 4, Tasks.Count: 7 },
                "moving house (4 milestones, 8 tasks) and an event (4, 7)");
            Check(log, store200().Run(db => db.Projects.IgnoreQueryFilters().Where(x => x.Id > mark.Project).Select(x => x.SortOrder).ToList()).Distinct().Count() == 4,
                "each new project comes after the others");

            // boards
            foreach (var (key, name, count, links) in new[] { ("board-weekly", "Week ahead", 8, 0), ("board-game", "Ferry captain game", 8, 7), ("board-trip", "Coast trip", 7, 0), ("board-meeting", "Club meeting", 10, 0) })
            {
                var board = await svc.MakeBoardAsync(TemplateService.ReadyChoice(key)!, name);
                var (stickies, lines) = TmplBoardOf200(board.Id);
                var overlap = TmplOverlap200(stickies);
                Check(log, board is { Name: var n, Background: "dots", IsPrivate: false } && n == name && stickies.Count == count && lines.Count == links && overlap == null
                           && stickies.All(s => s is { Kind: StickyKind.Text } && Palettes.Stickies.Any(c => c.Key == s.Color)),
                    $"a board from “{key}”: {stickies.Count} notes, {lines.Count} lines, {overlap ?? "none on top of another"}");
            }
            // (names are encrypted: compared here, not in the database)
            var week = store200().Run(db => db.Boards.IgnoreQueryFilters().AsNoTracking().Where(b => b.Id > mark.Board).ToList()).First(b => b.Name == "Week ahead");
            var columns = TmplBoardOf200(week.Id).Stickies;
            Check(log, columns.Where((_, i) => i % 2 == 0).Select(s => s.Text).SequenceEqual(["Wins this week", "Stuck or slipped", "What I learned", "Next week"])
                       && columns.Where((_, i) => i % 2 == 0).All(s => s.FontSize == 18) && columns.Where((_, i) => i % 2 == 1).All(s => s.Text == ""),
                "the weekly review: four headings in big letters, an empty note under each");
        }
        finally
        {
            await TmplReset200(mark);
        }
    }

    // ===== your own =====

    private static async Task TemplateSave200Async(StringBuilder log)
    {
        var mark = TmplMarkNow200();
        var settings = Svc<SettingsService>().Current;
        bool showBefore = settings.ShowPrivate;
        var tabsBefore = settings.PrivateTabs;
        try
        {
            settings.ShowPrivate = true;
            var svc = Svc<TemplateService>();
            var store = store200();
            var today = DateTime.Today;

            // a note with {weekday} in it
            var standupText = TemplateService.Rich("# Standup on {weekday}\n- Yesterday:\n- Today:\n- Stuck on:");
            var standup = new Note { Type = NoteType.Text, Title = "Standup", Content = standupText.Content, PlainText = standupText.Plain, Tags = "work" };
            await store.AddAsync(standup);
            var mine = await svc.SaveNoteAsync(standup, "  Daily standup  ");
            Check(log, mine is { Kind: "note", Name: "Daily standup", IsPrivate: false, UseCount: 0 } && mine.Id > 0 && mine.Summary == "Note · Standup on {weekday}",
                $"a note saved as a template: “{mine.Name}” — “{mine.Summary}”");
            var raw = TmplRaw200($"SELECT \"Name\" || '|' || \"Body\" || '|' || \"Summary\" FROM \"TemplateItems\" WHERE \"Id\" = {mine.Id}");
            Check(log, raw.Length > 0 && !raw.Contains("Daily standup") && !raw.Contains("Standup on"), "its name, what's in it and its line are kept encrypted");
            var listed = await svc.ListAsync(TemplateService.NoteKind);
            Check(log, listed.Count == 5 && listed[4] is { IsYours: true, Name: "Daily standup" } && listed[4].Glyph == Glyphs.Notes, "listed after the ready-made ones, as yours");
            var made = svc.MakeNote(listed[4]);
            await Until(() => TmplRow200<TemplateItem>(mine.Id) is { UseCount: 1 }, 30);
            Check(log, made is { Type: NoteType.Text, Title: "Standup", Tags: "work", IsPrivate: false } && made.PlainText.StartsWith($"Standup on {today:dddd}", StringComparison.Ordinal)
                       && !made.PlainText.Contains("{weekday}"), $"a note from it, {{weekday}} today's: “{made.PlainText.Split('\n')[0]}”");
            Check(log, TmplRow200<TemplateItem>(mine.Id) is { UseCount: 1, LastUsedAt: { } at } && (DateTime.Now - at).TotalMinutes < 2 && RecentOf200(mine) is { Added: true },
                "it's noted as used (a use isn't an edit: Recently changed has it once, as made)");

            // a checklist: its ticks aren't kept
            var kit = ChecklistTree.Parse("- [x] Tent\n  - [x] Pegs\n  - [ ] Mallet\n- [ ] Stove");
            var camping = new Note { Type = NoteType.Checklist, Title = "Camping kit", Content = Note.SerializeItems(kit), PlainText = string.Join("\n", kit.Select(i => i.Text)) };
            await store.AddAsync(camping);
            var kitTemplate = await svc.SaveNoteAsync(camping, "Camping kit");
            var fromKit = svc.MakeNote((await svc.ListAsync("note")).First(c => c.Item?.Id == kitTemplate.Id));
            var kitItems = Note.ParseItems(fromKit.Content);
            Check(log, kitTemplate.Summary == "Checklist · Tent" && fromKit is { Type: NoteType.Checklist, Title: "Camping kit" }
                       && kitItems.Select(i => (i.Text, i.Indent)).SequenceEqual([("Tent", 0), ("Pegs", 1), ("Mallet", 1), ("Stove", 0)]) && kitItems.All(i => !i.IsChecked),
                $"a checklist: the same items at the same levels, none ticked ({string.Join(", ", kitItems.Select(i => i.Text + (i.IsChecked ? " ✓" : "")))})");

            // a private note: a private template, and what comes of it is private
            var giftText = TemplateService.Rich("- A scarf\n- A kite");
            var gifts = new Note { Type = NoteType.Text, Title = "Gift ideas", Content = giftText.Content, PlainText = giftText.Plain, IsPrivate = true };
            await store.AddAsync(gifts);
            var giftTemplate = await svc.SaveNoteAsync(gifts, "Gift ideas");
            Check(log, giftTemplate.IsPrivate, "saved from a private note: private");
            settings.ShowPrivate = false;
            var shown = await svc.ListAsync("note");
            Check(log, shown.All(c => c.Item?.Id != giftTemplate.Id) && shown.Any(c => c.Item?.Id == mine.Id), "private items hidden: it isn't listed (the rest are)");
            settings.ShowPrivate = true;
            var fromGifts = svc.MakeNote((await svc.ListAsync("note")).First(c => c.Item?.Id == giftTemplate.Id));
            Check(log, fromGifts.IsPrivate && fromGifts.PlainText.Contains("A kite"), "a note made from it is private too");

            // a project: what it's about, milestones as days from its start, tasks open again, its notes (not the trash), its board (not pictures)
            var start = today.AddDays(-30);
            var list = new TaskList { Name = "Garden shed", Color = "green", Icon = Glyphs.Flag, SortOrder = 1000 };
            var book = new Notebook { Name = "Garden shed", Color = "green", SortOrder = 1000 };
            var shedBoard = new Board { Name = "Garden shed", SortOrder = 1000, Background = "grid" };
            await store.RunAsync(db =>
            {
                db.AddRange(list, book, shedBoard);
                db.SaveChanges();
            });
            var shed = new Project
            {
                Name = "Garden shed", Description = "A shed for the bikes, before the {month} frost.", Tags = "home, diy", Color = "green", Icon = Glyphs.Package,
                Status = ProjectStatus.Active, StartDate = start, TaskListId = list.Id, NotebookId = book.Id, BoardId = shedBoard.Id
            };
            await store.AddAsync(shed);
            var measures = TemplateService.Rich("Floor: 2.4 m by 1.8 m");
            await store.RunAsync(db =>
            {
                db.AddRange(
                    new Milestone { ProjectId = shed.Id, Title = "Base laid", DueDate = start.AddDays(10), IsDone = true, DoneAt = start.AddDays(9), SortOrder = 0 },
                    new Milestone { ProjectId = shed.Id, Title = "Walls up", DueDate = start.AddDays(40), SortOrder = 1 },
                    new Milestone { ProjectId = shed.Id, Title = "Painted", SortOrder = 2 },
                    new Milestone { ProjectId = shed.Id, Title = "Plans drawn", DueDate = start.AddDays(-3), SortOrder = 3 });
                db.AddRange(
                    new TaskItem
                    {
                        ListId = list.Id, Title = "Buy timber", DueDate = start.AddDays(5), State = TaskState.Done, CompletedAt = start.AddDays(4), Priority = TaskPriority.High,
                        Subtasks = TaskItem.SerializeSubtasks([new Subtask { Text = "Measure", IsDone = true }, new Subtask { Text = "Order" }]), SortOrder = 0
                    },
                    new TaskItem { ListId = list.Id, Title = "Borrow a drill", Notes = "Ask next door", SortOrder = 1 });
                db.AddRange(
                    new Note { NotebookId = book.Id, Type = NoteType.Text, Title = "Measurements", Content = measures.Content, PlainText = measures.Plain, SortOrder = 0 },
                    new Note { NotebookId = book.Id, Type = NoteType.Text, Title = "Old sketch", IsTrashed = true, TrashedAt = DateTime.Now, SortOrder = 1 });
                db.SaveChanges();
            });
            var plan = new StickyNote { BoardId = shedBoard.Id, Kind = StickyKind.Text, Text = "Floor plan", Color = "blue", X = 100, Y = 100 };
            var shopping = new StickyNote { BoardId = shedBoard.Id, Kind = StickyKind.Text, Text = "Shopping list", Color = "green", X = 400, Y = 100 };
            var kits = new StickyNote { BoardId = shedBoard.Id, Kind = StickyKind.Link, Url = "https://example.org/shed-kits", Caption = "Shed kits", X = 100, Y = 400, Color = "white" };
            var picture = new StickyNote { BoardId = shedBoard.Id, Kind = StickyKind.Image, Image = [1, 2, 3], Caption = "Inspiration", X = 400, Y = 400, Color = "white" };
            await store.RunAsync(db =>
            {
                db.AddRange(plan, shopping, kits, picture);
                db.SaveChanges();
                db.AddRange(new BoardLink { BoardId = shedBoard.Id, FromId = plan.Id, ToId = shopping.Id, Label = "then", Arrow = true },
                    new BoardLink { BoardId = shedBoard.Id, FromId = plan.Id, ToId = picture.Id });
                db.SaveChanges();
            });
            var shedTemplate = await svc.SaveProjectAsync(shed, "Something to build");
            Check(log, shedTemplate is { Kind: "project", Name: "Something to build" } && shedTemplate.Summary == "4 milestones, 2 tasks, 1 note, 3 board notes",
                $"a project saved: “{shedTemplate.Summary}”");
            var copy = await svc.MakeProjectAsync((await svc.ListAsync("project")).First(c => c.Item?.Id == shedTemplate.Id), "Bike shed");
            var parts = TmplPartsOf200(copy);
            Check(log, copy is { Name: "Bike shed", Status: ProjectStatus.Planning, Color: "green", Tags: "home, diy" } && copy.Icon == Glyphs.Package && copy.StartDate == today
                       && copy.Description == $"A shed for the bikes, before the {today:MMMM} frost.", $"a project from it, started today: “{copy.Description}”");
            Check(log, parts.Milestones.Select(m => (m.Title, m.DueDate, m.IsDone)).SequenceEqual(
                    [("Base laid", (DateTime?)today.AddDays(10), false), ("Walls up", today.AddDays(40), false), ("Painted", null, false), ("Plans drawn", today, false)]),
                $"its milestones: the same days from the start (none before it), none done — {string.Join(", ", parts.Milestones.Select(m => $"{m.Title} {m.DueDate:d}"))}");
            var buy = parts.Tasks.FirstOrDefault(t => t.Title == "Buy timber");
            var subs = TaskItem.ParseSubtasks(buy?.Subtasks);
            Check(log, parts.Tasks.Count == 2 && buy is { State: TaskState.Todo, Priority: TaskPriority.High, CompletedAt: null } && buy.DueDate == today.AddDays(5)
                       && subs.Select(x => x.Text).SequenceEqual(["Measure", "Order"]) && subs.All(x => !x.IsDone)
                       && parts.Tasks[1] is { Title: "Borrow a drill", Notes: "Ask next door", DueDate: null },
                "its tasks: open again (their subtasks too), due the same days from the start");
            Check(log, parts.Notes.Count == 1 && parts.Notes[0] is { Title: "Measurements", Type: NoteType.Text } && parts.Notes[0].PlainText.Contains("2.4 m"), "its notes (not the one in the trash)");
            Check(log, parts.Board is { Background: "grid" } && parts.Stickies.Count == 3 && parts.Stickies.All(s => s.Kind != StickyKind.Image)
                       && parts.Stickies.Any(s => s is { Kind: StickyKind.Link, Url: "https://example.org/shed-kits", Caption: "Shed kits" })
                       && parts.Stickies.Any(s => s is { Text: "Floor plan", Color: "blue", X: 100, Y: 100 }),
                $"its board: {parts.Stickies.Count} notes where they were (not the picture), the same background");
            var from = parts.Stickies.FirstOrDefault(s => s.Text == "Floor plan");
            var to = parts.Stickies.FirstOrDefault(s => s.Text == "Shopping list");
            Check(log, parts.Links.Count == 1 && parts.Links[0] is { Label: "then", Arrow: true } && parts.Links[0].FromId == from?.Id && parts.Links[0].ToId == to?.Id,
                "the line between its notes joins the new ones (the picture's line stays out)");

            // a board
            var boardTemplate = await svc.SaveBoardAsync(shedBoard, "Shed planning");
            Check(log, boardTemplate is { Kind: "board" } && boardTemplate.Summary == "3 notes, 1 line", $"a board saved: “{boardTemplate.Summary}”");
            var newBoard = await svc.MakeBoardAsync((await svc.ListAsync("board")).First(c => c.Item?.Id == boardTemplate.Id), "Shed, take two");
            var (bs, bl) = TmplBoardOf200(newBoard.Id);
            Check(log, newBoard is { Name: "Shed, take two", Background: "grid" } && bs.Count == 3 && bl.Count == 1 && bl[0].FromId == bs.First(s => s.Text == "Floor plan").Id,
                "a board from it: its notes and the line");

            // renamed
            await svc.RenameAsync(boardTemplate, "  Shed plan  ");
            Check(log, TmplRow200<TemplateItem>(boardTemplate.Id)?.Name == "Shed plan", "renamed");

            // Recently changed: each under the tab it makes things for
            Check(log, RecentOf200(boardTemplate)?.Tab == "Board" && RecentOf200(shedTemplate)?.Tab == "Projects" && RecentOf200(mine)?.Tab == "Notes",
                $"Recently changed: under Board, Projects and Notes ({RecentOf200(boardTemplate)?.Tab}, {RecentOf200(shedTemplate)?.Tab}, {RecentOf200(mine)?.Tab})");
            var rows = RecentViewModel.Rows(RecentRows200(), DateTime.MinValue);
            Check(log, rows.FirstOrDefault(r => r.Title == "Shed plan") is { Tab: "Board", TabTitle: "Board", What: "template" } row && Equals(row.Open, "templates"),
                "its row there says Board, and opens the templates");

            // deleted: into Recently deleted under its tab, with Undo
            var undo = await svc.DeleteAsync(TmplRow200<TemplateItem>(shedTemplate.Id)!);
            var entry = BinEntries200().LastOrDefault();
            Check(log, TmplRow200<TemplateItem>(shedTemplate.Id) == null && undo != null && entry is { Tab: "Projects", ItemType: "TemplateItem", Title: "Something to build" }
                       && entry.TabBits == TabBits.Projects, $"deleted: Recently deleted keeps it under Projects (“{entry?.Title}”, {entry?.Tab})");
            await undo!();
            Check(log, TmplRow200<TemplateItem>(shedTemplate.Id) is { Name: "Something to build" } && (await svc.ListAsync("project")).Any(c => c.Item?.Id == shedTemplate.Id),
                "Undo: it's back");

            // hidden with the tab it makes things for
            var boardUndo = await svc.DeleteAsync(TmplRow200<TemplateItem>(boardTemplate.Id)!);
            var boardEntry = BinEntries200().Last();
            settings.ShowPrivate = false;
            settings.PrivateTabs = string.Join(",", PrivacyState.ParseTabs(tabsBefore).Append("Board"));
            try
            {
                var boardsNow = await svc.ListAsync("board");
                var notesNow = await svc.ListAsync("note");
                Check(log, boardsNow.Count == 4 && boardsNow.All(c => !c.IsYours) && notesNow.Any(c => c.Item?.Id == mine.Id) && !store200().Run(db => db.TemplateItems.Any(t => t.Kind == "board")),
                    "the Board tab private and hidden: no board templates of yours (notes' still)");
                Check(log, boardEntry is { Tab: "Board" } && boardEntry.TabBits == TabBits.Board && !store200().Run(db => db.BinEntries.Any(e => e.Id == boardEntry.Id))
                           && store200().Run(db => db.BinEntries.IgnoreQueryFilters().Any(e => e.Id == boardEntry.Id)),
                    "… and Recently deleted hides the deleted board template with it (kept under Board)");
            }
            finally
            {
                settings.PrivateTabs = tabsBefore;
                settings.ShowPrivate = true;
            }
            await boardUndo!();
            Check(log, (await svc.ListAsync("board")).Any(c => c.Item?.Id == boardTemplate.Id), "the tab shown again: it's back too");
        }
        finally
        {
            settings.PrivateTabs = tabsBefore;
            settings.ShowPrivate = showBefore;
            await TmplReset200(mark);
        }
    }

    // ===== the picker and the menus =====

    private static async Task TemplatePage200Async(MainWindowViewModel vm, StringBuilder log)
    {
        var mark = TmplMarkNow200();
        try
        {
            await SplitReset200(vm);
            var shell = vm.Shell!;
            var svc = Svc<TemplateService>();

            // Notes: New note ▾ → From a template…
            var notes = await PageAsync<NotesViewModel>(vm, "Notes", null, 900);
            var running = notes.NewFromTemplateCommand.ExecuteAsync(null);
            var picker = await TmplPicker200();
            Check(log, picker is { Title: "New note from a template", HasYours: false } && picker.ReadyMade.Count == 4 && picker.Yours.Count == 0 && picker.YoursHint.Contains("Save as a template"),
                $"Notes: the picker — {picker?.ReadyMade.Count} ready-made, none of yours yet");
            picker?.UseCommand.Execute(picker.ReadyMade.First(r => r.Name == "Meeting notes"));
            await running;
            var meeting = notes.Editor?.Note;
            Check(log, meeting is { Id: > 0 } && meeting.Title == "Meeting — " + Format.Date(DateTime.Now) && meeting.PlainText.Contains("Agenda"),
                $"Meeting notes: a new note, saved and open — “{meeting?.Title}”");
            Check(log, notes.PinnedNotes.Concat(notes.OtherNotes).Contains(meeting!), "… in the list");

            // Save as a template…
            running = notes.SaveAsTemplateCommand.ExecuteAsync(meeting);
            var ask = await Dialog1411<PromptDialogViewModel>();
            Check(log, ask is { Title: "Save as a template" } && ask.Value == meeting!.Title, $"Save as a template: asks for a name (“{ask?.Value}”)");
            await TmplAnswer200("Team sync");
            await running;
            var toast = Svc<ToastService>().Toasts.LastOrDefault(t => !t.IsClosing);
            Check(log, toast?.Message.StartsWith("“Team sync” is one of your templates now", StringComparison.Ordinal) == true, $"a toast says where to find it — “{toast?.Message}”");

            // the picker again: yours, renamed, deleted and back
            running = notes.NewFromTemplateCommand.ExecuteAsync(null);
            picker = await TmplPicker200();
            var row = picker?.Yours.FirstOrDefault();
            Check(log, picker is { HasYours: true } && picker.Yours.Count == 1 && row is { Name: "Team sync", IsYours: true, Summary: "Note · Who's there" },
                $"yours, under the ready-made ones: “{row?.Name}” — “{row?.Summary}”");
            var renaming = picker!.RenameCommand.ExecuteAsync(row);
            await TmplAnswer200("Weekly team sync");
            await renaming;
            Check(log, picker.Yours.FirstOrDefault()?.Name == "Weekly team sync", "Rename: the new name");
            await picker.DeleteCommand.ExecuteAsync(picker.Yours.First());
            var undo = Undo200();
            Check(log, !picker.HasYours && picker.Yours.Count == 0 && undo?.Message == "“Weekly team sync” is in Recently deleted", $"Delete: gone, with Undo — “{undo?.Message}”");
            undo?.ActCommand.Execute(null);
            await Until(() => picker.HasYours, 40);
            Check(log, picker.Yours.FirstOrDefault()?.Name == "Weekly team sync", "Undo: back in the picker");
            picker.UseCommand.Execute(picker.Yours.First());
            await running;
            // (names are encrypted: compared here, not in the database)
            bool Used() => store200().Run(db => db.TemplateItems.AsNoTracking().ToList()).Any(t => t is { Name: "Weekly team sync", UseCount: 1 });
            await Until(Used, 30);
            Check(log, notes.Editor?.Note is { Id: > 0 } again && again.Id != meeting!.Id && again.Title.StartsWith("Meeting — ", StringComparison.Ordinal) && Used(),
                "a note from yours: made, open, and the template noted as used");
            // Cancel: nothing is made
            int count = store200().Run(db => db.Notes.IgnoreQueryFilters().Count());
            running = notes.NewFromTemplateCommand.ExecuteAsync(null);
            (await TmplPicker200())?.Cancel();
            await running;
            Check(log, store200().Run(db => db.Notes.IgnoreQueryFilters().Count()) == count, "Esc: no note");

            // Projects: New project ▾ → From a template…
            var projects = await PageAsync<ProjectsViewModel>(vm, "Projects", null, 900);
            running = projects.NewFromTemplateCommand.ExecuteAsync(null);
            picker = await TmplPicker200();
            Check(log, picker is { Title: "New project from a template" } && picker.ReadyMade.Select(r => r.Name).SequenceEqual(["Trip plan", "Game idea", "Moving house", "An event"]),
                "Projects: the picker");
            picker?.UseCommand.Execute(picker.ReadyMade.First(r => r.Name == "Moving house"));
            ask = await Dialog1411<PromptDialogViewModel>();
            Check(log, ask is { Title: "New project", Value: "Moving house" }, $"asks for its name (“{ask?.Value}”)");
            await TmplAnswer200("Flat on Willow Lane");
            await running;
            await Until(() => projects.Selected?.Name == "Flat on Willow Lane" && projects.Milestones.Count == 4, 40);
            Check(log, projects is { Selected.Name: "Flat on Willow Lane", Tab: "Overview" } && projects.Milestones.Count == 4 && projects.TodoTasks.Count == 8,
                $"the project is open: {projects.Milestones.Count} milestones, {projects.TodoTasks.Count} tasks to do");
            // Esc at the name: nothing is made
            int projectCount = store200().Run(db => db.Projects.IgnoreQueryFilters().Count());
            running = projects.NewFromTemplateCommand.ExecuteAsync(null);
            picker = await TmplPicker200();
            picker?.UseCommand.Execute(picker.ReadyMade[0]);
            await TmplAnswer200(null);
            await running;
            Check(log, store200().Run(db => db.Projects.IgnoreQueryFilters().Count()) == projectCount, "Esc at its name: no project");
            // Save as a template…
            running = projects.SaveAsTemplateCommand.ExecuteAsync(null);
            ask = await Dialog1411<PromptDialogViewModel>();
            Check(log, ask is { Value: "Flat on Willow Lane" } && ask.Message?.Contains("New project ▾ → From a template") == true, $"Save as a template: “{ask?.Message}”");
            await TmplAnswer200("A move");
            await running;
            var projectTemplates = await svc.ListAsync("project");
            Check(log, projectTemplates.Any(c => c is { IsYours: true, Name: "A move", Summary: "4 milestones, 8 tasks" }), "… listed with what's in it");

            // Board: options → New board from a template…
            var board = await PageAsync<BoardViewModel>(vm, "Board", null, 900);
            running = board.NewFromTemplateCommand.ExecuteAsync(null);
            picker = await TmplPicker200();
            Check(log, picker is { Title: "New board from a template" } && picker.ReadyMade.Count == 4, "Board: the picker");
            picker?.UseCommand.Execute(picker.ReadyMade.First(r => r.Name == "Game idea"));
            ask = await Dialog1411<PromptDialogViewModel>();
            Check(log, ask is { Title: "New board", Value: "Game idea" }, $"asks for its name (“{ask?.Value}”)");
            await TmplAnswer200("Ferry captain game");
            await running;
            await Until(() => board.SelectedBoard?.Name == "Ferry captain game" && board.Stickies.Count == 8 && board.Links.Count == 7, 40);
            Check(log, board.SelectedBoard?.Name == "Ferry captain game" && board.Stickies.Count == 8 && board.Links.Count == 7 && board.Boards.Contains(board.SelectedBoard),
                $"the new board is shown: {board.Stickies.Count} notes, {board.Links.Count} lines");
            await Until(() => board.Stickies.All(s => s.Content.Length > 0), 30);
            Check(log, board.Stickies.All(s => s.Content.Length > 0), "its notes get their rich text as the board shows them");
            running = board.SaveAsTemplateCommand.ExecuteAsync(null);
            ask = await Dialog1411<PromptDialogViewModel>();
            Check(log, ask is { Value: "Ferry captain game" } && ask.Message?.Contains("Pictures") == false, "Save as a template: nothing said about pictures (none on it)");
            await TmplAnswer200("Game pitch board");
            await running;
            Check(log, (await svc.ListAsync("board")).Any(c => c is { IsYours: true, Name: "Game pitch board", Summary: "8 notes, 7 lines" }), "… listed: 8 notes, 7 lines");

            // Ctrl+K
            var palette = ActivatorUtilities.CreateInstance<CommandPaletteViewModel>(App.Services, shell, vm);
            palette.Query = "template";
            var titles = palette.Results.Select(r => r.Title).ToList();
            Check(log, titles.Contains("New note from a template") && titles.Contains("New project from a template") && titles.Contains("New board from a template"),
                "Ctrl+K “template”: a note, a project or a board from one");
            palette.Query = "weekly review";
            Check(log, palette.Results.Any(r => r.Title == "New note from a template") && palette.Results.Any(r => r.Title == "New board from a template"), "… and “weekly review” finds them");
            var item = palette.Results.First(r => r.Title == "New board from a template");
            await item.Run!();
            picker = await TmplPicker200();
            Check(log, picker is { Kind: "board" } && shell.CurrentPage is BoardViewModel, "running it: Board, with the picker open");
            picker?.Cancel();
            await Task.Delay(300);

            // Recently deleted: put back, then Open shows the templates
            var moveTemplate = projectTemplates.First(c => c.Name == "A move").Item!;
            await svc.DeleteAsync(moveTemplate);
            var bin = await PageAsync<BinViewModel>(vm, "Bin", null, 900);
            await Until(() => !bin.IsLoading && bin.Days.SelectMany(d => d.Rows).Any(r => r.Title == "A move"), 40);
            var binRow = bin.Days.SelectMany(d => d.Rows).FirstOrDefault(r => r.Title == "A move");
            Check(log, binRow is { Tab: "Projects", TabTitle: "Projects", What: "template" }, $"Recently deleted: “A move”, a template, under {binRow?.TabTitle}");
            await bin.RestoreCommand.ExecuteAsync(binRow);
            var back = Svc<ToastService>().Toasts.LastOrDefault(t => t.ActionText == "Open" && !t.IsClosing);
            Check(log, back?.Message == "“A move” is back in Projects", $"put back: “{back?.Message}”");
            back?.ActCommand.Execute(null);
            picker = await TmplPicker200();
            Check(log, picker is { Kind: "project" } && picker.Yours.Any(r => r.Name == "A move") && shell.CurrentPage is ProjectsViewModel, "Open: Projects, with its templates");
            picker?.Cancel();
        }
        finally
        {
            await TmplReset200(mark);
        }
    }

    // ===== pictures =====

    private static async Task TemplateLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var mark = TmplMarkNow200();
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await SplitReset200(vm);
            var shell = vm.Shell!;
            var svc = Svc<TemplateService>();
            var plain = TemplateService.Rich("# Agenda\n- Budget\n- The summer fair\n\n# Action items\n-");
            var note = new Note { Type = NoteType.Text, Title = "Committee meeting", Content = plain.Content, PlainText = plain.Plain };
            await store200().AddAsync(note);
            await svc.SaveNoteAsync(note, "Committee meeting");

            // the menu by New note: the kinds of note, then a template
            var notes = await PageAsync<NotesViewModel>(vm, "Notes", null, 1200);
            var view = FindVisuals<NotesView>(window).FirstOrDefault(v => v.IsVisible);
            var menu = view?.NewMenuButton.ContextMenu;
            if (menu != null)
            {
                menu.PlacementTarget = view!.NewMenuButton;
                menu.IsOpen = true;
                await Task.Delay(400);
                // (then, 2.0.0's item 24, text from a picture)
                var last = menu.ItemContainerGenerator.ContainerFromIndex(NotesViewModel.NewTypes.Count + 1) as MenuItem;
                var first = menu.ItemContainerGenerator.ContainerFromIndex(0) as MenuItem;
                Check(log, menu.Items.Count == NotesViewModel.NewTypes.Count + 2 + NotesViewModel.FromPictureChoices.Count && last?.Header as string == "From a template…"
                           && last.Icon as string == Glyphs.Page && first?.Header as string == NotesViewModel.NewTypes[0].Label && menu.Items[NotesViewModel.NewTypes.Count] is Separator,
                    $"New note ▾: {NotesViewModel.NewTypes.Count} kinds of note, a line, “{last?.Header}” ({first?.Header} first)");
                last?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, last));
                menu.IsOpen = false;
                var fromMenu = await TmplPicker200();
                Check(log, fromMenu is { Kind: "note" }, "… which opens the picker");
                fromMenu?.Cancel();
                await Task.Delay(300);
            }
            else Check(log, false, "New note ▾ has its menu");

            // the pickers
            var running = notes.NewFromTemplateCommand.ExecuteAsync(null);
            var picker = await TmplPicker200();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "templates-notes.png"));
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "templates-notes-dark.png"));
            settings.Theme = theme;
            await Task.Delay(600);
            picker?.UseCommand.Execute(picker.ReadyMade[0]);
            await running;
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "template-note-weekly.png"));
            running = notes.NewFromTemplateCommand.ExecuteAsync(null);
            picker = await TmplPicker200();
            picker?.UseCommand.Execute(picker.ReadyMade.First(r => r.Name == "Trip plan"));
            await running;
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "template-note-trip.png"));

            // Projects: New project ▾, the picker, a game idea
            var projects = await PageAsync<ProjectsViewModel>(vm, "Projects", null, 1200);
            var pview = FindVisuals<ProjectsView>(window).FirstOrDefault(v => v.IsVisible);
            var pmenu = pview?.NewMenuButton.ContextMenu;
            if (pmenu != null)
            {
                pmenu.PlacementTarget = pview!.NewMenuButton;
                pmenu.IsOpen = true;
                await Task.Delay(400);
                var items = pmenu.Items.OfType<MenuItem>().ToList();
                Check(log, items.Count == 2 && items[0] is { Header: "Blank project" } && items[0].Command == projects.NewProjectCommand
                           && items[1] is { Header: "From a template…" } && items[1].Command == projects.NewFromTemplateCommand,
                    "New project ▾: a blank project, or from a template");
                pmenu.IsOpen = false;
                Check(log, DockPanel.GetDock(pview.Filters) == Dock.Right && pview.OverviewHeader.ActualWidth >= 720,
                    $"wide ({pview.OverviewHeader.ActualWidth:0} px): Active, Ideas, Done, All beside the title");
            }
            else Check(log, false, "New project ▾ has its menu");
            running = projects.NewFromTemplateCommand.ExecuteAsync(null);
            picker = await TmplPicker200();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "templates-projects.png"));
            picker?.UseCommand.Execute(picker.ReadyMade.First(r => r.Name == "Game idea"));
            await TmplAnswer200("Lantern keeper");
            await running;
            await Task.Delay(1200);
            Capture(window, Path.Combine(dir, "template-project-game.png"));
            projects.Tab = "Tasks";
            await Task.Delay(1200);
            Capture(window, Path.Combine(dir, "template-project-game-tasks.png"));
            // (the page keeps its tab: back on the overview, for the checks after this one)
            projects.Tab = "Overview";

            // boards from each ready-made one
            var board = await PageAsync<BoardViewModel>(vm, "Board", null, 1200);
            running = board.NewFromTemplateCommand.ExecuteAsync(null);
            picker = await TmplPicker200();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "templates-boards.png"));
            picker?.Cancel();
            await running;
            foreach (var (name, file) in new[] { ("Weekly review", "weekly"), ("Game idea", "game"), ("Trip plan", "trip"), ("Meeting", "meeting") })
            {
                running = board.NewFromTemplateCommand.ExecuteAsync(null);
                picker = await TmplPicker200();
                picker?.UseCommand.Execute(picker.ReadyMade.First(r => r.Name == name));
                await TmplAnswer200(name + " (a look)");
                await running;
                await Until(() => board.SelectedBoard?.Name == name + " (a look)" && board.Stickies.Count > 0, 40);
                await Task.Delay(1200);
                Capture(window, Path.Combine(dir, $"template-board-{file}.png"));
            }

            // beside another tab: the filters go under the title, which keeps its room (the list of projects, not one open)
            await projects.BackCommand.ExecuteAsync(null);
            await PageAsync<NotesViewModel>(vm, "Notes", null, 900);
            await shell.OpenBesideAsync("Projects");
            await Until(() => shell.SidePage is ProjectsViewModel, 40);
            await Task.Delay(1200);
            var side = FindVisuals<ProjectsView>(window).FirstOrDefault(v => v.IsVisible && ReferenceEquals(v.DataContext, shell.SidePage));
            var title = side == null ? null : FindVisuals<TextBlock>(side.OverviewHeader).FirstOrDefault(t => t.Text == "Projects" && t.IsVisible);
            var header = title == null ? null : VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(title)) as DockPanel;
            double room = header == null ? -1 : header.ActualWidth - header.Children.OfType<FrameworkElement>().Where(c => DockPanel.GetDock(c) == Dock.Right && c.IsVisible)
                .Sum(c => c.ActualWidth + c.Margin.Left + c.Margin.Right);
            var newGrid = side?.NewMenuButton.Parent as FrameworkElement;
            Check(log, header != null && ReferenceEquals(header, side!.OverviewHeader) && newGrid != null && newGrid.ActualWidth < 200 && room > 200
                       && DockPanel.GetDock(side.Filters) == Dock.Bottom && side.Filters.ActualWidth > 0,
                $"beside Notes ({side?.ActualWidth:0} px): the filters go under the title; New project ▾ is {newGrid?.ActualWidth:0} px, the title has {room:0} px");
            Capture(window, Path.Combine(dir, "templates-projects-beside.png"));
            await SplitReset200(vm);
        }
        finally
        {
            settings.Theme = theme;
            await TmplReset200(mark);
        }
    }
}
#endif
