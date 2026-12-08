#if DEBUG
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels;
using Satchel.ViewModels.Dialogs;

namespace Satchel;

/// <summary>
/// Version 1.4.11 checks: deleting videos (a channel's, a saved one with notes and a playlist place, one with a downloaded
/// file, the one playing, the one in the mini player) and Undo; the deleted ids the feed leaves out (kept encrypted); taking
/// a video off the Downloads list whatever its download is doing; the download states kept across a reload; the encrypted
/// ids matched after reading (SQL can't match them: the 1.4.9 playlist check found none). Made-up names only.
/// </summary>
internal static partial class DebugAutomation
{
    private const BindingFlags Hidden1411 = BindingFlags.Instance | BindingFlags.NonPublic;

    private static async Task V1411TestAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        window.WindowState = WindowState.Normal;
        window.Width = 1600;
        window.Height = 1000;
        await Task.Delay(600);
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = false;
        settings.Current.HiddenTabs = "";
        settings.Current.ConfirmDeletes = true;
        settings.Current.VideoMiniOnLeave = false;
        var folder = Path.Combine(dir, "downloads");
        Directory.CreateDirectory(folder);
        Svc<VideoDownloadService>().SetFolder(folder);
        await Task.Delay(300);
        foreach (var (name, part) in new (string, Func<Task>)[]
                 {
                     ("Other sites' videos without downloading (offline checks)", () => { Streams1411(log); return Task.CompletedTask; }),
                     ("Encrypted ids", () => Ids1411Async(log)),
                     ("Deleting videos", () => Delete1411Async(window, vm, dir, log)),
                     ("Off the Downloads list", () => Downloads1411Async(window, vm, dir, log)),
                 })
        {
            log.AppendLine($"== {name} ==");
            try { await part(); }
            catch (Exception ex) { Check(log, false, $"{name} threw: {ex}"); }
            File.WriteAllText(Path.Combine(dir, "v1411.txt"), log.ToString());
        }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1411.txt"), log.ToString());
    }

    // ----- helpers -----

    private static Task Reload1411(VideosViewModel page) => (Task)typeof(VideosViewModel).GetMethod("LoadAsync", Hidden1411)!.Invoke(page, null)!;

    private static List<Video> Every1411(VideosViewModel page) => (List<Video>)typeof(VideosViewModel).GetField("_everyVideo", Hidden1411)!.GetValue(page)!;

    private static Video? Card1411(VideosViewModel page, int id) => Every1411(page).FirstOrDefault(v => v.Id == id);

    /// <summary>A stand-in for a downloaded file (its bytes don't matter: only that it's there).</summary>
    private static string File1411(Video v, int kb)
    {
        var path = Path.Combine(Svc<VideoDownloadService>().Folder, VideoDownloadService.FinalName(v.Title, v.YoutubeId, ".mp4"));
        File.WriteAllBytes(path, new byte[kb * 1024]);
        v.DownloadFile = Path.GetFileName(path);
        v.DownloadBytes = kb * 1024;
        v.DownloadedAt = DateTime.Now;
        v.DownloadQuality = "480p";
        return path;
    }

    private static async Task<T?> Dialog1411<T>() where T : DialogViewModel
    {
        var dialogs = Svc<DialogService>();
        for (int i = 0; i < 40; i++)
        {
            if (dialogs.Dialogs.OfType<T>().LastOrDefault(d => !d.IsClosing) is { } d) return d;
            await Task.Delay(100);
        }
        return null;
    }

    private static bool Exists1411(int id) => Svc<DataStore>().Run(db => db.Videos.IgnoreQueryFilters().Any(v => v.Id == id));

    // ===== other sites' videos played without downloading: which stream, offline =====

    private static Services.Downloads.OtherSites.Stream? Pick1411(string json)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        return Services.Downloads.OtherSites.PickStream(doc.RootElement);
    }

    private static void Streams1411(StringBuilder log)
    {
        // HLS only (as Dailymotion sends): the master list, so the player picks the size and finds the sound
        var hls = Pick1411("""{"formats":[{"format_id":"hls-380","protocol":"m3u8_native","ext":"mp4","vcodec":"avc1.42001e","acodec":"mp4a.40.2","height":288,"url":"https://cdn.example/v/380.m3u8","manifest_url":"https://cdn.example/v/master.m3u8"},{"format_id":"hls-1080","protocol":"m3u8_native","ext":"mp4","vcodec":"avc1.640028","acodec":"mp4a.40.2","height":1080,"url":"https://cdn.example/v/1080.m3u8","manifest_url":"https://cdn.example/v/master.m3u8"}]}""");
        Check(log, hls is { IsHls: true, Url: "https://cdn.example/v/master.m3u8", Label: "1080p" } && hls.Headers.Count == 0, $"HLS only: the master list ({hls?.Url}, {hls?.Label})");
        // files with unknown codecs (as the Internet Archive sends): the MP4, not the Theora .ogv the player can't read; its cookies
        var files = Pick1411("""{"formats":[{"format_id":"0","protocol":"https","ext":"mp4","height":240,"url":"https://files.example/film.mp4","cookies":"ia-csrf=abc; Domain=.example.org; Path=/; Secure; Expires=1800000000; donation-identifier=def; Domain=.example.org; Path=/; Expires=1800000000"},{"format_id":"1","protocol":"https","ext":"ogv","height":304,"url":"https://files.example/film.ogv"}]}""");
        Check(log, files is { IsHls: false, Url: "https://files.example/film.mp4", Label: "240p" } && files.Cookies.Count == 2 && files.Cookies[0] is { Name: "ia-csrf", Value: "abc", Domain: ".example.org", Secure: true } && files.Cookies[1] is { Name: "donation-identifier", Secure: false },
            $"plain files: the MP4 before the .ogv, with the site's two cookies ({files?.Url}, {files?.Cookies.Count} cookies)");
        // files and HLS both (as X sends): one file — H.264 before a higher HEVC one that not every PC decodes
        var both = Pick1411("""{"formats":[{"format_id":"hls-720","protocol":"m3u8_native","ext":"mp4","vcodec":"avc1","acodec":"mp4a","height":720,"url":"https://v.example/720.m3u8"},{"format_id":"http-1080","protocol":"https","ext":"mp4","vcodec":"hvc1","acodec":"mp4a","height":1080,"url":"https://v.example/1080.mp4"},{"format_id":"http-720","protocol":"https","ext":"mp4","vcodec":"avc1.64001f","acodec":"mp4a.40.2","height":720,"url":"https://v.example/720.mp4","http_headers":{"User-Agent":"x","Referer":"https://site.example/"}}]}""");
        Check(log, both is { IsHls: false, Url: "https://v.example/720.mp4" } && both.Headers.Count == 1 && both.Headers["Referer"] == "https://site.example/",
            $"a file before HLS, H.264 before HEVC; only the Referer goes along ({both?.Url}, headers: {string.Join(",", both?.Headers.Keys ?? [])})");
        // DASH pieces only (separate picture and sound): can't be played this way
        var dash = Pick1411("""{"formats":[{"format_id":"v","protocol":"http_dash_segments","ext":"mp4","vcodec":"avc1","acodec":"none","height":720,"url":"https://d.example/v"},{"format_id":"a","protocol":"http_dash_segments","ext":"m4a","vcodec":"none","acodec":"mp4a","url":"https://d.example/a"}]}""");
        Check(log, dash == null, "DASH pieces only: none (it's offered as a download instead)");
        // picture and sound as separate plain files (as Bilibili sends): not sound alone — since 2.0.0 both, played together
        var split = Pick1411("""{"formats":[{"format_id":"30080","protocol":"https","ext":"mp4","vcodec":"avc1.640032","acodec":"none","height":1080,"url":"https://b.example/v.m4s"},{"format_id":"30280","protocol":"https","ext":"m4a","vcodec":"none","acodec":"mp4a.40.2","abr":192,"url":"https://b.example/a.m4s"}]}""");
        Check(log, split is { IsJoined: true, Url: "https://b.example/v.m4s", AudioUrl: "https://b.example/a.m4s" },
            $"picture and sound in separate files: not sound alone — both, played together (2.0.0; {split?.Url} + {split?.AudioUrl})");
        // sound only (a podcast): the best sound
        var sound = Pick1411("""{"formats":[{"format_id":"low","protocol":"https","ext":"mp3","vcodec":"none","acodec":"mp3","abr":64,"url":"https://s.example/low.mp3"},{"format_id":"high","protocol":"https","ext":"mp3","vcodec":"none","acodec":"mp3","abr":192,"url":"https://s.example/high.mp3"}]}""");
        Check(log, sound is { Url: "https://s.example/high.mp3", Label: "Sound only" }, $"sound only: the best ({sound?.Url})");
        // no list, one file
        var single = Pick1411("""{"url":"https://p.example/clip.mp4","ext":"mp4","protocol":"https"}""");
        Check(log, single is { Url: "https://p.example/clip.mp4", IsHls: false }, "a single file and no list of formats");
        // the ad blocker answers only for ads now (the stream's requests pass the same hook)
        Check(log, AdBlock.IsAd("https://googleads.g.doubleclick.net/pagead/id") && AdBlock.IsAd("https://www.youtube.com/api/stats/ads?x=1")
                   && !AdBlock.IsAd("https://vod3.cf.dmcdn.net/sec2(x)/video/1080.m3u8") && !AdBlock.IsAd("https://archive.org/download/a/b.mp4"),
            "the ad blocker refuses only ads: the site's video passes");
    }

    // ===== the encrypted ids =====

    private static async Task Ids1411Async(StringBuilder log)
    {
        var store = Svc<DataStore>();
        var feed = Svc<VideoFeedService>();
        var probe = new Video { YoutubeId = "enc14110001", Title = "A made-up probe", IsSaved = true };
        await store.AddAsync(probe);
        // the reason for matching after reading: the same id encrypts differently every time, so SQL finds nothing
        var ids = new List<string> { "enc14110001" };
        string sql;
        try { sql = store.Run(db => db.Videos.IgnoreQueryFilters().Count(v => ids.Contains(v.YoutubeId))).ToString(); }
        catch (Exception ex) { sql = "threw " + ex.GetType().Name; }
        Check(log, sql != "1", $"an encrypted id can't be matched in SQL (found: {sql}) — so it's matched after reading");
        var stored = await feed.StoredIdsAsync();
        var deleted = await feed.DeletedIdsAsync();
        Check(log, stored.Contains("enc14110001") && deleted.Count == 0, $"the ids read back ({stored.Count} stored, {deleted.Count} deleted)");
        await store.DeleteAsync(probe);
    }

    // ===== deleting videos =====

    private static async Task Delete1411Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var feed = Svc<VideoFeedService>();
        var settings = Svc<SettingsService>().Current;
        var dialogs = Svc<DialogService>();
        var toasts = Svc<ToastService>();
        // a channel with three new videos; a saved one with two notes and a place in a playlist; one with a downloaded file;
        // one to play, one for the mini player
        var channel = new VideoChannel { YoutubeId = "UCmadeup1411", Title = "Made-up Channel 1411", Handle = "@madeup1411" };
        await store.AddAsync(channel);
        var news = Enumerable.Range(1, 3).Select(i => new Video
        {
            YoutubeId = $"ch1411{i:00000}", ChannelId = channel.Id, Title = $"Made-up upload {i}", Author = channel.Title,
            PublishedAt = DateTime.Today.AddDays(-i), State = VideoState.New
        }).ToList();
        await store.AddRangeAsync(news);
        var saved = new Video { YoutubeId = "sv141100001", Title = "A saved made-up lecture", Author = "Someone", IsSaved = true, State = VideoState.Seen, Duration = 1800 };
        var other = new Video { YoutubeId = "pq141100001", Title = "Another made-up lecture", Author = "Someone", State = VideoState.Seen };
        var withFile = new Video { YoutubeId = "dl141100001", Title = "A made-up film to keep offline", Author = "Someone", IsSaved = true, State = VideoState.Seen };
        var toPlay = new Video { YoutubeId = "py141100001", Title = "A made-up video playing", Author = "Someone", IsSaved = true, State = VideoState.Seen };
        var inMini = new Video { YoutubeId = "mi141100001", Title = "A made-up video in the mini player", Author = "Someone", IsSaved = true, State = VideoState.Seen };
        var filePath = File1411(withFile, 200);
        await store.AddRangeAsync(new[] { saved, other, withFile, toPlay, inMini });
        await store.AddRangeAsync(new[] { new VideoNote { VideoId = saved.Id, Seconds = 60, Text = "made-up note one" }, new VideoNote { VideoId = saved.Id, Seconds = 600, Text = "made-up note two" } });
        var playlist = new VideoPlaylist { Name = "Made-up playlist 1411" };
        await store.AddAsync(playlist);
        await store.AddRangeAsync(new[] { new VideoPlaylistItem { PlaylistId = playlist.Id, VideoId = saved.Id, SortOrder = 0 }, new VideoPlaylistItem { PlaylistId = playlist.Id, VideoId = other.Id, SortOrder = 1 } });

        var page = await PageAsync<VideosViewModel>(vm, "Videos", null, 1200);
        await Reload1411(page);
        page.SelectSectionCommand.Execute("All");
        await Until(() => Card1411(page, withFile.Id)?.IsDownloaded == true, 40);
        Check(log, news.All(n => Card1411(page, n.Id) != null) && Card1411(page, saved.Id) != null && page.NewCount == 3, $"the made-up videos are on the page ({page.NewCount} new)");
        var match = await page.MatchVideosAsync(["ch141100002", "sv141100001", "nope1411xxx"]);
        Check(log, match.Count == 2 && match["ch141100002"] == news[1].Id && match["sv141100001"] == saved.Id, "the videos you have are found by their ids (after reading)");

        // the bin on a card, the menu's last line, the player's button
        var card = Card1411(page, withFile.Id)!;
        card.IsWatchLater = true; // (the bar of buttons stays up on a "watch later" card: the bin shows in the shot)
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "videos-bin.png"));
        card.IsWatchLater = false;

        // 1. a channel's video, asked first: the question says what goes and that the channel won't bring it back
        settings.ConfirmDeletes = true;
        var c1 = Card1411(page, news[0].Id)!;
        var task = page.DeleteVideoCommand.ExecuteAsync(c1);
        var ask = await Dialog1411<ConfirmDialogViewModel>();
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "videos-delete-ask.png"));
        Check(log, ask != null && ask.Message.Contains("goes from Satchel") && ask.Message.Contains("won't bring it back") && !ask.Message.Contains("downloaded file") && ask.ConfirmText == "Delete video" && ask.IsDanger,
            $"a channel's video: asked first ({ask?.Message})");
        ask?.ConfirmCommand.Execute(null);
        await task;
        Check(log, !Exists1411(c1.Id) && Card1411(page, c1.Id) == null && page.Visible.All(v => v.Id != c1.Id) && page.NewCount == 2,
            $"deleted: gone from the database and the page ({page.NewCount} new left)");
        var known = await feed.KnownIdsAsync();
        var storedIds = await feed.StoredIdsAsync();
        var deletedIds = await feed.DeletedIdsAsync();
        Check(log, known.Contains("ch141100001") && !storedIds.Contains("ch141100001") && deletedIds.Contains("ch141100001"),
            "its id is kept as deleted: the channel's feed leaves it out (it's in the ids the feed skips)");
        var raw = store.Run(db =>
        {
            var c = db.Database.GetDbConnection();
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT YoutubeId FROM DeletedVideos";
            var list = new List<string>();
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add(Convert.ToString(r.GetValue(0)) ?? "");
            return list;
        });
        Check(log, raw.Count == 1 && !raw[0].Contains("ch141100001", StringComparison.Ordinal), $"the deleted id is encrypted on disk ({raw.Count} row, {raw.FirstOrDefault()?.Length} characters)");
        // cancelled: nothing happens
        var c2 = Card1411(page, news[1].Id)!;
        task = page.DeleteVideoCommand.ExecuteAsync(c2);
        (await Dialog1411<ConfirmDialogViewModel>())?.CancelCommand.Execute(null);
        await task;
        Check(log, Exists1411(c2.Id) && Card1411(page, c2.Id) != null, "Cancel keeps it");

        // 2. its notes and its playlist place go with it (not asked: deletes aren't confirmed, and there's no file); Undo
        settings.ConfirmDeletes = false;
        var s = Card1411(page, saved.Id)!;
        int toastsBefore = toasts.Toasts.Count;
        await page.DeleteVideoCommand.ExecuteAsync(s);
        bool asked = dialogs.Dialogs.Any(d => !d.IsClosing);
        int notesLeft = store.Run(db => db.VideoNotes.IgnoreQueryFilters().Count(n => n.VideoId == saved.Id));
        int placesLeft = store.Run(db => db.VideoPlaylistItems.IgnoreQueryFilters().Count(i => i.VideoId == saved.Id));
        var undoToast = toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo" && !t.IsClosing);
        Check(log, !asked && !Exists1411(saved.Id) && notesLeft == 0 && placesLeft == 0 && page.Playlists.First(p => p.Id == playlist.Id).Count == 1,
            $"with its notes and its place in the playlist ({notesLeft} notes, {placesLeft} places left; the playlist has {page.Playlists.First(p => p.Id == playlist.Id).Count})");
        Check(log, undoToast != null && undoToast.Message == "Video deleted", $"a toast with Undo ({undoToast?.Message})");
        undoToast?.ActCommand.Execute(null);
        await Until(() => Exists1411(saved.Id) && Card1411(page, saved.Id) != null, 50);
        await Task.Delay(300);
        var back = store.Run(db => db.Videos.IgnoreQueryFilters().FirstOrDefault(v => v.Id == saved.Id));
        int notesBack = store.Run(db => db.VideoNotes.IgnoreQueryFilters().Count(n => n.VideoId == saved.Id));
        int placesBack = store.Run(db => db.VideoPlaylistItems.IgnoreQueryFilters().Count(i => i.VideoId == saved.Id));
        deletedIds = await feed.DeletedIdsAsync();
        Check(log, back is { IsSaved: true, YoutubeId: "sv141100001" } && notesBack == 2 && placesBack == 1 && !deletedIds.Contains("sv141100001")
                   && page.Playlists.First(p => p.Id == playlist.Id).Count == 2,
            $"Undo: back with the same id, its notes ({notesBack}) and its place ({placesBack}); not deleted any more");

        // 3. with a downloaded file: asked even so (a file can't come back), and the file goes
        var f = Card1411(page, withFile.Id)!;
        task = page.DeleteVideoCommand.ExecuteAsync(f);
        ask = await Dialog1411<ConfirmDialogViewModel>();
        Check(log, ask != null && ask.Message.Contains("Its downloaded file (200 KB) is deleted too") && ask.ConfirmText == "Delete video and file",
            $"a video with a file: asked even with confirmations off ({ask?.Message})");
        ask?.ConfirmCommand.Execute(null);
        await task;
        Check(log, !Exists1411(withFile.Id) && !File.Exists(filePath), "the video and its file are gone");
        var fileToast = toasts.Toasts.LastOrDefault(t => t.ActionText == "Undo" && !t.IsClosing);
        Check(log, fileToast?.Message == "Video and its downloaded file deleted", $"the toast says so ({fileToast?.Message})");

        // 4. the one playing: the player closes first (no write to a row that's gone)
        var y = Card1411(page, toPlay.Id)!;
        await page.PlayCommand.ExecuteAsync(y);
        await Task.Delay(800);
        bool wasPlaying = ReferenceEquals(page.Playing, y);
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "videos-player-delete.png"));
        await page.DeleteVideoCommand.ExecuteAsync(null);
        await Task.Delay(400);
        Check(log, wasPlaying && page.Playing == null && !page.IsPlaying && !Exists1411(toPlay.Id), $"the video playing: the player closes and it's deleted (was playing: {wasPlaying})");

        // 4b. a downloaded file playing (a real sample, when there is one): the player lets it go, and it's deleted
        var sample = Environment.GetEnvironmentVariable("SATCHEL_TEST_VIDEO");
        if (sample != null && File.Exists(sample))
        {
            var real = new Video { YoutubeId = "rf141100001", Title = "A made-up name for a sample film", Author = "Someone", IsSaved = true, State = VideoState.Seen };
            var realPath = Path.Combine(Svc<VideoDownloadService>().Folder, VideoDownloadService.FinalName(real.Title, real.YoutubeId, ".mp4"));
            File.Copy(sample, realPath, true);
            real.DownloadFile = Path.GetFileName(realPath);
            real.DownloadBytes = new FileInfo(realPath).Length;
            real.DownloadQuality = "360p";
            real.DownloadedAt = DateTime.Now;
            await store.AddAsync(real);
            await Reload1411(page);
            await Until(() => Card1411(page, real.Id)?.IsDownloaded == true, 40);
            await page.PlayCommand.ExecuteAsync(Card1411(page, real.Id));
            await Task.Delay(3500);
            bool fromFile = page.IsPlayingOffline;
            var t2 = page.DeleteVideoCommand.ExecuteAsync(null);
            (await Dialog1411<ConfirmDialogViewModel>())?.ConfirmCommand.Execute(null);
            await t2;
            Check(log, fromFile && !File.Exists(realPath) && !Exists1411(real.Id) && page.Playing == null,
                $"a downloaded file playing: the player lets it go and both are deleted (played from the file: {fromFile})");
        }
        else log.AppendLine("  (no sample video here: the playing-file check is skipped)");

        // 5. the one in the mini player: the mini player closes
        var mini = Svc<MiniPlayerService>();
        var m = Card1411(page, inMini.Id)!;
        mini.Open(m, 0, autoplay: false);
        await Task.Delay(1500);
        bool opened = mini.IsOpen;
        await page.DeleteVideoCommand.ExecuteAsync(m);
        await Task.Delay(600);
        Check(log, opened && !mini.IsOpen && !Exists1411(inMini.Id), $"the video in the mini player: it closes and it's deleted (was open: {opened})");

        // 6. saving a deleted video again brings it back (and it's not "deleted" any more)
        var ensure = typeof(VideosViewModel).GetMethod("EnsureVideoAsync", Hidden1411)!;
        var again = await (Task<Video?>)ensure.Invoke(page, ["ch141100001", "Made-up upload 1 again", "Someone"])!;
        deletedIds = await feed.DeletedIdsAsync();
        Check(log, again != null && again.Id > 0 && !deletedIds.Contains("ch141100001"), $"saving a deleted video again works, and clears it ({again?.Title})");
        await Task.Delay(300);
        page.SelectSectionCommand.Execute("All");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "videos-after.png"));
    }

    // ===== off the Downloads list =====

    private static async Task Downloads1411Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var store = Svc<DataStore>();
        var downloads = Svc<VideoDownloadService>();
        var settings = Svc<SettingsService>().Current;
        settings.ConfirmDeletes = false;
        // downloaded, missing, failed, queued — and one more downloaded for the reload
        var ready = new Video { YoutubeId = "rd141100001", Title = "A made-up download", Author = "Someone", IsSaved = true, State = VideoState.Seen };
        var readyPath = File1411(ready, 300);
        var missing = new Video { YoutubeId = "ms141100001", Title = "A made-up missing download", Author = "Someone", IsSaved = true, State = VideoState.Seen,
            DownloadFile = "A made-up missing download [ms141100001].mp4", DownloadBytes = 1000, DownloadQuality = "720p", DownloadedAt = DateTime.Now.AddDays(-2) };
        var failed = new Video { YoutubeId = "fl141100001", Title = "A made-up failed download", Author = "Someone", IsSaved = true, State = VideoState.Seen };
        var queued = new Video { YoutubeId = "qd141100001", Title = "A made-up queued download", Author = "Someone", IsSaved = true, State = VideoState.Seen };
        var kept = new Video { YoutubeId = "kp141100001", Title = "A made-up download kept", Author = "Someone", IsSaved = true, State = VideoState.Seen };
        var keptPath = File1411(kept, 100);
        // a failed new try of a video whose earlier file is gone
        var retried = new Video { YoutubeId = "rt141100001", Title = "A made-up retried download", Author = "Someone", IsSaved = true, State = VideoState.Seen,
            DownloadFile = "A made-up retried download [rt141100001].mp4", DownloadBytes = 1000, DownloadQuality = "480p", DownloadedAt = DateTime.Now.AddDays(-1) };
        await store.AddRangeAsync(new[] { ready, missing, failed, queued, kept, retried });

        var page = await PageAsync<VideosViewModel>(vm, "Videos", "Downloads", 900);
        await Reload1411(page);
        page.SelectSectionCommand.Execute("Downloads");
        await Until(() => Card1411(page, ready.Id)?.IsDownloaded == true && Card1411(page, missing.Id)?.IsDownloadMissing == true, 50);
        await Task.Delay(800); // (the check is done with every file before the jobs are made up)
        var failJob =new DownloadJob(Card1411(page, failed.Id)!, "480") { State = DownloadState.Failed, Error = "yt-dlp: a made-up failure" };
        var queueJob = new DownloadJob(Card1411(page, queued.Id)!, "720");
        var retryJob = new DownloadJob(Card1411(page, retried.Id)!, "720") { State = DownloadState.Failed, Error = "yt-dlp: another made-up failure" };
        downloads.Jobs.Add(failJob);
        downloads.Jobs.Add(queueJob);
        downloads.Jobs.Add(retryJob);
        VideoDownloadService.Mirror(failJob, Card1411(page, failed.Id)!);
        VideoDownloadService.Mirror(queueJob, Card1411(page, queued.Id)!);
        VideoDownloadService.Mirror(retryJob, Card1411(page, retried.Id)!);
        page.SelectSectionCommand.Execute("All");
        page.SelectSectionCommand.Execute("Downloads");
        var r = Card1411(page, ready.Id)!;
        var x = Card1411(page, missing.Id)!;
        var fl = Card1411(page, failed.Id)!;
        var q = Card1411(page, queued.Id)!;
        Check(log, new[] { r, x, fl, q }.All(v => page.Visible.Contains(v)), $"all four are on the Downloads list ({page.Visible.Count} there)");
        Check(log, r.CanDeleteFile && !x.CanDeleteFile && !fl.CanDeleteFile && !q.CanDeleteFile, "the menu offers deleting a file only where there is one");
        Check(log, r.RemoveDownloadTip.StartsWith("Delete the downloaded file") && x.RemoveDownloadTip.StartsWith("Forget") && fl.RemoveDownloadTip == "Clear the failed download" && q.RemoveDownloadTip == "Cancel the download"
                   && r.RemoveDownloadGlyph == Core.Glyphs.Delete && q.RemoveDownloadGlyph == Core.Glyphs.Close,
            $"the list's remove button says what it does: {r.RemoveDownloadTip} / {x.RemoveDownloadTip} / {fl.RemoveDownloadTip} / {q.RemoveDownloadTip}");
        foreach (var v in new[] { r, x, fl, q }) v.IsWatchLater = true; // (the bars stay up for the shot)
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "downloads-remove.png"));
        foreach (var v in new[] { r, x, fl, q }) v.IsWatchLater = false;

        // queued: cancelled
        await page.RemoveDownloadCommand.ExecuteAsync(q);
        Check(log, queueJob.Cancel.IsCancellationRequested, "a queued one: the download is cancelled");
        downloads.Jobs.Remove(queueJob);
        q.DownloadState = DownloadState.None;
        // failed: cleared, no question
        await page.RemoveDownloadCommand.ExecuteAsync(fl);
        Check(log, !downloads.Jobs.Contains(failJob) && fl.DownloadState == DownloadState.None && !page.Visible.Contains(fl) && Exists1411(failed.Id),
            "a failed one: cleared from the list (the video stays)");
        // missing: forgotten, no question
        await page.RemoveDownloadCommand.ExecuteAsync(x);
        var xRow = store.Run(db => db.Videos.IgnoreQueryFilters().First(v => v.Id == missing.Id));
        Check(log, xRow.DownloadFile == "" && !page.Visible.Contains(x) && !Svc<DialogService>().Dialogs.Any(d => !d.IsClosing), "a missing one: forgotten, nothing asked (the video stays)");
        // downloaded: asked, then the file goes
        var task = page.RemoveDownloadCommand.ExecuteAsync(r);
        var ask = await Dialog1411<ConfirmDialogViewModel>();
        Check(log, ask != null && ask.Title == "Delete the downloaded copy?" && ask.Message.Contains("(300 KB)") && ask.Message.Contains("stays in your videos"), $"a downloaded one: asked first ({ask?.Message})");
        ask?.ConfirmCommand.Execute(null);
        await task;
        var rRow = store.Run(db => db.Videos.IgnoreQueryFilters().First(v => v.Id == ready.Id));
        Check(log, !File.Exists(readyPath) && rRow.DownloadFile == "" && !page.Visible.Contains(r) && Exists1411(ready.Id), "its file is deleted, the video stays");

        // "Clear finished and failed": a failed new try whose earlier file is gone shows Missing (it used to say ready)
        await page.ClearFinishedDownloadsCommand.ExecuteAsync(null);
        var rt = Card1411(page, retried.Id)!;
        Check(log, !downloads.Jobs.Contains(retryJob) && rt.IsDownloadMissing, $"clearing failed downloads checks what's left ({rt.DownloadState})");

        // a reload keeps what the check found until the next check
        var k = Card1411(page, kept.Id)!;
        await Until(() => k.IsDownloaded, 30);
        await Reload1411(page);
        var k2 = Card1411(page, kept.Id)!;
        Check(log, !ReferenceEquals(k, k2) && k2.IsDownloaded, $"a reload makes new rows that keep their download state ({k2.DownloadState})");
        // asked to check while a check runs: it goes round again (the rows it's checking may be old by then)
        await Task.Delay(1000); // (the reload's own check is done)
        var checking =typeof(VideosViewModel).GetField("_checkingDownloads", Hidden1411)!;
        var againField = typeof(VideosViewModel).GetField("_checkAgain", Hidden1411)!;
        checking.SetValue(page, true);
        await (Task)typeof(VideosViewModel).GetMethod("CheckDownloadsAsync", Hidden1411)!.Invoke(page, null)!;
        bool goesAgain = againField.GetValue(page) is true;
        checking.SetValue(page, false);
        againField.SetValue(page, false);
        Check(log, goesAgain, "a check asked for while one runs goes round once more");
        Check(log, File.Exists(keptPath), "the other download is untouched");
        await Task.Delay(300);
        Capture(window, Path.Combine(dir, "downloads-after.png"));
    }

    /// <summary>What the player has decoded (its test hook), as JSON — from a player in any window.</summary>
    private static async Task<System.Text.Json.JsonElement?> Decoded1411(Controls.YouTubePlayer? player)
    {
        var r = player == null ? null : await player.EvalAsync("decoded()");
        if (r == null || r == "null") return null;
        var inner = System.Text.Json.JsonSerializer.Deserialize<string>(r);
        return inner == null ? null : System.Text.Json.JsonDocument.Parse(inner).RootElement.Clone();
    }

    private static async Task StreamsOnline1411Async(MainWindow window, MainWindowViewModel vm, string dir, StringBuilder log)
    {
        var page = await PageAsync<VideosViewModel>(vm, "Videos", null, 1200);
        if (Svc<VideoDownloadService>().Tools.YtDlp == null) { Check(log, false, "yt-dlp isn't next to the test build (Tools\\)"); return; }
        var save = typeof(VideosViewModel).GetMethod("SaveOtherAsync", Hidden1411)!;
        var streams = (System.Collections.IDictionary)typeof(VideosViewModel).GetField("_streams", Hidden1411)!.GetValue(page)!;
        Controls.YouTubePlayer? Shown() => FindVisuals<Controls.YouTubePlayer>(window).FirstOrDefault(p => p.IsVisible);

        // 1. Dailymotion: HLS only, read when it's saved, played at once
        var dm = await (Task<Video?>)save.Invoke(page, ["https://www.dailymotion.com/video/x5kesuj"])!;
        Check(log, dm is { IsExternal: true, Site: "Dailymotion" } && streams.Contains(dm.Id), $"a Dailymotion video saved; how to play it was kept from the same answer ({dm?.Title})");
        if (dm == null) return;
        await page.PlayCommand.ExecuteAsync(dm);
        System.Text.Json.JsonElement? st = null;
        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(500);
            st = await Decoded1411(Shown());
            if (st is { } s0 && s0.GetProperty("t").GetDouble() > 2 && s0.GetProperty("vb").GetInt64() > 0) break;
        }
        log.AppendLine("  player: " + st);
        Check(log, st is { } a && a.GetProperty("stream").GetBoolean() && a.GetProperty("t").GetDouble() > 2 && a.GetProperty("vb").GetInt64() > 0 && a.GetProperty("a").GetInt64() > 0
                   && a.GetProperty("w").GetInt32() > 0 && a.GetProperty("err").GetInt32() == 0 && a.GetProperty("ref").GetString() == "no-referrer",
            "it plays from the site without downloading (HLS: picture and sound decoded, time moving, no Referer sent)");
        Check(log, page.IsStreaming && page.StreamText.StartsWith("From Dailymotion", StringComparison.Ordinal) && page.OpenOnSiteText == "Dailymotion" && !dm.HasDownload,
            $"the player says where it comes from ({page.StreamText}); nothing was downloaded");
        await Task.Delay(500);
        Capture(window, Path.Combine(dir, "stream-dailymotion.png"));
        await CaptureWeb(window, Path.Combine(dir, "stream-dailymotion.web.png"), w => w.Parent is Controls.YouTubePlayer && w.IsVisible);
        // seeking in it
        Shown()?.Seek(120);
        await Task.Delay(3000);
        var sk = await Decoded1411(Shown());
        Check(log, sk is { } b && b.GetProperty("t").GetDouble() is > 119 and < 135, $"seeking works (t = {sk?.GetProperty("t").GetDouble():0.0})");
        // the mini player takes it over at the same moment
        await page.PopOutCommand.ExecuteAsync(null);
        await Task.Delay(1000);
        var mini = Application.Current.Windows.OfType<Views.MiniPlayerWindow>().FirstOrDefault();
        System.Text.Json.JsonElement? ms = null;
        for (int i = 0; i < 30 && mini != null; i++)
        {
            await Task.Delay(500);
            ms = await Decoded1411(mini.Player);
            if (ms is { } m0 && m0.GetProperty("t").GetDouble() > 121 && m0.GetProperty("vb").GetInt64() > 0) break;
        }
        Check(log, ms is { } c && c.GetProperty("stream").GetBoolean() && c.GetProperty("t").GetDouble() > 115 && c.GetProperty("vb").GetInt64() > 0,
            $"the mini player carries on from the site at the same moment (t = {ms?.GetProperty("t").GetDouble():0.0})");
        await Svc<MiniPlayerService>().CloseAsync();
        await Task.Delay(500);

        // 2. the Internet Archive: plain files (an MP4 among them), read again when played (the address isn't kept)
        var ia = await (Task<Video?>)save.Invoke(page, ["https://archive.org/details/XD300-23_68HighlightsAResearchCntAugHumanIntellect"])!;
        if (ia == null) { Check(log, false, "the Internet Archive video couldn't be saved"); return; }
        streams.Remove(ia.Id);
        var playing = page.PlayCommand.ExecuteAsync(ia);
        await Task.Delay(1500);
        Capture(window, Path.Combine(dir, "stream-getting.png"));
        await playing;
        System.Text.Json.JsonElement? it = null;
        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(500);
            it = await Decoded1411(Shown());
            if (it is { } s1 && s1.GetProperty("t").GetDouble() > 2 && s1.GetProperty("vb").GetInt64() > 0) break;
        }
        log.AppendLine("  player: " + it);
        Check(log, it is { } e && e.GetProperty("stream").GetBoolean() && e.GetProperty("t").GetDouble() > 2 && e.GetProperty("vb").GetInt64() > 0 && e.GetProperty("w").GetInt32() > 0,
            $"an Internet Archive film plays from its MP4 (looked up when played: {page.StreamText})");
        await Task.Delay(400);
        Capture(window, Path.Combine(dir, "stream-archive.png"));
        await page.ClosePlayerCommand.ExecuteAsync(null);
    }

    // ===== online: a real public playlist brought in, checked again, a video deleted =====

    private static async Task V1411OnlineAsync(MainWindow window, MainWindowViewModel vm, string dir)
    {
        _fails = 0;
        var log = new StringBuilder();
        Directory.CreateDirectory(dir);
        var settings = Svc<SettingsService>();
        settings.Current.OnlineFeatures = true;
        settings.Current.HiddenTabs = "";
        settings.Current.ConfirmDeletes = false;
        await Task.Delay(500);
        var store = Svc<DataStore>();
        var feed = Svc<VideoFeedService>();
        log.AppendLine("== Other sites' videos, played from the site ==");
        try { await StreamsOnline1411Async(window, vm, dir, log); }
        catch (Exception ex) { Check(log, false, "other sites threw: " + ex); }
        File.WriteAllText(Path.Combine(dir, "v1411-online.txt"), log.ToString());
        log.AppendLine("== A playlist checked again ==");
        try
        {
            var page = await PageAsync<VideosViewModel>(vm, "Videos", null, 1200);
            // (the videos saved above are there already: counts are taken from here on)
            int already = store.Run(db => db.Videos.IgnoreQueryFilters().Count());
            int Rows() => store.Run(db => db.Videos.IgnoreQueryFilters().Count()) - already;
            List<string> Ids() => store.Run(db => db.Videos.IgnoreQueryFilters().Select(v => v.YoutubeId).ToList());
            int Places(int pid) => store.Run(db => db.VideoPlaylistItems.IgnoreQueryFilters().Count(i => i.PlaylistId == pid));
            var playlist = await page.ImportPlaylistAsync("https://www.youtube.com/playlist?list=PL8dPuuaLjXtPAJr1ysd5yGIyiSFuh0mIL", null);
            int rows1 = Rows(), places1 = playlist == null ? 0 : Places(playlist.Id);
            Check(log, playlist != null && rows1 > 5 && places1 == rows1, $"brought in: {rows1} videos, {places1} places");
            if (playlist == null) return;
            await page.ImportPlaylistAsync(playlist.SourceUrl, playlist);
            int rows2 = Rows(), places2 = Places(playlist.Id);
            var ids = Ids();
            Check(log, rows2 == rows1 && places2 == places1 && ids.Distinct().Count() == ids.Count, $"checked again: no video twice ({rows2} videos, {places2} places; 1.4.9 made them all again)");
            // a video deleted stays out when the playlist is checked again
            await Until(() => Every1411(page).Count >= rows1, 50);
            var pid = playlist.Id;
            var inList = store.Run(db => db.VideoPlaylistItems.IgnoreQueryFilters().Where(i => i.PlaylistId == pid).Select(i => i.VideoId).ToList()).ToHashSet();
            var victim = Every1411(page).First(v => inList.Contains(v.Id));
            await page.DeleteVideoCommand.ExecuteAsync(victim);
            int rows3 = Rows();
            await page.ImportPlaylistAsync(playlist.SourceUrl, playlist);
            int rows4 = Rows(), places4 = Places(playlist.Id);
            var deleted = await feed.DeletedIdsAsync();
            Check(log, rows3 == rows1 - 1 && rows4 == rows3 && places4 == places1 - 1 && deleted.Contains(victim.YoutubeId) && !Ids().Contains(victim.YoutubeId),
                $"a deleted video stays deleted when the playlist is checked again ({rows3} → {rows4} videos, {places4} places)");
            await Task.Delay(1500);
            Capture(window, Path.Combine(dir, "videos-playlist-online.png"));
        }
        catch (Exception ex) { Check(log, false, "the playlist threw: " + ex); }
        log.AppendLine(_fails == 0 ? "ALL PASSED" : $"{_fails} FAILED");
        File.WriteAllText(Path.Combine(dir, "v1411-online.txt"), log.ToString());
    }
}
#endif
