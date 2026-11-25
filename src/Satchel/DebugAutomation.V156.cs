#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.EntityFrameworkCore;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 1.5.6 checks (<c>--debug-v156-test &lt;dir&gt;</c>, <c>--debug-v156-only part,part</c>): Worlds — the kinds and
/// their details, rich text as Markdown, the design document's template, the shelf and a new world (named in the prompt),
/// pages (details, a picture, [[links]] typed in the page, relations, a page from the list saved without its text, delete +
/// Undo), the relations graph, the design document, the example world, links from elsewhere (picker, opening a page, the
/// Links tab), export to the Library (again = the same document), search, privacy, deleting a world + Undo, screenshots.
/// Made-up names only (the repo is public).
/// </summary>
internal static partial class DebugAutomation
{
    private static int _world156, _rook156, _docks156, _gull156, _example156;

    private static async Task V156TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1900;
        window.Height = 1150;
        await Task.Delay(600);
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = false;
        settings.Current.HiddenTabs = "";
        settings.Current.AutoLockMinutes = 0;
        settings.Current.LockOnSessionLock = false;
        await Task.Delay(300);
        UiCommands.LinkCatcher = _ => { };
        try
        {
            foreach (var (name, part) in new (string, Func<Task>)[]
                     {
                         ("Kinds and Markdown", () => { Model156(log); return Task.CompletedTask; }),
                         ("The shelf and a new world", () => Shelf156Async(window, vm, dir, log)),
                         ("Pages", () => Pages156Async(window, vm, dir, log)),
                         ("Relations graph and design document", () => Graph156Async(window, vm, dir, log)),
                         ("The example world", () => Example156Async(window, vm, dir, log)),
                         ("Links from elsewhere", () => Links156Async(window, vm, log)),
                         ("Export to the Library", () => Export156Async(window, vm, dir, log)),
                         ("Search and privacy", () => Privacy156Async(vm, log)),
                         ("Deleting a world", () => Delete156Async(window, vm, dir, log)),
                     })
            {
                if (Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v156-only").Skip(1).FirstOrDefault() is { } only
                    && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                try { await part(); }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                File.WriteAllText(Path.Combine(dir, "v156.txt"), log.ToString());
            }
        }
        finally { UiCommands.LinkCatcher = null; }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v156.txt"), log.ToString());
    }

    private static byte[] Png156(Color color)
    {
        var bitmap = new RenderTargetBitmap(64, 64, 96, 96, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(color), null, new Rect(0, 0, 64, 64));
            dc.DrawEllipse(Brushes.White, null, new Point(32, 26), 12, 12);
        }
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    private sealed record Row156(string Title, string Content, string Text, string FieldsJson, byte[]? Picture, byte[]? Thumb, WorldPageKind Kind);

    private static Row156? Row156Of(int id) => Svc<DataStore>().Run(db => db.WorldPages.IgnoreQueryFilters().Where(p => p.Id == id)
        .Select(p => new Row156(p.Title, p.Content, p.Text, p.FieldsJson, p.Picture, p.Thumb, p.Kind)).FirstOrDefault());

    private static async Task<WorldsViewModel> Worlds156Async(MainWindowViewModel vm, object? parameter = null)
    {
        var page = await PageAsync<WorldsViewModel>(vm, "Worlds", parameter, 900);
        await Until(() => !page.IsLoading, 40);
        return page;
    }

    // ===== kinds, Markdown, the template =====

    private static void Model156(StringBuilder log)
    {
        var kinds = WorldKinds.All;
        Check(log, kinds.Count == 10 && kinds.Select(k => k.Kind).Distinct().Count() == 10 && kinds.All(k => k.Glyph.Length > 0 && k.Plural.Length > 0)
                   && kinds.All(k => k.Color is not ("purple" or "violet" or "indigo")),
            $"ten kinds of page, each with its own icon and colour (no purple): {string.Join(", ", kinds.Select(k => k.Name))}");
        var page = new WorldPage { Kind = WorldPageKind.Character, Title = "Captain Rook" };
        page.SetField("Role", "Smuggler");
        page.SetField("Age", "52");
        page.SetField("Goal", "One last run");
        page.SetField("Flaw", "");
        Check(log, page.Fields.Count == 3 && page.FieldsLine == "Role: Smuggler · Age: 52 · Goal: One last run" && page.Fields["role"] == "Smuggler",
            $"a character's details, kept as JSON, read back (any case), the card line: {page.FieldsLine}");
        page.Kind = WorldPageKind.Place;
        Check(log, page.Info.Fields.Contains("Climate") && page.KindName == "Place" && page.DisplayTitle == "Captain Rook", "a page turned into a place asks for a place's details");
        Check(log, new WorldPage { Kind = WorldPageKind.Item }.DisplayTitle == "Untitled item", "an empty title reads as Untitled item");

        // rich text as Markdown
        var doc = new FlowDocument();
        doc.Blocks.Add(new Paragraph(new Run("Harbour")) { FontSize = 24, FontWeight = FontWeights.Bold });
        var p = new Paragraph(new Run("A "));
        p.Inlines.Add(new Bold(new Run("rough")));
        p.Inlines.Add(new Run(" town with "));
        p.Inlines.Add(new Italic(new Run("salt")));
        p.Inlines.Add(new Run(" in the air — see "));
        p.Inlines.Add(new Hyperlink(new Run("the docks")) { NavigateUri = new Uri("satchel://page/7") });
        p.Inlines.Add(new Run("."));
        doc.Blocks.Add(p);
        doc.Blocks.Add(new Paragraph(new Run("Smells")) { FontSize = 19, FontWeight = FontWeights.SemiBold });
        doc.Blocks.Add(RichTextEditor.CheckItem("Tar", true));
        doc.Blocks.Add(RichTextEditor.CheckItem("Fish", false, 1));
        var list = new List { MarkerStyle = TextMarkerStyle.Disc };
        list.ListItems.Add(new ListItem(new Paragraph(new Run("Gulls"))));
        list.ListItems.Add(new ListItem(new Paragraph(new Run("Rope_ends"))));
        doc.Blocks.Add(list);
        var md = RichMarkdown.FromRich(RichTextEditor.SerializeDocument(doc).Content, 3);
        var want = "### Harbour\n\nA **rough** town with *salt* in the air — see [the docks](satchel://page/7).\n\n#### Smells\n\n- [x] Tar\n  - [ ] Fish\n- Gulls\n- Rope\\_ends";
        Check(log, md == want, $"rich text as Markdown (headings one level down, bold, italic, a link, checklist with a sub-item, a list, escaped _):\n{md}");

        // the design document's template
        var (content, text) = WorldTemplates.DesignDocument("A smuggling game on a windy coast.", ("Captain Rook", "satchel://page/3"));
        var gdd = RichMarkdown.FromRich(content, 2);
        Check(log, gdd.Contains("### Core loop") && gdd.Contains("*What does the player do every 30 seconds?") && gdd.Contains("- [ ] Prototype the core loop")
                   && gdd.Contains("A smuggling game on a windy coast.") && gdd.Contains("[Captain Rook](satchel://page/3)") && text.Contains("Scope and milestones"),
            "the design document's template: a heading and a question per part, the pitch, a link, the milestones as a checklist");
    }

    // ===== the shelf, a new world =====

    private static async Task Shelf156Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Worlds156Async(vm);
        Check(log, page.IsShelf && !page.HasWorlds, "Worlds opens on an empty shelf");
        Capture(window, Path.Combine(dir, "shelf-empty.png"));
        var making = page.NewWorldCommand.ExecuteAsync(null);
        var prompt = await Dialog1411<PromptDialogViewModel>();
        Check(log, prompt != null, "New world asks for a name");
        if (prompt == null) return;
        prompt.Value = "Gull Coast";
        prompt.ConfirmCommand.Execute(null);
        await making;
        await Until(() => page.InWorld && !page.IsLoading, 40);
        _world156 = page.World?.Id ?? 0;
        Check(log, page.InWorld && page.World?.Name == "Gull Coast" && page.HasDesign && page.IsEmptyWorld && page.IsPagesView,
            "the new world opens: its design document is there to fill in, no pages yet");
        page.World!.Pitch = "A smuggling game on a windy coast.";
        page.World.Genre = "Stealth adventure";
        page.SetColorCommand.Execute("cyan");
        page.SetIconCommand.Execute(Core.Glyphs.Flag);
        await page.SaveAsync();
        var saved = Svc<DataStore>().Run(db => db.Worlds.Where(w => w.Id == _world156).Select(w => new { w.Name, w.Pitch, w.Genre, w.Color, w.Icon }).First());
        Check(log, saved.Pitch == "A smuggling game on a windy coast." && saved.Genre == "Stealth adventure" && saved.Color == "cyan" && saved.Icon == Core.Glyphs.Flag,
            "its pitch, genre, colour and icon are saved");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "world-empty.png"));
    }

    // ===== pages =====

    private static async Task Pages156Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Worlds156Async(vm, $"world:{_world156}");
        var character = WorldKinds.Of(WorldPageKind.Character);
        await page.NewPageCommand.ExecuteAsync(character);
        var rook = page.Page;
        Check(log, rook is { Kind: WorldPageKind.Character, Id: > 0 } && page.Fields.Select(f => f.Name).SequenceEqual(character.Fields),
            $"New page → Character: it opens with a character's details ({string.Join(", ", page.Fields.Select(f => f.Name))})");
        if (rook == null) return;
        _rook156 = rook.Id;
        rook.Title = "Captain Rook";
        rook.Summary = "Smuggler with a conscience";
        page.Fields.First(f => f.Name == "Role").Value = "Smuggler";
        page.Fields.First(f => f.Name == "Goal").Value = "One last run";
        page.SetPicture(Png156(Color.FromRgb(0x2F, 0x7F, 0x96)));
        await Until(() => Row156Of(_rook156) is { Title: "Captain Rook", Picture: not null }, 60);
        var row = Row156Of(_rook156);
        Check(log, row is { Title: "Captain Rook", Thumb.Length: > 0 } && row.FieldsJson.Contains("Smuggler") && rook.HasPicture,
            "typed in: saved a moment later (title, details, the picture and its small copy for the card)");
        Check(log, page.Groups.Count == 1 && page.Groups[0].Kind.Kind == WorldPageKind.Character && page.Groups[0].Pages.Contains(rook) && !page.IsEmptyWorld,
            "its card is under Characters");

        await page.NewPageCommand.ExecuteAsync(WorldKinds.Of(WorldPageKind.Place));
        var docks = page.Page!;
        _docks156 = docks.Id;
        docks.Title = "Saltmarsh Docks";
        docks.Summary = "Where the night boats tie up";
        await page.SaveAsync();
        // back to Rook: a relation, and a [[link]] typed in the text
        await page.OpenPageCommand.ExecuteAsync(rook);
        page.RelationTarget = page.RelationTargets.FirstOrDefault(p => p.Id == _docks156);
        page.RelationLabel = "lives in";
        await page.AddRelationCommand.ExecuteAsync(null);
        Check(log, page.Relations.Count == 1 && page.Relations[0].From == rook && page.Relations[0].To.Id == _docks156 && page.Relations[0].Label == "lives in"
                   && page.RelationTargets.All(p => p.Id != _rook156 && p.Kind != WorldPageKind.Design),
            "a relation: Captain Rook · lives in · Saltmarsh Docks (the list offers the other pages, not itself or the design document)");
        RichTextEditor? editor = null;
        await Until(() => (editor = FindVisuals<RichTextEditor>(window).FirstOrDefault(e => e.Name == "PageEditor" && e.IsVisible)) != null, 40);
        Check(log, editor?.LinkSelf == "page/" + _rook156, $"the page's editor knows which page it is ({editor?.LinkSelf})");
        if (editor != null)
        {
            editor.FocusEditor();
            editor.Editor.CaretPosition = editor.Editor.Document.ContentEnd.GetInsertionPosition(LogicalDirection.Backward);
            editor.TypeText("Ties up at ");
            editor.BeginLink();
            await Until(() => editor.IsLinkPickerOpen, 40);
            var openAfterBrackets = editor.IsLinkPickerOpen;
            var direct = await Svc<LinkService>().SearchAsync("", 10, editor.LinkSelf);
            log.AppendLine($"     (the picker's search on its own: {direct.Count} things; the text before the caret ends with [[: {editor.Editor.CaretPosition.GetTextInRun(LogicalDirection.Backward).EndsWith("[[", StringComparison.Ordinal)})");
            editor.TypeText("Saltm");
            await Task.Delay(150);
            log.AppendLine($"     (picker open after [[ {openAfterBrackets}, after typing {editor.IsLinkPickerOpen}; focus {System.Windows.Input.Keyboard.FocusedElement?.GetType().Name} {(System.Windows.Input.Keyboard.FocusedElement as FrameworkElement)?.Name})");
            LinkItem? pick = null;
            await Until(() => (pick = editor.LinkList.Items.OfType<LinkItem>().FirstOrDefault(i => i.Kind == "page" && i.Id == _docks156)) != null, 50);
            Check(log, pick is { KindName: "Place" } && pick.Subtitle == "Place · Gull Coast", $"[[ offers the world's pages: {pick?.Title} — {pick?.Subtitle}");
            CaptureWithPopup155(window, editor.LinkPopup, Path.Combine(dir, "page-link-picker.png"));
            if (pick != null) editor.InsertLink(pick);
            await page.SaveAsync();
        }
        row = Row156Of(_rook156);
        Check(log, row != null && LinkService.LinksInRich(row.Content).Contains("page/" + _docks156) && row.Text.Contains("Ties up at Saltmarsh Docks"),
            "the link is saved with the page's text");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "page-open.png"));

        var back = await Svc<LinkService>().BacklinksAsync("page", _docks156);
        Check(log, back.Count == 1 && back[0].Id == _rook156 && back[0].KindName == "Character", $"Saltmarsh Docks is linked from: {string.Join(", ", back.Select(b => b.Title + " (" + b.KindName + ")"))}");

        // a page from the list (its text not read) changes kind: the text stays
        await page.ClosePageCommand.ExecuteAsync(null);
        await page.CloseWorldCommand.ExecuteAsync(null);
        page = await Worlds156Async(vm, $"world:{_world156}");
        var listed = page.Pages.First(p => p.Id == _rook156);
        Check(log, listed.Content.Length == 0, "a page in the list hasn't read its text");
        listed.Kind = WorldPageKind.Faction;
        await page.SaveAsync();
        row = Row156Of(_rook156);
        Check(log, row is { Kind: WorldPageKind.Faction } && LinkService.LinksInRich(row.Content).Contains("page/" + _docks156) && row.Picture != null,
            "it's saved as a faction — its text and picture untouched (only the changed columns are written)");
        listed.Kind = WorldPageKind.Character;
        await page.SaveAsync();

        // the side list and search
        page.SetKindCommand.Execute(page.Kinds.First(k => k.Kind?.Kind == WorldPageKind.Place));
        Check(log, page.Groups.Count == 1 && page.Groups[0].Pages.Single().Id == _docks156 && page.Kinds.First(k => k.Kind == null).Count == 2,
            "Places shows only the docks (All pages counts 2)");
        page.SetKindCommand.Execute(page.Kinds[0]);
        page.Search = "conscience";
        Check(log, page.Groups.SelectMany(g => g.Pages).Select(p => p.Id).SequenceEqual([_rook156]), "find: a word from a summary");
        page.Search = "one last";
        Check(log, page.Groups.SelectMany(g => g.Pages).Select(p => p.Id).SequenceEqual([_rook156]), "find: words from a detail");
        page.Search = "zzz";
        Check(log, page.NothingFound, "nothing matches: it says so");
        page.Search = "";

        // delete + Undo
        var docksPage = page.Pages.First(p => p.Id == _docks156);
        await page.DeletePageCommand.ExecuteAsync(docksPage);
        var gone = Row156Of(_docks156) == null && page.Pages.All(p => p.Id != _docks156)
                   && Svc<DataStore>().Run(db => db.WorldRelations.IgnoreQueryFilters().Count(r => r.WorldId == _world156)) == 0;
        Check(log, gone, "Delete page: gone, with its relation");
        var toast = Svc<ToastService>().Toasts.LastOrDefault(t => t.Message.StartsWith("Deleted Saltmarsh Docks", StringComparison.Ordinal));
        toast?.ActCommand.Execute(null);
        await Until(() => page.Pages.Any(p => p.Id == _docks156), 50);
        Check(log, toast?.ActionText == "Undo" && page.Pages.Any(p => p.Id == _docks156)
                   && Svc<DataStore>().Run(db => db.WorldRelations.Count(r => r.WorldId == _world156)) == 1,
            "Undo: back with the same id and its relation (so links to it work again)");
        // Undo reads the pages again: new objects, without their text until they open — saving one must not write an empty text
        var designId = page.Design?.Id ?? 0;
        page.Pages.First(p => p.Id == _rook156).Summary = "Smuggler with a conscience, still";
        await page.SaveAsync();
        Check(log, page.Design is { Content.Length: > 0 } && Row156Of(designId)?.Text.Contains("Core loop") == true
                   && LinkService.LinksInRich(Row156Of(_rook156)?.Content).Contains("page/" + _docks156),
            "after the reload the design document is read again, and a page changed from the list keeps its text (it isn't saved empty)");
        page.Pages.First(p => p.Id == _rook156).Summary = "Smuggler with a conscience";
        await page.SaveAsync();
    }

    // ===== the graph and the design document =====

    private static async Task Graph156Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Worlds156Async(vm, $"world:{_world156}");
        await page.NewPageCommand.ExecuteAsync(WorldKinds.Of(WorldPageKind.Item));
        var lamp = page.Page!;
        lamp.Title = "Storm lamp";
        (lamp.Content, lamp.Text) = WorldTemplates.Rich("Belongs to ", ("Captain Rook", LinkService.UriOf("page", _rook156)));
        await page.SaveAsync();
        _gull156 = lamp.Id;
        await page.SetViewCommand.ExecuteAsync("relations");
        var graph = page.Graph;
        Check(log, page.IsRelationsView && !page.HasPage && graph is { Nodes.Count: 3 } && graph.Edges.Count == 2,
            $"Relations: the world's pages ({graph?.Nodes.Count}) and what joins them ({graph?.Edges.Count}) — the design document isn't in it");
        var named = graph?.Labels?.Values.ToList() ?? [];
        Check(log, named.SequenceEqual(["lives in"]), $"the relation's name is on its string; the [[link]] (lamp → Rook) has none: {string.Join(", ", named)}");
        LinkGraph? control = null;
        await Until(() => (control = FindVisuals<LinkGraph>(window).FirstOrDefault(g => g.IsVisible)) != null, 40);
        if (control != null)
        {
            for (int i = 0; i < 300; i++) control.Step();
            control.FitAll();
        }
        page.GraphSelected = "page/" + _rook156;
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "relations.png"));
        page.GraphSelected = null;
        await page.OpenGraphItemAsync(graph!.Nodes.First(n => n.Id == _docks156));
        Check(log, page.IsPagesView && page.Page?.Id == _docks156, "a double-click in the graph opens the page");
        await page.ClosePageCommand.ExecuteAsync(null);

        await page.SetViewCommand.ExecuteAsync("design");
        RichTextEditor? design = null;
        await Until(() => (design = FindVisuals<RichTextEditor>(window).FirstOrDefault(e => e.Name == "DesignEditor" && e.IsVisible)) != null
                          && new TextRange(design.Editor.Document.ContentStart, design.Editor.Document.ContentEnd).Text.Contains("Core loop"), 40);
        Check(log, page.IsDesignView && design != null && design.LinkSelf == "page/" + page.Design?.Id
                   && new TextRange(design.Editor.Document.ContentStart, design.Editor.Document.ContentEnd).Text.Contains("Core loop"),
            "Design document: the template in its editor");
        if (design != null)
        {
            design.FocusEditor();
            design.Editor.CaretPosition = design.Editor.Document.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
            design.TypeText("Working title: Gull Coast. ");
            await page.SaveAsync();
            Check(log, Row156Of(page.Design!.Id)?.Text.StartsWith("Working title: Gull Coast.", StringComparison.Ordinal) == true, "what's typed in it is saved");
        }
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "design.png"));
        Check(log, page.OnEscape() && page.IsPagesView, "Esc: back to the pages");
    }

    // ===== the example =====

    private static async Task Example156Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Worlds156Async(vm);
        if (page.InWorld) await page.CloseWorldCommand.ExecuteAsync(null);
        await page.TryExampleCommand.ExecuteAsync(null);
        await Until(() => page.World?.Name == "Lanterns of Vell" && !page.IsLoading, 50);
        _example156 = page.World?.Id ?? 0;
        var pages = page.Pages.Where(p => p.Kind != WorldPageKind.Design).ToList();
        var relations = Svc<DataStore>().Run(db => db.WorldRelations.Count(r => r.WorldId == _example156));
        Check(log, pages.Count == 9 && relations == 9 && page.HasDesign && page.Groups.Count == 7,
            $"Try an example: Lanterns of Vell — {pages.Count} pages in {page.Groups.Count} kinds, {relations} relations, a design document");
        var wren = pages.First(p => p.Title == "Wren");
        var back = await Svc<LinkService>().BacklinksAsync("page", wren.Id);
        Check(log, back.Select(b => b.Title).OrderBy(t => t).SequenceEqual(["Game design document", "Light the first lantern"]),
            $"Wren is linked from: {string.Join(", ", back.Select(b => b.Title))}");
        await page.SetViewCommand.ExecuteAsync("relations");
        Check(log, page.Graph is { Nodes.Count: 9 } && page.Graph.Edges.Count >= 9 && page.Graph.Labels?.Count == 9,
            $"its graph: {page.Graph?.Nodes.Count} pages, {page.Graph?.Edges.Count} strings, {page.Graph?.Labels?.Count} named");
        var control = FindVisuals<LinkGraph>(window).FirstOrDefault(g => g.IsVisible);
        if (control != null)
        {
            for (int i = 0; i < 400; i++) control.Step();
            control.FitAll();
        }
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "example-relations.png"));
        await page.SetViewCommand.ExecuteAsync("pages");
        await page.OpenPageCommand.ExecuteAsync(wren);
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "example-wren.png"));
        await page.ClosePageCommand.ExecuteAsync(null);
        await page.CloseWorldCommand.ExecuteAsync(null);
        await Task.Delay(400);
        Check(log, page.IsShelf && page.Shelf.Count == 2 && page.Shelf.Any(c => c.CountsText.Contains("2 characters", StringComparison.Ordinal)),
            $"the shelf: two worlds — {string.Join(" | ", page.Shelf.Select(c => c.World.Name + ": " + c.CountsText))}");
        Capture(window, Path.Combine(dir, "shelf.png"));
    }

    // ===== links from elsewhere =====

    private static async Task Links156Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var links = Svc<LinkService>();
        links.ItemsChanged();
        var found = await links.SearchAsync("Wren", 10);
        var wren = found.FirstOrDefault(i => i.Kind == "page");
        Check(log, wren is { KindName: "Character", Subtitle: "Character · Lanterns of Vell" }, $"a note's [[ finds world pages: {wren?.Title} — {wren?.Subtitle}");
        var world = (await links.SearchAsync("Gull Coast", 10)).FirstOrDefault(i => i.Kind == "world");
        Check(log, world is { KindName: "World" }, "…and worlds");
        if (wren == null) return;
        RichTextEditor.OpenLink(wren.Uri);
        var shell = vm.Shell!;
        await Until(() => shell.SelectedItem?.Key == "Worlds" && shell.GetPage<WorldsViewModel>("Worlds")?.Page?.Id == wren.Id, 60);
        var page = shell.GetPage<WorldsViewModel>("Worlds");
        Check(log, page?.Page?.Id == wren.Id && page.World?.Id == _example156, "a link to a page opens Worlds at that page, in its world");
        RichTextEditor.OpenLink(LinkService.UriOf("world", _world156));
        await Until(() => page?.World?.Id == _world156 && page.Page == null, 60);
        Check(log, page?.World?.Id == _world156 && page.Page == null, "a link to a world opens the world");

        var tab = await PageAsync<LinksViewModel>(vm, "Links", null, 900);
        await Until(() => tab.Graph != null && !tab.IsLoading, 50);
        var withWorlds = tab.Graph?.Nodes.Count(n => n.Kind == "page") ?? 0;
        tab.ShowWorlds = false;
        var without = tab.Graph?.Nodes.Count(n => n.Kind is "page" or "world") ?? -1;
        tab.ShowWorlds = true;
        Check(log, withWorlds >= 9 && without == 0, $"the Links tab shows world pages ({withWorlds}) and Worlds off hides them");
    }

    // ===== export =====

    private static async Task Export156Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Worlds156Async(vm, $"world:{_world156}");
        await page.ExportCommand.ExecuteAsync(null);
        var id = page.LastExportId ?? 0;
        var doc = Svc<DataStore>().Run(db => db.LibraryDocs.Where(d => d.Id == id).Select(d => new { d.Title, d.Markdown, d.FolderId }).FirstOrDefault());
        var folder = doc?.FolderId is int folderId ? Svc<DataStore>().Run(db => db.LibraryFolders.Where(f => f.Id == folderId).Select(f => f.Name).FirstOrDefault()) : null;
        var assets = Svc<DataStore>().Run(db => db.DocAssets.Count(a => a.DocId == id));
        var md = doc?.Markdown ?? "";
        File.WriteAllText(Path.Combine(dir, "export.md"), md);
        Check(log, doc?.Title == "Gull Coast" && folder == "Worlds" && md.StartsWith("# Gull Coast\n\n*A smuggling game on a windy coast.*", StringComparison.Ordinal)
                   && md.Contains("**Genre:** Stealth adventure") && md.Contains("## Game design document") && md.Contains("Working title: Gull Coast.")
                   && md.Contains("### Core loop"),
            "Export: a document called Gull Coast in the Library's Worlds folder — the pitch, the genre, the design document");
        Check(log, md.Contains("## Characters\n\n### Captain Rook") && md.Contains("- **Role:** Smuggler") && md.Contains("*Smuggler with a conscience*")
                   && md.Contains($"**Relations:** lives in [Saltmarsh Docks](satchel://page/{_docks156})")
                   && md.Contains($"Ties up at [Saltmarsh Docks](satchel://page/{_docks156})") && md.Contains("## Items\n\n### Storm lamp"),
            "…then each kind: Captain Rook's details, relation and text (its link kept), the docks, the lamp");
        Check(log, assets == 1 && md.Contains($"![Captain Rook](captain-rook-{_rook156}.png)"), $"Captain Rook's picture goes with it ({assets} picture)");
        // again: the same document
        var rook = page.Pages.First(p => p.Id == _rook156);
        rook.Title = "Captain Rook the Younger";
        await page.SaveAsync();
        var storedTitle = Row156Of(_rook156)?.Title;
        log.AppendLine($"     (renamed: the database has \"{storedTitle}\"; the page object is {(ReferenceEquals(vm.Shell!.GetPage<WorldsViewModel>("Worlds"), page) ? "the shell's" : "not the shell's")})");
        var stampBefore = Svc<DataStore>().Run(db => db.LibraryDocs.IgnoreQueryFilters().Where(d => d.Id == id).Select(d => d.UpdatedAt).FirstOrDefault());
        var fresh = Svc<DataStore>().Run(db => db.WorldPages.Where(p => p.WorldId == _world156).ToList());
        var freshMd = WorldExport.ToMarkdown(page.World!, fresh, [], []);
        Exception? exportError = null;
        try { await page.ExportCommand.ExecuteAsync(null); }
        catch (Exception ex) { exportError = ex; }
        var stampAfter = Svc<DataStore>().Run(db => db.LibraryDocs.IgnoreQueryFilters().Where(d => d.Id == id).Select(d => d.UpdatedAt).FirstOrDefault());
        log.AppendLine($"     (export again: the document's stamp {stampBefore:HH:mm:ss.fff} → {stampAfter:HH:mm:ss.fff}; a fresh build has the new name {freshMd.Contains("Younger")}; error {exportError?.GetType().Name} {exportError?.Message}; world.ExportDocId {page.World?.ExportDocId}; command running {page.ExportCommand.IsRunning}, can run {page.ExportCommand.CanExecute(null)})");
        if (stampAfter == stampBefore)
        {
            var direct = await Svc<WorldService>().ExportAsync(page.World!);
            var stampDirect = Svc<DataStore>().Run(db => db.LibraryDocs.IgnoreQueryFilters().Where(d => d.Id == id).Select(d => d.UpdatedAt).FirstOrDefault());
            log.AppendLine($"     (called directly: id {direct}, stamp {stampDirect:HH:mm:ss.fff})");
        }
        var again = Svc<DataStore>().Run(db => db.LibraryDocs.Where(d => d.Id == id).Select(d => d.Markdown).FirstOrDefault()) ?? "";
        var docs = Svc<DataStore>().Run(db => db.LibraryDocs.Count());
        var againAssets = Svc<DataStore>().Run(db => db.DocAssets.Count(a => a.DocId == id));
        File.WriteAllText(Path.Combine(dir, "export-again.md"), again);
        Check(log, page.LastExportId == id && again.Contains("### Captain Rook the Younger") && againAssets == 1,
            $"exporting again updates the same document (id {page.LastExportId} vs {id}, renamed: {again.Contains("### Captain Rook the Younger")}, pictures {againAssets}; {docs} in the Library)");
        rook.Title = "Captain Rook";
        await page.SaveAsync();
        var toast = Svc<ToastService>().Toasts.LastOrDefault(t => t.Message.StartsWith("Gull Coast is in the Library", StringComparison.Ordinal));
        toast?.ActCommand.Execute(null);
        var shell = vm.Shell!;
        await Until(() => shell.SelectedItem?.Key == "Library" && shell.GetPage<LibraryViewModel>("Library")?.SelectedDoc?.Id == id, 60);
        Check(log, shell.GetPage<LibraryViewModel>("Library")?.SelectedDoc?.Id == id, "the toast's Open shows it in the Library");
        await Task.Delay(1500);
        Capture(window, Path.Combine(dir, "export-library.png"));
    }

    // ===== search, privacy =====

    private static async Task Privacy156Async(MainWindowViewModel vm, StringBuilder log)
    {
        var search = Svc<SearchService>();
        var results = SearchService.Filter(await search.BuildIndexAsync(), "Rook");
        var hit = results.FirstOrDefault(r => r.Page == "Worlds");
        Check(log, hit is { Kind: "Character", Title: "Captain Rook" } && hit.Parameter as string == $"page:{_rook156}" && hit.Subtitle.StartsWith("Gull Coast", StringComparison.Ordinal),
            $"search finds the page: {hit?.Kind} {hit?.Title} — {hit?.Subtitle}");
        var page = await Worlds156Async(vm, $"world:{_world156}");
        var privacy = Svc<PrivacyService>();
        Core.PrivacyState.ShowPrivate = false;
        var rook = page.Pages.First(p => p.Id == _rook156);
        await privacy.SetAsync(rook, true, quiet: true);
        // something turned private while hidden: the shell reads the current page again (a new page object, opened where it was)
        await Until(() => !ReferenceEquals(vm.Shell!.GetPage<WorldsViewModel>("Worlds"), page) && vm.Shell.GetPage<WorldsViewModel>("Worlds") is { World: not null, IsLoading: false }, 60);
        page = vm.Shell!.GetPage<WorldsViewModel>("Worlds")!;
        await Until(() => page.Pages.All(p => p.Id != _rook156), 50);
        Svc<LinkService>().ItemsChanged();
        var picker = await Svc<LinkService>().SearchAsync("Rook", 10);
        var inWorld = page.Pages.Any(p => p.Id == _rook156);
        var inPicker = picker.Any(i => i.Id == _rook156 && i.Kind == "page");
        var inSearch = SearchService.Filter(await search.BuildIndexAsync(), "Rook").Any(r => r.Parameter as string == $"page:{_rook156}");
        Check(log, !inWorld && !inPicker && !inSearch,
            $"a page marked private (private items hidden): out of the world, the picker and search (in the world {inWorld}, picker {inPicker}, search {inSearch})");
        await privacy.SetAsync(new WorldPage { Id = _rook156, WorldId = _world156 }, false, quiet: true);
        await page.CloseWorldCommand.ExecuteAsync(null);
        page = await Worlds156Async(vm, $"world:{_world156}");
        Check(log, page.Pages.Any(p => p.Id == _rook156),
            $"not private any more: back (world open {page.World?.Id}, pages {string.Join(",", page.Pages.Select(p => p.Id))}, private in the database {Svc<DataStore>().Run(db => db.WorldPages.IgnoreQueryFilters().Where(p => p.Id == _rook156).Select(p => p.IsPrivate).FirstOrDefault())})");
        var world = page.World!;
        var before = page;
        await privacy.SetAsync(world, true, quiet: true);
        await Until(() => !ReferenceEquals(vm.Shell!.GetPage<WorldsViewModel>("Worlds"), before) && vm.Shell.GetPage<WorldsViewModel>("Worlds") is { IsLoading: false }, 60);
        page = vm.Shell!.GetPage<WorldsViewModel>("Worlds")!;
        await Until(() => page.IsShelf && page.HasWorlds, 50);
        var visiblePages = Svc<DataStore>().Run(db => db.WorldPages.Count(p => p.WorldId == _world156));
        Check(log, page.IsShelf && page.Shelf.All(c => c.World.Id != _world156) && visiblePages == 0,
            $"a private world: off the shelf, and its pages with it (shelf {page.IsShelf}, on it {page.Shelf.Any(c => c.World.Id == _world156)}, its pages seen {visiblePages})");
        await privacy.SetAsync(new World { Id = _world156 }, false, quiet: true);
        page = await Worlds156Async(vm);
        await page.OpenWorldAsync(_world156);
        Check(log, page.World?.Id == _world156 && page.Pages.Count(p => p.Kind != WorldPageKind.Design) == 3, "and back");
    }

    // ===== deleting a world =====

    private static async Task Delete156Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Worlds156Async(vm, $"world:{_example156}");
        var deleting = page.DeleteWorldCommand.ExecuteAsync(null);
        var confirm = await Dialog1411<ConfirmDialogViewModel>();
        Check(log, confirm != null && confirm.Message.Contains("9 pages", StringComparison.Ordinal), $"Delete world asks first: {confirm?.Message}");
        confirm?.ConfirmCommand.Execute(null);
        await deleting;
        var left = Svc<DataStore>().Run(db => (db.Worlds.Count(w => w.Id == _example156), db.WorldPages.Count(p => p.WorldId == _example156), db.WorldRelations.Count(r => r.WorldId == _example156)));
        Check(log, page.IsShelf && left == (0, 0, 0) && page.Shelf.All(c => c.World.Id != _example156), "deleted with its pages and relations; back on the shelf");
        var toast = Svc<ToastService>().Toasts.LastOrDefault(t => t.Message == "Deleted Lanterns of Vell");
        toast?.ActCommand.Execute(null);
        await Until(() => page.World?.Id == _example156 && !page.IsLoading, 60);
        var back = Svc<DataStore>().Run(db => (db.WorldPages.Count(p => p.WorldId == _example156), db.WorldRelations.Count(r => r.WorldId == _example156)));
        var wren = page.Pages.FirstOrDefault(p => p.Title == "Wren");
        var linked = wren == null ? [] : await Svc<LinkService>().BacklinksAsync("page", wren.Id);
        Check(log, page.World?.Id == _example156 && back == (10, 9) && linked.Count == 2, $"Undo: the world back, open, with its pages, relations and links ({back}, Wren linked from {linked.Count})");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "example-pages.png"));
    }
}
#endif
