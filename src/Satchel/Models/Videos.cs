using System.ComponentModel.DataAnnotations.Schema;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Satchel.Models;

/// <summary>A followed YouTube channel (checked through its public RSS feed — no account or API key).</summary>
public partial class VideoChannel : Entity
{
    [ObservableProperty][property: Encrypted] private string _youtubeId = "";
    [ObservableProperty][property: Encrypted] private string _title = "";
    [ObservableProperty][property: Encrypted] private string _handle = "";
    [ObservableProperty][property: Encrypted] private byte[]? _avatar;
    [ObservableProperty][property: Encrypted] private string _lastError = "";
    [ObservableProperty] private DateTime? _lastCheckedAt;
    [ObservableProperty] private double _sortOrder;
    [ObservableProperty] private bool _notify = true;
    [ObservableProperty] private string _color = "red";
    /// <summary>The channel group it's in (kept consistent by the Videos page; there's no database constraint).</summary>
    [ObservableProperty] private int? _groupId;
    /// <summary>The Videos tab it's in (1.4.9); null = the first tab.</summary>
    [ObservableProperty] private int? _tabId;

    [ObservableProperty][property: NotMapped] private int _newCount;
    [ObservableProperty][property: NotMapped] private bool _isChecking;
}

/// <summary>A folder of channels in the Videos side panel (Study, Music, Gaming…). A private group hides its channels and their videos.</summary>
public partial class VideoGroup : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty] private string _color = "sky";
    [ObservableProperty] private string _icon = "";
    [ObservableProperty] private double _sortOrder;
    [ObservableProperty] private bool _isCollapsed;
    /// <summary>The Videos tab it's in (1.4.9); null = the first tab.</summary>
    [ObservableProperty] private int? _tabId;
}

/// <summary>
/// A tab of the Videos page (1.4.9): its own channels, groups, playlists and saved videos — like profiles (Main, Poker,
/// Study…). The first tab is built in (null everywhere); a private tab hides all of it.
/// </summary>
public partial class VideoTab : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    [ObservableProperty] private string _icon = "";
    [ObservableProperty] private string _color = "sky";
    [ObservableProperty] private double _sortOrder;
}

/// <summary>A playlist brought in whole (1.4.9): its videos in order, from YouTube or another site.</summary>
public partial class VideoPlaylist : Entity
{
    [ObservableProperty][property: Encrypted] private string _name = "";
    /// <summary>Where it came from (a YouTube playlist link, or another site's); "" = made here.</summary>
    [ObservableProperty][property: Encrypted] private string _sourceUrl = "";
    [ObservableProperty][property: Encrypted] private string _author = "";
    /// <summary>"" = YouTube; else the site.</summary>
    [ObservableProperty] private string _site = "";
    [ObservableProperty] private int? _tabId;
    [ObservableProperty] private string _color = "red";
    [ObservableProperty] private double _sortOrder;
    [ObservableProperty] private DateTime? _syncedAt;

    [ObservableProperty][property: NotMapped] private int _count;
    [ObservableProperty][property: NotMapped] private int _watched;
    [ObservableProperty][property: NotMapped] private bool _isSelected;
    [NotMapped] public string ProgressText => Count == 0 ? "empty" : Watched == 0 ? (Count == 1 ? "1 video" : $"{Count:#,0} videos") : $"{Watched:#,0} of {Count:#,0} watched";
    partial void OnCountChanged(int value) => OnPropertyChanged(nameof(ProgressText));
    partial void OnWatchedChanged(int value) => OnPropertyChanged(nameof(ProgressText));
}

/// <summary>A video's place in a playlist.</summary>
public partial class VideoPlaylistItem : Entity
{
    [ObservableProperty] private int _playlistId;
    [ObservableProperty] private int _videoId;
    [ObservableProperty] private double _sortOrder;
}

/// <summary>
/// A video you deleted (1.4.11). Its id is kept so the channel's feed, or the playlist's next check, doesn't bring it back.
/// Saving the video again yourself clears it.
/// </summary>
public partial class VideoDeleted : Entity
{
    [ObservableProperty][property: Encrypted] private string _youtubeId = "";
    /// <summary>The channel it came from (null for a saved video, a playlist's or another site's).</summary>
    [ObservableProperty] private int? _channelId;
}

public enum VideoState { New = 0, Seen = 1, Watched = 2 }

public partial class Video : Entity
{
    /// <summary>YouTube's video id; for a video from another site, an id of Satchel's own ("vimeo-123456").</summary>
    [ObservableProperty][property: Encrypted] private string _youtubeId = "";
    /// <summary>"" = YouTube; else the site it's from ("Dailymotion", "ArchiveOrg"…), 1.4.9.</summary>
    [ObservableProperty] private string _site = "";
    /// <summary>The page of a video from another site.</summary>
    [ObservableProperty][property: Encrypted] private string _sourceUrl = "";
    /// <summary>The Videos tab of a video that isn't from a followed channel (saved, a playlist's, another site's); null = the first tab.</summary>
    [ObservableProperty] private int? _tabId;
    [ObservableProperty] private int? _channelId;
    [ObservableProperty][property: Encrypted] private string _title = "";
    [ObservableProperty][property: Encrypted] private string _author = "";
    [ObservableProperty][property: Encrypted] private byte[]? _thumbnail;
    [ObservableProperty][property: Encrypted] private string _notes = "";
    [ObservableProperty] private DateTime? _publishedAt;
    [ObservableProperty] private VideoState _state;
    [ObservableProperty] private bool _isSaved;
    [ObservableProperty] private bool _isWatchLater;
    [ObservableProperty] private bool _isShort;
    [ObservableProperty] private int? _boardId;
    [ObservableProperty] private double _position;
    [ObservableProperty] private double _duration;
    [ObservableProperty] private long _views;
    [ObservableProperty] private DateTime? _watchedAt;
    /// <summary>The video's description (from the channel feed, or fetched the first time it's played); chapters are read from it.</summary>
    [ObservableProperty][property: Encrypted] private string _description = "";
    /// <summary>
    /// The downloaded copy: a path relative to the downloads folder (or a full path when it lives elsewhere); "" = not
    /// downloaded. The file itself is a normal, unencrypted video next to the app, so it can go missing — every use checks.
    /// </summary>
    [ObservableProperty][property: Encrypted] private string _downloadFile = "";
    [ObservableProperty] private DateTime? _downloadedAt;
    [ObservableProperty] private long _downloadBytes;
    /// <summary>"1080p", "720p", "Audio"…</summary>
    [ObservableProperty] private string _downloadQuality = "";
    /// <summary>Download state for the page (not saved): see <see cref="Services.DownloadState"/>.</summary>
    [ObservableProperty][property: NotMapped] private Services.DownloadState _downloadState;
    [ObservableProperty][property: NotMapped] private double _downloadProgress;
    [ObservableProperty][property: NotMapped] private string _downloadStatus = "";
    /// <summary>After 1.6.2: picked in the Videos page, with others, to do one thing to them all (not saved).</summary>
    [ObservableProperty][property: NotMapped] private bool _isPicked;

    /// <summary>
    /// Read without its picture (the Videos page's list, after 1.6.2: thousands of videos don't hold thousands of pictures):
    /// saving it leaves the stored picture as it is (<see cref="Data.AppDbContext"/>), and the picture is read as it comes into
    /// sight (<see cref="Services.VideoThumbs"/>). Giving it a picture makes it whole again.
    /// </summary>
    [NotMapped] public bool LacksThumbnail { get; set; }

    partial void OnThumbnailChanged(byte[]? value) => LacksThumbnail = false;

    [NotMapped] public bool IsUnseen => State == VideoState.New;
    [NotMapped] public bool IsWatched => State == VideoState.Watched;
    [NotMapped] public double WatchProgress => Duration > 0 ? Math.Clamp(Position / Duration, 0, 1) : 0;
    [NotMapped] public string Url => IsExternal ? SourceUrl : Core.YouTube.WatchUrl(YoutubeId);
    /// <summary>From another site than YouTube: it plays here once it's downloaded.</summary>
    [NotMapped] public bool IsExternal => Site.Length > 0;
    /// <summary>Started but not finished (listed under "Continue watching").</summary>
    [NotMapped] public bool IsInProgress => State != VideoState.Watched && Duration > 60 && WatchProgress is > 0.02 and < 0.95;
    [NotMapped] public string DurationText => Duration > 0 ? Core.YouTube.FormatTime(Duration) : "";
    [NotMapped] public string RemainingText => Duration > 0 && Position > 0 ? Core.YouTube.FormatTime(Math.Max(0, Duration - Position)) + " left" : "";
    [NotMapped] public bool HasDownload => DownloadFile.Length > 0;
    [NotMapped] public bool IsDownloaded => DownloadState == Services.DownloadState.Ready;
    [NotMapped] public bool IsDownloadMissing => DownloadState == Services.DownloadState.Missing;
    [NotMapped] public bool IsDownloading => DownloadState is Services.DownloadState.Queued or Services.DownloadState.Downloading or Services.DownloadState.Merging;
    [NotMapped] public bool IsDownloadFailed => DownloadState == Services.DownloadState.Failed;
    [NotMapped] public bool ShowDownloadBadge => DownloadState != Services.DownloadState.None;
    /// <summary>There's a downloaded file to delete (finished, not missing; also while its check is still running).</summary>
    [NotMapped] public bool CanDeleteFile => HasDownload && !IsDownloading && !IsDownloadMissing;
    /// <summary>What the Downloads list's remove button does for this card (1.4.11).</summary>
    [NotMapped] public string RemoveDownloadTip => DownloadState switch
    {
        Services.DownloadState.Queued or Services.DownloadState.Downloading or Services.DownloadState.Merging => "Cancel the download",
        Services.DownloadState.Failed => "Clear the failed download",
        Services.DownloadState.Missing => "Forget the missing copy (nothing is deleted)",
        _ => "Delete the downloaded file (the video stays)"
    };
    [NotMapped] public string RemoveDownloadGlyph => IsDownloading || IsDownloadFailed || IsDownloadMissing ? Core.Glyphs.Close : Core.Glyphs.Delete;
    [NotMapped] public string DownloadSizeText => DownloadBytes > 0 ? Core.Format.Bytes(DownloadBytes) : "";
    /// <summary>The little label on the card: the quality when it's downloaded, the percentage while downloading…</summary>
    [NotMapped] public string DownloadBadgeText => DownloadState switch
    {
        Services.DownloadState.Ready => DownloadQuality.Length > 0 ? DownloadQuality : "Offline",
        Services.DownloadState.Downloading => $"{(int)Math.Round(DownloadProgress * 100)}%",
        Services.DownloadState.Queued => "Queued",
        Services.DownloadState.Merging => "Joining…",
        Services.DownloadState.Missing => "Missing",
        Services.DownloadState.Failed => "Failed",
        _ => ""
    };

    partial void OnDownloadProgressChanged(double value) => OnPropertyChanged(nameof(DownloadBadgeText));
    partial void OnDownloadQualityChanged(string value) => OnPropertyChanged(nameof(DownloadBadgeText));

    partial void OnDownloadStateChanged(Services.DownloadState value)
    {
        OnPropertyChanged(nameof(IsDownloaded));
        OnPropertyChanged(nameof(IsDownloadMissing));
        OnPropertyChanged(nameof(IsDownloading));
        OnPropertyChanged(nameof(IsDownloadFailed));
        OnPropertyChanged(nameof(ShowDownloadBadge));
        OnPropertyChanged(nameof(DownloadBadgeText));
        OnPropertyChanged(nameof(CanDeleteFile));
        OnPropertyChanged(nameof(RemoveDownloadTip));
        OnPropertyChanged(nameof(RemoveDownloadGlyph));
    }

    partial void OnDownloadFileChanged(string value)
    {
        OnPropertyChanged(nameof(HasDownload));
        OnPropertyChanged(nameof(CanDeleteFile));
    }
    partial void OnDownloadBytesChanged(long value) => OnPropertyChanged(nameof(DownloadSizeText));

    partial void OnStateChanged(VideoState value)
    {
        OnPropertyChanged(nameof(IsUnseen));
        OnPropertyChanged(nameof(IsWatched));
        OnPropertyChanged(nameof(IsInProgress));
    }

    partial void OnPositionChanged(double value)
    {
        OnPropertyChanged(nameof(WatchProgress));
        OnPropertyChanged(nameof(IsInProgress));
        OnPropertyChanged(nameof(RemainingText));
    }

    partial void OnDurationChanged(double value)
    {
        OnPropertyChanged(nameof(WatchProgress));
        OnPropertyChanged(nameof(IsInProgress));
        OnPropertyChanged(nameof(DurationText));
        OnPropertyChanged(nameof(RemainingText));
    }
}

/// <summary>A timestamped note on a video.</summary>
public partial class VideoNote : Entity
{
    [ObservableProperty] private int _videoId;
    [ObservableProperty] private double _seconds;
    [ObservableProperty][property: Encrypted] private string _text = "";

    [NotMapped] public string TimeText => Core.YouTube.FormatTime(Seconds);
    partial void OnSecondsChanged(double value) => OnPropertyChanged(nameof(TimeText));
}

/// <summary>A chapter read from a video's description ("0:00 Intro").</summary>
public sealed partial class VideoChapter(double seconds, string title) : ObservableObject
{
    public double Seconds { get; } = seconds;
    public string Title { get; } = title;
    public string TimeText => Core.YouTube.FormatTime(Seconds);
    [ObservableProperty] private bool _isCurrent;
}
