using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Satchel.Core;

namespace Satchel.Controls;

/// <summary>
/// A thin bar showing how far a song has got (1.5.15): click to jump, or drag and let go. The time under the pointer shows
/// above it. <see cref="Command"/> gets the fraction (0 – 1). <see cref="IsLevel"/> makes it a level — the volume: it follows
/// the drag, always has its knob, and shows a number while it's dragged.
/// </summary>
public sealed class SeekBar : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(SeekBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    /// <summary>The length in seconds (for the time under the pointer).</summary>
    public static readonly DependencyProperty DurationProperty = DependencyProperty.Register(nameof(Duration), typeof(double), typeof(SeekBar), new PropertyMetadata(0.0));
    public double Duration { get => (double)GetValue(DurationProperty); set => SetValue(DurationProperty, value); }

    public static readonly DependencyProperty CommandProperty = DependencyProperty.Register(nameof(Command), typeof(ICommand), typeof(SeekBar), new PropertyMetadata(null));
    public ICommand? Command { get => (ICommand?)GetValue(CommandProperty); set => SetValue(CommandProperty, value); }

    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(nameof(Thickness), typeof(double), typeof(SeekBar),
        new FrameworkPropertyMetadata(5.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(SeekBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    public static readonly DependencyProperty RestProperty = DependencyProperty.Register(nameof(Rest), typeof(Brush), typeof(SeekBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush? Rest { get => (Brush?)GetValue(RestProperty); set => SetValue(RestProperty, value); }

    /// <summary>A level (volume) rather than a place in a song.</summary>
    public static readonly DependencyProperty IsLevelProperty = DependencyProperty.Register(nameof(IsLevel), typeof(bool), typeof(SeekBar),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
    public bool IsLevel { get => (bool)GetValue(IsLevelProperty); set => SetValue(IsLevelProperty, value); }

    private bool _dragging;
    private double _at;
    private ToolTip? _tip;

    public SeekBar()
    {
        Height = 18;
        MinWidth = 40;
        Cursor = Cursors.Hand;
        Focusable = false;
        SetResourceReference(FillProperty, "AccentBrush");
        SetResourceReference(RestProperty, "StrokeBrush");
        IsVisibleChanged += (_, e) => { if (e.NewValue is false) CloseTip(); };
        Unloaded += (_, _) => CloseTip();
    }

    private const double Knob = 6;

    /// <summary>The place under the pointer. A level's knob stays inside the bar, so its ends are the knob's.</summary>
    private double Fraction(MouseEventArgs e)
    {
        double x = e.GetPosition(this).X, w = ActualWidth;
        if (w < 1) return 0;
        return IsLevel && w > Knob * 3 ? Math.Clamp((x - Knob) / (w - Knob * 2), 0, 1) : Math.Clamp(x / w, 0, 1);
    }

    private void Send(double at)
    {
        if (Command?.CanExecute(at) == true) Command.Execute(at);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!IsEnabled) return;
        _dragging = true;
        _at = Fraction(e);
        CaptureMouse();
        if (IsLevel) Send(_at);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        double at = Fraction(e);
        if (_dragging)
        {
            _at = at;
            if (IsLevel) Send(at);
            InvalidateVisual();
        }
        ShowTip(at);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        _dragging = false;
        double at = _at = Fraction(e);
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (IsLevel) CloseTip();
        Send(at);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (!_dragging) return;
        _dragging = false;
        InvalidateVisual();
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        CloseTip();
        InvalidateVisual();
    }

    private void ShowTip(double at)
    {
        if (!IsLevel && Duration <= 0) return;
        // a level shows its number while it's being set (its speaker has a tooltip of its own)
        if (IsLevel && !_dragging) { CloseTip(); return; }
        _tip ??= new ToolTip { PlacementTarget = this, Placement = PlacementMode.Relative, IsHitTestVisible = false };
        _tip.Content = IsLevel ? $"{Math.Round(at * 100):0}" : YouTube.FormatTime(at * Duration);
        _tip.HorizontalOffset = at * ActualWidth - 26;
        _tip.VerticalOffset = -42;
        _tip.IsOpen = true;
    }

    private void CloseTip()
    {
        if (_tip != null) _tip.IsOpen = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 1) return;
        // the whole height takes clicks
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        double t = Math.Min(Thickness, h), y = (h - t) / 2, value = Math.Clamp(_dragging ? _at : Value, 0, 1);
        dc.DrawRoundedRectangle(Rest, null, new Rect(0, y, w, t), t / 2, t / 2);
        double x = IsLevel && w > Knob * 3 ? Knob + value * (w - Knob * 2) : value * w;
        if (x > 0.5) dc.DrawRoundedRectangle(Fill, null, new Rect(0, y, Math.Max(t, x), t), t / 2, t / 2);
        if (IsLevel || IsMouseOver || _dragging)
        {
            double knob = IsLevel && !IsMouseOver && !_dragging ? Knob - 1 : Knob;
            dc.DrawEllipse(Fill, null, new Point(Math.Clamp(x, Knob, Math.Max(Knob, w - Knob)), h / 2), knob, knob);
        }
    }
}
