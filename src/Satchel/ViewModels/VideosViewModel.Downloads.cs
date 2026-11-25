using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>
/// Videos: downloading for offline watching. Downloads are plain files in a folder next to the app; this side of the page
/// keeps the cards in step with the download queue and copes with files that moved or vanished (the data folder travels a
/// lot): a moved file is found again by its id, a missing one plays online instead, and can be pointed to or downloaded again.
/// </summary>
public sealed partial class VideosViewModel
{
    private VideoDownloadService _downloads = null!;
    private bool _asideCleaned;

    public VideoDownloadService Downloads => _downloads;
    public int DownloadCount => _all.Count(v => v.HasDownload || v.IsDownloading || v.IsDownloadFailed);
    public int MissingCount => _all.Count(v => v.IsDownloadMissing);
    public bool HasMissing => MissingCount > 0;
    public string MissingTitle => MissingCount == 1 ? "1 downloaded file isn't where it was" : $"{MissingCount} downloaded files aren't where they were";
    public string MissingText => MissingCount == 1
        ? " — moved, deleted, or on a drive that isn't plugged in. It plays from YouTube meanwhile. Point Satchel to the folder it's in now, or right-click it → Find the file."
        : " — moved, deleted, or on a drive that isn't plugged in. They play from YouTube meanwhile. Point Satchel to the folder they're in now, or right-click one → Find the file.";
    public bool IsDownloadsSection => Section == "Downloads";
    public string DownloadFolder => _downloads.Folder;

    /// <summary>"12 videos · 1.8 GB · 210 GB free" for the Downloads header.</summary>
    [ObservableProperty] private string _downloadsInfo = "";
    [ObservableProperty] private string _toolsText = "";
    /// <summary>Why the downloads folder can't be used right now (drive missing…), or null.</summary>
    [ObservableProperty] private string? _folderProblem;
    /// <summary>The downloaded file playing right now (null while streaming).</summary>
    [ObservableProperty] private string? _playingFile;

    public bool IsPlayingOffline => PlayingFile != null;
    public bool HasFolderProblem => FolderProblem != null;

    partial void OnPlayingFileChanged(string? value) => OnPropertyChanged(nameof(IsPlayingOffline));
    partial void OnFolderProblemChanged(string? value) => OnPropertyChanged(nameof(HasFolderProblem));

    /// <summary>A message for the player area (e.g. a missing download while offline).</summary>
    public event Action<string>? PlayerMessageRequested;

    private void InitDownloads(VideoDownloadService downloads)
    {
        _downloads = downloads;
        _downloads.JobChanged += OnJobChanged;
        _downloads.VideoChanged += OnDownloadVideoChanged;
    }

    private void DisposeDownloads()
    {
        _downloads.JobChanged -= OnJobChanged;
        _downloads.VideoChanged -= OnDownloadVideoChanged;
    }

    private void OnJobChanged(DownloadJob job)
    {
        if (_all.FirstOrDefault(v => v.Id == job.VideoId) is { } v) VideoDownloadService.Mirror(job, v);
        RaiseDownloadCounts();
    }

    /// <summary>A download finished (or failed, or was cancelled): read its fields again and check the file.</summary>
    private async void OnDownloadVideoChanged(int videoId)
    {
        if (_all.FirstOrDefault(v => v.Id == videoId) is not { } v) return;
        try
        {
            var fresh = await _store.FindAsync<Video>(videoId);
            if (fresh != null)
            {
                v.DownloadFile = fresh.DownloadFile;
                v.DownloadBytes = fresh.DownloadBytes;
                v.DownloadedAt = fresh.DownloadedAt;
                v.DownloadQuality = fresh.DownloadQuality;
            }
            var job = _downloads.JobFor(videoId);
            if (job is { State: DownloadState.Failed }) VideoDownloadService.Mirror(job, v);
            else if (v.HasDownload)
            {
                var (state, _) = await _downloads.CheckAsync(v);
                v.DownloadState = state;
            }
            else v.DownloadState = DownloadState.None;
        }
        catch (Exception ex) { App.Log("Videos: download finished", ex); }
        RaiseDownloadCounts();
        if (Section == "Downloads") ApplyFilter();
    }

    private bool _checkingDownloads, _checkAgain;

    /// <summary>
    /// Checks every downloaded file in the background (after the page loads, and each time the tab is shown). Asked again
    /// while it runs (the page reloaded: new rows), it goes round once more, so the new rows are checked too.
    /// </summary>
    private async Task CheckDownloadsAsync()
    {
        if (!_asideCleaned)
        {
            _asideCleaned = true;
            _ = _downloads.CleanAsideAsync();
        }
        if (_checkingDownloads) { _checkAgain = true; return; }
        _checkingDownloads = true;
        try
        {
            do
            {
                _checkAgain = false;
                foreach (var job in _downloads.Jobs)
                    if (_all.FirstOrDefault(v => v.Id == job.VideoId) is { } v) VideoDownloadService.Mirror(job, v);
                FolderProblem = _all.Any(v => v.HasDownload) ? _downloads.FolderProblem(create: false) : null;
                try { await _downloads.CheckAllAsync(_all.Where(v => v.HasDownload).ToList()); }
                catch (Exception ex) { App.Log("Videos: checking downloads", ex); }
                _downloads.CleanPartials();
                RaiseDownloadCounts();
                if (Section == "Downloads") ApplyFilter();
            } while (_checkAgain && !_disposed);
        }
        finally { _checkingDownloads = false; }
    }

    private void RaiseDownloadCounts()
    {
        OnPropertyChanged(nameof(DownloadCount));
        OnPropertyChanged(nameof(MissingCount));
        OnPropertyChanged(nameof(HasMissing));
        OnPropertyChanged(nameof(MissingTitle));
        OnPropertyChanged(nameof(MissingText));
        var downloaded = _all.Where(v => v.HasDownload && !v.IsDownloadMissing).ToList();
        long bytes = downloaded.Sum(v => v.DownloadBytes);
        var parts = new List<string> { downloaded.Count == 1 ? "1 video" : $"{downloaded.Count} videos" };
        if (bytes > 0) parts.Add(Format.Bytes(bytes));
        if (_downloads.FreeSpaceText is { Length: > 0 } free) parts.Add(free);
        DownloadsInfo = string.Join(" · ", parts);
    }

    private async Task RefreshToolsTextAsync()
    {
        try { ToolsText = await _downloads.Tools.DescribeAsync(); }
        catch { ToolsText = ""; }
    }

    /// <summary>The downloaded copy to play, or null (streams instead). Missing copies are marked and explained.</summary>
    private async Task<string?> LocalCopyAsync(Video video)
    {
        if (!video.HasDownload || video.IsDownloading) return null;
        var (state, path) = await _downloads.CheckAsync(video);
        video.DownloadState = state;
        if (state == DownloadState.Ready) return path;
        if (state == DownloadState.Missing)
        {
            video.DownloadStatus = "The file isn't in the downloads folder any more";
            RaiseDownloadCounts();
            if (_web.IsAvailable)
                _toasts.Show($"The downloaded copy is missing — playing from {(video.IsExternal ? video.Site : "YouTube")} instead", ToastKind.Warning, "Find it…", () => _ = LocateDownload(video), durationMs: 6000);
        }
        return null;
    }

    /// <summary>The downloaded file stopped playing (moved, deleted, drive unplugged): carry on from YouTube when possible.</summary>
    public void OnLocalFileError()
    {
        if (Playing is not { } v) return;
        PlayingFile = null;
        v.DownloadState = DownloadState.Missing;
        v.DownloadStatus = "The file couldn't be played";
        RaiseDownloadCounts();
        if (_web.IsAvailable && PlayInApp)
        {
            var from = v.IsExternal ? v.Site : "YouTube";
            _toasts.Show($"The downloaded copy couldn't be played — continuing from {from}", ToastKind.Warning, "Find it…", () => _ = LocateDownload(v), durationMs: 6000);
            // another site's video carries on from the site (1.4.11), a YouTube one from YouTube
            if (v.IsExternal) _ = PlayFromSiteAsync(v, CurrentTime);
            else PlayRequested?.Invoke(v.YoutubeId, CurrentTime, null);
        }
        else PlayerMessageRequested?.Invoke("The downloaded copy couldn't be played — it was moved, deleted, or its drive isn't connected. Point Satchel to the file (Downloads), or download it again when you're online.");
    }

    // ----- commands -----

    /// <summary>Download a video (asks for the quality unless you said to always use one; sets up the tools the first time).</summary>
    [RelayCommand]
    private async Task Download(Video? video)
    {
        video ??= Playing;
        if (video == null || video.Id == 0) return;
        if (video.IsDownloading) { _toasts.Info("It's already downloading"); return; }
        if (!_web.IsAvailable) { _toasts.Warning("Downloading needs online features (Settings → Sidebar & online) and a connection"); return; }
        string quality = _settings.Current.VideoDownloadQuality;
        if (_settings.Current.VideoDownloadAsk || !_downloads.Tools.IsReady)
        {
            var dialog = new DownloadVideoDialogViewModel(_downloads, _settings, video);
            if (await _dialogs.ShowAsync(dialog) is not string chosen) return;
            quality = chosen;
            _ = RefreshToolsTextAsync();
        }
        if (video.HasDownload && video.IsDownloaded)
        {
            // Downloading again replaces the copy (a different quality, or a damaged file).
            if (!await _dialogs.ConfirmAsync("Download it again?", $"You already have this video ({video.DownloadQuality}). The new download replaces that file.", "Download again"))
                return;
            try { var old = _downloads.RecordedPath(video); if (old.Length > 0 && File.Exists(old)) File.Delete(old); } catch { /* replaced on save */ }
        }
        FolderProblem = _downloads.FolderProblem(create: true);
        if (FolderProblem != null) { _toasts.Warning(FolderProblem); return; }
        _downloads.Enqueue(video, quality);
        RaiseDownloadCounts();
    }

    [RelayCommand]
    private void CancelDownload(Video? video)
    {
        video ??= Playing;
        if (video != null) _downloads.CancelJob(video.Id);
    }

    [RelayCommand]
    private async Task DeleteDownload(Video? video)
    {
        video ??= Playing;
        if (video == null || !video.HasDownload) return;
        var size = video.DownloadSizeText.Length > 0 ? $" ({video.DownloadSizeText})" : "";
        var again = video.IsExternal ? " It plays here again once it's downloaded again." : "";
        bool asked = AskBeforeDeleting;
        if (!await MayDeleteAsync("Delete the downloaded copy?", $"“{video.Title}” stays in your videos — only the file{size} is deleted.{again}", "Delete file"))
            return;
        // Stop the file first (here or in the mini player), or Windows won't let it go.
        if (Playing?.Id == video.Id && PlayingFile != null) await ClosePlayer();
        if (_mini.Video?.Id == video.Id) await _mini.CloseAsync();
        _downloads.ClearJob(video.Id);
        if (asked)
        {
            if (!await _downloads.DeleteAsync(video)) return;
            _toasts.Success("Downloaded copy deleted");
        }
        else
        {
            // not asked (1.5.15): the file waits a few seconds, so Undo brings it back
            var (file, bytes, at, quality, state) = (video.DownloadFile, video.DownloadBytes, video.DownloadedAt, video.DownloadQuality, video.DownloadState);
            if (await _downloads.SetAsideAsync(video) is not { } aside) return;
            await _downloads.ForgetAsync(video);
            int id = video.Id;
            _toasts.Show("Downloaded copy deleted", ToastKind.Info, "Undo", async () =>
            {
                if (aside.Length == 0 || !_downloads.PutBack(aside)) { _toasts.Info("The file is gone — it can be downloaded again"); return; }
                // the page may have read its videos again since
                var now = _everyVideo.FirstOrDefault(v => v.Id == id) ?? video;
                (now.DownloadFile, now.DownloadBytes, now.DownloadedAt, now.DownloadQuality, now.DownloadState) = (file, bytes, at, quality, state);
                await _downloads.SaveDownloadFieldsAsync(now);
                RaiseDownloadCounts();
                if (Section == "Downloads") ApplyFilter();
            }, durationMs: 6000);
        }
        RaiseDownloadCounts();
        if (Section == "Downloads") ApplyFilter();
    }

    /// <summary>
    /// Takes a video off the Downloads list, whatever its download is doing (1.4.11): a running one is cancelled, a failed
    /// one cleared, a missing one forgotten, and a downloaded file deleted (that one asks first). The video stays.
    /// </summary>
    [RelayCommand]
    private async Task RemoveDownload(Video? video)
    {
        video ??= Playing;
        if (video == null) return;
        if (video.IsDownloading) CancelDownload(video);
        else if (video.IsDownloadFailed) await ClearFailedDownload(video);
        else if (video.IsDownloadMissing) await ForgetDownload(video);
        else if (video.HasDownload) await DeleteDownload(video);
    }

    /// <summary>A download that failed comes off the list (its card shows what's left: the earlier file, or nothing).</summary>
    [RelayCommand]
    private async Task ClearFailedDownload(Video? video)
    {
        video ??= Playing;
        if (video == null) return;
        _downloads.ClearJob(video.Id);
        await AfterFailureAsync(video);
        RaiseDownloadCounts();
        if (Section == "Downloads") ApplyFilter();
    }

    /// <summary>With the failed job gone, a card shows its earlier file again (checked: it may be gone), or nothing.</summary>
    private async Task AfterFailureAsync(Video video)
    {
        if (video.HasDownload)
        {
            var (state, _) = await _downloads.CheckAsync(video);
            video.DownloadState = state;
            video.DownloadStatus = state == DownloadState.Missing ? "The file isn't in the downloads folder any more" : "";
        }
        else
        {
            video.DownloadState = DownloadState.None;
            video.DownloadStatus = "";
        }
    }

    /// <summary>Forget a missing download (the record goes; nothing is deleted).</summary>
    [RelayCommand]
    private async Task ForgetDownload(Video? video)
    {
        video ??= Playing;
        if (video == null) return;
        await _downloads.ForgetAsync(video);
        RaiseDownloadCounts();
        if (Section == "Downloads") ApplyFilter();
    }

    [RelayCommand]
    private void ShowDownloadInFolder(Video? video)
    {
        video ??= Playing;
        if (video != null) _downloads.ShowInFolder(video);
    }

    /// <summary>Point a video at its file again (it was moved somewhere else or renamed).</summary>
    [RelayCommand]
    private async Task LocateDownload(Video? video)
    {
        video ??= Playing;
        if (video == null) return;
        var dialog = new OpenFileDialog
        {
            Title = $"Where is “{video.Title}”?",
            Filter = "Videos and sound|*.mp4;*.m4a;*.webm;*.mkv;*.mov;*.mp3;*.opus|All files|*.*",
            CheckFileExists = true
        };
        try { if (_downloads.FolderExists) dialog.InitialDirectory = _downloads.Folder; } catch { }
        if (dialog.ShowDialog() != true) return;
        await _downloads.RelinkAsync(video, dialog.FileName);
        _toasts.Success("Found it — it plays from this file now");
        RaiseDownloadCounts();
        if (Section == "Downloads") ApplyFilter();
    }

    /// <summary>Look through a folder (a backup, another drive) for all the downloads that went missing.</summary>
    [RelayCommand]
    private async Task FindMissingDownloads()
    {
        var missing = _all.Where(v => v.IsDownloadMissing).ToList();
        if (missing.Count == 0) { _toasts.Info("No downloads are missing"); return; }
        var dialog = new OpenFolderDialog { Title = "Where are the missing videos? (subfolders are searched too)" };
        if (dialog.ShowDialog() != true) return;
        int found = await _downloads.FindInFolderAsync(missing, dialog.FolderName);
        _toasts.Show(found == 0 ? "None of them are in that folder" : found == missing.Count ? $"Found all {found}" : $"Found {found} of {missing.Count}",
            found == 0 ? ToastKind.Warning : ToastKind.Success);
        RaiseDownloadCounts();
        ApplyFilter();
    }

    [RelayCommand]
    private void OpenDownloadsFolder() => _downloads.OpenFolder();

    /// <summary>Downloads go to another folder from now on (another drive, say). Files already there are found by their names.</summary>
    [RelayCommand]
    private async Task ChangeDownloadsFolder()
    {
        var dialog = new OpenFolderDialog { Title = "Where should downloaded videos go?" };
        try { if (_downloads.FolderExists) dialog.InitialDirectory = _downloads.Folder; } catch { }
        if (dialog.ShowDialog() != true) return;
        _downloads.SetFolder(dialog.FolderName);
        OnPropertyChanged(nameof(DownloadFolder));
        _toasts.Info("New downloads go to " + _downloads.Folder);
        await CheckDownloadsAsync();
    }

    [RelayCommand]
    private async Task SetUpDownloads()
    {
        await _dialogs.ShowAsync(new DownloadVideoDialogViewModel(_downloads, _settings, null));
        await RefreshToolsTextAsync();
    }

    [RelayCommand]
    private async Task UpdateYtDlp()
    {
        if (!_web.IsAvailable) { _toasts.Warning("Updating needs online features and a connection"); return; }
        _toasts.Info("Updating yt-dlp…");
        var (ok, message) = await _downloads.Tools.UpdateYtDlpAsync();
        _toasts.Show(ok ? "yt-dlp: " + message : message, ok ? ToastKind.Success : ToastKind.Warning, durationMs: 5000);
        await RefreshToolsTextAsync();
    }

    [RelayCommand]
    private async Task ClearFinishedDownloads()
    {
        _downloads.ClearFinished();
        foreach (var v in _all.Where(v => v.IsDownloadFailed).ToList()) await AfterFailureAsync(v);
        RaiseDownloadCounts();
        if (Section == "Downloads") ApplyFilter();
    }
}
