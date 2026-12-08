using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Satchel.Services;

/// <summary>What a sound file says about itself: how long it is, its names, its chapters (name and start) and its picture.</summary>
public sealed record AudioFacts(double Length, string Title, string Album, string Artist, IReadOnlyList<(string Title, double Start)> Chapters, byte[]? Cover)
{
    public static readonly AudioFacts None = new(0, "", "", "", [], null);
}

/// <summary>
/// 2.0.0 (Audiobooks): reads sound files without playing them — MP3 (ID3 names, chapters and picture; the length from
/// the Xing/VBRI header or the bit rate), M4A/M4B (iTunes names and picture; Nero or QuickTime chapters; the length from
/// the movie header), FLAC, Ogg (Vorbis, Opus) and WAV. Anything it can't read gives what it could (a length of 0 is
/// learned when the file plays).
/// </summary>
public static class AudiobookFiles
{
    /// <summary>The kinds of sound files a book can be made of (what Satchel's player plays).</summary>
    public static readonly string[] Extensions = [".mp3", ".m4a", ".m4b", ".aac", ".ogg", ".oga", ".opus", ".flac", ".wav"];

    public static bool IsAudio(string path) => Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    private static readonly string[] CoverNames = ["cover", "folder", "front", "albumart", "album art", "albumartlarge"];
    private static readonly string[] PictureExtensions = [".jpg", ".jpeg", ".png"];

    public static AudioFacts Read(string path)
    {
        try
        {
            using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024);
            return Read(s);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return AudioFacts.None;
        }
    }

    /// <summary>Reads a sound file from a stream that can seek. Never throws for a broken file: it gives what it could read.</summary>
    public static AudioFacts Read(Stream s)
    {
        try
        {
            var head = new byte[12];
            s.Position = 0;
            int got = ReadFull(s, head, 0, 12);
            if (got < 4) return AudioFacts.None;
            if (got >= 8 && head[4] == 'f' && head[5] == 't' && head[6] == 'y' && head[7] == 'p') return Mp4.Read(s);
            if (Is(head, 0, "ID3") || (head[0] == 0xFF && (head[1] & 0xE0) == 0xE0)) return Mp3.Read(s);
            if (got >= 12 && Is(head, 0, "RIFF") && Is(head, 8, "WAVE")) return Wav.Read(s);
            if (Is(head, 0, "fLaC")) return Flac.Read(s);
            if (Is(head, 0, "OggS")) return Ogg.Read(s);
            return AudioFacts.None;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or IndexOutOfRangeException or OverflowException or EndOfStreamException)
        {
            return AudioFacts.None;
        }
    }

    // ----- a book from a folder or a file -----

    /// <summary>What a whole book is: its files in order, its chapters, its names and picture.</summary>
    public sealed record BookRead(Models.BookContents Contents, string Title, string Author, byte[]? Cover, bool IsFile);

    /// <summary>
    /// Reads a book: a folder (its sound files in natural order — "2" before "10" — each a chapter unless it has its own)
    /// or a single file (its chapters inside, or one). Null when there's no sound file in it.
    /// </summary>
    public static BookRead? ReadBook(string path, Func<string, AudioFacts>? read = null)
    {
        read ??= Read;
        if (File.Exists(path))
        {
            if (!IsAudio(path)) return null;
            var f = read(path);
            var contents = new Models.BookContents { Parts = [new Models.BookPart("", f.Length)] };
            if (f.Chapters.Count > 0) contents.Chapters = f.Chapters.Select(c => new Models.BookChapter(c.Title, 0, c.Start)).ToList();
            else contents.Chapters = [new Models.BookChapter(Clean(f.Title).Length > 0 ? Clean(f.Title) : NameOf(path), 0, 0)];
            var (title, author) = Names(f, Path.GetFileNameWithoutExtension(path));
            if (f.Album.Length == 0 && f.Title.Length > 0) title = Clean(f.Title);
            var cover = f.Cover ?? FolderPicture(Path.GetDirectoryName(path)!, alone: false);
            return new BookRead(contents, title, author, cover, true);
        }
        if (!Directory.Exists(path)) return null;
        var files = Directory.EnumerateFiles(path).Where(IsAudio).Order(NaturalComparer.Instance).ToList();
        if (files.Count == 0) return null;
        var book = new Models.BookContents();
        var facts = files.Select(read).ToList();
        // the files' own names are chapter names only when they differ (some books name every file after the book)
        var titles = facts.Select(f => Clean(f.Title)).ToList();
        bool ownTitles = titles.All(t => t.Length > 0) && titles.Distinct(StringComparer.CurrentCultureIgnoreCase).Count() == titles.Count;
        for (int i = 0; i < files.Count; i++)
        {
            var f = facts[i];
            book.Parts.Add(new Models.BookPart(Path.GetFileName(files[i]), f.Length));
            if (f.Chapters.Count > 1) book.Chapters.AddRange(f.Chapters.Select(c => new Models.BookChapter(c.Title, i, c.Start)));
            else book.Chapters.Add(new Models.BookChapter(ownTitles ? titles[i] : ChapterName(files[i]), i, 0));
        }
        var first = facts.FirstOrDefault(f => f.Album.Length > 0 || f.Artist.Length > 0) ?? facts[0];
        var names = Names(first, Path.GetFileName(path.TrimEnd('\\', '/')));
        var picture = FolderPicture(path, alone: true) ?? facts.Select(f => f.Cover).FirstOrDefault(c => c != null);
        return new BookRead(book, names.Title, names.Author, picture, false);
    }

    /// <summary>The book's name and its author: from the files' album and artist, else the folder's "Author - Title".</summary>
    public static (string Title, string Author) Names(AudioFacts f, string fallback)
    {
        string title = Clean(f.Album), author = Clean(f.Artist);
        if (title.Length == 0)
        {
            var name = Clean(fallback);
            int dash = name.IndexOf(" - ", StringComparison.Ordinal);
            if (dash > 0 && dash < name.Length - 3)
            {
                if (author.Length == 0) author = name[..dash].Trim();
                title = name[(dash + 3)..].Trim();
            }
            else title = name;
        }
        return (title, author);
    }

    private static string NameOf(string file) => Clean(Path.GetFileNameWithoutExtension(file));

    private static readonly System.Text.RegularExpressions.Regex Numbered = new(@"^\d{1,4}(\s*[-–.)_]\s*|\s+)(?=\S)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>A chapter's name from its file's: "01 Arrival" → "Arrival", "02 - The Harbour" → "The Harbour" (the list numbers them).</summary>
    public static string ChapterName(string file)
    {
        var name = NameOf(file);
        var shorter = Numbered.Replace(name, "", 1).Trim();
        return shorter.Length > 0 ? shorter : name;
    }

    private static string Clean(string? s) => string.Join(' ', (s ?? "").Replace('_', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A picture in the folder: cover/folder/front.jpg or .png — or (<paramref name="alone"/>) the only picture there.</summary>
    public static byte[]? FolderPicture(string folder, bool alone)
    {
        try
        {
            var pictures = Directory.EnumerateFiles(folder).Where(f => PictureExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)).ToList();
            var named = pictures.FirstOrDefault(f => CoverNames.Contains(Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase));
            var pick = named ?? (alone && pictures.Count == 1 ? pictures[0] : null);
            if (pick == null || new FileInfo(pick).Length > 20 * 1024 * 1024) return null;
            return File.ReadAllBytes(pick);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>"Chapter 2" before "Chapter 10": runs of digits compare as numbers.</summary>
    public sealed class NaturalComparer : IComparer<string>
    {
        public static readonly NaturalComparer Instance = new();

        public int Compare(string? a, string? b)
        {
            a ??= "";
            b ??= "";
            a = Path.GetFileName(a);
            b = Path.GetFileName(b);
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    int si = i, sj = j;
                    while (i < a.Length && char.IsDigit(a[i])) i++;
                    while (j < b.Length && char.IsDigit(b[j])) j++;
                    var da = a[si..i].TrimStart('0');
                    var db = b[sj..j].TrimStart('0');
                    if (da.Length != db.Length) return da.Length.CompareTo(db.Length);
                    int c = string.CompareOrdinal(da, db);
                    if (c != 0) return c;
                    continue;
                }
                int d = string.Compare(a[i].ToString(), b[j].ToString(), StringComparison.CurrentCultureIgnoreCase);
                if (d != 0) return d;
                i++;
                j++;
            }
            return (a.Length - i).CompareTo(b.Length - j);
        }
    }

    // ----- helpers -----

    private static bool Is(byte[] b, int at, string text)
    {
        if (at + text.Length > b.Length) return false;
        for (int i = 0; i < text.Length; i++) if (b[at + i] != text[i]) return false;
        return true;
    }

    private static int ReadFull(Stream s, byte[] buffer, int offset, int count)
    {
        int total = 0;
        while (total < count)
        {
            int n = s.Read(buffer, offset + total, count - total);
            if (n <= 0) break;
            total += n;
        }
        return total;
    }

    private static byte[] ReadAt(Stream s, long at, int count)
    {
        if (at < 0 || at >= s.Length || count <= 0) return [];
        count = (int)Math.Min(count, s.Length - at);
        var b = new byte[count];
        s.Position = at;
        int got = ReadFull(s, b, 0, count);
        return got == count ? b : b[..got];
    }

    private static string Latin1(ReadOnlySpan<byte> b) => Encoding.Latin1.GetString(b);

    private sealed class Facts
    {
        public double Length;
        public string Title = "", Album = "", Artist = "", AlbumArtist = "";
        public List<(string, double)> Chapters = [];
        public byte[]? Cover;
        public int CoverRank = int.MaxValue;

        public void Picture(byte[] data, int rank)
        {
            if (data.Length < 16 || rank >= CoverRank) return;
            Cover = data;
            CoverRank = rank;
        }

        public AudioFacts Done() => new(Math.Max(0, double.IsFinite(Length) ? Length : 0), Title.Trim(), Album.Trim(), (Artist.Length > 0 ? Artist : AlbumArtist).Trim(),
            Chapters.Where(c => double.IsFinite(c.Item2) && c.Item2 >= 0).OrderBy(c => c.Item2).Select(c => (c.Item1.Trim().Length > 0 ? c.Item1.Trim() : "", c.Item2)).ToList()
                .Select((c, i) => (c.Item1.Length > 0 ? c.Item1 : $"Chapter {i + 1}", c.Item2)).ToList(), Cover);
    }

    // ===== MP3: ID3v2 + MPEG frames =====

    private static class Mp3
    {
        private static readonly int[][] Rates = [[44100, 48000, 32000], [22050, 24000, 16000], [11025, 12000, 8000]];
        // [version 0 = MPEG-1, 1 = MPEG-2/2.5][layer 0 = I, 1 = II, 2 = III]
        private static readonly int[][][] Bitrates =
        [
            [
                [0, 32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 352, 384, 416, 448],
                [0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384],
                [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320]
            ],
            [
                [0, 32, 48, 56, 64, 80, 96, 112, 128, 144, 160, 176, 192, 224, 256],
                [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160],
                [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160]
            ]
        ];

        public static AudioFacts Read(Stream s)
        {
            var f = new Facts();
            long audioStart = 0;
            var head = ReadAt(s, 0, 10);
            if (head.Length == 10 && Is(head, 0, "ID3"))
            {
                int version = head[3];
                int flags = head[5];
                int size = Synchsafe(head, 6);
                audioStart = 10 + size + ((flags & 0x10) != 0 ? 10 : 0);
                if (version is 3 or 4 && size > 0 && size < 64 * 1024 * 1024)
                {
                    var tag = ReadAt(s, 10, size);
                    if (version == 3 && (flags & 0x80) != 0) tag = Unsync(tag);
                    int at = 0;
                    if ((flags & 0x40) != 0 && tag.Length >= 4)
                        at = version == 3 ? 4 + (int)BinaryPrimitives.ReadUInt32BigEndian(tag) : Synchsafe(tag, 0);
                    Frames(tag, at, tag.Length, version, f, chapters: true);
                }
            }
            Length(s, audioStart, f);
            return f.Done();
        }

        private static int Synchsafe(byte[] b, int at) => (b[at] & 0x7F) << 21 | (b[at + 1] & 0x7F) << 14 | (b[at + 2] & 0x7F) << 7 | (b[at + 3] & 0x7F);

        private static byte[] Unsync(byte[] b)
        {
            var o = new List<byte>(b.Length);
            for (int i = 0; i < b.Length; i++)
            {
                o.Add(b[i]);
                if (b[i] == 0xFF && i + 1 < b.Length && b[i + 1] == 0x00) i++;
            }
            return [.. o];
        }

        private static void Frames(byte[] tag, int at, int end, int version, Facts f, bool chapters)
        {
            while (at + 10 <= end)
            {
                if (tag[at] == 0) break; // padding
                var id = Latin1(tag.AsSpan(at, 4));
                int size = version == 4 ? Synchsafe(tag, at + 4) : (int)BinaryPrimitives.ReadUInt32BigEndian(tag.AsSpan(at + 4));
                int flags2 = tag[at + 9];
                int start = at + 10;
                if (size < 0 || start + size > end) break;
                var data = tag.AsSpan(start, size).ToArray();
                at = start + size;
                if (version == 4)
                {
                    if ((flags2 & 0x0C) != 0) continue; // compressed or encrypted
                    if ((flags2 & 0x01) != 0) data = data.Length >= 4 ? data[4..] : [];
                    if ((flags2 & 0x02) != 0) data = Unsync(data);
                }
                else if ((flags2 & 0xC0) != 0) continue; // v2.3 compressed or encrypted
                switch (id)
                {
                    case "TIT2": f.Title = Text(data); break;
                    case "TALB": f.Album = Text(data); break;
                    case "TPE1": f.Artist = Text(data); break;
                    case "TPE2": f.AlbumArtist = Text(data); break;
                    case "APIC": Apic(data, f); break;
                    case "CHAP" when chapters: Chap(data, version, f); break;
                }
            }
        }

        /// <summary>A text frame: an encoding byte, then the text (the first of several values).</summary>
        private static string Text(byte[] d)
        {
            if (d.Length < 2) return "";
            var t = Decode(d[0], d.AsSpan(1));
            int nul = t.IndexOf('\0');
            return (nul >= 0 ? t[..nul] : t).Trim();
        }

        private static string Decode(byte encoding, ReadOnlySpan<byte> b) => encoding switch
        {
            1 => b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF ? Encoding.BigEndianUnicode.GetString(b[2..]) : b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE ? Encoding.Unicode.GetString(b[2..]) : Encoding.Unicode.GetString(b),
            2 => Encoding.BigEndianUnicode.GetString(b),
            3 => Encoding.UTF8.GetString(b),
            _ => Latin1(b)
        };

        /// <summary>Where a terminated string ends (the index after its terminator): one 0 byte, or two for UTF-16.</summary>
        private static int Skip(byte[] d, int at, byte encoding)
        {
            if (encoding is 1 or 2)
            {
                for (int i = at; i + 1 < d.Length; i += 2) if (d[i] == 0 && d[i + 1] == 0) return i + 2;
                return d.Length;
            }
            int z = Array.IndexOf(d, (byte)0, at);
            return z < 0 ? d.Length : z + 1;
        }

        private static void Apic(byte[] d, Facts f)
        {
            if (d.Length < 4) return;
            byte enc = d[0];
            int at = Skip(d, 1, 0); // the MIME type is Latin-1
            if (at >= d.Length) return;
            int type = d[at++];
            at = Skip(d, at, enc);
            if (at >= d.Length) return;
            f.Picture(d[at..], type == 3 ? 0 : type == 0 ? 1 : 2);
        }

        /// <summary>A chapter: its id, start and end (ms), two offsets, then frames of its own (its title).</summary>
        private static void Chap(byte[] d, int version, Facts f)
        {
            int at = Array.IndexOf(d, (byte)0);
            if (at < 0 || at + 17 > d.Length) return;
            at++;
            uint startMs = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(at));
            at += 16;
            var sub = new Facts();
            Frames(d, at, d.Length, version, sub, chapters: false);
            f.Chapters.Add((sub.Title, startMs / 1000.0));
        }

        private static void Length(Stream s, long start, Facts f)
        {
            // the first frame: right after the tag, or a little later (padding, junk)
            var b = ReadAt(s, start, 64 * 1024);
            for (int i = 0; i + 4 <= b.Length; i++)
            {
                if (b[i] != 0xFF || (b[i + 1] & 0xE0) != 0xE0) continue;
                int ver = (b[i + 1] >> 3) & 3, layer = (b[i + 1] >> 1) & 3, rateIndex = (b[i + 2] >> 2) & 3, bitIndex = b[i + 2] >> 4;
                if (ver == 1 || layer == 0 || rateIndex == 3 || bitIndex is 0 or 15) continue;
                int v = ver == 3 ? 0 : 1;
                int sampleRate = Rates[ver == 3 ? 0 : ver == 2 ? 1 : 2][rateIndex];
                int l = 3 - layer; // 0 = I, 1 = II, 2 = III
                int bitrate = Bitrates[v][l][bitIndex] * 1000;
                int samples = l == 0 ? 384 : l == 1 ? 1152 : v == 0 ? 1152 : 576;
                bool mono = (b[i + 3] >> 6) == 3;
                // a VBR header (Xing / Info) says how many frames there are
                int side = l == 2 ? (v == 0 ? (mono ? 17 : 32) : (mono ? 9 : 17)) : 0;
                int x = i + 4 + side;
                if (x + 12 <= b.Length && (Is(b, x, "Xing") || Is(b, x, "Info")))
                {
                    uint flags = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(x + 4));
                    if ((flags & 1) != 0)
                    {
                        uint frames = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(x + 8));
                        if (frames > 0) { f.Length = frames * (double)samples / sampleRate; return; }
                    }
                }
                int vbri = i + 4 + 32;
                if (vbri + 18 <= b.Length && Is(b, vbri, "VBRI"))
                {
                    uint frames = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(vbri + 14));
                    if (frames > 0) { f.Length = frames * (double)samples / sampleRate; return; }
                }
                // a steady bit rate: the size says it
                long audio = s.Length - (start + i);
                var tail = ReadAt(s, s.Length - 128, 3);
                if (tail.Length == 3 && Is(tail, 0, "TAG")) audio -= 128;
                if (bitrate > 0 && audio > 0) f.Length = audio * 8.0 / bitrate;
                return;
            }
        }
    }

    // ===== MP4 / M4A / M4B =====

    private static class Mp4
    {
        private sealed class Track
        {
            public uint Id;
            public string Handler = "";
            public uint TimeScale;
            public List<uint> Chap = [];
            public List<(uint Count, uint Delta)> Stts = [];
            public List<uint> Sizes = [];
            public uint SameSize;
            public uint SampleCount;
            public List<(uint First, uint PerChunk)> Stsc = [];
            public List<long> Offsets = [];
        }

        public static AudioFacts Read(Stream s)
        {
            var f = new Facts();
            long at = 0, end = s.Length;
            while (at + 8 <= end)
            {
                var h = ReadAt(s, at, 16);
                if (h.Length < 8) break;
                long size = BinaryPrimitives.ReadUInt32BigEndian(h);
                var type = Latin1(h.AsSpan(4, 4));
                int header = 8;
                if (size == 1 && h.Length >= 16) { size = (long)BinaryPrimitives.ReadUInt64BigEndian(h.AsSpan(8)); header = 16; }
                else if (size == 0) size = end - at;
                if (size < header || at + size > end) break;
                if (type == "moov" && size - header < 256L * 1024 * 1024)
                {
                    var moov = ReadAt(s, at + header, (int)(size - header));
                    Moov(moov, s, f);
                    break;
                }
                at += size;
            }
            return f.Done();
        }

        private static IEnumerable<(string Type, int Start, int End)> Boxes(byte[] b, int at, int end)
        {
            while (at + 8 <= end)
            {
                long size = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at));
                var type = Latin1(b.AsSpan(at + 4, 4));
                int header = 8;
                if (size == 1)
                {
                    if (at + 16 > end) yield break;
                    size = (long)BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan(at + 8));
                    header = 16;
                }
                else if (size == 0) size = end - at;
                if (size < header || at + size > end) yield break;
                yield return (type, at + header, (int)(at + size));
                at += (int)size;
            }
        }

        private static void Moov(byte[] b, Stream s, Facts f)
        {
            var tracks = new List<Track>();
            foreach (var (type, start, end) in Boxes(b, 0, b.Length))
            {
                switch (type)
                {
                    case "mvhd":
                        int v = b[start];
                        uint scale = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(start + (v == 1 ? 20 : 12)));
                        double duration = v == 1 ? BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan(start + 24)) : BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(start + 16));
                        if (scale > 0) f.Length = duration / scale;
                        break;
                    case "udta": Udta(b, start, end, f); break;
                    case "trak": tracks.Add(Trak(b, start, end)); break;
                }
            }
            if (f.Chapters.Count == 0) QuickTimeChapters(tracks, s, f);
        }

        private static void Udta(byte[] b, int start, int end, Facts f)
        {
            foreach (var (type, s, e) in Boxes(b, start, end))
            {
                if (type == "chpl") Chpl(b, s, e, f);
                else if (type == "meta" && s + 4 <= e)
                {
                    // a full box: version and flags, then the boxes inside (QuickTime's has none of those)
                    int inner = s + 4;
                    if (e - s >= 8 && Latin1(b.AsSpan(s + 4, 4)) is "hdlr" or "ilst") inner = s;
                    foreach (var (t, ss, ee) in Boxes(b, inner, e)) if (t == "ilst") Ilst(b, ss, ee, f);
                }
            }
        }

        /// <summary>Nero chapters: version, flags, (4 more bytes from version 1), a count, then each start (100 ns) and name.</summary>
        private static void Chpl(byte[] b, int start, int end, Facts f)
        {
            int at = start;
            if (at + 5 > end) return;
            int version = b[at];
            at += 4;
            if (version != 0) at += 4;
            if (at >= end) return;
            int count = b[at++];
            for (int i = 0; i < count && at + 9 <= end; i++)
            {
                ulong ticks = BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan(at));
                int len = b[at + 8];
                at += 9;
                if (at + len > end) break;
                var title = Encoding.UTF8.GetString(b, at, len);
                at += len;
                f.Chapters.Add((title, ticks / 10_000_000.0));
            }
        }

        /// <summary>iTunes names: ©nam, ©alb, ©ART, aART and the picture (covr), each in a "data" box.</summary>
        private static void Ilst(byte[] b, int start, int end, Facts f)
        {
            foreach (var (type, s, e) in Boxes(b, start, end))
            {
                foreach (var (t, ds, de) in Boxes(b, s, e))
                {
                    if (t != "data" || ds + 8 > de) continue;
                    int kind = (int)(BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(ds)) & 0xFFFFFF);
                    var payload = b.AsSpan(ds + 8, de - ds - 8);
                    switch (type)
                    {
                        case "©nam": f.Title = Encoding.UTF8.GetString(payload); break;
                        case "©alb": f.Album = Encoding.UTF8.GetString(payload); break;
                        case "©ART": f.Artist = Encoding.UTF8.GetString(payload); break;
                        case "aART": f.AlbumArtist = Encoding.UTF8.GetString(payload); break;
                        case "covr" when kind is 13 or 14 or 27 or 0: f.Picture(payload.ToArray(), 0); break;
                    }
                    break;
                }
            }
        }

        private static Track Trak(byte[] b, int start, int end)
        {
            var t = new Track();
            void Walk(int s, int e)
            {
                foreach (var (type, bs, be) in Boxes(b, s, e))
                {
                    switch (type)
                    {
                        case "mdia" or "minf" or "stbl": Walk(bs, be); break;
                        case "tkhd":
                            t.Id = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(bs + (b[bs] == 1 ? 20 : 12)));
                            break;
                        case "tref":
                            foreach (var (rt, rs, re) in Boxes(b, bs, be))
                                if (rt == "chap") for (int i = rs; i + 4 <= re; i += 4) t.Chap.Add(BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(i)));
                            break;
                        case "mdhd":
                            t.TimeScale = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(bs + (b[bs] == 1 ? 20 : 12)));
                            break;
                        case "hdlr" when be - bs >= 12:
                            t.Handler = Latin1(b.AsSpan(bs + 8, 4));
                            break;
                        case "stts":
                            {
                                uint n = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(bs + 4));
                                for (int i = 0, at = bs + 8; i < n && at + 8 <= be; i++, at += 8)
                                    t.Stts.Add((BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at)), BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at + 4))));
                                break;
                            }
                        case "stsz":
                            {
                                t.SameSize = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(bs + 4));
                                t.SampleCount = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(bs + 8));
                                // only a text track's sizes are needed: a sound track's table can be millions long
                                if (t.SameSize == 0 && t.Handler is "text" or "sbtl" && t.SampleCount < 100_000)
                                    for (int i = 0, at = bs + 12; i < t.SampleCount && at + 4 <= be; i++, at += 4) t.Sizes.Add(BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at)));
                                break;
                            }
                        case "stsc":
                            {
                                uint n = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(bs + 4));
                                for (int i = 0, at = bs + 8; i < n && at + 12 <= be; i++, at += 12)
                                    t.Stsc.Add((BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at)), BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at + 4))));
                                break;
                            }
                        case "stco" or "co64" when t.Handler is "text" or "sbtl":
                            {
                                uint n = BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(bs + 4));
                                int w = type == "co64" ? 8 : 4;
                                for (int i = 0, at = bs + 8; i < n && at + w <= be && i < 100_000; i++, at += w)
                                    t.Offsets.Add(w == 8 ? (long)BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan(at)) : BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at)));
                                break;
                            }
                    }
                }
            }
            Walk(start, end);
            return t;
        }

        /// <summary>
        /// QuickTime chapters: a text track the sound track points at (tref/chap). Each of its samples is a chapter's name
        /// (two bytes of length, then the text), starting when the sample does.
        /// </summary>
        private static void QuickTimeChapters(List<Track> tracks, Stream s, Facts f)
        {
            var ids = tracks.SelectMany(t => t.Chap).ToHashSet();
            var text = tracks.FirstOrDefault(t => ids.Contains(t.Id) && t.Handler is "text" or "sbtl" && t.TimeScale > 0);
            if (text == null || text.Offsets.Count == 0) return;
            uint count = text.SampleCount;
            if (count == 0 || count > 10_000) return;
            // each sample's place in the file
            var places = new List<(long At, uint Size)>();
            int sample = 0;
            for (int chunk = 0; chunk < text.Offsets.Count && sample < count; chunk++)
            {
                uint per = 1;
                foreach (var e in text.Stsc) if (e.First <= chunk + 1) per = e.PerChunk;
                long at = text.Offsets[chunk];
                for (int i = 0; i < per && sample < count; i++, sample++)
                {
                    uint size = text.SameSize != 0 ? text.SameSize : sample < text.Sizes.Count ? text.Sizes[sample] : 0;
                    places.Add((at, size));
                    at += size;
                }
            }
            double time = 0;
            int n = 0;
            foreach (var (runCount, delta) in text.Stts)
            {
                for (uint i = 0; i < runCount && n < places.Count; i++, n++)
                {
                    var (at, size) = places[n];
                    string title = "";
                    if (size >= 2 && size < 4096)
                    {
                        var d = ReadAt(s, at, (int)size);
                        if (d.Length >= 2)
                        {
                            int len = Math.Min(BinaryPrimitives.ReadUInt16BigEndian(d), d.Length - 2);
                            var span = d.AsSpan(2, len);
                            title = span.Length >= 2 && span[0] == 0xFE && span[1] == 0xFF ? Encoding.BigEndianUnicode.GetString(span[2..])
                                : span.Length >= 2 && span[0] == 0xFF && span[1] == 0xFE ? Encoding.Unicode.GetString(span[2..])
                                : Encoding.UTF8.GetString(span);
                        }
                    }
                    f.Chapters.Add((title, time / text.TimeScale));
                    time += delta;
                }
            }
        }
    }

    // ===== WAV =====

    private static class Wav
    {
        public static AudioFacts Read(Stream s)
        {
            var f = new Facts();
            long at = 12;
            uint byteRate = 0;
            while (at + 8 <= s.Length)
            {
                var h = ReadAt(s, at, 8);
                if (h.Length < 8) break;
                var id = Latin1(h.AsSpan(0, 4));
                uint size = BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(4));
                if (id == "fmt " && size >= 16)
                {
                    var fmt = ReadAt(s, at + 8, 16);
                    if (fmt.Length >= 12) byteRate = BinaryPrimitives.ReadUInt32LittleEndian(fmt.AsSpan(8));
                }
                else if (id == "data")
                {
                    long data = Math.Min(size, s.Length - at - 8);
                    if (byteRate > 0) f.Length = data / (double)byteRate;
                    break;
                }
                at += 8 + size + (size & 1);
            }
            return f.Done();
        }
    }

    // ===== FLAC =====

    private static class Flac
    {
        public static AudioFacts Read(Stream s)
        {
            var f = new Facts();
            long at = 4;
            for (int guard = 0; guard < 128 && at + 4 <= s.Length; guard++)
            {
                var h = ReadAt(s, at, 4);
                if (h.Length < 4) break;
                bool last = (h[0] & 0x80) != 0;
                int type = h[0] & 0x7F;
                int size = h[1] << 16 | h[2] << 8 | h[3];
                if (type == 0 && size >= 18)
                {
                    var d = ReadAt(s, at + 4, 18);
                    int rate = d[10] << 12 | d[11] << 4 | d[12] >> 4;
                    long total = (long)(d[13] & 0x0F) << 32 | (long)d[14] << 24 | (long)d[15] << 16 | (long)d[16] << 8 | d[17];
                    if (rate > 0) f.Length = total / (double)rate;
                }
                else if (type == 4 && size < 16 * 1024 * 1024) Comments(ReadAt(s, at + 4, size), 0, f);
                else if (type == 6 && size < 32 * 1024 * 1024) Picture(ReadAt(s, at + 4, size), f);
                at += 4 + size;
                if (last) break;
            }
            return f.Done();
        }

        private static void Picture(byte[] d, Facts f)
        {
            if (d.Length < 32) return;
            int type = (int)BinaryPrimitives.ReadUInt32BigEndian(d);
            int at = 4;
            int mime = (int)BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(at));
            at += 4 + mime;
            if (at + 4 > d.Length) return;
            int desc = (int)BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(at));
            at += 4 + desc + 16;
            if (at + 4 > d.Length) return;
            int len = (int)BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(at));
            at += 4;
            if (len <= 0 || at + len > d.Length) return;
            f.Picture(d.AsSpan(at, len).ToArray(), type == 3 ? 0 : 2);
        }
    }

    /// <summary>Vorbis comments (FLAC, Ogg): a vendor string, then "KEY=value" lines.</summary>
    private static void Comments(byte[] d, int at, Facts f)
    {
        if (at + 8 > d.Length) return;
        int vendor = (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(at));
        at += 4 + vendor;
        if (at + 4 > d.Length || vendor < 0) return;
        uint n = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(at));
        at += 4;
        for (uint i = 0; i < n && at + 4 <= d.Length; i++)
        {
            int len = (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(at));
            at += 4;
            if (len < 0 || at + len > d.Length) break;
            var line = Encoding.UTF8.GetString(d, at, len);
            at += len;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var value = line[(eq + 1)..];
            switch (line[..eq].ToUpperInvariant())
            {
                case "TITLE": f.Title = value; break;
                case "ALBUM": f.Album = value; break;
                case "ARTIST": f.Artist = value; break;
                case "ALBUMARTIST": f.AlbumArtist = value; break;
            }
        }
    }

    // ===== Ogg (Vorbis, Opus) =====

    private static class Ogg
    {
        public static AudioFacts Read(Stream s)
        {
            var f = new Facts();
            var first = ReadAt(s, 0, 64 * 1024);
            if (first.Length < 28) return f.Done();
            int segments = first[26];
            int data = 27 + segments;
            if (data + 19 > first.Length) return f.Done();
            double rate = 0, skip = 0;
            if (Is(first, data, "OpusHead")) { rate = 48000; skip = BinaryPrimitives.ReadUInt16LittleEndian(first.AsSpan(data + 10)); }
            else if (first[data] == 1 && Is(first, data + 1, "vorbis")) rate = BinaryPrimitives.ReadUInt32LittleEndian(first.AsSpan(data + 12));
            // the comments are in the second packet: Vorbis "\x03vorbis", Opus "OpusTags"
            int tags = IndexOf(first, "OpusTags", data);
            if (tags >= 0) Comments(first, tags + 8, f);
            else if ((tags = IndexOf(first, "vorbis", data + 7)) > 0 && first[tags - 1] == 3) Comments(first, tags + 6, f);
            if (rate <= 0) return f.Done();
            // the last page's granule position = the samples so far
            var tail = ReadAt(s, Math.Max(0, s.Length - 64 * 1024), 64 * 1024);
            for (int i = tail.Length - 14; i >= 0; i--)
            {
                if (!Is(tail, i, "OggS")) continue;
                long granule = BinaryPrimitives.ReadInt64LittleEndian(tail.AsSpan(i + 6));
                if (granule > 0) f.Length = Math.Max(0, granule - skip) / rate;
                break;
            }
            return f.Done();
        }

        private static int IndexOf(byte[] b, string text, int from)
        {
            for (int i = Math.Max(0, from); i + text.Length <= b.Length; i++) if (Is(b, i, text)) return i;
            return -1;
        }
    }
}
