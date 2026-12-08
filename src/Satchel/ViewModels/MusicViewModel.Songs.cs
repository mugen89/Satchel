using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Behaviors;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;
using Satchel.ViewModels.Dialogs;

namespace Satchel.ViewModels;

/// <summary>The Music page's songs (1.5.15): playing, choosing several, names and tags, moving and copying, taking out.</summary>
public sealed partial class MusicViewModel
{
    // ----- playing -----

    /// <summary>The songs listed, in this order, each once.</summary>
    private List<MusicTrack> ShownTracks => Songs.Select(r => r.Track).Distinct().ToList();

    private string ShownName
    {
        get
        {
            if (IsPlaylist) return Selected?.Name ?? "Music";
            var tags = _chosenTags.Where(t => t.Length > 0).ToList();
            return tags.Count > 0 ? "All tracks · " + string.Join(" ", tags.Select(t => "#" + t)) : "All tracks";
        }
    }

    [RelayCommand]
    private void PlayAll()
    {
        var tracks = ShownTracks;
        if (tracks.Count == 0) return;
        Player.Shuffle = false;
        Player.PlayList(tracks, tracks[0], ShownName);
    }

    [RelayCommand]
    private void ShuffleAll()
    {
        var tracks = ShownTracks;
        if (tracks.Count == 0) return;
        Player.Shuffle = true;
        Player.PlayList(tracks, tracks[Random.Shared.Next(tracks.Count)], ShownName);
    }

    /// <summary>A click on a song: plays it — with Ctrl or Shift held, or with songs selected already, it selects.</summary>
    [RelayCommand]
    private void ClickRow(MusicRow? row)
    {
        if (row == null) return;
        var mods = Keyboard.Modifiers;
        if (mods.HasFlag(ModifierKeys.Shift)) SelectTo(row);
        else if (mods.HasFlag(ModifierKeys.Control) || SelectedCount > 0) ToggleSelect(row);
        else PlayRow(row);
    }

    [RelayCommand]
    private void PlayRow(MusicRow? row)
    {
        if (row == null) return;
        var current = Player.Current;
        if (IsQueue)
        {
            if (ReferenceEquals(row.Track, current)) Player.PlayPause();
            else Player.JumpToCommand.Execute(row.Track);
            return;
        }
        // the one playing: pause, or go on (a copy of it in another playlist starts that playlist)
        if (current != null && (current.Id == row.Track.Id && current.Id != 0 || IsAll && current.YoutubeId == row.Track.YoutubeId))
        {
            Player.PlayPause();
            return;
        }
        Player.PlayList(ShownTracks, row.Track, ShownName);
    }

    private void PlayPending()
    {
        if (_playAfterLoad is not int id) return;
        _playAfterLoad = null;
        if (Songs.FirstOrDefault(r => r.Track.Id == id) is { } row && Player.Current?.Id != id) PlayRow(row);
    }

    [RelayCommand]
    private void PlayNext(MusicRow? row) => Player.PlayNext(Chosen(row).Select(r => r.Track));

    [RelayCommand]
    private void AddToQueue(MusicRow? row) => Player.AddToQueue(Chosen(row).Select(r => r.Track));

    /// <summary>Plays the songs selected.</summary>
    [RelayCommand]
    private void PlaySelected()
    {
        var tracks = Selection.Select(r => r.Track).Distinct().ToList();
        if (tracks.Count == 0) return;
        Player.PlayList(tracks, tracks[0], tracks.Count == 1 ? tracks[0].DisplayTitle : $"{tracks.Count:#,0} songs");
        ClearSelection();
    }

    [RelayCommand]
    private void OpenOnYouTube(MusicRow? row)
    {
        if (row != null) UiCommands.OpenUrl.Execute(YouTube.WatchUrl(row.Track.YoutubeId, row.IsCurrent ? Player.Position : 0));
    }

    [RelayCommand]
    private void CopyLink(MusicRow? row)
    {
        if (row != null) UiCommands.CopyText.Execute(YouTube.WatchUrl(row.Track.YoutubeId));
    }

    // ----- choosing several -----

    private MusicRow? _anchor;

    private IEnumerable<MusicRow> Selection => Songs.Where(r => r.IsSelected);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private int _selectedCount;

    [ObservableProperty] private string _selectionText = "";
    public bool HasSelection => SelectedCount > 0;

    partial void OnSelectedCountChanged(int oldValue, int newValue)
    {
        if (oldValue > 0 == newValue > 0) return;
        foreach (var r in _rows.Values) r.IsPicking = newValue > 0;
    }

    /// <summary>The songs a command is about: the ones selected when this is one of them, else just this one (none given: the ones selected).</summary>
    private List<MusicRow> Chosen(MusicRow? row) => row == null || row.IsSelected ? Selection.ToList() : [row];

    private void RaiseSelection()
    {
        // a song that's listed under two tags is one song (in the queue every entry counts)
        var chosen = IsQueue ? Selection.ToList() : Selection.DistinctBy(r => r.Track).ToList();
        SelectedCount = chosen.Count;
        var length = MusicService.LengthText(chosen.Sum(r => r.Track.Duration));
        SelectionText = chosen.Count == 0 ? "" : $"{chosen.Count:#,0} selected{(length.Length > 0 ? " · " + length : "")}";
        OnPropertyChanged(nameof(MoveText));
        OnPropertyChanged(nameof(CopyText));
        OnPropertyChanged(nameof(RemoveText));
    }

    [RelayCommand]
    private void ToggleSelect(MusicRow? row)
    {
        if (row == null) return;
        Choose(row, !row.IsSelected);
        _anchor = row;
        RaiseSelection();
    }

    /// <summary>In groups by tag a song can be listed more than once: its rows are chosen together.</summary>
    private void Choose(MusicRow row, bool on)
    {
        row.IsSelected = on;
        if (IsAll && GroupBy == "tag")
            foreach (var r in Songs.Where(r => ReferenceEquals(r.Track, row.Track))) r.IsSelected = on;
    }

    /// <summary>A song's tick: with Shift held, everything up to it.</summary>
    [RelayCommand]
    private void Tick(MusicRow? row)
    {
        if (row == null) return;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) SelectTo(row);
        else ToggleSelect(row);
    }

    private void SelectTo(MusicRow row)
    {
        var songs = Songs.ToList();
        int to = songs.IndexOf(row), from = _anchor != null ? songs.IndexOf(_anchor) : -1;
        if (from < 0) from = to;
        for (int i = Math.Min(from, to); i <= Math.Max(from, to); i++) Choose(songs[i], true);
        _anchor ??= row;
        RaiseSelection();
    }

    /// <summary>Ctrl+A: everything listed (again: nothing).</summary>
    [RelayCommand]
    public void SelectAll()
    {
        var songs = Songs.ToList();
        bool all = songs.Count > 0 && songs.All(r => r.IsSelected);
        foreach (var r in songs) r.IsSelected = !all;
        RaiseSelection();
    }

    [RelayCommand]
    private void ClearSelection()
    {
        foreach (var r in _rows.Values) r.IsSelected = false;
        _anchor = null;
        RaiseSelection();
    }

    public override bool OnEscape()
    {
        if (!HasSelection) return false;
        ClearSelection();
        return true;
    }

    // ----- names and tags -----

    private string ListsOf(MusicTrack t)
    {
        var names = (_copies.GetValueOrDefault(t.YoutubeId) ?? []).Select(c => Playlists.FirstOrDefault(p => p.Id == c.PlaylistId)?.Name).OfType<string>().Distinct().ToList();
        return names.Count > 1 ? $"It's in {string.Join(", ", names.Take(names.Count - 1))} and {names[^1]} — its name and tags are the same in each." : "";
    }

    /// <summary>A song's name, artist and tags; with several selected, their tags.</summary>
    [RelayCommand]
    private async Task Edit(MusicRow? row)
    {
        var rows = Chosen(row);
        if (rows.Count == 0) return;
        if (rows.Count > 1) { await EditTags(row); return; }
        await EditTrackAsync(rows[0].Track);
    }

    /// <summary>The song that's playing (the now-playing card's pencil).</summary>
    [RelayCommand]
    private async Task EditCurrent()
    {
        // 2.0.0: an audiobook's file: the book's own dialog
        if (Player.PlayingBook is { } book)
        {
            await Books.EnsureLoadedAsync();
            if (Books.All.FirstOrDefault(c => c.Book.Id == book.Id) is { } card) await Books.EditCommand.ExecuteAsync(card);
            return;
        }
        if (Player.Current is { } t) await EditTrackAsync(t);
    }

    private async Task EditTrackAsync(MusicTrack track)
    {
        var dialog = new MusicTrackDialogViewModel(track, ListsOf(track), KnownTags) { ShowPicture = Pictures };
        if (await _dialogs.ShowAsync(dialog) is not SongEdit edit) return;
        if (edit.Title == track.CustomTitle && edit.Artist == track.CustomArtist && edit.Tags == MusicTrack.JoinTags(track.TagList)) return;
        await Player.EditSongsAsync([edit]);
    }

    [RelayCommand]
    private async Task EditTags(MusicRow? row)
    {
        var rows = Chosen(row);
        if (rows.Count == 0) return;
        if (rows.Count == 1) { await EditTrackAsync(rows[0].Track); return; }
        await EditTagsAsync(rows.SelectMany(r => r.Copies));
    }

    private async Task EditTagsAsync(IEnumerable<MusicTrack> tracks)
    {
        var dialog = new MusicTagsDialogViewModel(tracks, KnownTags);
        if (await _dialogs.ShowAsync(dialog) is not true) return;
        var edits = dialog.Edits();
        if (edits.Count == 0) return;
        await ApplyTagsAsync(edits, edits.Count == 1 ? "Tags of 1 song changed" : $"Tags of {edits.Count:#,0} songs changed");
    }

    /// <summary>Writes tags and offers to undo them.</summary>
    private async Task ApplyTagsAsync(IReadOnlyList<SongEdit> edits, string message)
    {
        var before = edits.Select(e => new SongEdit(e.YoutubeId, Tags: _copies.GetValueOrDefault(e.YoutubeId)?.FirstOrDefault()?.Tags ?? "")).ToList();
        await Player.EditSongsAsync(edits);
        _toasts.Show(message, ToastKind.Success, "Undo", async () => await Player.EditSongsAsync(before));
    }

    /// <summary>Songs dropped on a tag in the side panel get it.</summary>
    [RelayCommand]
    private async Task DropOnTag(DropEventArgs? args)
    {
        if (args?.Data is not MusicRow row || args.Target is not MusicTag tag) return;
        var edits = Chosen(row).SelectMany(r => r.Copies).GroupBy(t => t.YoutubeId).Select(g => g.First()).Where(t => !t.TagList.Contains(tag.Name, StringComparer.CurrentCultureIgnoreCase))
            .Select(t => new SongEdit(t.YoutubeId, Tags: MusicTrack.JoinTags(t.TagList.Append(tag.Name)))).ToList();
        if (edits.Count == 0) { _toasts.Info($"Already tagged #{tag.Name}"); return; }
        await ApplyTagsAsync(edits, edits.Count == 1 ? $"Tagged #{tag.Name}" : $"{edits.Count:#,0} songs tagged #{tag.Name}");
    }

    private List<MusicTrack> WithTag(string tag) =>
        _all.Where(t => t.TagList.Contains(tag, StringComparer.CurrentCultureIgnoreCase)).GroupBy(t => t.YoutubeId).Select(g => g.First()).ToList();

    [RelayCommand]
    private void PlayTag(MusicTag? tag)
    {
        if (tag == null) return;
        var tracks = WithTag(tag.Name);
        if (tracks.Count > 0) Player.PlayList(tracks, Player.Shuffle ? tracks[Random.Shared.Next(tracks.Count)] : tracks[0], "#" + tag.Name);
    }

    [RelayCommand]
    private async Task RenameTag(MusicTag? tag)
    {
        if (tag == null || tag.IsNone) return;
        var name = await _dialogs.PromptAsync($"Rename #{tag.Name}", "Every song with this tag gets the new name.", tag.Name, "Tag", "Rename");
        var clean = MusicTrack.CleanTag(name ?? "");
        if (clean.Length == 0 || clean == tag.Name) return;
        var edits = WithTag(tag.Name).Select(t => new SongEdit(t.YoutubeId, Tags: MusicTrack.JoinTags(t.TagList.Select(x => x.Equals(tag.Name, StringComparison.CurrentCultureIgnoreCase) ? clean : x)))).ToList();
        bool open = _chosenTags.Remove(tag.Name);
        if (open) _chosenTags.Add(clean);
        await ApplyTagsAsync(edits, $"#{tag.Name} is #{clean} now");
    }

    /// <summary>Takes a tag off every song (with Undo).</summary>
    [RelayCommand]
    private async Task RemoveTag(MusicTag? tag)
    {
        if (tag == null || tag.IsNone) return;
        var edits = WithTag(tag.Name).Select(t => new SongEdit(t.YoutubeId, Tags: MusicTrack.JoinTags(t.TagList.Where(x => !x.Equals(tag.Name, StringComparison.CurrentCultureIgnoreCase))))).ToList();
        if (!await MayDeleteAsync($"Remove the tag #{tag.Name}?", edits.Count == 1 ? "It's taken off 1 song. The song stays." : $"It's taken off {edits.Count:#,0} songs. The songs stay.", "Remove the tag")) return;
        _chosenTags.Remove(tag.Name);
        await ApplyTagsAsync(edits, edits.Count == 1 ? $"#{tag.Name} taken off 1 song" : $"#{tag.Name} taken off {edits.Count:#,0} songs");
    }

    // ----- moving and copying between playlists -----

    /// <summary>The playlists (and "New playlist…") for the Move and Copy menus.</summary>
    public ObservableCollection<MusicTarget> Targets { get; } = [];

    /// <summary>The song whose menu is open.</summary>
    public MusicRow? MenuRow { get; set; }

    public string MoveText => SelectedCount > 1 ? $"Move {SelectedCount:#,0} songs to" : "Move to";
    public string CopyText => IsQueue ? (SelectedCount > 1 ? $"Add {SelectedCount:#,0} songs to a playlist" : "Add to a playlist") : SelectedCount > 1 ? $"Copy {SelectedCount:#,0} songs to" : "Copy to";

    private void BuildTargets()
    {
        var now = Playlists.Select(p => new MusicTarget(p, p.Name, p.Color, Glyphs.List)).Append(new MusicTarget(null, "New playlist…", "slate", Glyphs.Add)).ToList();
        if (!now.SequenceEqual(Targets))
        {
            Targets.Clear();
            foreach (var t in now) Targets.Add(t);
        }
        BuildAddTargets();
    }

    /// <summary>Full move: out of where they are, to the end of that playlist.</summary>
    [RelayCommand]
    private Task MoveTo(MusicTarget? target) => MoveOrCopyAsync(target, Chosen(MenuRow), copy: false);

    /// <summary>A copy at the end of that playlist; they stay where they are too.</summary>
    [RelayCommand]
    private Task CopyTo(MusicTarget? target) => MoveOrCopyAsync(target, Chosen(MenuRow), copy: true);

    [RelayCommand]
    private Task MoveSelectedTo(MusicTarget? target) => MoveOrCopyAsync(target, Chosen(null), copy: false);

    [RelayCommand]
    private Task CopySelectedTo(MusicTarget? target) => MoveOrCopyAsync(target, Chosen(null), copy: true);

    /// <summary>Songs dropped on a playlist move there; with Ctrl held (or from the queue) they're copied.</summary>
    [RelayCommand]
    private Task DropOnPlaylist(DropEventArgs? args)
    {
        if (args?.Data is not MusicRow row || args.Target is not MusicPlaylist playlist) return Task.CompletedTask;
        bool copy = IsQueue || Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        return MoveOrCopyAsync(new MusicTarget(playlist, playlist.Name, playlist.Color, Glyphs.List), Chosen(row), copy);
    }

    [RelayCommand]
    private void DropOnQueue(DropEventArgs? args)
    {
        if (args?.Data is MusicRow row && !IsQueue) Player.AddToQueue(Chosen(row).Select(r => r.Track));
    }

    private async Task MoveOrCopyAsync(MusicTarget? target, List<MusicRow> rows, bool copy)
    {
        MenuRow = null;
        if (target == null || rows.Count == 0) return;
        if (IsQueue) copy = true;
        var playlist = target.Playlist;
        if (playlist == null)
        {
            var name = await _dialogs.PromptAsync("New playlist", copy ? "The songs are copied into it." : "The songs move into it.", "", "e.g. Focus", copy ? "Create and copy" : "Create and move");
            if (string.IsNullOrWhiteSpace(name)) return;
            playlist = await CreatePlaylistAsync(name.Trim());
        }
        var songs = rows.Select(r => r.Track.YoutubeId).Distinct().Count();
        var what = songs == 1 ? $"“{rows[0].Track.DisplayTitle}”" : $"{songs:#,0} songs";
        MusicChange change;
        if (copy)
        {
            var ids = rows.Select(r => r.Track.Id).Where(_byId.ContainsKey).Distinct().ToList();
            // an entry of the queue whose track is gone (or never was in a playlist) comes as a new one
            var loose = rows.Where(r => !_byId.ContainsKey(r.Track.Id)).Select(r => r.Track).DistinctBy(t => t.YoutubeId).ToList();
            change = await Player.CopyAsync(ids, playlist.Id);
            if (loose.Count > 0) await AddLooseAsync(loose, playlist, change);
        }
        else
        {
            // All tracks: a song leaves every playlist it's in — or, with one playlist chosen (a filter, a group), that one
            var ids = rows.SelectMany(r => IsAll && _playlistFilter != 0 ? r.Copies.Where(c => c.PlaylistId == _playlistFilter) : r.Copies).Select(t => t.Id).Distinct().ToList();
            change = await Player.MoveAsync(ids, playlist.Id);
        }
        ClearSelection();
        if (change.IsEmpty)
        {
            _toasts.Info(songs == 1 ? $"{what} is in {playlist.Name} already" : $"They're all in {playlist.Name} already");
            return;
        }
        var text = copy ? $"{(change.Songs == 1 ? (songs == 1 ? what : "1 song") : $"{change.Songs:#,0} songs")} copied to {playlist.Name}"
            : $"{what} moved to {playlist.Name}";
        if (change.Already > 0) text += copy ? $" — {change.Already:#,0} {(change.Already == 1 ? "was" : "were")} there already" : $" — {change.Already:#,0} of them {(change.Already == 1 ? "was" : "were")} there already";
        _toasts.Show(text, ToastKind.Success, "Undo", async () => await Player.UndoAsync(change));
    }

    private async Task AddLooseAsync(List<MusicTrack> tracks, MusicPlaylist playlist, MusicChange change)
    {
        var have = _all.Where(t => t.PlaylistId == playlist.Id).Select(t => t.YoutubeId).ToHashSet(StringComparer.Ordinal);
        var fresh = tracks.Where(t => have.Add(t.YoutubeId)).Select(t =>
        {
            var copy = t.Copy();
            copy.Id = 0;
            copy.PlayCount = 0;
            copy.LastPlayedAt = null;
            copy.CreatedAt = copy.UpdatedAt = DateTime.Now;
            return copy;
        }).ToList();
        change.Already += tracks.Count - fresh.Count;
        await Player.AddTracksAsync(fresh, playlist);
        change.Added.AddRange(fresh.Select(t => t.Id));
        change.Songs += fresh.Count;
    }

    // ----- taking out -----

    /// <summary>
    /// Asks first (when that's on: the switch at the bottom of the side panel). "Don't ask again" in the window turns it off.
    /// </summary>
    private async Task<bool> MayDeleteAsync(string title, string message, string confirm)
    {
        if (!AskBeforeDeleting) return true;
        var dialog = new ConfirmDialogViewModel(title, message, confirm, "Cancel", danger: true) { DontAskText = "Don't ask again in Music" };
        if (await _dialogs.ShowAsync(dialog) is not true) return false;
        if (dialog.DontAsk) AskBeforeDeleting = false;
        return true;
    }

    public bool AskBeforeDeleting
    {
        get => _settings.Current.MusicConfirmDeletes;
        set
        {
            _settings.Current.MusicConfirmDeletes = value;
            OnPropertyChanged();
        }
    }

    public string RemoveText => IsQueue ? (SelectedCount > 1 ? $"Take {SelectedCount:#,0} out of the queue" : "Take out of the queue")
        : IsAll ? (SelectedCount > 1 ? $"Delete {SelectedCount:#,0} songs" : "Delete from its playlists")
        : SelectedCount > 1 ? $"Remove {SelectedCount:#,0} songs" : "Remove from the playlist";

    /// <summary>Takes songs out: of the queue, of the open playlist, or (All tracks) of every playlist. With Undo.</summary>
    [RelayCommand]
    private async Task Remove(MusicRow? row)
    {
        var rows = Chosen(row);
        if (rows.Count == 0) return;
        if (IsQueue)
        {
            Player.RemoveFromQueue(rows.Select(r => r.Track).ToList());
            ClearSelection();
            return;
        }
        int songs = rows.Select(r => r.Track.YoutubeId).Distinct().Count();
        var ids = rows.SelectMany(r => IsAll && _playlistFilter != 0 ? r.Copies.Where(c => c.PlaylistId == _playlistFilter) : r.Copies).Select(t => t.Id).Distinct().ToList();
        var lists = ids.Select(i => _byId.GetValueOrDefault(i)?.PlaylistId).Distinct().Select(i => Playlists.FirstOrDefault(p => p.Id == i)?.Name).OfType<string>().ToList();
        var from = lists.Count == 1 ? lists[0] : $"{lists.Count} playlists";
        var what = songs == 1 ? $"“{rows[0].Track.DisplayTitle}”" : $"{songs:#,0} songs";
        // one song from its playlist just goes (there's Undo); several, or one from more than one playlist, are asked about
        if ((songs > 1 || lists.Count > 1) && !await MayDeleteAsync(songs == 1 ? "Delete this song?" : $"Delete {songs:#,0} songs?", $"{what} {(songs == 1 ? "goes" : "go")} from {from}.", "Delete")) return;
        var change = await Player.RemoveAsync(ids);
        ClearSelection();
        if (change.IsEmpty) return;
        _toasts.Show(lists.Count == 1 ? $"{what} removed from {from}" : $"{what} removed", ToastKind.Info, "Undo", async () => await Player.UndoAsync(change));
    }

    /// <summary>Private, or not any more: the song in every playlist it's in.</summary>
    [RelayCommand]
    private Task TogglePrivate(MusicRow? row) => row == null ? Task.CompletedTask : PrivacyCommands.Toggle.ExecuteAsync(row.Track);
}
