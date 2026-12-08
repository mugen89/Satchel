using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.EntityFrameworkCore;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Services.Downloads;

namespace Satchel.Services;

/// <summary>Where a video's downloaded copy stands.</summary>
public enum DownloadState { None = 0, Queued, Downloading, Merging, Ready, Missing, Failed }

/// <summary>A download in the queue (or just finished / failed).</summary>
public sealed partial class DownloadJob : ObservableObject
{
    public DownloadJob(Video video, string quality)
    {
        VideoId = video.Id;
        YoutubeId = video.YoutubeId;
        Title = string.IsNullOrWhiteSpace(video.Title) ? video.YoutubeId : video.Title;
        Quality = quality;
        Url = video.Url;
        External = video.IsExternal;
    }

    public int VideoId { get; }
    /// <summary>YouTube's id, or Satchel's own for another site's video (it names the file: "Title [id].mp4").</summary>
    public string YoutubeId { get; }
    /// <summary>The page to read the video from.</summary>
    public string Url { get; }
    /// <summary>From another site (1.4.9): yt-dlp picks the formats.</summary>
    public bool External { get; }
    public string Title { get; }
    /// <summary>"1080", "720", "480", "360" or "audio".</summary>
    public string Quality { get; }
    public string QualityText => VideoDownloadService.QualityName(Quality);
    public CancellationTokenSource Cancel { get; } = new();

    [ObservableProperty] private DownloadState _state = DownloadState.Queued;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _status = "Waiting…";
    [ObservableProperty] private string _error = "";

    public bool IsActive => State is DownloadState.Queued or DownloadState.Downloading or DownloadState.Merging;
    partial void OnStateChanged(DownloadState value) => OnPropertyChanged(nameof(IsActive));
}

/// <summary>
/// Downloads videos for watching offline. The files are ordinary, unencrypted MP4 / M4A files in a downloads folder next to
/// the app (or a folder you pick), named "Title [videoId].mp4" so a file can always be matched to its video again. Because
/// the folder is often moved, copied without the videos or left on another drive, every use checks the file first: a file
/// that moved inside the folder is found again by its id; one that's gone is reported as missing (play online, download
/// again, or point to it).
/// </summary>
public sealed class VideoDownloadService
{
    public const string PartialFolderName = ".partial";

    private readonly DataStore _store;
    private readonly SettingsService _settings;
    private readonly ToastService _toasts;
    private readonly WebService _web;
    private readonly SemaphoreSlim _worker = new(1, 1);

    public VideoDownloadService(DataStore store, SettingsService settings, ToastService toasts, WebService web)
    {
        _store = store;
        _settings = settings;
        _toasts = toasts;
        _web = web;
        Tools = new DownloadTools();
    }

    public DownloadTools Tools { get; }
    public ObservableCollection<DownloadJob> Jobs { get; } = [];

    /// <summary>A job moved on (state, progress): the Videos page mirrors it on its card.</summary>
    public event Action<DownloadJob>? JobChanged;
    /// <summary>A video's download finished, failed or was removed (its row changed): the page reloads the download fields.</summary>
    public event Action<int>? VideoChanged;

    public static IReadOnlyList<(string Value, string Label)> Qualities { get; } =
        [("1080", "Best, up to 1080p"), ("720", "720p"), ("480", "480p"), ("360", "360p (smallest video)"), ("audio", "Sound only (M4A)")];

    public static string QualityName(string q) => q switch { "audio" => "Sound only", "1080" => "1080p", _ => q + "p" };

    // ===== the folder =====

    /// <summary>The downloads folder: your choice in settings, or "Downloads" next to the app.</summary>
    public string Folder
    {
        get
        {
            var custom = _settings.Current.VideoDownloadFolder?.Trim() ?? "";
            if (custom.Length == 0) return Path.Combine(AppPaths.AppDirectory, "Downloads");
            try { return Path.IsPathRooted(custom) ? custom : Path.GetFullPath(Path.Combine(AppPaths.AppDirectory, custom)); }
            catch { return Path.Combine(AppPaths.AppDirectory, "Downloads"); }
        }
    }

    /// <summary>Stores a folder relative to the app when it's inside the app's folder, so moving the whole folder keeps working.</summary>
    public void SetFolder(string path)
    {
        var full = Path.GetFullPath(path);
        var app = Path.GetFullPath(AppPaths.AppDirectory).TrimEnd('\\') + "\\";
        _settings.Current.VideoDownloadFolder = full.StartsWith(app, StringComparison.OrdinalIgnoreCase) ? Path.GetRelativePath(AppPaths.AppDirectory, full) : full;
    }

    public bool FolderExists
    {
        get
        {
            try { return Directory.Exists(Folder); }
            catch { return false; }
        }
    }

    /// <summary>Why the folder can't be used right now, or null when it's fine (creating it if it simply doesn't exist yet).</summary>
    public string? FolderProblem(bool create)
    {
        try
        {
            var folder = Folder;
            var root = Path.GetPathRoot(folder);
            if (!string.IsNullOrEmpty(root) && !Directory.Exists(root)) return $"The drive of the downloads folder ({root.TrimEnd('\\')}) isn't connected.";
            if (!Directory.Exists(folder))
            {
                if (!create) return "The downloads folder doesn't exist yet.";
                Directory.CreateDirectory(folder);
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return "The downloads folder can't be used: " + ex.Message;
        }
    }

    public string FreeSpaceText
    {
        get
        {
            try
            {
                var root = Path.GetPathRoot(Folder);
                if (string.IsNullOrEmpty(root)) return "";
                var d = new DriveInfo(root);
                return d.IsReady ? $"{Format.Bytes(d.AvailableFreeSpace)} free" : "";
            }
            catch { return ""; }
        }
    }

    // ===== finding files =====

    /// <summary>The full path a video's download is recorded at ("" when there's none).</summary>
    public string RecordedPath(Video v)
    {
        if (string.IsNullOrWhiteSpace(v.DownloadFile)) return "";
        try { return Path.IsPathRooted(v.DownloadFile) ? v.DownloadFile : Path.Combine(Folder, v.DownloadFile); }
        catch { return ""; }
    }

    /// <summary>
    /// Checks a video's downloaded file: Ready (with its path) when it's there; when it was moved or renamed inside the
    /// downloads folder it's found again by its id (the record is updated); Missing otherwise. Never throws.
    /// </summary>
    public async Task<(DownloadState State, string? Path)> CheckAsync(Video v)
    {
        if (!v.HasDownload) return (DownloadState.None, null);
        var recorded = RecordedPath(v);
        var (found, relinked) = await Task.Run(() =>
        {
            try
            {
                if (recorded.Length > 0 && File.Exists(recorded)) return (recorded, false);
            }
            catch { /* an unreadable path counts as missing */ }
            var again = FindById(Folder, v.YoutubeId);
            return (again, again != null);
        });
        if (found == null) return (DownloadState.Missing, null);
        if (relinked)
        {
            v.DownloadFile = StoredName(found);
            await SaveDownloadFieldsAsync(v);
        }
        return (DownloadState.Ready, found);
    }

    /// <summary>Checks many videos at once (in the background): sets each one's <see cref="Video.DownloadState"/>.</summary>
    public async Task<int> CheckAllAsync(IReadOnlyCollection<Video> videos)
    {
        int missing = 0;
        foreach (var v in videos.Where(v => v.HasDownload))
        {
            if (Jobs.FirstOrDefault(j => j.VideoId == v.Id && j.IsActive) is { } job)
            {
                Mirror(job, v);
                continue;
            }
            var (state, _) = await CheckAsync(v);
            v.DownloadState = state;
            v.DownloadStatus = state == DownloadState.Missing ? "The file isn't in the downloads folder any more" : "";
            if (state == DownloadState.Missing) missing++;
        }
        return missing;
    }

    /// <summary>A file named "… [id].ext" anywhere in the folder (three levels deep), skipping unfinished parts.</summary>
    public static string? FindById(string folder, string youtubeId, int depth = 3)
    {
        if (string.IsNullOrWhiteSpace(youtubeId)) return null;
        try
        {
            if (!Directory.Exists(folder)) return null;
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = depth > 0, MaxRecursionDepth = depth, IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.System | FileAttributes.Hidden, MatchType = MatchType.Simple
            };
            return Directory.EnumerateFiles(folder, $"*[{youtubeId}]*", options)
                .Where(f => IsMediaFile(f) && !f.Contains(Path.DirectorySeparatorChar + PartialFolderName + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => { try { return new FileInfo(f).Length; } catch { return 0; } })
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static bool IsMediaFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".mp4" or ".m4a" or ".webm" or ".mkv" or ".mp3" or ".opus" or ".mov";
    }

    /// <summary>The way a path is stored: relative to the downloads folder when it's inside it.</summary>
    public string StoredName(string fullPath)
    {
        try
        {
            var folder = Path.GetFullPath(Folder).TrimEnd('\\') + "\\";
            var full = Path.GetFullPath(fullPath);
            return full.StartsWith(folder, StringComparison.OrdinalIgnoreCase) ? full[folder.Length..] : full;
        }
        catch { return fullPath; }
    }

    /// <summary>Point a video at a file you picked (it was moved out of the downloads folder, or renamed).</summary>
    public async Task RelinkAsync(Video v, string path)
    {
        v.DownloadFile = StoredName(path);
        try { v.DownloadBytes = new FileInfo(path).Length; } catch { }
        v.DownloadedAt ??= DateTime.Now;
        if (v.DownloadQuality.Length == 0) v.DownloadQuality = Path.GetExtension(path).Equals(".m4a", StringComparison.OrdinalIgnoreCase) ? "Sound only" : "Video";
        v.DownloadState = DownloadState.Ready;
        v.DownloadStatus = "";
        await SaveDownloadFieldsAsync(v);
    }

    /// <summary>Looks through a folder (and its subfolders) for the missing downloads of these videos. Returns how many were found.</summary>
    public async Task<int> FindInFolderAsync(IReadOnlyCollection<Video> missing, string folder)
    {
        int found = 0;
        foreach (var v in missing)
        {
            var path = await Task.Run(() => FindById(folder, v.YoutubeId, depth: 6));
            if (path == null) continue;
            await RelinkAsync(v, path);
            found++;
        }
        return found;
    }

    /// <summary>Deletes a video's downloaded file (if it's still there) and forgets it.</summary>
    public async Task<bool> DeleteAsync(Video v)
    {
        if (!await DeleteFileAsync(v)) return false;
        await ForgetAsync(v);
        return true;
    }

    /// <summary>
    /// Deletes only the file (the record stays): false, with a warning, when Windows won't let it go. A file that's already
    /// gone counts as deleted.
    /// </summary>
    public async Task<bool> DeleteFileAsync(Video v)
    {
        var path = RecordedPath(v);
        try
        {
            // Only the recorded file: a copy kept somewhere else on purpose is left alone (a moved one was relinked by the check).
            if (path.Length > 0 && File.Exists(path)) await Task.Run(() => File.Delete(path));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _toasts.Warning("The file is in use or read-only — close it in other apps and try again");
            return false;
        }
    }

    // ----- files set aside (1.5.15) -----
    // With "Ask before deleting" off a file isn't deleted straight away: it waits a few seconds under another name in its own
    // folder, so Undo brings it back too. It goes for good when the message has gone, when Satchel closes, or (after a crash)
    // the next time the downloads are looked at.

    private const string AsidePrefix = "satchel-deleted-";
    private readonly Dictionary<string, string> _aside = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How long a file waits (tests shorten it).</summary>
    internal static TimeSpan AsideTime { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Sets a video's file aside: where it is now, "" when there's no file, null (with a warning) when Windows won't let it go.</summary>
    public async Task<string?> SetAsideAsync(Video v)
    {
        var path = RecordedPath(v);
        try
        {
            if (path.Length == 0 || !File.Exists(path)) return "";
            var aside = Path.Combine(Path.GetDirectoryName(path)!, AsidePrefix + Guid.NewGuid().ToString("N") + ".tmp");
            await Task.Run(() => File.Move(path, aside));
            lock (_aside) _aside[aside] = path;
            _ = PurgeLaterAsync(aside);
            return aside;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _toasts.Warning("The file is in use or read-only — close it in other apps and try again");
            return null;
        }
    }

    /// <summary>Undo: the file is where it was again. False when it's gone for good already.</summary>
    public bool PutBack(string aside)
    {
        string? path;
        lock (_aside)
            if (!_aside.Remove(aside, out path)) return false;
        try
        {
            if (!File.Exists(aside) || File.Exists(path)) return false;
            File.Move(aside, path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private async Task PurgeLaterAsync(string aside)
    {
        await Task.Delay(AsideTime).ConfigureAwait(false);
        lock (_aside)
            if (!_aside.Remove(aside)) return;
        try { File.Delete(aside); }
        catch { /* in use: it goes the next time the downloads are looked at */ }
    }

    /// <summary>Satchel is closing: files still set aside go now.</summary>
    public void PurgeAside()
    {
        List<string> files;
        lock (_aside)
        {
            files = [.. _aside.Keys];
            _aside.Clear();
        }
        foreach (var f in files)
        {
            try { File.Delete(f); }
            catch { /* next time */ }
        }
    }

    /// <summary>Files left set aside by a Satchel that didn't close properly.</summary>
    public Task CleanAsideAsync() => Task.Run(() =>
    {
        try
        {
            if (!Directory.Exists(Folder)) return;
            foreach (var f in Directory.EnumerateFiles(Folder, AsidePrefix + "*.tmp"))
            {
                lock (_aside)
                    if (_aside.ContainsKey(f)) continue;
                if (DateTime.UtcNow - File.GetLastAccessTimeUtc(f) < TimeSpan.FromMinutes(1) && DateTime.UtcNow - File.GetCreationTimeUtc(f) < TimeSpan.FromMinutes(1)) continue;
                File.Delete(f);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // another time
        }
    });

    /// <summary>Takes a finished or failed download of this video off the list (a running one is cancelled instead).</summary>
    public void ClearJob(int videoId)
    {
        foreach (var j in Jobs.Where(j => j.VideoId == videoId && !j.IsActive).ToList()) Jobs.Remove(j);
    }

    /// <summary>Forgets a download without touching any file (a missing one, for instance).</summary>
    public async Task ForgetAsync(Video v)
    {
        v.DownloadFile = "";
        v.DownloadBytes = 0;
        v.DownloadedAt = null;
        v.DownloadQuality = "";
        v.DownloadState = DownloadState.None;
        v.DownloadStatus = "";
        v.DownloadProgress = 0;
        await SaveDownloadFieldsAsync(v);
    }

    public void ShowInFolder(Video v)
    {
        var path = RecordedPath(v);
        try
        {
            if (path.Length > 0 && File.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            else OpenFolder();
        }
        catch (Exception ex) { App.Log("Show download", ex); }
    }

    public void OpenFolder()
    {
        if (FolderProblem(create: true) is { } problem) { _toasts.Warning(problem); return; }
        Behaviors.UiCommands.OpenFolder(Folder);
    }

    public Task SaveDownloadFieldsAsync(Video v)
    {
        int id = v.Id;
        string file = v.DownloadFile, quality = v.DownloadQuality;
        long bytes = v.DownloadBytes;
        var at = v.DownloadedAt;
        if (id == 0) return Task.CompletedTask;
        return _store.RunAsync(db => db.Videos.IgnoreQueryFilters().Where(x => x.Id == id).ExecuteUpdate(s => s
            .SetProperty(x => x.DownloadFile, file)
            .SetProperty(x => x.DownloadBytes, bytes)
            .SetProperty(x => x.DownloadedAt, at)
            .SetProperty(x => x.DownloadQuality, quality)));
    }

    // ===== downloading =====

    public DownloadJob? JobFor(int videoId) => Jobs.LastOrDefault(j => j.VideoId == videoId);

    /// <summary>Copies a job's state onto a video card.</summary>
    public static void Mirror(DownloadJob job, Video v)
    {
        v.DownloadState = job.State;
        v.DownloadProgress = job.Progress;
        v.DownloadStatus = job.State == DownloadState.Failed ? job.Error : job.Status;
    }

    /// <summary>Puts a video in the queue (one download runs at a time). Null when it's already queued.</summary>
    public DownloadJob? Enqueue(Video video, string quality)
    {
        if (video.Id == 0 || Jobs.Any(j => j.VideoId == video.Id && j.IsActive)) return null;
        foreach (var old in Jobs.Where(j => j.VideoId == video.Id && !j.IsActive).ToList()) Jobs.Remove(old);
        var job = new DownloadJob(video, quality);
        Jobs.Add(job);
        Raise(job);
        _ = RunAsync(job);
        return job;
    }

    public void CancelJob(int videoId)
    {
        if (Jobs.FirstOrDefault(j => j.VideoId == videoId && j.IsActive) is not { } job) return;
        job.Cancel.Cancel();
    }

    /// <summary>Removes finished and failed jobs from the list.</summary>
    public void ClearFinished()
    {
        foreach (var j in Jobs.Where(j => !j.IsActive).ToList()) Jobs.Remove(j);
    }

    private void Raise(DownloadJob job) => JobChanged?.Invoke(job);

    private void Report(DownloadJob job, DownloadState state, double progress, string status)
    {
        void Apply()
        {
            job.State = state;
            job.Progress = Math.Clamp(progress, 0, 1);
            job.Status = status;
            Raise(job);
        }
        var d = System.Windows.Application.Current?.Dispatcher;
        if (d == null || d.CheckAccess()) Apply();
        else d.BeginInvoke(Apply);
    }

    private async Task RunAsync(DownloadJob job)
    {
        try
        {
            await _worker.WaitAsync(job.Cancel.Token);
        }
        catch (OperationCanceledException)
        {
            Finish(job, DownloadState.None, "Cancelled");
            return;
        }
        string partial = "";
        try
        {
            if (!_web.IsAvailable) throw new DownloadException("Satchel is offline. Turn on online features (Settings → Sidebar & online) and check the connection.");
            if (FolderProblem(create: true) is { } problem) throw new DownloadException(problem);
            if (Tools.YtDlp is not { } ytdlp || Tools.Js is not { } js) throw new DownloadException("The download tools aren't set up yet (Videos → Downloads → Set up).");
            partial = Path.Combine(Folder, PartialFolderName, job.YoutubeId);
            // Always from a clean folder: left-over pieces of an earlier try make yt-dlp ask for bytes past the end (HTTP 416).
            TryDelete(partial);
            Directory.CreateDirectory(partial);
            try { File.SetAttributes(Path.Combine(Folder, PartialFolderName), FileAttributes.Directory | FileAttributes.Hidden); } catch { }

            // 1. What formats there are (title, sizes, codecs) — one look at the video page.
            Report(job, DownloadState.Downloading, 0, "Looking at the video…");
            var infoPath = Path.Combine(partial, "info.json");
            var common = CommonArgs(js);
            // 2.0.0 (46): another site you allowed your browser's sign-in for is read with it
            var browser = job.External ? _settings.Current.SiteSignIns.GetValueOrDefault(SiteSignIns.SiteOf(job.Url)) : null;
            if (browser is { Length: > 0 }) common.AddRange(["--cookies-from-browser", browser]);
            var (code, output, error) = await DownloadTools.RunAsync(ytdlp, [.. common, "-J", "--", job.External ? job.Url : YouTube.WatchUrl(job.YoutubeId)], TimeSpan.FromMinutes(3), job.Cancel.Token);
            if (code != 0 || output.Trim().Length == 0) throw new DownloadException(job.External ? OtherSites.DownloadFailure(error, browser) : ErrorText(error));
            await File.WriteAllTextAsync(infoPath, output, job.Cancel.Token);
            var info = ParseInfo(output);
            var ffmpeg = Tools.Ffmpeg;
            var plan = job.External ? PlanOther(info.Formats, job.Quality, ffmpeg != null) : Plan(info.Formats, job.Quality, ffmpeg != null);
            if (plan == null)
                throw new DownloadException(job.External
                    ? "This site sends the video in pieces (a stream), and Satchel needs FFmpeg to put them together: Downloads → Set up → FFmpeg."
                    : "YouTube doesn't offer this video in a format Satchel can save" + (ffmpeg == null ? " without FFmpeg (Downloads → Set up → FFmpeg)." : "."));

            // 2. Download the streams into the video's own unfinished-parts folder.
            var args = new List<string>(common)
            {
                "--load-info-json", infoPath, "--newline", "--progress", "--no-mtime",
                "--progress-template", "download:SATCHEL|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.speed)s|%(progress.eta)s|%(info.format_id)s",
                "-o", Path.Combine(partial, "%(id)s.f%(format_id)s.%(ext)s"),
            };
            if (plan.Selector != null)
            {
                // another site: yt-dlp picks by the selector (FFmpeg joins streams when it's there)
                args.AddRange(["-f", plan.Selector]);
                if (ffmpeg != null) args.AddRange(["--merge-output-format", "mp4", "--ffmpeg-location", Path.GetDirectoryName(ffmpeg)!]);
                args[args.IndexOf("-o") + 1] = Path.Combine(partial, "%(id)s.merged.%(ext)s");
            }
            else if (plan.Merge && ffmpeg != null)
            {
                args.AddRange(["-f", plan.Video + "+" + plan.Audio, "--merge-output-format", plan.Container, "--ffmpeg-location", Path.GetDirectoryName(ffmpeg)!]);
                args[args.IndexOf("-o") + 1] = Path.Combine(partial, "%(id)s.merged.%(ext)s");
            }
            else args.AddRange(["-f", plan.FormatList]);
            await DownloadAsync(ytdlp, args, job, plan);

            // 3. Join video and sound (unless FFmpeg already did), then move the file into place.
            job.Cancel.Token.ThrowIfCancellationRequested();
            var files = Directory.GetFiles(partial).Where(f => IsMediaFile(f) && !f.EndsWith(".part", StringComparison.OrdinalIgnoreCase)).ToList();
            string ext = plan.AudioOnly ? ".m4a" : plan.Container == "mkv" ? ".mkv" : ".mp4";
            var final = Path.Combine(Folder, FinalName(info.Title.Length > 0 ? info.Title : job.Title, job.YoutubeId, ext));
            if (plan.Selector == null && (plan.Merge && ffmpeg == null || plan.AudioOnly))
            {
                Report(job, DownloadState.Merging, 0.97, plan.AudioOnly ? "Finishing…" : "Joining video and sound…");
                var inputs = plan.AudioOnly ? files.Where(f => f.Contains(".f" + plan.Audio + ".", StringComparison.Ordinal)).Take(1).ToList()
                    : files.Where(f => f.Contains(".f" + plan.Video + ".", StringComparison.Ordinal) || f.Contains(".f" + plan.Audio + ".", StringComparison.Ordinal)).ToList();
                if (inputs.Count == 0) inputs = files;
                await Task.Run(() => Mp4Merge.Merge(inputs, final, null, job.Cancel.Token), job.Cancel.Token);
            }
            else
            {
                var produced = files.OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault() ?? throw new DownloadException("yt-dlp finished but no file came out.");
                ext = Path.GetExtension(produced);
                final = Path.Combine(Folder, FinalName(info.Title.Length > 0 ? info.Title : job.Title, job.YoutubeId, ext));
                await Task.Run(() => File.Move(produced, final, overwrite: true));
            }
            long bytes = new FileInfo(final).Length;
            await RecordAsync(job.VideoId, StoredName(final), bytes, plan.Label);
            TryDelete(partial);
            Finish(job, DownloadState.Ready, $"{plan.Label} · {Format.Bytes(bytes)}");
            _toasts.Show($"Downloaded: {job.Title}", ToastKind.Success, durationMs: 3000);
        }
        catch (OperationCanceledException)
        {
            TryDelete(partial);
            Finish(job, DownloadState.None, "Cancelled");
        }
        catch (Exception ex)
        {
            var message = ex switch
            {
                DownloadException d => d.Message,
                Mp4Merge.MergeException m => m.Message,
                IOException io => "Couldn't write the file: " + io.Message,
                UnauthorizedAccessException => "Satchel isn't allowed to write to the downloads folder.",
                _ => "The download failed: " + ex.Message
            };
            if (ex is not DownloadException) App.Log("Video download", ex);
            Finish(job, DownloadState.Failed, message);
        }
        finally
        {
            _worker.Release();
        }
    }

    private void Finish(DownloadJob job, DownloadState state, string status)
    {
        void Apply()
        {
            job.State = state;
            job.Progress = state == DownloadState.Ready ? 1 : job.Progress;
            if (state == DownloadState.Failed) job.Error = status;
            job.Status = status;
            Raise(job);
            VideoChanged?.Invoke(job.VideoId);
            if (state == DownloadState.None) Jobs.Remove(job);
        }
        var d = System.Windows.Application.Current?.Dispatcher;
        if (d == null || d.CheckAccess()) Apply();
        else d.BeginInvoke(Apply);
    }

    private Task RecordAsync(int videoId, string file, long bytes, string quality)
    {
        var now = DateTime.Now;
        return _store.RunAsync(db => db.Videos.IgnoreQueryFilters().Where(x => x.Id == videoId).ExecuteUpdate(s => s
            .SetProperty(x => x.DownloadFile, file)
            .SetProperty(x => x.DownloadBytes, bytes)
            .SetProperty(x => x.DownloadedAt, (DateTime?)now)
            .SetProperty(x => x.DownloadQuality, quality)));
    }

    private static List<string> CommonArgs(JsRuntime js)
    {
        var list = new List<string> { "--no-playlist", "--no-colors", "--encoding", "utf-8", "--windows-filenames", "--no-cache-dir" };
        // Deno is yt-dlp's default; anything else has to be named (with its path, since it may not be on PATH).
        list.AddRange(["--js-runtimes", $"{js.Name}:{js.Path}"]);
        return list;
    }

    private async Task DownloadAsync(string ytdlp, List<string> args, DownloadJob job, DownloadPlan plan)
    {
        // The address comes from the saved info (--load-info-json); giving it again only earns a warning.
        var psi = new ProcessStartInfo(ytdlp)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(ytdlp)!
        };
        psi.Environment["PYTHONIOENCODING"] = "utf-8";
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var errors = new List<string>();
        var done = new Dictionary<string, long>(); // format id → bytes once finished
        string current = "";
        long currentBytes = 0;
        long totalPlanned = plan.ExpectedBytes;
        p.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not { } line || !line.StartsWith("SATCHEL|", StringComparison.Ordinal)) return;
            var parts = line.Split('|');
            if (parts.Length < 7) return;
            long Num(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? (long)d : 0;
            long got = Num(parts[1]), total = Num(parts[2]) > 0 ? Num(parts[2]) : Num(parts[3]);
            double speed = double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var sp) ? sp : 0;
            long eta = Num(parts[5]);
            var format = parts[6];
            if (format != current && current.Length > 0) done[current] = currentBytes;
            current = format;
            currentBytes = got;
            if (total > 0 && got >= total) done[format] = total;
            long sum = done.Where(kv => kv.Key != format).Sum(kv => kv.Value) + got;
            long all = Math.Max(totalPlanned, sum + (total > got ? total - got : 0));
            double fraction = all > 0 ? (double)sum / all : 0;
            var status = $"{Format.Bytes(sum)}{(all > 0 ? " of " + Format.Bytes(all) : "")}" + (speed > 0 ? $" · {Format.Bytes((long)speed)}/s" : "")
                         + (eta > 0 ? $" · {YouTube.FormatTime(eta)} left" : "");
            Report(job, DownloadState.Downloading, fraction * 0.96, status);
        };
        p.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is { } line && line.Contains("ERROR", StringComparison.Ordinal)) lock (errors) errors.Add(line);
        };
        p.Start();
        ProcessJob.Add(p);
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        try
        {
            await p.WaitForExitAsync(job.Cancel.Token);
        }
        catch (OperationCanceledException)
        {
            try { p.Kill(entireProcessTree: true); } catch { }
            try { await p.WaitForExitAsync(); } catch { }
            throw;
        }
        p.WaitForExit(); // flush the output events
        if (p.ExitCode != 0)
        {
            string text;
            lock (errors) text = string.Join("\n", errors);
            throw new DownloadException(ErrorText(text));
        }
    }

    private static void TryDelete(string folder)
    {
        if (string.IsNullOrEmpty(folder)) return;
        for (int i = 0; i < 3; i++)
        {
            try
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
                return;
            }
            catch (IOException) { Thread.Sleep(300); } // yt-dlp may still hold a file for a moment
            catch (UnauthorizedAccessException) { return; }
        }
    }

    /// <summary>Unfinished parts nobody is downloading any more (older than a day) are deleted when Videos opens.</summary>
    public void CleanPartials()
    {
        try
        {
            var root = Path.Combine(Folder, PartialFolderName);
            if (!Directory.Exists(root)) return;
            foreach (var dir in Directory.GetDirectories(root))
            {
                var id = Path.GetFileName(dir);
                if (Jobs.Any(j => j.YoutubeId == id && j.IsActive)) continue;
                if (Directory.GetLastWriteTime(dir) < DateTime.Now.AddDays(-1)) TryDelete(dir);
            }
        }
        catch { /* not important */ }
    }

    public static string FinalName(string title, string id, string ext)
    {
        var safe = FileVault.SafeFileName(title).Trim().TrimEnd('.');
        if (safe.Length > 120) safe = safe[..120].Trim();
        if (safe.Length == 0) safe = "Video";
        return $"{safe} [{id}]{ext}";
    }

    /// <summary>yt-dlp's error in plain words.</summary>
    public static string ErrorText(string stderr)
    {
        var line = stderr.Replace("\r", "").Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith("ERROR", StringComparison.Ordinal))
                   ?? stderr.Replace("\r", "").Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Length > 0) ?? "";
        line = System.Text.RegularExpressions.Regex.Replace(line, @"^ERROR:\s*(\[[^\]]+\]\s*)?([A-Za-z0-9_-]{11}:\s*)?", "");
        if (line.Contains("Sign in to confirm", StringComparison.OrdinalIgnoreCase) || line.Contains("not a bot", StringComparison.OrdinalIgnoreCase))
            return "YouTube asked to confirm this isn't a bot. Try again later, or update yt-dlp (Downloads → Update).";
        if (line.Contains("Private video", StringComparison.OrdinalIgnoreCase)) return "This video is private.";
        if (line.Contains("Video unavailable", StringComparison.OrdinalIgnoreCase)) return "This video isn't available.";
        if (line.Contains("members-only", StringComparison.OrdinalIgnoreCase) || line.Contains("Join this channel", StringComparison.OrdinalIgnoreCase))
            return "This video is for channel members only.";
        if (line.Contains("age", StringComparison.OrdinalIgnoreCase) && line.Contains("confirm", StringComparison.OrdinalIgnoreCase))
            return "YouTube wants a signed-in, age-confirmed account for this video.";
        if (line.Contains("getaddrinfo", StringComparison.OrdinalIgnoreCase) || line.Contains("Unable to download webpage", StringComparison.OrdinalIgnoreCase))
            return "Couldn't reach the site — check the connection.";
        if (line.Contains("Unsupported URL", StringComparison.OrdinalIgnoreCase)) return "yt-dlp doesn't know how to read that site (or the link isn't a video).";
        if (line.Contains("DRM", StringComparison.OrdinalIgnoreCase)) return "That video is copy-protected (DRM) — it can't be saved.";
        if (line.Contains("login", StringComparison.OrdinalIgnoreCase) || line.Contains("logged-in", StringComparison.OrdinalIgnoreCase) || line.Contains("cookies", StringComparison.OrdinalIgnoreCase))
            return "The site wants you signed in for that video, so it can't be read from here.";
        return line.Length > 0 ? "yt-dlp: " + line : "The download failed (yt-dlp gave no reason). Updating yt-dlp often helps.";
    }

    // ===== choosing formats =====

    public sealed record FormatInfo(string Id, string Ext, string VCodec, string ACodec, int Height, double Tbr, long Size, string Protocol, string Note);

    public sealed record VideoInfo(string Title, double Duration, List<FormatInfo> Formats);

    public sealed record DownloadPlan(string? Video, string? Audio, string? Single, bool Merge, bool AudioOnly, string Container, string Label, long ExpectedBytes)
    {
        /// <summary>For another site: yt-dlp's own format choice ("bv*[height&lt;=1080]+ba/b…"); null for YouTube's own plan.</summary>
        public string? Selector { get; init; }
        /// <summary>The -f value when the streams are fetched one after the other (Satchel joins them).</summary>
        public string FormatList => Single ?? (AudioOnly ? Audio! : $"{Video},{Audio}");
    }

    public static VideoInfo ParseInfo(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        double Num(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
        var formats = new List<FormatInfo>();
        if (root.TryGetProperty("formats", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var f in list.EnumerateArray())
            {
                long size = (long)(Num(f, "filesize") > 0 ? Num(f, "filesize") : Num(f, "filesize_approx"));
                formats.Add(new FormatInfo(Str(f, "format_id"), Str(f, "ext"), Str(f, "vcodec"), Str(f, "acodec"), (int)Num(f, "height"), Num(f, "tbr"), size,
                    Str(f, "protocol"), Str(f, "format_note")));
            }
        return new VideoInfo(Str(root, "title"), Num(root, "duration"), formats);
    }

    /// <summary>
    /// Picks the streams for a quality. Without FFmpeg: H.264 video + AAC sound in MP4 (Satchel joins them), else the single
    /// file YouTube still offers (360p). With FFmpeg: the best video up to the height (any codec) plus the best sound.
    /// </summary>
    public static DownloadPlan? Plan(List<FormatInfo> formats, string quality, bool ffmpeg)
    {
        static bool Http(FormatInfo f) => f.Protocol is "https" or "http" or "";
        static bool None(string codec) => codec.Length == 0 || codec == "none";
        var usable = formats.Where(f => Http(f) && !f.Id.Contains("drc", StringComparison.OrdinalIgnoreCase) && !f.Ext.Equals("mhtml", StringComparison.OrdinalIgnoreCase)).ToList();
        // Dubbed videos have several sound tracks: prefer the original one.
        var audios = usable.Where(f => None(f.VCodec) && !None(f.ACodec)).ToList();
        var original = audios.Where(f => f.Note.Contains("original", StringComparison.OrdinalIgnoreCase) || f.Note.Contains("default", StringComparison.OrdinalIgnoreCase)).ToList();
        if (original.Count > 0) audios = original;
        // Plain stereo AAC (YouTube's 128 kbps "140") plays everywhere; the 5.1 surround tracks ("256", "258") are three times
        // bigger and some players can't mix them down. Surround only when nothing else is there.
        var m4aAll = audios.Where(f => f.Ext == "m4a" && f.ACodec.StartsWith("mp4a", StringComparison.OrdinalIgnoreCase)).ToList();
        var m4a = m4aAll.Where(f => f.Tbr is > 0 and <= 200 && f.ACodec.StartsWith("mp4a.40.2", StringComparison.OrdinalIgnoreCase)).OrderByDescending(f => f.Tbr).FirstOrDefault()
                  ?? m4aAll.Where(f => f.Tbr <= 200).OrderByDescending(f => f.Tbr).FirstOrDefault()
                  ?? m4aAll.OrderBy(f => f.Tbr).FirstOrDefault();
        var bestAudio = audios.Where(f => f.Tbr <= 200).OrderByDescending(f => f.Tbr).FirstOrDefault() ?? audios.OrderBy(f => f.Tbr).FirstOrDefault();

        if (quality == "audio")
        {
            if (m4a == null) return null;
            return new DownloadPlan(null, m4a.Id, null, false, true, "m4a", "Sound only", m4a.Size);
        }

        int maxHeight = int.TryParse(quality, out var h) ? h : 1080;
        var videos = usable.Where(f => !None(f.VCodec) && None(f.ACodec) && f.Height > 0 && f.Height <= maxHeight).ToList();
        var avc = videos.Where(f => f.Ext == "mp4" && f.VCodec.StartsWith("avc1", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(f => f.Height).ThenByDescending(f => f.Tbr).FirstOrDefault();
        var single = usable.Where(f => !None(f.VCodec) && !None(f.ACodec) && f.Ext == "mp4" && f.Height <= maxHeight)
            .OrderByDescending(f => f.Height).ThenByDescending(f => f.Tbr).FirstOrDefault();

        if (ffmpeg)
        {
            // The highest picture up to the limit; H.264 when it's as high (it plays everywhere).
            var top = videos.OrderByDescending(f => f.Height).ThenByDescending(f => f.VCodec.StartsWith("avc1", StringComparison.OrdinalIgnoreCase) ? 1 : 0).ThenByDescending(f => f.Tbr).FirstOrDefault();
            if (top != null && bestAudio != null)
            {
                var audio = top.Ext == "mp4" && m4a != null ? m4a : bestAudio;
                string container = top.Ext == "mp4" && audio.Ext == "m4a" ? "mp4" : top.VCodec.StartsWith("avc1", StringComparison.OrdinalIgnoreCase) || top.VCodec.StartsWith("av01", StringComparison.OrdinalIgnoreCase) || top.VCodec.StartsWith("vp09", StringComparison.OrdinalIgnoreCase) || top.VCodec.StartsWith("vp9", StringComparison.OrdinalIgnoreCase) ? "mp4" : "mkv";
                return new DownloadPlan(top.Id, audio.Id, null, true, false, container, top.Height + "p", top.Size + audio.Size);
            }
        }
        if (avc != null && m4a != null && (single == null || avc.Height > single.Height))
            return new DownloadPlan(avc.Id, m4a.Id, null, true, false, "mp4", avc.Height + "p", avc.Size + m4a.Size);
        if (single != null) return new DownloadPlan(null, null, single.Id, false, false, "mp4", single.Height + "p", single.Size);
        return null;
    }

    /// <summary>
    /// The formats of another site's video (1.4.9): with FFmpeg, the best picture up to the height with the best sound (joined
    /// into an MP4); without it, a single file with both (a stream in pieces can't be saved without FFmpeg → null). Sound only
    /// takes the best sound.
    /// </summary>
    public static DownloadPlan? PlanOther(List<FormatInfo> formats, string quality, bool ffmpeg)
    {
        static bool None(string codec) => codec == "none";
        static bool Http(FormatInfo f) => f.Protocol is "https" or "http" or "";
        int h = int.TryParse(quality, out var q) ? q : 1080;
        if (quality == "audio")
            return new DownloadPlan(null, null, null, false, true, "m4a", "Sound only", 0) { Selector = ffmpeg ? "ba/b" : "ba[protocol^=http]/b[protocol^=http]" };
        if (ffmpeg)
        {
            var best = formats.Where(f => !None(f.VCodec) && f.Height is > 0 && f.Height <= h).OrderByDescending(f => f.Height).FirstOrDefault();
            return new DownloadPlan(null, null, null, true, false, "mp4", best != null ? best.Height + "p" : "Best", best?.Size ?? 0)
            { Selector = $"bv*[height<={h}]+ba/b[height<={h}]/bv*+ba/b" };
        }
        // no FFmpeg: one file with picture and sound, over plain HTTP (yt-dlp's own "b" when the site lists no formats)
        var single = formats.Where(f => Http(f) && !None(f.VCodec) && !None(f.ACodec) && (f.Height <= h || f.Height == 0)).OrderByDescending(f => f.Height).ThenByDescending(f => f.Tbr).FirstOrDefault();
        if (single == null && formats.Count > 0) return null;
        return new DownloadPlan(null, null, null, false, false, single?.Ext is { Length: > 0 } ext ? ext : "mp4", single is { Height: > 0 } ? single.Height + "p" : "Best", single?.Size ?? 0)
        { Selector = $"b[height<={h}][protocol^=http]/b[protocol^=http]/b" };
    }

    public sealed class DownloadException(string message) : Exception(message);
}
