using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Satchel.Services;

namespace Satchel.Controls;

/// <summary>
/// The Pixel studio's drawing surface (1.5.7): the frame at a whole-number zoom over a checkerboard, the frame before it
/// faintly underneath (onion skin), a grid when zoomed in, and the tools: pencil, eraser, fill, line, rectangle, ellipse,
/// eyedropper and move — left button the first colour, right button the second; the wheel zooms where the mouse is, the
/// middle button (or Space) drags the view. Mouse handling goes through <see cref="Begin"/>, <see cref="Continue"/> and
/// <see cref="End"/> in pixel coordinates, which the tests call too.
/// </summary>
public sealed class PixelCanvas : FrameworkElement
{
    public static readonly DependencyProperty DocProperty = DependencyProperty.Register(
        nameof(Doc), typeof(PixelDoc), typeof(PixelCanvas), new PropertyMetadata(null, (d, _) => ((PixelCanvas)d).OnDocChanged()));
    public PixelDoc? Doc { get => (PixelDoc?)GetValue(DocProperty); set => SetValue(DocProperty, value); }

    public static readonly DependencyProperty FrameProperty = DependencyProperty.Register(
        nameof(Frame), typeof(int), typeof(PixelCanvas), new PropertyMetadata(0, (d, _) => ((PixelCanvas)d).Redraw()));
    public int Frame { get => (int)GetValue(FrameProperty); set => SetValue(FrameProperty, value); }

    public static readonly DependencyProperty LayerProperty = DependencyProperty.Register(
        nameof(Layer), typeof(int), typeof(PixelCanvas), new PropertyMetadata(0));
    public int Layer { get => (int)GetValue(LayerProperty); set => SetValue(LayerProperty, value); }

    /// <summary>pencil, eraser, fill, line, rect, ellipse, picker, move.</summary>
    public static readonly DependencyProperty ToolProperty = DependencyProperty.Register(
        nameof(Tool), typeof(string), typeof(PixelCanvas), new PropertyMetadata("pencil"));
    public string Tool { get => (string)GetValue(ToolProperty); set => SetValue(ToolProperty, value); }

    public static readonly DependencyProperty PrimaryProperty = DependencyProperty.Register(
        nameof(Primary), typeof(uint), typeof(PixelCanvas), new PropertyMetadata(0xFF000000u));
    public uint Primary { get => (uint)GetValue(PrimaryProperty); set => SetValue(PrimaryProperty, value); }

    public static readonly DependencyProperty SecondaryProperty = DependencyProperty.Register(
        nameof(Secondary), typeof(uint), typeof(PixelCanvas), new PropertyMetadata(0u));
    public uint Secondary { get => (uint)GetValue(SecondaryProperty); set => SetValue(SecondaryProperty, value); }

    public static readonly DependencyProperty ShowGridProperty = DependencyProperty.Register(
        nameof(ShowGrid), typeof(bool), typeof(PixelCanvas), new PropertyMetadata(true, (d, _) => ((PixelCanvas)d).InvalidateVisual()));
    public bool ShowGrid { get => (bool)GetValue(ShowGridProperty); set => SetValue(ShowGridProperty, value); }

    public static readonly DependencyProperty OnionProperty = DependencyProperty.Register(
        nameof(Onion), typeof(bool), typeof(PixelCanvas), new PropertyMetadata(false, (d, _) => ((PixelCanvas)d).Redraw()));
    public bool Onion { get => (bool)GetValue(OnionProperty); set => SetValue(OnionProperty, value); }

    /// <summary>Draw on both sides of the middle (a left-right mirror).</summary>
    public static readonly DependencyProperty MirrorProperty = DependencyProperty.Register(
        nameof(Mirror), typeof(bool), typeof(PixelCanvas), new PropertyMetadata(false, (d, _) => ((PixelCanvas)d).InvalidateVisual()));
    public bool Mirror { get => (bool)GetValue(MirrorProperty); set => SetValue(MirrorProperty, value); }

    /// <summary>Shapes drawn filled.</summary>
    public static readonly DependencyProperty FilledProperty = DependencyProperty.Register(
        nameof(Filled), typeof(bool), typeof(PixelCanvas), new PropertyMetadata(false));
    public bool Filled { get => (bool)GetValue(FilledProperty); set => SetValue(FilledProperty, value); }

    /// <summary>Changed from outside (layers, frames, undo): draw again.</summary>
    public static readonly DependencyProperty RevisionProperty = DependencyProperty.Register(
        nameof(Revision), typeof(int), typeof(PixelCanvas), new PropertyMetadata(0, (d, _) => ((PixelCanvas)d).Redraw()));
    public int Revision { get => (int)GetValue(RevisionProperty); set => SetValue(RevisionProperty, value); }

    /// <summary>Screen pixels per sprite pixel.</summary>
    public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(
        nameof(Zoom), typeof(double), typeof(PixelCanvas), new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, _) => ((PixelCanvas)d).InvalidateVisual()));
    public double Zoom { get => (double)GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }

    /// <summary>A stroke or shape was made (it's in the undo list): save, update the frame's picture.</summary>
    public event Action? Edited;
    /// <summary>The eyedropper took a colour: (colour, for the second colour).</summary>
    public event Action<uint, bool>? ColorPicked;
    /// <summary>The pixel under the mouse (or null).</summary>
    public event Action<(int X, int Y)?>? Hovered;

    private Vector _pan;
    private bool _fitted;
    private WriteableBitmap? _image, _onion;
    // the stroke under way
    private bool _drawing, _secondary;
    private (int X, int Y) _start, _last;
    private uint[]? _before;
    private (int X, int Y)? _hover;
    // dragging the view
    private Point? _panFrom;
    private bool _spaceDown;

    public PixelCanvas()
    {
        Focusable = true;
        FocusVisualStyle = null;
        ClipToBounds = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        SizeChanged += (_, _) => { if (!_fitted) FitAll(); };
    }

    private void OnDocChanged()
    {
        _fitted = false;
        _drawing = false;
        _before = null;
        _image = null;
        _onion = null;
        if (ActualWidth > 0) FitAll();
        Redraw();
    }

    /// <summary>The largest whole zoom that shows the sprite, centred.</summary>
    public void FitAll()
    {
        if (Doc is not { } doc || ActualWidth < 10 || ActualHeight < 10) return;
        Zoom = Math.Max(1, Math.Floor(Math.Min((ActualWidth - 40) / doc.Width, (ActualHeight - 40) / doc.Height)));
        _pan = new Vector(0, 0);
        _fitted = true;
        InvalidateVisual();
    }

    public void ZoomBy(double factor, Point? around = null)
    {
        if (Doc == null) return;
        var at = around ?? new Point(ActualWidth / 2, ActualHeight / 2);
        var before = ToPixelExact(at);
        Zoom = Math.Clamp(Math.Round(Zoom * factor) == Zoom ? Zoom + Math.Sign(factor - 1) : Math.Round(Zoom * factor), 1, 64);
        // keep the pixel under the mouse where it was
        var after = ToScreen(before.X, before.Y);
        _pan += at - after;
        InvalidateVisual();
    }

    /// <summary>Draws the frame again (after a change to its pixels).</summary>
    public void Redraw()
    {
        if (Doc is not { } doc || doc.Frames.Count == 0) { InvalidateVisual(); return; }
        int f = Math.Clamp(Frame, 0, doc.Frames.Count - 1);
        _image = Write(_image, doc, doc.Composite(f));
        _onion = Onion && f > 0 ? Write(_onion, doc, doc.Composite(f - 1)) : Onion && doc.Frames.Count > 1 ? Write(_onion, doc, doc.Composite(doc.Frames.Count - 1)) : null;
        InvalidateVisual();
    }

    private static WriteableBitmap Write(WriteableBitmap? bmp, PixelDoc doc, uint[] pixels)
    {
        if (bmp == null || bmp.PixelWidth != doc.Width || bmp.PixelHeight != doc.Height)
            bmp = new WriteableBitmap(doc.Width, doc.Height, 96, 96, PixelFormats.Bgra32, null);
        bmp.WritePixels(new Int32Rect(0, 0, doc.Width, doc.Height), pixels, doc.Width * 4, 0);
        return bmp;
    }

    // ----- where things are -----

    private Rect SpriteRect()
    {
        if (Doc is not { } doc) return Rect.Empty;
        double w = doc.Width * Zoom, h = doc.Height * Zoom;
        return new Rect(Math.Round((ActualWidth - w) / 2 + _pan.X), Math.Round((ActualHeight - h) / 2 + _pan.Y), w, h);
    }

    private Point ToPixelExact(Point screen)
    {
        var r = SpriteRect();
        return new Point((screen.X - r.X) / Zoom, (screen.Y - r.Y) / Zoom);
    }

    public (int X, int Y) ToPixel(Point screen)
    {
        var p = ToPixelExact(screen);
        return ((int)Math.Floor(p.X), (int)Math.Floor(p.Y));
    }

    private Point ToScreen(double px, double py)
    {
        var r = SpriteRect();
        return new Point(r.X + px * Zoom, r.Y + py * Zoom);
    }

    // ----- drawing -----

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (Doc is not { } doc) return;
        var r = SpriteRect();
        // checkerboard: see-through shows as squares of two greys
        dc.DrawRectangle(Checker(Math.Max(4, Zoom)), null, r);
        if (_onion != null)
        {
            dc.PushOpacity(0.28);
            dc.DrawImage(_onion, r);
            dc.Pop();
        }
        if (_image != null) dc.DrawImage(_image, r);
        // the shape being drawn, before it's put down
        if (_drawing && _before != null && Tool is "line" or "rect" or "ellipse")
        {
            var color = new SolidColorBrush(PixelRender.ToColor(_secondary ? Secondary : Primary));
            foreach (var (x, y) in ShapePoints(_start, _last))
            {
                dc.DrawRectangle(color, null, new Rect(ToScreen(x, y), new Size(Zoom, Zoom)));
                if (Mirror) dc.DrawRectangle(color, null, new Rect(ToScreen(doc.Width - 1 - x, y), new Size(Zoom, Zoom)));
            }
        }
        if (ShowGrid && Zoom >= 6)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(40, 128, 128, 128)), 1);
            pen.Freeze();
            for (int x = 1; x < doc.Width; x++) dc.DrawLine(pen, new Point(r.X + x * Zoom + 0.5, r.Y), new Point(r.X + x * Zoom + 0.5, r.Bottom));
            for (int y = 1; y < doc.Height; y++) dc.DrawLine(pen, new Point(r.X, r.Y + y * Zoom + 0.5), new Point(r.Right, r.Y + y * Zoom + 0.5));
        }
        if (Mirror)
        {
            var mid = new Pen(new SolidColorBrush(Color.FromArgb(150, 20, 184, 166)), 1) { DashStyle = DashStyles.Dash };
            dc.DrawLine(mid, new Point(r.X + r.Width / 2 + 0.5, r.Y - 6), new Point(r.X + r.Width / 2 + 0.5, r.Bottom + 6));
        }
        dc.DrawRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(70, 128, 128, 128)), 1), new Rect(r.X - 0.5, r.Y - 0.5, r.Width + 1, r.Height + 1));
        if (_hover is { } h && doc.Inside(h.X, h.Y))
        {
            var p = ToScreen(h.X, h.Y);
            dc.DrawRectangle(null, new Pen(Brushes.White, 1), new Rect(p.X + 0.5, p.Y + 0.5, Zoom - 1, Zoom - 1));
            dc.DrawRectangle(null, new Pen(Brushes.Black, 1), new Rect(p.X - 0.5, p.Y - 0.5, Zoom + 1, Zoom + 1));
        }
    }

    private static readonly Dictionary<int, DrawingBrush> Checkers = [];

    private static Brush Checker(double size)
    {
        int key = (int)Math.Round(size);
        if (Checkers.TryGetValue(key, out var cached)) return cached;
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0xF2, 0xF2, 0xF2)), null, new RectangleGeometry(new Rect(0, 0, 2, 2))));
        var dark = new SolidColorBrush(Color.FromRgb(0xD9, 0xD9, 0xD9));
        group.Children.Add(new GeometryDrawing(dark, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        group.Children.Add(new GeometryDrawing(dark, null, new RectangleGeometry(new Rect(1, 1, 1, 1))));
        var brush = new DrawingBrush(group) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, key * 2, key * 2), ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
        brush.Freeze();
        Checkers[key] = brush;
        return brush;
    }

    private IEnumerable<(int X, int Y)> ShapePoints((int X, int Y) a, (int X, int Y) b) => Tool switch
    {
        "line" => PixelDoc.LinePoints(a.X, a.Y, b.X, b.Y),
        "rect" => PixelDoc.RectPoints(a.X, a.Y, b.X, b.Y, Filled),
        "ellipse" => PixelDoc.EllipsePoints(a.X, a.Y, b.X, b.Y, Filled),
        _ => []
    };

    // ----- the tools (pixel coordinates; the mouse and the tests use these) -----

    private uint[]? CurrentCel => Doc is { } doc && doc.Frames.Count > 0 && doc.Layers.Count > 0
        ? doc.Cel(Math.Clamp(Frame, 0, doc.Frames.Count - 1), Math.Clamp(Layer, 0, doc.Layers.Count - 1))
        : null;

    /// <summary>A button went down on a pixel.</summary>
    public void Begin((int X, int Y) at, bool secondary)
    {
        if (Doc is not { } doc || CurrentCel is not { } cel) return;
        if (Tool == "picker")
        {
            if (doc.Inside(at.X, at.Y)) ColorPicked?.Invoke(doc.Composite(Math.Clamp(Frame, 0, doc.Frames.Count - 1))[at.Y * doc.Width + at.X], secondary);
            return;
        }
        if (!doc.Layers[Math.Clamp(Layer, 0, doc.Layers.Count - 1)].Visible) return;
        _drawing = true;
        _secondary = secondary;
        _start = _last = at;
        _before = (uint[])cel.Clone();
        var color = Ink;
        switch (Tool)
        {
            case "pencil" or "eraser":
                doc.Plot(cel, at.X, at.Y, color, Mirror);
                Redraw();
                break;
            case "fill":
                doc.Fill(cel, at.X, at.Y, color, Mirror);
                Finish("Fill");
                break;
            default:
                InvalidateVisual();
                break;
        }
    }

    /// <summary>The mouse moved, a button still down.</summary>
    public void Continue((int X, int Y) at)
    {
        if (!_drawing || Doc is not { } doc || CurrentCel is not { } cel || _before == null) return;
        if (at == _last) return;
        switch (Tool)
        {
            case "pencil" or "eraser":
                doc.Line(cel, _last.X, _last.Y, at.X, at.Y, Ink, Mirror);
                _last = at;
                Redraw();
                break;
            case "move":
                Array.Copy(_before, cel, cel.Length);
                doc.Shift(cel, at.X - _start.X, at.Y - _start.Y);
                _last = at;
                Redraw();
                break;
            default:
                _last = at;
                InvalidateVisual();
                break;
        }
    }

    /// <summary>The button came up.</summary>
    public void End((int X, int Y) at)
    {
        if (!_drawing || Doc is not { } doc || CurrentCel is not { } cel) return;
        Continue(at);
        switch (Tool)
        {
            case "line": doc.Line(cel, _start.X, _start.Y, _last.X, _last.Y, Ink, Mirror); Finish("Line"); break;
            case "rect": doc.Rect(cel, _start.X, _start.Y, _last.X, _last.Y, Ink, Filled, Mirror); Finish("Rectangle"); break;
            case "ellipse": doc.Ellipse(cel, _start.X, _start.Y, _last.X, _last.Y, Ink, Filled, Mirror); Finish("Ellipse"); break;
            case "move": Finish("Move"); break;
            case "eraser": Finish("Erase"); break;
            default: Finish("Draw"); break;
        }
    }

    private uint Ink => Tool == "eraser" ? 0u : _secondary ? Secondary : Primary;

    private void Finish(string what)
    {
        if (Doc is { } doc && CurrentCel is { } cel && _before != null) doc.History.PushCel(what, cel, _before);
        _drawing = false;
        _before = null;
        Redraw();
        Edited?.Invoke();
    }

    /// <summary>A stroke given up (Esc while drawing): the pixels go back.</summary>
    public void Cancel()
    {
        if (_drawing && CurrentCel is { } cel && _before != null) Array.Copy(_before, cel, cel.Length);
        _drawing = false;
        _before = null;
        Redraw();
    }

    // ----- the mouse -----

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.ChangedButton == MouseButton.Middle || (e.ChangedButton == MouseButton.Left && _spaceDown))
        {
            _panFrom = e.GetPosition(this);
            CaptureMouse();
            e.Handled = true;
            return;
        }
        if (e.ChangedButton is not (MouseButton.Left or MouseButton.Right)) return;
        CaptureMouse();
        Begin(ToPixel(e.GetPosition(this)), e.ChangedButton == MouseButton.Right);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var pos = e.GetPosition(this);
        if (_panFrom is { } from)
        {
            _pan += pos - from;
            _panFrom = pos;
            InvalidateVisual();
            return;
        }
        var px = ToPixel(pos);
        if (_hover != px)
        {
            _hover = Doc?.Inside(px.X, px.Y) == true ? px : null;
            Hovered?.Invoke(_hover);
            InvalidateVisual();
        }
        if (_drawing) Continue(px);
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (_panFrom != null)
        {
            _panFrom = null;
            ReleaseMouseCapture();
            return;
        }
        if (_drawing) End(ToPixel(e.GetPosition(this)));
        ReleaseMouseCapture();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = null;
        Hovered?.Invoke(null);
        InvalidateVisual();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        ZoomBy(e.Delta > 0 ? 1.25 : 0.8, e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Space) { _spaceDown = true; Cursor = Cursors.Hand; e.Handled = true; }
        else if (e.Key == Key.Escape && _drawing) { Cancel(); e.Handled = true; }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space) { _spaceDown = false; ClearValue(CursorProperty); e.Handled = true; }
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        _spaceDown = false;
        ClearValue(CursorProperty);
    }

    protected override Size MeasureOverride(Size availableSize) => new(0, 0);
}
