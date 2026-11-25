using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Satchel.Services;

namespace Satchel.Controls;

/// <summary>A column of a <see cref="StatGrid"/>. The first column is the name column (left, takes the room that's left).</summary>
public sealed record StatColumn(string Header, string Tip = "", bool Left = false);

/// <summary>
/// A cell: its text, a tone (1 good, −1 bad, 2 muted), an optional bar under it (a 0–1 share; <see cref="BarTone"/> picks
/// its colour), and the value it sorts by.
/// </summary>
public sealed record StatCell(string Text, int Tone = 0, double? Bar = null, double Sort = double.NaN, int BarTone = 0)
{
    public static implicit operator StatCell(string text) => new(text);
}

/// <summary>A row: its cells, what a click opens (<see cref="Tag"/>), a hover line, and how it's drawn.</summary>
public sealed record StatRow(IReadOnlyList<StatCell> Cells, object? Tag = null, string Tip = "", bool Faint = false, bool Bold = false);

/// <summary>A table of numbers: columns, rows, and how many rows to show before "Show all".</summary>
public sealed class StatTable
{
    public string Title { get; init; } = "";
    public string Note { get; init; } = "";
    public IReadOnlyList<StatColumn> Columns { get; init; } = [];
    public IReadOnlyList<StatRow> Rows { get; init; } = [];
    /// <summary>Rows shown at first (0 = all).</summary>
    public int Limit { get; init; }
    /// <summary>The text when there are no rows.</summary>
    public string Empty { get; init; } = "Nothing here yet";
    public bool HasNote => Note.Length > 0;
}

/// <summary>
/// A table drawn in one go (fast with hundreds of rows): a header you click to sort by, rows that light up under the
/// pointer and open what they stand for, numbers on the right with green / red tones and small bars, a tooltip per row,
/// and "Show all" when there are more rows than the table's limit.
/// </summary>
public sealed class StatGrid : ChartBase
{
    public static readonly DependencyProperty TableProperty = DependencyProperty.Register(nameof(Table), typeof(StatTable), typeof(StatGrid),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((StatGrid)d).Reset()));
    public StatTable? Table { get => (StatTable?)GetValue(TableProperty); set => SetValue(TableProperty, value); }

    public static readonly DependencyProperty RowCommandProperty = DependencyProperty.Register(nameof(RowCommand), typeof(ICommand), typeof(StatGrid));
    public ICommand? RowCommand { get => (ICommand?)GetValue(RowCommandProperty); set => SetValue(RowCommandProperty, value); }

    private const double HeaderHeight = 28, RowHeight = 30, Pad = 12;
    private int _sortColumn = -1;
    private bool _descending = true;
    private bool _showAll;
    private List<StatRow> _rows = [];
    private double[] _widths = [];
    private double _lastWidth = -1;

    public StatGrid()
    {
        MouseLeftButtonUp += OnClick;
        MouseMove += (_, _) => Cursor = HitRow(Mouse.GetPosition(this)) is { Tag: not null } && RowCommand != null || HitHeader(Mouse.GetPosition(this)) >= 0 || OnMore(Mouse.GetPosition(this)) ? Cursors.Hand : null;
    }

    private void Reset()
    {
        _sortColumn = -1;
        _descending = true;
        _showAll = false;
        _lastWidth = -1;
        Order();
    }

    private void Order()
    {
        var rows = Table?.Rows.ToList() ?? [];
        if (_sortColumn >= 0)
        {
            int c = _sortColumn;
            var bold = rows.Where(r => r.Bold).ToList();
            var rest = rows.Where(r => !r.Bold).ToList();
            IEnumerable<StatRow> sorted;
            bool numeric = rest.All(r => c < r.Cells.Count && !double.IsNaN(r.Cells[c].Sort));
            if (numeric) sorted = _descending ? rest.OrderByDescending(r => r.Cells[c].Sort) : rest.OrderBy(r => r.Cells[c].Sort);
            else sorted = _descending ? rest.OrderByDescending(r => c < r.Cells.Count ? r.Cells[c].Text : "", StringComparer.CurrentCultureIgnoreCase)
                                      : rest.OrderBy(r => c < r.Cells.Count ? r.Cells[c].Text : "", StringComparer.CurrentCultureIgnoreCase);
            rows = sorted.Concat(bold).ToList();
        }
        _rows = rows;
        _lastWidth = -1;
        InvalidateMeasure();
        InvalidateVisual();
    }

    private int Visible => Table is { Limit: > 0 } t && !_showAll ? Math.Min(t.Limit, _rows.Count) : _rows.Count;
    private bool HasMore => Visible < _rows.Count;

    protected override Size MeasureOverride(Size available)
    {
        int rows = Math.Max(1, Visible);
        double h = HeaderHeight + rows * RowHeight + (HasMore ? RowHeight : 0) + 2;
        double w = double.IsInfinity(available.Width) ? 600 : available.Width;
        return new Size(w, h);
    }

    private double _pad = Pad;

    /// <summary>
    /// Column widths for the room there is: every column as wide as its widest text with comfortable padding; if that
    /// doesn't fit, tighter padding; then headers may be shortened ("Their win…") so columns are only as wide as their
    /// numbers; last, the number columns shrink together. The first column always takes what's left.
    /// </summary>
    private void Widths(double width)
    {
        var t = Table;
        if (t == null || t.Columns.Count == 0) { _widths = []; return; }
        int n = t.Columns.Count;
        var header = new double[n];
        var content = new double[n];
        for (int c = 0; c < n; c++)
        {
            header[c] = Math.Ceiling(Text(t.Columns[c].Header + (c == _sortColumn ? " ↓" : ""), 11.5, MutedBrush, bold: true).Width);
            double max = 0;
            foreach (var r in _rows.Take(400))
                if (c < r.Cells.Count) max = Math.Max(max, Text(r.Cells[c].Text, 12.5, TextBrush, bold: r.Bold).Width);
            content[c] = Math.Ceiling(max);
        }
        var w = new double[n];
        double Try(double pad, bool cutHeaders)
        {
            for (int c = 1; c < n; c++) w[c] = (cutHeaders ? Math.Max(content[c], Math.Min(header[c], 34)) : Math.Max(content[c], header[c])) + pad * 2;
            return width - w.Skip(1).Sum();
        }
        double wantFirst = Math.Max(content[0], header[0]) + 8;
        double first = Try(Pad, false);
        _pad = Pad;
        if (first < Math.Min(wantFirst, 160)) { first = Try(6, false); _pad = 6; }
        if (first < Math.Min(wantFirst, 140)) { first = Try(6, true); _pad = 6; }
        if (first < Math.Min(wantFirst, 120))
        {
            double others = w.Skip(1).Sum();
            double minFirst = Math.Min(wantFirst, 120);
            double scale = Math.Max(0.5, (width - minFirst) / Math.Max(1, others));
            for (int c = 1; c < n; c++) w[c] *= scale;
            first = width - w.Skip(1).Sum();
        }
        w[0] = Math.Max(40, first);
        _widths = w;
        _lastWidth = width;
    }

    /// <summary>A text cut to a width with "…" when it doesn't fit.</summary>
    private static FormattedText Fit(FormattedText ft, double room)
    {
        if (ft.Width <= room || room < 8) return ft;
        ft.MaxTextWidth = room;
        ft.MaxLineCount = 1;
        ft.Trimming = TextTrimming.CharacterEllipsis;
        return ft;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, width, height));
        var t = Table;
        if (t == null || t.Columns.Count == 0) return;
        if (Math.Abs(width - _lastWidth) > 0.5 || _widths.Length != t.Columns.Count) Widths(width);
        var grid = new Pen(GridBrush, 1);
        var hoverBrush = ChartPalette.Resource("HoverOverlayBrush") ?? ChartPalette.Resource("SegmentBrush") ?? Brushes.LightGray;
        var success = ChartPalette.Resource("SuccessBrush") ?? Brushes.Green;
        var danger = ChartPalette.Resource("DangerBrush") ?? Brushes.Red;
        var faint = ChartPalette.Resource("TextFaintBrush") ?? MutedBrush;
        var track = ChartPalette.Resource("SegmentBrush") ?? Brushes.LightGray;
        var accent = ChartPalette.Resource("AccentBrush") ?? Brushes.Teal;

        // header
        double x = 0;
        for (int c = 0; c < t.Columns.Count; c++)
        {
            var col = t.Columns[c];
            var label = col.Header + (c == _sortColumn ? (_descending ? " ↓" : " ↑") : "");
            var ft = Text(label, 11.5, c == _sortColumn ? TextBrush : MutedBrush, bold: true);
            double room = _widths[c] - (c == 0 ? 8 : _pad * 2);
            bool cut = ft.Width > room;
            ft = Fit(ft, room);
            bool left = c == 0 || col.Left || cut;
            double tx = left ? x + (c == 0 ? 4 : _pad) : x + _widths[c] - _pad - ft.Width;
            dc.PushClip(new RectangleGeometry(new Rect(x, 0, _widths[c], HeaderHeight)));
            dc.DrawText(ft, new Point(tx, (HeaderHeight - ft.Height) / 2));
            dc.Pop();
            x += _widths[c];
        }
        dc.DrawLine(grid, new Point(0, HeaderHeight - 0.5), new Point(width, HeaderHeight - 0.5));

        if (_rows.Count == 0)
        {
            var e = Text(t.Empty, 12.5, MutedBrush);
            dc.DrawText(e, new Point(4, HeaderHeight + (RowHeight - e.Height) / 2));
            return;
        }
        var hover = Hover is { } hp ? HitIndex(hp) : -1;
        int visible = Visible;
        for (int i = 0; i < visible; i++)
        {
            var row = _rows[i];
            double y = HeaderHeight + i * RowHeight;
            if (i == hover && (row.Tag != null && RowCommand != null || row.Tip.Length > 0))
                dc.DrawRoundedRectangle(hoverBrush, null, new Rect(0, y + 1, width, RowHeight - 2), 6, 6);
            if (row.Bold) dc.DrawLine(grid, new Point(0, y + 0.5), new Point(width, y + 0.5));
            x = 0;
            for (int c = 0; c < t.Columns.Count; c++)
            {
                if (c >= row.Cells.Count) break;
                var cell = row.Cells[c];
                var brush = row.Faint && cell.Tone is 0 or 2 ? faint : cell.Tone switch { 1 => success, -1 => danger, 2 => MutedBrush, _ => TextBrush };
                var ft = Text(cell.Text, 12.5, brush, bold: row.Bold);
                bool left = c == 0 || t.Columns[c].Left;
                double cw = _widths[c];
                if (c > 0) ft = Fit(ft, cw - _pad * 2);
                double tx = left ? x + (c == 0 ? 4 : _pad) : x + cw - _pad - ft.Width;
                dc.PushClip(new RectangleGeometry(new Rect(x, y, cw, RowHeight)));
                double ty = y + (RowHeight - ft.Height) / 2 - (cell.Bar != null ? 2 : 0);
                if (c == 0 && ft.Width > cw - 8)
                {
                    ft.MaxTextWidth = Math.Max(10, cw - 8);
                    ft.MaxLineCount = 1;
                    ft.Trimming = TextTrimming.CharacterEllipsis;
                }
                dc.DrawText(ft, new Point(tx, ty));
                if (cell.Bar is { } share)
                {
                    double bw = cw - _pad * 2, bx = x + _pad, by = y + RowHeight - 7;
                    if (c == 0) { bx = x + 4; bw = Math.Min(cw - 12, 220); }
                    dc.DrawRoundedRectangle(track, null, new Rect(bx, by, Math.Max(0, bw), 3), 1.5, 1.5);
                    var fill = cell.BarTone switch { 1 => success, -1 => danger, 2 => MutedBrush, _ => accent };
                    double len = Math.Max(share > 0 ? 3 : 0, bw * Math.Clamp(share, 0, 1));
                    if (left) dc.DrawRoundedRectangle(fill, null, new Rect(bx, by, len, 3), 1.5, 1.5);
                    else dc.DrawRoundedRectangle(fill, null, new Rect(bx + bw - len, by, len, 3), 1.5, 1.5);
                }
                dc.Pop();
                x += cw;
            }
        }
        if (HasMore)
        {
            var more = Text($"Show all {_rows.Count}", 12.5, ChartPalette.Resource("AccentTextBrush") ?? accent, bold: true);
            dc.DrawText(more, new Point(4, HeaderHeight + visible * RowHeight + (RowHeight - more.Height) / 2));
        }
        if (hover >= 0 && hover < visible && _rows[hover].Tip.Length > 0 && Hover is { } at)
        {
            var lines = _rows[hover].Tip.Split('\n', 2);
            DrawTooltip(dc, new Point(at.X, HeaderHeight + hover * RowHeight + 2), lines[0], lines.Length > 1 ? lines[1] : "");
        }
    }

    private int HitIndex(Point p)
    {
        if (p.Y < HeaderHeight) return -1;
        int i = (int)((p.Y - HeaderHeight) / RowHeight);
        return i >= 0 && i < Visible ? i : -1;
    }

    private StatRow? HitRow(Point p) => HitIndex(p) is >= 0 and var i ? _rows[i] : null;

    private int HitHeader(Point p)
    {
        if (p.Y < 0 || p.Y >= HeaderHeight || _widths.Length == 0) return -1;
        double x = 0;
        for (int c = 0; c < _widths.Length; c++)
        {
            if (p.X >= x && p.X < x + _widths[c]) return c;
            x += _widths[c];
        }
        return -1;
    }

    private bool OnMore(Point p) => HasMore && p.Y >= HeaderHeight + Visible * RowHeight && p.Y < HeaderHeight + (Visible + 1) * RowHeight;

    private void OnClick(object sender, MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this);
        if (OnMore(p)) { _showAll = true; InvalidateMeasure(); InvalidateVisual(); return; }
        int header = HitHeader(p);
        if (header >= 0)
        {
            if (_sortColumn == header) _descending = !_descending;
            else { _sortColumn = header; _descending = header != 0; }
            Order();
            return;
        }
        if (HitRow(p) is { Tag: { } tag } && RowCommand is { } cmd && cmd.CanExecute(tag)) cmd.Execute(tag);
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        _lastWidth = -1;
    }
}

/// <summary>A bar of a <see cref="ResultBars"/> chart: its value (can be below zero), how much it counts (0–1 fades it), a tooltip.</summary>
public sealed record BarPoint(string Label, double Value, double Weight, string Detail, string ValueText = "");

/// <summary>
/// Columns above and below a zero line (results by hour, by day): green above, red below, faded when there are few games
/// behind a bar, every bar's details on hover.
/// </summary>
public sealed class ResultBars : ChartBase
{
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(nameof(Points), typeof(IEnumerable), typeof(ResultBars),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnItemsChanged));
    public IEnumerable? Points { get => (IEnumerable?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }

    /// <summary>How values are written on the axis: "%" (0.12 = 12%), or "" for plain numbers.</summary>
    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(nameof(Unit), typeof(string), typeof(ResultBars),
        new FrameworkPropertyMetadata("%", FrameworkPropertyMetadataOptions.AffectsRender));
    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }

    /// <summary>What the zero line means ("break-even").</summary>
    public static readonly DependencyProperty ZeroLabelProperty = DependencyProperty.Register(nameof(ZeroLabel), typeof(string), typeof(ResultBars),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));
    public string ZeroLabel { get => (string)GetValue(ZeroLabelProperty); set => SetValue(ZeroLabelProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var points = Points?.OfType<BarPoint>().ToList() ?? [];
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (points.Count == 0 || w < 60 || h < 50) return;
        const double left = 44, bottom = 22, top = 12;
        double plotW = w - left - 6, plotH = h - top - bottom;
        double max = Math.Max(0, points.Max(p => p.Value)), min = Math.Min(0, points.Min(p => p.Value));
        double span = NiceMax(Math.Max(1e-9, Math.Max(max, -min)));
        double hi = max > 0 ? span : 0, lo = min < 0 ? -span : 0;
        if (hi == 0 && lo == 0) hi = 1;
        double Y(double v) => top + plotH * (hi - v) / (hi - lo);
        var grid = new Pen(GridBrush, 1);
        foreach (var v in new[] { hi, 0, lo }.Distinct())
        {
            double y = Math.Round(Y(v)) + 0.5;
            dc.DrawLine(v == 0 ? new Pen(ChartPalette.Resource("StrokeStrongBrush") ?? GridBrush, 1.3) : grid, new Point(left, y), new Point(w - 4, y));
            var tick = Text(Tick(v), 10.5, MutedBrush);
            dc.DrawText(tick, new Point(left - tick.Width - 6, y - tick.Height / 2));
        }
        if (ZeroLabel.Length > 0)
        {
            var z = Text(ZeroLabel, 10, MutedBrush);
            dc.DrawText(z, new Point(w - 6 - z.Width, Y(0) - z.Height - 1));
        }
        double slot = plotW / points.Count;
        double bar = Math.Min(28, Math.Max(3, slot * 0.66));
        int hovered = Hover is { } hp && hp.X >= left ? Math.Clamp((int)((hp.X - left) / slot), 0, points.Count - 1) : -1;
        var up = ChartPalette.Resource("SuccessBrush") ?? Brushes.Green;
        var down = ChartPalette.Resource("DangerBrush") ?? Brushes.Red;
        int every = Math.Max(1, (int)Math.Ceiling(points.Count / Math.Max(1, plotW / 34)));
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            double x = left + slot * i + (slot - bar) / 2;
            double y0 = Y(0), y1 = Y(p.Value);
            var brush = (p.Value >= 0 ? up : down).Clone();
            brush.Opacity = (0.35 + 0.65 * Math.Clamp(p.Weight, 0, 1)) * (hovered >= 0 && hovered != i ? 0.6 : 1);
            brush.Freeze();
            var rect = new Rect(x, Math.Min(y0, y1), bar, Math.Max(p.Value == 0 ? 0 : 1, Math.Abs(y1 - y0)));
            if (rect.Height > 0) dc.DrawRoundedRectangle(brush, null, rect, Math.Min(3, bar / 3), Math.Min(3, bar / 3));
            if (i % every == 0)
            {
                var label = Text(p.Label, 10.5, MutedBrush);
                dc.DrawText(label, new Point(Math.Clamp(x + bar / 2 - label.Width / 2, 0, w - label.Width), h - bottom + 5));
            }
        }
        if (hovered >= 0)
        {
            var p = points[hovered];
            DrawTooltip(dc, new Point(left + slot * hovered + slot / 2, Math.Min(Y(0), Y(p.Value))), p.Detail.Length > 0 ? p.Detail : p.Label, p.ValueText.Length > 0 ? p.ValueText : Tick(p.Value));
        }
    }

    private string Tick(double v) => Unit == "%" ? (v > 0 ? "+" : v < 0 ? "−" : "") + Math.Abs(v * 100).ToString("0", CultureInfo.CurrentCulture) + "%"
        : (v < 0 ? "−" : "") + Compact(Math.Abs(v));
}

/// <summary>A cell of a <see cref="HeatGrid"/>: its value (−1…1, null = empty), how much it counts (fades it), a label, a tooltip.</summary>
public sealed record HeatCell(int Row, int Column, double? Value, double Weight, string Label, string Tip)
{
    /// <summary>What a click on the cell opens (the grid's CellCommand gets it); null = nothing.</summary>
    public object? Tag { get; init; }
    /// <summary>A ring around the cell (a hand they showed, today in a calendar).</summary>
    public bool Marked { get; init; }
}

/// <summary>
/// A grid of coloured cells: day × hour of your results, or the 169 starting hands. Green above zero, red below, the
/// strength of the colour from the value and how many games or hands are behind it; details on hover.
/// </summary>
public sealed class HeatGrid : ChartBase
{
    public static readonly DependencyProperty CellsProperty = DependencyProperty.Register(nameof(Cells), typeof(IEnumerable), typeof(HeatGrid),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure, OnItemsChanged));
    public IEnumerable? Cells { get => (IEnumerable?)GetValue(CellsProperty); set => SetValue(CellsProperty, value); }

    public static readonly DependencyProperty RowLabelsProperty = DependencyProperty.Register(nameof(RowLabels), typeof(IList), typeof(HeatGrid),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));
    public IList? RowLabels { get => (IList?)GetValue(RowLabelsProperty); set => SetValue(RowLabelsProperty, value); }

    public static readonly DependencyProperty ColumnLabelsProperty = DependencyProperty.Register(nameof(ColumnLabels), typeof(IList), typeof(HeatGrid),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public IList? ColumnLabels { get => (IList?)GetValue(ColumnLabelsProperty); set => SetValue(ColumnLabelsProperty, value); }

    /// <summary>Square cells (the hand grid) instead of cells that fill the width.</summary>
    public static readonly DependencyProperty SquareProperty = DependencyProperty.Register(nameof(Square), typeof(bool), typeof(HeatGrid),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));
    public bool Square { get => (bool)GetValue(SquareProperty); set => SetValue(SquareProperty, value); }

    /// <summary>One colour from light to strong for values 0–1 (how often), instead of green above zero and red below.</summary>
    public static readonly DependencyProperty SequentialProperty = DependencyProperty.Register(nameof(Sequential), typeof(bool), typeof(HeatGrid),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public bool Sequential { get => (bool)GetValue(SequentialProperty); set => SetValue(SequentialProperty, value); }

    /// <summary>Show each cell's label inside it (the hand grid).</summary>
    public static readonly DependencyProperty CellTextProperty = DependencyProperty.Register(nameof(CellText), typeof(bool), typeof(HeatGrid),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public bool CellText { get => (bool)GetValue(CellTextProperty); set => SetValue(CellTextProperty, value); }

    public static readonly DependencyProperty MaxCellProperty = DependencyProperty.Register(nameof(MaxCell), typeof(double), typeof(HeatGrid),
        new FrameworkPropertyMetadata(46.0, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));
    public double MaxCell { get => (double)GetValue(MaxCellProperty); set => SetValue(MaxCellProperty, value); }

    /// <summary>Runs with a clicked cell's <see cref="HeatCell.Tag"/> (1.4.9).</summary>
    public static readonly DependencyProperty CellCommandProperty = DependencyProperty.Register(nameof(CellCommand), typeof(System.Windows.Input.ICommand), typeof(HeatGrid));
    public System.Windows.Input.ICommand? CellCommand { get => (System.Windows.Input.ICommand?)GetValue(CellCommandProperty); set => SetValue(CellCommandProperty, value); }

    public HeatGrid()
    {
        MouseLeftButtonUp += (_, e) =>
        {
            if (CellCommand is not { } command || CellAt(e.GetPosition(this)) is not { Tag: { } tag } || !command.CanExecute(tag)) return;
            command.Execute(tag);
            e.Handled = true;
        };
        MouseMove += (_, e) =>
        {
            bool hit = CellCommand != null && CellAt(e.GetPosition(this)) is { Tag: not null };
            Cursor = hit ? System.Windows.Input.Cursors.Hand : null;
        };
    }

    private HeatCell? CellAt(Point p)
    {
        double cell = CellSize(ActualWidth), rowH = Square ? cell : Math.Min(cell, 26);
        if (p.X < LeftLabels || p.Y < TopLabels) return null;
        int col = (int)((p.X - LeftLabels) / cell), row = (int)((p.Y - TopLabels) / rowH);
        return Cells?.OfType<HeatCell>().FirstOrDefault(c => c.Row == row && c.Column == col);
    }

    private int RowCount => Math.Max(RowLabels?.Count ?? 0, (Cells?.OfType<HeatCell>().Select(c => c.Row + 1).DefaultIfEmpty(0).Max()) ?? 0);
    private int ColumnCount => Math.Max(ColumnLabels?.Count ?? 0, (Cells?.OfType<HeatCell>().Select(c => c.Column + 1).DefaultIfEmpty(0).Max()) ?? 0);
    private double LeftLabels => RowLabels is { Count: > 0 } ? 40 : 0;
    private double TopLabels => ColumnLabels is { Count: > 0 } ? 18 : 0;

    private double CellSize(double width)
    {
        int cols = Math.Max(1, ColumnCount);
        return Math.Min(MaxCell, Math.Max(10, (width - LeftLabels) / cols));
    }

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 600 : available.Width;
        double cell = CellSize(width);
        double rowH = Square ? cell : Math.Min(cell, 26);
        return new Size(width, TopLabels + RowCount * rowH + 2);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var cells = Cells?.OfType<HeatCell>().ToList() ?? [];
        double w = ActualWidth;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight));
        int rows = RowCount, cols = ColumnCount;
        if (rows == 0 || cols == 0) return;
        double cell = CellSize(w), rowH = Square ? cell : Math.Min(cell, 26), gap = 2;
        var up = (ChartPalette.Resource("SuccessBrush") as SolidColorBrush)?.Color ?? Colors.Green;
        var down = (ChartPalette.Resource("DangerBrush") as SolidColorBrush)?.Color ?? Colors.Red;
        var empty = ChartPalette.Resource("SegmentBrush") ?? Brushes.LightGray;
        if (RowLabels != null)
            for (int r = 0; r < RowLabels.Count; r++)
            {
                var t = Text(RowLabels[r]?.ToString() ?? "", 10.5, MutedBrush);
                dc.DrawText(t, new Point(0, TopLabels + r * rowH + (rowH - t.Height) / 2));
            }
        if (ColumnLabels != null)
        {
            int every = Math.Max(1, (int)Math.Ceiling(28 / cell));
            for (int c = 0; c < ColumnLabels.Count; c += every)
            {
                var t = Text(ColumnLabels[c]?.ToString() ?? "", 10, MutedBrush);
                dc.DrawText(t, new Point(LeftLabels + c * cell + (cell - t.Width) / 2, 0));
            }
        }
        HeatCell? hovered = null;
        foreach (var c in cells)
        {
            var rect = new Rect(LeftLabels + c.Column * cell + gap / 2, TopLabels + c.Row * rowH + gap / 2, Math.Max(1, cell - gap), Math.Max(1, rowH - gap));
            Brush fill;
            if (c.Value is not { } v) fill = empty;
            else if (Sequential)
            {
                var accent = (ChartPalette.Resource("AccentBrush") as SolidColorBrush)?.Color ?? Colors.Teal;
                double strength = Math.Clamp(v, 0, 1) * (0.45 + 0.55 * Math.Clamp(c.Weight, 0, 1));
                fill = new SolidColorBrush(Color.FromArgb((byte)(v <= 0 ? 34 : 50 + 205 * strength), accent.R, accent.G, accent.B));
            }
            else
            {
                var color = v >= 0 ? up : down;
                double strength = Math.Clamp(Math.Abs(v), 0, 1) * (0.35 + 0.65 * Math.Clamp(c.Weight, 0, 1));
                byte alpha = (byte)(40 + 215 * Math.Clamp(strength, 0, 1));
                fill = new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
            }
            bool isHover = Hover is { } hp && rect.Contains(hp);
            if (isHover) hovered = c;
            dc.DrawRoundedRectangle(fill, isHover ? new Pen(TextBrush, 1.2) : c.Marked ? new Pen(ChartPalette.Resource("WarningBrush") ?? TextBrush, 2) : null, rect, 3, 3);
            if (CellText && c.Label.Length > 0 && cell >= 22)
            {
                var t = Text(c.Label, Math.Min(11, cell * 0.32), c.Value is { } vv && Math.Abs(vv) > 0.55 ? Brushes.White : TextBrush);
                dc.DrawText(t, new Point(rect.X + (rect.Width - t.Width) / 2, rect.Y + (rect.Height - t.Height) / 2));
            }
        }
        if (hovered != null)
        {
            var lines = hovered.Tip.Split('\n', 2);
            DrawTooltip(dc, new Point(LeftLabels + hovered.Column * cell + cell / 2, TopLabels + hovered.Row * rowH), lines[0], lines.Length > 1 ? lines[1] : "");
        }
    }
}

/// <summary>
/// The style map (1.4.9, Head to head → Their style): how many hands a player plays across (VPIP), how many of those they raise
/// up, with the four classic types as quarters — tight/loose at half the hands, passive/aggressive at raising 55% of them.
/// Them, you and the average opponent are marked; other regulars are faint dots.
/// </summary>
public sealed class StyleMap : ChartBase
{
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(nameof(Points), typeof(IEnumerable), typeof(StyleMap),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnItemsChanged));
    public IEnumerable? Points { get => (IEnumerable?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        var points = Points?.OfType<Services.Poker.StylePoint>().ToList() ?? [];
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        if (w < 120 || h < 100) return;
        const double left = 34, bottom = 24, top = 8, right = 8;
        double pw = w - left - right, ph = h - top - bottom;
        double X(double v) => left + pw * Math.Clamp(v, 0, 1);
        double Y(double v) => top + ph * (1 - Math.Clamp(v, 0, 1));
        var quarter = ChartPalette.Resource("SegmentBrush") ?? Brushes.LightGray;
        dc.DrawRoundedRectangle(quarter, null, new Rect(left, top, pw, ph), 6, 6);
        var line = new Pen(ChartPalette.Resource("StrokeStrongBrush") ?? GridBrush, 1);
        dc.DrawLine(line, new Point(X(0.5), top), new Point(X(0.5), top + ph));
        dc.DrawLine(line, new Point(left, Y(0.55)), new Point(left + pw, Y(0.55)));
        void Corner(string text, double x, double y, bool alignRight, bool alignBottom)
        {
            var t = Text(text, 10.5, MutedBrush);
            dc.DrawText(t, new Point(alignRight ? x - t.Width - 6 : x + 6, alignBottom ? y - t.Height - 4 : y + 4));
        }
        Corner("Tight-aggressive", left, top, false, false);
        Corner("Loose-aggressive", left + pw, top, true, false);
        Corner("Tight-passive", left, top + ph, false, true);
        Corner("Loose-passive", left + pw, top + ph, true, true);
        foreach (var v in new[] { 0.25, 0.5, 0.75, 1.0 })
        {
            var tx = Text(v.ToString("P0", CultureInfo.CurrentCulture), 10, MutedBrush);
            dc.DrawText(tx, new Point(X(v) - tx.Width / 2, top + ph + 4));
            var ty = Text(v.ToString("P0", CultureInfo.CurrentCulture), 10, MutedBrush);
            dc.DrawText(ty, new Point(left - ty.Width - 4, Y(v) - ty.Height / 2));
        }
        var accent = ChartPalette.Resource("AccentBrush") ?? Brushes.Teal;
        var you = ChartPalette.Series(2);
        Services.Poker.StylePoint? hovered = null;
        double best = 14;
        foreach (var p in points.OrderBy(p => p.Kind == Services.Poker.StylePoint.Other ? 0 : 1).ThenByDescending(p => p.Kind))
        {
            var c = new Point(X(p.X), Y(p.Y));
            if (Hover is { } hp)
            {
                double d = (hp - c).Length;
                if (d < best) { best = d; hovered = p; }
            }
            switch (p.Kind)
            {
                case Services.Poker.StylePoint.Other:
                    var faint = MutedBrush.Clone();
                    faint.Opacity = 0.35;
                    faint.Freeze();
                    dc.DrawEllipse(faint, null, c, 3, 3);
                    break;
                case Services.Poker.StylePoint.Pool:
                    dc.DrawEllipse(null, new Pen(TextBrush, 1.6) { DashStyle = DashStyles.Dash }, c, 7, 7);
                    break;
                case Services.Poker.StylePoint.You:
                    dc.DrawEllipse(you, new Pen(SurfaceBrush, 2), c, 6.5, 6.5);
                    break;
                default:
                    dc.DrawEllipse(accent, new Pen(SurfaceBrush, 2.5), c, 9, 9);
                    break;
            }
            if (p.Kind != Services.Poker.StylePoint.Other)
            {
                var label = Text(p.Label, 11, TextBrush, bold: p.Kind == Services.Poker.StylePoint.Them);
                double lx = c.X + 12, ly = c.Y - label.Height / 2;
                if (lx + label.Width > w - 2) lx = c.X - 12 - label.Width;
                dc.DrawText(label, new Point(lx, ly));
            }
        }
        var axis = Text("plays a hand (VPIP) →   ↑ raises what it plays", 10, MutedBrush);
        dc.DrawText(axis, new Point(Math.Max(left, left + pw - axis.Width), h - axis.Height));
        if (hovered != null) DrawTooltip(dc, new Point(X(hovered.X), Y(hovered.Y)), hovered.Label, hovered.Tip);
    }
}
