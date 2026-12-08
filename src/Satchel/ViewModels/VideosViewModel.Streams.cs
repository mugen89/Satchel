using CommunityToolkit.Mvvm.ComponentModel;
using Satchel.Behaviors;
using Satchel.Models;
using Satchel.Services;
using Satchel.Services.Downloads;

namespace Satchel.ViewModels;

/// <summary>
/// Videos (1.4.11): another site's video plays straight from the site — yt-dlp says where its video is right now (one
/// file, or an HLS list) and the player reads it from there, like a downloaded file. No download needed; downloading is
/// still there for watching offline. The address is kept for a while (sites sign them and they expire), and read again
/// when it's old or stops working.
/// </summary>
public sealed partial class VideosViewModel
{
    private readonly Dictionary<int, OtherSites.Stream> _streams = [];
    private bool _streamRetried;

    /// <summary>The site's video playing right now, from the site (null for YouTube and downloaded files).</summary>
    [ObservableProperty] private OtherSites.Stream? _playingStream;

    public bool IsStreaming => PlayingStream != null;
    /// <summary>"From Dailymotion · 720p" for the player's actions.</summary>
    public string StreamText => PlayingStream is { } s && Playing is { } v ? $"From {v.Site}" + (s.Label.Length > 0 ? " · " + s.Label : "") : "";
    /// <summary>The player's "open it outside" button: YouTube, or the video's own site.</summary>
    public string OpenOnSiteText => Playing is { IsExternal: true } v ? v.Site : "YouTube";
    public string OpenOnSiteLong => Playing is { IsExternal: true } v ? $"Open on {v.Site}" : "Open on YouTube";

    partial void OnPlayingStreamChanged(OtherSites.Stream? value)
    {
        OnPropertyChanged(nameof(IsStreaming));
        OnPropertyChanged(nameof(StreamText));
    }

    /// <summary>Play another site's video from the site: the address and where to start.</summary>
    public event Action<OtherSites.Stream, double>? StreamRequested;

    /// <summary>What the player area says while the site's video is looked up ("Getting the video from Dailymotion…"), or null when done.</summary>
    public event Action<string?>? StreamStatusChanged;

    /// <summary>
    /// Where another site's video is right now (kept for 20 minutes; <paramref name="fresh"/> reads it again). Null with
    /// the reason: "tools" (yt-dlp isn't set up), "offline", or what the site or yt-dlp said.
    /// </summary>
    private async Task<(OtherSites.Stream? Stream, string Error)> StreamForAsync(Video video, bool fresh = false)
    {
        if (!fresh && _streams.TryGetValue(video.Id, out var kept) && kept.IsFresh) return (kept, "");
        if (_downloads.Tools.YtDlp == null) return (null, "tools");
        if (!_web.IsAvailable) return (null, "offline");
        StreamStatusChanged?.Invoke($"Getting the video from {video.Site}…");
        try
        {
            var (stream, error) = await OtherSites.SignedInAsync(_signIns, video.Url, AskSignInAsync, browser => OtherSites.StreamAsync(_downloads.Tools, video.Url, default, browser));
            if (stream != null) _streams[video.Id] = stream;
            return (stream, error);
        }
        catch (Exception ex)
        {
            App.Log("Videos: another site's video", ex);
            return (null, ex.Message);
        }
        finally { StreamStatusChanged?.Invoke(null); }
    }

    /// <summary>A site's video read when it was saved: the first play needn't ask again.</summary>
    private void KeepStream(Video video, OtherSites.Stream? stream)
    {
        if (stream != null && video.Id > 0) _streams[video.Id] = stream;
    }

    /// <summary>
    /// Plays another site's video from the site (the player is open on it already). False when it can't — then it asks:
    /// download it, or open it on the site.
    /// </summary>
    private async Task<bool> PlayFromSiteAsync(Video video, double start)
    {
        var (stream, error) = await StreamForAsync(video);
        if (!ReferenceEquals(Playing, video)) return true; // another video was picked meanwhile
        if (stream != null)
        {
            _streamRetried = false;
            PlayingStream = stream;
            StreamRequested?.Invoke(stream, start);
            return true;
        }
        Playing = null;
        PlayingStream = null;
        var why = error switch
        {
            "tools" => $"Videos from {video.Site} are read with yt-dlp, the free tool behind the downloads — it isn't set up yet.",
            "offline" => $"Satchel is offline, so it can't read the video from {video.Site}.",
            OtherSites.SignIn => $"{video.Site} wants you signed in for this video, and it isn't read without your browser's sign-in.",
            _ => $"{video.Site} didn't give a video Satchel can play here ({error.TrimEnd('.')})."
        };
        // (a site that wants a sign-in you didn't allow: a download would want it too)
        if (error == OtherSites.SignIn) _toasts.Warning(why);
        else if (error != "offline" && await _dialogs.ConfirmAsync("Download it to watch here?", why + " A download plays here, offline too.", "Download", cancelText: $"Open on {video.Site}"))
            await Download(video);
        else if (error == "offline") _toasts.Warning(why);
        else UiCommands.OpenUrl.Execute(video.Url);
        return false;
    }

    /// <summary>
    /// The site's video stopped (its address expired, or the server refused it): read it again once and carry on at the same
    /// moment; if that fails too, say so (download it, or open it on the site).
    /// </summary>
    public async void OnStreamError()
    {
        if (Playing is not { IsExternal: true } v) return;
        if (!_streamRetried)
        {
            _streamRetried = true;
            var at = CurrentTime;
            var (fresh, _) = await StreamForAsync(v, fresh: true);
            if (fresh != null && ReferenceEquals(Playing, v))
            {
                PlayingStream = fresh;
                StreamRequested?.Invoke(fresh, at);
                return;
            }
        }
        if (!ReferenceEquals(Playing, v)) return;
        PlayingStream = null;
        PlayerMessageRequested?.Invoke($"The video from {v.Site} couldn't be played here. Download it to watch it in Satchel (offline too), or open it on {v.Site}.");
        _toasts.Show($"{v.Site}'s video couldn't be played here", ToastKind.Warning, "Download", () => _ = Download(v), durationMs: 8000);
    }
}
