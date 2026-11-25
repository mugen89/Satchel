using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Satchel.Core;
using Satchel.Models;
using Satchel.Services;

namespace Satchel.ViewModels.Dialogs;

/// <summary>A tag to tick: on, off, or (for several songs) on some of them.</summary>
public sealed partial class TagPick : ObservableObject
{
    public TagPick(string name, bool? state, string note = "")
    {
        Name = name;
        _state = state;
        _note = note;
    }

    public string Name { get; }

    /// <summary>true = on (all of them), false = off (none), null = some of them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOn), nameof(IsSome))]
    private bool? _state;

    /// <summary>"3 of 5" while it's on some of the songs.</summary>
    [ObservableProperty] private string _note;

    public bool IsOn => State == true;
    public bool IsSome => State == null;
}

/// <summary>A song's name, artist and tags (1.5.15). Returns a <see cref="SongEdit"/>.</summary>
public sealed partial class MusicTrackDialogViewModel : DialogViewModel
{
    /// <summary>Its picture (pictures may be off on the Music page).</summary>
    public bool ShowPicture { get; init; } = true;

    private readonly MusicTrack _track;
    private bool _syncing;

    public MusicTrackDialogViewModel(MusicTrack track, string playlists, IEnumerable<string> knownTags)
    {
        _track = track;
        Playlists = playlists;
        _name = track.DisplayTitle;
        _artist = track.DisplayArtist;
        _tags = track.Tags;
        var mine = track.TagList;
        foreach (var t in knownTags.Concat(mine).Distinct(StringComparer.CurrentCultureIgnoreCase)) Picks.Add(new TagPick(t, mine.Contains(t, StringComparer.CurrentCultureIgnoreCase)));
    }

    public MusicTrack Track => _track;
    public override double DialogWidth => 560;

    /// <summary>"In Chill and Focus" — the new name shows in each.</summary>
    public string Playlists { get; }
    public bool HasPlaylists => Playlists.Length > 0;
    public ObservableCollection<TagPick> Picks { get; } = [];
    public bool HasPicks => Picks.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChanged))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChanged))]
    private string _artist;

    [ObservableProperty] private string _tags;

    /// <summary>What YouTube calls it.</summary>
    public string OnYouTube => _track.Artist.Length > 0 ? $"{_track.Title} — {_track.Artist}" : _track.Title;
    public bool IsChanged => Name.Trim() != _track.Title || Artist.Trim() != _track.Artist;

    /// <summary>There's something "Tidy up" would do.</summary>
    public bool CanTidy
    {
        get
        {
            var (title, artist) = MusicNames.Tidy(_track.Title, _track.Artist);
            return title != Name.Trim() || (artist != Artist.Trim() && artist.Length > 0);
        }
    }

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(CanTidy));
    partial void OnArtistChanged(string value) => OnPropertyChanged(nameof(CanTidy));

    /// <summary>A cleaner name than YouTube's, as a suggestion in the boxes.</summary>
    [RelayCommand]
    private void Tidy()
    {
        var (title, artist) = MusicNames.Tidy(_track.Title, _track.Artist);
        Name = title;
        if (artist.Length > 0) Artist = artist;
    }

    /// <summary>YouTube's own name and channel again.</summary>
    [RelayCommand]
    private void UseYouTubes()
    {
        Name = _track.Title;
        Artist = _track.Artist;
    }

    partial void OnTagsChanged(string value)
    {
        if (_syncing) return;
        var list = Note.SplitTags(value).Select(MusicTrack.CleanTag).ToList();
        foreach (var p in Picks) p.State = list.Contains(p.Name, StringComparer.CurrentCultureIgnoreCase);
    }

    [RelayCommand]
    private void ToggleTag(TagPick? pick)
    {
        if (pick == null) return;
        pick.State = !pick.IsOn;
        var list = Note.SplitTags(Tags).Select(MusicTrack.CleanTag).Where(t => t.Length > 0 && !t.Equals(pick.Name, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (pick.IsOn) list.Add(pick.Name);
        _syncing = true;
        Tags = string.Join(", ", list);
        _syncing = false;
    }

    private bool CanSave => !string.IsNullOrWhiteSpace(Name);

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        var name = Name.Trim();
        var artist = Artist.Trim();
        // YouTube's own name isn't a name of your own: it follows YouTube
        Close(new SongEdit(_track.YoutubeId, name == _track.Title.Trim() ? "" : name, artist == _track.Artist.Trim() ? "" : artist, MusicTrack.JoinTags(Note.SplitTags(Tags))));
    }
}

/// <summary>Tags for several songs at once (1.5.15): tick to put a tag on all of them, untick to take it off all. Returns true.</summary>
public sealed partial class MusicTagsDialogViewModel : DialogViewModel
{
    private readonly List<(string YoutubeId, IReadOnlyList<string> Tags)> _songs;

    public MusicTagsDialogViewModel(IEnumerable<MusicTrack> songs, IEnumerable<string> knownTags)
    {
        _songs = songs.GroupBy(t => t.YoutubeId).Select(g => (g.Key, (IReadOnlyList<string>)g.SelectMany(t => t.TagList).Distinct(StringComparer.CurrentCultureIgnoreCase).ToList())).ToList();
        foreach (var name in knownTags.Concat(_songs.SelectMany(s => s.Tags)).Distinct(StringComparer.CurrentCultureIgnoreCase))
        {
            int n = _songs.Count(s => s.Tags.Contains(name, StringComparer.CurrentCultureIgnoreCase));
            Picks.Add(new TagPick(name, n == 0 ? false : n == _songs.Count ? true : null, n > 0 && n < _songs.Count ? $"{n} of {_songs.Count}" : ""));
        }
    }

    public string Heading => _songs.Count == 1 ? "Tags for the song" : $"Tags for {_songs.Count:#,0} songs";
    public override double DialogWidth => 520;
    public ObservableCollection<TagPick> Picks { get; } = [];
    public bool HasPicks => Picks.Count > 0;

    [ObservableProperty] private string _newTags = "";

    /// <summary>Some or none → all of them; all → none.</summary>
    [RelayCommand]
    private void ToggleTag(TagPick? pick)
    {
        if (pick == null) return;
        pick.State = !pick.IsOn;
        pick.Note = "";
    }

    /// <summary>Tags typed in the box join the ticks.</summary>
    [RelayCommand]
    private void AddNew()
    {
        foreach (var t in Note.SplitTags(NewTags).Select(MusicTrack.CleanTag).Where(t => t.Length > 0))
        {
            if (Picks.FirstOrDefault(p => p.Name.Equals(t, StringComparison.CurrentCultureIgnoreCase)) is { } have) { have.State = true; have.Note = ""; }
            else Picks.Add(new TagPick(t, true));
        }
        NewTags = "";
        OnPropertyChanged(nameof(HasPicks));
    }

    [RelayCommand]
    private void Save()
    {
        AddNew();
        Close(true);
    }

    /// <summary>What changed, song by song.</summary>
    public IReadOnlyList<SongEdit> Edits()
    {
        var on = Picks.Where(p => p.IsOn).Select(p => p.Name).ToList();
        var off = Picks.Where(p => p.State == false).Select(p => p.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var edits = new List<SongEdit>();
        foreach (var (id, tags) in _songs)
        {
            var now = MusicTrack.JoinTags(tags.Where(t => !off.Contains(t)).Concat(on));
            if (now != MusicTrack.JoinTags(tags)) edits.Add(new SongEdit(id, Tags: now));
        }
        return edits;
    }
}

/// <summary>Where added songs go: a playlist, or a new one.</summary>
public sealed record MusicTarget(MusicPlaylist? Playlist, string Title, string Color, string Glyph)
{
    public bool IsNew => Playlist == null;
    public override string ToString() => Title;
}

/// <summary>Paste YouTube links to add (1.5.15: a dialog of its own, with the playlist to add to). The work is the page's.</summary>
public sealed partial class MusicAddDialogViewModel(MusicViewModel page) : DialogViewModel
{
    public MusicViewModel Page { get; } = page;
    public override double DialogWidth => 600;
    public override bool CloseOnBackdrop => false;
    public override bool CloseOnEscape => !Page.IsWorking;

    [RelayCommand]
    private void Done()
    {
        if (!Page.IsWorking) Close(true);
    }
}
