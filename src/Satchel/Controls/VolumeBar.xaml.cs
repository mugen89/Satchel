using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Satchel.Services;

namespace Satchel.Controls;

/// <summary>The music player's volume (1.5.15): a speaker that mutes, a bar, and (if asked) the number. Its DataContext is the <see cref="MusicService"/>.</summary>
public partial class VolumeBar : UserControl
{
    public static readonly DependencyProperty ShowNumberProperty = DependencyProperty.Register(nameof(ShowNumber), typeof(bool), typeof(VolumeBar), new PropertyMetadata(false));
    public bool ShowNumber { get => (bool)GetValue(ShowNumberProperty); set => SetValue(ShowNumberProperty, value); }

    public VolumeBar()
    {
        InitializeComponent();
        PreviewMouseWheel += OnWheel;
    }

    /// <summary>The bar (tests).</summary>
    public SeekBar Level => Bar;

    private void OnWheel(object sender, MouseWheelEventArgs e)
    {
        if (DataContext is not MusicService music) return;
        music.ChangeVolume(e.Delta > 0 ? 5 : -5);
        e.Handled = true;
    }
}
