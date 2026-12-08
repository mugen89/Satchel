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
/// A track's picture with rounded corners (1.5.15) — or a note while there's none. The picture is asked for when the control
/// comes on screen with its track (<see cref="MusicCovers"/>) and let go of when it leaves.
/// </summary>
public sealed class MusicCover : FrameworkElement
{
    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(nameof(Track), typeof(MusicTrack), typeof(MusicCover),
        new FrameworkPropertyMetadata(null, (d, _) => ((MusicCover)d).Reload()));
    public MusicTrack? Track { get => (MusicTrack?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

    public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(nameof(Radius), typeof(double), typeof(MusicCover),
        new FrameworkPropertyMetadata(6.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Radius { get => (double)GetValue(RadiusProperty); set => SetValue(RadiusProperty, value); }

    /// <summary>A large picture (tiles, the now-playing card) rather than a row's.</summary>
    public static readonly DependencyProperty IsLargeProperty = DependencyProperty.Register(nameof(IsLarge), typeof(bool), typeof(MusicCover),
        new FrameworkPropertyMetadata(false, (d, _) => ((MusicCover)d).Reload()));
    public bool IsLarge { get => (bool)GetValue(IsLargeProperty); set => SetValue(IsLargeProperty, value); }

    /// <summary>As tall as its width makes a 16:9 picture.</summary>
    public static readonly DependencyProperty KeepShapeProperty = DependencyProperty.Register(nameof(KeepShape), typeof(bool), typeof(MusicCover),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public bool KeepShape { get => (bool)GetValue(KeepShapeProperty); set => SetValue(KeepShapeProperty, value); }

    public static readonly DependencyProperty BackProperty = DependencyProperty.Register(nameof(Back), typeof(Brush), typeof(MusicCover),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush? Back { get => (Brush?)GetValue(BackProperty); set => SetValue(BackProperty, value); }

    public static readonly DependencyProperty GlyphBrushProperty = DependencyProperty.Register(nameof(GlyphBrush), typeof(Brush), typeof(MusicCover),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush? GlyphBrush { get => (Brush?)GetValue(GlyphBrushProperty); set => SetValue(GlyphBrushProperty, value); }

    private static readonly Typeface IconFace = new(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private ImageBrush? _picture;
    private string _asked = "";
    private MusicCovers? _covers;

    public MusicCover()
    {
        SnapsToDevicePixels = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        SetResourceReference(BackProperty, "SegmentBrush");
        SetResourceReference(GlyphBrushProperty, "TextFaintBrush");
        Loaded += (_, _) =>
        {
            if (_covers == null && App.Services?.GetService<MusicCovers>() is { } covers)
            {
                _covers = covers;
                _covers.Changed += OnCoversChanged;
            }
            Reload();
        };
        Unloaded += (_, _) =>
        {
            if (_covers != null) _covers.Changed -= OnCoversChanged;
            _covers = null;
            Show(null);
            _asked = "";
        };
    }

    /// <summary>It shows a picture (tests).</summary>
    public bool HasPicture => _picture != null;

    private void OnCoversChanged()
    {
        _asked = "";
        Show(null);
        Reload();
    }

    private void Reload()
    {
        var track = Track;
        // 2.0.0: an audiobook's file shows the book's picture
        if (track is { IsBookPart: true })
        {
            _asked = "";
            Show(track.Thumbnail is { Length: > 0 } cover ? Converters.BytesToImageConverter.ToImage(cover) : null);
            return;
        }
        if (_covers == null || track == null || track.YoutubeId.Length == 0)
        {
            _asked = "";
            Show(null);
            return;
        }
        var key = (IsLarge ? "L" : "S") + track.YoutubeId;
        if (key == _asked && _picture != null) return;
        _asked = key;
        if (_covers.TryGet(track.YoutubeId, IsLarge) is { } ready) { Show(ready); return; }
        Show(null);
        _covers.Request(track, IsLarge, image =>
        {
            // another track since (the row was reused), or off screen
            if (_asked == key && _covers != null) Show(image);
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
        double w = double.IsInfinity(available.Width) ? 160 : available.Width;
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
        dc.DrawRoundedRectangle(Back, null, rect, r, r);
        double size = Math.Clamp(Math.Min(rect.Width, rect.Height) * 0.42, 9, 40);
        var glyph = new FormattedText(Glyphs.Music, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, IconFace, size, GlyphBrush ?? Brushes.Gray, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(glyph, new Point((rect.Width - glyph.Width) / 2, (rect.Height - glyph.Height) / 2));
    }
}
