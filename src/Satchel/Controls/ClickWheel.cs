using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Satchel.Controls;

/// <summary>
/// A pocket player's click wheel (1.5.16): turn it by dragging round the ring, press its top for the menu, its sides for the
/// previous and the next song — held down, backward and forward — its bottom to play or pause, and its middle to choose. (The
/// mouse wheel is the window's.)
/// </summary>
public sealed class ClickWheel : FrameworkElement
{
    private static DependencyProperty Paint(string name) => DependencyProperty.Register(name, typeof(Brush), typeof(ClickWheel), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RingProperty = Paint(nameof(Ring));
    public static readonly DependencyProperty RingEdgeProperty = Paint(nameof(RingEdge));
    public static readonly DependencyProperty LabelProperty = Paint(nameof(Label));
    public static readonly DependencyProperty MiddleProperty = Paint(nameof(Middle));
    public static readonly DependencyProperty MiddleEdgeProperty = Paint(nameof(MiddleEdge));
    /// <summary>Drawn over the part that's pressed, and over the ring where it's being turned.</summary>
    public static readonly DependencyProperty GlowProperty = Paint(nameof(Glow));

    public Brush? Ring { get => (Brush?)GetValue(RingProperty); set => SetValue(RingProperty, value); }
    public Brush? RingEdge { get => (Brush?)GetValue(RingEdgeProperty); set => SetValue(RingEdgeProperty, value); }
    public Brush? Label { get => (Brush?)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public Brush? Middle { get => (Brush?)GetValue(MiddleProperty); set => SetValue(MiddleProperty, value); }
    public Brush? MiddleEdge { get => (Brush?)GetValue(MiddleEdgeProperty); set => SetValue(MiddleEdgeProperty, value); }
    public Brush? Glow { get => (Brush?)GetValue(GlowProperty); set => SetValue(GlowProperty, value); }

    public enum Part { None, Middle, Menu, Next, Play, Previous }

    /// <summary>Turned so many notches: clockwise (more) or back (less).</summary>
    public event Action<int>? Turned;
    public event Action<Part>? Pressed;
    /// <summary>Previous (-1) or next (1) is held down: again and again until it's let go.</summary>
    public event Action<int>? Held;

    /// <summary>How far round a notch is.</summary>
    private const double Notch = 15;
    private const double MiddleShare = 0.37;

    private readonly DispatcherTimer _hold;
    private Part _pressed, _hover;
    private bool _onRing, _turning, _held;
    private double _angle, _left, _round;

    public ClickWheel()
    {
        Cursor = Cursors.Hand;
        Focusable = false;
        _hold = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(450) };
        _hold.Tick += (_, _) =>
        {
            _held = true;
            _hold.Interval = TimeSpan.FromMilliseconds(220);
            Held?.Invoke(_pressed == Part.Next ? 1 : -1);
        };
        Unloaded += (_, _) => _hold.Stop();
    }

    private double Radius => Math.Max(1, Math.Min(ActualWidth, ActualHeight) / 2);
    private Point Centre => new(ActualWidth / 2, ActualHeight / 2);

    /// <summary>What's at a point: the middle, one of the ring's four sides, or nothing.</summary>
    public Part PartAt(Point p)
    {
        var d = p - Centre;
        double r = d.Length;
        if (r > Radius) return Part.None;
        if (r < Radius * MiddleShare) return Part.Middle;
        double a = Angle(p);
        return a switch { >= 45 and < 135 => Part.Play, >= 135 and < 225 => Part.Previous, >= 225 and < 315 => Part.Menu, _ => Part.Next };
    }

    /// <summary>The angle of a point in degrees, clockwise from the right.</summary>
    private double Angle(Point p)
    {
        double a = Math.Atan2(p.Y - Centre.Y, p.X - Centre.X) * 180 / Math.PI;
        return a < 0 ? a + 360 : a;
    }

    /// <summary>The point of the ring at an angle (tests).</summary>
    public Point PointAt(double angle)
    {
        double r = Radius * (1 + MiddleShare) / 2, a = angle * Math.PI / 180;
        return new Point(Centre.X + r * Math.Cos(a), Centre.Y + r * Math.Sin(a));
    }

    // it's round: the corners are the body's
    protected override HitTestResult? HitTestCore(PointHitTestParameters p) => (p.HitPoint - Centre).Length <= Radius ? new PointHitTestResult(this, p.HitPoint) : null;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var p = e.GetPosition(this);
        _pressed = PartAt(p);
        if (_pressed == Part.None) return;
        _onRing = _pressed != Part.Middle;
        _turning = _held = false;
        _left = _round = 0;
        _angle = Angle(p);
        CaptureMouse();
        if (_pressed is Part.Previous or Part.Next)
        {
            _hold.Interval = TimeSpan.FromMilliseconds(450);
            _hold.Start();
        }
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        if (!IsMouseCaptured)
        {
            var part = PartAt(p);
            if (part != _hover) { _hover = part; InvalidateVisual(); }
            return;
        }
        // in the very middle there's no telling which way it's turned
        if (!_onRing || (p - Centre).Length < Radius * 0.12) return;
        double a = Angle(p), step = a - _angle;
        if (step > 180) step -= 360;
        if (step < -180) step += 360;
        _angle = a;
        _round += Math.Abs(step);
        _left += step;
        if (!_turning && _round >= 9)
        {
            // turned, not pressed
            _turning = true;
            _pressed = Part.None;
            _hold.Stop();
        }
        int notches = (int)(_left / Notch);
        if (notches != 0)
        {
            _left -= notches * Notch;
            Turned?.Invoke(notches);
        }
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!IsMouseCaptured) return;
        var part = _pressed;
        bool press = part != Part.None && !_turning && !_held && PartAt(e.GetPosition(this)) == part;
        Release();
        if (press) Pressed?.Invoke(part);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_pressed != Part.None || _turning || _hold.IsEnabled) Release();
    }

    private void Release()
    {
        _hold.Stop();
        _pressed = Part.None;
        _turning = _onRing = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hover == Part.None) return;
        _hover = Part.None;
        InvalidateVisual();
    }

    // ----- drawing -----

    private static readonly Typeface TextFace = new(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface IconFace = new(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private void Write(DrawingContext dc, string text, Typeface face, double size, Point at, double opacity)
    {
        var t = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, Label ?? Brushes.Gray, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.PushOpacity(opacity);
        dc.DrawText(t, new Point(at.X - t.Width / 2, at.Y - t.Height / 2));
        dc.Pop();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double r = Radius, inner = r * MiddleShare, ring = (r + inner) / 2;
        var c = Centre;
        dc.DrawEllipse(Ring, new Pen(RingEdge, 1), c, r - 0.5, r - 0.5);

        // where it's pressed, or turned
        if (Glow != null)
        {
            if (_pressed is Part.Menu or Part.Next or Part.Play or Part.Previous)
                dc.DrawGeometry(Glow, null, Slice(c, r - 1, inner, _pressed switch { Part.Next => 0, Part.Play => 90, Part.Previous => 180, _ => 270 }, 90));
            else if (_turning) dc.DrawGeometry(Glow, null, Slice(c, r - 1, inner, _angle, 46));
        }

        double Seen(Part part) => _hover == part || _pressed == part ? 1 : 0.86;
        Write(dc, "MENU", TextFace, 11, new Point(c.X, c.Y - ring), Seen(Part.Menu));
        Write(dc, "\uE892", IconFace, 14, new Point(c.X - ring, c.Y), Seen(Part.Previous));
        Write(dc, "\uE893", IconFace, 14, new Point(c.X + ring, c.Y), Seen(Part.Next));
        // play and pause: one sign
        dc.PushOpacity(Seen(Part.Play));
        double y = c.Y + ring;
        var play = new StreamGeometry();
        using (var g = play.Open())
        {
            g.BeginFigure(new Point(c.X - 9, y - 5.5), true, true);
            g.LineTo(new Point(c.X - 0.5, y), true, true);
            g.LineTo(new Point(c.X - 9, y + 5.5), true, true);
        }
        play.Freeze();
        dc.DrawGeometry(Label, null, play);
        dc.DrawRoundedRectangle(Label, null, new Rect(c.X + 2.5, y - 5.5, 2.6, 11), 0.8, 0.8);
        dc.DrawRoundedRectangle(Label, null, new Rect(c.X + 7, y - 5.5, 2.6, 11), 0.8, 0.8);
        dc.Pop();

        dc.DrawEllipse(Middle, new Pen(MiddleEdge, 1), c, inner, inner);
        if (_pressed == Part.Middle && Glow != null) dc.DrawEllipse(Glow, null, c, inner, inner);
    }

    /// <summary>A part of the ring: <paramref name="wide"/> degrees round an angle.</summary>
    private static Geometry Slice(Point c, double r, double inner, double angle, double wide)
    {
        Point At(double radius, double a) => new(c.X + radius * Math.Cos(a * Math.PI / 180), c.Y + radius * Math.Sin(a * Math.PI / 180));
        double from = angle - wide / 2, to = angle + wide / 2;
        var g = new StreamGeometry();
        using (var s = g.Open())
        {
            s.BeginFigure(At(r, from), true, true);
            s.ArcTo(At(r, to), new Size(r, r), 0, wide > 180, SweepDirection.Clockwise, true, false);
            s.LineTo(At(inner, to), true, false);
            s.ArcTo(At(inner, from), new Size(inner, inner), 0, wide > 180, SweepDirection.Counterclockwise, true, false);
        }
        g.Freeze();
        return g;
    }
}
