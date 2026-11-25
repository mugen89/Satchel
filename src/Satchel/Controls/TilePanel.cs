using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Satchel.Behaviors;
using Satchel.Core;

namespace Satchel.Controls;

/// <summary>An item of a <see cref="TilePanel"/> that takes a whole line (a group's name).</summary>
public interface ITileHeader;

/// <summary>
/// Rows or tiles of one size that only exist while they can be seen (1.5.15): a list of thousands scrolls and opens as
/// quickly as a short one. With <see cref="MinItemWidth"/> 0 it's a list (one column); otherwise as many columns as fit, the
/// tiles sharing the width. Items marked <see cref="ITileHeader"/> take a line of their own. Goes in an ItemsControl whose
/// template has a ScrollViewer with CanContentScroll. Items that change places glide there, as in the other lists.
/// </summary>
public sealed class TilePanel : VirtualizingPanel, IScrollInfo
{
    private static DependencyProperty Number(string name, double value) => DependencyProperty.Register(name, typeof(double), typeof(TilePanel),
        new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsMeasure, (d, _) => ((TilePanel)d)._stale = true));

    /// <summary>The narrowest a tile gets; 0 = one column.</summary>
    public static readonly DependencyProperty MinItemWidthProperty = Number(nameof(MinItemWidth), 0);
    /// <summary>An item's height, besides the part that follows its width (<see cref="ItemRatio"/>).</summary>
    public static readonly DependencyProperty ItemHeightProperty = Number(nameof(ItemHeight), 56);
    /// <summary>The part of the height that follows the width (9/16 for a picture on top).</summary>
    public static readonly DependencyProperty ItemRatioProperty = Number(nameof(ItemRatio), 0);
    public static readonly DependencyProperty SpacingProperty = Number(nameof(Spacing), 14);
    public static readonly DependencyProperty RowSpacingProperty = Number(nameof(RowSpacing), 2);
    public static readonly DependencyProperty HeaderHeightProperty = Number(nameof(HeaderHeight), 44);

    public double MinItemWidth { get => (double)GetValue(MinItemWidthProperty); set => SetValue(MinItemWidthProperty, value); }
    public double ItemHeight { get => (double)GetValue(ItemHeightProperty); set => SetValue(ItemHeightProperty, value); }
    public double ItemRatio { get => (double)GetValue(ItemRatioProperty); set => SetValue(ItemRatioProperty, value); }
    public double Spacing { get => (double)GetValue(SpacingProperty); set => SetValue(SpacingProperty, value); }
    public double RowSpacing { get => (double)GetValue(RowSpacingProperty); set => SetValue(RowSpacingProperty, value); }
    public double HeaderHeight { get => (double)GetValue(HeaderHeightProperty); set => SetValue(HeaderHeightProperty, value); }

    // where every item goes (content coordinates)
    private double[] _top = [];
    private int[] _column = [];
    private bool[] _isHeader = [];
    private double _laidWidth = -1;
    private bool _stale = true;
    private double _total;
    private int _first = -1, _last = -1;

    /// <summary>The last layout (tests): columns, a tile's size, and which items exist.</summary>
    public int Columns { get; private set; } = 1;
    public double TileWidth { get; private set; }
    public double TileHeight { get; private set; }
    public (int First, int Last) Realized => (_first, _last);

    private void Layout(double width)
    {
        var items = ItemsControl.GetItemsOwner(this)?.Items;
        int n = items?.Count ?? 0;
        if (!_stale && n == _top.Length && Math.Abs(width - _laidWidth) < 0.5) return;
        _stale = false;
        _laidWidth = width;
        if (MinItemWidth <= 0)
        {
            Columns = 1;
            TileWidth = width;
        }
        else
        {
            Columns = Math.Max(1, (int)((width + Spacing) / (Math.Max(40, MinItemWidth) + Spacing)));
            TileWidth = Math.Max(1, Math.Floor((width - Spacing * (Columns - 1)) / Columns));
        }
        TileHeight = Math.Round(ItemHeight + TileWidth * ItemRatio);
        _top = new double[n];
        _column = new int[n];
        _isHeader = new bool[n];
        double y = 0;
        int column = 0;
        for (int i = 0; i < n; i++)
        {
            if (items![i] is ITileHeader)
            {
                if (column > 0) { y += TileHeight + RowSpacing; column = 0; }
                _isHeader[i] = true;
                _top[i] = y;
                y += HeaderHeight;
                continue;
            }
            _top[i] = y;
            _column[i] = column;
            if (++column == Columns) { column = 0; y += TileHeight + RowSpacing; }
        }
        if (column > 0) y += TileHeight + RowSpacing;
        _total = Math.Max(0, y - (n > 0 && !_isHeader[n - 1] ? RowSpacing : 0));
    }

    /// <summary>An item's place in the content (not shifted by the scrolling).</summary>
    public Rect RectOf(int index) => index < 0 || index >= _top.Length ? Rect.Empty
        : _isHeader[index] ? new Rect(0, _top[index], Math.Max(0, _laidWidth), HeaderHeight)
        : new Rect(_column[index] * (TileWidth + Spacing), _top[index], TileWidth, TileHeight);

    /// <summary>The items between these heights of the content.</summary>
    private (int First, int Last) Range(double from, double to)
    {
        int n = _top.Length;
        if (n == 0) return (0, -1);
        // the first item whose bottom is past "from": tops only grow, so it can be searched for
        int lo = 0, hi = n - 1;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (RectOf(mid).Bottom >= from) hi = mid;
            else lo = mid + 1;
        }
        int first = lo;
        // the whole line it's on
        while (first > 0 && !_isHeader[first] && _column[first] > 0) first--;
        int last = first;
        while (last + 1 < n && _top[last + 1] <= to) last++;
        return (first, last);
    }

    protected override Size MeasureOverride(Size available)
    {
        double width = double.IsInfinity(available.Width) ? 900 : available.Width;
        Layout(width);
        bool endless = double.IsInfinity(available.Height);
        double height = endless ? _total : available.Height;
        UpdateScroll(new Size(width, _total), new Size(width, height));

        // what can be seen, and half as much above and below it (so scrolling doesn't make rows at every step);
        // rows a little further out are kept if they exist (a list that shrinks by a line doesn't throw one away just made)
        double margin = endless ? 0 : Math.Max(160, height * 0.5);
        double slack = endless ? 0 : margin + Math.Max(240, height * 0.25);
        var (first, last) = Range(_offset - margin, _offset + height + margin);
        Realize(first, last, Range(_offset - slack, _offset + height + slack));
        // a short list doesn't ask for more room than its rows need
        return new Size(width, Math.Min(height, _total));
    }

    private void Realize(int first, int last, (int First, int Last) keep)
    {
        // asking for the children makes the generator
        var children = InternalChildren;
        if (ItemContainerGenerator is not { } generator) return;
        if (last >= first)
        {
            var start = generator.GeneratorPositionFromIndex(first);
            int at = start.Offset == 0 ? start.Index : start.Index + 1;
            using (generator.StartAt(start, GeneratorDirection.Forward, true))
            {
                for (int i = first; i <= last; i++, at++)
                {
                    if (generator.GenerateNext(out _) is not UIElement child) break;
                    // Not among the children at its place: a new container — or one used before for another item, which the
                    // generator doesn't call new (so its "newly realized" isn't what to go by).
                    if (at >= children.Count || !ReferenceEquals(children[at], child))
                    {
                        if (at >= children.Count) AddInternalChild(child);
                        else InsertInternalChild(at, child);
                        generator.PrepareItemContainer(child);
                        // a container used before for another item: nothing of its gliding or fading stays
                        child.BeginAnimation(OpacityProperty, null);
                        child.ClearValue(OpacityProperty);
                        child.ClearValue(RenderTransformProperty);
                    }
                    var rect = RectOf(i);
                    child.Measure(rect.Size);
                }
            }
        }
        // what's out of sight goes (kept for reuse, except while something is dragged: the drag marks containers)
        for (int i = children.Count - 1; i >= 0; i--)
        {
            var position = new GeneratorPosition(i, 0);
            int index = generator.IndexFromGeneratorPosition(position);
            if (index >= first && index <= last) continue;
            if (index >= keep.First && index <= keep.Last)
            {
                children[i].Measure(RectOf(index).Size);
                continue;
            }
            if (!DnD.IsDragging && generator is IRecyclingItemContainerGenerator recycler) recycler.Recycle(position, 1);
            else generator.Remove(position, 1);
            RemoveInternalChildRange(i, 1);
        }
        (_first, _last) = (first, last);
    }

    // ----- gliding -----

    private readonly Dictionary<object, Point> _places = new(ReferenceEqualityComparer.Instance);
    private bool _glide;

    protected override Size ArrangeOverride(Size final)
    {
        if (ItemContainerGenerator is not { } generator) return final;
        var owner = ItemsControl.GetItemsOwner(this);
        bool glide = _glide && Anim.Enabled;
        _glide = false;
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var child = InternalChildren[i];
            int index = generator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
            if (index < 0) continue;
            var rect = RectOf(index);
            child.Arrange(new Rect(rect.X, rect.Y - _offset, rect.Width, rect.Height));
            if (owner == null || index >= owner.Items.Count) continue;
            var item = owner.Items[index];
            seen.Add(item);
            if (glide && _places.TryGetValue(item, out var old) && (Math.Abs(old.X - rect.X) > 0.5 || Math.Abs(old.Y - rect.Y) > 0.5))
            {
                var shift = child.RenderTransform is TranslateTransform { IsFrozen: false } t ? t : new TranslateTransform();
                child.RenderTransform = shift;
                shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(old.X + shift.X - rect.X, 0, Anim.Ms(300)) { EasingFunction = Anim.EaseOutQuint });
                shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(old.Y + shift.Y - rect.Y, 0, Anim.Ms(300)) { EasingFunction = Anim.EaseOutQuint });
            }
            _places[item] = rect.TopLeft;
        }
        if (_places.Count > seen.Count + 200)
            foreach (var gone in _places.Keys.Where(k => !seen.Contains(k)).ToList()) _places.Remove(gone);
        return final;
    }

    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        _stale = true;
        switch (args.Action)
        {
            case NotifyCollectionChangedAction.Remove:
            case NotifyCollectionChangedAction.Replace:
                if (args.ItemUICount > 0) RemoveInternalChildRange(args.Position.Index, args.ItemUICount);
                _glide = args.Action == NotifyCollectionChangedAction.Remove;
                break;
            case NotifyCollectionChangedAction.Move:
                if (args.ItemUICount > 0) RemoveInternalChildRange(args.OldPosition.Index, args.ItemUICount);
                _glide = true;
                break;
            case NotifyCollectionChangedAction.Add:
                _glide = true;
                break;
            case NotifyCollectionChangedAction.Reset:
                _first = _last = -1;
                // other items: nothing glides in from where another list had it
                _places.Clear();
                break;
        }
        InvalidateMeasure();
    }

    // ----- scrolling -----

    private double _offset;
    private Size _extent, _viewport;

    public ScrollViewer? ScrollOwner { get; set; }
    public bool CanVerticallyScroll { get; set; } = true;
    public bool CanHorizontallyScroll { get; set; }
    public double ExtentWidth => _extent.Width;
    public double ExtentHeight => _extent.Height;
    public double ViewportWidth => _viewport.Width;
    public double ViewportHeight => _viewport.Height;
    public double HorizontalOffset => 0;
    public double VerticalOffset => _offset;

    private void UpdateScroll(Size extent, Size viewport)
    {
        double offset = Math.Clamp(_offset, 0, Math.Max(0, extent.Height - viewport.Height));
        if (extent == _extent && viewport == _viewport && Math.Abs(offset - _offset) < 0.01) return;
        _extent = extent;
        _viewport = viewport;
        _offset = offset;
        ScrollOwner?.InvalidateScrollInfo();
    }

    public void SetVerticalOffset(double offset)
    {
        offset = double.IsNaN(offset) ? 0 : Math.Clamp(offset, 0, Math.Max(0, _extent.Height - _viewport.Height));
        if (Math.Abs(offset - _offset) < 0.01) return;
        _offset = offset;
        ScrollOwner?.InvalidateScrollInfo();
        // everything in sight exists already: only moved
        var (first, last) = Range(_offset, _offset + _viewport.Height);
        if (first >= _first && last <= _last) InvalidateArrange();
        else InvalidateMeasure();
    }

    public void SetHorizontalOffset(double offset) { }
    private const double Line = 16, Wheel = 48;
    public void LineUp() => SetVerticalOffset(_offset - Line);
    public void LineDown() => SetVerticalOffset(_offset + Line);
    public void LineLeft() { }
    public void LineRight() { }
    public void PageUp() => SetVerticalOffset(_offset - Math.Max(40, _viewport.Height - 40));
    public void PageDown() => SetVerticalOffset(_offset + Math.Max(40, _viewport.Height - 40));
    public void PageLeft() { }
    public void PageRight() { }
    public void MouseWheelUp() => SetVerticalOffset(_offset - Wheel);
    public void MouseWheelDown() => SetVerticalOffset(_offset + Wheel);
    public void MouseWheelLeft() { }
    public void MouseWheelRight() { }

    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var child = InternalChildren[i];
            if (!ReferenceEquals(child, visual) && !child.IsAncestorOf(visual)) continue;
            int index = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
            ScrollTo(index);
            break;
        }
        return rectangle;
    }

    /// <summary>Scrolls as little as needed to show an item.</summary>
    public void ScrollTo(int index)
    {
        if (_stale && _laidWidth > 0) Layout(_laidWidth);
        var rect = RectOf(index);
        if (rect.IsEmpty) return;
        if (rect.Top < _offset) SetVerticalOffset(rect.Top - 8);
        else if (rect.Bottom > _offset + _viewport.Height) SetVerticalOffset(rect.Bottom - _viewport.Height + 8);
    }

    /// <summary>Scrolls so that an item is near the top, with <paramref name="above"/> of what's over it in sight (a player's list that follows its song).</summary>
    public void ScrollNear(int index, double above)
    {
        if (_stale && _laidWidth > 0) Layout(_laidWidth);
        var rect = RectOf(index);
        if (!rect.IsEmpty) SetVerticalOffset(rect.Top - above);
    }

    protected override void BringIndexIntoView(int index) => ScrollTo(index);
}
