using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Satchel.Core;

namespace Satchel.Controls;

/// <summary>
/// A short burst of confetti over its area (something on the bucket list is done). It doesn't take clicks, and stays still
/// when animations are switched off.
/// </summary>
public sealed class Confetti : Canvas
{
    private static readonly Color[] Colors =
    [
        Color.FromRgb(0x14, 0xB8, 0xA6), Color.FromRgb(0xF5, 0x9E, 0x0B), Color.FromRgb(0xF4, 0x3F, 0x5E), Color.FromRgb(0x0E, 0xA5, 0xE9),
        Color.FromRgb(0x22, 0xC5, 0x5E), Color.FromRgb(0xF9, 0x73, 0x16), Color.FromRgb(0x84, 0xCC, 0x16), Color.FromRgb(0x06, 0xB6, 0xD4)
    ];

    private readonly Random _random = new();

    public Confetti()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    public void Burst(int count = 90)
    {
        if (!Anim.Enabled || ActualWidth < 10) return;
        double w = ActualWidth, h = ActualHeight;
        for (int i = 0; i < count; i++)
        {
            var color = Colors[_random.Next(Colors.Length)];
            var piece = new Rectangle
            {
                Width = 5 + _random.NextDouble() * 6,
                Height = 8 + _random.NextDouble() * 8,
                Fill = new SolidColorBrush(color),
                RadiusX = 1.5, RadiusY = 1.5,
                RenderTransformOrigin = new Point(0.5, 0.5),
            };
            var rotate = new RotateTransform(_random.NextDouble() * 360);
            piece.RenderTransform = rotate;
            double startX = w * (0.2 + _random.NextDouble() * 0.6);
            SetLeft(piece, startX);
            SetTop(piece, -20);
            Children.Add(piece);

            var duration = TimeSpan.FromSeconds(1.6 + _random.NextDouble() * 1.4);
            var delay = TimeSpan.FromMilliseconds(_random.Next(0, 260));
            var fall = new DoubleAnimation(-20 - _random.NextDouble() * 40, h + 30, duration) { BeginTime = delay, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
            var drift = new DoubleAnimation(startX, startX + (_random.NextDouble() - 0.5) * 360, duration) { BeginTime = delay, EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut } };
            var spin = new DoubleAnimation(rotate.Angle, rotate.Angle + (_random.NextDouble() < 0.5 ? -1 : 1) * (360 + _random.NextDouble() * 540), duration) { BeginTime = delay };
            var fade = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.5)) { BeginTime = delay + duration - TimeSpan.FromSeconds(0.5) };
            fade.Completed += (_, _) => Children.Remove(piece);
            piece.BeginAnimation(TopProperty, fall);
            piece.BeginAnimation(LeftProperty, drift);
            rotate.BeginAnimation(RotateTransform.AngleProperty, spin);
            piece.BeginAnimation(OpacityProperty, fade);
        }
    }
}
