using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Satchel.Controls;

/// <summary>
/// The music player on one line (1.5.16): the song with how far it has got, previous / play / next and the volume. The top
/// bar's player and the detached slim bar are this. Its DataContext is the MusicService.
/// </summary>
public partial class MusicStrip : UserControl
{
    private static DependencyProperty Flag(string name, bool value) => DependencyProperty.Register(name, typeof(bool), typeof(MusicStrip), new PropertyMetadata(value));

    /// <summary>Which song it is (off: only the buttons and the volume).</summary>
    public static readonly DependencyProperty ShowSongProperty = Flag(nameof(ShowSong), true);
    public static readonly DependencyProperty ShowTitleProperty = Flag(nameof(ShowTitle), true);
    public static readonly DependencyProperty ShowPreviousProperty = Flag(nameof(ShowPrevious), true);
    /// <summary>Satchel is locked: nothing of the song.</summary>
    public static readonly DependencyProperty IsLockedProperty = Flag(nameof(IsLocked), false);
    /// <summary>The title's width (not given: as wide as it needs, up to 180) — a fixed one keeps the buttons where they are from song to song.</summary>
    public static readonly DependencyProperty TitleWidthProperty = DependencyProperty.Register(nameof(TitleWidth), typeof(double), typeof(MusicStrip), new PropertyMetadata(double.NaN));
    public static readonly DependencyProperty LockedWidthProperty = DependencyProperty.Register(nameof(LockedWidth), typeof(double), typeof(MusicStrip), new PropertyMetadata(double.NaN));
    public static readonly DependencyProperty VolumeWidthProperty = DependencyProperty.Register(nameof(VolumeWidth), typeof(double), typeof(MusicStrip), new PropertyMetadata(100.0));
    /// <summary>A click on the song runs this ("Music" is its parameter); without one the song isn't a button.</summary>
    public static readonly DependencyProperty OpenCommandProperty = DependencyProperty.Register(nameof(OpenCommand), typeof(ICommand), typeof(MusicStrip), new PropertyMetadata(null));

    public bool ShowSong { get => (bool)GetValue(ShowSongProperty); set => SetValue(ShowSongProperty, value); }
    public bool ShowTitle { get => (bool)GetValue(ShowTitleProperty); set => SetValue(ShowTitleProperty, value); }
    public bool ShowPrevious { get => (bool)GetValue(ShowPreviousProperty); set => SetValue(ShowPreviousProperty, value); }
    public bool IsLocked { get => (bool)GetValue(IsLockedProperty); set => SetValue(IsLockedProperty, value); }
    public double TitleWidth { get => (double)GetValue(TitleWidthProperty); set => SetValue(TitleWidthProperty, value); }
    public double LockedWidth { get => (double)GetValue(LockedWidthProperty); set => SetValue(LockedWidthProperty, value); }
    public double VolumeWidth { get => (double)GetValue(VolumeWidthProperty); set => SetValue(VolumeWidthProperty, value); }
    public ICommand? OpenCommand { get => (ICommand?)GetValue(OpenCommandProperty); set => SetValue(OpenCommandProperty, value); }

    public MusicStrip() => InitializeComponent();
}
