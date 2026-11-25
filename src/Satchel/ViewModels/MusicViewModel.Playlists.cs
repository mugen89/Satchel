using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>The Music page's playlists: making, naming, colouring, deleting, refreshing from YouTube, adding links.</summary>
public sealed partial class MusicViewModel
{
    [ObservableProperty] private string _addText = "";
    [ObservableProperty] private bool _isWorking;
    [ObservableProperty] private string _workText = "";

    private MusicAddDialogViewModel? _adding;

    // ----- playlists -----

    [RelayCommand]
    private async Task NewPlaylist()
    {
        var name = await _dialogs.PromptAsync("New playlist", "Collect songs, mixes or ambient videos — anything with a YouTube link.", "", "e.g. Focus", "Create");
        if (string.IsNullOrWhiteSpace(name)) return;
        Open(MusicList.Playlist, await CreatePlaylistAsync(name.Trim()));
    }

    private async Task<MusicPlaylist> CreatePlaylistAsync(string name, string source = "")
    {
        var playlist = new MusicPlaylist
        {
            Name = name, SourceUrl = source, SortOrder = Playlists.Count == 0 ? 0 : Playlists.Max(p => p.SortOrder) + 1, Color = Palettes.Tags[Playlists.Count % 10].Key
        };
        await _store.AddAsync(playlist);
        Playlists.Add(playlist);
        OnPropertyChanged(nameof(HasPlaylists));
        BuildTargets();
        return playlist;
    }

    /// <summary>The playlist a command is about: the one given (its menu in the side panel), else the open one.</summary>
    private MusicPlaylist? Of(MusicPlaylist? playlist) => playlist ?? (IsPlaylist ? Selected : null);

    [RelayCommand]
    private async Task RenamePlaylist(MusicPlaylist? playlist)
    {
        if (Of(playlist) is not { } p) return;
        var name = await _dialogs.PromptAsync("Rename playlist", null, p.Name, "Name", "Rename");
        if (string.IsNullOrWhiteSpace(name) || name.Trim() == p.Name) return;
        p.Name = name.Trim();
        await _store.SaveColumnsAsync(p, [nameof(MusicPlaylist.Name)]);
        OnPropertyChanged(nameof(HeaderTitle));
        BuildTargets();
        Build();
    }

    /// <summary>A colour for a playlist (from its menu: the playlist and the colour).</summary>
    [RelayCommand]
    private async Task SetPlaylistColor(object? args)
    {
        if (args is not object[] { Length: 2 } a || a[0] is not MusicPlaylist p || a[1] is not string color) return;
        p.Color = color;
        await _store.SaveColumnsAsync(p, [nameof(MusicPlaylist.Color)]);
        BuildTargets();
        Build();
    }

    private List<MusicTrack> TracksOf(MusicPlaylist p) => _all.Where(t => t.PlaylistId == p.Id).OrderBy(t => t.SortOrder).ThenBy(t => t.Id).ToList();

    [RelayCommand]
    private void PlayPlaylist(MusicPlaylist? playlist)
    {
        if (Of(playlist) is not { } p || TracksOf(p) is not { Count: > 0 } tracks) return;
        Player.Shuffle = false;
        Player.PlayList(tracks, tracks[0], p.Name);
    }

    [RelayCommand]
    private void ShufflePlaylist(MusicPlaylist? playlist)
    {
        if (Of(playlist) is not { } p || TracksOf(p) is not { Count: > 0 } tracks) return;
        Player.Shuffle = true;
        Player.PlayList(tracks, tracks[Random.Shared.Next(tracks.Count)], p.Name);
    }

    [RelayCommand]
    private void QueuePlaylist(MusicPlaylist? playlist)
    {
        if (Of(playlist) is { } p) Player.AddToQueue(TracksOf(p));
    }

    /// <summary>Tags for every song of a playlist.</summary>
    [RelayCommand]
    private async Task TagPlaylist(MusicPlaylist? playlist)
    {
        if (Of(playlist) is { } p && TracksOf(p) is { Count: > 0 } tracks) await EditTagsAsync(tracks);
    }

    [RelayCommand]
    private void OpenPlaylistOnYouTube(MusicPlaylist? playlist)
    {
        if (Of(playlist) is { SourceUrl.Length: > 0 } p) UiCommands.OpenUrl.Execute(p.SourceUrl);
    }

    public bool CanRefreshFromSource => IsPlaylist && MusicService.PlaylistId(Selected?.SourceUrl) != null;

    /// <summary>A playlist brought in from YouTube: the tracks added there since (or missed last time) join at the end — not the ones you moved or took out.</summary>
    [RelayCommand]
    private async Task RefreshFromSource(MusicPlaylist? playlist)
    {
        if (Of(playlist) is not { } p) return;
        if (MusicService.PlaylistId(p.SourceUrl) is not { } listId) { _toasts.Info("This playlist wasn't brought in from YouTube"); return; }
        if (!_web.IsAvailable) { _toasts.Info("Refreshing needs online features and a connection"); return; }
        IsWorking = true;
        try
        {
            WorkText = "Reading the playlist…";
            var result = await Player.FetchPlaylistAsync(listId, new Progress<int>(n => WorkText = $"Reading the playlist… {n:#,0} tracks"));
            if (result is not { } r) { _toasts.Warning("Couldn't read that playlist (is it still public?)"); return; }
            await MergeAsync(p, r.Tracks);
        }
        finally
        {
            IsWorking = false;
            WorkText = "";
        }
    }

    /// <summary>Adds what a playlist on YouTube has that this one doesn't.</summary>
    private async Task MergeAsync(MusicPlaylist p, List<MusicTrack> tracks)
    {
        var id = p.Id;
        var known = (await _store.RunAsync(db => db.MusicTracks.IgnoreQueryFilters().Where(t => t.PlaylistId == id).Select(t => t.YoutubeId).ToList())).ToHashSet(StringComparer.Ordinal);
        var leftOut = p.LeftOutIds.ToHashSet(StringComparer.Ordinal);
        var missing = tracks.Where(t => known.Add(t.YoutubeId)).ToList();
        var fresh = missing.Where(t => !leftOut.Contains(t.YoutubeId)).ToList();
        int kept = missing.Count - fresh.Count;
        if (fresh.Count > 0) await Player.AddTracksAsync(fresh, p);
        var text = fresh.Count == 0 ? (kept == 0 ? $"Up to date — {tracks.Count:#,0} tracks on YouTube, all here" : "Nothing new") : fresh.Count == 1 ? "1 new track" : $"{fresh.Count:#,0} new tracks";
        if (kept == 0) { _toasts.Show(text, fresh.Count > 0 ? ToastKind.Success : ToastKind.Info); return; }
        // moved to other playlists, or taken out, on purpose
        _toasts.Show($"{text} — {kept:#,0} you moved or took out {(kept == 1 ? "was" : "were")} left out", ToastKind.Info, "Bring them in", async () =>
        {
            p.LeftOut = "";
            await _store.SaveColumnsAsync(p, [nameof(MusicPlaylist.LeftOut)]);
            await MergeAsync(p, tracks);
        }, durationMs: 8000);
    }

    [RelayCommand]
    private async Task DeletePlaylist(MusicPlaylist? playlist)
    {
        if (Of(playlist) is not { } p) return;
        if (!await MayDeleteAsync("Delete playlist?", p.TrackCount == 0 ? $"“{p.Name}” is empty." : $"“{p.Name}” and its {p.TrackCount:#,0} track{(p.TrackCount == 1 ? "" : "s")} will be removed from Satchel.", "Delete")) return;
        var change = await Player.DeletePlaylistAsync(p);
        if (change.IsEmpty) return;
        _toasts.Show($"“{p.Name}” deleted", ToastKind.Info, "Undo", async () => await Player.UndoAsync(change), durationMs: 8000);
    }

    [RelayCommand]
    private async Task ReorderPlaylists(ReorderEventArgs? args)
    {
        int i = 0;
        foreach (var p in Playlists) p.SortOrder = i++;
        await _store.SaveOrderAsync(Playlists, p => p.SortOrder);
        BuildTargets();
        Build();
    }

    // ----- adding -----

    /// <summary>Where pasted songs go: the open playlist first.</summary>
    public ObservableCollection<MusicTarget> AddTargets { get; } = [];
    [ObservableProperty] private MusicTarget? _addTarget;

    private void BuildAddTargets()
    {
        var chosen = AddTarget?.Playlist?.Id;
        AddTargets.Clear();
        foreach (var t in Targets) AddTargets.Add(t);
        AddTarget = AddTargets.FirstOrDefault(t => t.Playlist?.Id == chosen && chosen != null) ?? AddTargets.FirstOrDefault(t => t.Playlist != null && ReferenceEquals(t.Playlist, Selected)) ?? AddTargets.FirstOrDefault();
    }

    [RelayCommand]
    private async Task OpenAdd()
    {
        if (_adding != null) return;
        AddText = "";
        BuildTargets();
        AddTarget = AddTargets.FirstOrDefault(t => t.Playlist != null && ReferenceEquals(t.Playlist, IsPlaylist ? Selected : null)) ?? AddTargets.FirstOrDefault(t => t.Playlist != null) ?? AddTargets.FirstOrDefault();
        _adding = new MusicAddDialogViewModel(this);
        try { await _dialogs.ShowAsync(_adding); }
        finally { _adding = null; }
    }

    /// <summary>One link per line: videos are added to the chosen playlist; a playlist's link brings in the whole list.</summary>
    [RelayCommand]
    private async Task AddLinks()
    {
        var lines = AddText.Split(['\n', '\r', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(l => l.Contains("youtu", StringComparison.OrdinalIgnoreCase) || YouTube.VideoId(l) != null).ToList();
        if (lines.Count == 0) { _toasts.Info("Paste YouTube or YouTube Music links (one per line)"); return; }
        if (!_web.IsAvailable) _toasts.Info("You're offline — tracks are added without titles; they fill in when played.");
        var target = AddTarget;
        IsWorking = true;
        int added = 0, had = 0;
        MusicPlaylist? open = null;
        try
        {
            var singles = new List<string>();
            foreach (var line in lines)
            {
                var videoId = YouTube.VideoId(line);
                var listId = MusicService.PlaylistId(line);
                if (listId != null && (videoId == null || line.Contains("/playlist", StringComparison.OrdinalIgnoreCase)
                                       || await _dialogs.ConfirmAsync("A song in a playlist", "Bring in the whole playlist (every track, in order), or just this song?", "The whole playlist", cancelText: "Just this song")))
                {
                    WorkText = "Reading the playlist…";
                    var progress = new Progress<int>(n => WorkText = $"Reading the playlist… {n:#,0} tracks");
                    var result = await Player.FetchPlaylistAsync(listId, progress);
                    if (result is not { } r || r.Tracks.Count == 0) { _toasts.Warning("Couldn't read that playlist (is it public?)"); continue; }
                    var made = await CreatePlaylistAsync(string.IsNullOrWhiteSpace(r.Title) ? "Imported playlist" : r.Title, line);
                    WorkText = $"Adding {r.Tracks.Count:#,0} tracks…";
                    await Player.AddTracksAsync(r.Tracks, made);
                    added += r.Tracks.Count;
                    open = made;
                    if (r.Partial) _toasts.Info("Part of that playlist couldn't be read — Refresh from YouTube later brings in the rest.");
                }
                else if (videoId != null) singles.Add(videoId);
            }
            if (singles.Count > 0)
            {
                var playlist = target?.Playlist ?? await CreatePlaylistAsync(Playlists.Count == 0 ? "My music" : "New playlist");
                int pid = playlist.Id;
                var existing = (await _store.RunAsync(db => db.MusicTracks.IgnoreQueryFilters().Where(t => t.PlaylistId == pid).Select(t => t.YoutubeId).ToList())).ToHashSet(StringComparer.Ordinal);
                var fresh = new List<MusicTrack>();
                foreach (var id in singles.Distinct())
                {
                    if (!existing.Add(id)) { had++; continue; }
                    WorkText = $"Reading song {fresh.Count + 1:#,0} of {singles.Count:#,0}…";
                    // a song you have already comes with what's known about it
                    fresh.Add(_all.FirstOrDefault(t => t.YoutubeId == id) is { } mine
                        ? new MusicTrack { YoutubeId = id, Title = mine.Title, Artist = mine.Artist, Duration = mine.Duration }
                        : await Player.FetchTrackAsync(id));
                }
                await Player.AddTracksAsync(fresh, playlist);
                added += fresh.Count;
                open ??= playlist;
            }
        }
        finally
        {
            IsWorking = false;
            WorkText = "";
        }
        if (added > 0)
        {
            // the new songs first: the playlist doesn't open empty
            try { await _reading; } catch { /* it opens as it is */ }
            _adding?.Close(true);
            if (open != null && !_disposed) Open(MusicList.Playlist, Playlists.FirstOrDefault(p => p.Id == open.Id) ?? open);
            _toasts.Success((added == 1 ? "1 track added" : $"{added:#,0} tracks added") + (had > 0 ? $" — {had:#,0} {(had == 1 ? "was" : "were")} there already" : ""));
        }
        else if (had > 0) _toasts.Info(had == 1 ? "It's in that playlist already" : "They're in that playlist already");
    }
}
