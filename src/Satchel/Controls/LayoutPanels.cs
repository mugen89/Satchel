using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Satchel.Controls;

/// <summary>
/// The video page's player column: a header (child 0), the video (child 1) and details below it (the rest).
/// The video is as large as the column allows while keeping its 16:9 shape — limited by the width on a narrow window and
/// by the height on a wide one — so it is never cut off. The header and the details line up with the video.
/// When the window is short, the last child (the "up next" row) steps aside to give the video room.
/// <see cref="IsFullStage"/> leaves only the video, centred and letterboxed (full screen).
/// </summary>
public sealed class VideoStagePanel : Panel
{
    public static readonly DependencyProperty AspectRatioProperty = DependencyProperty.Register(nameof(AspectRatio), typeof(double), typeof(VideoStagePanel),
        new FrameworkPropertyMetadata(16.0 / 9.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty MinStageHeightProperty = DependencyProperty.Register(nameof(MinStageHeight), typeof(double), typeof(VideoStagePanel),
        new FrameworkPropertyMetadata(150.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty MinContentWidthProperty = DependencyProperty.Register(nameof(MinContentWidth), typeof(double), typeof(VideoStagePanel),
        new FrameworkPropertyMetadata(560.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty IsFullStageProperty = DependencyProperty.Register(nameof(IsFullStage), typeof(bool), typeof(VideoStagePanel),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public VideoStagePanel() => ClipToBounds = true;

    public double AspectRatio { get => (double)GetValue(AspectRatioProperty); set => SetValue(AspectRatioProperty, value); }
    public double MinStageHeight { get => (double)GetValue(MinStageHeightProperty); set => SetValue(MinStageHeightProperty, value); }
    /// <summary>The header and the details are at least this wide (or the column's width), even when the video is narrower.</summary>
    public double MinContentWidth { get => (double)GetValue(MinContentWidthProperty); set => SetValue(MinContentWidthProperty, value); }
    public bool IsFullStage { get => (bool)GetValue(IsFullStageProperty); set => SetValue(IsFullStageProperty, value); }

    /// <summary>The video's box from the last layout (for tests).</summary>
    public Rect StageRect { get; private set; }

    /// <summary>The last child was left out for lack of room (for tests).</summary>
    public bool DroppedLast { get; private set; }

    private Size _stage;
    private double _contentWidth;
    private bool _dropLast;

    private double Ratio => AspectRatio > 0.1 ? AspectRatio : 16.0 / 9.0;

    protected override Size MeasureOverride(Size available)
    {
        var children = InternalChildren;
        if (children.Count < 2) return default;
        double w = double.IsInfinity(available.Width) ? 1280 : available.Width;
        double h = available.Height;

        if (IsFullStage)
        {
            _stage = Fit(w, double.IsInfinity(h) ? w / Ratio : h);
            for (int i = 0; i < children.Count; i++) children[i].Measure(i == 1 ? _stage : default);
            _dropLast = false;
            return new Size(w, double.IsInfinity(h) ? _stage.Height : h);
        }

        // Pass 1 at the full width, pass 2 at the width the header and details really get (they line up with the video).
        double contentWidth = w;
        double total = 0;
        for (int pass = 0; pass < 2; pass++)
        {
            double header = MeasureAt(children[0], contentWidth);
            double details = 0, last = 0;
            for (int i = 2; i < children.Count; i++)
            {
                last = MeasureAt(children[i], contentWidth);
                details += last;
            }
            double ideal = w / Ratio;
            double room = h - header - details;
            _dropLast = false;
            if (!double.IsInfinity(h) && children.Count > 2 && room < Math.Min(ideal, 420) && h - header - (details - last) > room)
            {
                // Short window: the last row (up next) gives its place to the video.
                _dropLast = true;
                details -= last;
                room = h - header - details;
            }
            double stageHeight = double.IsInfinity(h) ? ideal : Math.Clamp(room, Math.Min(MinStageHeight, ideal), ideal);
            _stage = Fit(w, stageHeight);
            contentWidth = Math.Min(w, Math.Max(_stage.Width, MinContentWidth));
            total = header + _stage.Height + details;
        }
        _contentWidth = contentWidth;
        children[1].Measure(_stage);
        if (_dropLast) children[^1].Measure(new Size(contentWidth, double.PositiveInfinity));
        return new Size(w, double.IsInfinity(h) ? total : Math.Min(total, h));
    }

    private static double MeasureAt(UIElement child, double width)
    {
        child.Measure(new Size(width, double.PositiveInfinity));
        return child.Visibility == Visibility.Collapsed ? 0 : child.DesiredSize.Height;
    }

    /// <summary>The largest box of the video's shape that fits in this space.</summary>
    private Size Fit(double width, double height)
    {
        double sw = Math.Min(width, height * Ratio);
        if (sw < 1) sw = Math.Max(1, width);
        return new Size(Math.Floor(sw), Math.Floor(sw / Ratio));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var children = InternalChildren;
        if (children.Count < 2) return final;
        double w = final.Width;
        if (IsFullStage)
        {
            var stage = Fit(w, final.Height);
            StageRect = new Rect((w - stage.Width) / 2, (final.Height - stage.Height) / 2, stage.Width, stage.Height);
            for (int i = 0; i < children.Count; i++) children[i].Arrange(i == 1 ? StageRect : new Rect(0, -10000, 0, 0));
            DroppedLast = false;
            return final;
        }
        double x = Math.Max(0, (w - _contentWidth) / 2);
        double y = 0;
        double headerHeight = children[0].Visibility == Visibility.Collapsed ? 0 : children[0].DesiredSize.Height;
        children[0].Arrange(new Rect(x, y, _contentWidth, headerHeight));
        y += headerHeight;
        StageRect = new Rect(Math.Max(0, (w - _stage.Width) / 2), y, _stage.Width, _stage.Height);
        children[1].Arrange(StageRect);
        y += _stage.Height;
        for (int i = 2; i < children.Count; i++)
        {
            var child = children[i];
            if (_dropLast && i == children.Count - 1)
            {
                child.Arrange(new Rect(x, final.Height + 10000, _contentWidth, child.DesiredSize.Height));
                continue;
            }
            double h = child.Visibility == Visibility.Collapsed ? 0 : child.DesiredSize.Height;
            child.Arrange(new Rect(x, y, _contentWidth, h));
            y += h;
        }
        DroppedLast = _dropLast;
        return final;
    }
}

/// <summary>
/// A page header: the title (child 0) on the left and the buttons (child 1) on the right — or, when the window is too
/// narrow for both on one line, the buttons go under the title instead of squeezing it to "G…".
/// </summary>
public sealed class HeaderBar : Panel
{
    public static readonly DependencyProperty MinTitleWidthProperty = DependencyProperty.Register(nameof(MinTitleWidth), typeof(double), typeof(HeaderBar),
        new FrameworkPropertyMetadata(220.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(nameof(Gap), typeof(double), typeof(HeaderBar),
        new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>The title keeps at least this much room on one line; with less, the buttons wrap below.</summary>
    public double MinTitleWidth { get => (double)GetValue(MinTitleWidthProperty); set => SetValue(MinTitleWidthProperty, value); }
    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }

    /// <summary>The buttons are on a line of their own (for tests).</summary>
    public bool IsWrapped { get; private set; }

    protected override Size MeasureOverride(Size available)
    {
        var children = InternalChildren;
        if (children.Count == 0) return default;
        var title = children[0];
        var actions = children.Count > 1 ? children[1] : null;
        double w = double.IsInfinity(available.Width) ? 10_000 : available.Width;
        actions?.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double aw = actions?.DesiredSize.Width ?? 0, ah = actions?.DesiredSize.Height ?? 0;
        IsWrapped = actions != null && aw + Gap + MinTitleWidth > w;
        if (!IsWrapped)
        {
            title.Measure(new Size(Math.Max(0, w - aw - (actions != null ? Gap : 0)), double.PositiveInfinity));
            return new Size(double.IsInfinity(available.Width) ? title.DesiredSize.Width + aw + Gap : w, Math.Max(title.DesiredSize.Height, ah));
        }
        title.Measure(new Size(w, double.PositiveInfinity));
        actions!.Measure(new Size(w, double.PositiveInfinity));
        return new Size(w, title.DesiredSize.Height + 8 + actions.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var children = InternalChildren;
        if (children.Count == 0) return final;
        var title = children[0];
        var actions = children.Count > 1 ? children[1] : null;
        if (!IsWrapped)
        {
            double aw = actions?.DesiredSize.Width ?? 0;
            double tw = Math.Max(0, final.Width - aw - (actions != null ? Gap : 0));
            title.Arrange(new Rect(0, (final.Height - title.DesiredSize.Height) / 2, tw, title.DesiredSize.Height));
            actions?.Arrange(new Rect(final.Width - aw, (final.Height - actions.DesiredSize.Height) / 2, aw, actions.DesiredSize.Height));
            return final;
        }
        title.Arrange(new Rect(0, 0, final.Width, title.DesiredSize.Height));
        actions!.Arrange(new Rect(0, title.DesiredSize.Height + 8, Math.Min(final.Width, actions.DesiredSize.Width), actions.DesiredSize.Height));
        return final;
    }
}

/// <summary>
/// A wrapping grid of cards that uses the whole width: as many columns as fit at <see cref="MinItemWidth"/>, and the
/// cards stretch to share what's left — no ragged gap at the right on wide screens.
/// </summary>
public sealed class AdaptiveWrapPanel : Panel
{
    public static readonly DependencyProperty MinItemWidthProperty = DependencyProperty.Register(nameof(MinItemWidth), typeof(double), typeof(AdaptiveWrapPanel),
        new FrameworkPropertyMetadata(240.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(nameof(Spacing), typeof(double), typeof(AdaptiveWrapPanel),
        new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty RowSpacingProperty = DependencyProperty.Register(nameof(RowSpacing), typeof(double), typeof(AdaptiveWrapPanel),
        new FrameworkPropertyMetadata(20.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>At most this many columns (0 = as many as fit).</summary>
    public static readonly DependencyProperty MaxColumnsProperty = DependencyProperty.Register(nameof(MaxColumns), typeof(int), typeof(AdaptiveWrapPanel),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Even rows rather than a lone card on the last one (four cards in three columns become two and two).</summary>
    public static readonly DependencyProperty BalancedProperty = DependencyProperty.Register(nameof(Balanced), typeof(bool), typeof(AdaptiveWrapPanel),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double MinItemWidth { get => (double)GetValue(MinItemWidthProperty); set => SetValue(MinItemWidthProperty, value); }
    public double Spacing { get => (double)GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
    public double RowSpacing { get => (double)GetValue(RowSpacingProperty); set => SetValue(RowSpacingProperty, value); }
    public int MaxColumns { get => (int)GetValue(MaxColumnsProperty); set => SetValue(MaxColumnsProperty, value); }
    public bool Balanced { get => (bool)GetValue(BalancedProperty); set => SetValue(BalancedProperty, value); }

    /// <summary>Columns and card width from the last layout (for tests).</summary>
    public int Columns { get; private set; }
    public double ItemWidth { get; private set; }

    private readonly List<double> _rows = [];

    private (int Columns, double ItemWidth) Grid(double width)
    {
        double min = Math.Max(40, MinItemWidth);
        int columns = double.IsInfinity(width) ? Math.Max(1, InternalChildren.Count) : Math.Max(1, (int)((width + Spacing) / (min + Spacing)));
        if (MaxColumns > 0) columns = Math.Min(columns, MaxColumns);
        int count = InternalChildren.Count;
        if (Balanced && count > columns)
        {
            int rows = (count + columns - 1) / columns;
            columns = (count + rows - 1) / rows;
        }
        double item = double.IsInfinity(width) ? min : Math.Floor((width - Spacing * (columns - 1)) / columns);
        return (columns, Math.Max(1, item));
    }

    protected override Size MeasureOverride(Size available)
    {
        (Columns, ItemWidth) = Grid(available.Width);
        _rows.Clear();
        double height = 0, row = 0;
        int count = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(ItemWidth, double.PositiveInfinity));
            if (child.Visibility == Visibility.Collapsed) continue;
            row = Math.Max(row, child.DesiredSize.Height);
            if (++count % Columns == 0)
            {
                _rows.Add(row);
                height += row + RowSpacing;
                row = 0;
            }
        }
        if (count % Columns != 0) { _rows.Add(row); height += row; }
        else if (_rows.Count > 0) height -= RowSpacing;
        double width = double.IsInfinity(available.Width) ? Columns * ItemWidth + (Columns - 1) * Spacing : available.Width;
        return new Size(width, Math.Max(0, height));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (columns, item) = Grid(final.Width);
        int index = 0;
        double y = 0;
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) { child.Arrange(default); continue; }
            int column = index % columns, row = index / columns;
            double rowHeight = row < _rows.Count ? _rows[row] : child.DesiredSize.Height;
            child.Arrange(new Rect(column * (item + Spacing), y, item, rowHeight));
            if (column == columns - 1) y += rowHeight + RowSpacing;
            index++;
        }
        return final;
    }
}

/// <summary>
/// Board columns side by side that fill the visible width when there's room (each between <see cref="ColumnMinWidth"/> and
/// <see cref="ColumnMaxWidth"/>), and scroll sideways when there are too many. Works inside a horizontal ScrollViewer.
/// </summary>
public sealed class FillColumnsPanel : Panel
{
    public static readonly DependencyProperty ColumnMinWidthProperty = DependencyProperty.Register(nameof(ColumnMinWidth), typeof(double), typeof(FillColumnsPanel),
        new FrameworkPropertyMetadata(240.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty ColumnMaxWidthProperty = DependencyProperty.Register(nameof(ColumnMaxWidth), typeof(double), typeof(FillColumnsPanel),
        new FrameworkPropertyMetadata(360.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(nameof(Spacing), typeof(double), typeof(FillColumnsPanel),
        new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double ColumnMinWidth { get => (double)GetValue(ColumnMinWidthProperty); set => SetValue(ColumnMinWidthProperty, value); }
    public double ColumnMaxWidth { get => (double)GetValue(ColumnMaxWidthProperty); set => SetValue(ColumnMaxWidthProperty, value); }
    public double Spacing { get => (double)GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }

    /// <summary>The column width from the last layout (for tests).</summary>
    public double ColumnWidth { get; private set; }

    private ScrollViewer? _scroll;

    public FillColumnsPanel()
    {
        Loaded += (_, _) =>
        {
            _scroll = FindScrollViewer();
            if (_scroll != null) _scroll.SizeChanged += OnViewportChanged;
            InvalidateMeasure();
        };
        Unloaded += (_, _) =>
        {
            if (_scroll != null) _scroll.SizeChanged -= OnViewportChanged;
            _scroll = null;
        };
    }

    private void OnViewportChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) InvalidateMeasure();
    }

    private ScrollViewer? FindScrollViewer()
    {
        DependencyObject? node = this;
        while (node != null && node is not ScrollViewer) node = VisualTreeHelper.GetParent(node);
        return node as ScrollViewer;
    }

    protected override Size MeasureOverride(Size available)
    {
        var visible = InternalChildren.Cast<UIElement>().Where(c => c.Visibility != Visibility.Collapsed).ToList();
        int n = Math.Max(1, visible.Count);
        double viewport = !double.IsInfinity(available.Width) ? available.Width
            : _scroll is { ViewportWidth: > 0 } s ? s.ViewportWidth : n * ColumnMinWidth + (n - 1) * Spacing;
        double min = Math.Max(60, ColumnMinWidth), max = Math.Max(min, ColumnMaxWidth);
        ColumnWidth = Math.Floor(Math.Clamp((viewport - Spacing * (n - 1)) / n, min, max));
        double height = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(ColumnWidth, available.Height));
            if (child.Visibility != Visibility.Collapsed) height = Math.Max(height, child.DesiredSize.Height);
        }
        double width = visible.Count * ColumnWidth + Math.Max(0, visible.Count - 1) * Spacing;
        return new Size(width, double.IsInfinity(available.Height) ? height : available.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double x = 0;
        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) { child.Arrange(default); continue; }
            child.Arrange(new Rect(x, 0, ColumnWidth, final.Height));
            x += ColumnWidth + Spacing;
        }
        return final;
    }
}
