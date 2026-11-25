using System.Windows;
using System.Windows.Controls;

namespace Satchel.Controls;

/// <summary>The song playing, its seek bar, the buttons and the volume (1.5.15). Its DataContext is the MusicService.</summary>
public partial class MusicNow : UserControl
{
    /// <summary>Satchel is locked: no title and no cover.</summary>
    public static readonly DependencyProperty IsLockedProperty = DependencyProperty.Register(nameof(IsLocked), typeof(bool), typeof(MusicNow), new PropertyMetadata(false));
    public bool IsLocked { get => (bool)GetValue(IsLockedProperty); set => SetValue(IsLockedProperty, value); }

    public MusicNow() => InitializeComponent();

    /// <summary>The parts (tests).</summary>
    public SeekBar SeekPart => Seek;
    public VolumeBar Volume => VolumePart;
}
