using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Satchel.Controls;

/// <summary>2.0.0 Meters: a month of this year and the same month of last year (null: no readings for it).</summary>
public sealed record YearPair(string Label, double? This, double? Last, string ThisText, string LastText);

/// <summary>
/// 2.0.0 Meters: twelve months, each this year's column beside last year's (the same hue, fainter); the month under the
/// mouse says both. A month without readings has no column.
/// </summary>
public sealed class YearsChart : ChartBase
{
    public static readonly DependencyProperty MonthsProperty = DependencyProperty.Register(nameof(Months), typeof(IEnumerable), typeof(YearsChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnItemsChanged));
    public IEnumerable? Months { get => (IEnumerable?)GetValue(MonthsProperty); set => SetValue(MonthsProperty, value); }

    public static readonly DependencyProperty ThisYearProperty = DependencyProperty.Register(nameof(ThisYear), typeof(int), typeof(YearsChart),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));
    /// <summary>The year of the darker columns (the legend says it, and the one before).</summary>
    public int ThisYear { get => (int)GetValue(ThisYearProperty); set => SetValue(ThisYearProperty, value); }

    private const double LastOpacity = 0.32;

    protected override void OnRender(DrawingContext dc)
    {
        var months = Months?.OfType<YearPair>().ToList() ?? [];
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (months.Count == 0 || w < 80 || h < 60) return;
        const double left = 40, bottom = 22, top = 26;
        double plotW = w - left - 4, plotH = h - bottom - top;
        double max = NiceMax(months.Max(m => Math.Max(m.This ?? 0, m.Last ?? 0)));
        var grid = new Pen(GridBrush, 1);
        for (int i = 0; i <= 2; i++)
        {
            double v = max * i / 2, y = top + plotH - plotH * v / max;
            dc.DrawLine(grid, new Point(left, Math.Round(y) + 0.5), new Point(w - 4, Math.Round(y) + 0.5));
            var tick = Text(Compact(v), 10.5, MutedBrush);
            dc.DrawText(tick, new Point(left - tick.Width - 6, y - tick.Height / 2));
        }

        // the legend: this year, the year before
        var accent = ChartPalette.Resource("AccentBrush") ?? Brushes.Teal;
        string thisYear = ThisYear > 0 ? ThisYear.ToString(CultureInfo.CurrentCulture) : "This year";
        string lastYear = ThisYear > 0 ? (ThisYear - 1).ToString(CultureInfo.CurrentCulture) : "Last year";
        double lx = left;
        foreach (var (label, opacity) in new[] { (thisYear, 1.0), (lastYear, LastOpacity) })
        {
            dc.PushOpacity(opacity);
            dc.DrawRoundedRectangle(accent, null, new Rect(lx, 4, 10, 10), 2, 2);
            dc.Pop();
            var t = Text(label, 11, MutedBrush);
            dc.DrawText(t, new Point(lx + 15, 9 - t.Height / 2));
            lx += 15 + t.Width + 16;
        }

        double slot = plotW / months.Count;
        double bar = Math.Max(3, Math.Min(14, slot * 0.3));
        int hovered = Hover is { } hp && hp.X >= left && hp.Y >= top - 6 ? Math.Clamp((int)((hp.X - left) / slot), 0, months.Count - 1) : -1;
        for (int i = 0; i < months.Count; i++)
        {
            var m = months[i];
            double cx = left + slot * (i + 0.5);
            double dim = hovered >= 0 && hovered != i ? 0.55 : 1;
            Column(dc, accent, m.Last, cx - bar - 1, bar, max, top, plotH, LastOpacity * dim);
            Column(dc, accent, m.This, cx + 1, bar, max, top, plotH, dim);
            var label = Text(m.Label, 10.5, MutedBrush);
            if (slot >= label.Width + 4 || i % 2 == 0)
                dc.DrawText(label, new Point(cx - label.Width / 2, top + plotH + 5));
        }
        if (hovered >= 0)
        {
            var m = months[hovered];
            double high = Math.Max(m.This ?? 0, m.Last ?? 0);
            DrawTooltip(dc, new Point(left + slot * (hovered + 0.5), top + plotH - plotH * high / max), m.Label,
                $"{thisYear}: {m.ThisText} · {lastYear}: {m.LastText}");
        }
    }

    /// <summary>A column, rounded at the top only.</summary>
    private static void Column(DrawingContext dc, Brush brush, double? value, double x, double width, double max, double top, double plotH, double opacity)
    {
        if (value is not { } v || v <= 0 || max <= 0) return;
        double bh = Math.Max(2, plotH * v / max);
        var r = new Rect(x, top + plotH - bh, width, bh);
        double radius = Math.Min(3, Math.Min(width / 2, bh));
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(r.Left, r.Bottom), true, true);
            c.LineTo(new Point(r.Left, r.Top + radius), false, false);
            c.ArcTo(new Point(r.Left + radius, r.Top), new Size(radius, radius), 0, false, SweepDirection.Clockwise, false, false);
            c.LineTo(new Point(r.Right - radius, r.Top), false, false);
            c.ArcTo(new Point(r.Right, r.Top + radius), new Size(radius, radius), 0, false, SweepDirection.Clockwise, false, false);
            c.LineTo(new Point(r.Right, r.Bottom), false, false);
        }
        g.Freeze();
        dc.PushOpacity(opacity);
        dc.DrawGeometry(brush, null, g);
        dc.Pop();
    }
}
