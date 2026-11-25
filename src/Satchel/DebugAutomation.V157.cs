#if DEBUG
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.EntityFrameworkCore;
using Satchel.Behaviors;
using Satchel.Controls;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;

namespace Satchel;

/// <summary>
/// Version 1.5.7 checks (<c>--debug-v157-test &lt;dir&gt;</c>, <c>--debug-v157-only part,part</c>): Pixel studio — drawing
/// (pencil, line, rectangle, ellipse, fill, mirror, shift, flips), layers blended, undo, a sprite stored and read back,
/// the files (a frame, a sprite sheet, an animated GIF — decoded again and checked pixel by pixel), colours, the tab
/// (a new sprite, the tools through the canvas, layers and frames with undo, playing, saved and reopened, the example,
/// a board, search, privacy, delete + Undo), screenshots.
/// </summary>
internal static partial class DebugAutomation
{
    private const uint Red157 = 0xFFD9573B, Blue157 = 0xFF3E7CB1, Green157 = 0xFF5DBB63;
    private static int _sprite157;

    private static async Task V157TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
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
                         ("Drawing", () => { Drawing157(log); return Task.CompletedTask; }),
                         ("Files and colours", () => { Files157(log, dir); return Task.CompletedTask; }),
                         ("A new sprite", () => New157Async(window, vm, dir, log)),
                         ("The tools on the canvas", () => Tools157Async(window, vm, dir, log)),
                         ("Layers and frames", () => Layers157Async(window, vm, dir, log)),
                         ("Saved and read back", () => Saved157Async(window, vm, dir, log)),
                         ("The example, a board, search", () => Example157Async(window, vm, dir, log)),
                         ("Privacy and delete", () => Delete157Async(vm, log)),
                     })
            {
                if (Environment.GetCommandLineArgs().SkipWhile(a => a != "--debug-v157-only").Skip(1).FirstOrDefault() is { } only
                    && !only.Split(',').Any(o => name.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase))) continue;
                log.AppendLine($"== {name} ==");
                try { await part(); }
                catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
                File.WriteAllText(Path.Combine(dir, "v157.txt"), log.ToString());
            }
        }
        finally { UiCommands.LinkCatcher = null; }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v157.txt"), log.ToString());
    }

    private static string Grid157(PixelDoc doc, uint[] px, Func<uint, char>? map = null)
    {
        map ??= p => p == 0 ? '.' : p == Red157 ? 'r' : p == Blue157 ? 'b' : p == Green157 ? 'g' : '#';
        var sb = new StringBuilder();
        for (int y = 0; y < doc.Height; y++)
        {
            for (int x = 0; x < doc.Width; x++) sb.Append(map(px[y * doc.Width + x]));
            if (y < doc.Height - 1) sb.Append('/');
        }
        return sb.ToString();
    }

    private static (int W, int H, uint[] Px) Decode157(BitmapSource frame)
    {
        var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        var px = new uint[bgra.PixelWidth * bgra.PixelHeight];
        bgra.CopyPixels(px, bgra.PixelWidth * 4, 0);
        return (bgra.PixelWidth, bgra.PixelHeight, px);
    }

    private static (int W, int H, uint[] Px) DecodePng157(byte[] bytes) =>
        Decode157(BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0]);

    // ===== the engine =====

    private static void Drawing157(StringBuilder log)
    {
        var doc = PixelDoc.Blank(6, 6);
        var cel = doc.Cel(0, 0);
        doc.Line(cel, 0, 0, 5, 3, Red157);
        Check(log, Grid157(doc, cel) == "r...../.rr.../...rr./.....r/....../......",
            $"a line (0,0)→(5,3): {Grid157(doc, cel)}");
        Array.Clear(cel);
        doc.Rect(cel, 1, 1, 4, 3, Blue157, filled: false);
        Check(log, Grid157(doc, cel) == "....../.bbbb./.b..b./.bbbb./....../......", $"a rectangle's outline: {Grid157(doc, cel)}");
        doc.Fill(cel, 2, 2, Green157);
        Check(log, Grid157(doc, cel) == "....../.bbbb./.bggb./.bbbb./....../......", $"fill inside it stops at the outline: {Grid157(doc, cel)}");
        int outside = doc.Fill(cel, 0, 0, Red157);
        Check(log, outside == 36 - 12, $"fill outside: {outside} pixels (36 − 12 of the box)");
        Array.Clear(cel);
        doc.Ellipse(cel, 0, 0, 5, 5, Blue157, filled: false);
        var ring = Grid157(doc, cel);
        Check(log, ring.Split('/').All(row => row.Contains('b')) && cel[2 * 6 + 2] == 0 && cel[0] == 0, $"an ellipse's outline (corners and middle empty): {ring}");
        Array.Clear(cel);
        doc.Plot(cel, 1, 2, Red157, mirror: true);
        Check(log, cel[2 * 6 + 1] == Red157 && cel[2 * 6 + 4] == Red157, "mirror: a pixel and its twin across the middle");
        doc.Shift(cel, 1, -1);
        Check(log, cel[1 * 6 + 2] == Red157 && cel[1 * 6 + 5] == Red157 && cel[2 * 6 + 1] == 0, "shift one right and one up");
        doc.FlipHorizontal(cel);
        Check(log, cel[1 * 6 + 3] == Red157 && cel[1 * 6 + 0] == Red157, "flip left–right");
        doc.FlipVertical(cel);
        Check(log, cel[4 * 6 + 3] == Red157 && cel[4 * 6 + 0] == Red157 && cel[1 * 6 + 3] == 0, "flip upside down");

        // layers blended
        var two = PixelDoc.Blank(2, 1);
        two.AddLayer(0, "Top");
        two.Cel(0, 0)[0] = Blue157;
        two.Cel(0, 0)[1] = Blue157;
        two.Cel(0, 1)[0] = Red157;
        two.Layers[1].Opacity = 0.5;
        var mix = two.Composite(0);
        uint expect = PixelDoc.Over(Blue157, Red157, 0.5);
        Check(log, mix[0] == expect && mix[1] == Blue157 && (mix[0] >> 16 & 0xFF) is > 0x3E and < 0xD9,
            $"a half-see-through layer over another: {PixelRender.Hex(mix[0])} (between red and blue), the rest blue");
        two.Layers[1].Visible = false;
        Check(log, two.Composite(0)[0] == Blue157, "a hidden layer doesn't show");
        Check(log, PixelDoc.Over(0, 0x80FF0000) == 0x80FF0000 && PixelDoc.Over(0xFF00FF00, 0xFFFF0000) == 0xFFFF0000, "see-through over nothing stays half; opaque covers");

        // undo
        var u = PixelDoc.Blank(4, 4);
        var c = u.Cel(0, 0);
        var before = (uint[])c.Clone();
        u.Line(c, 0, 0, 3, 3, Red157);
        u.History.PushCel("Line", c, before);
        u.History.Undo();
        Check(log, c.All(p => p == 0) && u.History.CanRedo, "undo: the line goes");
        u.History.Redo();
        Check(log, c[0] == Red157 && c[15] == Red157 && u.History.CanUndo, "redo: it's back");
        var snap = u.Snapshot();
        u.AddFrame(0, copy: true);
        u.AddLayer(0);
        Check(log, u.Frames.Count == 2 && u.Layers.Count == 2 && u.Cel(1, 0)[0] == Red157 && u.Cel(1, 1).All(p => p == 0), "a copied frame and a new (empty) layer");
        u.Restore(snap);
        Check(log, u.Frames.Count == 1 && u.Layers.Count == 1 && u.Cel(0, 0)[15] == Red157, "a snapshot puts layers and frames back");

        // stored and read back
        var doc2 = PixelDoc.Blank(5, 3);
        doc2.AddLayer(0, "Eyes");
        doc2.Layers[0].Opacity = 0.75;
        doc2.Layers[1].Visible = false;
        doc2.AddFrame(0, copy: false);
        doc2.Line(doc2.Cel(0, 0), 0, 0, 4, 2, Red157);
        doc2.Plot(doc2.Cel(1, 1), 2, 1, 0x80112233);
        var json = doc2.ToJson(["#112233", "#FFFFFF"]);
        var back = PixelDoc.FromJson(json, 5, 3, out var palette);
        bool same = back.Frames.Count == 2 && back.Layers.Count == 2 && back.Layers[1].Name == "Eyes" && !back.Layers[1].Visible
                    && Math.Abs(back.Layers[0].Opacity - 0.75) < 1e-9 && palette.SequenceEqual(["#112233", "#FFFFFF"])
                    && Enumerable.Range(0, 2).All(f => Enumerable.Range(0, 2).All(l => back.Cel(f, l).SequenceEqual(doc2.Cel(f, l))));
        Check(log, same && PixelDoc.Pack(new uint[16]) == "" && json.Length < 600, $"stored and read back: the same layers, frames, pixels and palette ({json.Length} characters, empty layers stored as nothing)");
        var broken = PixelDoc.FromJson("{not json", 4, 4, out _);
        Check(log, broken.Layers.Count == 1 && broken.Frames.Count == 1, "unreadable data: a blank sprite, not an error");
    }

    // ===== files and colours =====

    private static void Files157(StringBuilder log, string dir)
    {
        var doc = PixelDoc.Blank(3, 2);
        doc.Plot(doc.Cel(0, 0), 0, 0, Red157);
        doc.Plot(doc.Cel(0, 0), 2, 1, Blue157);
        doc.AddFrame(0, copy: false);
        doc.Plot(doc.Cel(1, 0), 1, 0, Green157);
        doc.AddFrame(1, copy: false);
        var png = DecodePng157(PixelRender.FramePng(doc, 0, 4));
        Check(log, png.W == 12 && png.H == 8 && png.Px[0] == Red157 && png.Px[3] == Red157 && png.Px[3 * 12 + 3] == Red157 && png.Px[4] == 0
                   && png.Px[7 * 12 + 11] == Blue157,
            $"a frame as a PNG at 4×: {png.W} × {png.H}, each pixel a 4 × 4 block, see-through kept");
        var sheet = DecodePng157(PixelRender.SheetPng(doc, 2));
        Check(log, sheet.W == 18 && sheet.H == 4 && sheet.Px[0] == Red157 && sheet.Px[(3 + 1) * 2] == Green157 && sheet.Px[12] == 0,
            $"the sprite sheet: three frames in a row ({sheet.W} × {sheet.H} at 2×)");
        var gridSheet = DecodePng157(PixelRender.SheetPng(doc, 1, columns: 2));
        Check(log, gridSheet.W == 6 && gridSheet.H == 4, $"…or in rows of two ({gridSheet.W} × {gridSheet.H})");
        var gifBytes = PixelRender.Gif(doc, 8, 3);
        File.WriteAllBytes(Path.Combine(dir, "test.gif"), gifBytes);
        var gif = new GifBitmapDecoder(new MemoryStream(gifBytes), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var g0 = Decode157(gif.Frames[0]);
        var g1 = Decode157(gif.Frames[1]);
        Check(log, gif.Frames.Count == 3 && g0.W == 9 && g0.H == 6 && g0.Px[0] == Red157 && g0.Px[5 * 9 + 8] == Blue157 && g0.Px[3] >> 24 == 0
                   && g1.Px[3] == Green157 && g1.Px[0] >> 24 == 0,
            $"an animated GIF: {gif.Frames.Count} frames of {g0.W} × {g0.H}, decoded back pixel for pixel, see-through kept");
        // a lot of colours (past what a GIF holds) still makes a GIF
        var many = PixelDoc.Blank(32, 32);
        for (int i = 0; i < 1024; i++) many.Cel(0, 0)[i] = 0xFF000000 | (uint)(i * 2741 % 0xFFFFFF);
        var manyGif = new GifBitmapDecoder(new MemoryStream(PixelRender.Gif(many, 8, 1)), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        Check(log, manyGif.Frames.Count == 1 && manyGif.Frames[0].PixelWidth == 32, "1,024 colours: still a GIF (the rest take the nearest of 255)");
        Check(log, PixelRender.Parse("#3E7CB1") == Blue157 && PixelRender.Parse("3e7cb1") == Blue157 && PixelRender.Parse("#f00") == 0xFFFF0000
                   && PixelRender.Hex(Blue157) == "#3E7CB1" && PixelRender.Hex(0x80112233) == "#80112233" && PixelRender.Parse("nope", 7) == 7,
            "colours as text, both ways");
        var (h, s, v) = PixelRender.ToHsv(Blue157);
        Check(log, PixelRender.FromHsv(h, s, v) == Blue157 && PixelRender.FromHsv(0, 1, 1) == 0xFFFF0000 && PixelRender.FromHsv(120, 1, 1) == 0xFF00FF00,
            $"hue, saturation, brightness and back ({h:0}°, {s:0.00}, {v:0.00})");
    }

    // ===== the tab =====

    private static async Task<PixelStudioViewModel> Studio157Async(MainWindowViewModel vm, object? parameter = null)
    {
        var page = await PageAsync<PixelStudioViewModel>(vm, "Pixels", parameter, 900);
        await Until(() => !page.IsLoading, 30);
        return page;
    }

    private static async Task<PixelCanvas?> Canvas157Async(MainWindow window)
    {
        PixelCanvas? canvas = null;
        await Until(() => (canvas = FindVisuals<PixelCanvas>(window).FirstOrDefault(c => c.IsVisible && c.ActualWidth > 50)) != null, 40);
        return canvas;
    }

    private static async Task New157Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Studio157Async(vm);
        Check(log, page.IsGallery && !page.HasSprites, "Pixel studio opens on an empty gallery");
        Capture(window, Path.Combine(dir, "gallery-empty.png"));
        await page.NewSpriteCommand.ExecuteAsync(16);
        _sprite157 = page.Current?.Id ?? 0;
        Check(log, page.IsEditing && page.Doc is { Width: 16, Height: 16 } && page.Doc.Layers.Count == 1 && page.Doc.Frames.Count == 1 && page.Frames.Count == 1
                   && page.Palette.Count == 16 && _sprite157 > 0,
            "New sprite → 16 × 16: it opens with a layer, a frame and the Satchel 16 palette");
        var canvas = await Canvas157Async(window);
        await Task.Delay(300);
        Check(log, canvas != null && canvas.Zoom >= 20, $"the canvas fits the sprite ({canvas?.Zoom}× zoom)");
    }

    private static async Task Tools157Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Studio157Async(vm, _sprite157);
        var canvas = await Canvas157Async(window);
        if (canvas == null || page.Doc is not { } doc) { Check(log, false, "no canvas"); return; }
        var cel = doc.Cel(0, 0);
        page.Primary = Red157;
        page.Secondary = Blue157;
        page.Tool = "pencil";
        canvas.Begin((1, 1), false);
        canvas.Continue((4, 1));
        canvas.Continue((4, 3));
        canvas.End((4, 3));
        Check(log, cel[1 * 16 + 1] == Red157 && cel[1 * 16 + 3] == Red157 && cel[2 * 16 + 4] == Red157 && cel[3 * 16 + 4] == Red157 && page.CanUndo,
            "pencil: a stroke with no gaps (the moves between are joined)");
        canvas.Begin((10, 10), true);
        canvas.End((10, 10));
        Check(log, cel[10 * 16 + 10] == Blue157, "the right button draws with the second colour");
        page.UndoCommand.Execute(null);
        Check(log, cel[10 * 16 + 10] == 0 && cel[1 * 16 + 1] == Red157 && page.CanRedo, "Undo takes back only the last stroke");
        page.RedoCommand.Execute(null);
        page.Tool = "line";
        canvas.Begin((0, 15), false);
        canvas.Continue((5, 12));
        Check(log, cel[15 * 16] == 0, "a line shows while dragging but isn't drawn yet");
        canvas.End((15, 15));
        Check(log, Enumerable.Range(0, 16).All(x => cel[15 * 16 + x] == Red157), "…and is put down where the button comes up");
        page.Tool = "rect";
        page.Filled = true;
        page.Primary = Green157;
        canvas.Begin((6, 5), false);
        canvas.End((8, 7));
        Check(log, Enumerable.Range(6, 3).All(x => Enumerable.Range(5, 3).All(y => cel[y * 16 + x] == Green157)), "a filled rectangle");
        page.Filled = false;
        page.Tool = "fill";
        page.Primary = Blue157;
        canvas.Begin((7, 6), false);
        Check(log, cel[6 * 16 + 7] == Blue157 && cel[5 * 16 + 6] == Blue157 && cel[0] == 0, "fill: the green box turns blue, the rest stays");
        page.Tool = "picker";
        canvas.Begin((1, 1), false);
        Check(log, page.Primary == Red157 && page.Tool == "pencil", "the colour picker takes red as the first colour, then it's back to the pencil");
        page.Tool = "eraser";
        canvas.Begin((1, 1), false);
        canvas.End((2, 1));
        Check(log, cel[1 * 16 + 1] == 0 && cel[1 * 16 + 2] == 0, "the eraser makes pixels see-through");
        page.Mirror = true;
        page.Tool = "pencil";
        canvas.Begin((2, 8), false);
        canvas.End((2, 8));
        Check(log, cel[8 * 16 + 2] == Red157 && cel[8 * 16 + 13] == Red157, "mirror: a pixel on the left and its twin on the right");
        page.Mirror = false;
        var beforeMove = (uint[])cel.Clone();
        page.Tool = "move";
        canvas.Begin((5, 5), false);
        canvas.Continue((6, 5));
        canvas.End((6, 6));
        Check(log, cel[6 * 16 + 7] == beforeMove[5 * 16 + 6] && cel[16 * 15 + 0] == 0, "move: the layer's pixels move one right and one down");
        page.UndoCommand.Execute(null);
        Check(log, cel.SequenceEqual(beforeMove), "Undo puts them back");
        await page.SaveAsync();
        await Task.Delay(200);
        await Until(() => Svc<DataStore>().Run(db => db.Sprites.Where(s => s.Id == _sprite157).Select(s => s.DataJson).First()).Length > 100, 40);
        var stored = Svc<DataStore>().Run(db => db.Sprites.Where(s => s.Id == _sprite157).Select(s => new { s.DataJson, s.Thumb, s.FrameCount }).First());
        var reread = PixelDoc.FromJson(stored.DataJson, 16, 16, out _);
        Check(log, reread.Cel(0, 0).SequenceEqual(cel) && stored.Thumb is { Length: > 0 } && stored.FrameCount == 1, "it's saved: the pixels, and a picture for the gallery");
        page.Tool = "pencil";
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "editor-tools.png"));
    }

    private static async Task Layers157Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Studio157Async(vm, _sprite157);
        var canvas = await Canvas157Async(window);
        if (canvas == null || page.Doc is not { } doc) { Check(log, false, "no canvas"); return; }
        page.AddLayerCommand.Execute(null);
        Check(log, doc.Layers.Count == 2 && page.Layer == 1 && page.Layers.Count == 2 && page.Layers[0].Layer.Name == "Layer 2" && page.Layers[0].IsCurrent,
            "a new layer above, chosen (the list shows the top first)");
        page.Primary = Green157;
        page.Tool = "pencil";
        canvas.Begin((0, 0), false);
        canvas.End((0, 0));
        Check(log, doc.Cel(0, 1)[0] == Green157 && doc.Cel(0, 0)[0] == 0 && doc.Composite(0)[0] == Green157, "drawing goes on the chosen layer; it shows over the one below");
        page.ToggleLayerCommand.Execute(page.Layers[0]);
        Check(log, !doc.Layers[1].Visible && doc.Composite(0)[0] == 0, "hidden: it doesn't show");
        canvas.Begin((3, 0), false);
        canvas.End((3, 0));
        Check(log, doc.Cel(0, 1)[3] == 0, "and a hidden layer can't be drawn on");
        page.ToggleLayerCommand.Execute(page.Layers[0]);
        page.LayerDownCommand.Execute(null);
        Check(log, page.Layer == 0 && doc.Layers[0].Name == "Layer 2" && doc.Cel(0, 0)[0] == Green157, "moved down: it's under the first layer now");
        page.UndoCommand.Execute(null);
        Check(log, doc.Layers[1].Name == "Layer 2" && page.Layer == 1, "Undo: back on top");
        page.DuplicateLayerCommand.Execute(null);
        page.DeleteLayerCommand.Execute(null);
        Check(log, doc.Layers.Count == 2, "copied and deleted again");

        // frames
        page.DuplicateFrameCommand.Execute(null);
        Check(log, doc.Frames.Count == 2 && page.Frame == 1 && page.Frames.Count == 2 && doc.Cel(1, 1)[0] == Green157, "copy this frame: frame 2, chosen, the same pixels");
        page.Tool = "eraser";
        canvas.Begin((0, 0), false);
        canvas.End((0, 0));
        Check(log, doc.Cel(1, 1)[0] == 0 && doc.Cel(0, 1)[0] == Green157, "drawing on frame 2 leaves frame 1 as it was");
        page.AddFrameCommand.Execute(null);
        Check(log, doc.Frames.Count == 3 && page.Frame == 2 && doc.Composite(2).All(p => p == 0), "a new empty frame after it");
        page.FrameLeftCommand.Execute(null);
        Check(log, page.Frame == 1 && doc.Composite(1).All(p => p == 0), "moved one earlier");
        page.UndoCommand.Execute(null);
        page.DeleteFrameCommand.Execute(null);
        Check(log, doc.Frames.Count == 2, "deleted");
        page.Onion = true;
        page.SelectFrameCommand.Execute(page.Frames[1]);
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "editor-onion.png"));
        page.Onion = false;
        page.TogglePlayCommand.Execute(null);
        int seen = page.Frame;
        await Until(() => page.Frame != seen, 30);
        Check(log, page.IsPlaying && page.Frame != seen, $"Play: the frames take turns ({page.Fps} a second)");
        Check(log, page.OnEscape() && !page.IsPlaying && page.IsEditing, "Esc stops playing (and stays in the sprite)");
        await page.SaveAsync();
    }

    private static async Task Saved157Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Studio157Async(vm, _sprite157);
        if (page.Doc is not { } doc) return;
        page.Current!.Name = "Test robot";
        page.AddColorCommand.Execute(null);
        page.Primary = 0xFF123456;
        page.AddColorCommand.Execute(null);
        var frames = Enumerable.Range(0, doc.Frames.Count).Select(doc.Composite).ToList();
        await page.SaveAsync();
        await page.CloseSpriteCommand.ExecuteAsync(null);
        var card = page.Sprites.FirstOrDefault(s => s.Id == _sprite157);
        Check(log, page.IsGallery && card?.DisplayName == "Test robot" && card.SizeText == "16 × 16 · 2 frames" && card.Thumb is { Length: > 0 },
            $"back in the gallery: {card?.DisplayName} — {card?.SizeText}");
        await page.CloseSpriteCommand.ExecuteAsync(null);
        await page.OpenSpriteCommand.ExecuteAsync(card);
        var again = page.Doc;
        Check(log, again != null && again.Frames.Count == frames.Count && Enumerable.Range(0, frames.Count).All(f => again.Composite(f).SequenceEqual(frames[f]))
                   && again.Layers.Select(l => l.Name).SequenceEqual(["Layer 1", "Layer 2"]) && page.Palette.Contains("#123456") && !again.History.CanUndo,
            "opened again: every frame as it was, the layers, the colour added to the palette (and a fresh undo list)");
        Capture(window, Path.Combine(dir, "gallery.png"));
    }

    private static async Task Example157Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await Studio157Async(vm);
        if (page.IsEditing) await page.CloseSpriteCommand.ExecuteAsync(null);
        await page.TryExampleCommand.ExecuteAsync(null);
        var doc = page.Doc;
        Check(log, page.Current?.Name == "Bouncy slime" && doc is { Width: 16, Height: 16 } && doc.Frames.Count == 4 && doc.Layers.Count == 2 && page.Fps == 6
                   && doc.Composite(0).Any(p => p != 0) && !doc.Composite(0).SequenceEqual(doc.Composite(1)) && doc.Cel(0, 1).Any(p => p != 0),
            "Try an example: a 16 × 16 slime — a body layer and a face layer, four frames that differ, 6 a second");
        page.TogglePlayCommand.Execute(null);
        await Task.Delay(700);
        page.TogglePlayCommand.Execute(null);
        page.SelectFrameCommand.Execute(page.Frames[1]);
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "example.png"));
        var gif = new GifBitmapDecoder(new MemoryStream(page.ExportBytes("gif", 8)!), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var sheet = DecodePng157(page.ExportBytes("sheet", 4)!);
        Check(log, gif.Frames.Count == 4 && gif.Frames[0].PixelWidth == 128 && sheet.W == 256 && sheet.H == 64, $"its GIF (4 frames, 128 px) and sprite sheet ({sheet.W} × {sheet.H})");
        File.WriteAllBytes(Path.Combine(dir, "slime.gif"), page.ExportBytes("gif", 8)!);
        File.WriteAllBytes(Path.Combine(dir, "slime-sheet.png"), page.ExportBytes("sheet", 4)!);

        int stickies = Svc<DataStore>().Run(db => db.Stickies.Count());
        await page.ToBoardCommand.ExecuteAsync(null);
        var note = Svc<DataStore>().Run(db => db.Stickies.OrderByDescending(s => s.Id).Select(s => new { s.Kind, s.Caption, s.Image }).First());
        var pic = note.Image is { } img ? DecodePng157(img) : default;
        Check(log, Svc<DataStore>().Run(db => db.Stickies.Count()) == stickies + 1 && note.Kind == StickyKind.Image && note.Caption == "Bouncy slime" && pic.W == 256,
            $"Put on a board: a photo note, scaled up to stay crisp ({pic.W} × {pic.H})");
        var found = SearchService.Filter(await Svc<SearchService>().BuildIndexAsync(), "slime");
        Check(log, found.Any(r => r.Kind == "Sprite" && r.Page == "Pixels" && r.Title == "Bouncy slime"), "search finds the sprite by name");
    }

    private static async Task Delete157Async(MainWindowViewModel vm, StringBuilder log)
    {
        var page = await Studio157Async(vm);
        if (page.IsEditing) await page.CloseSpriteCommand.ExecuteAsync(null);
        var robot = page.Sprites.First(s => s.Id == _sprite157);
        Core.PrivacyState.ShowPrivate = false;
        await Svc<PrivacyService>().SetAsync(robot, true, quiet: true);
        // the shell reads the page again (a new page object): wait for its gallery to be read, not just for the robot to be missing
        await Until(() => vm.Shell!.GetPage<PixelStudioViewModel>("Pixels") is { HasSprites: true } p && !ReferenceEquals(p, page), 60);
        var fresh = vm.Shell!.GetPage<PixelStudioViewModel>("Pixels")!;
        var stored = Svc<DataStore>().Run(db => db.Sprites.IgnoreQueryFilters().Select(s => new { s.Id, s.IsPrivate }).ToList());
        Check(log, fresh.Sprites.All(s => s.Id != _sprite157) && fresh.Sprites.Count == 1,
            $"a private sprite (private items hidden) leaves the gallery (a new page {!ReferenceEquals(fresh, page)}, it shows {string.Join(",", fresh.Sprites.Select(s => s.Id))}; stored {string.Join(",", stored.Select(s => s.Id + (s.IsPrivate ? "p" : "")))}; current {vm.Shell.SelectedItem?.Key})");
        page = fresh;
        await Svc<PrivacyService>().SetAsync(new Sprite { Id = _sprite157 }, false, quiet: true);
        page = await Studio157Async(vm);
        await page.CloseSpriteCommand.ExecuteAsync(null);
        await page.OpenSpriteCommand.ExecuteAsync(null);
        await PageAsync<NotesViewModel>(vm, "Notes", null, 300);
        page = await Studio157Async(vm);
        var slime = page.Sprites.First(s => s.Name == "Bouncy slime");
        await page.DeleteSpriteCommand.ExecuteAsync(slime);
        Check(log, page.Sprites.All(s => s.Name != "Bouncy slime") && Svc<DataStore>().Run(db => db.Sprites.Count(s => s.Id == slime.Id)) == 0, "delete: gone");
        var toast = Svc<ToastService>().Toasts.LastOrDefault(t => t.Message == "Deleted Bouncy slime");
        toast?.ActCommand.Execute(null);
        await Until(() => page.Sprites.Any(s => s.Name == "Bouncy slime"), 40);
        var back = page.Sprites.FirstOrDefault(s => s.Name == "Bouncy slime");
        await page.OpenSpriteCommand.ExecuteAsync(back);
        Check(log, back != null && page.Doc is { Frames.Count: 4, Layers.Count: 2 }, "Undo: back, with its frames and layers");
    }
}
#endif
