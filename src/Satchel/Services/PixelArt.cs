using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Models;

namespace Satchel.Services;

/// <summary>A layer of a sprite (the same layers in every frame).</summary>
public sealed partial class PixelLayer : ObservableObject
{
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private bool _visible = true;
    [ObservableProperty] private double _opacity = 1;
}

/// <summary>A frame: one cel (w × h pixels, 0xAARRGGBB) per layer.</summary>
public sealed class PixelFrame
{
    public List<uint[]> Cels { get; } = [];
}

/// <summary>
/// A sprite being edited (1.5.7): layers (bottom first) × frames of pixels, drawing (pencil, line, rectangle, ellipse,
/// fill, shift — each can mirror across the middle), what shows (layers blended), undo, and reading/writing
/// <see cref="SpriteData"/>. Pixels are 0xAARRGGBB, which is BGRA in memory — what WPF's Bgra32 wants.
/// </summary>
public sealed class PixelDoc
{
    public const int MaxSize = 256;
    public const int MaxFrames = 64;
    public const int MaxLayers = 16;

    public PixelDoc(int width, int height)
    {
        Width = Math.Clamp(width, 1, MaxSize);
        Height = Math.Clamp(height, 1, MaxSize);
    }

    public int Width { get; }
    public int Height { get; }
    /// <summary>Bottom first.</summary>
    public List<PixelLayer> Layers { get; } = [];
    public List<PixelFrame> Frames { get; } = [];
    public PixelHistory History { get; } = new();

    /// <summary>A blank sprite: one layer, one frame.</summary>
    public static PixelDoc Blank(int width, int height)
    {
        var doc = new PixelDoc(width, height);
        doc.Layers.Add(new PixelLayer { Name = "Layer 1" });
        doc.Frames.Add(doc.NewFrame());
        return doc;
    }

    public uint[] NewCel() => new uint[Width * Height];

    private PixelFrame NewFrame()
    {
        var frame = new PixelFrame();
        foreach (var _ in Layers) frame.Cels.Add(NewCel());
        return frame;
    }

    public uint[] Cel(int frame, int layer) => Frames[frame].Cels[layer];

    public bool Inside(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    // ----- drawing on a cel -----

    public void Plot(uint[] cel, int x, int y, uint color, bool mirror = false)
    {
        if (Inside(x, y)) cel[y * Width + x] = color;
        if (mirror && Inside(Width - 1 - x, y)) cel[y * Width + (Width - 1 - x)] = color;
    }

    /// <summary>Bresenham's line, both ends included.</summary>
    public void Line(uint[] cel, int x0, int y0, int x1, int y1, uint color, bool mirror = false)
    {
        foreach (var (x, y) in LinePoints(x0, y0, x1, y1)) Plot(cel, x, y, color, mirror);
    }

    public static IEnumerable<(int X, int Y)> LinePoints(int x0, int y0, int x1, int y1)
    {
        int dx = Math.Abs(x1 - x0), dy = -Math.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
        while (true)
        {
            yield return (x0, y0);
            if (x0 == x1 && y0 == y1) yield break;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; x0 += sx; }
            if (e2 <= dx) { err += dx; y0 += sy; }
        }
    }

    public void Rect(uint[] cel, int x0, int y0, int x1, int y1, uint color, bool filled, bool mirror = false)
    {
        foreach (var (x, y) in RectPoints(x0, y0, x1, y1, filled)) Plot(cel, x, y, color, mirror);
    }

    public static IEnumerable<(int X, int Y)> RectPoints(int x0, int y0, int x1, int y1, bool filled)
    {
        int left = Math.Min(x0, x1), right = Math.Max(x0, x1), top = Math.Min(y0, y1), bottom = Math.Max(y0, y1);
        for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
                if (filled || x == left || x == right || y == top || y == bottom) yield return (x, y);
    }

    /// <summary>The ellipse that fits the box (midpoint rule on the pixel centres).</summary>
    public void Ellipse(uint[] cel, int x0, int y0, int x1, int y1, uint color, bool filled, bool mirror = false)
    {
        foreach (var (x, y) in EllipsePoints(x0, y0, x1, y1, filled)) Plot(cel, x, y, color, mirror);
    }

    public static IEnumerable<(int X, int Y)> EllipsePoints(int x0, int y0, int x1, int y1, bool filled)
    {
        int left = Math.Min(x0, x1), right = Math.Max(x0, x1), top = Math.Min(y0, y1), bottom = Math.Max(y0, y1);
        double cx = (left + right) / 2.0, cy = (top + bottom) / 2.0, rx = (right - left) / 2.0 + 0.5, ry = (bottom - top) / 2.0 + 0.5;
        bool In(int x, int y) => Math.Pow((x - cx) / rx, 2) + Math.Pow((y - cy) / ry, 2) <= 1.0;
        for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
            {
                if (!In(x, y)) continue;
                // the outline: inside, with a neighbour outside
                if (filled || !In(x - 1, y) || !In(x + 1, y) || !In(x, y - 1) || !In(x, y + 1)) yield return (x, y);
            }
    }

    /// <summary>Flood fill (4 directions) of the area of one colour; returns how many pixels changed.</summary>
    public int Fill(uint[] cel, int x, int y, uint color, bool mirror = false)
    {
        int n = FillOne(cel, x, y, color);
        if (mirror) n += FillOne(cel, Width - 1 - x, y, color);
        return n;
    }

    private int FillOne(uint[] cel, int x, int y, uint color)
    {
        if (!Inside(x, y)) return 0;
        var target = cel[y * Width + x];
        if (target == color) return 0;
        int count = 0;
        var stack = new Stack<(int, int)>();
        stack.Push((x, y));
        while (stack.Count > 0)
        {
            var (px, py) = stack.Pop();
            if (!Inside(px, py) || cel[py * Width + px] != target) continue;
            cel[py * Width + px] = color;
            count++;
            stack.Push((px + 1, py));
            stack.Push((px - 1, py));
            stack.Push((px, py + 1));
            stack.Push((px, py - 1));
        }
        return count;
    }

    /// <summary>Moves a cel's pixels (what goes over the edge is lost).</summary>
    public void Shift(uint[] cel, int dx, int dy)
    {
        var copy = (uint[])cel.Clone();
        Array.Clear(cel);
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                int nx = x + dx, ny = y + dy;
                if (Inside(nx, ny)) cel[ny * Width + nx] = copy[y * Width + x];
            }
    }

    public void FlipHorizontal(uint[] cel)
    {
        for (int y = 0; y < Height; y++) Array.Reverse(cel, y * Width, Width);
    }

    public void FlipVertical(uint[] cel)
    {
        var copy = (uint[])cel.Clone();
        for (int y = 0; y < Height; y++) Array.Copy(copy, (Height - 1 - y) * Width, cel, y * Width, Width);
    }

    // ----- what shows -----

    /// <summary>The frame as it looks: the visible layers, bottom to top, each at its opacity.</summary>
    public uint[] Composite(int frame)
    {
        var result = new uint[Width * Height];
        for (int l = 0; l < Layers.Count; l++)
        {
            var layer = Layers[l];
            if (!layer.Visible || layer.Opacity <= 0) continue;
            var cel = Frames[frame].Cels[l];
            for (int i = 0; i < cel.Length; i++)
                if (cel[i] >> 24 != 0) result[i] = Over(result[i], cel[i], layer.Opacity);
        }
        return result;
    }

    /// <summary>"Source over" for straight (not premultiplied) colours.</summary>
    public static uint Over(uint dst, uint src, double opacity = 1)
    {
        double sa = (src >> 24) / 255.0 * opacity, da = (dst >> 24) / 255.0;
        if (sa >= 0.999) return (src & 0x00FFFFFF) | 0xFF000000;
        double oa = sa + da * (1 - sa);
        if (oa <= 0) return 0;
        double Mix(int shift) => (((src >> shift) & 0xFF) * sa + ((dst >> shift) & 0xFF) * da * (1 - sa)) / oa;
        return ((uint)Math.Round(oa * 255) << 24) | ((uint)Math.Round(Mix(16)) << 16) | ((uint)Math.Round(Mix(8)) << 8) | (uint)Math.Round(Mix(0));
    }

    // ----- layers and frames (each undoable as a whole) -----

    public PixelSnapshot Snapshot() => new(
        Layers.Select(l => (l.Name, l.Visible, l.Opacity)).ToList(),
        Frames.Select(f => f.Cels.Select(c => (uint[])c.Clone()).ToList()).ToList());

    public void Restore(PixelSnapshot snapshot)
    {
        Layers.Clear();
        foreach (var (name, visible, opacity) in snapshot.Layers) Layers.Add(new PixelLayer { Name = name, Visible = visible, Opacity = opacity });
        Frames.Clear();
        foreach (var cels in snapshot.Frames)
        {
            var frame = new PixelFrame();
            frame.Cels.AddRange(cels.Select(c => (uint[])c.Clone()));
            Frames.Add(frame);
        }
    }

    public int AddLayer(int above, string? name = null)
    {
        int at = Math.Clamp(above + 1, 0, Layers.Count);
        Layers.Insert(at, new PixelLayer { Name = name ?? NextLayerName() });
        foreach (var f in Frames) f.Cels.Insert(at, NewCel());
        return at;
    }

    public int DuplicateLayer(int index)
    {
        var src = Layers[index];
        int at = index + 1;
        Layers.Insert(at, new PixelLayer { Name = src.Name + " copy", Visible = src.Visible, Opacity = src.Opacity });
        foreach (var f in Frames) f.Cels.Insert(at, (uint[])f.Cels[index].Clone());
        return at;
    }

    public void DeleteLayer(int index)
    {
        if (Layers.Count <= 1) return;
        Layers.RemoveAt(index);
        foreach (var f in Frames) f.Cels.RemoveAt(index);
    }

    public void MoveLayer(int index, int to)
    {
        to = Math.Clamp(to, 0, Layers.Count - 1);
        if (to == index) return;
        var layer = Layers[index];
        Layers.RemoveAt(index);
        Layers.Insert(to, layer);
        foreach (var f in Frames)
        {
            var cel = f.Cels[index];
            f.Cels.RemoveAt(index);
            f.Cels.Insert(to, cel);
        }
    }

    /// <summary>A new frame after <paramref name="after"/>: empty, or a copy of it.</summary>
    public int AddFrame(int after, bool copy)
    {
        var frame = new PixelFrame();
        for (int l = 0; l < Layers.Count; l++) frame.Cels.Add(copy && after >= 0 ? (uint[])Frames[after].Cels[l].Clone() : NewCel());
        int at = Math.Clamp(after + 1, 0, Frames.Count);
        Frames.Insert(at, frame);
        return at;
    }

    public void DeleteFrame(int index)
    {
        if (Frames.Count <= 1) return;
        Frames.RemoveAt(index);
    }

    public void MoveFrame(int index, int to)
    {
        to = Math.Clamp(to, 0, Frames.Count - 1);
        if (to == index) return;
        var frame = Frames[index];
        Frames.RemoveAt(index);
        Frames.Insert(to, frame);
    }

    private string NextLayerName()
    {
        for (int i = Layers.Count + 1; ; i++)
            if (Layers.All(l => l.Name != $"Layer {i}")) return $"Layer {i}";
    }

    // ----- stored -----

    public SpriteData ToData(IEnumerable<string> palette) => new()
    {
        Palette = palette.ToList(),
        Layers = Layers.Select(l => new SpriteLayerData { Name = l.Name, Visible = l.Visible, Opacity = l.Opacity }).ToList(),
        Frames = Frames.Select(f => new SpriteFrameData { Cels = f.Cels.Select(Pack).ToList() }).ToList()
    };

    public string ToJson(IEnumerable<string> palette) => JsonSerializer.Serialize(ToData(palette));

    /// <summary>Reads a sprite back; anything missing comes back blank (one layer, one frame).</summary>
    public static PixelDoc FromJson(string? json, int width, int height, out List<string> palette)
    {
        palette = [];
        var doc = new PixelDoc(width, height);
        SpriteData? data = null;
        if (!string.IsNullOrWhiteSpace(json))
        {
            try { data = JsonSerializer.Deserialize<SpriteData>(json); }
            catch (JsonException) { data = null; }
        }
        if (data != null)
        {
            palette = data.Palette;
            foreach (var l in data.Layers) doc.Layers.Add(new PixelLayer { Name = l.Name, Visible = l.Visible, Opacity = Math.Clamp(l.Opacity, 0, 1) });
            foreach (var f in data.Frames)
            {
                var frame = new PixelFrame();
                for (int l = 0; l < doc.Layers.Count; l++) frame.Cels.Add(doc.Unpack(l < f.Cels.Count ? f.Cels[l] : ""));
                doc.Frames.Add(frame);
            }
        }
        if (doc.Layers.Count == 0)
        {
            doc.Layers.Add(new PixelLayer { Name = "Layer 1" });
            foreach (var f in doc.Frames) f.Cels.Add(doc.NewCel());
        }
        if (doc.Frames.Count == 0) doc.Frames.Add(doc.NewFrame());
        return doc;
    }

    /// <summary>A cel as base64 of its compressed BGRA bytes ("" when it's empty).</summary>
    public static string Pack(uint[] cel)
    {
        if (cel.All(p => p == 0)) return "";
        var bytes = new byte[cel.Length * 4];
        Buffer.BlockCopy(cel, 0, bytes, 0, bytes.Length);
        using var ms = new MemoryStream();
        using (var brotli = new BrotliStream(ms, CompressionLevel.Optimal, leaveOpen: true)) brotli.Write(bytes);
        return Convert.ToBase64String(ms.ToArray());
    }

    private uint[] Unpack(string packed)
    {
        var cel = NewCel();
        if (string.IsNullOrEmpty(packed)) return cel;
        try
        {
            using var input = new MemoryStream(Convert.FromBase64String(packed));
            using var brotli = new BrotliStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            brotli.CopyTo(output);
            var bytes = output.ToArray();
            Buffer.BlockCopy(bytes, 0, cel, 0, Math.Min(bytes.Length, cel.Length * 4));
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException) { }
        return cel;
    }
}

/// <summary>Layers and frames as they were (for undoing a change to them).</summary>
public sealed record PixelSnapshot(List<(string Name, bool Visible, double Opacity)> Layers, List<List<uint[]>> Frames);

/// <summary>Undo and redo: each step knows how to go back and forward.</summary>
public sealed class PixelHistory
{
    private readonly List<(string What, Action Undo, Action Redo)> _done = [];
    private readonly List<(string What, Action Undo, Action Redo)> _undone = [];
    private const int Max = 100;

    public bool CanUndo => _done.Count > 0;
    public bool CanRedo => _undone.Count > 0;
    public string? UndoText => _done.Count > 0 ? _done[^1].What : null;
    public string? RedoText => _undone.Count > 0 ? _undone[^1].What : null;
    public event Action? Changed;

    public void Push(string what, Action undo, Action redo)
    {
        _done.Add((what, undo, redo));
        if (_done.Count > Max) _done.RemoveAt(0);
        _undone.Clear();
        Changed?.Invoke();
    }

    /// <summary>A cel changed: its pixels before and after.</summary>
    public void PushCel(string what, uint[] cel, uint[] before)
    {
        var after = (uint[])cel.Clone();
        if (before.AsSpan().SequenceEqual(after)) return;
        Push(what, () => Array.Copy(before, cel, cel.Length), () => Array.Copy(after, cel, cel.Length));
    }

    public bool Undo()
    {
        if (_done.Count == 0) return false;
        var step = _done[^1];
        _done.RemoveAt(_done.Count - 1);
        step.Undo();
        _undone.Add(step);
        Changed?.Invoke();
        return true;
    }

    public bool Redo()
    {
        if (_undone.Count == 0) return false;
        var step = _undone[^1];
        _undone.RemoveAt(_undone.Count - 1);
        step.Redo();
        _done.Add(step);
        Changed?.Invoke();
        return true;
    }

    public void Clear()
    {
        _done.Clear();
        _undone.Clear();
        Changed?.Invoke();
    }
}

/// <summary>Colours as text, pixels as pictures, and the files a sprite can be saved as.</summary>
public static class PixelRender
{
    public static uint Parse(string? hex, uint fallback = 0xFF000000)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        var h = hex.Trim().TrimStart('#');
        if (h.Length == 3) h = string.Concat(h.Select(c => $"{c}{c}"));
        if (h.Length == 6) h = "FF" + h;
        return h.Length == 8 && uint.TryParse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : fallback;
    }

    /// <summary>"#RRGGBB" (or "#AARRGGBB" when not opaque).</summary>
    public static string Hex(uint color) => color >> 24 == 0xFF ? $"#{color & 0xFFFFFF:X6}" : $"#{color:X8}";

    public static Color ToColor(uint c) => Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c);
    public static uint FromColor(Color c) => ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;

    public static BitmapSource Bitmap(uint[] pixels, int width, int height, int scale = 1)
    {
        scale = Math.Max(1, scale);
        var big = scale == 1 ? pixels : Scale(pixels, width, height, scale);
        var bmp = BitmapSource.Create(width * scale, height * scale, 96, 96, PixelFormats.Bgra32, null, big, width * scale * 4);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>Each pixel as a scale × scale block (crisp, no smoothing).</summary>
    public static uint[] Scale(uint[] pixels, int width, int height, int scale)
    {
        var big = new uint[width * scale * height * scale];
        for (int y = 0; y < height * scale; y++)
            for (int x = 0; x < width * scale; x++)
                big[y * width * scale + x] = pixels[(y / scale) * width + x / scale];
        return big;
    }

    public static byte[] Png(BitmapSource bitmap)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    /// <summary>A frame as a PNG, each pixel scale × scale.</summary>
    public static byte[] FramePng(PixelDoc doc, int frame, int scale) => Png(Bitmap(doc.Composite(frame), doc.Width, doc.Height, scale));

    /// <summary>The gallery's picture: the first frame, scaled up to about 128 px.</summary>
    public static byte[] Thumb(PixelDoc doc) => FramePng(doc, 0, Math.Max(1, 128 / Math.Max(doc.Width, doc.Height)));

    /// <summary>All frames side by side (in rows of <paramref name="columns"/>; 0 = one row), each pixel scale × scale.</summary>
    public static byte[] SheetPng(PixelDoc doc, int scale, int columns = 0)
    {
        int n = doc.Frames.Count, cols = columns <= 0 ? n : Math.Min(columns, n), rows = (n + cols - 1) / cols;
        int w = doc.Width, h = doc.Height;
        var sheet = new uint[w * cols * h * rows];
        for (int f = 0; f < n; f++)
        {
            var px = doc.Composite(f);
            int ox = f % cols * w, oy = f / cols * h;
            for (int y = 0; y < h; y++) Array.Copy(px, y * w, sheet, (oy + y) * w * cols + ox, w);
        }
        return Png(Bitmap(sheet, w * cols, h * rows, scale));
    }

    /// <summary>An animated GIF of the frames (looping), each pixel scale × scale. Colours past 255 take the nearest of those
    /// kept; see-through pixels stay see-through.</summary>
    public static byte[] Gif(PixelDoc doc, int fps, int scale)
    {
        scale = Math.Max(1, scale);
        var frames = Enumerable.Range(0, doc.Frames.Count).Select(doc.Composite).ToList();
        // the palette: index 0 = see-through, then the colours in the order they're met
        var colors = new List<uint>();
        var index = new Dictionary<uint, byte>();
        foreach (var f in frames)
            foreach (var p in f)
            {
                if (p >> 24 < 128) continue;
                var opaque = p | 0xFF000000;
                if (index.ContainsKey(opaque) || colors.Count >= 255) continue;
                index[opaque] = (byte)(colors.Count + 1);
                colors.Add(opaque);
            }
        byte IndexOf(uint p)
        {
            if (p >> 24 < 128) return 0;
            var opaque = p | 0xFF000000;
            if (index.TryGetValue(opaque, out var i)) return i;
            // past 255 colours: the nearest one kept
            int best = 1, bestD = int.MaxValue;
            for (int c = 0; c < colors.Count; c++)
            {
                int dr = (int)((opaque >> 16) & 0xFF) - (int)((colors[c] >> 16) & 0xFF), dg = (int)((opaque >> 8) & 0xFF) - (int)((colors[c] >> 8) & 0xFF),
                    db = (int)(opaque & 0xFF) - (int)(colors[c] & 0xFF);
                int d = dr * dr + dg * dg + db * db;
                if (d < bestD) { bestD = d; best = c + 1; }
            }
            index[opaque] = (byte)best;
            return (byte)best;
        }
        int w = doc.Width * scale, h = doc.Height * scale;
        using var ms = new MemoryStream();
        void U16(int v) { ms.WriteByte((byte)v); ms.WriteByte((byte)(v >> 8)); }
        ms.Write("GIF89a"u8);
        U16(w);
        U16(h);
        ms.WriteByte(0xF7); // global colour table, 8 bits, 256 entries
        ms.WriteByte(0);    // background = see-through
        ms.WriteByte(0);
        for (int c = 0; c < 256; c++)
        {
            uint col = c == 0 || c > colors.Count ? 0 : colors[c - 1];
            ms.WriteByte((byte)(col >> 16));
            ms.WriteByte((byte)(col >> 8));
            ms.WriteByte((byte)col);
        }
        // loop for ever
        ms.Write([0x21, 0xFF, 0x0B]);
        ms.Write("NETSCAPE2.0"u8);
        ms.Write([0x03, 0x01, 0x00, 0x00, 0x00]);
        int delay = Math.Max(2, (int)Math.Round(100.0 / Math.Clamp(fps, 1, 50)));
        foreach (var f in frames)
        {
            var big = scale == 1 ? f : Scale(f, doc.Width, doc.Height, scale);
            ms.Write([0x21, 0xF9, 0x04, 0x09]); // disposal 2 (clear), see-through on
            U16(delay);
            ms.WriteByte(0);
            ms.WriteByte(0);
            ms.WriteByte(0x2C);
            U16(0);
            U16(0);
            U16(w);
            U16(h);
            ms.WriteByte(0);
            var indices = new byte[big.Length];
            for (int i = 0; i < big.Length; i++) indices[i] = IndexOf(big[i]);
            ms.WriteByte(8);
            WriteSubBlocks(ms, Lzw(indices, 8));
        }
        ms.WriteByte(0x3B);
        return ms.ToArray();
    }

    private static void WriteSubBlocks(Stream s, byte[] data)
    {
        for (int i = 0; i < data.Length; i += 255)
        {
            int n = Math.Min(255, data.Length - i);
            s.WriteByte((byte)n);
            s.Write(data, i, n);
        }
        s.WriteByte(0);
    }

    /// <summary>GIF's LZW (variable code size up to 12 bits, a clear code when the table fills).</summary>
    private static byte[] Lzw(byte[] indices, int minCodeSize)
    {
        int clear = 1 << minCodeSize, end = clear + 1;
        var output = new List<byte>();
        int bitBuffer = 0, bitCount = 0;
        void Emit(int code, int size)
        {
            bitBuffer |= code << bitCount;
            bitCount += size;
            while (bitCount >= 8)
            {
                output.Add((byte)bitBuffer);
                bitBuffer >>= 8;
                bitCount -= 8;
            }
        }
        var table = new Dictionary<int, int>();
        int next = end + 1, size = minCodeSize + 1;
        Emit(clear, size);
        if (indices.Length == 0)
        {
            Emit(end, size);
            if (bitCount > 0) output.Add((byte)bitBuffer);
            return output.ToArray();
        }
        int prefix = indices[0];
        for (int i = 1; i < indices.Length; i++)
        {
            int k = indices[i];
            int key = (prefix << 8) | k;
            if (table.TryGetValue(key, out var code))
            {
                prefix = code;
                continue;
            }
            Emit(prefix, size);
            if (next < 4096)
            {
                table[key] = next++;
                if (next > (1 << size) && size < 12) size++;
            }
            else
            {
                Emit(clear, size);
                table.Clear();
                next = end + 1;
                size = minCodeSize + 1;
            }
            prefix = k;
        }
        Emit(prefix, size);
        Emit(end, size);
        if (bitCount > 0) output.Add((byte)bitBuffer);
        return output.ToArray();
    }

    /// <summary>A colour from hue (0–360), saturation and value (0–1).</summary>
    public static uint FromHsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360;
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };
        uint B(double d) => (uint)Math.Round((d + m) * 255);
        return 0xFF000000 | (B(r) << 16) | (B(g) << 8) | B(b);
    }

    public static (double H, double S, double V) ToHsv(uint color)
    {
        double r = ((color >> 16) & 0xFF) / 255.0, g = ((color >> 8) & 0xFF) / 255.0, b = (color & 0xFF) / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = d == 0 ? 0 : max == r ? 60 * (((g - b) / d) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        return ((h + 360) % 360, max == 0 ? 0 : d / max, max);
    }
}
