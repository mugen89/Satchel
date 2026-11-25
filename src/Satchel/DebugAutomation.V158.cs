#if DEBUG
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.EntityFrameworkCore;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Import;
using Satchel.ViewModels;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// Version 1.5.8 checks (<c>--debug-v158-test &lt;dir&gt;</c>, <c>--debug-v158-only part,part</c>): the Library's e-books and
/// PDFs — a made-up EPUB (entities, a cover, a picture up a folder, lists, a quote, a table, links in and out) read as
/// Markdown and opened in the reader; a real two-page PDF (made with the app's own PDF printer) in the built-in viewer with
/// notes for its pages; highlights (the second of two copies of the same words, painted again after a render, found again
/// after the text moves, lost when the words change, a note saved, delete + Undo, copied into a note), privacy, screenshots.
/// </summary>
internal static partial class DebugAutomation
{
    private static int _epub158, _pdf158, _text158;

    private static async Task V158TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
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
        settings.Current.ReaderLayout = "scroll";
        await Task.Delay(300);
        UiCommands.LinkCatcher = _ => { };
        try
        {
            foreach (var (name, part) in new (string, Func<Task>)[]
                     {
                         ("Reading an EPUB", () => { Epub158(log); return Task.CompletedTask; }),
                         ("An e-book in the Library", () => EpubLibrary158Async(window, vm, dir, log)),
                         ("A PDF", () => Pdf158Async(window, vm, dir, log)),
                         ("Highlights", () => Highlights158Async(window, vm, dir, log)),
                     })
            {
                if (Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v158-only").Skip(1).FirstOrDefault() is { } only
                    && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                try { await part(); }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                File.WriteAllText(Path.Combine(dir, "v158.txt"), log.ToString());
            }
        }
        finally { UiCommands.LinkCatcher = null; }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v158.txt"), log.ToString());
    }

    /// <summary>A small made-up EPUB 3: two chapters in a subfolder, a cover, a picture, XHTML with named entities.</summary>
    private static byte[] MakeEpub158()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Put(string path, string text)
            {
                using var w = new StreamWriter(zip.CreateEntry(path).Open(), new UTF8Encoding(false));
                w.Write(text);
            }
            void PutBytes(string path, byte[] data)
            {
                using var s = zip.CreateEntry(path).Open();
                s.Write(data);
            }
            Put("mimetype", "application/epub+zip");
            Put("META-INF/container.xml",
                "<?xml version=\"1.0\"?><container version=\"1.0\" xmlns=\"urn:oasis:names:tc:opendocument:xmlns:container\">" +
                "<rootfiles><rootfile full-path=\"OEBPS/content.opf\" media-type=\"application/oebps-package+xml\"/></rootfiles></container>");
            Put("OEBPS/content.opf",
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><package xmlns=\"http://www.idpf.org/2007/opf\" version=\"3.0\" unique-identifier=\"id\">" +
                "<metadata xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:identifier id=\"id\">made-up-1</dc:identifier>" +
                "<dc:title>The Lighthouse Keeper's Atlas</dc:title><dc:creator>Mara Quill</dc:creator><dc:language>en</dc:language></metadata>" +
                "<manifest><item id=\"nav\" href=\"nav.xhtml\" media-type=\"application/xhtml+xml\" properties=\"nav\"/>" +
                "<item id=\"c1\" href=\"text/ch1.xhtml\" media-type=\"application/xhtml+xml\"/>" +
                "<item id=\"c2\" href=\"text/ch2.xhtml\" media-type=\"application/xhtml+xml\"/>" +
                "<item id=\"cover\" href=\"images/cover.png\" media-type=\"image/png\" properties=\"cover-image\"/>" +
                "<item id=\"map\" href=\"images/map.png\" media-type=\"image/png\"/></manifest>" +
                "<spine><itemref idref=\"nav\" linear=\"no\"/><itemref idref=\"c1\"/><itemref idref=\"c2\"/></spine></package>");
            Put("OEBPS/nav.xhtml", "<html xmlns=\"http://www.w3.org/1999/xhtml\"><body><nav><ol><li><a href=\"text/ch1.xhtml\">One</a></li></ol></nav></body></html>");
            Put("OEBPS/text/ch1.xhtml",
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><!DOCTYPE html PUBLIC \"-//W3C//DTD XHTML 1.1//EN\" \"http://www.w3.org/TR/xhtml11/DTD/xhtml11.dtd\">" +
                "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>One</title><style>p{margin:0}</style></head><body>" +
                "<h1>Chapter One</h1><p>It was a <em>dark</em> and <strong>windy</strong>&nbsp;night&mdash;the lamps were out.</p>" +
                "<div class=\"fig\"><img src=\"../images/map.png\" alt=\"The coast\"/></div>" +
                "<ul><li>Oil</li><li>Wicks <em>and</em> glass</li></ul><blockquote><p>Keep the light.</p></blockquote>" +
                "<p>Turn to <a href=\"ch2.xhtml#start\">the next chapter</a> or see <a href=\"https://example.org/atlas\">the atlas</a>.</p></body></html>");
            Put("OEBPS/text/ch2.xhtml",
                "<html xmlns=\"http://www.w3.org/1999/xhtml\"><body><h1 id=\"start\">Chapter Two</h1><p>Morning came at 5*3 o&rsquo;clock.</p>" +
                "<table><tr><th>Lamp</th><th>Hours</th></tr><tr><td>North</td><td>9</td></tr></table></body></html>");
            PutBytes("OEBPS/images/cover.png", Png156(Color.FromRgb(0x2B, 0x3A, 0x67)));
            PutBytes("OEBPS/images/map.png", Png156(Color.FromRgb(0x5D, 0xBB, 0x63)));
        }
        return ms.ToArray();
    }

    // ===== reading an EPUB =====

    private static void Epub158(StringBuilder log)
    {
        var bytes = MakeEpub158();
        Check(log, EpubConverter.IsEpub(bytes) && !EpubConverter.IsEpub(Png156(Colors.Red)) && DocumentImporter.IsSupported("x.epub") && DocumentImporter.IsSupported("x.PDF"),
            "an EPUB is recognised (by its insides); .epub and .pdf are accepted");
        var doc = DocumentImporter.Import(bytes, "atlas.epub");
        var md = doc.Markdown;
        Check(log, doc.Kind == "epub" && doc.Title == "The Lighthouse Keeper's Atlas" && md.StartsWith("# The Lighthouse Keeper's Atlas\n\n*Mara Quill*\n\n![Cover](cover.png)", StringComparison.Ordinal),
            $"its title, author and cover at the top:\n{string.Join("\n", md.Split('\n').Take(5))}");
        Check(log, md.Contains("## Chapter One") && md.Contains("## Chapter Two") && md.IndexOf("Chapter One", StringComparison.Ordinal) < md.IndexOf("Chapter Two", StringComparison.Ordinal)
                   && !md.Contains("One</a>", StringComparison.Ordinal),
            "the chapters in reading order, headings a level down (the contents page left out)");
        Check(log, md.Contains("It was a *dark* and **windy** night—the lamps were out."), "emphasis kept; &nbsp; and &mdash; read as characters");
        Check(log, md.Contains("![The coast](map.png)") && doc.Images.Select(i => i.Name).OrderBy(n => n).SequenceEqual(["cover.png", "map.png"]),
            $"the pictures come along (one up a folder: ../images): {string.Join(", ", doc.Images.Select(i => i.Name))}");
        Check(log, md.Contains("- Oil\n- Wicks *and* glass") && md.Contains("> Keep the light.") && md.Contains("| Lamp | Hours |\n| --- | --- |\n| North | 9 |"),
            "a list, a quote, a table");
        Check(log, md.Contains("Turn to the next chapter or see [the atlas](https://example.org/atlas).") && md.Contains("at 5\\*3 o’clock"),
            "links inside the book become text, links out stay; a * is escaped, &rsquo; read");
        Check(log, EpubConverter.Resolve("OEBPS/text/", "../images/a%20b.png#x") == "OEBPS/images/a b.png", "paths inside the book: ../, %20 and #fragments");
    }

    // ===== in the Library =====

    private static async Task<LibraryViewModel> Library158Async(MainWindowViewModel vm)
    {
        var page = await PageAsync<LibraryViewModel>(vm, "Library", null, 900);
        await Until(() => !page.IsLoading, 40);
        return page;
    }

    private static async Task EpubLibrary158Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var library = await Library158Async(vm);
        var path = Path.Combine(dir, "atlas.epub");
        File.WriteAllBytes(path, MakeEpub158());
        await library.ImportFilesAsync([path]);
        var doc = library.SelectedDoc;
        _epub158 = doc?.Id ?? 0;
        // right after start the dashboard's first read can hold the database for seconds on a busy machine: let it finish
        await Svc<DataStore>().WaitIdleAsync();
        await Until(() => library.Toc.Any(t => t.Text == "Chapter One"), 150);
        var assets = Svc<DataStore>().Run(db => db.DocAssets.Where(a => a.DocId == _epub158).Select(a => a.Name).ToList());
        Check(log, doc is { Title: "The Lighthouse Keeper's Atlas", IsText: true } && assets.Count == 2 && library.Toc.Any(t => t.Text == "Chapter One") && library.Toc.Any(t => t.Text == "Chapter Two")
                   && library.ResolveImage("map.png") != null,
            $"brought into the Library: the reader shows it, contents from its chapters ({string.Join(" · ", library.Toc.Select(t => t.Text))}), its pictures stored ({assets.Count})");
        await Task.Delay(800);
        Capture(window, Path.Combine(dir, "epub.png"));
    }

    // ===== a PDF =====

    private static async Task Pdf158Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var path = Path.Combine(dir, "harbour-rules.pdf");
        var html = "<html><head><title>Harbour rules</title><style>body{font-family:Segoe UI;font-size:28px} .p{page-break-after:always}</style></head><body>" +
                   "<div class=\"p\"><h1>Harbour rules</h1><p>Page one: keep the lamps lit.</p></div><div><h1>Page two</h1><p>Mind the tide.</p></div></body></html>";
        bool made = await HtmlPdf.SaveAsync(html, path);
        var bytes = made && File.Exists(path) ? File.ReadAllBytes(path) : [];
        Check(log, made && PdfFile.IsPdf(bytes) && PdfFile.PageCount(bytes) == 2 && !PdfFile.IsPdf(Encoding.ASCII.GetBytes("hello")),
            $"a real two-page PDF (from the app's PDF printer): recognised, {PdfFile.PageCount(bytes)} pages counted");
        if (!made) return;
        var library = await Library158Async(vm);
        await library.ImportFilesAsync([path]);
        var doc = library.SelectedDoc;
        _pdf158 = doc?.Id ?? 0;
        var stored = Svc<DataStore>().Run(db => db.DocAssets.Where(a => a.DocId == _pdf158).Select(a => new { a.Name, a.Data }).ToList());
        Check(log, doc is { IsPdf: true, PageCount: 2, Markdown: "" } && doc.PdfText == "PDF · 2 pages" && stored.Count == 1 && stored[0].Name == PdfFile.AssetName
                   && stored[0].Data!.AsSpan().SequenceEqual(bytes),
            $"in the Library as a PDF ({doc?.PdfText}), kept whole and unchanged");
        WebPreview? viewer = null;
        await Until(() => (viewer = FindVisuals<WebPreview>(window).FirstOrDefault(w => w.Name == "PdfView" && w.IsVisible)) != null, 60);
        var reader = FindVisuals<System.Windows.Controls.FlowDocumentScrollViewer>(window).FirstOrDefault(r => r.Name == "Reader");
        Check(log, viewer != null && reader is { IsVisible: false } && library.ShowNotesPanel, "it opens in the built-in PDF viewer (the text reader steps aside), with the page-notes panel");
        await Task.Delay(6000);
        await CaptureWeb(window, Path.Combine(dir, "pdf.png"), w => w.IsVisible);
        Capture(window, Path.Combine(dir, "pdf-window.png"));
        library.NewNotePage = 2;
        library.NewNoteText = "Mind the tide — check the table";
        await library.AddPageNoteCommand.ExecuteAsync(null);
        var note = library.Highlights.FirstOrDefault();
        Check(log, note is { Page: 2, IsPageNote: true } && library.NewNoteText == "" && Svc<DataStore>().Run(db => db.DocHighlights.Count(h => h.DocId == _pdf158 && h.Page == 2)) == 1,
            "a note for page 2, saved");
        if (note != null) library.JumpToHighlightCommand.Execute(note);
        await Task.Delay(800);
        var source = viewer?.CurrentAddress ?? "";
        Check(log, source.EndsWith("#page=2", StringComparison.Ordinal), $"Show it: the viewer opens at page 2 ({source[Math.Max(0, source.Length - 30)..]})");
    }

    // ===== highlights =====

    private static async Task Highlights158Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var library = await Library158Async(vm);
        var path = Path.Combine(dir, "lamps.md");
        File.WriteAllText(path, "# Lamps\n\nWe lit the lamp at dusk. The wind blew hard.\n\nBy midnight the lamp at the pier was out, and nobody saw.\n");
        await library.ImportFilesAsync([path]);
        _text158 = library.SelectedDoc?.Id ?? 0;
        var view = FindVisuals<LibraryView>(window).FirstOrDefault();
        System.Windows.Controls.FlowDocumentScrollViewer? reader = null;
        await Until(() => (reader = FindVisuals<System.Windows.Controls.FlowDocumentScrollViewer>(window).FirstOrDefault(r => r.Name == "Reader" && r.IsVisible)) is { Document: not null }
                          && new HighlightText(reader.Document).Text.Contains("the pier"), 50);
        if (view == null || reader?.Document == null) { Check(log, false, "no reader"); return; }
        var map = new HighlightText(reader.Document);
        int first = map.Text.IndexOf("the lamp", StringComparison.Ordinal);
        int second = map.Text.IndexOf("the lamp", first + 1, StringComparison.Ordinal);
        reader.Focus();
        reader.Selection.Select(map.PointerAt(second)!, map.PointerAt(second + "the lamp".Length)!);
        var h = await view.HighlightSelectionAsync("green");
        Check(log, h is { Quote: "the lamp", Color: "green" } && h.Before.EndsWith("By midnight ", StringComparison.Ordinal) && h.Offset == second && library.ShowNotesPanel,
            $"select the second “the lamp”, pick green: a highlight (with the words before it: “…{h?.Before}”), the panel opens");
        await Until(() => view.HighlightStart(library.Highlights.FirstOrDefault(x => x.Id == h!.Id)!) != null, 40);
        var start = view.HighlightStart(h!);
        var fresh = new HighlightText(reader.Document);
        var brush = start == null ? null : new TextRange(start, start.GetPositionAtOffset(3)!).GetPropertyValue(TextElement.BackgroundProperty) as SolidColorBrush;
        Check(log, start != null && fresh.OffsetOf(start) == second && brush != null && brush.Color.G > brush.Color.R,
            "after the reader draws it again, the second copy is the one coloured (green), not the first");
        h!.Note = "Which pier?";
        await Until(() => Svc<DataStore>().Run(db => db.DocHighlights.Where(x => x.Id == h.Id).Select(x => x.Note).First()) == "Which pier?", 40);
        Check(log, Svc<DataStore>().Run(db => db.DocHighlights.Where(x => x.Id == h.Id).Select(x => x.Note).First()) == "Which pier?", "a note typed beside it is saved");
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "highlights.png"));

        // the text moves: it's found again; the words change: it's lost
        var doc = library.SelectedDoc!;
        doc.Markdown = "# Lamps\n\nA new first line pushes everything down.\n\n" + doc.Markdown["# Lamps\n\n".Length..];
        library.RequestRender();
        await Until(() => new HighlightText(reader.Document!).Text.StartsWith("Lamps\nA new", StringComparison.Ordinal), 40);
        await Task.Delay(200);
        var moved = view.HighlightStart(h);
        var movedMap = new HighlightText(reader.Document!);
        int expect = movedMap.Text.IndexOf("the lamp", movedMap.Text.IndexOf("the lamp", StringComparison.Ordinal) + 1, StringComparison.Ordinal);
        Check(log, moved != null && movedMap.OffsetOf(moved) == expect && !h.IsLost, "a line added above: still on the second copy");
        doc.Markdown = doc.Markdown.Replace("By midnight the lamp at the pier", "By midnight the beacon at the pier");
        library.RequestRender();
        await Until(() => h.IsLost, 40);
        Check(log, h.IsLost && view.HighlightStart(h) == null, "its words changed: “not found any more” (it doesn't jump to the other copy)");
        doc.Markdown = doc.Markdown.Replace("the beacon at the pier", "the lamp at the pier");
        library.RequestRender();
        await Until(() => !h.IsLost, 40);

        // delete + Undo, then into a note
        await library.DeleteHighlightCommand.ExecuteAsync(h);
        Check(log, library.Highlights.Count == 0 && Svc<DataStore>().Run(db => db.DocHighlights.Count(x => x.DocId == _text158)) == 0, "delete: gone");
        var toast = Svc<ToastService>().Toasts.LastOrDefault(t => t.Message == "Deleted the highlight");
        toast?.ActCommand.Execute(null);
        await Until(() => library.Highlights.Count == 1, 40);
        Check(log, library.Highlights.FirstOrDefault() is { Note: "Which pier?", Quote: "the lamp" }, "Undo: back, with its note");
        await library.ExportHighlightsCommand.ExecuteAsync(null);
        var exported = library.LastHighlightsNoteId is int noteId ? Svc<DataStore>().Run(db => db.Notes.Where(n => n.Id == noteId).Select(n => new { n.Title, n.PlainText }).FirstOrDefault()) : null;
        Check(log, exported != null && exported.Title == "Highlights — Lamps" && exported.PlainText.Contains("“the lamp”") && exported.PlainText.Contains("Which pier?"),
            $"copied into a note: {exported?.Title}");

        // private
        Core.PrivacyState.ShowPrivate = false;
        var hidden = Svc<DataStore>();
        await Svc<PrivacyService>().SetAsync(new LibraryDoc { Id = _text158 }, true, quiet: true);
        Check(log, hidden.Run(db => db.DocHighlights.Count(x => x.DocId == _text158)) == 0 && hidden.Run(db => db.DocHighlights.IgnoreQueryFilters().Count(x => x.DocId == _text158)) == 1,
            "a private document's highlights stay out while private items are hidden");
        await Svc<PrivacyService>().SetAsync(new LibraryDoc { Id = _text158 }, false, quiet: true);
    }
}
#endif
