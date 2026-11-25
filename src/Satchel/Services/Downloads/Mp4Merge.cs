using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Satchel.Services.Downloads;

/// <summary>
/// Joins a video-only MP4 and an audio-only M4A (YouTube's separate HD streams) into one ordinary MP4 — no FFmpeg needed.
/// Nothing is re-encoded: the samples are copied as they are. Both plain and fragmented (DASH) inputs are read; the output
/// is a plain MP4 with its index at the front ("fast start") and the two tracks interleaved about once a second, so it
/// plays and seeks in any player. It also turns a single fragmented file (a DASH M4A) into a plain one.
/// </summary>
public static class Mp4Merge
{
    private const uint MovieTimescale = 1000;

    public sealed class MergeException(string message) : Exception(message);

    private sealed class Sample
    {
        public long Offset;
        public int Size;
        public uint Duration;
        public int Cts;
        public bool Sync = true;
    }

    private sealed class Track
    {
        public string File = "";
        public uint TrackId;
        public string Handler = "";
        public uint Timescale;
        public byte[] Stsd = [];
        public byte[] Hdlr = [];
        public byte[]? MediaHeader; // vmhd / smhd / nmhd
        public byte[]? Dinf;
        public ushort Language = 0x55C4; // "und"
        public uint Width, Height; // 16.16 from tkhd
        public List<(ulong SegmentDuration, long MediaTime, int Rate)> Edits = [];
        public uint InputMovieTimescale = 1000;
        public readonly List<Sample> Samples = [];
        // trex defaults (fragmented files)
        public uint DefDuration, DefSize, DefFlags;
        public ulong MediaDuration => (ulong)Samples.Sum(s => (long)s.Duration);
        public bool IsVideo => Handler == "vide";
        public bool IsAudio => Handler == "soun";
    }

    /// <summary>
    /// Merges the first video track and the first audio track found in <paramref name="inputs"/> into <paramref name="output"/>.
    /// Throws <see cref="MergeException"/> when the files can't be joined (e.g. not MP4).
    /// </summary>
    public static void Merge(IReadOnlyList<string> inputs, string output, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        var tracks = new List<Track>();
        foreach (var path in inputs)
        {
            foreach (var t in ReadTracks(path))
            {
                if (t.Samples.Count == 0) continue;
                if (t.IsVideo && tracks.All(x => !x.IsVideo)) tracks.Add(t);
                else if (t.IsAudio && tracks.All(x => !x.IsAudio)) tracks.Add(t);
            }
        }
        if (tracks.Count == 0) throw new MergeException("No video or audio found in the downloaded files.");
        // Video first, then audio: players pick the first track of each kind.
        tracks = tracks.OrderBy(t => t.IsVideo ? 0 : 1).ToList();
        Write(tracks, output, progress, ct);
    }

    // ===== reading =====

    private static List<Track> ReadTracks(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        long length = fs.Length;
        byte[]? moov = null;
        var fragments = new List<(long MoofStart, byte[] Moof)>();
        long pos = 0;
        while (pos + 8 <= length)
        {
            fs.Position = pos;
            var (type, size, header) = ReadHeader(fs, length - pos);
            if (size < header) break;
            if (type == "moov")
            {
                moov = new byte[size - header];
                fs.ReadExactly(moov);
            }
            else if (type == "moof")
            {
                var moof = new byte[size - header];
                fs.ReadExactly(moof);
                fragments.Add((pos, moof));
            }
            pos += size;
        }
        if (moov == null) throw new MergeException("A downloaded file isn't an MP4 (no index).");

        var tracks = new List<Track>();
        uint movieTimescale = 1000;
        var trex = new Dictionary<uint, (uint Dur, uint Size, uint Flags)>();
        foreach (var (type, body) in Children(moov))
        {
            if (type == "mvhd") movieTimescale = ReadMvhdTimescale(body);
            else if (type == "mvex")
                foreach (var (t2, b2) in Children(body))
                    if (t2 == "trex" && b2.Length >= 24)
                        trex[U32(b2, 4)] = (U32(b2, 12), U32(b2, 16), U32(b2, 20));
        }
        foreach (var (type, body) in Children(moov))
        {
            if (type != "trak") continue;
            var t = ParseTrak(body);
            t.File = path;
            t.InputMovieTimescale = movieTimescale;
            if (trex.TryGetValue(t.TrackId, out var d)) (t.DefDuration, t.DefSize, t.DefFlags) = d;
            tracks.Add(t);
        }

        // Fragments: every moof's track fragments add samples to their track.
        foreach (var (moofStart, moof) in fragments)
        {
            foreach (var (type, traf) in Children(moof))
            {
                if (type != "traf") continue;
                ReadTraf(traf, moofStart, tracks);
            }
        }
        return tracks;
    }

    private static Track ParseTrak(byte[] trak)
    {
        var t = new Track();
        foreach (var (type, body) in Children(trak))
        {
            switch (type)
            {
                case "tkhd":
                {
                    int v = body[0];
                    t.TrackId = v == 1 ? U32(body, 20) : U32(body, 12);
                    if (body.Length >= 8) { t.Width = U32(body, body.Length - 8); t.Height = U32(body, body.Length - 4); }
                    break;
                }
                case "edts":
                    foreach (var (t2, elst) in Children(body))
                    {
                        if (t2 != "elst" || elst.Length < 8) continue;
                        int v = elst[0];
                        uint count = U32(elst, 4);
                        int p = 8;
                        for (uint i = 0; i < count && p + (v == 1 ? 20 : 12) <= elst.Length; i++)
                        {
                            if (v == 1)
                            {
                                t.Edits.Add((U64(elst, p), (long)U64(elst, p + 8), (int)U32(elst, p + 16)));
                                p += 20;
                            }
                            else
                            {
                                t.Edits.Add((U32(elst, p), (int)U32(elst, p + 4), (int)U32(elst, p + 8)));
                                p += 12;
                            }
                        }
                    }
                    break;
                case "mdia":
                    ParseMdia(body, t);
                    break;
            }
        }
        return t;
    }

    private static void ParseMdia(byte[] mdia, Track t)
    {
        foreach (var (type, body) in Children(mdia))
        {
            switch (type)
            {
                case "mdhd":
                {
                    int v = body[0];
                    t.Timescale = v == 1 ? U32(body, 20) : U32(body, 12);
                    int langAt = v == 1 ? 32 : 20;
                    if (body.Length >= langAt + 2) t.Language = (ushort)((body[langAt] << 8) | body[langAt + 1]);
                    break;
                }
                case "hdlr":
                    t.Hdlr = Box("hdlr", body);
                    if (body.Length >= 12) t.Handler = Encoding.ASCII.GetString(body, 8, 4);
                    break;
                case "minf":
                    foreach (var (t2, b2) in Children(body))
                    {
                        if (t2 is "vmhd" or "smhd" or "nmhd" or "sthd") t.MediaHeader = Box(t2, b2);
                        else if (t2 == "dinf") t.Dinf = Box(t2, b2);
                        else if (t2 == "stbl") ParseStbl(b2, t);
                    }
                    break;
            }
        }
    }

    /// <summary>A plain (non-fragmented) track: its sample tables say where every sample is.</summary>
    private static void ParseStbl(byte[] stbl, Track t)
    {
        List<uint> sizes = [];
        List<(uint Count, uint Delta)> stts = [];
        List<(uint Count, int Offset)> ctts = [];
        HashSet<uint>? sync = null;
        List<(uint FirstChunk, uint PerChunk)> stsc = [];
        List<long> chunkOffsets = [];
        foreach (var (type, b) in Children(stbl))
        {
            switch (type)
            {
                case "stsd": t.Stsd = Box("stsd", b); break;
                case "stsz":
                {
                    uint fixedSize = U32(b, 4), count = U32(b, 8);
                    for (uint i = 0; i < count; i++) sizes.Add(fixedSize != 0 ? fixedSize : U32(b, 12 + (int)i * 4));
                    break;
                }
                case "stz2":
                {
                    int field = b[7];
                    uint count = U32(b, 8);
                    for (uint i = 0; i < count; i++)
                    {
                        sizes.Add(field switch
                        {
                            4 => (uint)((b[12 + (int)i / 2] >> (i % 2 == 0 ? 4 : 0)) & 0xF),
                            8 => b[12 + (int)i],
                            _ => (uint)((b[12 + (int)i * 2] << 8) | b[13 + (int)i * 2])
                        });
                    }
                    break;
                }
                case "stts":
                {
                    uint count = U32(b, 4);
                    for (uint i = 0; i < count; i++) stts.Add((U32(b, 8 + (int)i * 8), U32(b, 12 + (int)i * 8)));
                    break;
                }
                case "ctts":
                {
                    uint count = U32(b, 4);
                    for (uint i = 0; i < count; i++) ctts.Add((U32(b, 8 + (int)i * 8), (int)U32(b, 12 + (int)i * 8)));
                    break;
                }
                case "stss":
                {
                    sync = [];
                    uint count = U32(b, 4);
                    for (uint i = 0; i < count; i++) sync.Add(U32(b, 8 + (int)i * 4));
                    break;
                }
                case "stsc":
                {
                    uint count = U32(b, 4);
                    for (uint i = 0; i < count; i++) stsc.Add((U32(b, 8 + (int)i * 12), U32(b, 12 + (int)i * 12)));
                    break;
                }
                case "stco":
                {
                    uint count = U32(b, 4);
                    for (uint i = 0; i < count; i++) chunkOffsets.Add(U32(b, 8 + (int)i * 4));
                    break;
                }
                case "co64":
                {
                    uint count = U32(b, 4);
                    for (uint i = 0; i < count; i++) chunkOffsets.Add((long)U64(b, 8 + (int)i * 8));
                    break;
                }
            }
        }
        if (sizes.Count == 0 || chunkOffsets.Count == 0) return; // fragmented: the samples come from moof boxes

        // Samples per chunk, expanded.
        int sampleIndex = 0;
        for (int c = 0; c < chunkOffsets.Count && sampleIndex < sizes.Count; c++)
        {
            uint chunkNumber = (uint)c + 1;
            uint perChunk = 0;
            foreach (var e in stsc) if (e.FirstChunk <= chunkNumber) perChunk = e.PerChunk; else break;
            long offset = chunkOffsets[c];
            for (uint k = 0; k < perChunk && sampleIndex < sizes.Count; k++)
            {
                t.Samples.Add(new Sample { Offset = offset, Size = (int)sizes[sampleIndex] });
                offset += sizes[sampleIndex];
                sampleIndex++;
            }
        }
        int si = 0;
        foreach (var (count, delta) in stts)
            for (uint k = 0; k < count && si < t.Samples.Count; k++) t.Samples[si++].Duration = delta;
        si = 0;
        foreach (var (count, offset) in ctts)
            for (uint k = 0; k < count && si < t.Samples.Count; k++) t.Samples[si++].Cts = offset;
        if (sync != null)
            for (int i = 0; i < t.Samples.Count; i++) t.Samples[i].Sync = sync.Contains((uint)i + 1);
    }

    private static void ReadTraf(byte[] traf, long moofStart, List<Track> tracks)
    {
        Track? track = null;
        uint flags = 0, defDur = 0, defSize = 0, defFlags = 0;
        long baseOffset = moofStart;
        long dataCursor = -1;
        foreach (var (type, b) in Children(traf))
        {
            if (type == "tfhd")
            {
                flags = U32(b, 0) & 0xFFFFFF;
                uint id = U32(b, 4);
                track = tracks.FirstOrDefault(t => t.TrackId == id);
                if (track == null) return;
                defDur = track.DefDuration; defSize = track.DefSize; defFlags = track.DefFlags;
                int p = 8;
                if ((flags & 0x1) != 0) { baseOffset = (long)U64(b, p); p += 8; }
                if ((flags & 0x2) != 0) p += 4;
                if ((flags & 0x8) != 0) { defDur = U32(b, p); p += 4; }
                if ((flags & 0x10) != 0) { defSize = U32(b, p); p += 4; }
                if ((flags & 0x20) != 0) { defFlags = U32(b, p); }
            }
            else if (type == "trun" && track != null)
            {
                int version = b[0];
                uint tf = U32(b, 0) & 0xFFFFFF;
                uint count = U32(b, 4);
                int p = 8;
                long start;
                if ((tf & 0x1) != 0) { start = baseOffset + (int)U32(b, p); p += 4; }
                else start = dataCursor >= 0 ? dataCursor : baseOffset;
                uint firstFlags = defFlags;
                bool hasFirst = (tf & 0x4) != 0;
                if (hasFirst) { firstFlags = U32(b, p); p += 4; }
                long offset = start;
                for (uint i = 0; i < count; i++)
                {
                    uint dur = defDur, size = defSize, sflags = i == 0 && hasFirst ? firstFlags : defFlags;
                    int cts = 0;
                    if ((tf & 0x100) != 0) { dur = U32(b, p); p += 4; }
                    if ((tf & 0x200) != 0) { size = U32(b, p); p += 4; }
                    if ((tf & 0x400) != 0) { var f = U32(b, p); p += 4; if (!(i == 0 && hasFirst)) sflags = f; }
                    if ((tf & 0x800) != 0) { cts = version == 0 ? (int)U32(b, p) : (int)U32(b, p); p += 4; }
                    track.Samples.Add(new Sample { Offset = offset, Size = (int)size, Duration = dur, Cts = cts, Sync = ((sflags >> 16) & 1) == 0 });
                    offset += size;
                }
                dataCursor = offset;
            }
        }
    }

    // ===== writing =====

    private sealed class Chunk
    {
        public Track Track = null!;
        public int First, Count;
        public double StartSeconds;
        public long OutputOffset;
    }

    private static void Write(List<Track> tracks, string output, IProgress<double>? progress, CancellationToken ct)
    {
        // About a second of each track per chunk, ordered by time, so a player reads video and sound side by side.
        var chunks = new List<Chunk>();
        foreach (var t in tracks)
        {
            double ts = t.Timescale == 0 ? 1000 : t.Timescale;
            ulong dts = 0;
            Chunk? current = null;
            for (int i = 0; i < t.Samples.Count; i++)
            {
                double at = dts / ts;
                if (current == null || at - current.StartSeconds >= 1.0)
                {
                    current = new Chunk { Track = t, First = i, StartSeconds = at };
                    chunks.Add(current);
                }
                current.Count++;
                dts += t.Samples[i].Duration;
            }
        }
        chunks = chunks.OrderBy(c => c.StartSeconds).ThenBy(c => c.Track.IsVideo ? 0 : 1).ToList();

        var ftyp = Ftyp();
        // The index's size doesn't depend on the offsets in it (64-bit offsets everywhere), so build it once to measure.
        var moovProbe = Moov(tracks, chunks);
        long dataStart = ftyp.Length + moovProbe.Length + 16;
        long cursor = dataStart;
        foreach (var c in chunks)
        {
            c.OutputOffset = cursor;
            for (int i = c.First; i < c.First + c.Count; i++) cursor += c.Track.Samples[i].Size;
        }
        var moov = Moov(tracks, chunks);
        long mdatSize = 16 + (cursor - dataStart);

        var temp = output + ".merging";
        try
        {
            var readers = tracks.Select(t => t.File).Distinct().ToDictionary(f => f, f => new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20));
            try
            {
                using var outStream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
                outStream.Write(ftyp);
                outStream.Write(moov);
                Span<byte> mdatHeader = stackalloc byte[16];
                BinaryPrimitives.WriteUInt32BigEndian(mdatHeader, 1);
                Encoding.ASCII.GetBytes("mdat", mdatHeader[4..8]);
                BinaryPrimitives.WriteUInt64BigEndian(mdatHeader[8..], (ulong)mdatSize);
                outStream.Write(mdatHeader);
                var buffer = new byte[1 << 20];
                long written = 0, total = cursor - dataStart;
                int n = 0;
                foreach (var c in chunks)
                {
                    ct.ThrowIfCancellationRequested();
                    var input = readers[c.Track.File];
                    int i = c.First, end = c.First + c.Count;
                    while (i < end)
                    {
                        // Copy runs of samples that sit next to each other in the input in one go.
                        long from = c.Track.Samples[i].Offset;
                        long run = c.Track.Samples[i].Size;
                        int j = i + 1;
                        while (j < end && c.Track.Samples[j].Offset == from + run && run < 32L << 20) { run += c.Track.Samples[j].Size; j++; }
                        input.Position = from;
                        long left = run;
                        while (left > 0)
                        {
                            int want = (int)Math.Min(buffer.Length, left);
                            int got = input.Read(buffer, 0, want);
                            if (got <= 0) throw new MergeException("A downloaded file ends too early (incomplete download).");
                            outStream.Write(buffer, 0, got);
                            left -= got;
                        }
                        written += run;
                        i = j;
                    }
                    if (++n % 20 == 0) progress?.Report(total > 0 ? (double)written / total : 1);
                }
                outStream.Flush(true);
            }
            finally
            {
                foreach (var r in readers.Values) r.Dispose();
            }
            if (File.Exists(output)) File.Delete(output);
            File.Move(temp, output);
            progress?.Report(1);
        }
        catch
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { /* best effort */ }
            throw;
        }
    }

    private static byte[] Ftyp()
    {
        var body = new List<byte>();
        body.AddRange(Encoding.ASCII.GetBytes("isom"));
        body.AddRange(BE32(0x200));
        foreach (var brand in new[] { "isom", "iso2", "avc1", "mp41" }) body.AddRange(Encoding.ASCII.GetBytes(brand));
        return Box("ftyp", body.ToArray());
    }

    private static byte[] Moov(List<Track> tracks, List<Chunk> chunks)
    {
        ulong movieDuration = 0;
        var traks = new List<byte[]>();
        uint nextId = 1;
        foreach (var t in tracks)
        {
            uint id = nextId++;
            ulong mediaDuration = t.MediaDuration;
            ulong duration = t.Timescale == 0 ? 0 : (ulong)Math.Round(mediaDuration * (double)MovieTimescale / t.Timescale);
            movieDuration = Math.Max(movieDuration, duration);
            traks.Add(Trak(t, id, duration, mediaDuration, chunks.Where(c => c.Track == t).ToList()));
        }
        var mvhd = new List<byte>();
        mvhd.AddRange(BE32(0x01000000)); // version 1, flags 0
        mvhd.AddRange(BE64(0)); mvhd.AddRange(BE64(0)); // creation, modification
        mvhd.AddRange(BE32(MovieTimescale));
        mvhd.AddRange(BE64(movieDuration));
        mvhd.AddRange(BE32(0x00010000)); // rate 1.0
        mvhd.AddRange([0x01, 0x00]); // volume 1.0
        mvhd.AddRange(new byte[10]); // reserved
        mvhd.AddRange(Matrix());
        mvhd.AddRange(new byte[24]); // pre_defined
        mvhd.AddRange(BE32(nextId));
        var body = new List<byte>(Box("mvhd", mvhd.ToArray()));
        foreach (var trak in traks) body.AddRange(trak);
        return Box("moov", body.ToArray());
    }

    private static byte[] Trak(Track t, uint id, ulong duration, ulong mediaDuration, List<Chunk> chunks)
    {
        var tkhd = new List<byte>();
        tkhd.AddRange(BE32(0x01000003)); // version 1, enabled | in movie
        tkhd.AddRange(BE64(0)); tkhd.AddRange(BE64(0));
        tkhd.AddRange(BE32(id));
        tkhd.AddRange(BE32(0));
        tkhd.AddRange(BE64(duration));
        tkhd.AddRange(new byte[8]);
        tkhd.AddRange([0, 0]); // layer
        tkhd.AddRange([0, 0]); // alternate group
        tkhd.AddRange(t.IsAudio ? [0x01, 0x00] : [0, 0]); // volume
        tkhd.AddRange([0, 0]);
        tkhd.AddRange(Matrix());
        tkhd.AddRange(BE32(t.IsVideo ? t.Width : 0));
        tkhd.AddRange(BE32(t.IsVideo ? t.Height : 0));

        var parts = new List<byte>(Box("tkhd", tkhd.ToArray()));
        if (t.Edits.Count > 0)
        {
            // Edit lists keep the sound in step with the picture (encoder delay, B-frames). Durations move to the new movie
            // timescale; a duration of 0 (common in fragmented files) means "the whole track".
            var elst = new List<byte>();
            elst.AddRange(BE32(0x01000000));
            elst.AddRange(BE32((uint)t.Edits.Count));
            foreach (var (segment, mediaTime, rate) in t.Edits)
            {
                ulong seg = segment == 0 ? duration : (ulong)Math.Round(segment * (double)MovieTimescale / Math.Max(1, t.InputMovieTimescale));
                elst.AddRange(BE64(seg));
                elst.AddRange(BE64((ulong)mediaTime));
                elst.AddRange(BE32((uint)rate));
            }
            parts.AddRange(Box("edts", Box("elst", elst.ToArray())));
        }

        var mdhd = new List<byte>();
        mdhd.AddRange(BE32(0x01000000));
        mdhd.AddRange(BE64(0)); mdhd.AddRange(BE64(0));
        mdhd.AddRange(BE32(t.Timescale));
        mdhd.AddRange(BE64(mediaDuration));
        mdhd.AddRange([(byte)(t.Language >> 8), (byte)t.Language]);
        mdhd.AddRange([0, 0]);

        var stbl = new List<byte>(t.Stsd);
        stbl.AddRange(Stts(t));
        if (t.Samples.Any(s => s.Cts != 0)) stbl.AddRange(Ctts(t));
        if (t.IsVideo && t.Samples.Any(s => !s.Sync)) stbl.AddRange(Stss(t));
        stbl.AddRange(Stsc(chunks));
        stbl.AddRange(Stsz(t));
        stbl.AddRange(Co64(chunks));

        var minf = new List<byte>();
        if (t.MediaHeader != null) minf.AddRange(t.MediaHeader);
        else minf.AddRange(t.IsVideo ? Box("vmhd", [0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0]) : Box("smhd", [0, 0, 0, 0, 0, 0, 0, 0]));
        minf.AddRange(t.Dinf ?? Box("dinf", Box("dref", [0, 0, 0, 0, 0, 0, 0, 1, .. Box("url ", [0, 0, 0, 1])])));
        minf.AddRange(Box("stbl", stbl.ToArray()));

        var mdia = new List<byte>(Box("mdhd", mdhd.ToArray()));
        mdia.AddRange(t.Hdlr);
        mdia.AddRange(Box("minf", minf.ToArray()));
        parts.AddRange(Box("mdia", mdia.ToArray()));
        return Box("trak", parts.ToArray());
    }

    private static byte[] Stts(Track t)
    {
        var runs = new List<(uint Count, uint Delta)>();
        foreach (var s in t.Samples)
        {
            if (runs.Count > 0 && runs[^1].Delta == s.Duration) runs[^1] = (runs[^1].Count + 1, s.Duration);
            else runs.Add((1, s.Duration));
        }
        var b = new List<byte>(BE32(0));
        b.AddRange(BE32((uint)runs.Count));
        foreach (var (count, delta) in runs) { b.AddRange(BE32(count)); b.AddRange(BE32(delta)); }
        return Box("stts", b.ToArray());
    }

    private static byte[] Ctts(Track t)
    {
        var runs = new List<(uint Count, int Offset)>();
        foreach (var s in t.Samples)
        {
            if (runs.Count > 0 && runs[^1].Offset == s.Cts) runs[^1] = (runs[^1].Count + 1, s.Cts);
            else runs.Add((1, s.Cts));
        }
        bool negative = runs.Any(r => r.Offset < 0);
        var b = new List<byte>(BE32(negative ? 0x01000000u : 0));
        b.AddRange(BE32((uint)runs.Count));
        foreach (var (count, offset) in runs) { b.AddRange(BE32(count)); b.AddRange(BE32((uint)offset)); }
        return Box("ctts", b.ToArray());
    }

    private static byte[] Stss(Track t)
    {
        var numbers = new List<uint>();
        for (int i = 0; i < t.Samples.Count; i++) if (t.Samples[i].Sync) numbers.Add((uint)i + 1);
        var b = new List<byte>(BE32(0));
        b.AddRange(BE32((uint)numbers.Count));
        foreach (var n in numbers) b.AddRange(BE32(n));
        return Box("stss", b.ToArray());
    }

    private static byte[] Stsc(List<Chunk> chunks)
    {
        var runs = new List<(uint FirstChunk, uint PerChunk)>();
        for (int i = 0; i < chunks.Count; i++)
            if (runs.Count == 0 || runs[^1].PerChunk != (uint)chunks[i].Count) runs.Add(((uint)i + 1, (uint)chunks[i].Count));
        var b = new List<byte>(BE32(0));
        b.AddRange(BE32((uint)runs.Count));
        foreach (var (first, per) in runs) { b.AddRange(BE32(first)); b.AddRange(BE32(per)); b.AddRange(BE32(1)); }
        return Box("stsc", b.ToArray());
    }

    private static byte[] Stsz(Track t)
    {
        var b = new List<byte>(t.Samples.Count * 4 + 12);
        b.AddRange(BE32(0));
        b.AddRange(BE32(0));
        b.AddRange(BE32((uint)t.Samples.Count));
        foreach (var s in t.Samples) b.AddRange(BE32((uint)s.Size));
        return Box("stsz", b.ToArray());
    }

    private static byte[] Co64(List<Chunk> chunks)
    {
        var b = new List<byte>(chunks.Count * 8 + 8);
        b.AddRange(BE32(0));
        b.AddRange(BE32((uint)chunks.Count));
        foreach (var c in chunks) b.AddRange(BE64((ulong)c.OutputOffset));
        return Box("co64", b.ToArray());
    }

    // ===== box helpers =====

    private static (string Type, long Size, int Header) ReadHeader(Stream s, long remaining)
    {
        Span<byte> h = stackalloc byte[16];
        s.ReadExactly(h[..8]);
        long size = BinaryPrimitives.ReadUInt32BigEndian(h);
        var type = Encoding.ASCII.GetString(h[4..8]);
        int header = 8;
        if (size == 1)
        {
            s.ReadExactly(h[8..16]);
            size = (long)BinaryPrimitives.ReadUInt64BigEndian(h[8..]);
            header = 16;
        }
        else if (size == 0) size = remaining;
        return (type, size, header);
    }

    /// <summary>The boxes inside a box body.</summary>
    private static IEnumerable<(string Type, byte[] Body)> Children(byte[] body)
    {
        int p = 0;
        while (p + 8 <= body.Length)
        {
            long size = U32(body, p);
            var type = Encoding.ASCII.GetString(body, p + 4, 4);
            int header = 8;
            if (size == 1)
            {
                if (p + 16 > body.Length) yield break;
                size = (long)U64(body, p + 8);
                header = 16;
            }
            else if (size == 0) size = body.Length - p;
            if (size < header || p + size > body.Length) yield break;
            var child = new byte[size - header];
            Array.Copy(body, p + header, child, 0, child.Length);
            yield return (type, child);
            p += (int)size;
        }
    }

    private static uint ReadMvhdTimescale(byte[] body) => body[0] == 1 ? U32(body, 20) : U32(body, 12);

    private static byte[] Box(string type, byte[] body)
    {
        var box = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        Encoding.ASCII.GetBytes(type, 0, 4, box, 4);
        Array.Copy(body, 0, box, 8, body.Length);
        return box;
    }

    private static byte[] Matrix() =>
    [
        0x00, 0x01, 0x00, 0x00, 0, 0, 0, 0, 0, 0, 0, 0,
        0, 0, 0, 0, 0x00, 0x01, 0x00, 0x00, 0, 0, 0, 0,
        0, 0, 0, 0, 0, 0, 0, 0, 0x40, 0x00, 0x00, 0x00
    ];

    private static uint U32(byte[] b, int at) => at + 4 <= b.Length ? BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at)) : 0;
    private static ulong U64(byte[] b, int at) => at + 8 <= b.Length ? BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan(at)) : 0;

    private static byte[] BE32(uint v)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(b, v);
        return b;
    }

    private static byte[] BE64(ulong v)
    {
        var b = new byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(b, v);
        return b;
    }
}
