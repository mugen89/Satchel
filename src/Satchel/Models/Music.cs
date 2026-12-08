using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>A list of YouTube / YouTube Music tracks played in the background music player.</summary>
public partial class MusicPlaylist : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    /// <summary>The YouTube playlist link it was imported from (empty for hand-made lists).</summary>
    [ObservableProperty][property: Encrypted] private string _sourceUrl = "";
    [ObservableProperty] private string _color = "teal";
    [ObservableProperty] private double _sortOrder;
    /// <summary>
    /// 1.5.15: the YouTube ids of tracks moved to another playlist or taken out (comma-separated): "Refresh from YouTube"
    /// doesn't bring them back.
    /// </summary>
    [ObservableProperty][property: Encrypted] private string _leftOut = "";

    [ObservableProperty][property: NotMapped] private int _trackCount;
    /// <summary>The playlist the Music page shows.</summary>
    [ObservableProperty][property: NotMapped] private bool _isOpen;

    [NotMapped] public string? CountText => TrackCount > 0 ? TrackCount.ToString("#,0") : null;
    partial void OnTrackCountChanged(int value) => OnPropertyChanged(nameof(CountText));

    [NotMapped] public IReadOnlyCollection<string> LeftOutIds => LeftOut.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);

    /// <summary>Tracks that left it stay out on the next refresh — or (<paramref name="isOut"/> false) may come back. True when that changed anything.</summary>
    public bool SetLeftOut(IEnumerable<string> ids, bool isOut)
    {
        var now = LeftOutIds.ToHashSet(StringComparer.Ordinal);
        int before = now.Count;
        if (isOut) now.UnionWith(ids);
        else now.ExceptWith(ids);
        if (now.Count == before) return false;
        LeftOut = string.Join(",", now.Order(StringComparer.Ordinal));
        return true;
    }
}

public partial class MusicTrack : Entity
{
    [ObservableProperty] private int _playlistId;
    [ObservableProperty][property: Encrypted] private string _youtubeId = "";
    /// <summary>What YouTube calls it.</summary>
    [ObservableProperty][property: Encrypted] private string _title = "";
    /// <summary>The channel, or the artist YouTube Music gives.</summary>
    [ObservableProperty][property: Encrypted] private string _artist = "";
    [ObservableProperty][property: Encrypted] private byte[]? _thumbnail;
    [ObservableProperty] private double _duration;
    [ObservableProperty] private double _sortOrder;
    [ObservableProperty] private int _playCount;
    [ObservableProperty] private DateTime? _lastPlayedAt;
    /// <summary>The video's owner doesn't allow playback outside YouTube; the player skips it.</summary>
    [ObservableProperty] private bool _cannotEmbed;
    /// <summary>1.5.15: your own name for it ("" = YouTube's). The same song in other playlists has it too.</summary>
    [ObservableProperty][property: Encrypted] private string _customTitle = "";
    /// <summary>1.5.15: your own name for who plays it ("" = YouTube's).</summary>
    [ObservableProperty][property: Encrypted] private string _customArtist = "";
    /// <summary>1.5.15: tags, comma-separated. The same song in other playlists has them too.</summary>
    [ObservableProperty][property: Encrypted] private string _tags = "";

    [ObservableProperty][property: NotMapped] private bool _isCurrent;
    /// <summary>An entry of the queue before the one playing (1.5.16).</summary>
    [ObservableProperty][property: NotMapped] private bool _isPast;

    /// <summary>2.0.0: an audiobook's file in the queue — played from the disk, not from YouTube (never stored).</summary>
    [NotMapped] public string FilePath { get; set; } = "";
    /// <summary>2.0.0: which of its book's files it is.</summary>
    [NotMapped] public int BookPart { get; set; } = -1;
    [NotMapped] public bool IsBookPart => FilePath.Length > 0;

    [NotMapped] public string DurationText => Duration > 0 ? Core.YouTube.FormatTime(Duration) : "";
    [NotMapped] public string DisplayTitle => CustomTitle.Length > 0 ? CustomTitle : string.IsNullOrWhiteSpace(Title) ? "YouTube track" : Title;
    [NotMapped] public string DisplayArtist => CustomArtist.Length > 0 ? CustomArtist : Artist;
    [NotMapped] public bool IsRenamed => CustomTitle.Length > 0 || CustomArtist.Length > 0;
    [NotMapped] public IReadOnlyList<string> TagList => Note.SplitTags(Tags);
    [NotMapped] public bool HasTags => TagList.Count > 0;
    /// <summary>The whole title when the mouse rests on it — and what YouTube calls it, when you gave it another name.</summary>
    [NotMapped] public string TitleTip => CustomTitle.Length > 0 && Title.Length > 0 && Title != CustomTitle ? $"{CustomTitle}\nOn YouTube: {Title}" : DisplayTitle;

    partial void OnDurationChanged(double value) => OnPropertyChanged(nameof(DurationText));

    partial void OnTitleChanged(string value) => RaiseTitle();
    partial void OnCustomTitleChanged(string value) => RaiseTitle();

    private void RaiseTitle()
    {
        OnPropertyChanged(nameof(DisplayTitle));
        OnPropertyChanged(nameof(TitleTip));
        OnPropertyChanged(nameof(IsRenamed));
    }

    partial void OnArtistChanged(string value) => OnPropertyChanged(nameof(DisplayArtist));

    partial void OnCustomArtistChanged(string value)
    {
        OnPropertyChanged(nameof(DisplayArtist));
        OnPropertyChanged(nameof(IsRenamed));
    }

    partial void OnTagsChanged(string value)
    {
        OnPropertyChanged(nameof(TagList));
        OnPropertyChanged(nameof(HasTags));
    }

    /// <summary>The same track as an object of its own: an entry of the playing queue, or (with no id) a copy for another playlist.</summary>
    public MusicTrack Copy() => new()
    {
        Id = Id, PlaylistId = PlaylistId, YoutubeId = YoutubeId, Title = Title, Artist = Artist, Thumbnail = Thumbnail, Duration = Duration, SortOrder = SortOrder,
        PlayCount = PlayCount, LastPlayedAt = LastPlayedAt, CannotEmbed = CannotEmbed, CustomTitle = CustomTitle, CustomArtist = CustomArtist, Tags = Tags,
        IsPrivate = IsPrivate, CreatedAt = CreatedAt, UpdatedAt = UpdatedAt, FilePath = FilePath, BookPart = BookPart
    };

    /// <summary>A tag list as it's kept: no # in front, each once (whatever its case), separated by commas.</summary>
    public static string JoinTags(IEnumerable<string> tags) =>
        string.Join(", ", tags.Select(CleanTag).Where(t => t.Length > 0).Distinct(StringComparer.CurrentCultureIgnoreCase));

    public static string CleanTag(string tag) => string.Join(' ', tag.Trim().TrimStart('#').Replace(',', ' ').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
