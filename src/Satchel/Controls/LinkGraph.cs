using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Services;

namespace Satchel.Controls;

/// <summary>The items and links the graph shows; a link can have a name on its string (a world's relations, 1.5.6).</summary>
public sealed record LinkGraphData(IReadOnlyList<LinkItem> Nodes, IReadOnlyList<(LinkItem From, LinkItem To)> Edges,
    IReadOnlyDictionary<string, string>? Labels = null)
{
    /// <summary>The key of a link's name in <see cref="Labels"/>.</summary>
    public static string LabelKey(LinkItem from, LinkItem to) => from.Key + ">" + to.Key;
}

/// <summary>
/// The graph of links (1.5.5): items as dots (bigger the more they're linked), links as strings that sag and swing like the
/// corkboard's yarn when things move. It arranges itself (linked items pull together, the rest keep apart); drag a dot to move
/// it, drag the background to look around, the wheel zooms, a click selects, a double-click opens.
/// </summary>
public sealed class LinkGraph : FrameworkElement
{
    private sealed class Node
    {
        public required LinkItem Item;
        public Point P;
        public Vector V;
        public int Degree;
        public Color Color;
    }

    private sealed class Edge
    {
        public required Node A;
        public required Node B;
        /// <summary>The string's middle: it lags behind and swings back (a spring with a little damping).</summary>
        public Point Mid;
        public Vector MidV;
        /// <summary>The relation's name, shown on the string.</summary>
        public string? Label;
    }

    private readonly Dictionary<string, Node> _nodes = new(StringComparer.Ordinal);
    private readonly List<Edge> _edges = [];
    private double _zoom = 1;
    private Vector _pan;
    private Node? _drag, _hover, _pressed;
    private Vector _dragOffset;
    private Point _downAt;
    private bool _moved;
    private Point? _panFrom;
    private Vector _panAtStart;
    private bool _running;
    private int _calm;

    public LinkGraph()
    {
        Focusable = true;
        ClipToBounds = true;
        Unloaded += (_, _) => Stop();
        Loaded += (_, _) => { if (_nodes.Count > 0) Start(); };
    }

    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data), typeof(LinkGraphData), typeof(LinkGraph), new PropertyMetadata(null, (d, _) => ((LinkGraph)d).Rebuild()));
    public LinkGraphData? Data { get => (LinkGraphData?)GetValue(DataProperty); set => SetValue(DataProperty, value); }

    public static readonly DependencyProperty SelectedKeyProperty = DependencyProperty.Register(
        nameof(SelectedKey), typeof(string), typeof(LinkGraph), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((LinkGraph)d).InvalidateVisual()));
    public string? SelectedKey { get => (string?)GetValue(SelectedKeyProperty); set => SetValue(SelectedKeyProperty, value); }

    /// <summary>Words to find: matching items stand out, the rest fade.</summary>
    public static readonly DependencyProperty HighlightProperty = DependencyProperty.Register(
        nameof(Highlight), typeof(string), typeof(LinkGraph), new PropertyMetadata("", (d, _) => ((LinkGraph)d).InvalidateVisual()));
    public string Highlight { get => (string)GetValue(HighlightProperty); set => SetValue(HighlightProperty, value); }

    /// <summary>A double-click on an item.</summary>
    public event Action<LinkItem>? NodeActivated;

    /// <summary>For tests: where each item sits (in the graph's own units) and whether it's still moving.</summary>
    public IReadOnlyDictionary<string, Point> Positions => _nodes.ToDictionary(kv => kv.Key, kv => kv.Value.P);
    public bool IsSettling => _running;

    // ----- building -----

    private void Rebuild()
    {
        var data = Data;
        var keep = _nodes.ToDictionary(kv => kv.Key, kv => kv.Value);
        _nodes.Clear();
        _edges.Clear();
        if (data == null) { Stop(); InvalidateVisual(); return; }
        bool dark = App.Services?.GetService<ThemeService>()?.IsDark == true;
        int i = 0;
        foreach (var item in data.Nodes)
        {
            if (_nodes.ContainsKey(item.Key)) continue;
            var node = keep.TryGetValue(item.Key, out var old) ? old : new Node { Item = item, P = Spiral(i) };
            node.Item = item;
            node.Degree = 0;
            node.Color = Palettes.TagColor(item.Color, dark);
            _nodes[item.Key] = node;
            i++;
        }
        foreach (var (from, to) in data.Edges)
        {
            if (!_nodes.TryGetValue(from.Key, out var a) || !_nodes.TryGetValue(to.Key, out var b) || ReferenceEquals(a, b)) continue;
            a.Degree++;
            b.Degree++;
            _edges.Add(new Edge
            {
                A = a, B = b, Mid = new Point((a.P.X + b.P.X) / 2, (a.P.Y + b.P.Y) / 2),
                Label = data.Labels?.GetValueOrDefault(LinkGraphData.LabelKey(from, to))
            });
        }
        // new items start beside something they're linked to
        foreach (var e in _edges)
        {
            if (!keep.ContainsKey(e.B.Item.Key) && keep.ContainsKey(e.A.Item.Key)) e.B.P = e.A.P + new Vector(40, 30);
            else if (!keep.ContainsKey(e.A.Item.Key) && keep.ContainsKey(e.B.Item.Key)) e.A.P = e.B.P + new Vector(-40, 30);
        }
        Start();
        InvalidateVisual();
    }

    /// <summary>A gentle spiral for the first layout (so it's the same every time).</summary>
    private static Point Spiral(int i)
    {
        double a = i * 2.39996;   // the golden angle
        double r = 40 * Math.Sqrt(i + 1);
        return new Point(r * Math.Cos(a), r * Math.Sin(a));
    }

    // ----- moving -----

    private void Start()
    {
        _calm = 0;
        if (_running || !IsLoaded) return;
        _running = true;
        CompositionTarget.Rendering += OnFrame;
    }

    private void Stop()
    {
        if (!_running) return;
        _running = false;
        CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        double energy = Step();
        InvalidateVisual();
        if (energy < 0.02 && _drag == null) { if (++_calm > 40) Stop(); }
        else _calm = 0;
    }

    /// <summary>One step of the layout: items push apart, links pull together, everything drifts to the middle; then the strings swing.</summary>
    public double Step()
    {
        var nodes = _nodes.Values.ToList();
        const double repulse = 5200, spring = 0.035, rest = 120, gravity = 0.012, damping = 0.82, maxSpeed = 30;
        var force = new Vector[nodes.Count];
        for (int i = 0; i < nodes.Count; i++)
            for (int j = i + 1; j < nodes.Count; j++)
            {
                var d = nodes[i].P - nodes[j].P;
                double len2 = Math.Max(d.LengthSquared, 25);
                if (len2 > 250_000) continue;
                var f = d / Math.Sqrt(len2) * (repulse / len2);
                force[i] += f;
                force[j] -= f;
            }
        var index = new Dictionary<Node, int>();
        for (int i = 0; i < nodes.Count; i++) index[nodes[i]] = i;
        foreach (var e in _edges)
        {
            var d = e.B.P - e.A.P;
            double len = Math.Max(d.Length, 1);
            var f = d / len * ((len - rest) * spring);
            force[index[e.A]] += f;
            force[index[e.B]] -= f;
        }
        double energy = 0;
        for (int i = 0; i < nodes.Count; i++)
        {
            var n = nodes[i];
            if (ReferenceEquals(n, _drag)) { n.V = default; continue; }
            force[i] -= (Vector)n.P * gravity;
            n.V = (n.V + force[i]) * damping;
            if (n.V.Length > maxSpeed) n.V = n.V / n.V.Length * maxSpeed;
            n.P += n.V;
            energy += n.V.LengthSquared;
        }
        // the strings: their middle hangs a little below the straight line and swings after the ends move
        foreach (var e in _edges)
        {
            var straight = new Point((e.A.P.X + e.B.P.X) / 2, (e.A.P.Y + e.B.P.Y) / 2);
            double sag = Math.Min(40, (e.B.P - e.A.P).Length * 0.12);
            var target = straight + new Vector(0, sag);
            e.MidV = (e.MidV + (target - e.Mid) * 0.12) * 0.86;
            e.Mid += e.MidV;
            energy += e.MidV.LengthSquared * 0.1;
        }
        return nodes.Count == 0 ? 0 : energy / nodes.Count;
    }

    /// <summary>Everything in view.</summary>
    public void FitAll()
    {
        if (_nodes.Count == 0 || ActualWidth < 10 || ActualHeight < 10) return;
        double minX = _nodes.Values.Min(n => n.P.X), maxX = _nodes.Values.Max(n => n.P.X);
        double minY = _nodes.Values.Min(n => n.P.Y), maxY = _nodes.Values.Max(n => n.P.Y);
        double w = Math.Max(1, maxX - minX + 160), h = Math.Max(1, maxY - minY + 120);
        // a few items come up larger (the dots stop growing at 1.4×, the names stay 12 px), a crowd comes out to fit
        _zoom = Math.Clamp(Math.Min(ActualWidth / w, ActualHeight / h), 0.25, 2.4);
        _pan = -new Vector((minX + maxX) / 2 * _zoom, (minY + maxY) / 2 * _zoom);
        InvalidateVisual();
    }

    // ----- drawing -----

    private Point ToScreen(Point p) => new(p.X * _zoom + _pan.X + ActualWidth / 2, p.Y * _zoom + _pan.Y + ActualHeight / 2);
    private Point ToWorld(Point s) => new((s.X - _pan.X - ActualWidth / 2) / _zoom, (s.Y - _pan.Y - ActualHeight / 2) / _zoom);
    private static double Radius(Node n) => 7 + 2.6 * Math.Sqrt(n.Degree);

    private Brush Res(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (_nodes.Count == 0) return;
        var text = Res("TextBrush", Brushes.Black);
        var muted = Res("TextMutedBrush", Brushes.Gray);
        var stroke = Res("StrokeStrongBrush", Res("StrokeBrush", Brushes.LightGray));
        var surface = Res("SurfaceBrush", Brushes.White);
        var accent = Res("AccentBrush", Brushes.Teal);
        var focus = _hover ?? (SelectedKey != null && _nodes.TryGetValue(SelectedKey, out var sel) ? sel : null);
        var near = new HashSet<Node>();
        if (focus != null)
        {
            near.Add(focus);
            foreach (var e in _edges)
            {
                if (ReferenceEquals(e.A, focus)) near.Add(e.B);
                if (ReferenceEquals(e.B, focus)) near.Add(e.A);
            }
        }
        var find = (Highlight ?? "").Trim();
        bool Matches(Node n) => find.Length == 0 || n.Item.Title.Contains(find, StringComparison.CurrentCultureIgnoreCase);
        bool Dim(Node n) => (find.Length > 0 && !Matches(n)) || (focus != null && !near.Contains(n));
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var face = new Typeface((FontFamily)(TryFindResource("UiFont") ?? new FontFamily("Segoe UI")), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var bold = new Typeface(face.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        // strings
        foreach (var e in _edges)
        {
            bool lit = focus != null && (ReferenceEquals(e.A, focus) || ReferenceEquals(e.B, focus));
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                var a = ToScreen(e.A.P);
                var b = ToScreen(e.B.P);
                var m = ToScreen(e.Mid);
                // a quadratic curve through the swinging middle
                var c = new Point(2 * m.X - (a.X + b.X) / 2, 2 * m.Y - (a.Y + b.Y) / 2);
                g.BeginFigure(a, false, false);
                g.QuadraticBezierTo(c, b, true, true);
            }
            geo.Freeze();
            var pen = new Pen(lit ? new SolidColorBrush(e.A == focus ? e.B.Color : e.A.Color) : stroke, lit ? 2.4 : 1.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.PushOpacity(lit ? 1 : Dim(e.A) && Dim(e.B) ? 0.18 : 0.75);
            dc.DrawGeometry(null, pen, geo);
            dc.Pop();
        }

        // the relations' names, on their strings (the curve passes through its swinging middle)
        foreach (var e in _edges)
        {
            if (string.IsNullOrEmpty(e.Label)) continue;
            bool lit = focus != null && (ReferenceEquals(e.A, focus) || ReferenceEquals(e.B, focus));
            if (!lit && (_zoom < 0.8 || Dim(e.A) || Dim(e.B))) continue;
            var m = ToScreen(e.Mid);
            var ft = new FormattedText(e.Label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, lit ? bold : face, 11, lit ? text : muted, dpi);
            var box = new Rect(m.X - ft.Width / 2 - 7, m.Y - ft.Height / 2 - 2, ft.Width + 14, ft.Height + 4);
            dc.DrawRoundedRectangle(surface, new Pen(stroke, 1), box, box.Height / 2, box.Height / 2);
            dc.DrawText(ft, new Point(box.X + 7, box.Y + 2));
        }

        // items
        foreach (var n in _nodes.Values.OrderBy(n => near.Contains(n)))
        {
            var p = ToScreen(n.P);
            double r = Radius(n) * Math.Clamp(_zoom, 0.6, 1.4);
            bool selected = n.Item.Key == SelectedKey;
            bool dim = Dim(n);
            dc.PushOpacity(dim ? 0.25 : 1);
            if (selected) dc.DrawEllipse(null, new Pen(accent, 3), p, r + 5, r + 5);
            dc.DrawEllipse(new SolidColorBrush(n.Color), new Pen(surface, 2), p, r, r);
            bool label = !dim && (_zoom >= 0.7 || near.Contains(n) || selected || (find.Length > 0 && Matches(n)));
            if (label)
            {
                var title = n.Item.Title.Length > 28 ? n.Item.Title[..27] + "…" : n.Item.Title;
                var ft = new FormattedText(title, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, near.Contains(n) || selected ? bold : face, 12, near.Contains(n) || selected ? text : muted, dpi);
                dc.DrawText(ft, new Point(p.X - ft.Width / 2, p.Y + r + 4));
            }
            dc.Pop();
        }
    }

    // ----- the mouse -----

    private Node? NodeAt(Point screen)
    {
        Node? best = null;
        double bestD = double.MaxValue;
        foreach (var n in _nodes.Values)
        {
            double d = (ToScreen(n.P) - screen).Length;
            double r = Radius(n) * Math.Clamp(_zoom, 0.6, 1.4) + 4;
            if (d <= r && d < bestD) { best = n; bestD = d; }
        }
        return best;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        var pos = e.GetPosition(this);
        var node = NodeAt(pos);
        if (node != null && e.ClickCount == 2)
        {
            NodeActivated?.Invoke(node.Item);
            e.Handled = true;
            return;
        }
        _downAt = pos;
        _moved = false;
        _pressed = node;
        if (node != null)
        {
            _drag = node;
            _dragOffset = node.P - ToWorld(pos);
        }
        else
        {
            _panFrom = pos;
            _panAtStart = _pan;
        }
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var pos = e.GetPosition(this);
        if ((pos - _downAt).Length > 3) _moved = true;
        if (_drag != null && e.LeftButton == MouseButtonState.Pressed)
        {
            _drag.P = ToWorld(pos) + _dragOffset;
            Start();
            InvalidateVisual();
            return;
        }
        if (_panFrom is { } from && e.LeftButton == MouseButtonState.Pressed)
        {
            _pan = _panAtStart + (pos - from);
            InvalidateVisual();
            return;
        }
        var hover = NodeAt(pos);
        if (!ReferenceEquals(hover, _hover))
        {
            _hover = hover;
            Cursor = hover != null ? Cursors.Hand : null;
            ToolTip = hover != null ? $"{hover.Item.Title} — {hover.Item.KindName}\nDouble-click to open" : null;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_moved) SelectedKey = _pressed?.Item.Key;
        _drag = null;
        _pressed = null;
        _panFrom = null;
        ReleaseMouseCapture();
        Start();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        if (_hover != null) { _hover = null; InvalidateVisual(); }
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var pos = e.GetPosition(this);
        var world = ToWorld(pos);
        _zoom = Math.Clamp(_zoom * (e.Delta > 0 ? 1.12 : 1 / 1.12), 0.2, 3);
        // keep the point under the mouse where it was
        var now = ToScreen(world);
        _pan += pos - now;
        InvalidateVisual();
        e.Handled = true;
    }
}
