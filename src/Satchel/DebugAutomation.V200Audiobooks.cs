#if DEBUG
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// 2.0.0 checks for Audiobooks (<c>--debug-v200-only Book</c>): sound files read without playing them — MP3 (ID3v2.3 and
/// 2.4: names in Latin-1, UTF-8 and UTF-16, a picture, CHAP chapters; the length from a Xing header or the bit rate, an
/// ID3v1 tag not counted), M4B (iTunes names and picture, Nero chapters), a QuickTime chapter track, WAV, FLAC, Ogg Opus;
/// broken and cut-short files (never an error); files in natural order, chapter names from file names, a book's name and
/// author from its tags or its folder ("Author - Title"); the chapter math; a book from a folder (its picture, a file with
/// chapters of its own) or one file; stored — added, read again (a new first file: your place stays in its file), its
/// folder gone, the place and speed saved as numbers, finished and started again, edited, found by search, deleted (the
/// files stay) and back; played — in Music's player, from the drive, at its own speed (never the music's), by chapters,
/// paused (the place saved), to its end (finished, and the music's speed back), a book whose drive isn't plugged in (no
/// skipping through it), made private while private items are hidden (it stops); the page — the shelf, adding (Windows'
/// pickers answered here), the same folder again, a book's chapters, playing a chapter, the speed box, pause, the edit,
/// finished and Undo, start again, delete and Undo, opened from search; the look. Made-up books (silent files: nothing is
/// heard, and the player's browser is muted besides); no file opens.
/// </summary>
internal static partial class DebugAutomation
{
    private static readonly string[] BookNames200 =
        ["The Salt Road", "Letters from the Lighthouse", "A Short History of Clocks", "Old Maps of the North", "Winter Orchard", "Short Stories by the Sea"];

    private static readonly (string Title, double Start)[] LighthouseChapters200 =
    [
        ("Prologue", 0), ("The First Letter", 1290), ("Fog over the Bay", 3605), ("The Keeper's Log", 5980), ("A Ship Without Lights", 8410),
        ("Winter Rations", 10720), ("The Second Letter", 13050), ("Storm Season", 15430), ("What the Tide Brought", 17880), ("The Last Lamp", 20310),
        ("Letters Home", 22790), ("Epilogue", 25600)
    ];

    private static readonly (string Title, double Start)[] ClockChapters200 =
    [
        ("The Water Clock", 0), ("Candles and Incense", 1500), ("Gears and Weights", 3300), ("The Pendulum", 5200), ("Sea Clocks", 7000),
        ("The Pocket Watch", 9100), ("Railway Time", 11000), ("Quartz", 12900)
    ];

    /// <summary>The made-up books of these checks (never the files: they're in the checks' own folder).</summary>
    private static async Task BooksClean200Async()
    {
        AudiobookService.PickCatcher = null;
        var m = Svc<MusicService>();
        if (m.IsBook) m.Stop();
        var store = Svc<DataStore>();
        foreach (var b in store.Run(db => db.Audiobooks.IgnoreQueryFilters().AsEnumerable()
                     .Where(b => BookNames200.Contains(b.Title) || b.Location.Contains("books200", StringComparison.OrdinalIgnoreCase)).ToList()))
            await store.DeleteForGoodAsync(b);
    }

    // ===== made-up sound files (no sound in them) =====

    private static byte[] BkCat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();
    private static byte[] BkB32(uint v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];
    private static byte[] BkB16(int v) => [(byte)(v >> 8), (byte)v];
    private static byte[] BkB64(ulong v) => BkCat(BkB32((uint)(v >> 32)), BkB32((uint)v));
    private static byte[] BkL32(uint v) => [(byte)v, (byte)(v >> 8), (byte)(v >> 16), (byte)(v >> 24)];
    private static byte[] BkL16(int v) => [(byte)v, (byte)(v >> 8)];
    private static byte[] BkL64(ulong v) => BkCat(BkL32((uint)v), BkL32((uint)(v >> 32)));
    private static byte[] BkA(string s) => Encoding.Latin1.GetBytes(s);
    private static byte[] BkU(string s) => Encoding.UTF8.GetBytes(s);
    private static byte[] BkZ(int n) => new byte[n];
    private static byte[] BkSize24(int n) => [(byte)(n >> 16), (byte)(n >> 8), (byte)n];
    private static byte[] BkSafe(int n) => [(byte)((n >> 21) & 0x7F), (byte)((n >> 14) & 0x7F), (byte)((n >> 7) & 0x7F), (byte)(n & 0x7F)];

    private static byte[] BkFrame(int version, string id, byte[] data) => BkCat(BkA(id), version == 4 ? BkSafe(data.Length) : BkB32((uint)data.Length), [0, 0], data);

    /// <summary>An ID3 text frame: 0 = Latin-1, 1 = UTF-16 with its byte order mark, 3 = UTF-8.</summary>
    private static byte[] BkText(int version, string id, string text, int encoding = 0) => BkFrame(version, id, BkCat([(byte)encoding], encoding switch
    {
        1 => BkCat([0xFF, 0xFE], Encoding.Unicode.GetBytes(text)),
        3 => BkU(text),
        _ => Encoding.Latin1.GetBytes(text)
    }));

    private static byte[] BkChap(string id, double start, double end, string title) =>
        BkFrame(3, "CHAP", BkCat(BkA(id), [0], BkB32((uint)Math.Round(start * 1000)), BkB32((uint)Math.Round(end * 1000)), BkB32(0xFFFFFFFF), BkB32(0xFFFFFFFF), BkText(3, "TIT2", title)));

    private static byte[] BkId3(int version, params byte[][] frames)
    {
        var body = BkCat(BkCat(frames), BkZ(64));
        return BkCat(BkA("ID3"), [(byte)version, 0, 0], BkSafe(body.Length), body);
    }

    /// <summary>An MP3: its tag, then one MPEG-1 layer III frame (128 kb/s, 44.1 kHz) whose Xing header says how many frames there are.</summary>
    private static byte[] BkMp3Xing(byte[] tag, uint frames)
    {
        var frame = new byte[417];
        frame[0] = 0xFF; frame[1] = 0xFB; frame[2] = 0x90; frame[3] = 0x00;
        BkA("Xing").CopyTo(frame, 36);
        BkB32(1).CopyTo(frame, 40);
        BkB32(frames).CopyTo(frame, 44);
        return BkCat(tag, frame, BkZ(417 * 3));
    }

    /// <summary>An MP3 at a steady 128 kb/s: its length is in its size (an ID3v1 tag at the end isn't).</summary>
    private static byte[] BkMp3Cbr(byte[] tag, int audioBytes, bool id3v1)
    {
        var audio = new byte[audioBytes];
        audio[0] = 0xFF; audio[1] = 0xFB; audio[2] = 0x90; audio[3] = 0x00;
        return BkCat(tag, audio, id3v1 ? BkCat(BkA("TAG"), BkZ(125)) : []);
    }

    private static byte[] BkBox(string type, params byte[][] content)
    {
        var body = BkCat(content);
        return BkCat(BkB32((uint)(8 + body.Length)), BkA(type), body);
    }

    private static byte[] BkFull(string type, byte version, params byte[][] content) => BkBox(type, BkCat([version, 0, 0, 0], BkCat(content)));

    private static byte[] BkItem(string name, string text) => BkBox(name, BkBox("data", BkB32(1), BkB32(0), BkU(text)));

    private static byte[] BkMvhd(uint scale, uint duration) => BkFull("mvhd", 0, BkB32(0), BkB32(0), BkB32(scale), BkB32(duration), BkZ(80));

    /// <summary>An M4B with no sound in it: its length, iTunes names and picture, and Nero chapters.</summary>
    private static byte[] BkM4b(double length, string title, string author, byte[]? cover, IEnumerable<(string Title, double Start)> chapters)
    {
        var list = chapters.ToList();
        var chpl = BkFull("chpl", 1, BkB32(0), [(byte)list.Count],
            BkCat(list.Select(c => { var t = BkU(c.Title); return BkCat(BkB64((ulong)Math.Round(c.Start * 10_000_000)), [(byte)t.Length], t); }).ToArray()));
        var items = new List<byte[]> { BkItem("©nam", title), BkItem("©alb", title), BkItem("©ART", author) };
        if (cover != null) items.Add(BkBox("covr", BkBox("data", BkB32(14), BkB32(0), cover)));
        var meta = BkFull("meta", 0, BkFull("hdlr", 0, BkB32(0), BkA("mdir"), BkA("appl"), BkZ(9)), BkBox("ilst", items.ToArray()));
        var moov = BkBox("moov", BkMvhd(1000, (uint)Math.Round(length * 1000)), BkBox("udta", chpl, meta));
        return BkCat(BkBox("ftyp", BkA("M4B "), BkB32(0), BkA("isomM4B ")), moov, BkBox("mdat", BkZ(64)));
    }

    /// <summary>An M4A whose chapters are a QuickTime text track (the sound track points at it): their names are samples in the file.</summary>
    private static byte[] BkQtChapters(double length, IReadOnlyList<(string Title, double Start)> chapters)
    {
        var samples = chapters.Select(c => { var t = BkU(c.Title); return BkCat(BkB16(t.Length), t); }).ToList();
        byte[] Build(uint offset)
        {
            uint ms = (uint)Math.Round(length * 1000);
            var sound = BkBox("trak", BkFull("tkhd", 0, BkB32(0), BkB32(0), BkB32(1), BkB32(0), BkB32(ms), BkZ(60)), BkBox("tref", BkBox("chap", BkB32(2))),
                BkBox("mdia", BkFull("mdhd", 0, BkB32(0), BkB32(0), BkB32(44100), BkB32((uint)(length * 44100)), BkZ(4)),
                    BkFull("hdlr", 0, BkB32(0), BkA("soun"), BkZ(13)),
                    BkBox("minf", BkBox("stbl", BkFull("stsz", 0, BkB32(0), BkB32(0))))));
            var stts = new List<byte[]> { BkB32((uint)chapters.Count) };
            for (int i = 0; i < chapters.Count; i++)
            {
                double end = i + 1 < chapters.Count ? chapters[i + 1].Start : length;
                stts.Add(BkCat(BkB32(1), BkB32((uint)Math.Round((end - chapters[i].Start) * 1000))));
            }
            var stsz = BkFull("stsz", 0, BkB32(0), BkB32((uint)samples.Count), BkCat(samples.Select(s => BkB32((uint)s.Length)).ToArray()));
            var text = BkBox("trak", BkFull("tkhd", 0, BkB32(0), BkB32(0), BkB32(2), BkB32(0), BkB32(ms), BkZ(60)),
                BkBox("mdia", BkFull("mdhd", 0, BkB32(0), BkB32(0), BkB32(1000), BkB32(ms), BkZ(4)),
                    BkFull("hdlr", 0, BkB32(0), BkA("text"), BkZ(13)),
                    BkBox("minf", BkBox("stbl", BkFull("stts", 0, stts.ToArray()), stsz,
                        BkFull("stsc", 0, BkB32(1), BkB32(1), BkB32((uint)samples.Count), BkB32(1)),
                        BkFull("stco", 0, BkB32(1), BkB32(offset))))));
            return BkCat(BkBox("ftyp", BkA("M4A "), BkB32(0), BkA("isomM4A ")), BkBox("moov", BkMvhd(1000, ms), sound, text));
        }
        var head = Build(0);
        return BkCat(Build((uint)(head.Length + 8)), BkBox("mdat", BkCat(samples.ToArray())));
    }

    /// <summary>A silent WAV (8 kHz, mono, 16-bit).</summary>
    private static byte[] BkWav(double seconds, int rate = 8000)
    {
        int data = (int)(seconds * rate) * 2;
        return BkCat(BkA("RIFF"), BkL32((uint)(36 + data)), BkA("WAVE"), BkA("fmt "), BkL32(16), BkL16(1), BkL16(1), BkL32((uint)rate), BkL32((uint)(rate * 2)),
            BkL16(2), BkL16(16), BkA("data"), BkL32((uint)data), new byte[data]);
    }

    private static byte[] BkFlac(int rate, long samples, string album, string artist)
    {
        ulong packed = ((ulong)rate << 44) | (1UL << 41) | (15UL << 36) | (ulong)samples;
        var info = BkCat(BkB16(4096), BkB16(4096), BkZ(3), BkZ(3), BkB64(packed), BkZ(16));
        var lines = new[] { "ALBUM=" + album, "ARTIST=" + artist, "TITLE=Part one" }.Select(BkU).ToList();
        var vendor = BkA("made up");
        var comments = BkCat(BkL32((uint)vendor.Length), vendor, BkL32((uint)lines.Count), BkCat(lines.Select(l => BkCat(BkL32((uint)l.Length), l)).ToArray()));
        return BkCat(BkA("fLaC"), [0x00], BkSize24(info.Length), info, [0x84], BkSize24(comments.Length), comments, BkZ(32));
    }

    private static byte[] BkOggPage(byte type, ulong granule, int seq, byte[] packet) =>
        BkCat(BkA("OggS"), [0, type], BkL64(granule), BkL32(77), BkL32((uint)seq), BkL32(0), [1], [(byte)packet.Length], packet);

    private static byte[] BkOpus(double seconds, string album, string artist)
    {
        var head = BkCat(BkA("OpusHead"), [1, 1], BkL16(312), BkL32(48000), BkL16(0), [0]);
        var vendor = BkA("made up");
        var lines = new[] { "ALBUM=" + album, "ARTIST=" + artist }.Select(BkU).ToList();
        var tags = BkCat(BkA("OpusTags"), BkL32((uint)vendor.Length), vendor, BkL32((uint)lines.Count), BkCat(lines.Select(l => BkCat(BkL32((uint)l.Length), l)).ToArray()));
        return BkCat(BkOggPage(2, 0, 0, head), BkOggPage(0, 0, 1, tags), BkOggPage(0, 48000, 2, BkZ(40)), BkOggPage(4, (ulong)(seconds * 48000 + 312), 3, BkZ(40)));
    }

    /// <summary>A made-up cover: a gradient, a circle, the title and the author.</summary>
    private static byte[] BkCover200(string title, string author, Color a, Color b)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(new LinearGradientBrush(a, b, 60), null, new Rect(0, 0, 400, 400));
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)), null, new Point(300, 100), 86, 86);
            var face = new Typeface(new FontFamily("Georgia"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            var t = new FormattedText(title, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 40, Brushes.White, 1.0) { MaxTextWidth = 340, MaxTextHeight = 170 };
            dc.DrawText(t, new Point(30, 160));
            var by = new FormattedText(author.ToUpperInvariant(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 16,
                new SolidColorBrush(Color.FromArgb(225, 255, 255, 255)), 1.0);
            dc.DrawText(by, new Point(32, 352));
        }
        var bmp = new RenderTargetBitmap(400, 400, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>A book's folder of silent WAVs in the checks' own folder (made again each time).</summary>
    private static string BkFolder200(string dir, string name, params (string File, double Seconds)[] files)
    {
        var folder = Path.Combine(dir, "books200", name);
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        foreach (var (file, seconds) in files) File.WriteAllBytes(Path.Combine(folder, file), BkWav(seconds));
        return folder;
    }

    private static string BkChaps(AudioFacts f) => string.Join(" · ", f.Chapters.Select(c => $"{c.Title} @{c.Start.ToString("0.###", CultureInfo.InvariantCulture)}"));

    private static Audiobook BkStored(int id) => Svc<DataStore>().Run(db => db.Audiobooks.IgnoreQueryFilters().First(b => b.Id == id));

    // ===== reading files =====

    private static void BookRead200(string dir, StringBuilder log)
    {
        AudioFacts R(byte[] b) => AudiobookFiles.Read(new MemoryStream(b));
        static bool Near(double a, double b, double tolerance = 0.05) => Math.Abs(a - b) <= tolerance;
        var png = BkCover200("A Short History of Clocks", "Ines Marlow", Color.FromRgb(46, 98, 128), Color.FromRgb(24, 40, 52));

        var mp3 = BkMp3Xing(BkId3(3, BkText(3, "TIT2", "A Short History of Clocks"), BkText(3, "TALB", "A Short History of Clocks"), BkText(3, "TPE1", "Ines Marlow"),
            BkFrame(3, "APIC", BkCat([0], BkA("image/png"), [0], [3], [0], png)),
            BkChap("ch0", 0, 40, "The Water Clock"), BkChap("ch1", 40, 85.5, "Gears and Weights"), BkChap("ch2", 85.5, 120, "The Pocket Watch")), 4594);
        var f = R(mp3);
        Check(log, Near(f.Length, 120.0) && f.Album == "A Short History of Clocks" && f.Artist == "Ines Marlow" && f.Cover?.Length == png.Length
                   && f.Chapters.Count == 3 && f.Chapters[1] == ("Gears and Weights", 40.0) && Near(f.Chapters[2].Start, 85.5, 0.001),
            $"MP3 (ID3v2.3): {f.Length:0.00} s from its Xing header, “{f.Album}” by {f.Artist}, a picture of {f.Cover?.Length ?? 0:#,0} bytes; {BkChaps(f)}");

        var v24 = BkMp3Cbr(BkId3(4, BkText(4, "TIT2", "Зимна градина", 3), BkText(4, "TALB", "Winter Orchard", 0), BkText(4, "TPE1", "Mira Lane", 1)), 160_000, id3v1: true);
        f = R(v24);
        Check(log, Near(f.Length, 10.0, 0.01) && f.Title == "Зимна градина" && f.Album == "Winter Orchard" && f.Artist == "Mira Lane" && f.Chapters.Count == 0,
            $"MP3 (ID3v2.4; UTF-8, Latin-1 and UTF-16 names): {f.Length:0.00} s from its bit rate (the ID3v1 tag not counted) — “{f.Title}”, “{f.Album}”, {f.Artist}");

        var m4b = BkM4b(27_660, "Letters from the Lighthouse", "Teodor Vale", png, LighthouseChapters200);
        f = R(m4b);
        Check(log, Near(f.Length, 27_660) && f.Title == "Letters from the Lighthouse" && f.Album == "Letters from the Lighthouse" && f.Artist == "Teodor Vale"
                   && f.Cover?.Length == png.Length && f.Chapters.Count == 12 && f.Chapters[11] == ("Epilogue", 25_600.0) && f.Chapters[2].Title == "Fog over the Bay",
            $"M4B: {f.Length:0} s, “{f.Album}” by {f.Artist}, its picture, {f.Chapters.Count} Nero chapters (the last: {f.Chapters.LastOrDefault().Title} @{f.Chapters.LastOrDefault().Start})");

        f = R(BkQtChapters(300, [("Morning", 0), ("Noon", 90), ("Night", 240)]));
        Check(log, Near(f.Length, 300) && f.Chapters.Select(c => c.Title).SequenceEqual(["Morning", "Noon", "Night"]) && f.Chapters.Select(c => c.Start).SequenceEqual([0.0, 90.0, 240.0]),
            $"M4A with a QuickTime chapter track: {f.Length:0} s; {BkChaps(f)}");

        f = R(BkWav(3));
        var flac = R(BkFlac(44100, 441_000, "Winter Orchard", "Mira Lane"));
        var opus = R(BkOpus(7, "Short Stories by the Sea", "Ada Rowe"));
        Check(log, Near(f.Length, 3) && Near(flac.Length, 10) && flac is { Album: "Winter Orchard", Artist: "Mira Lane", Title: "Part one" } && Near(opus.Length, 7)
                   && opus is { Album: "Short Stories by the Sea", Artist: "Ada Rowe" },
            $"WAV {f.Length:0.00} s; FLAC {flac.Length:0.00} s “{flac.Album}” by {flac.Artist}; Ogg Opus {opus.Length:0.00} s “{opus.Album}” by {opus.Artist}");

        var broken = new[] { BkA("not a sound file at all"), mp3[..60], m4b[..200], BkCat(BkA("ID3"), [3, 0, 0], BkSafe(1_000_000), BkZ(20)), BkWav(2)[..30], BkA("fLaC")[..3], [] };
        var read = broken.Select(b =>
        {
            try { return R(b).Length.ToString("0.##", CultureInfo.InvariantCulture); }
            catch (Exception ex) { return "threw " + ex.GetType().Name; }
        }).ToList();
        Check(log, read.All(r => r == "0"), $"what isn't a sound file, or is cut short: nothing, never an error ({string.Join(", ", read)})");

        var order = new[] { "Chapter 10.mp3", "Chapter 2.mp3", "chapter 1.mp3", "Chapter 9.mp3", "Chapter 02b.mp3" }.Order(AudiobookFiles.NaturalComparer.Instance).ToList();
        Check(log, order.SequenceEqual(["chapter 1.mp3", "Chapter 2.mp3", "Chapter 02b.mp3", "Chapter 9.mp3", "Chapter 10.mp3"]), $"files in natural order: {string.Join(", ", order)}");
        var names = new[] { "01 Arrival.mp3", "02 - The Harbour.mp3", "03. Night Crossing.mp3", "07.mp3", "Chapter 12.mp3", "1_Fog.mp3" }.Select(AudiobookFiles.ChapterName).ToList();
        Check(log, names.SequenceEqual(["Arrival", "The Harbour", "Night Crossing", "07", "Chapter 12", "Fog"]), $"chapter names from file names: {string.Join(" | ", names)}");
        var n1 = AudiobookFiles.Names(AudioFacts.None, "Mira Lane - The Salt Road");
        var n2 = AudiobookFiles.Names(AudioFacts.None, "The Salt Road");
        var n3 = AudiobookFiles.Names(new AudioFacts(0, "x", "Winter Orchard", "Mira Lane", [], null), "Someone - Something");
        Check(log, n1 == ("The Salt Road", "Mira Lane") && n2 == ("The Salt Road", "") && n3 == ("Winter Orchard", "Mira Lane"),
            $"a book's name and author: {n1} · {n2} · {n3}");

        var c = new BookContents
        {
            Parts = [new("a.mp3", 100), new("b.mp3", 200), new("c.mp3", 50)],
            Chapters = [new("One", 0, 0), new("Two", 0, 60), new("Three", 1, 0), new("Four", 2, 0)]
        };
        var back = BookContents.FromJson(c.ToJson());
        Check(log, c.Length == 350 && c.Elapsed(1, 30) == 130 && c.Elapsed(9, 10) == 310 && c.ChapterAt(0, 59.5) == 0 && c.ChapterAt(0, 59.9) == 1 && c.ChapterAt(1, 0) == 2
                   && c.ChapterAt(2, 49) == 3 && c.ChapterLength(1) == 40 && c.ChapterLength(2) == 200 && c.ChapterEnd(1) == 100 && new BookContents().ChapterAt(0, 5) == -1
                   && back.Parts.SequenceEqual(c.Parts) && back.Chapters.SequenceEqual(c.Chapters) && BookContents.FromJson("{broken").Parts.Count == 0,
            "the chapter math: where a place is in the book, its chapter, a chapter's length and end; kept as JSON");

        var folder = Path.Combine(dir, "books200", "read", "Ines Marlow - A Short History of Clocks");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        foreach (var name in new[] { "Chapter 1.mp3", "Chapter 2.mp3", "Chapter 10.mp3", "Chapter 9.mp3", "notes.txt" }) File.WriteAllBytes(Path.Combine(folder, name), [1]);
        File.WriteAllBytes(Path.Combine(folder, "cover.jpg"), png);
        var same = AudiobookFiles.ReadBook(folder, _ => new AudioFacts(600, "A Short History of Clocks", "", "", [], null));
        Check(log, same is { IsFile: false, Title: "A Short History of Clocks", Author: "Ines Marlow" }
                   && same.Contents.Parts.Select(p => p.File).SequenceEqual(["Chapter 1.mp3", "Chapter 2.mp3", "Chapter 9.mp3", "Chapter 10.mp3"])
                   && same.Contents.Chapters.Select(ch => ch.Title).SequenceEqual(["Chapter 1", "Chapter 2", "Chapter 9", "Chapter 10"]) && same.Contents.Length == 2400
                   && same.Cover?.Length == png.Length,
            $"a folder: its sound files in order, each a chapter named after its file (their tags all say the book's name), the folder's “Author - Title”, cover.jpg — {same?.Title} by {same?.Author}");
        var own = AudiobookFiles.ReadBook(folder, p => new AudioFacts(300, "Tale of " + Path.GetFileNameWithoutExtension(p), "A Short History of Clocks", "Ines Marlow", [], null));
        var inside = AudiobookFiles.ReadBook(folder, p => p.EndsWith("Chapter 2.mp3", StringComparison.Ordinal)
            ? new AudioFacts(900, "", "", "", [("Gears", 0), ("Weights", 300), ("Springs", 600)], null)
            : new AudioFacts(600, "", "", "", [], null));
        Check(log, own != null && own.Contents.Chapters[3].Title == "Tale of Chapter 10" && inside != null && inside.Contents.Chapters.Count == 6
                   && inside.Contents.Chapters[2] == new BookChapter("Weights", 1, 300) && inside.Contents.ChapterAt(1, 650) == 3 && inside.Contents.ChapterAt(2, 10) == 4,
            $"the files' own names when they differ; a file with chapters of its own: {string.Join(", ", inside?.Contents.Chapters.Select(ch => ch.Title) ?? [])}");
        var single = Path.Combine(dir, "books200", "read", "Winter Orchard.m4b");
        File.WriteAllBytes(single, [1]);
        var one = AudiobookFiles.ReadBook(single, _ => new AudioFacts(3600, "", "Winter Orchard", "Mira Lane", [("Frost", 0), ("Thaw", 1800)], null));
        var plain = AudiobookFiles.ReadBook(single, _ => AudioFacts.None);
        var empty = Directory.CreateDirectory(Path.Combine(dir, "books200", "read", "empty")).FullName;
        Check(log, one is { IsFile: true, Title: "Winter Orchard", Author: "Mira Lane" } && one.Contents.Parts.Single().File == "" && one.Contents.Chapters.Count == 2
                   && plain is { Title: "Winter Orchard" } && plain.Contents.Chapters.Single().Title == "Winter Orchard"
                   && AudiobookFiles.ReadBook(Path.Combine(folder, "notes.txt")) == null && AudiobookFiles.ReadBook(empty) == null
                   && AudiobookFiles.ReadBook(Path.Combine(dir, "books200", "nowhere")) == null,
            "one file: its chapters, or one named after it; not a sound file, an empty folder, a folder that isn't there: no book");
    }

    // ===== kept =====

    private static async Task BookStore200Async(string dir, StringBuilder log)
    {
        var books = Svc<AudiobookService>();
        await BooksClean200Async();
        var folder = BkFolder200(dir, Path.Combine("store", "Mira Lane - The Salt Road"), ("01 Arrival.wav", 2), ("02 The Harbour.wav", 3), ("03 Night Crossing.wav", 4));
        File.WriteAllBytes(Path.Combine(folder, "cover.png"), BkCover200("The Salt Road", "Mira Lane", Color.FromRgb(196, 120, 62), Color.FromRgb(92, 52, 40)));
        int changed = 0;
        void OnChanged() => changed++;
        books.Changed += OnChanged;
        try
        {
            var book = await books.AddAsync(folder);
            Check(log, book is { Title: "The Salt Road", Author: "Mira Lane", Length: 9 } && book.Contents.Parts.Count == 3
                       && book.Contents.Chapters.Select(x => x.Title).SequenceEqual(["Arrival", "The Harbour", "Night Crossing"]) && book.Cover is { Length: > 0 }
                       && book.Location == SoftwareService.Shorten(folder) && AudiobookService.FullPath(book) == folder && changed == 1,
                $"a folder added: “{book?.Title}” by {book?.Author}, {book?.Length} s in {book?.Contents.Parts.Count} files; kept as {book?.Location}");
            if (book == null) return;
            var stored = BkStored(book.Id);
            Check(log, stored.ContentsJson == book.ContentsJson && stored.Part == 0 && !stored.IsStarted && !stored.IsFinished && AudiobookService.IsHere(stored)
                       && AudiobookService.PartPath(stored, 1) == Path.Combine(folder, "02 The Harbour.wav") && AudiobookService.PartPath(stored, 3) == "" && stored.Speed == 1,
                "stored: its files and chapters, not started, here");

            var single = Path.Combine(dir, "books200", "store", "Short Stories by the Sea.wav");
            File.WriteAllBytes(single, BkWav(5));
            var one = await books.AddAsync(single);
            Check(log, one is { Title: "Short Stories by the Sea", Author: "" } && one.Contents.Parts.Single().File == "" && AudiobookService.PartPath(one, 0) == single
                       && one.Contents.Chapters.Single().Title == "Short Stories by the Sea" && one.SortOrder > book.SortOrder,
                $"one file added: “{one?.Title}”, one chapter, after the first");
            var empty = Directory.CreateDirectory(Path.Combine(dir, "books200", "store", "empty")).FullName;
            Check(log, await books.AddAsync(empty) == null && await books.AddAsync(Path.Combine(dir, "books200", "store", "nowhere")) == null,
                "a folder without sound files, or one that isn't there: no book");

            book.Part = 1;
            book.Position = 1.5;
            book.LastPlayedAt = DateTime.Now;
            await books.SavePlaceAsync(book);
            File.WriteAllBytes(Path.Combine(folder, "00 Prologue.wav"), BkWav(1));
            bool again = await books.LookAgainAsync(book);
            Check(log, again && book.Contents.Parts.Count == 4 && book is { Part: 2, Position: 1.5, Length: 10 } && book.Contents.Chapters[0].Title == "Prologue"
                       && BkStored(book.Id) is { Part: 2, Position: 1.5 },
                $"read again with a new first file: {book.Contents.Parts.Count} files; your place stays in “The Harbour” (now file {book.Part + 1}) at {book.Position} s");
            var moved = folder + " (moved)";
            Directory.Move(folder, moved);
            bool gone = !AudiobookService.IsHere(book) && !await books.LookAgainAsync(book) && book.Contents.Parts.Count == 4;
            Directory.Move(moved, folder);
            Check(log, gone && AudiobookService.IsHere(book), "its folder gone (the drive unplugged): not here, “read again” says so, its chapters kept");

            book.Speed = 1.75;
            await books.SaveSpeedAsync(book);
            Check(log, BkStored(book.Id).Speed == 1.75, "its own speed is kept with it");
            await books.SetFinishedAsync(book, true, fromStart: true);
            var fin = BkStored(book.Id);
            await books.StartAgainAsync(book);
            var anew = BkStored(book.Id);
            Check(log, fin is { IsFinished: true, Part: 0, Position: 0 } && fin.FinishedAt?.Date == DateTime.Today && anew is { IsFinished: false, IsStarted: false } && !book.IsStarted,
                "finished (on today's date, the place back at the start); started again: not started");

            book.Author = "Mira Lane and Teodor Vale";
            await books.SaveAsync(book);
            var index = await Svc<SearchService>().BuildIndexAsync();
            var hit = SearchService.Filter(index, "salt road").FirstOrDefault(r => r.Kind == "Audiobook");
            var byAuthor = SearchService.Filter(index, "teodor vale").FirstOrDefault(r => r.Kind == "Audiobook");
            Check(log, BkStored(book.Id).Author == "Mira Lane and Teodor Vale" && hit is { Page: "Music", Title: "The Salt Road" } && hit.Parameter as string == "book:" + book.Id
                       && hit.Subtitle == "Mira Lane and Teodor Vale · Audiobooks" && byAuthor?.Parameter as string == "book:" + book.Id,
                $"edited, and found by search — by its name and its author: {hit?.Title} — {hit?.Subtitle}");

            var entry = await books.DeleteAsync(book);
            bool deleted = entry != null && !Svc<DataStore>().Run(db => db.Audiobooks.IgnoreQueryFilters().Any(b => b.Id == book.Id))
                           && File.Exists(Path.Combine(folder, "01 Arrival.wav"));
            if (entry is int e) await books.RestoreAsync(e);
            var restored = Svc<DataStore>().Run(db => db.Audiobooks.FirstOrDefault(b => b.Id == book.Id));
            Check(log, deleted && restored is { Title: "The Salt Road", Speed: 1.75 } && restored.Contents.Parts.Count == 4,
                "deleted (into Recently deleted; its files stay on the drive), and brought back as it was");
        }
        finally { books.Changed -= OnChanged; }
    }

    // ===== played =====

    private static async Task BookPlay200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var m = Svc<MusicService>();
        var books = Svc<AudiobookService>();
        var store = Svc<DataStore>();
        var toasts = Svc<ToastService>();
        var settings = Svc<SettingsService>().Current;
        var host = MainWindow.MusicHost;
        double musicSpeed = settings.MusicSpeed;
        bool showPrivate = settings.ShowPrivate;
        bool Toast(string text) => toasts.Toasts.Any(t => t.Message == text);
        try
        {
            await SplitReset200(vm);
            await BooksClean200Async();
            m.Stop();
            var core = await Muted1515Async();
            Check(log, core?.IsMuted == true && host != null, "the player's browser is muted (and the books' files are silent)");
            // never anything that could be heard
            if (core?.IsMuted != true || host == null) return;
            toasts.Toasts.Clear();
            var folder = BkFolder200(dir, Path.Combine("play", "Mira Lane - The Salt Road"), ("01 Arrival.wav", 30), ("02 The Harbour.wav", 30), ("03 Night Crossing.wav", 20));
            var book = await books.AddAsync(folder);
            if (book == null) { Check(log, false, "the book wasn't added"); return; }
            book.Speed = 1.5;
            await books.SaveSpeedAsync(book);

            bool started = m.PlayBook(book, 0, 0);
            await Until(() => m.IsPlaying && m.Position > 0.4, 120);
            var rate = await host.EvalAsync("v.playbackRate");
            Check(log, started && m.IsBook && m.PlayingBook == book && m.Queue.Count == 3 && m.Current is { IsBookPart: true, BookPart: 0 } && m.SourceName == "The Salt Road"
                       && m.Title == "Arrival" && m.Artist == "The Salt Road" && m.Position > 0.4 && rate == "1.5" && Math.Abs(m.Speed - 1.5) < 0.001
                       && settings.MusicSpeed == musicSpeed && m.SpeedChoices.Max() == 3 && m.SleepMenu.Any(c => c.Label == "At the end of this chapter"),
                $"it plays from the drive at its own speed (×{rate}; the music's stays ×{settings.MusicSpeed}): “{m.Title}” — {m.Artist}, {m.Position:0.0} s");

            m.SetSpeedCommand.Execute(2.5);
            await Task.Delay(700);
            Check(log, await host.EvalAsync("v.playbackRate") == "2.5" && book.Speed == 2.5 && BkStored(book.Id).Speed == 2.5 && settings.MusicSpeed == musicSpeed && m.SpeedText == "2.5×",
                "its speed changed while it plays (to 2.5×, more than music goes): kept with the book, not the music");

            m.NextCommand.Execute(null);
            await Until(() => m.Current?.BookPart == 1 && m.IsPlaying && m.Position > 0.3, 100);
            Check(log, m.Current?.BookPart == 1 && m.BookChapter == 1 && m.Title == "The Harbour" && await host.EvalAsync("v.playbackRate") == "2.5",
                $"Next: the next chapter (its file), still at the book's speed — “{m.Title}”");
            await Until(() => m.Position > 5, 60);
            m.PreviousCommand.Execute(null);
            await Task.Delay(500);
            Check(log, m.Current?.BookPart == 1 && m.Position < 4, $"Previous a few seconds in: the chapter's start ({m.Position:0.0} s)");
            m.PreviousCommand.Execute(null);
            await Until(() => m.Current?.BookPart == 0, 60);
            Check(log, m.Current?.BookPart == 0 && m.BookChapter == 0, "Previous right at its start: the chapter before");

            m.PlayChapter(book, 1);
            await Until(() => m.Current?.BookPart == 1 && m.Position > 1, 80);
            m.PlayPause();
            await Until(() => !m.IsPlaying, 40);
            await Task.Delay(600);
            var saved = BkStored(book.Id);
            Check(log, saved.Part == 1 && saved.Position > 0.8 && saved.LastPlayedAt != null && Math.Abs(saved.Position - m.Position) < 0.6,
                $"paused: your place is saved — file {saved.Part + 1} at {saved.Position:0.0} s");

            // another book whose file has the same name (most books number their files): its own file plays, not the first one
            var other = BkFolder200(dir, Path.Combine("play", "Ada Rowe - Short Stories by the Sea"), ("01 Arrival.wav", 12));
            var stories = await books.AddAsync(other);
            if (stories != null)
            {
                m.PlayBook(stories, 0, 0);
                await Until(() => m.IsPlaying && m.Position > 0.3 && m.Duration > 1, 100);
                Check(log, m.PlayingBook == stories && Math.Abs(m.Duration - 12) < 0.6 && m.Title == "Arrival",
                    $"another book with a file of the same name: its own file plays ({m.Duration:0.0} s, not the other's 30 s)");
                m.PlayBook(book, 1, 0);
                await Until(() => m.IsPlaying && m.Current?.BookPart == 1 && m.Position > 0.3, 100);
            }

            // to its end: finished, and the music's speed back
            m.PlayChapter(book, 2);
            await Until(() => m.Current?.BookPart == 2 && m.IsPlaying && m.Duration > 15, 80);
            m.Seek(m.Duration - 1.2);
            await Until(() => !m.IsBook, 100);
            await Task.Delay(500);
            var done = BkStored(book.Id);
            Check(log, !m.IsBook && m.Current == null && done is { IsFinished: true, Part: 0, Position: 0 } && Toast("You've finished “The Salt Road”")
                       && Math.Abs(m.Speed - musicSpeed) < 0.001 && settings.MusicSpeed == musicSpeed && await host.EvalAsync("v.playbackRate") is var r && r != "2.5",
                $"the last file ended: the book is finished (its place back at the start), the music's speed is back (×{m.Speed})");

            // the drive isn't plugged in: said, and no skipping through the book
            var gone = new Audiobook
            {
                Title = "Old Maps of the North", Author = "Ada Rowe", Location = Path.Combine(dir, "books200", "gone", "Old Maps of the North"),
                ContentsJson = new BookContents { Parts = [new("01.mp3", 600), new("02.mp3", 600)], Chapters = [new("North", 0, 0), new("Further North", 1, 0)] }.ToJson(),
                Length = 1200, Part = 1, Position = 42
            };
            await store.AddAsync(gone);
            toasts.Toasts.Clear();
            m.PlayBook(gone, gone.Part, gone.Position);
            await Until(() => toasts.Toasts.Any(t => t.Message.Contains("isn't on this computer", StringComparison.Ordinal) || t.Message.Contains("can't be played here", StringComparison.Ordinal)), 60);
            await Task.Delay(400);
            Check(log, Toast("“Old Maps of the North” can't be played here — its files aren't on this computer. Is the drive plugged in?") && m.Current?.BookPart == 1 && !m.IsPlaying
                       && BkStored(gone.Id) is { Part: 1, Position: 42 },
                $"its drive not plugged in: said, nothing skipped, its place kept ({string.Join(" | ", toasts.Toasts.Select(t => t.Message))})");
            m.Stop();

            // made private while private items are hidden: it stops
            settings.ShowPrivate = false;
            await books.StartAgainAsync(book);
            m.PlayBook(book, 0, 0);
            await Until(() => m.IsPlaying, 60);
            book.IsPrivate = true;
            await books.SaveAsync(book);
            await m.DropHiddenAsync();
            Check(log, !m.IsBook && m.Current == null, "made private while private items are hidden: the player lets it go");
        }
        finally
        {
            m.Stop();
            settings.MusicSpeed = musicSpeed;
            settings.ShowPrivate = showPrivate;
        }
    }

    // ===== the page =====

    private static async Task BookPage200Async(MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var m = Svc<MusicService>();
        var toasts = Svc<ToastService>();
        var settings = Svc<SettingsService>().Current;
        double musicSpeed = settings.MusicSpeed;
        var lastView = settings.MusicLastView;
        bool Toast(string text) => toasts.Toasts.Any(t => t.Message == text);
        void Undo(Func<string, bool> which) => toasts.Toasts.LastOrDefault(t => which(t.Message))?.ActCommand.Execute(null);
        try
        {
            await SplitReset200(vm);
            await BooksClean200Async();
            m.Stop();
            var core = await Muted1515Async();
            if (core?.IsMuted != true) { Check(log, false, "the player's browser couldn't be muted: nothing played"); return; }
            toasts.Toasts.Clear();
            var salt = BkFolder200(dir, Path.Combine("page", "Mira Lane - The Salt Road"), ("01 Arrival.wav", 30), ("02 The Harbour.wav", 30), ("03 Night Crossing.wav", 20));
            File.WriteAllBytes(Path.Combine(salt, "cover.png"), BkCover200("The Salt Road", "Mira Lane", Color.FromRgb(196, 120, 62), Color.FromRgb(92, 52, 40)));
            var lighthouse = Path.Combine(dir, "books200", "page", "Letters from the Lighthouse.m4b");
            File.WriteAllBytes(lighthouse, BkM4b(27_660, "Letters from the Lighthouse", "Teodor Vale",
                BkCover200("Letters from the Lighthouse", "Teodor Vale", Color.FromRgb(40, 84, 110), Color.FromRgb(14, 30, 44)), LighthouseChapters200));

            var page = await PageAsync<MusicViewModel>(vm, "Music", "books");
            var shelf = page.Books;
            await Until(() => page.IsBooks && shelf.IsEmpty, 60);
            Check(log, page.IsBooks && shelf.IsEmpty && shelf.IsShelf && page.HeaderTitle == "Audiobooks" && settings.MusicLastView == "books" && page.BooksCountText == null,
                "Music → Audiobooks: no books yet");
            BookCard Card(string title) => shelf.All.First(c => c.Title == title);

            AudiobookService.PickCatcher = folder => folder ? salt : lighthouse;
            await shelf.AddFolderCommand.ExecuteAsync(null);
            await shelf.AddFileCommand.ExecuteAsync(null);
            await Until(() => shelf.Count == 2, 50);
            Check(log, shelf.Count == 2 && shelf.NotStarted.Select(c => c.Title).SequenceEqual(["The Salt Road", "Letters from the Lighthouse"]) && !shelf.HasListening
                       && page.BooksCountText == "2" && Toast($"Added “The Salt Road” — 3 chapters, {MusicService.LengthText(80)}")
                       && Toast($"Added “Letters from the Lighthouse” — 12 chapters, {MusicService.LengthText(27_660)}")
                       && Card("Letters from the Lighthouse") is { Author: "Teodor Vale", HasCover: true, ChapterText: "12 chapters" } lh && lh.ProgressText == MusicService.LengthText(27_660),
                $"a folder and a file added through Windows' pickers (answered here): {string.Join(", ", shelf.NotStarted.Select(c => c.Title + " — " + c.ProgressText))}");
            await shelf.AddFolderCommand.ExecuteAsync(null);
            Check(log, shelf.Count == 2 && Toast("“The Salt Road” is already here") && shelf.Open?.Title == "The Salt Road", "the same folder again: it's already there (and opened)");
            shelf.BackCommand.Execute(null);
            AudiobookService.PickCatcher = _ => null;
            await shelf.AddFolderCommand.ExecuteAsync(null);
            Check(log, shelf.Count == 2 && shelf.IsShelf, "nothing picked: nothing added");

            shelf.OpenBookCommand.Execute(Card("The Salt Road"));
            Check(log, shelf.IsBookOpen && shelf.Chapters.Count == 3 && shelf.Chapters[1] is { Title: "The Harbour", Number: "2" } && shelf.Chapters[1].StartText == YouTube.FormatTime(30)
                       && shelf.Chapters[2].LengthText == MusicService.LengthText(20) && !shelf.Chapters.Any(c => c.IsCurrent) && Card("The Salt Road").PlayText == "Start listening"
                       && page.ReloadParameter as string == "book:" + Card("The Salt Road").Book.Id,
                $"a book open: its chapters — {string.Join(", ", shelf.Chapters.Select(c => $"{c.Number}. {c.Title} ({c.StartText}, {c.LengthText})"))}");

            await shelf.PlayChapterCommand.ExecuteAsync(shelf.Chapters[1]);
            await Until(() => m.IsBook && m.IsPlaying && m.Position > 0.3, 120);
            await Task.Delay(1200);
            var playing = Card("The Salt Road");
            Check(log, m.PlayingBook == playing.Book && m.Current?.BookPart == 1 && m.BookChapter == 1 && shelf.Chapters[1].IsCurrent && shelf.Chapters[0].IsDone && !shelf.Chapters[2].IsDone
                       && playing is { IsPlaying: true, IsLoaded: true, PlayText: "Pause" } && shelf.Listening.Contains(playing) && playing.ChapterText == "Chapter 2 of 3",
                $"a chapter played: the player plays the book there, the chapter is marked — {playing.ChapterText}, {playing.ProgressText}");

            shelf.OpenSpeed = 1.25;
            await Task.Delay(600);
            Check(log, Math.Abs(m.Speed - 1.25) < 0.001 && BkStored(playing.Book.Id).Speed == 1.25 && settings.MusicSpeed == musicSpeed && playing.SpeedText == "1.25×",
                "the speed box: this book at 1.25× (the music keeps its own)");

            await shelf.PlayCommand.ExecuteAsync(playing);
            await Until(() => !m.IsPlaying, 40);
            await Task.Delay(500);
            var kept = BkStored(playing.Book.Id);
            Check(log, kept.Part == 1 && kept.Position > 0.2 && kept.LastPlayedAt != null && playing.ProgressText.EndsWith(" left", StringComparison.Ordinal) && playing.PlayText == "Continue",
                $"paused from the page: the place kept — {playing.ProgressText}");

            var editing = shelf.EditCommand.ExecuteAsync(playing);
            var ed = await Dialog1411<AudiobookDialogViewModel>();
            Check(log, ed is { Title: "The Salt Road", Author: "Mira Lane", IsPrivate: false } && ed.Where == salt && ed.Facts.StartsWith("3 files · 3 chapters", StringComparison.Ordinal),
                $"the book's dialog: {ed?.Facts}; {ed?.Where}");
            if (ed != null)
            {
                ed.Title = "  ";
                bool blank = ed.SaveCommand.CanExecute(null);
                ed.Title = "The Salt Road";
                ed.Author = "Mira Lane (read by Ivo)";
                Check(log, !blank, "a book needs a name");
                ed.SaveCommand.Execute(null);
            }
            await editing;
            await Until(() => Card("The Salt Road").Author == "Mira Lane (read by Ivo)", 40);
            Check(log, BkStored(playing.Book.Id).Author == "Mira Lane (read by Ivo)" && Card("The Salt Road").Author == "Mira Lane (read by Ivo)" && m.PlayingBook?.Author == "Mira Lane (read by Ivo)",
                "edited: its author (the player's book too)");

            await shelf.MarkFinishedCommand.ExecuteAsync(Card("The Salt Road"));
            await Until(() => shelf.Finished.Count == 1, 40);
            Check(log, !m.IsBook && shelf.Finished.Single().Title == "The Salt Road" && Card("The Salt Road").ProgressText.StartsWith("Finished", StringComparison.Ordinal)
                       && Toast("“The Salt Road” is finished") && Card("The Salt Road").PlayText == "Listen again",
                $"marked finished: the player lets it go; in Finished — {Card("The Salt Road").ProgressText}");
            Undo(t => t.EndsWith("is finished", StringComparison.Ordinal));
            await Until(() => shelf.Finished.Count == 0, 40);
            await Task.Delay(300);
            var back = BkStored(Card("The Salt Road").Book.Id);
            Check(log, shelf.Listening.Any(c => c.Title == "The Salt Road") && back is { Part: 1, IsFinished: false } && back.Position > 0.2,
                $"Undo: listening again, at file {back.Part + 1}, {back.Position:0.0} s");

            await shelf.StartAgainCommand.ExecuteAsync(Card("The Salt Road"));
            await Until(() => shelf.NotStarted.Count == 2, 40);
            Check(log, shelf.NotStarted.Any(c => c.Title == "The Salt Road") && BkStored(Card("The Salt Road").Book.Id) is { IsStarted: false }, "start again: not started");

            int lighthouseId = Card("Letters from the Lighthouse").Book.Id;
            shelf.OpenBookCommand.Execute(Card("Letters from the Lighthouse"));
            await shelf.DeleteCommand.ExecuteAsync(null);
            await Until(() => shelf.Count == 1, 40);
            Check(log, shelf.Count == 1 && shelf.IsShelf && Toast("“Letters from the Lighthouse” deleted — its files are still on the drive") && File.Exists(lighthouse) && page.BooksCountText == "1",
                "the open book deleted: back to the shelf, its file still on the drive");
            Undo(t => t.Contains("deleted", StringComparison.Ordinal));
            await Until(() => shelf.Count == 2, 40);
            Check(log, shelf.Count == 2 && shelf.All.Any(c => c.Book.Id == lighthouseId), "Undo: it's back");

            // opened from search (or Recently deleted's "open"): Music, the book open
            await PageAsync<DashboardViewModel>(vm, "Dashboard");
            page = await PageAsync<MusicViewModel>(vm, "Music", "book:" + lighthouseId);
            await Until(() => page.Books.Open?.Book.Id == lighthouseId, 50);
            Check(log, page.IsBooks && page.Books.Open?.Title == "Letters from the Lighthouse" && page.Books.Chapters.Count == 12 && page.Books.Chapters[11].Title == "Epilogue",
                "opened from search: Music, at that book");
            page.OpenAllCommand.Execute(null);
            Check(log, !page.IsBooks && settings.MusicLastView == "all", "and back to the songs");
            await PageAsync<MusicViewModel>(vm, "Music", "books");
            Check(log, page.IsBooks && page.Books.IsShelf, "and to the shelf");
        }
        finally
        {
            AudiobookService.PickCatcher = null;
            m.Stop();
            settings.MusicSpeed = musicSpeed;
            settings.MusicLastView = lastView;
        }
    }

    // ===== the look =====

    private static async Task BookLook200Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var m = Svc<MusicService>();
        var store = Svc<DataStore>();
        var books = Svc<AudiobookService>();
        var settings = Svc<SettingsService>().Current;
        var dialogs = Svc<DialogService>();
        var theme = settings.Theme;
        var lastView = settings.MusicLastView;
        try
        {
            await SplitReset200(vm);
            await BooksClean200Async();
            m.Stop();
            var core = await Muted1515Async();
            if (core?.IsMuted != true) { Check(log, false, "the player's browser couldn't be muted: nothing played"); return; }
            Svc<ToastService>().Toasts.Clear();

            var page = await PageAsync<MusicViewModel>(vm, "Music", "books");
            await Until(() => page.Books.IsEmpty, 50);
            await Task.Delay(800);
            Capture(window, Path.Combine(dir, "audiobooks-empty.png"));

            var salt = BkFolder200(dir, Path.Combine("look", "Mira Lane - The Salt Road"), ("01 Arrival.wav", 60), ("02 The Harbour.wav", 60), ("03 Night Crossing.wav", 40),
                ("04 The Dry Valley.wav", 45), ("05 Home by the Coast.wav", 50));
            File.WriteAllBytes(Path.Combine(salt, "cover.png"), BkCover200("The Salt Road", "Mira Lane", Color.FromRgb(196, 120, 62), Color.FromRgb(92, 52, 40)));
            var lighthouse = Path.Combine(dir, "books200", "look", "Letters from the Lighthouse.m4b");
            File.WriteAllBytes(lighthouse, BkM4b(27_660, "Letters from the Lighthouse", "Teodor Vale",
                BkCover200("Letters from the Lighthouse", "Teodor Vale", Color.FromRgb(40, 84, 110), Color.FromRgb(14, 30, 44)), LighthouseChapters200));
            var clocks = Path.Combine(dir, "books200", "look", "A Short History of Clocks.mp3");
            var clockCover = BkCover200("A Short History of Clocks", "Ines Marlow", Color.FromRgb(72, 112, 80), Color.FromRgb(28, 46, 34));
            File.WriteAllBytes(clocks, BkMp3Xing(BkId3(3, [BkText(3, "TALB", "A Short History of Clocks"), BkText(3, "TPE1", "Ines Marlow"),
                BkFrame(3, "APIC", BkCat([0], BkA("image/png"), [0], [3], [0], clockCover)),
                .. ClockChapters200.Select((c, i) => BkChap("ch" + i, c.Start, i + 1 < ClockChapters200.Length ? ClockChapters200[i + 1].Start : 14_400, c.Title))]), 551_250));
            var orchard = BkFolder200(dir, Path.Combine("look", "Mira Lane - Winter Orchard"), ("01 Frost.wav", 5), ("02 Thaw.wav", 5));

            var a = await books.AddAsync(clocks);
            var b = await books.AddAsync(lighthouse);
            var c = await books.AddAsync(orchard);
            var d = await books.AddAsync(salt);
            if (a == null || b == null || c == null || d == null) { Check(log, false, "the look's books weren't added"); return; }
            b.Part = 0;
            b.Position = 11_400;
            b.LastPlayedAt = DateTime.Now.AddDays(-1);
            await books.SavePlaceAsync(b);
            b.Speed = 1.25;
            await books.SaveSpeedAsync(b);
            await books.SetFinishedAsync(c, true);
            c.FinishedAt = DateTime.Today.AddDays(-12);
            await store.RunAsync(db => db.Audiobooks.Where(x => x.Id == c.Id).ExecuteUpdate(s => s.SetProperty(x => x.FinishedAt, c.FinishedAt)));
            await store.AddAsync(new Audiobook
            {
                Title = "Old Maps of the North", Author = "Ada Rowe", Location = Path.Combine(dir, "books200", "gone", "Old Maps of the North"),
                ContentsJson = new BookContents { Parts = [new("01.mp3", 9000), new("02.mp3", 9000)], Chapters = [new("North", 0, 0), new("Further North", 1, 0)] }.ToJson(),
                Length = 18_000, Part = 0, Position = 3000, LastPlayedAt = DateTime.Now.AddDays(-9), SortOrder = 99
            });
            await page.Books.LoadAsync();

            page.Books.OpenBookCommand.Execute(page.Books.All.First(x => x.Book.Id == d.Id));
            await page.Books.PlayChapterCommand.ExecuteAsync(page.Books.Chapters[1]);
            await Until(() => m.IsBook && m.IsPlaying && m.Position > 0.5, 120);
            m.Seek(23);
            await Task.Delay(900);
            m.PlayPause();
            await Until(() => !m.IsPlaying, 40);
            page.Books.BackCommand.Execute(null);
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "audiobooks-shelf.png"));
            Check(log, page.Books.Count == 5 && page.Books.Listening.Count == 3 && page.Books.NotStarted.Count == 1 && page.Books.Finished.Count == 1
                       && page.Books.All.Count(x => !x.IsHere) == 1 && page.BooksCountText == "5",
                $"the shelf: {string.Join(" | ", page.Books.All.Select(x => $"{x.Title}: {x.ProgressText}{(x.IsHere ? "" : " (not here)")}"))}");

            page.Books.OpenBookCommand.Execute(page.Books.All.First(x => x.Book.Id == d.Id));
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "audiobooks-playing.png"));
            Check(log, page.Books.Chapters.Count(x => x.IsCurrent) == 1 && page.Books.Chapters[1].IsCurrent && m.IsBook && Math.Abs(m.Duration - 60) < 1
                       && page.Books.Chapters[1].LengthText == MusicService.LengthText(60),
                $"a book in the player, its chapter marked; its own file (another book's has the same name): {m.Duration:0.0} s");

            page.Books.OpenBookCommand.Execute(page.Books.All.First(x => x.Book.Id == b.Id));
            await Task.Delay(900);
            Capture(window, Path.Combine(dir, "audiobooks-book.png"));
            Check(log, page.Books.Chapters.Count == 12 && page.Books.Chapters[5].IsCurrent && page.Books.Chapters.Count(x => x.IsDone) == 5 && Math.Abs(page.Books.OpenSpeed - 1.25) < 0.001,
                $"a long book open: {page.Books.Open?.ChapterText}, {page.Books.Open?.ProgressText}");

            var editing = page.Books.EditCommand.ExecuteAsync(page.Books.Open);
            var ed = await Dialog1411<AudiobookDialogViewModel>();
            await Task.Delay(700);
            Capture(window, Path.Combine(dir, "audiobook-dialog.png"));
            ed?.Cancel();
            await editing;
            Check(log, ed != null, "the book's dialog");

            page.Books.BackCommand.Execute(null);
            settings.Theme = "graphite";
            await Task.Delay(1100);
            Capture(window, Path.Combine(dir, "audiobooks-dark.png"));
            settings.Theme = theme;
            Check(log, page.Books.IsShelf, "the shelf in the dark");
        }
        finally
        {
            settings.Theme = theme;
            foreach (var open in dialogs.Dialogs.ToList()) open.Cancel();
            m.Stop();
            settings.MusicLastView = lastView;
        }
    }
}
#endif
