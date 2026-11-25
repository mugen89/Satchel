#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>
/// Version 1.5.5 checks (<c>--debug-v155-test &lt;dir&gt;</c>, <c>--debug-v155-only part,part</c>): Links between everything —
/// reading links (rich text, Markdown <c>[[Title]]</c>), "linked from" and "links to" (notes, a board's notes, a document),
/// the cache following edits, the <c>[[</c> picker in a note (search, not itself, Esc, the link inserted and saved), opening a
/// link, "Linked from" on a project, a document's <c>[[Title]]</c> as a link, the Links tab (graph, kinds, the item chosen, the
/// layout settling), privacy, screenshots. Made-up names only (the repo is public).
/// </summary>
internal static partial class DebugAutomation
{
    private static int _noteA155, _noteB155, _project155, _book155, _board155, _doc155;

    private static async Task V155TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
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
                         ("Reading links", () => { Parsing155(log); return Task.CompletedTask; }),
                         ("Made-up linked things", () => Seed155Async(log)),
                         ("Linked from and links to", () => Backlinks155Async(log)),
                         ("The [[ picker in a note", () => Picker155Async(window, vm, dir, log)),
                         ("Opening links, Linked from on the pages", () => Pages155Async(window, vm, dir, log)),
                         ("The Links tab", () => Graph155Async(window, vm, dir, log)),
                         ("Private items", () => Privacy155Async(log)),
                     })
            {
                if (Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v155-only").Skip(1).FirstOrDefault() is { } only
                    && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                try { await part(); }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                File.WriteAllText(Path.Combine(dir, "v155.txt"), log.ToString());
            }
        }
        finally { UiCommands.LinkCatcher = null; }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v155.txt"), log.ToString());
    }

    /// <summary>Rich text (as the editor stores it) with links: (text, uri) pieces; plain strings are plain text.</summary>
    private static string Rich155(params object[] parts)
    {
        var doc = new FlowDocument();
        var p = new Paragraph();
        foreach (var part in parts)
        {
            if (part is (string text, string uri)) p.Inlines.Add(new Hyperlink(new Run(text)) { NavigateUri = new Uri(uri) });
            else p.Inlines.Add(new Run(part.ToString()));
        }
        doc.Blocks.Add(p);
        return RichTextEditor.SerializeDocument(doc).Content;
    }

    // ===== reading links =====

    private static void Parsing155(StringBuilder log)
    {
        Check(log, LinkService.TryParse("satchel://note/12", out var k, out var id) && k == "note" && id == 12
                   && LinkService.TryParse("satchel://Project/3", out var k2, out _) && k2 == "project"
                   && !LinkService.TryParse("satchel://spaceship/3", out _, out _) && !LinkService.TryParse("https://example.org/note/3", out _, out _),
            "satchel://kind/id read; unknown kinds and web links aren't Satchel's");
        var rich = Rich155("See ", ("the plan", "satchel://project/5"), " and ", ("a book", "satchel://book/7"), ", and ", ("a site", "https://example.org"));
        var found = LinkService.LinksInRich(rich);
        Check(log, found.SequenceEqual(["project/5", "book/7"]), $"links read out of rich text (web links aren't Satchel's): {string.Join(", ", found)}");
        Check(log, LinkService.LinksInRich("not base64 at all").Count == 0 && LinkService.LinksInRich("").Count == 0, "text that isn't rich text: no links, no error");
        var items = new List<LinkItem>
        {
            new("note", 3, "Lighthouse plan", "Note", "", "amber"),
            new("doc", 4, "Lighthouse plan", "Document", "", "blue"),
            new("project", 5, "Lantern app", "Project", "", "teal")
        };
        var md = "Read [[Lighthouse plan]] and [[lantern app]], not [[Nothing like it]].";
        var resolved = LinkService.ResolveWikiLinks(md, items);
        Check(log, resolved == "Read [Lighthouse plan](satchel://doc/4) and [lantern app](satchel://project/5), not [[Nothing like it]].",
            $"[[Title]] in Markdown: a document first when two share a title, any case, unknown titles left as they are — {resolved}");
        Check(log, LinkService.LinksInMarkdown(md + " (satchel://note/3)", items).SequenceEqual(["doc/4", "project/5", "note/3"]), "links read out of Markdown");
    }

    // ===== made-up things =====

    private static async Task Seed155Async(StringBuilder log)
    {
        var store = Svc<DataStore>();
        var project = new Project { Name = "Lantern app", Description = "A tiny lamp for the night shift", Color = "teal" };
        var book = new Book { Title = "Sea Stories", Author = "River Stone" };
        var board = new Board { Name = "Moodboard" };
        await store.AddAsync(project);
        _project155 = project.Id;
        await store.AddAsync(book);
        _book155 = book.Id;
        await store.AddAsync(board);
        _board155 = board.Id;
        var a = new Note { Type = NoteType.Text, Title = "Harbour ideas", Content = Rich155("For ", ("Lantern app", LinkService.UriOf("project", _project155)), " — read ", ("Sea Stories", LinkService.UriOf("book", _book155))), PlainText = "For Lantern app — read Sea Stories" };
        await store.AddAsync(a);
        _noteA155 = a.Id;
        var b = new Note { Type = NoteType.Text, Title = "Lighthouse plan", Content = Rich155("Start from ", ("Harbour ideas", LinkService.UriOf("note", _noteA155))), PlainText = "Start from Harbour ideas" };
        await store.AddAsync(b);
        _noteB155 = b.Id;
        await store.AddAsync(new StickyNote { BoardId = _board155, Kind = StickyKind.Text, Text = "See Harbour ideas", Content = Rich155("See ", ("Harbour ideas", LinkService.UriOf("note", _noteA155))) });
        var doc = new LibraryDoc { Title = "Field guide", Markdown = "# Field guide\n\nThe steps are in [[Lighthouse plan]], pinned up on [[Moodboard]]. Nothing called [[Moon base]]." };
        await store.AddAsync(doc);
        _doc155 = doc.Id;
        Svc<LinkService>().Reset();
        Check(log, _noteA155 > 0 && _noteB155 > 0 && _project155 > 0 && _doc155 > 0, "two notes, a project, a book, a board with a note, a document — linked to each other");
    }

    // ===== backlinks =====

    private static async Task Backlinks155Async(StringBuilder log)
    {
        var links = Svc<LinkService>();
        string Names(IEnumerable<LinkItem> list) => string.Join(", ", list.Select(i => $"{i.Title} ({i.Kind})"));
        var toA = await links.BacklinksAsync("note", _noteA155);
        Check(log, toA.Select(i => i.Key).OrderBy(x => x).SequenceEqual(new[] { "board/" + _board155, "note/" + _noteB155 }.OrderBy(x => x)),
            $"Harbour ideas is linked from: {Names(toA)} — a note, and a board (through one of its notes)");
        var toProject = await links.BacklinksAsync("project", _project155);
        Check(log, toProject.Count == 1 && toProject[0].Title == "Harbour ideas", $"Lantern app is linked from: {Names(toProject)}");
        var toB = await links.BacklinksAsync("note", _noteB155);
        Check(log, toB.Count == 1 && toB[0].Kind == "doc" && toB[0].Title == "Field guide", $"Lighthouse plan is linked from a document's [[Lighthouse plan]]: {Names(toB)}");
        var fromA = await links.LinksFromAsync("note", _noteA155);
        var fromBoard = await links.LinksFromAsync("board", _board155);
        Check(log, fromA.Select(i => i.Kind).OrderBy(x => x).SequenceEqual(["book", "project"]) && fromBoard.Count == 1 && fromBoard[0].Id == _noteA155,
            $"links to: Harbour ideas → {Names(fromA)}; Moodboard → {Names(fromBoard)}");
        var toBoard = await links.BacklinksAsync("board", _board155);
        Check(log, toBoard.Count == 1 && toBoard[0].Title == "Field guide", $"Moodboard is linked from the document's [[Moodboard]]: {Names(toBoard)}");
        var (nodes, edges) = await links.GraphAsync();
        Check(log, nodes.Count == 6 && edges.Count == 6, $"the graph: {nodes.Count} items, {edges.Count} links");

        // a document's [[Moon base]] finds a note made after it — and lets go when the note goes
        var store0 = Svc<DataStore>();
        var moon = new Note { Type = NoteType.Text, Title = "Moon base", Content = Rich155("Craters"), PlainText = "Craters" };
        await store0.AddAsync(moon);
        await links.ItemsAsync(fresh: true);
        var toMoon = await links.BacklinksAsync("note", moon.Id);
        Check(log, toMoon.Count == 1 && toMoon[0].Title == "Field guide", $"a note called Moon base, made after the document: the document's [[Moon base]] now links to it ({Names(toMoon)})");
        await store0.DeleteAsync(moon);
        await links.ItemsAsync(fresh: true);
        var (afterNodes, afterEdges) = await links.GraphAsync();
        Check(log, afterNodes.Count == 6 && afterEdges.Count == 6 && afterNodes.All(n => n.Title != "Moon base"), "the note deleted: the link goes with it");

        // several asking at once (a note opening while the Links tab reads): the same answers, nothing trips
        links.Reset();
        var together = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => i % 2 == 0
            ? links.GraphAsync().ContinueWith(t => t.Result.Edges.Count, TaskScheduler.FromCurrentSynchronizationContext())
            : links.BacklinksAsync("note", _noteA155).ContinueWith(t => t.Result.Count + 100, TaskScheduler.FromCurrentSynchronizationContext())));
        Check(log, together.All(n => n == 6 || n == 102), $"six lookups at once agree: {string.Join(" ", together)}");
        var (all, _) = await links.GraphAsync(everything: true);
        Check(log, all.Count >= nodes.Count, $"with the unlinked too: {all.Count} items");

        // an edit is read again (the cache follows UpdatedAt)
        var store = Svc<DataStore>();
        var a = await store.FindAsync<Note>(_noteA155);
        a!.Content = Rich155("For ", ("Lantern app", LinkService.UriOf("project", _project155)), " only");
        a.UpdatedAt = DateTime.Now.AddSeconds(1);
        await store.UpdateAsync(a);
        var toBook = await links.BacklinksAsync("book", _book155);
        Check(log, toBook.Count == 0, "the book's link taken out of the note: nothing links to the book any more");
        a.Content = Rich155("For ", ("Lantern app", LinkService.UriOf("project", _project155)), " — read ", ("Sea Stories", LinkService.UriOf("book", _book155)));
        a.UpdatedAt = DateTime.Now.AddSeconds(2);
        await store.UpdateAsync(a);
        Check(log, (await links.BacklinksAsync("book", _book155)).Count == 1, "and back");
    }

    // ===== the picker =====

    private static async Task<RichTextEditor?> NoteEditor155Async(MainWindowViewModel vm, int noteId)
    {
        await PageAsync<NotesViewModel>(vm, "Notes", noteId, 1200);
        RichTextEditor? editor = null;
        await Until(() => (editor = FindVisuals<RichTextEditor>(Application.Current.MainWindow).FirstOrDefault(e => e.IsVisible && e.Name == "Rich")) != null, 50);
        return editor;
    }

    private static async Task Picker155Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var editor = await NoteEditor155Async(vm, _noteB155);
        Check(log, editor != null && editor.LinkSelf == "note/" + _noteB155, $"the note's editor knows which note it is ({editor?.LinkSelf})");
        if (editor == null) return;
        editor.FocusEditor();
        editor.Editor.CaretPosition = editor.Editor.Document.ContentEnd.GetInsertionPosition(LogicalDirection.Backward);
        editor.TypeText(" Also ");
        editor.BeginLink();
        await Until(() => editor.IsLinkPickerOpen, 40);
        var list = editor.LinkList;
        await Until(() => list.Items.Count > 0, 40);
        var offered = list.Items.OfType<LinkItem>().ToList();
        Check(log, editor.IsLinkPickerOpen && offered.Count >= 5 && offered.All(i => i.Key != "note/" + _noteB155),
            $"[[ opens the picker: {offered.Count} things, not the note itself");
        CaptureWithPopup155(window, editor.LinkPopup, Path.Combine(dir, "picker.png"));
        editor.TypeText("Lan");
        // (since 1.5.9 tasks can be linked too: the sample task "Plan the weekend trip" also has "lan" in it — after the title that starts with it)
        await Until(() => list.Items.OfType<LinkItem>().FirstOrDefault()?.Title == "Lantern app" && list.Items.Count < offered.Count, 40);
        var pick = list.Items.OfType<LinkItem>().FirstOrDefault();
        var narrowed = list.Items.OfType<LinkItem>().ToList();
        Check(log, pick?.Title == "Lantern app" && narrowed.Count < offered.Count && narrowed.All(i => i.Title.Contains("lan", StringComparison.CurrentCultureIgnoreCase)),
            $"typing narrows it, what starts with it first: {string.Join(", ", narrowed.Select(i => i.Title))}");
        if (pick != null) editor.InsertLink(pick);
        await Task.Delay(200);
        var inText = editor.LinksInText();
        var text = new TextRange(editor.Editor.Document.ContentStart, editor.Editor.Document.ContentEnd).Text;
        Check(log, !editor.IsLinkPickerOpen && inText.Any(l => l.Text == "Lantern app" && l.Uri == LinkService.UriOf("project", _project155)) && !text.Contains("[[", StringComparison.Ordinal),
            $"Enter: the [[Lan typed becomes a link called Lantern app ({string.Join(", ", inText.Select(l => l.Text + " → " + l.Uri))})");
        // Esc leaves what was typed
        editor.BeginLink();
        await Until(() => editor.IsLinkPickerOpen, 40);
        editor.TypeText("xyz");
        await Task.Delay(300);
        var esc = new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(editor.Editor)!, 0, System.Windows.Input.Key.Escape)
        { RoutedEvent = UIElement.PreviewKeyDownEvent };
        editor.Editor.RaiseEvent(esc);
        await Task.Delay(200);
        text = new TextRange(editor.Editor.Document.ContentStart, editor.Editor.Document.ContentEnd).Text;
        Check(log, !editor.IsLinkPickerOpen && text.Contains("[[xyz", StringComparison.Ordinal) && esc.Handled, "Esc closes the picker and leaves the text as typed");
        // take the [[xyz back out (it's just before the caret), then let the editor save
        var caret = editor.Editor.CaretPosition;
        if (caret.GetPositionAtOffset(-5, LogicalDirection.Backward) is { } typedStart && new TextRange(typedStart, caret).Text == "[[xyz") new TextRange(typedStart, caret).Text = "";
        var store = Svc<DataStore>();
        Note? saved = null;
        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(250);
            saved = await store.FindAsync<Note>(_noteB155);
            if (saved != null && LinkService.LinksInRich(saved.Content).Contains("project/" + _project155)) break;
        }
        Check(log, saved != null && LinkService.LinksInRich(saved.Content).Contains("project/" + _project155) && LinkService.LinksInRich(saved.Content).Contains("note/" + _noteA155),
            "saved with the note: it now links to Harbour ideas and to Lantern app");
    }

    // ===== opening, Linked from on the pages =====

    private static async Task Pages155Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var shell = vm.Shell!;
        RichTextEditor.OpenLink(LinkService.UriOf("project", _project155));
        await Until(() => shell.SelectedItem?.Key == "Projects" && shell.GetPage<ProjectsViewModel>("Projects")?.Selected?.Id == _project155, 50);
        Check(log, shell.SelectedItem?.Key == "Projects" && shell.GetPage<ProjectsViewModel>("Projects")?.Selected?.Id == _project155, "a link to a project opens it in Projects");
        Backlinks? strip = null;
        await Until(() => (strip = FindVisuals<Backlinks>(window).FirstOrDefault(b => b.IsVisible && b.Kind == "project")) is { Items.Count: 2 }, 60);
        Check(log, strip is { Items.Count: 2 } && strip.Items.Select(i => i.Title).OrderBy(x => x).SequenceEqual(["Harbour ideas", "Lighthouse plan"]),
            $"the project's Linked from: {string.Join(", ", strip?.Items.Select(i => i.Title) ?? [])}");
        Capture(window, Path.Combine(dir, "project-linked-from.png"));
        RichTextEditor.OpenLink(LinkService.UriOf("doc", _doc155));
        await Until(() => shell.SelectedItem?.Key == "Library" && shell.GetPage<LibraryViewModel>("Library")?.SelectedDoc?.Id == _doc155, 50);
        await Task.Delay(1200);
        var reader = FindVisuals<FlowDocumentScrollViewer>(window).FirstOrDefault(r => r.IsVisible && r.Document != null);
        var docLinks = reader?.Document == null ? [] : FindLogical<Hyperlink>(reader.Document).ToList();
        var toNote = docLinks.FirstOrDefault(h => h.Tag as string == LinkService.UriOf("note", _noteB155));
        Check(log, toNote != null && docLinks.Count == 2 && toNote.ToolTip as string == "Note in Satchel — click to open",
            $"the document's [[Lighthouse plan]] and [[Moodboard]] are links, [[Moon base]] stays text ({string.Join(", ", docLinks.Select(h => h.Tag + " / " + h.ToolTip))})");
        Capture(window, Path.Combine(dir, "document-wiki-link.png"));
        RichTextEditor.OpenLink(LinkService.UriOf("board", _board155));
        await Until(() => shell.SelectedItem?.Key == "Board" && shell.GetPage<BoardViewModel>("Board")?.SelectedBoard?.Id == _board155, 50);
        Backlinks? boardStrip = null;
        await Until(() => (boardStrip = FindVisuals<Backlinks>(window).FirstOrDefault(b => b.IsVisible && b.Kind == "board")) is { Items.Count: 1 }, 60);
        Check(log, shell.GetPage<BoardViewModel>("Board")?.SelectedBoard?.Id == _board155 && boardStrip is { Items.Count: 1 } && boardStrip.Items[0].Title == "Field guide",
            $"a link to a board opens it, and its bar shows Linked from: {string.Join(", ", boardStrip?.Items.Select(i => i.Title) ?? [])}");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "board-linked-from.png"));
    }

    /// <summary>A screenshot with an open popup drawn where it is (a popup is a window of its own, so Capture misses it).</summary>
    private static void CaptureWithPopup155(Window window, System.Windows.Controls.Primitives.Popup popup, string path)
    {
        if (window.Content is not FrameworkElement root) return;
        root.UpdateLayout();
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
        double w = root.ActualWidth, h = root.ActualHeight;
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(w * dpi.DpiScaleX), (int)Math.Ceiling(h * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, System.Windows.Media.PixelFormats.Pbgra32);
        var visual = new System.Windows.Media.DrawingVisual();
        using (var ctx = visual.RenderOpen())
        {
            ctx.DrawRectangle(window.Background, null, new Rect(0, 0, w, h));
            ctx.DrawRectangle(new System.Windows.Media.VisualBrush(root) { Stretch = System.Windows.Media.Stretch.None, AlignmentX = System.Windows.Media.AlignmentX.Left, AlignmentY = System.Windows.Media.AlignmentY.Top },
                null, new Rect(0, 0, w, h));
            if (popup.IsOpen && popup.Child is FrameworkElement child && PresentationSource.FromVisual(child) != null)
            {
                child.UpdateLayout();
                var at = root.PointFromScreen(child.PointToScreen(new Point(0, 0)));
                ctx.DrawRectangle(new System.Windows.Media.VisualBrush(child) { Stretch = System.Windows.Media.Stretch.None }, null,
                    new Rect(at, new Size(child.ActualWidth, child.ActualHeight)));
            }
        }
        bitmap.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }

    private static IEnumerable<T> FindLogical<T>(FlowDocument doc) where T : TextElement
    {
        var start = doc.ContentStart;
        for (var p = start; p != null; p = p.GetNextContextPosition(LogicalDirection.Forward))
            if (p.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.ElementStart && p.GetAdjacentElement(LogicalDirection.Forward) is T t) yield return t;
    }

    // ===== the Links tab =====

    private static async Task Graph155Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await PageAsync<LinksViewModel>(vm, "Links", null, 1200);
        await Until(() => page.Graph != null && !page.IsLoading, 50);
        Check(log, page.Graph is { Nodes.Count: 6 } && page.Graph.Edges.Count == 7 && !page.IsEmpty && page.StatsText.StartsWith("6 items · 7 links", StringComparison.Ordinal),
            $"the Links tab: {page.StatsText}");
        page.SelectedKey = "note/" + _noteA155;
        await Until(() => page.LinksTo.Count == 2 && page.LinkedFrom.Count == 2, 40);
        Check(log, page.Selected?.Title == "Harbour ideas" && page.LinksTo.Count == 2 && page.LinkedFrom.Count == 2,
            $"choosing Harbour ideas: links to {string.Join(", ", page.LinksTo.Select(i => i.Title))}; linked from {string.Join(", ", page.LinkedFrom.Select(i => i.Title))}");
        page.ShowBooks = false;
        Check(log, page.Graph!.Nodes.All(n => n.Kind != "book") && page.Graph.Edges.All(e => e.From.Kind != "book" && e.To.Kind != "book"), "Books off: the book and its link step aside");
        page.ShowBooks = true;
        var graph = FindVisuals<LinkGraph>(window).FirstOrDefault(g => g.IsVisible);
        Check(log, graph != null, "the graph is drawn");
        if (graph != null)
        {
            for (int i = 0; i < 400; i++) graph.Step();
            var pos = graph.Positions;
            double linked = page.Graph!.Edges.Average(e => (pos[e.From.Key] - pos[e.To.Key]).Length);
            var keys = pos.Keys.ToList();
            var pairs = new List<double>();
            var edges = page.Graph.Edges.Select(e => e.From.Key + ">" + e.To.Key).Concat(page.Graph.Edges.Select(e => e.To.Key + ">" + e.From.Key)).ToHashSet();
            for (int i = 0; i < keys.Count; i++)
                for (int j = i + 1; j < keys.Count; j++)
                    if (!edges.Contains(keys[i] + ">" + keys[j])) pairs.Add((pos[keys[i]] - pos[keys[j]]).Length);
            Check(log, pairs.Count == 0 || linked < pairs.Average(), $"the layout settles with linked items closer together ({linked:0} apart, the rest {pairs.DefaultIfEmpty(0).Average():0})");
            graph.FitAll();
        }
        page.Search = "Lantern";
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "links-graph.png"));
        page.Search = "";
        Check(log, page.OnEscape() && page.SelectedKey == null, "Esc lets go of the item chosen");
        var opened = page.OpenCommand.CanExecute(null);
        Check(log, opened, "Open is there for the item chosen");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "links-graph-all.png"));
    }

    // ===== privacy =====

    private static async Task Privacy155Async(StringBuilder log)
    {
        var links = Svc<LinkService>();
        var store = Svc<DataStore>();
        var privacy = Svc<PrivacyService>();
        var a = await store.FindAsync<Note>(_noteA155);
        Core.PrivacyState.ShowPrivate = false;
        await privacy.SetAsync(a!, true, quiet: true);
        links.Reset();
        var toProject = await links.BacklinksAsync("project", _project155);
        var (nodes, _) = await links.GraphAsync();
        var found = await links.SearchAsync("Harbour", 10);
        Check(log, toProject.All(i => i.Id != _noteA155) && nodes.All(n => n.Key != "note/" + _noteA155) && found.All(i => i.Id != _noteA155),
            "a private note, while private items are hidden: not in Linked from, the graph or the picker");
        await privacy.SetAsync(a!, false, quiet: true);
        links.Reset();
        Check(log, (await links.BacklinksAsync("project", _project155)).Any(i => i.Id == _noteA155), "not private any more: back");
    }
}
#endif
