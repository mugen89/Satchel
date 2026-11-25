using System.Windows;
using System.Windows.Media;
using Satchel.Services.Poker;

namespace Satchel.Controls;

/// <summary>
/// A chart from the Studio: bars above and below a line, columns, horizontal bars, a line, an area or dots — in one palette
/// colour or green / red by result, rounded or square, with or without grid lines and values, with a reference line
/// (break-even, zero). Faded where few games are behind a point; every point's details on hover.
/// </summary>
public sealed class StudioChart : ChartBase
{
    public static readonly DependencyProperty SeriesProperty = DependencyProperty.Register(nameof(Series), typeof(StudioSeries), typeof(StudioChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));
    public StudioSeries? Series { get => (StudioSeries?)GetValue(SeriesProperty); set => SetValue(SeriesProperty, value); }

    public static readonly DependencyProperty SpecProperty = DependencyProperty.Register(nameof(Spec), typeof(SpinChartSpec), typeof(StudioChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));
    public SpinChartSpec? Spec { get => (SpinChartSpec?)GetValue(SpecProperty); set => SetValue(SpecProperty, value); }

    private const double RowHeight = 24;

    protected override Size MeasureOverride(Size available)
    {
        double w = double.IsInfinity(available.Width) ? 600 : available.Width;
        if (Spec?.Kind == "hbars" && Series is { } s) return new Size(w, Math.Max(60, s.Points.Count * RowHeight + 24));
        double h = double.IsInfinity(available.Height) ? Spec?.Height ?? 260 : Math.Min(available.Height, Spec?.Height ?? 260);
        return new Size(w, Math.Max(80, h));
    }

    private Brush Fill(int slot, double value, double line, double weight, bool dim)
    {
        var spec = Spec;
        Brush b = spec is { ToneBySign: true }
            ? (value >= line ? ChartPalette.Resource("SuccessBrush") : ChartPalette.Resource("DangerBrush")) ?? Brushes.Gray
            : ChartPalette.Series(slot);
        var c = b.Clone();
        c.Opacity = (0.35 + 0.65 * Math.Clamp(weight, 0, 1)) * (dim ? 0.55 : 1);
        c.Freeze();
        return c;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        var series = Series;
        var spec = Spec ?? new SpinChartSpec();
        if (series == null || w < 60 || h < 50) return;
        var pts = series.Points;
        if (pts.Count == 0 || pts.All(p => p.Weight <= 0 && p.Value == 0))
        {
            var t = Text(series.Empty, 12, MutedBrush);
            dc.DrawText(t, new Point((w - t.Width) / 2, (h - t.Height) / 2));
            return;
        }
        if (spec.Kind == "hbars") { DrawHorizontal(dc, series, spec, w); return; }

        const double bottom = 22, top = 14;
        double left = 52, plotW = w - left - 8, plotH = h - top - bottom;
        double line = series.Line ?? 0;
        var values = pts.Select(p => p.Value).ToList();
        if (series.Line is { } l) values.Add(l);
        bool fromZero = spec.Kind is "columns" or "bars" or "area";
        double max = values.Max(), min = values.Min();
        if (fromZero) { max = Math.Max(0, max); min = Math.Min(0, min); }
        if (spec.Kind is "line" or "dots" && max - min < 1e-9) { max += 1; min -= 1; }
        double span = NiceMax(Math.Max(1e-9, max - min));
        double step = span / 4;
        double hi = Math.Ceiling(max / step) * step, lo = Math.Floor(min / step) * step;
        if (hi - lo < step) hi = lo + step;
        double Y(double v) => top + plotH * (hi - v) / (hi - lo);
        var grid = new Pen(GridBrush, 1);
        if (spec.Grid)
            for (double v = lo; v <= hi + step / 2; v += step)
            {
                double y = Math.Round(Y(v)) + 0.5;
                dc.DrawLine(grid, new Point(left, y), new Point(w - 4, y));
                var tick = Text(series.Tick(v), 10.5, MutedBrush);
                dc.DrawText(tick, new Point(left - tick.Width - 6, y - tick.Height / 2));
            }
        else
            foreach (var v in new[] { lo, hi })
            {
                var tick = Text(series.Tick(v), 10.5, MutedBrush);
                dc.DrawText(tick, new Point(left - tick.Width - 6, Y(v) - tick.Height / 2));
            }
        if (series.Line is { } ref0 && ref0 >= lo && ref0 <= hi)
        {
            double y = Math.Round(Y(ref0)) + 0.5;
            var pen = series.LineLabel.Length > 0 ? new Pen(MutedBrush, 1.2) { DashStyle = new DashStyle([4, 4], 0) } : new Pen(ChartPalette.Resource("StrokeStrongBrush") ?? GridBrush, 1.3);
            dc.DrawLine(pen, new Point(left, y), new Point(w - 4, y));
            if (series.LineLabel.Length > 0)
            {
                var lt = Text(series.LineLabel, 10, MutedBrush);
                dc.DrawText(lt, new Point(w - 6 - lt.Width, y - lt.Height - 1));
            }
        }
        double slot = plotW / pts.Count;
        int hovered = Hover is { } hp && hp.X >= left ? Math.Clamp((int)((hp.X - left) / slot), 0, pts.Count - 1) : -1;
        int every = Math.Max(1, (int)Math.Ceiling(pts.Count / Math.Max(1, plotW / 40)));
        double X(int i) => left + slot * i + slot / 2;

        if (spec.Kind is "columns" or "bars")
        {
            double bar = Math.Min(30, Math.Max(2, slot * 0.68));
            double baseV = spec.Kind == "bars" ? line : 0;
            if (baseV < lo || baseV > hi) baseV = Math.Clamp(0, lo, hi);
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                if (p.Weight <= 0 && p.Value == 0) continue;
                double y0 = Y(baseV), y1 = Y(p.Value);
                var rect = new Rect(X(i) - bar / 2, Math.Min(y0, y1), bar, Math.Max(1, Math.Abs(y1 - y0)));
                double r = spec.Rounded ? Math.Min(4, bar / 3) : 0;
                dc.DrawRoundedRectangle(Fill(spec.Color, p.Value, spec.Kind == "bars" ? line : (series.Line ?? double.MinValue), p.Weight, hovered >= 0 && hovered != i), null, rect, r, r);
                if (spec.Values && bar >= 14)
                {
                    var vt = Text(p.ValueText, 10, TextBrush);
                    double ty = p.Value >= baseV ? rect.Top - vt.Height - 1 : rect.Bottom + 1;
                    dc.DrawText(vt, new Point(Math.Clamp(X(i) - vt.Width / 2, 0, w - vt.Width), Math.Clamp(ty, 0, h - vt.Height)));
                }
            }
        }
        else
        {
            var color = spec.ToneBySign ? (ChartPalette.Resource("AccentBrush") ?? Brushes.Teal) : ChartPalette.Series(spec.Color);
            var valid = Enumerable.Range(0, pts.Count).Where(i => !(pts[i].Weight <= 0 && pts[i].Value == 0 && !spec.Cumulative)).ToList();
            if (spec.Kind is "line" or "area" && valid.Count >= 2)
            {
                var geo = new StreamGeometry();
                using (var c = geo.Open())
                {
                    c.BeginFigure(new Point(X(valid[0]), Y(pts[valid[0]].Value)), false, false);
                    foreach (var i in valid.Skip(1)) c.LineTo(new Point(X(i), Y(pts[i].Value)), true, true);
                }
                geo.Freeze();
                if (spec.Kind == "area")
                {
                    double baseY = Y(Math.Clamp(series.Line ?? 0, lo, hi));
                    var area = new StreamGeometry();
                    using (var c = area.Open())
                    {
                        c.BeginFigure(new Point(X(valid[0]), baseY), true, true);
                        foreach (var i in valid) c.LineTo(new Point(X(i), Y(pts[i].Value)), false, false);
                        c.LineTo(new Point(X(valid[^1]), baseY), false, false);
                    }
                    area.Freeze();
                    if (spec.ToneBySign)
                    {
                        var up = (ChartPalette.Resource("SuccessBrush") ?? Brushes.Green).Clone(); up.Opacity = 0.18; up.Freeze();
                        var down = (ChartPalette.Resource("DangerBrush") ?? Brushes.Red).Clone(); down.Opacity = 0.18; down.Freeze();
                        dc.PushClip(new RectangleGeometry(new Rect(left, 0, plotW + 8, Math.Max(0, baseY)))); dc.DrawGeometry(up, null, area); dc.Pop();
                        dc.PushClip(new RectangleGeometry(new Rect(left, baseY, plotW + 8, Math.Max(0, h - baseY)))); dc.DrawGeometry(down, null, area); dc.Pop();
                    }
                    else
                    {
                        var wash = color.Clone(); wash.Opacity = 0.16; wash.Freeze();
                        dc.DrawGeometry(wash, null, area);
                    }
                }
                dc.DrawGeometry(null, new Pen(color, 2.2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, geo);
            }
            if (spec.Kind == "dots" || (spec.Kind == "line" && pts.Count <= 40))
                foreach (var i in valid)
                {
                    var p = pts[i];
                    var fill = spec.Kind == "dots" ? Fill(spec.Color, p.Value, series.Line ?? double.MinValue, p.Weight, hovered >= 0 && hovered != i) : color;
                    double r = spec.Kind == "dots" ? 3 + 4 * Math.Clamp(p.Weight, 0, 1) : 3.5;
                    dc.DrawEllipse(fill, new Pen(SurfaceBrush, 1.5), new Point(X(i), Y(p.Value)), r, r);
                }
            if (spec.Values && valid.Count <= 40)
                foreach (var i in valid)
                {
                    var vt = Text(pts[i].ValueText, 10, TextBrush);
                    dc.DrawText(vt, new Point(Math.Clamp(X(i) - vt.Width / 2, 0, w - vt.Width), Math.Max(0, Y(pts[i].Value) - vt.Height - 6)));
                }
        }
        for (int i = 0; i < pts.Count; i += every)
        {
            var label = Text(pts[i].Label, 10.5, MutedBrush);
            dc.DrawText(label, new Point(Math.Clamp(X(i) - label.Width / 2, 0, w - label.Width), h - bottom + 5));
        }
        if (hovered >= 0)
        {
            var p = pts[hovered];
            if (spec.Kind is "line" or "area" or "dots") dc.DrawLine(grid, new Point(X(hovered), top), new Point(X(hovered), top + plotH));
            DrawTooltip(dc, new Point(X(hovered), Y(p.Value)), p.Detail, p.ValueText);
        }
    }

    private void DrawHorizontal(DrawingContext dc, StudioSeries series, SpinChartSpec spec, double w)
    {
        var pts = series.Points;
        double labelW = Math.Min(w * 0.38, pts.Select(p => Text(p.Label, 11.5, TextBrush).Width).DefaultIfEmpty(40).Max() + 12);
        double valueW = pts.Select(p => Text(p.ValueText, 11, TextBrush, bold: true).Width).DefaultIfEmpty(30).Max() + 10;
        double plotL = labelW, plotW = Math.Max(40, w - labelW - valueW);
        double line = series.Line ?? 0;
        double max = Math.Max(pts.Max(p => p.Value), series.Line ?? double.MinValue), min = Math.Min(pts.Min(p => p.Value), series.Line ?? double.MaxValue);
        bool around = series.Diverging || min < 0;
        if (around) { max = Math.Max(max, 0); min = Math.Min(min, 0); }
        else min = 0;
        double range = Math.Max(1e-9, max - min);
        double Xv(double v) => plotL + plotW * (v - min) / range;
        int hovered = Hover is { } hp ? (int)((hp.Y - 4) / RowHeight) : -1;
        if (hovered < 0 || hovered >= pts.Count) hovered = -1;
        if (series.Line is { } ref0 && ref0 >= min && ref0 <= max)
        {
            double x = Math.Round(Xv(ref0)) + 0.5;
            dc.DrawLine(new Pen(MutedBrush, 1.1) { DashStyle = new DashStyle([3, 3], 0) }, new Point(x, 0), new Point(x, pts.Count * RowHeight + 6));
            if (series.LineLabel.Length > 0)
            {
                var lt = Text(series.LineLabel, 10, MutedBrush);
                dc.DrawText(lt, new Point(Math.Min(x + 3, w - lt.Width), pts.Count * RowHeight + 6));
            }
        }
        for (int i = 0; i < pts.Count; i++)
        {
            var p = pts[i];
            double y = 4 + i * RowHeight;
            var label = Text(p.Label, 11.5, TextBrush);
            label.MaxTextWidth = Math.Max(10, labelW - 10);
            label.MaxLineCount = 1;
            label.Trimming = TextTrimming.CharacterEllipsis;
            dc.DrawText(label, new Point(0, y + (RowHeight - label.Height) / 2));
            double x0 = Xv(0), x1 = Xv(p.Value);
            var rect = new Rect(Math.Min(x0, x1), y + 5, Math.Max(1, Math.Abs(x1 - x0)), RowHeight - 10);
            double r = spec.Rounded ? 3 : 0;
            dc.DrawRoundedRectangle(Fill(spec.Color, p.Value, series.LineLabel.Length > 0 ? line : 0, p.Weight, hovered >= 0 && hovered != i), null, rect, r, r);
            var vt = Text(p.ValueText, 11, TextBrush, bold: true);
            dc.DrawText(vt, new Point(Math.Min(w - vt.Width, Math.Max(x1, x0) + 6), y + (RowHeight - vt.Height) / 2));
        }
        if (hovered >= 0) DrawTooltip(dc, new Point(Xv(pts[hovered].Value), 4 + hovered * RowHeight), pts[hovered].Detail, pts[hovered].ValueText);
    }
}
