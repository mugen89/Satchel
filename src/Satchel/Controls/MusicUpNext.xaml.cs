using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Satchel.Services;

namespace Satchel.Controls;

/// <summary>
/// The queue in the player (1.5.15): what plays after the song playing — or (1.5.16) the whole queue, the songs before it too,
/// following the song as it changes. Its DataContext is the <see cref="MusicService"/>.
/// </summary>
public partial class MusicUpNext : UserControl
{
    private MusicService? _music;

    public MusicUpNext()
    {
        InitializeComponent();
        // the service lives as long as Satchel: it's only listened to while this is on screen
        Loaded += (_, _) => Listen(DataContext as MusicService);
        Unloaded += (_, _) => Listen(null);
        DataContextChanged += (_, _) => { if (IsLoaded) Listen(DataContext as MusicService); };
        IsVisibleChanged += (_, _) => { if (IsVisible) FollowLater(); };
    }

    /// <summary>The parts (tests).</summary>
    public ItemsControl SongsPart => Songs;
    public TilePanel? Panel => Find(Songs);

    private void Listen(MusicService? music)
    {
        if (ReferenceEquals(_music, music)) return;
        if (_music != null) _music.PropertyChanged -= OnMusicChanged;
        _music = music;
        if (_music == null) return;
        _music.PropertyChanged += OnMusicChanged;
        FollowLater();
    }

    private void OnMusicChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MusicService.ShowPlayed):
                FollowLater();
                break;
            // another song, or another queue: it's shown — unless you're looking through the list right now
            case nameof(MusicService.Current) or nameof(MusicService.PlayerList) when !IsMouseOver:
                FollowLater();
                break;
        }
    }

    private void FollowLater() => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Follow);

    /// <summary>The song playing near the top, with one or two of the ones before it in sight; without those, the list's top.</summary>
    private void Follow()
    {
        if (_music == null || !IsVisible || Panel is not { } panel) return;
        UpdateLayout();
        if (!_music.ShowPlayed) { panel.SetVerticalOffset(0); return; }
        int at = -1;
        for (int i = 0; i < _music.PlayerList.Count && at < 0; i++)
            if (ReferenceEquals(_music.PlayerList[i], _music.Current)) at = i;
        if (at >= 0) panel.ScrollNear(at, panel.TileHeight * (panel.ViewportHeight < 200 ? 1 : 2));
    }

    private static TilePanel? Find(DependencyObject d)
    {
        if (d is TilePanel panel) return panel;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            if (Find(VisualTreeHelper.GetChild(d, i)) is { } found) return found;
        return null;
    }
}
