using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.Controls;

/// <summary>A buy or a sale drawn on a price chart.</summary>
public sealed record ChartMarker(DateTime At, double Price, bool IsBuy, string Text);

/// <summary>
/// A price over time: green when it ended higher than it started, red when lower, a dashed line at the start, your target
/// as a dashed line, your buys (filled) and sales (rings) as dots, and a hover line with the price and the change.
/// Points are spaced evenly, so nights and weekends leave no gaps.
/// </summary>
public sealed class PriceChart : ChartBase
{
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(nameof(Points), typeof(IEnumerable), typeof(PriceChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnItemsChanged));
    public IEnumerable? Points { get => (IEnumerable?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }

    public static readonly DependencyProperty MarkersProperty = DependencyProperty.Register(nameof(Markers), typeof(IEnumerable), typeof(PriceChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnItemsChanged));
    public IEnumerable? Markers { get => (IEnumerable?)GetValue(MarkersProperty); set => SetValue(MarkersProperty, value); }

    public static readonly DependencyProperty CurrencyProperty = DependencyProperty.Register(nameof(Currency), typeof(string), typeof(PriceChart),
        new FrameworkPropertyMetadata("USD", FrameworkPropertyMetadataOptions.AffectsRender));
    public string Currency { get => (string)GetValue(CurrencyProperty); set => SetValue(CurrencyProperty, value); }

    public static readonly DependencyProperty TargetProperty = DependencyProperty.Register(nameof(Target), typeof(double), typeof(PriceChart),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>Your target price (NaN = none).</summary>
    public double Target { get => (double)GetValue(TargetProperty); set => SetValue(TargetProperty, value); }

    public static readonly DependencyProperty IntradayProperty = DependencyProperty.Register(nameof(Intraday), typeof(bool), typeof(PriceChart),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>Times under the chart instead of days.</summary>
    public bool Intraday { get => (bool)GetValue(IntradayProperty); set => SetValue(IntradayProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var pts = Points?.OfType<PricePoint>().ToList() ?? [];
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (w < 80 || h < 60) return;
        if (pts.Count < 2)
        {
            var hint = Text("No prices for this range yet.", 12, MutedBrush);
            dc.DrawText(hint, new Point((w - hint.Width) / 2, (h - hint.Height) / 2));
            return;
        }
        double lo = pts.Min(p => p.Close), hi = pts.Max(p => p.Close);
        double first = pts[0].Close, last = pts[^1].Close;
        // Your buys and sales in the range are inside the plot too.
        var markers = Markers?.OfType<ChartMarker>().Where(m => m.Price > 0 && Nearest(pts, m.At) >= 0).ToList() ?? [];
        foreach (var m in markers) { lo = Math.Min(lo, m.Price); hi = Math.Max(hi, m.Price); }
        // The target joins the range when it's near; far away it's an arrow label instead.
        bool targetIn = !double.IsNaN(Target) && Target > 0 && Target >= lo - (hi - lo) * 0.35 && Target <= hi + (hi - lo) * 0.35;
        if (targetIn) { lo = Math.Min(lo, Target); hi = Math.Max(hi, Target); }
        double pad = Math.Max((hi - lo) * 0.08, Math.Abs(hi) * 0.002 + 1e-9);
        lo -= pad;
        hi += pad;
        var ticks = new[] { lo + (hi - lo) * 0.1, (lo + hi) / 2, hi - (hi - lo) * 0.1 };
        var tickTexts = ticks.Select(t => Text(Short(t), 10.5, MutedBrush)).ToList();
        double left = tickTexts.Max(t => t.Width) + 10, right = 10, top = 12, bottom = 22;
        double plotW = w - left - right, plotH = h - top - bottom;
        double X(int i) => left + plotW * i / (pts.Count - 1);
        double Y(double v) => top + plotH * (hi - v) / (hi - lo);

        var grid = new Pen(GridBrush, 1);
        for (int i = 0; i < ticks.Length; i++)
        {
            double y = Math.Round(Y(ticks[i])) + 0.5;
            dc.DrawLine(grid, new Point(left, y), new Point(w - right, y));
            dc.DrawText(tickTexts[i], new Point(left - tickTexts[i].Width - 6, y - tickTexts[i].Height / 2));
        }
        bool up = last >= first;
        var lineBrush = ChartPalette.Resource(up ? "SuccessBrush" : "DangerBrush") ?? (up ? Brushes.Green : Brushes.Red);
        // where it started
        double startY = Math.Round(Y(first)) + 0.5;
        dc.DrawLine(new Pen(MutedBrush, 1) { DashStyle = new DashStyle([2, 4], 0) }, new Point(left, startY), new Point(w - right, startY));

        var line = new StreamGeometry();
        var area = new StreamGeometry();
        using (var c = line.Open())
        using (var a = area.Open())
        {
            c.BeginFigure(new Point(X(0), Y(pts[0].Close)), false, false);
            a.BeginFigure(new Point(X(0), top + plotH), true, true);
            a.LineTo(new Point(X(0), Y(pts[0].Close)), false, false);
            for (int i = 1; i < pts.Count; i++)
            {
                c.LineTo(new Point(X(i), Y(pts[i].Close)), true, true);
                a.LineTo(new Point(X(i), Y(pts[i].Close)), false, false);
            }
            a.LineTo(new Point(X(pts.Count - 1), top + plotH), false, false);
        }
        line.Freeze();
        area.Freeze();
        var wash = lineBrush.Clone();
        wash.Opacity = 0.10;
        dc.DrawGeometry(wash, null, area);
        dc.DrawGeometry(null, new Pen(lineBrush, 1.8) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, line);
        dc.DrawEllipse(lineBrush, new Pen(SurfaceBrush, 2), new Point(X(pts.Count - 1), Y(last)), 4, 4);

        // your target
        var accent = ChartPalette.Resource("AccentBrush") ?? Brushes.Teal;
        if (!double.IsNaN(Target) && Target > 0)
        {
            if (targetIn)
            {
                double ty = Math.Round(Y(Target)) + 0.5;
                dc.DrawLine(new Pen(accent, 1.2) { DashStyle = new DashStyle([5, 4], 0) }, new Point(left, ty), new Point(w - right, ty));
                var label = Text($"your target {Short(Target)}", 10, accent);
                dc.DrawText(label, new Point(w - right - label.Width - 2, ty - label.Height - 1));
            }
            else
            {
                var label = Text($"your target {Short(Target)} {(Target > hi ? "↑" : "↓")}", 10, accent);
                dc.DrawText(label, new Point(w - right - label.Width - 2, Target > hi ? top - 2 : top + plotH - label.Height - 2));
            }
        }

        // your buys and sales, at the nearest point in time
        var placed = new List<(Point At, ChartMarker Marker)>();
        foreach (var m in markers)
        {
            int idx = Nearest(pts, m.At);
            if (idx < 0) continue;
            var at = new Point(X(idx), Y(Math.Clamp(m.Price, lo, hi)));
            var fill = m.IsBuy ? accent : SurfaceBrush;
            var ring = new Pen(m.IsBuy ? SurfaceBrush : ChartPalette.Resource("WarningBrush") ?? Brushes.Orange, m.IsBuy ? 1.5 : 2);
            dc.DrawEllipse(fill, ring, at, 4.5, 4.5);
            placed.Add((at, m));
        }

        // dates or times under the chart: first, a few between, last
        int labels = Math.Max(2, Math.Min(6, (int)(plotW / 110)));
        double lastRight = -1;
        for (int k = 0; k < labels; k++)
        {
            int i = (int)Math.Round((pts.Count - 1) * k / (double)(labels - 1));
            var text = Text(DateLabel(pts[i].At, pts), 10.5, MutedBrush);
            double x = Math.Clamp(X(i) - text.Width / 2, left - 4, w - text.Width);
            if (x < lastRight + 8) continue;
            dc.DrawText(text, new Point(x, h - bottom + 5));
            lastRight = x + text.Width;
        }

        if (Hover is { } hp && hp.X >= left - 4)
        {
            var near = placed.Where(p => (p.At - hp).Length < 9).Select(p => p.Marker).FirstOrDefault();
            int n = Math.Clamp((int)Math.Round((hp.X - left) / plotW * (pts.Count - 1)), 0, pts.Count - 1);
            var pt = new Point(X(n), Y(pts[n].Close));
            dc.DrawLine(grid, new Point(pt.X, top), new Point(pt.X, top + plotH));
            dc.DrawEllipse(lineBrush, new Pen(SurfaceBrush, 2), pt, 4.5, 4.5);
            var change = first > 0 ? pts[n].Close / first - 1 : 0;
            var title = (Intraday ? pts[n].At.ToString("ddd d MMM, HH:mm", CultureInfo.CurrentCulture) : Core.Format.Date(pts[n].At)) + (near != null ? " · " + near.Text : "");
            DrawTooltip(dc, pt, title, $"{StockFormat.Price(pts[n].Close, Currency)}   ({StockFormat.Pct(change)})");
        }
    }

    private static int Nearest(List<PricePoint> pts, DateTime at)
    {
        if (at < pts[0].At.AddDays(-1) || at > pts[^1].At.AddDays(1)) return -1;
        int best = 0;
        double bestGap = double.MaxValue;
        for (int i = 0; i < pts.Count; i++)
        {
            var gap = Math.Abs((pts[i].At - at).TotalMinutes);
            if (gap < bestGap) { bestGap = gap; best = i; }
        }
        return best;
    }

    private string DateLabel(DateTime at, List<PricePoint> pts)
    {
        var span = pts[^1].At - pts[0].At;
        if (Intraday) return span.TotalHours <= 30 ? at.ToString("HH:mm", CultureInfo.CurrentCulture) : at.ToString("ddd HH:mm", CultureInfo.CurrentCulture);
        return span.TotalDays > 400 ? at.ToString("MMM yyyy", CultureInfo.CurrentCulture) : at.ToString("d MMM", CultureInfo.CurrentCulture);
    }

    private string Short(double v) => StockFormat.Price(v, Currency);
}

/// <summary>
/// A portfolio's value over time (the accent line) against the money put in (a dashed line): the space between them is what
/// it made or lost.
/// </summary>
public sealed class ValueChart : ChartBase
{
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(nameof(Points), typeof(IEnumerable), typeof(ValueChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnItemsChanged));
    public IEnumerable? Points { get => (IEnumerable?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }

    public static readonly DependencyProperty CurrencyProperty = DependencyProperty.Register(nameof(Currency), typeof(string), typeof(ValueChart),
        new FrameworkPropertyMetadata("EUR", FrameworkPropertyMetadataOptions.AffectsRender));
    public string Currency { get => (string)GetValue(CurrencyProperty); set => SetValue(CurrencyProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var pts = Points?.OfType<ValuePoint>().ToList() ?? [];
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (w < 80 || h < 60) return;
        if (pts.Count < 2)
        {
            var hint = Text("The line starts with your first trade.", 12, MutedBrush);
            dc.DrawText(hint, new Point((w - hint.Width) / 2, (h - hint.Height) / 2));
            return;
        }
        double lo = (double)Math.Min(pts.Min(p => p.Value), pts.Min(p => p.Invested));
        double hi = (double)Math.Max(pts.Max(p => p.Value), pts.Max(p => p.Invested));
        if (lo > 0 && lo < hi * 0.35) lo = 0;
        double pad = Math.Max((hi - lo) * 0.08, Math.Abs(hi) * 0.01 + 1);
        // Nothing below zero when nothing is negative.
        double floor = pts.All(p => p.Value >= 0 && p.Invested >= 0) ? 0 : double.MinValue;
        lo = Math.Max(floor, lo - pad);
        hi += pad;
        var ticks = new[] { lo + (hi - lo) * 0.1, (lo + hi) / 2, hi - (hi - lo) * 0.1 };
        var tickTexts = ticks.Select(t => Text(Amounts.Format((decimal)Math.Round(t, 0), Currency), 10.5, MutedBrush)).ToList();
        double left = tickTexts.Max(t => t.Width) + 10, right = 10, top = 12, bottom = 22;
        double plotW = w - left - right, plotH = h - top - bottom;
        double X(int i) => left + plotW * i / (pts.Count - 1);
        double Y(double v) => top + plotH * (hi - v) / (hi - lo);
        var grid = new Pen(GridBrush, 1);
        for (int i = 0; i < ticks.Length; i++)
        {
            double y = Math.Round(Y(ticks[i])) + 0.5;
            dc.DrawLine(grid, new Point(left, y), new Point(w - right, y));
            dc.DrawText(tickTexts[i], new Point(left - tickTexts[i].Width - 6, y - tickTexts[i].Height / 2));
        }
        var accent = ChartPalette.Resource("AccentBrush") ?? Brushes.Teal;
        // money put in: a step line (it changes on the days money went in or out)
        var invested = new StreamGeometry();
        using (var c = invested.Open())
        {
            c.BeginFigure(new Point(X(0), Y((double)pts[0].Invested)), false, false);
            for (int i = 1; i < pts.Count; i++)
            {
                c.LineTo(new Point(X(i), Y((double)pts[i - 1].Invested)), true, false);
                c.LineTo(new Point(X(i), Y((double)pts[i].Invested)), true, false);
            }
        }
        invested.Freeze();
        dc.DrawGeometry(null, new Pen(MutedBrush, 1.4) { DashStyle = new DashStyle([4, 3], 0) }, invested);
        var line = new StreamGeometry();
        var area = new StreamGeometry();
        using (var c = line.Open())
        using (var a = area.Open())
        {
            c.BeginFigure(new Point(X(0), Y((double)pts[0].Value)), false, false);
            a.BeginFigure(new Point(X(0), top + plotH), true, true);
            a.LineTo(new Point(X(0), Y((double)pts[0].Value)), false, false);
            for (int i = 1; i < pts.Count; i++)
            {
                c.LineTo(new Point(X(i), Y((double)pts[i].Value)), true, true);
                a.LineTo(new Point(X(i), Y((double)pts[i].Value)), false, false);
            }
            a.LineTo(new Point(X(pts.Count - 1), top + plotH), false, false);
        }
        line.Freeze();
        area.Freeze();
        var wash = accent.Clone();
        wash.Opacity = 0.10;
        dc.DrawGeometry(wash, null, area);
        dc.DrawGeometry(null, new Pen(accent, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, line);
        dc.DrawEllipse(accent, new Pen(SurfaceBrush, 2), new Point(X(pts.Count - 1), Y((double)pts[^1].Value)), 4.5, 4.5);

        var span = pts[^1].Date - pts[0].Date;
        int labels = Math.Max(2, Math.Min(6, (int)(plotW / 110)));
        double lastRight = -1;
        for (int k = 0; k < labels; k++)
        {
            int i = (int)Math.Round((pts.Count - 1) * k / (double)(labels - 1));
            var text = Text(pts[i].Date.ToString(span.TotalDays > 400 ? "MMM yyyy" : "d MMM", CultureInfo.CurrentCulture), 10.5, MutedBrush);
            double x = Math.Clamp(X(i) - text.Width / 2, left - 4, w - text.Width);
            if (x < lastRight + 8) continue;
            dc.DrawText(text, new Point(x, h - bottom + 5));
            lastRight = x + text.Width;
        }

        if (Hover is { } hp && hp.X >= left - 4)
        {
            int n = Math.Clamp((int)Math.Round((hp.X - left) / plotW * (pts.Count - 1)), 0, pts.Count - 1);
            var pt = new Point(X(n), Y((double)pts[n].Value));
            dc.DrawLine(grid, new Point(pt.X, top), new Point(pt.X, top + plotH));
            dc.DrawEllipse(accent, new Pen(SurfaceBrush, 2), pt, 4.5, 4.5);
            var p = pts[n];
            var made = p.Value - p.Invested;
            DrawTooltip(dc, pt, $"{Core.Format.Date(p.Date)} · put in {Amounts.Format(p.Invested, Currency)}",
                $"{Amounts.Exact(p.Value, Currency)}   ({Amounts.Signed(made, Currency)})");
        }
    }
}

/// <summary>A small line of recent prices: green when it ended higher, red when lower. No axes.</summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(nameof(Values), typeof(IEnumerable), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public IEnumerable? Values { get => (IEnumerable?)GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }

    public Sparkline()
    {
        SnapsToDevicePixels = true;
        ThemeState.Instance.PropertyChanged += (_, _) => InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) => new(0, 0);

    protected override void OnRender(DrawingContext dc)
    {
        var values = Values?.OfType<double>().ToList() ?? [];
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (values.Count < 2 || w < 10 || h < 6) return;
        double lo = values.Min(), hi = values.Max();
        if (hi - lo < 1e-9) { hi += 1; lo -= 1; }
        const double pad = 2;
        double X(int i) => pad + (w - 2 * pad) * i / (values.Count - 1);
        double Y(double v) => pad + (h - 2 * pad) * (hi - v) / (hi - lo);
        bool up = values[^1] >= values[0];
        var brush = ChartPalette.Resource(up ? "SuccessBrush" : "DangerBrush") ?? (up ? Brushes.Green : Brushes.Red);
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(X(0), Y(values[0])), false, false);
            for (int i = 1; i < values.Count; i++) c.LineTo(new Point(X(i), Y(values[i])), true, true);
        }
        g.Freeze();
        dc.DrawGeometry(null, new Pen(brush, 1.5) { LineJoin = PenLineJoin.Round }, g);
        dc.DrawEllipse(brush, null, new Point(X(values.Count - 1), Y(values[^1])), 2.2, 2.2);
    }
}

/// <summary>Where a price sits between the year's low and high: a track with a dot.</summary>
public sealed class RangeBar : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double?), typeof(RangeBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>0 = the year's low, 1 = its high; null = unknown.</summary>
    public double? Value { get => (double?)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public RangeBar() => ThemeState.Instance.PropertyChanged += (_, _) => InvalidateVisual();

    protected override Size MeasureOverride(Size availableSize) => new(0, 10);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (w < 10) return;
        var track = ChartPalette.Resource("TrackBrush") ?? ChartPalette.Resource("StrokeBrush") ?? Brushes.LightGray;
        double y = h / 2;
        dc.DrawRoundedRectangle(track, null, new Rect(0, y - 2, w, 4), 2, 2);
        if (Value is not { } v) return;
        var accent = ChartPalette.Resource("AccentBrush") ?? Brushes.Teal;
        double x = 4 + (w - 8) * Math.Clamp(v, 0, 1);
        dc.DrawEllipse(accent, new Pen(ChartPalette.Resource("SurfaceBrush") ?? Brushes.White, 1.5), new Point(x, y), 4.5, 4.5);
    }
}
