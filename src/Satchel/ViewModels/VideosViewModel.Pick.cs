using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>
/// After 1.6.2: picking several videos and doing one thing to all of them. Ctrl+click or a card's tick picks one, Shift+click
/// picks a run of them, and Ctrl+A picks the whole list; once something is picked, a plain click picks too. Then: delete (one
/// entry in Recently deleted, one Undo), mark seen or watched, Watch later, Save (each with Undo), download, or move to a tab.
/// </summary>
public partial class VideosViewModel
{
    private readonly HashSet<int> _pickedIds = [];
    private int? _pickAnchor;

    public int PickedCount => _pickedIds.Count;
    public bool IsPicking => _pickedIds.Count > 0;
    public string PickedText => PickedCount == 1 ? "1 video picked" : $"{PickedCount:#,0} videos picked";
    public bool PickedAnyNew => Picked().Any(v => v.State == VideoState.New);
    public bool PickedAllSaved => IsPicking && Picked().All(v => v.IsSaved);
    public bool PickedAllLater => IsPicking && Picked().All(v => v.IsWatchLater);
    public bool PickedAllWatched => IsPicking && Picked().All(v => v.State == VideoState.Watched);
    /// <summary>Saved videos (not a channel's) can move to another tab.</summary>
    public bool PickedAnyMovable => Picked().Any(v => v.ChannelId == null) && Tabs.Count > 1;
    public string PickAllText => $"Pick all {Visible.Count:#,0}";

    /// <summary>The picked videos, in the list's order.</summary>
    private List<Video> Picked() => _pickedIds.Count == 0 ? [] : Visible.Where(v => _pickedIds.Contains(v.Id)).ToList();

    private void PickChanged()
    {
        OnPropertyChanged(nameof(PickedCount));
        OnPropertyChanged(nameof(IsPicking));
        OnPropertyChanged(nameof(PickedText));
        OnPropertyChanged(nameof(PickedAnyNew));
        OnPropertyChanged(nameof(PickedAllSaved));
        OnPropertyChanged(nameof(PickedAllLater));
        OnPropertyChanged(nameof(PickedAllWatched));
        OnPropertyChanged(nameof(PickedAnyMovable));
        OnPropertyChanged(nameof(PickAllText));
    }

    private void SetPicked(Video video, bool on)
    {
        if (on) _pickedIds.Add(video.Id);
        else _pickedIds.Remove(video.Id);
        video.IsPicked = on;
    }

    /// <summary>Picks it, or lets it go: Ctrl+click, the tick on its card, or a click while picking.</summary>
    [RelayCommand]
    public void TogglePick(Video? video)
    {
        if (video == null || video.Id <= 0) return;
        SetPicked(video, !_pickedIds.Contains(video.Id));
        _pickAnchor = video.Id;
        PickChanged();
    }

    /// <summary>Shift+click: every video between the one clicked last and this one, as they're shown.</summary>
    public void PickRangeTo(Video video)
    {
        var order = Rows.OfType<Video>().ToList();
        int to = order.IndexOf(video);
        if (to < 0) return;
        int from = _pickAnchor is int anchor ? order.FindIndex(v => v.Id == anchor) : -1;
        if (from < 0) from = to;
        for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++) SetPicked(order[i], true);
        _pickAnchor ??= video.Id;
        PickChanged();
    }

    /// <summary>Ctrl+A: every video in the list (the folded blocks' too).</summary>
    [RelayCommand]
    public void PickAll()
    {
        foreach (var v in Visible) SetPicked(v, true);
        PickChanged();
    }

    /// <summary>Esc: nothing picked.</summary>
    [RelayCommand]
    public void ClearPick()
    {
        if (_pickedIds.Count == 0 && _pickAnchor == null) return;
        foreach (var v in _everyVideo) if (v.IsPicked) v.IsPicked = false;
        _pickedIds.Clear();
        _pickAnchor = null;
        PickChanged();
    }

    /// <summary>
    /// After the list changed (a search, a video gone): what's picked is what's still in it — nothing out of sight is deleted
    /// with the rest. Those that left it lose their tick too (they'd come back ticked when the search is cleared).
    /// </summary>
    private void KeepPickInList()
    {
        if (_pickedIds.Count == 0) return;
        var shown = Visible.Select(v => v.Id).ToHashSet();
        if (_pickedIds.RemoveWhere(id => !shown.Contains(id)) > 0)
            foreach (var v in _everyVideo) if (v.IsPicked && !_pickedIds.Contains(v.Id)) v.IsPicked = false;
        // (read again: the new copies get their ticks)
        foreach (var v in Visible) if (_pickedIds.Contains(v.Id)) v.IsPicked = true;
        if (_pickAnchor is int anchor && !shown.Contains(anchor)) _pickAnchor = null;
        PickChanged();
    }

    // ----- what's done to them -----

    private sealed record PickedFlags(int Id, VideoState State, DateTime? WatchedAt, bool IsSaved, bool IsWatchLater, double Position);

    private static List<PickedFlags> Flags(IEnumerable<Video> videos) =>
        videos.Select(v => new PickedFlags(v.Id, v.State, v.WatchedAt, v.IsSaved, v.IsWatchLater, v.Position)).ToList();

    private static string VideosText(int n) => n == 1 ? "1 video" : $"{n:#,0} videos";

    /// <summary>Done, with an Undo that puts back what they were.</summary>
    private void Done(string message, List<PickedFlags> before) =>
        _toasts.Show(message, ToastKind.Info, "Undo", async () => await PutBackFlagsAsync(before), durationMs: 6000);

    private async Task PutBackFlagsAsync(List<PickedFlags> before)
    {
        await _store.RunAsync(db =>
        {
            using var transaction = db.Database.BeginTransaction();
            foreach (var f in before)
                db.Videos.IgnoreQueryFilters().Where(v => v.Id == f.Id).ExecuteUpdate(s => s
                    .SetProperty(v => v.State, f.State).SetProperty(v => v.WatchedAt, f.WatchedAt).SetProperty(v => v.IsSaved, f.IsSaved)
                    .SetProperty(v => v.IsWatchLater, f.IsWatchLater).SetProperty(v => v.Position, f.Position));
            transaction.Commit();
        });
        if (_disposed) return;
        var byId = _everyVideo.ToDictionary(v => v.Id);
        foreach (var f in before)
        {
            if (!byId.TryGetValue(f.Id, out var v)) continue;
            (v.State, v.WatchedAt, v.IsSaved, v.IsWatchLater, v.Position) = (f.State, f.WatchedAt, f.IsSaved, f.IsWatchLater, f.Position);
        }
        RefreshCounts();
        ApplyFilter();
        _ = _feed.PublishUnseenAsync();
    }

    [RelayCommand]
    private async Task MarkPickedSeen()
    {
        var targets = Picked().Where(v => v.State == VideoState.New).ToList();
        if (targets.Count == 0) return;
        var before = Flags(targets);
        ClearPick();
        await MarkSeenAsync(targets);
        Done($"{VideosText(targets.Count)} marked seen", before);
    }

    /// <summary>Watched — or, when they all are, not watched.</summary>
    [RelayCommand]
    private async Task MarkPickedWatched()
    {
        var targets = Picked();
        if (targets.Count == 0) return;
        bool watched = !targets.All(v => v.State == VideoState.Watched);
        var before = Flags(targets);
        var ids = targets.Select(v => v.Id).ToList();
        var now = DateTime.Now;
        ClearPick();
        if (watched)
            await _store.RunAsync(db => db.Videos.IgnoreQueryFilters().Where(v => ids.Contains(v.Id) && v.State != VideoState.Watched)
                .ExecuteUpdate(s => s.SetProperty(v => v.State, VideoState.Watched).SetProperty(v => v.WatchedAt, now)));
        else
            await _store.RunAsync(db => db.Videos.IgnoreQueryFilters().Where(v => ids.Contains(v.Id) && v.State == VideoState.Watched)
                .ExecuteUpdate(s => s.SetProperty(v => v.State, VideoState.Seen).SetProperty(v => v.WatchedAt, (DateTime?)null)
                    .SetProperty(v => v.Position, v => v.Duration > 0 && v.Position >= v.Duration * 0.95 ? 0 : v.Position)));
        foreach (var v in targets)
        {
            if (watched && v.State != VideoState.Watched) (v.State, v.WatchedAt) = (VideoState.Watched, now);
            else if (!watched)
            {
                (v.State, v.WatchedAt) = (VideoState.Seen, null);
                if (v.WatchProgress >= 0.95) v.Position = 0;
            }
        }
        RefreshCounts();
        ApplyFilter();
        _ = _feed.PublishUnseenAsync();
        Done(watched ? $"{VideosText(targets.Count)} marked watched" : $"{VideosText(targets.Count)} marked not watched", before);
    }

    /// <summary>Into Watch later — or, when they're all in it, out of it.</summary>
    [RelayCommand]
    private async Task PickedWatchLater()
    {
        var targets = Picked();
        if (targets.Count == 0) return;
        bool on = !targets.All(v => v.IsWatchLater);
        var before = Flags(targets);
        var ids = targets.Select(v => v.Id).ToList();
        ClearPick();
        await _store.RunAsync(db => db.Videos.IgnoreQueryFilters().Where(v => ids.Contains(v.Id)).ExecuteUpdate(s => s.SetProperty(v => v.IsWatchLater, on)));
        foreach (var v in targets) v.IsWatchLater = on;
        RefreshCounts();
        ApplyFilter();
        Done(on ? $"{VideosText(targets.Count)} in Watch later" : $"{VideosText(targets.Count)} out of Watch later", before);
    }

    /// <summary>Into Saved — or, when they're all saved, out of it.</summary>
    [RelayCommand]
    private async Task SavePicked()
    {
        var targets = Picked();
        if (targets.Count == 0) return;
        bool on = !targets.All(v => v.IsSaved);
        var before = Flags(targets);
        var ids = targets.Select(v => v.Id).ToList();
        ClearPick();
        await _store.RunAsync(db => db.Videos.IgnoreQueryFilters().Where(v => ids.Contains(v.Id)).ExecuteUpdate(s => s.SetProperty(v => v.IsSaved, on)));
        foreach (var v in targets) v.IsSaved = on;
        RefreshCounts();
        ApplyFilter();
        Done(on ? $"{VideosText(targets.Count)} saved" : $"{VideosText(targets.Count)} out of Saved", before);
    }

    /// <summary>Downloads the ones not downloaded yet, in one quality (asked once, when it's asked).</summary>
    [RelayCommand]
    private async Task DownloadPicked()
    {
        var targets = Picked().Where(v => !v.IsDownloading && !v.IsDownloaded).ToList();
        if (targets.Count == 0) { _toasts.Info("They're downloaded, or downloading, already"); return; }
        if (!_web.IsAvailable) { _toasts.Warning("Downloading needs online features (Settings → Sidebar & online) and a connection"); return; }
        string quality = _settings.Current.VideoDownloadQuality;
        if (_settings.Current.VideoDownloadAsk || !_downloads.Tools.IsReady)
        {
            var dialog = new DownloadVideoDialogViewModel(_downloads, _settings, targets[0], targets.Count > 1 ? VideosText(targets.Count) : null);
            if (await _dialogs.ShowAsync(dialog) is not string chosen) return;
            quality = chosen;
            _ = RefreshToolsTextAsync();
        }
        FolderProblem = _downloads.FolderProblem(create: true);
        if (FolderProblem != null) { _toasts.Warning(FolderProblem); return; }
        ClearPick();
        foreach (var v in targets) _downloads.Enqueue(v, quality);
        RaiseDownloadCounts();
        _toasts.Success(targets.Count == 1 ? "1 video is downloading" : $"{targets.Count:#,0} videos are on their way (one after another)");
    }

    /// <summary>Saved videos into another tab (a channel's stay with it).</summary>
    [RelayCommand]
    private async Task MovePickedToTab()
    {
        var picked = Picked();
        var targets = picked.Where(v => v.ChannelId == null).ToList();
        if (targets.Count == 0) { _toasts.Info("A channel's videos stay with it — move the channel (its ⋯ → Move to tab)"); return; }
        var options = Tabs.Where(t => t.Id != CurrentTab).Select(t => new PickOption(t.Name, "", t.Icon, t, t.Color)).ToList();
        if (options.Count == 0) { _toasts.Info("Make another tab first (+ next to the tabs)"); return; }
        var title = targets.Count == 1 ? $"Move “{targets[0].Title}” to…" : $"Move {targets.Count:#,0} videos to…";
        if (await _dialogs.ShowAsync(new PickDialogViewModel(title, null, options)) is not PickOption { Value: VideoTabView tab }) return;
        int? tabId = tab.IsMain ? null : tab.Id;
        var ids = targets.Select(v => v.Id).ToList();
        ClearPick();
        await _store.RunAsync(db => db.Videos.IgnoreQueryFilters().Where(v => ids.Contains(v.Id)).ExecuteUpdate(s => s.SetProperty(v => v.TabId, tabId)));
        foreach (var v in targets) v.TabId = tabId;
        ScopeToTab();
        RefreshCounts();
        ApplyFilter();
        int stay = picked.Count - targets.Count;
        _toasts.Success($"{VideosText(targets.Count)} moved to “{tab.Name}”" + (stay > 0 ? $" ({stay:#,0} from channels stay with them)" : ""));
    }

    /// <summary>
    /// Deletes them from Satchel, as one: their notes, places in playlists and downloaded files go too, and their ids are kept
    /// as deleted (their channels' feeds won't bring them back). One entry in Recently deleted, and one Undo, for them all.
    /// </summary>
    [RelayCommand]
    private async Task DeletePicked()
    {
        var targets = Picked();
        if (targets.Count == 0) return;
        var ids = targets.Select(v => v.Id).ToList();
        var withFiles = targets.Where(v => v.HasDownload && !v.IsDownloadMissing).ToList();
        int notes = await _store.CountAsync<VideoNote>(q => q.IgnoreQueryFilters().Where(n => ids.Contains(n.VideoId)));
        bool asked = AskBeforeDeleting && (_settings.Current.ConfirmDeletes || withFiles.Count > 0);
        if (asked)
        {
            var also = new List<string>();
            if (notes > 0) also.Add(notes == 1 ? "a note" : $"{notes:#,0} notes");
            if (targets.Any(v => _inPlaylist.Contains(v.Id))) also.Add("their places in playlists");
            var message = $"{VideosText(targets.Count)} go from Satchel" + (also.Count > 0 ? ", with " + string.Join(" and ", also) : "") + ".";
            if (withFiles.Count > 0)
                message += $" {(withFiles.Count == 1 ? "A downloaded file" : $"{withFiles.Count:#,0} downloaded files")} ({Core.Format.Bytes(withFiles.Sum(v => v.DownloadBytes))}) "
                           + $"{(withFiles.Count == 1 ? "is" : "are")} deleted too.";
            if (targets.Any(v => v.ChannelId != null)) message += " Their channels' new videos won't bring them back.";
            if (!await MayDeleteAsync($"Delete {VideosText(targets.Count)}?", message, withFiles.Count > 0 ? "Delete videos and files" : "Delete videos")) return;
        }
        // stopped first, here and in the mini player (Windows won't let a playing file go)
        foreach (var v in targets.Where(v => v.IsDownloading)) _downloads.CancelJob(v.Id);
        if (Playing is { } playing && ids.Contains(playing.Id)) await ClosePlayer();
        if (_mini.Video is { } mini && ids.Contains(mini.Id)) await _mini.CloseAsync();
        // a file that won't go (open in another app) keeps its video
        var aside = new Dictionary<int, string>();
        var kept = new List<Video>();
        foreach (var v in withFiles)
        {
            if (asked)
            {
                if (!await _downloads.DeleteFileAsync(v)) kept.Add(v);
            }
            else if (await _downloads.SetAsideAsync(v) is { } path) aside[v.Id] = path;
            else kept.Add(v);
        }
        if (kept.Count > 0)
        {
            targets = targets.Except(kept).ToList();
            ids = targets.Select(v => v.Id).ToList();
            if (targets.Count == 0) return;
        }
        foreach (var id in ids) _downloads.ClearJob(id);

        var marks = targets.Select(v => new VideoDeleted { YoutubeId = v.YoutubeId, ChannelId = v.ChannelId, IsPrivate = v.IsPrivate }).ToList();
        var entry = await _store.BinAsync(targets, db =>
        {
            db.RemoveRange(db.VideoNotes.IgnoreQueryFilters().Where(x => ids.Contains(x.VideoId)).ToList());
            db.RemoveRange(db.VideoPlaylistItems.IgnoreQueryFilters().Where(x => ids.Contains(x.VideoId)).ToList());
            db.RemoveRange(targets);
            db.AddRange(marks);
            db.SaveChanges();
        });
        var gone = ids.ToHashSet();
        ClearPick();
        _all.RemoveAll(v => gone.Contains(v.Id));
        _everyVideo.RemoveAll(v => gone.Contains(v.Id));
        _items.RemoveAll(i => gone.Contains(i.VideoId));
        _inPlaylist = _items.Select(i => i.VideoId).ToHashSet();
        foreach (var p in Playlists) p.Count = _items.Where(i => i.PlaylistId == p.Id).Select(i => i.VideoId).Distinct().Count();
        RefreshCounts();
        RaiseDownloadCounts();
        ApplyFilter();
        _ = _feed.PublishUnseenAsync();

        var text = $"{VideosText(targets.Count)} deleted" + (withFiles.Count - kept.Count > 0 ? ", with their downloaded files" : "")
                   + (kept.Count > 0 ? $" ({kept.Count:#,0} kept: their files are in use)" : "");
        _toasts.Show(text, ToastKind.Info, "Undo", async () =>
        {
            // all of them back from Recently deleted as they were; the files too when they were only set aside
            if (entry is not int e) return;
            var back = await _store.RestoreFromBinAsync(e);
            if (back.Problem != null) { _toasts.Warning("Couldn't bring them back: " + back.Problem); return; }
            var lost = targets.Where(v => v.HasDownload && !(aside.TryGetValue(v.Id, out var a) && _downloads.PutBack(a))).Select(v => v.Id).ToList();
            if (lost.Count > 0) await ForgetFilesAsync(lost);
            if (!_disposed) await LoadAsync();
            _ = _feed.PublishUnseenAsync();
        }, durationMs: 8000);
    }
}
