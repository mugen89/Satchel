#if DEBUG
using System.IO;
using System.Windows;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.Views.Pages;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for "Notes: text from a picture" (<c>--debug-v200-only Ocr</c>): Windows' own text recognition reads a picture
/// (drawn here with GDI — pictures drawn with WPF come out blank while Windows is locked), one with a see-through background, one
/// bigger than Windows reads (made smaller), a blank one, a file that isn't a picture; a new note from a picture file and from a
/// copied one (the clipboard itself is never touched: a test hook stands in), the text into the note that's open — at the caret
/// in a text note, as items in a checklist, at the end of a code note; the menu items.
/// </summary>
internal static partial class DebugAutomation
{
    private static readonly string[] Cafe200 = ["Harbour Lantern Cafe", "Two flat whites and a scone", "Thank you for visiting"];

    /// <summary>Text drawn with GDI on white (black, anti-aliased): a BGRA picture, opaque — or see-through where it's white.</summary>
    private static BitmapSource TextPicture200(IReadOnlyList<string> lines, int width = 900, int fontPx = 44, bool seeThrough = false)
    {
        int lineHeight = fontPx * 3 / 2, height = Math.Max(60, 40 + lines.Count * lineHeight);
        var info = new BitmapInfo200 { Size = 40, Width = width, Height = -height, Planes = 1, BitCount = 32 };
        var dc = CreateCompatibleDC(IntPtr.Zero);
        var dib = CreateDIBSection(dc, ref info, 0, out var bits, IntPtr.Zero, 0);
        var oldBitmap = SelectObject(dc, dib);
        var white = new byte[width * 4 * height];
        Array.Fill(white, (byte)0xFF);
        Marshal.Copy(white, 0, bits, white.Length);
        var font = CreateFontW(-fontPx, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 4, 0, "Segoe UI");
        var oldFont = SelectObject(dc, font);
        SetTextColor(dc, 0);
        SetBkMode(dc, 1);
        for (int i = 0; i < lines.Count; i++) TextOutW(dc, 24, 20 + i * lineHeight, lines[i], lines[i].Length);
        GdiFlush();
        var pixels = new byte[white.Length];
        Marshal.Copy(bits, pixels, 0, pixels.Length);
        SelectObject(dc, oldFont);
        SelectObject(dc, oldBitmap);
        DeleteObject(font);
        DeleteObject(dib);
        DeleteDC(dc);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (seeThrough)
            {
                // black, as see-through as the paper was white
                int light = (pixels[i] + pixels[i + 1] + pixels[i + 2]) / 3;
                pixels[i] = pixels[i + 1] = pixels[i + 2] = 0;
                pixels[i + 3] = (byte)(255 - light);
            }
            else pixels[i + 3] = 255;
        }
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    private static string SavePng200(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var fs = File.Create(path);
        encoder.Save(fs);
        return path;
    }

    /// <summary>Every word of the line is in what was read (letters and digits only, any case).</summary>
    private static bool ReadLine200(IEnumerable<string> read, string line)
    {
        static string Plain(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        var all = Plain(string.Join(" ", read));
        return line.Split(' ').All(w => all.Contains(Plain(w), StringComparison.Ordinal));
    }

    // ===== Windows reads it =====

    private static async Task OcrRead200Async(string dir, StringBuilder log)
    {
        var langs = OcrService.Languages;
        Check(log, OcrService.IsAvailable, $"Windows can read text here: {string.Join(", ", langs.Select(l => $"{l.Tag} ({l.Name})"))}");
        if (!OcrService.IsAvailable) return;

        var started = DateTime.Now;
        var text = await OcrService.ReadAsync(TextPicture200(Cafe200));
        var took = DateTime.Now - started;
        Check(log, text != null && Cafe200.All(l => ReadLine200(text.Lines, l)) && text.Lines.Count == 3,
            $"a picture with three lines: “{string.Join(" | ", text?.Lines ?? [])}” in {text?.Language} ({took.TotalMilliseconds:0} ms)");

        var clear = await OcrService.ReadAsync(TextPicture200(Cafe200, seeThrough: true));
        Check(log, clear != null && Cafe200.All(l => ReadLine200(clear.Lines, l)), $"dark text on a see-through background (put on white): “{string.Join(" | ", clear?.Lines ?? [])}”");

        var wide = await OcrService.ReadAsync(TextPicture200(["Wider than Windows reads"], width: 12_000, fontPx: 64));
        Check(log, wide != null && ReadLine200(wide.Lines, "Wider than Windows reads"), $"12,000 px wide (Windows reads 10,000): made smaller, read — “{string.Join(" | ", wide?.Lines ?? [])}”");

        var blank = await OcrService.ReadAsync(TextPicture200([]));
        Check(log, blank is { Lines.Count: 0 }, "a blank picture: no lines");

        var png = SavePng200(TextPicture200(Cafe200), Path.Combine(dir, "ocr-cafe.png"));
        var fromFile = await OcrService.ReadFileAsync(png);
        Check(log, fromFile != null && Cafe200.All(l => ReadLine200(fromFile.Lines, l)), "the same, from a .png file");
        var bogus = Path.Combine(dir, "ocr-not-a-picture.png");
        await File.WriteAllTextAsync(bogus, "this is not a picture");
        string? problem = null;
        try { await OcrService.ReadFileAsync(bogus); }
        catch (InvalidDataException e) { problem = e.Message; }
        Check(log, problem == "That file isn't a picture Windows can open.", $"a file that isn't a picture: “{problem}”");
        Check(log, NotesViewModel.PictureTitle(["Harbour Lantern Cafe", "x"], "receipt.jpg") == "Harbour Lantern Cafe"
                   && NotesViewModel.PictureTitle(["12.40", "x"], "receipt.jpg") == "Text from receipt"
                   && NotesViewModel.PictureTitle(["--"], "the copied picture") == "Text from a copied picture",
            "the title: the first line when it reads like one, else “Text from receipt” / “Text from a copied picture”");
    }

    // ===== into notes =====

    private static async Task OcrNotes200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        if (!OcrService.IsAvailable)
        {
            Check(log, false, "Windows can read text here");
            return;
        }
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        string Last() => toasts.Toasts.LastOrDefault()?.Message ?? "";
        await SplitReset200(vm);
        var png = SavePng200(TextPicture200(Cafe200), Path.Combine(dir, "ocr-receipt.png"));

        // a new note from a picture file
        var page = await PageAsync<NotesViewModel>(vm, "Notes", null, 900);
        var made = await page.NewFromPictureFileAsync(png);
        await Until(() => page.Editor?.Note == made, 30);
        Check(log, made != null && made.Title == "Harbour Lantern Cafe" && Cafe200.All(l => ReadLine200([made.PlainText], l)) && page.Editor?.Note == made
                   && store.Run(db => db.Notes.Any(n => n.Id == made.Id)) && Last().StartsWith("Read 3 lines from ocr-receipt.png", StringComparison.Ordinal),
            $"New note ▾ → Text from a picture: “{made?.Title}”, open — “{Last()}”");

        // from a copied picture (a test hook stands in for the clipboard)
        try
        {
            NotesViewModel.CopiedPictureForTests = () => TextPicture200(["Platform four at noon", "Bring the blue umbrella"]);
            await page.NewFromPictureCommand.ExecuteAsync("copied");
            var copied = page.Editor?.Note;
            Check(log, copied != null && copied != made && copied.Title == "Platform four at noon" && ReadLine200([copied.PlainText], "Bring the blue umbrella")
                       && Last().StartsWith("Read 2 lines from the copied picture", StringComparison.Ordinal),
                $"… Text from a copied picture: “{copied?.Title}” — “{Last()}”");
            NotesViewModel.CopiedPictureForTests = () => null;
            int before = store.Run(db => db.Notes.Count());
            await page.NewFromPictureCommand.ExecuteAsync("copied");
            Check(log, store.Run(db => db.Notes.Count()) == before && Last() == "Copy a picture first — Win+Shift+S takes one of the screen", $"nothing copied: “{Last()}”");
        }
        finally
        {
            NotesViewModel.CopiedPictureForTests = null;
        }

        // into a text note, at the caret
        var note = new Note { Type = NoteType.Text, Title = "Café notes", Content = "", PlainText = "" };
        var (content, plain) = RichTextUtil.Append(null, ["Before the picture", "", "After the picture"]);
        note.Content = content;
        note.PlainText = plain;
        await store.AddAsync(note);
        page = await PageAsync<NotesViewModel>(vm, "Notes", note.Id, 1200);
        await Until(() => page.Editor?.Note.Id == note.Id, 30);
        var rich = FindVisuals<NoteEditorView>(window).FirstOrDefault(v => v.IsVisible)?.Rich;
        await Until(() => rich is { IsVisible: true } && rich.Rtb.Document.Blocks.Count >= 3, 30);
        if (rich == null)
        {
            Check(log, false, "the note opens in its editor");
            return;
        }
        rich.Rtb.CaretPosition = ((Paragraph)rich.Rtb.Document.Blocks.ElementAt(1)).ContentStart;
        bool done = await page.TextFromPictureFileAsync(png);
        var paragraphs = rich.Rtb.Document.Blocks.OfType<Paragraph>().Select(p => new TextRange(p.ContentStart, p.ContentEnd).Text).ToList();
        Check(log, done && paragraphs.Count == 5 && paragraphs[0] == "Before the picture" && paragraphs[4] == "After the picture"
                   && ReadLine200([paragraphs[1]], Cafe200[0]) && ReadLine200([paragraphs[3]], Cafe200[2])
                   && rich.Rtb.CaretPosition.Paragraph == rich.Rtb.Document.Blocks.ElementAt(3) && Last().Contains("— at the caret", StringComparison.Ordinal),
            $"⋯ → Text from a picture, in a text note: at the caret (in the empty line), the caret after it — {string.Join(" | ", paragraphs)} — “{Last()}”");
        // (the page's own copy of the note: it reads them from the database)
        var open = page.Editor!.Note;
        await page.FlushAsync();
        await Until(() => ReadLine200([open.PlainText], Cafe200[1]) && ReadLine200([store.Run(db => db.Notes.First(n => n.Id == note.Id)).PlainText], Cafe200[1]), 30);
        Check(log, ReadLine200([open.PlainText], Cafe200[1]), "and in the note (saved with it)");

        // into a checklist: items
        var list = new Note { Type = NoteType.Checklist, Title = "Café list", Content = Note.SerializeItems(ChecklistTree.Parse("- [ ] Milk")), PlainText = "Milk" };
        await store.AddAsync(list);
        page = await PageAsync<NotesViewModel>(vm, "Notes", list.Id, 1200);
        await Until(() => page.Editor?.Note.Id == list.Id, 30);
        await page.TextFromPictureFileAsync(png);
        var items = page.Editor?.Items.Select(i => i.Text).ToList() ?? [];
        Check(log, items.Count == 4 && items[0] == "Milk" && ReadLine200([items[1]], Cafe200[0]) && Last().Contains("— as items", StringComparison.Ordinal),
            $"in a checklist: items — {string.Join(" | ", items)}");

        // into a code note: at the end
        var code = new Note { Type = NoteType.Code, Title = "Café code", Content = "// before", Language = "Plain text" };
        await store.AddAsync(code);
        page = await PageAsync<NotesViewModel>(vm, "Notes", code.Id, 1200);
        await Until(() => page.Editor?.Note.Id == code.Id, 30);
        await page.TextFromPictureFileAsync(png);
        var codeText = page.Editor?.Note.Content ?? "";
        Check(log, codeText.StartsWith("// before\n", StringComparison.Ordinal) && ReadLine200([codeText], Cafe200[2]) && Last().Contains("— at the end", StringComparison.Ordinal),
            $"in a code note: at the end — “{codeText.Replace("\n", " | ")}”");

        // nothing in it, not a picture
        var blank = SavePng200(TextPicture200([]), Path.Combine(dir, "ocr-blank.png"));
        int notes = store.Run(db => db.Notes.Count());
        Check(log, await page.NewFromPictureFileAsync(blank) == null && Last() == "Windows found no text in that picture" && store.Run(db => db.Notes.Count()) == notes,
            $"a picture with no text: no note — “{Last()}”");
        var bogus = Path.Combine(dir, "ocr-bogus.jpg");
        await File.WriteAllTextAsync(bogus, "not a picture");
        Check(log, await page.NewFromPictureFileAsync(bogus) == null && Last() == "That file isn't a picture Windows can open.", $"not a picture: “{Last()}”");
    }

    // ===== the menus =====

    private static async Task OcrMenus200Async(MainWindow window, MainWindowViewModel vm, StringBuilder log)
    {
        var choices = string.Join(" · ", NotesViewModel.FromPictureChoices.Select(c => c.Label));
        Check(log, choices == "Text from a picture… · Text from a copied picture", $"New note ▾: {choices}");
        if (!OcrService.IsAvailable) return;
        var toasts = Svc<ToastService>();
        string Last() => toasts.Toasts.LastOrDefault()?.Message ?? "";
        await SplitReset200(vm);
        var page = await PageAsync<NotesViewModel>(vm, "Notes", null, 1200);
        var view = FindVisuals<NotesView>(window).FirstOrDefault(v => v.IsVisible);
        var menu = view?.NewMenuButton.ContextMenu;
        if (menu == null)
        {
            Check(log, false, "New note ▾ has its menu");
            return;
        }
        try
        {
            NotesViewModel.CopiedPictureForTests = () => TextPicture200(["Gate twelve boarding", "Seat fourteen by the window"]);
            menu.PlacementTarget = view!.NewMenuButton;
            menu.IsOpen = true;
            await Task.Delay(400);
            var file = menu.ItemContainerGenerator.ContainerFromIndex(menu.Items.Count - 2) as MenuItem;
            var copied = menu.ItemContainerGenerator.ContainerFromIndex(menu.Items.Count - 1) as MenuItem;
            Check(log, file?.Header as string == "Text from a picture…" && file.Icon as string == Glyphs.Picture
                       && copied?.Header as string == "Text from a copied picture" && copied.Icon as string == Glyphs.Photo,
                $"the menu's last two: “{file?.Header}”, “{copied?.Header}”");
            copied?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent, copied));
            menu.IsOpen = false;
            await Until(() => page.Editor?.Note.Title == "Gate twelve boarding", 40);
            Check(log, page.Editor?.Note.Title == "Gate twelve boarding", $"… a click on the copied one: a note, “{page.Editor?.Note.Title}”");

            // the note's ⋯: into the note that's open
            var editor = FindVisuals<NoteEditorView>(window).FirstOrDefault(v => v.IsVisible);
            var more = editor == null ? null : FindVisuals<Button>(editor).FirstOrDefault(b => b.Content as string == Glyphs.More && b.ContextMenu != null);
            if (more?.ContextMenu is not { } dots)
            {
                Check(log, false, "the note has its ⋯ menu");
                return;
            }
            dots.PlacementTarget = more;
            dots.IsOpen = true;
            await Task.Delay(400);
            var items = dots.Items.OfType<MenuItem>().ToList();
            var fromFile = items.FirstOrDefault(i => i.Header as string == "Text from a picture…");
            var fromCopied = items.FirstOrDefault(i => i.Header as string == "Text from a copied picture");
            Check(log, fromFile is { IsEnabled: true, CommandParameter: "file", Command: not null } && fromCopied is { IsEnabled: true, CommandParameter: "copied", Command: not null }
                       && fromFile.Icon as string == Glyphs.Picture,
                $"⋯: “{fromFile?.Header}” and “{fromCopied?.Header}”, both ready");
            dots.IsOpen = false;
            NotesViewModel.CopiedPictureForTests = () => TextPicture200(["Platform two"]);
            fromCopied?.Command?.Execute(fromCopied.CommandParameter);
            await Until(() => Last().StartsWith("Read 1 line from the copied picture", StringComparison.Ordinal), 40);
            var rich = editor!.Rich;
            var text = new TextRange(rich.Rtb.Document.ContentStart, rich.Rtb.Document.ContentEnd).Text;
            Check(log, Last().StartsWith("Read 1 line from the copied picture —", StringComparison.Ordinal) && ReadLine200([text], "Platform two") && ReadLine200([text], "Gate twelve boarding"),
                $"… Text from a copied picture: into the note — “{Last()}”");
        }
        finally
        {
            NotesViewModel.CopiedPictureForTests = null;
            menu.IsOpen = false;
        }
    }

    // ===== how it looks =====

    private static async Task OcrLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var settings = Svc<SettingsService>().Current;
        var theme = settings.Theme;
        try
        {
            await SplitReset200(vm);
            var page = await PageAsync<NotesViewModel>(vm, "Notes", null, 1200);
            var view = FindVisuals<NotesView>(window).FirstOrDefault(v => v.IsVisible);
            if (view?.NewMenuButton.ContextMenu is { } menu)
            {
                menu.PlacementTarget = view.NewMenuButton;
                menu.IsOpen = true;
                await Task.Delay(600);
                // (a menu is a window of its own — on the hidden desktop it opens in the screen's corner: drawn under its button)
                var shown = PresentationSource.FromVisual(menu) != null && menu.ActualWidth > 0 && window.Content is FrameworkElement;
                if (shown) CaptureOver200(window, menu, view.NewMenuButton.TranslatePoint(new Point(0, view.NewMenuButton.ActualHeight + 2), (UIElement)window.Content),
                    Path.Combine(dir, "notes-ocr-menu.png"));
                Check(log, shown, $"New note ▾, open: notes-ocr-menu.png ({menu.ActualWidth:0}×{menu.ActualHeight:0})");
                menu.IsOpen = false;
            }
            if (!OcrService.IsAvailable) return;
            var png = SavePng200(TextPicture200(["Lantern Street Bakery", "Sourdough loaf 4.20", "Cinnamon buns x2 5.60", "Total 9.80"]), Path.Combine(dir, "ocr-bakery.png"));
            var made = await page.NewFromPictureFileAsync(png);
            await Until(() => page.Editor?.Note == made, 30);
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "notes-ocr.png"));
            Check(log, made?.Title == "Lantern Street Bakery", $"a note from a receipt: “{made?.Title}” — {made?.PlainText.Replace("\n", " | ").Trim()}");
            settings.Theme = "graphite";
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "notes-ocr-dark.png"));
        }
        finally
        {
            settings.Theme = theme;
        }
    }

    /// <summary>The window with something of another window (an open menu) drawn over it, at a place in the window.</summary>
    private static void CaptureOver200(Window window, FrameworkElement over, Point at, string path)
    {
        if (window.Content is not FrameworkElement root) return;
        root.UpdateLayout();
        over.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(window);
        double w = root.ActualWidth, h = root.ActualHeight;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(w * dpi.DpiScaleX), (int)Math.Ceiling(h * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var visual = new DrawingVisual();
        using (var ctx = visual.RenderOpen())
        {
            ctx.DrawRectangle(window.Background, null, new Rect(0, 0, w, h));
            ctx.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, w, h));
            ctx.DrawRectangle(new VisualBrush(over) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null,
                new Rect(at, new Size(over.ActualWidth, over.ActualHeight)));
        }
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }

    // ----- GDI, to draw text without WPF -----

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo200
    {
        public int Size;
        public int Width;
        public int Height;
        public short Planes;
        public short BitCount;
        public int Compression;
        public int SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public int ClrUsed;
        public int ClrImportant;
        public int Colors;
    }

    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BitmapInfo200 info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strike,
        uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, string face);
    [DllImport("gdi32.dll")] private static extern uint SetTextColor(IntPtr hdc, int color);
    [DllImport("gdi32.dll")] private static extern int SetBkMode(IntPtr hdc, int mode);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern bool TextOutW(IntPtr hdc, int x, int y, string text, int length);
    [DllImport("gdi32.dll")] private static extern bool GdiFlush();
}
#endif
