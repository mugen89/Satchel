using System.Collections;
using System.Windows;
using System.Windows.Media;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.Controls;

/// <summary>
/// A running total that can go below zero: the line over a zero line, washed green above it and red below, with an optional
/// dashed "expected" line (sports bets with your own odds). Each settled bet or session is one step.
/// </summary>
public sealed class ProfitChart : ChartBase
{
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(nameof(Points), typeof(IEnumerable), typeof(ProfitChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnItemsChanged));
    public IEnumerable? Points { get => (IEnumerable?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }

    public static readonly DependencyProperty CurrencyProperty = DependencyProperty.Register(nameof(Currency), typeof(string), typeof(ProfitChart),
        new FrameworkPropertyMetadata("EUR", FrameworkPropertyMetadataOptions.AffectsRender));
    public string Currency { get => (string)GetValue(CurrencyProperty); set => SetValue(CurrencyProperty, value); }

    /// <summary>What the dashed line is called on hover ("expected" for bets, "without multiplier luck" for Spin &amp; Go).</summary>
    public static readonly DependencyProperty ExpectedLabelProperty = DependencyProperty.Register(nameof(ExpectedLabel), typeof(string), typeof(ProfitChart),
        new FrameworkPropertyMetadata("expected", FrameworkPropertyMetadataOptions.AffectsRender));
    public string ExpectedLabel { get => (string)GetValue(ExpectedLabelProperty); set => SetValue(ExpectedLabelProperty, value); }

    /// <summary>Plain numbers with this unit ("chips") instead of money; "" = money in <see cref="Currency"/>.</summary>
    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(nameof(Unit), typeof(string), typeof(ProfitChart),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }

    private string Value(double v) => Unit.Length > 0
        ? (v > 0 ? "+" : v < 0 ? "−" : "") + Math.Abs(v).ToString("#,0", System.Globalization.CultureInfo.CurrentCulture) + " " + Unit
        : Amounts.Signed((decimal)v, Currency);

    protected override void OnRender(DrawingContext dc)
    {
        var points = Points?.OfType<ProfitPoint>().ToList() ?? [];
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (w < 60 || h < 50) return;
        if (points.Count < 2)
        {
            var hint = Text("The line starts with your first settled result.", 12, MutedBrush);
            dc.DrawText(hint, new Point((w - hint.Width) / 2, (h - hint.Height) / 2));
            return;
        }
        const double bottom = 22, top = 14;
        double left = 52, plotH = h - bottom - top;
        var values = points.Select(p => p.Value).Concat(points.Where(p => p.Expected != null).Select(p => p.Expected!.Value)).ToList();
        double max = Math.Max(0, values.Max()), min = Math.Min(0, values.Min());
        double span = NiceMax(Math.Max(1, max - min));
        // Round the range to the step so the grid lines land on nice values.
        double step = span / 4;
        double hi = Math.Ceiling(max / step) * step, lo = Math.Floor(min / step) * step;
        if (hi - lo < step) hi = lo + step;
        double plotW = w - left - 10;
        double Y(double v) => top + plotH * (hi - v) / (hi - lo);
        double X(int i) => left + plotW * i / (points.Count - 1);

        var grid = new Pen(GridBrush, 1);
        for (double v = lo; v <= hi + step / 2; v += step)
        {
            double y = Math.Round(Y(v)) + 0.5;
            dc.DrawLine(grid, new Point(left, y), new Point(w - 4, y));
            var tick = Text(Short(v), 10.5, MutedBrush);
            dc.DrawText(tick, new Point(left - tick.Width - 6, y - tick.Height / 2));
        }
        double zero = Math.Round(Y(0)) + 0.5;
        dc.DrawLine(new Pen(ChartPalette.Resource("StrokeStrongBrush") ?? GridBrush, 1.4), new Point(left, zero), new Point(w - 4, zero));

        // the area between the line and zero, green above and red below
        var area = new StreamGeometry();
        using (var c = area.Open())
        {
            c.BeginFigure(new Point(X(0), zero), true, true);
            for (int i = 0; i < points.Count; i++) c.LineTo(new Point(X(i), Y(points[i].Value)), false, false);
            c.LineTo(new Point(X(points.Count - 1), zero), false, false);
        }
        area.Freeze();
        var up = (ChartPalette.Resource("SuccessBrush") ?? Brushes.Green).Clone();
        up.Opacity = 0.16;
        var down = (ChartPalette.Resource("DangerBrush") ?? Brushes.Red).Clone();
        down.Opacity = 0.16;
        dc.PushClip(new RectangleGeometry(new Rect(left, 0, plotW + 1, Math.Max(0, zero))));
        dc.DrawGeometry(up, null, area);
        dc.Pop();
        dc.PushClip(new RectangleGeometry(new Rect(left, zero, plotW + 1, Math.Max(0, h - zero))));
        dc.DrawGeometry(down, null, area);
        dc.Pop();

        // the expected line (dashed) under the real one
        if (points.Any(p => p.Expected != null))
        {
            var exp = new StreamGeometry();
            using (var c = exp.Open())
            {
                c.BeginFigure(new Point(X(0), Y(points[0].Expected ?? 0)), false, false);
                for (int i = 1; i < points.Count; i++) c.LineTo(new Point(X(i), Y(points[i].Expected ?? points[i].Value)), true, true);
            }
            exp.Freeze();
            dc.DrawGeometry(null, new Pen(MutedBrush, 1.5) { DashStyle = new DashStyle([3, 3], 0), LineJoin = PenLineJoin.Round }, exp);
        }

        var accent = ChartPalette.Resource("AccentBrush") ?? Brushes.Teal;
        var line = new StreamGeometry();
        using (var c = line.Open())
        {
            c.BeginFigure(new Point(X(0), Y(points[0].Value)), false, false);
            for (int i = 1; i < points.Count; i++) c.LineTo(new Point(X(i), Y(points[i].Value)), true, true);
        }
        line.Freeze();
        dc.DrawGeometry(null, new Pen(accent, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, line);
        var last = new Point(X(points.Count - 1), Y(points[^1].Value));
        dc.DrawEllipse(accent, new Pen(SurfaceBrush, 2), last, 4.5, 4.5);

        // dates under the plot: first, middle, last (times when it's all one day)
        bool oneDay = points[0].Date.Date == points[^1].Date.Date;
        foreach (var i in new[] { 0, points.Count / 2, points.Count - 1 }.Distinct())
        {
            var label = Text(points[i].Date.ToString(oneDay ? "HH:mm" : "d MMM", System.Globalization.CultureInfo.CurrentCulture), 10.5, MutedBrush);
            dc.DrawText(label, new Point(Math.Clamp(X(i) - label.Width / 2, left - 4, w - label.Width), h - bottom + 5));
        }

        if (Hover is { } hp && hp.X >= left - 4)
        {
            int n = (int)Math.Round((hp.X - left) / plotW * (points.Count - 1));
            n = Math.Clamp(n, 0, points.Count - 1);
            var pt = new Point(X(n), Y(points[n].Value));
            dc.DrawLine(grid, new Point(pt.X, top), new Point(pt.X, top + plotH));
            dc.DrawEllipse(accent, new Pen(SurfaceBrush, 2), pt, 4.5, 4.5);
            var p = points[n];
            var value = Value(p.Value);
            if (p.Expected is { } e) value += $"   ({ExpectedLabel} {Value(e)})";
            DrawTooltip(dc, pt, p.Label, value);
        }
    }

    private string Short(double v)
    {
        var symbol = Unit.Length > 0 ? "" : Amounts.Symbol(Currency);
        var a = Math.Abs(v);
        // small steps (a few dollars, half a big blind) keep a decimal, so two ticks never read the same
        var text = a >= 10000 ? (a / 1000).ToString("0.#", System.Globalization.CultureInfo.CurrentCulture) + "K"
            : a < 10 && Math.Abs(a - Math.Round(a)) > 0.001 ? a.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture)
            : a.ToString("#,0", System.Globalization.CultureInfo.CurrentCulture);
        return (v < 0 ? "−" : "") + text + (symbol.Length == 1 ? symbol : "");
    }
}

/// <summary>A small bar under a breakdown row: its length is the share of the biggest result, green for a win and red for a loss.</summary>
public sealed class ShareBar : FrameworkElement
{
    public static readonly DependencyProperty ShareProperty = DependencyProperty.Register(nameof(Share), typeof(double), typeof(ShareBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Share { get => (double)GetValue(ShareProperty); set => SetValue(ShareProperty, value); }

    public static readonly DependencyProperty IsDownProperty = DependencyProperty.Register(nameof(IsDown), typeof(bool), typeof(ShareBar),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public bool IsDown { get => (bool)GetValue(IsDownProperty); set => SetValue(IsDownProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(0, 4);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        var track = ChartPalette.Resource("SegmentBrush") ?? Brushes.LightGray;
        dc.DrawRoundedRectangle(track, null, new Rect(0, 0, w, 4), 2, 2);
        var fill = ChartPalette.Resource(IsDown ? "DangerBrush" : "SuccessBrush") ?? Brushes.Green;
        double len = Math.Max(Share > 0 ? 4 : 0, w * Math.Clamp(Share, 0, 1));
        if (len > 0) dc.DrawRoundedRectangle(fill, null, new Rect(0, 0, len, 4), 2, 2);
    }
}
