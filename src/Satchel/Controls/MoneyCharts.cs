using System.Collections;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.Controls;

/// <summary>
/// Money out and money in, side by side per period (orange out, blue in: a pair that stays apart for colour-blind eyes and in
/// both themes). Hover shows the figures; a click on a period runs <see cref="PickCommand"/> with its <see cref="FlowBucket"/>.
/// </summary>
public sealed class FlowChart : ChartBase
{
    public static readonly DependencyProperty BucketsProperty = DependencyProperty.Register(nameof(Buckets), typeof(IEnumerable), typeof(FlowChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnItemsChanged));
    public IEnumerable? Buckets { get => (IEnumerable?)GetValue(BucketsProperty); set => SetValue(BucketsProperty, value); }

    public static readonly DependencyProperty CurrencyProperty = DependencyProperty.Register(nameof(Currency), typeof(string), typeof(FlowChart),
        new FrameworkPropertyMetadata("EUR", FrameworkPropertyMetadataOptions.AffectsRender));
    public string Currency { get => (string)GetValue(CurrencyProperty); set => SetValue(CurrencyProperty, value); }

    /// <summary>The period drawn as the current one (its start date).</summary>
    public static readonly DependencyProperty HighlightProperty = DependencyProperty.Register(nameof(Highlight), typeof(DateTime?), typeof(FlowChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public DateTime? Highlight { get => (DateTime?)GetValue(HighlightProperty); set => SetValue(HighlightProperty, value); }

    public static readonly DependencyProperty PickCommandProperty = DependencyProperty.Register(nameof(PickCommand), typeof(ICommand), typeof(FlowChart));
    public ICommand? PickCommand { get => (ICommand?)GetValue(PickCommandProperty); set => SetValue(PickCommandProperty, value); }

    public FlowChart()
    {
        MouseLeftButtonUp += (_, e) =>
        {
            if (PickCommand is { } cmd && BucketAt(e.GetPosition(this).X) is { } b && cmd.CanExecute(b)) cmd.Execute(b);
        };
        MouseMove += (_, e) => Cursor = PickCommand != null && BucketAt(e.GetPosition(this).X) != null ? Cursors.Hand : null;
    }

    private const double Left = 40, Bottom = 22, Top = 30;

    private List<FlowBucket> Items => Buckets?.OfType<FlowBucket>().ToList() ?? [];

    private FlowBucket? BucketAt(double x)
    {
        var items = Items;
        if (items.Count == 0 || x < Left) return null;
        double slot = (ActualWidth - Left - 4) / items.Count;
        int i = (int)((x - Left) / slot);
        return i >= 0 && i < items.Count ? items[i] : null;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var items = Items;
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (items.Count == 0 || w < 60 || h < 50) return;
        double plotW = w - Left - 4, plotH = h - Bottom - Top;
        double max = NiceMax((double)items.Max(b => Math.Max(b.Out, b.In)));
        var grid = new Pen(GridBrush, 1);
        for (int i = 0; i <= 2; i++)
        {
            double v = max * i / 2, y = Math.Round(Top + plotH - plotH * v / max) + 0.5;
            dc.DrawLine(grid, new Point(Left, y), new Point(w - 4, y));
            var tick = Text(Compact(v), 10.5, MutedBrush);
            dc.DrawText(tick, new Point(Left - 6 - tick.Width, y - tick.Height / 2));
        }
        Brush outBrush = ChartPalette.Series(1), inBrush = ChartPalette.Series(0);
        // Legend, top right.
        var outText = Text("Out", 11, MutedBrush);
        var inText = Text("In", 11, MutedBrush);
        double lx = w - 4 - inText.Width - 16 - outText.Width - 30;
        dc.DrawRoundedRectangle(outBrush, null, new Rect(lx, 4, 10, 10), 3, 3);
        dc.DrawText(outText, new Point(lx + 15, 9 - outText.Height / 2));
        lx += 15 + outText.Width + 15;
        dc.DrawRoundedRectangle(inBrush, null, new Rect(lx, 4, 10, 10), 3, 3);
        dc.DrawText(inText, new Point(lx + 15, 9 - inText.Height / 2));
        double slot = plotW / items.Count;
        double bar = Math.Clamp(slot * 0.3, 2, 26), gap = Math.Min(3, bar * 0.25);
        int labelEvery = Math.Max(1, (int)Math.Ceiling(items.Count / Math.Max(1, plotW / 46)));
        FlowBucket? hover = Hover is { } hp && hp.Y <= h ? BucketAt(hp.X) : null;
        for (int i = 0; i < items.Count; i++)
        {
            var b = items[i];
            double cx = Left + slot * i + slot / 2;
            bool current = Highlight is { } hl && hl.Date == b.Start.Date;
            if (current || ReferenceEquals(b, hover))
            {
                var band = ChartPalette.Resource(current ? "AccentSubtleBrush" : "HoverOverlayBrush") ?? Brushes.Transparent;
                dc.DrawRoundedRectangle(band, null, new Rect(Left + slot * i + 1, Top - 6, slot - 2, plotH + 6), 6, 6);
            }
            void Bar(decimal value, double x, Brush brush)
            {
                double bh = Math.Max(value > 0 ? 2 : 0, plotH * (double)value / max);
                if (bh <= 0) return;
                var r = new Rect(x, Top + plotH - bh, bar, bh);
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    double rad = Math.Min(3, Math.Min(bar / 2, bh));
                    ctx.BeginFigure(new Point(r.Left, r.Bottom), true, true);
                    ctx.LineTo(new Point(r.Left, r.Top + rad), true, false);
                    ctx.ArcTo(new Point(r.Left + rad, r.Top), new Size(rad, rad), 0, false, SweepDirection.Clockwise, true, false);
                    ctx.LineTo(new Point(r.Right - rad, r.Top), true, false);
                    ctx.ArcTo(new Point(r.Right, r.Top + rad), new Size(rad, rad), 0, false, SweepDirection.Clockwise, true, false);
                    ctx.LineTo(new Point(r.Right, r.Bottom), true, false);
                }
                geo.Freeze();
                dc.DrawGeometry(brush, null, geo);
            }
            Bar(b.Out, cx - bar - gap / 2, outBrush);
            Bar(b.In, cx + gap / 2, inBrush);
            if (i % labelEvery == 0 || current)
            {
                var label = Text(b.Label, 10.5, current ? TextBrush : MutedBrush, bold: current);
                dc.DrawText(label, new Point(Math.Clamp(cx - label.Width / 2, 0, w - label.Width), h - Bottom + 5));
            }
        }
        if (hover != null)
        {
            int i = items.IndexOf(hover);
            double cx = Left + slot * i + slot / 2;
            double top = Top + plotH - plotH * (double)Math.Max(hover.Out, hover.In) / max;
            var title = hover.Start == hover.End ? Format.Date(hover.Start) : $"{hover.Start:d MMM} – {hover.End:d MMM}";
            DrawTooltip(dc, new Point(cx, top), title, $"out {Amounts.Exact(hover.Out, Currency)} · in {Amounts.Exact(hover.In, Currency)}");
        }
    }
}

/// <summary>
/// A thin rounded bar: how full something is (a budget, a goal, a share). <see cref="Level"/> 1 turns it amber and 2 red;
/// otherwise it takes <see cref="ColorKey"/> (a palette key) or the accent.
/// </summary>
public sealed class Meter : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(Meter),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(nameof(Level), typeof(int), typeof(Meter),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));
    public int Level { get => (int)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }

    public static readonly DependencyProperty ColorKeyProperty = DependencyProperty.Register(nameof(ColorKey), typeof(string), typeof(Meter),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public string? ColorKey { get => (string?)GetValue(ColorKeyProperty); set => SetValue(ColorKeyProperty, value); }

    public Meter()
    {
        Height = 8;
        SnapsToDevicePixels = true;
        ThemeState.Instance.PropertyChanged += (_, _) => InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double r = h / 2;
        var track = ChartPalette.Resource("TrackBrush") ?? ChartPalette.Resource("StrokeBrush") ?? Brushes.LightGray;
        dc.DrawRoundedRectangle(track, null, new Rect(0, 0, w, h), r, r);
        double v = Math.Clamp(double.IsNaN(Value) ? 0 : Value, 0, 1);
        if (v <= 0) return;
        Brush fill = Level switch
        {
            2 => ChartPalette.Resource("DangerBrush") ?? Brushes.IndianRed,
            1 => ChartPalette.Resource("WarningBrush") ?? Brushes.Orange,
            _ => ColorKey is { Length: > 0 } k ? ThemeBrushes.Tag(k) : ChartPalette.Resource("AccentBrush") ?? Brushes.Teal
        };
        dc.DrawRoundedRectangle(fill, null, new Rect(0, 0, Math.Max(h, w * v), h), r, r);
    }
}
