using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.Controls;

/// <summary>
/// A video's picture with rounded corners (after 1.6.2) — or a dark box with a video sign while there's none. The picture is
/// asked for when the control comes on screen with its video (<see cref="VideoThumbs"/>) and let go of when it leaves, so a
/// list of thousands only holds the pictures in sight.
/// </summary>
public sealed class VideoThumb : FrameworkElement
{
    public static readonly DependencyProperty VideoProperty = DependencyProperty.Register(nameof(Video), typeof(Video), typeof(VideoThumb),
        new FrameworkPropertyMetadata(null, (d, _) => ((VideoThumb)d).Reload()));
    public Video? Video { get => (Video?)GetValue(VideoProperty); set => SetValue(VideoProperty, value); }

    public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(nameof(Radius), typeof(double), typeof(VideoThumb),
        new FrameworkPropertyMetadata(10.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Radius { get => (double)GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    /// <summary>A card's picture (as stored) rather than a small one (list rows, Up next).</summary>
    public static readonly DependencyProperty IsLargeProperty = DependencyProperty.Register(nameof(IsLarge), typeof(bool), typeof(VideoThumb),
        new FrameworkPropertyMetadata(true, (d, _) => ((VideoThumb)d).Reload()));
    public bool IsLarge { get => (bool)GetValue(IsLargeProperty); set => SetValue(IsLargeProperty, value); }

    /// <summary>As tall as its width makes a 16:9 picture.</summary>
    public static readonly DependencyProperty KeepShapeProperty = DependencyProperty.Register(nameof(KeepShape), typeof(bool), typeof(VideoThumb),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public bool KeepShape { get => (bool)GetValue(KeepShapeProperty); set => SetValue(KeepShapeProperty, value); }

    private static readonly Brush Box = Frozen(Color.FromRgb(0x1A, 0x1A, 0x1A));
    private static readonly Brush Sign = Frozen(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF));
    private static readonly Typeface IconFace = new(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private ImageBrush? _picture;
    private (int Id, bool Large, Video? Video) _asked;
    private VideoThumbs? _thumbs;
    private bool _onScreen;

    public VideoThumb()
    {
        SnapsToDevicePixels = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        Loaded += (_, _) =>
        {
            _onScreen = true;
            if (Service is { } thumbs && _thumbs == null)
            {
                _thumbs = thumbs;
                _thumbs.Changed += OnThumbsChanged;
            }
            Reload();
        };
        Unloaded += (_, _) =>
        {
            _onScreen = false;
            if (_thumbs != null) _thumbs.Changed -= OnThumbsChanged;
            _thumbs = null;
            Show(null);
            _asked = default;
        };
    }

    private static VideoThumbs? Service => App.Services?.GetService<VideoThumbs>();

    /// <summary>It shows a picture (tests).</summary>
    public bool HasPicture => _picture != null;

    private void OnThumbsChanged()
    {
        _asked = default;
        Show(null);
        Reload();
    }

    private void Reload()
    {
        var video = Video;
        if (Service is not { } thumbs || video == null)
        {
            _asked = default;
            Show(null);
            return;
        }
        var key = (video.Id, IsLarge, video);
        if (key.Id == _asked.Id && key.IsLarge == _asked.Large && ReferenceEquals(video, _asked.Video) && _picture != null) return;
        _asked = key;
        // one in memory shows at once, even before the card is on screen (a list made again doesn't flash dark boxes)
        if (video.Id > 0 && thumbs.TryGet(video.Id, IsLarge) is { } ready) { Show(ready); return; }
        Show(null);
        // the others are asked for once it's on screen
        if (!_onScreen) return;
        thumbs.Request(video, IsLarge, image =>
        {
            // another video since (the card was used again for another), or off screen
            if (_onScreen && ReferenceEquals(_asked.Video, key.video) && _asked.Large == key.IsLarge) Show(image);
        });
    }

    private void Show(BitmapSource? image)
    {
        if (image == null && _picture == null) return;
        _picture = image == null ? null : new ImageBrush(image) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
        _picture?.Freeze();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size available)
    {
        if (!KeepShape) return new Size(0, 0);
        double w = double.IsInfinity(available.Width) ? 256 : available.Width;
        return new Size(w, Math.Round(w * 9 / 16));
    }

    protected override Size ArrangeOverride(Size final) => final;

    protected override void OnRender(DrawingContext dc)
    {
        var rect = new Rect(RenderSize);
        if (rect.Width < 1 || rect.Height < 1) return;
        double r = Math.Min(Radius, Math.Min(rect.Width, rect.Height) / 2);
        if (_picture != null)
        {
            dc.DrawRoundedRectangle(_picture, null, rect, r, r);
            return;
        }
        dc.DrawRoundedRectangle(Box, null, rect, r, r);
        double size = Math.Clamp(Math.Min(rect.Width, rect.Height) * 0.3, 9, 34);
        var glyph = new FormattedText(Glyphs.Video, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, IconFace, size, Sign, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(glyph, new Point((rect.Width - glyph.Width) / 2, (rect.Height - glyph.Height) / 2));
    }
}
