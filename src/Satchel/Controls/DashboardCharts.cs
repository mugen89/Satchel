using System.Collections;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Satchel.Services;

namespace Satchel.Controls;

/// <summary>
/// One thin bar split into shares (1.5.1: what each kind of subscription costs a month). The slices keep their fixed colour
/// slots; hovering a piece names it.
/// </summary>
public sealed class ShareStrip : FrameworkElement
{
    public static readonly DependencyProperty SlicesProperty = DependencyProperty.Register(nameof(Slices), typeof(IEnumerable), typeof(ShareStrip),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnSlicesChanged));
    /// <summary><see cref="ChartSlice"/>s, biggest first.</summary>
    public IEnumerable? Slices { get => (IEnumerable?)GetValue(SlicesProperty); set => SetValue(SlicesProperty, value); }

    private const double Thickness = 8, Gap = 2;
    private int _hovered = -1;

    public ShareStrip()
    {
        SnapsToDevicePixels = true;
        ThemeState.Instance.PropertyChanged += (_, _) => InvalidateVisual();
        MouseMove += (_, e) => Hover(e.GetPosition(this));
        MouseLeave += (_, _) => Hover(null);
    }

    private static void OnSlicesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var strip = (ShareStrip)d;
        if (e.OldValue is System.Collections.Specialized.INotifyCollectionChanged o) o.CollectionChanged -= strip.OnCollection;
        if (e.NewValue is System.Collections.Specialized.INotifyCollectionChanged n) n.CollectionChanged += strip.OnCollection;
    }

    private void OnCollection(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => InvalidateVisual();

    protected override Size MeasureOverride(Size availableSize) => new(0, Thickness);

    /// <summary>Each slice's left edge and width.</summary>
    private List<(ChartSlice Slice, double X, double W)> Layout()
    {
        var slices = Slices?.OfType<ChartSlice>().Where(s => s.Value > 0).ToList() ?? [];
        var list = new List<(ChartSlice, double, double)>();
        double total = slices.Sum(s => s.Value), width = ActualWidth - Gap * Math.Max(0, slices.Count - 1);
        if (total <= 0 || width <= 0) return list;
        double x = 0;
        foreach (var s in slices)
        {
            double w = Math.Max(3, width * s.Value / total);
            list.Add((s, x, w));
            x += w + Gap;
        }
        return list;
    }

    private void Hover(Point? p)
    {
        int index = -1;
        if (p is { } at)
        {
            var parts = Layout();
            index = parts.FindIndex(s => at.X >= s.X - Gap / 2 && at.X <= s.X + s.W + Gap / 2);
            if (index >= 0) ToolTip = $"{parts[index].Slice.Label} · {parts[index].Slice.ValueText}";
        }
        if (index < 0) ToolTip = null;
        if (index == _hovered) return;
        _hovered = index;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, Thickness));
        var parts = Layout();
        if (parts.Count == 0)
        {
            dc.DrawRoundedRectangle(ChartPalette.Resource("SegmentBrush") ?? Brushes.LightGray, null, new Rect(0, 0, ActualWidth, Thickness), Thickness / 2, Thickness / 2);
            return;
        }
        for (int i = 0; i < parts.Count; i++)
        {
            var (slice, x, w) = parts[i];
            var r = new Rect(x, i == _hovered ? -1 : 0, Math.Min(w, Math.Max(0, ActualWidth - x)), i == _hovered ? Thickness + 2 : Thickness);
            dc.DrawRoundedRectangle(slice.Brush, null, r, 3, 3);
        }
    }
}

/// <summary>A day in <see cref="DueStrip"/>: what goes out that day (in your currency), how many payments, a label under the bar ("" = none).</summary>
public sealed record DueDay(DateTime Date, decimal Amount, int Count, string Label, string Tip)
{
    public bool IsToday => Date.Date == DateTime.Today;
}

/// <summary>
/// The days ahead side by side (1.5.2, the dashboard's Upcoming bills): a bar on each day something is due, as tall as what
/// goes out that day; hovering a day lists what's due.
/// </summary>
public sealed class DueStrip : ChartBase
{
    public static readonly DependencyProperty DaysProperty = DependencyProperty.Register(nameof(Days), typeof(IEnumerable), typeof(DueStrip),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnDaysChanged));
    /// <summary><see cref="DueDay"/>s, the first day first.</summary>
    public IEnumerable? Days { get => (IEnumerable?)GetValue(DaysProperty); set => SetValue(DaysProperty, value); }

    private const double BarArea = 34, LabelGap = 4, LabelHeight = 14;
    private int _hovered = -1;

    public DueStrip()
    {
        MouseMove += (_, e) => Pick(e.GetPosition(this).X);
        MouseLeave += (_, _) => Pick(null);
    }

    private static void OnDaysChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var strip = (DueStrip)d;
        if (e.OldValue is System.Collections.Specialized.INotifyCollectionChanged o) o.CollectionChanged -= strip.OnCollection;
        if (e.NewValue is System.Collections.Specialized.INotifyCollectionChanged n) n.CollectionChanged += strip.OnCollection;
    }

    private void OnCollection(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        _hovered = -1;
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => new(0, BarArea + LabelGap + LabelHeight);

    private List<DueDay> List() => Days?.OfType<DueDay>().ToList() ?? [];

    private void Pick(double? x)
    {
        var days = List();
        int index = x is { } at && days.Count > 0 && ActualWidth > 0 ? Math.Clamp((int)(at / (ActualWidth / days.Count)), 0, days.Count - 1) : -1;
        ToolTip = index >= 0 ? days[index].Tip : null;
        if (index == _hovered) return;
        _hovered = index;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, BarArea + LabelGap + LabelHeight));
        var days = List();
        if (days.Count == 0 || w <= 0) return;
        double cw = w / days.Count, bw = Math.Clamp(cw * 0.62, 3, 22);
        double max = (double)Math.Max(0.01m, days.Max(d => d.Amount));
        var accent = ChartPalette.Resource("AccentBrush") ?? Brushes.Teal;
        var hover = ChartPalette.Resource("SegmentBrush") ?? Brushes.WhiteSmoke;
        var empty = ChartPalette.Resource("StrokeBrush") ?? Brushes.LightGray;
        for (int i = 0; i < days.Count; i++)
        {
            var day = days[i];
            double cx = cw * i + cw / 2;
            if (i == _hovered) dc.DrawRoundedRectangle(hover, null, new Rect(cw * i + 1, 0, Math.Max(1, cw - 2), BarArea + 2), 4, 4);
            if (day.Count > 0)
            {
                // Square-root scale: rent next to a 10 € subscription still leaves the small one a visible bar.
                double h = Math.Max(7, BarArea * Math.Sqrt((double)day.Amount / max));
                dc.PushOpacity(i == _hovered || _hovered < 0 ? 1 : 0.75);
                dc.DrawRoundedRectangle(accent, null, new Rect(cx - bw / 2, BarArea - h, bw, h), Math.Min(3, bw / 2), Math.Min(3, bw / 2));
                dc.Pop();
            }
            else dc.DrawRoundedRectangle(empty, null, new Rect(cx - bw / 2, BarArea - 2, bw, 2), 1, 1);
            if (day.Label.Length == 0) continue;
            var text = Text(day.Label, 10.5, day.IsToday ? accent : MutedBrush, bold: day.IsToday);
            double x = Math.Clamp(cx - text.Width / 2, 0, Math.Max(0, w - text.Width));
            dc.DrawText(text, new Point(x, BarArea + LabelGap));
        }
    }
}

/// <summary>A note on a board, for <see cref="BoardMiniMap"/>.</summary>
public sealed record MiniNote(int Id, double X, double Y, double W, double H, string Color, bool IsImage);

/// <summary>A string between two notes, for <see cref="BoardMiniMap"/>.</summary>
public sealed record MiniLink(int From, int To, string Color);

/// <summary>
/// A board in miniature (1.5.1, the dashboard's Boards widget): every note where it sits, in its colour, with the strings
/// between them — on cork for a corkboard.
/// </summary>
public sealed class BoardMiniMap : FrameworkElement
{
    public static readonly DependencyProperty NotesProperty = DependencyProperty.Register(nameof(Notes), typeof(IEnumerable), typeof(BoardMiniMap),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public IEnumerable? Notes { get => (IEnumerable?)GetValue(NotesProperty); set => SetValue(NotesProperty, value); }

    public static readonly DependencyProperty LinksProperty = DependencyProperty.Register(nameof(Links), typeof(IEnumerable), typeof(BoardMiniMap),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public IEnumerable? Links { get => (IEnumerable?)GetValue(LinksProperty); set => SetValue(LinksProperty, value); }

    public static readonly DependencyProperty IsCorkProperty = DependencyProperty.Register(nameof(IsCork), typeof(bool), typeof(BoardMiniMap),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public bool IsCork { get => (bool)GetValue(IsCorkProperty); set => SetValue(IsCorkProperty, value); }

    public BoardMiniMap()
    {
        SnapsToDevicePixels = true;
        Cursor = Cursors.Hand;
        ThemeState.Instance.PropertyChanged += (_, _) => InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => new(0, 0);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 8 || h < 8) return;
        var frame = new Rect(0, 0, w, h);
        var stroke = ChartPalette.Resource("StrokeBrush") ?? Brushes.LightGray;
        if (IsCork) dc.DrawRoundedRectangle(CorkTexture.Cork, new Pen(CorkTexture.Wood, 2), frame, 6, 6);
        else
        {
            dc.DrawRoundedRectangle(ChartPalette.Resource("InputBrush") ?? Brushes.WhiteSmoke, new Pen(stroke, 1), frame, 6, 6);
            // the board's dots, faintly
            var dot = ChartPalette.Resource("TextFaintBrush") ?? Brushes.Gray;
            dc.PushOpacity(0.35);
            for (double y = 9; y < h - 4; y += 12)
                for (double x = 9; x < w - 4; x += 12)
                    dc.DrawRectangle(dot, null, new Rect(x, y, 1, 1));
            dc.Pop();
        }
        var notes = Notes?.OfType<MiniNote>().ToList() ?? [];
        if (notes.Count == 0) return;
        // Fit every note into the frame (with a margin), keeping the board's proportions.
        double minX = notes.Min(n => n.X), minY = notes.Min(n => n.Y);
        double maxX = notes.Max(n => n.X + Math.Max(20, n.W)), maxY = notes.Max(n => n.Y + Math.Max(20, n.H));
        const double pad = 10;
        double bw = Math.Max(400, maxX - minX), bh = Math.Max(260, maxY - minY);
        double scale = Math.Min((w - 2 * pad) / bw, (h - 2 * pad) / bh);
        double ox = pad + ((w - 2 * pad) - (maxX - minX) * scale) / 2, oy = pad + ((h - 2 * pad) - (maxY - minY) * scale) / 2;
        Rect Place(MiniNote n) => new(ox + (n.X - minX) * scale, oy + (n.Y - minY) * scale, Math.Max(3, n.W * scale), Math.Max(3, n.H * scale));
        dc.PushClip(new RectangleGeometry(frame, 6, 6));
        var byId = notes.ToDictionary(n => n.Id);
        foreach (var link in Links?.OfType<MiniLink>() ?? [])
        {
            if (!byId.TryGetValue(link.From, out var a) || !byId.TryGetValue(link.To, out var b)) continue;
            var ra = Place(a);
            var rb = Place(b);
            var color = link.Color.Length > 0 ? ThemeBrushes.Tag(link.Color) : IsCork ? ThemeBrushes.Tag("red") : (ChartPalette.Resource("TextMutedBrush") ?? Brushes.Gray);
            Point pa = IsCork ? new Point(ra.X + ra.Width / 2, ra.Y + 2) : new Point(ra.X + ra.Width / 2, ra.Y + ra.Height / 2);
            Point pb = IsCork ? new Point(rb.X + rb.Width / 2, rb.Y + 2) : new Point(rb.X + rb.Width / 2, rb.Y + rb.Height / 2);
            dc.DrawLine(new Pen(color, 1.2), pa, pb);
        }
        var edge = new Pen(new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)), 0.8);
        edge.Freeze();
        foreach (var n in notes)
        {
            var r = Place(n);
            Brush fill = n.IsImage ? (ChartPalette.Resource("SegmentBrush") ?? Brushes.Gainsboro) : ThemeBrushes.Sticky(n.Color);
            dc.DrawRoundedRectangle(fill, edge, r, 1.5, 1.5);
            if (IsCork && r.Width > 6) dc.DrawEllipse(ThemeBrushes.Tag("red"), null, new Point(r.X + r.Width / 2, r.Y + 2), 1.6, 1.6);
        }
        dc.Pop();
    }
}
