using System.Collections.ObjectModel;
using System.Linq.Expressions;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Satchel.Controls;
using Satchel.Core;
using Satchel.Data;
using Satchel.Models;
using Satchel.Security;
using Satchel.ViewModels;

namespace Satchel.Services;

/// <summary>
/// The background music player: a queue of YouTube / YouTube Music tracks played by a hidden player that lives in the main
/// window, so music keeps going while you switch pages — and even while Satchel is locked. Its controls are in the top bar,
/// on the Music page, or (1.5.15) in a window of their own (<see cref="MusicWindowService"/>). What's kept about a song
/// (its names, tags, the playlists it's in) is in <c>MusicService.Library.cs</c>.
/// </summary>
public sealed partial class MusicService : ObservableObject
{
    private readonly DataStore _store;
    private readonly SettingsService _settings;
    private readonly ToastService _toasts;
    private readonly WebService _web;
    private readonly PrivacyService _privacy;
    private YouTubePlayer? _player;
    /// <summary>The tracks in playing order. Every entry is an object of its own, so a song may be in it twice.</summary>
    private List<MusicTrack> _queue = [];
    /// <summary>The same entries in the order they were put in: what shuffle off goes back to.</summary>
    private List<MusicTrack> _listOrder = [];
    private int _failuresInRow;
    private readonly DispatcherTimer _sleepTimer;

    public MusicService(DataStore store, SettingsService settings, ToastService toasts, WebService web, PrivacyService privacy, AudiobookService books)
    {
        _store = store;
        _books = books;
        _settings = settings;
        _toasts = toasts;
        _web = web;
        _privacy = privacy;
        _sleepTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _sleepTimer.Tick += (_, _) => OnSleepTick();
        // 1.5.15: a song that's just been hidden (private, or in a private playlist) leaves the queue — its name must not stay on screen.
        _settings.Changed += OnSettingChanged;
        _privacy.VisibilityChanged += OnPrivacyChanged;
        _privacy.ItemChanged += item => { if (item is MusicTrack or MusicPlaylist) OnPrivacyChanged(); };
    }

    /// <summary>The tracks in playing order (shuffled when shuffle is on).</summary>
    public IReadOnlyList<MusicTrack> Queue => _queue;

    /// <summary>The queue changed (other tracks, another order).</summary>
    public event Action? QueueChanged;

    /// <summary>What plays after the current track, nearest first (the first 50).</summary>
    public ObservableCollection<MusicTrack> UpNext { get; } = [];

    [ObservableProperty] private int _queueCount;
    [ObservableProperty] private string _upNextText = "";

    // ----- the player's list (1.5.16) -----

    /// <summary>What the player's list shows: the whole queue, with the songs before the one playing — or only what's up next.</summary>
    [ObservableProperty] private IReadOnlyList<MusicTrack> _playerList = [];
    [ObservableProperty] private string _listTitle = "Up next";
    [ObservableProperty] private string _listText = "";

    /// <summary>The songs before the one playing stay in the player's list.</summary>
    public bool ShowPlayed
    {
        get => _settings.Current.MusicShowPlayed;
        set => _settings.Current.MusicShowPlayed = value;
    }

    /// <summary>Pictures in the player (the top bar, its panel, its own window, the dashboard's and the board's).</summary>
    public bool ShowPictures
    {
        get => _settings.Current.MusicPlayerPictures;
        set => _settings.Current.MusicPlayerPictures = value;
    }

    /// <summary>A row's height in the player's list.</summary>
    public double ListRowHeight => ShowPictures ? 40 : 38;

    private void OnSettingChanged(string name)
    {
        switch (name)
        {
            case nameof(AppSettings.MusicShowPlayed):
                OnPropertyChanged(nameof(ShowPlayed));
                RaiseList();
                break;
            case nameof(AppSettings.MusicPlayerPictures):
                OnPropertyChanged(nameof(ShowPictures));
                OnPropertyChanged(nameof(ListRowHeight));
                break;
        }
    }

    private void RaiseList()
    {
        int at = Index;
        IReadOnlyList<MusicTrack> list = ShowPlayed ? _queue.ToArray() : _queue.Skip(at + 1).Take(50).ToArray();
        // the same entries in the same order: nothing to show anew (the rows follow their songs by themselves)
        if (!list.SequenceEqual(PlayerList, ReferenceEqualityComparer.Instance)) PlayerList = list;
        ListTitle = ShowPlayed ? "Queue" : "Up next";
        double left = _queue.Skip(at + 1).Sum(t => t.Duration);
        ListText = !ShowPlayed ? UpNextText
            : _queue.Count == 0 ? ""
            : (at >= 0 ? $"{at + 1:#,0} of {_queue.Count:#,0}" : _queue.Count == 1 ? "1 song" : $"{_queue.Count:#,0} songs") + (left > 0 ? $" · {LengthText(left)} left" : "");
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTrack), nameof(Title), nameof(Artist), nameof(CurrentTags), nameof(HasArtist))]
    private MusicTrack? _current;

    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private bool _isBuffering;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PositionText), nameof(Progress), nameof(LeftText))]
    private double _position;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DurationText), nameof(Progress), nameof(LeftText))]
    private double _duration;

    [ObservableProperty] private string _sourceName = "";

    public bool HasTrack => Current != null;
    public string Title => Current?.DisplayTitle ?? "";
    public string Artist => Current?.DisplayArtist ?? "";
    public bool HasArtist => Artist.Length > 0;
    public IReadOnlyList<string> CurrentTags => Current?.TagList ?? [];
    public string PositionText => YouTube.FormatTime(Position);
    public string DurationText => YouTube.FormatTime(Duration);
    public string LeftText => Duration > 0 ? "-" + YouTube.FormatTime(Math.Max(0, Duration - Position)) : "";
    public double Progress => Duration > 0 ? Math.Clamp(Position / Duration, 0, 1) : 0;
    public bool HasNext => _queue.Count > 1 || RepeatMode == "one";

    // ----- volume -----

    private bool _isMuted;
    /// <summary>1 normally; less while the sleep timer fades the music out.</summary>
    private double _fade = 1;

    public double Volume
    {
        get => _settings.Current.MusicVolume;
        set
        {
            value = Math.Clamp(Math.Round(value), 0, 100);
            bool wasMuted = _isMuted;
            // moving the slider is asking to hear it
            if (wasMuted && value > 0) _isMuted = false;
            if (Math.Abs(_settings.Current.MusicVolume - value) < 0.01 && wasMuted == _isMuted) return;
            _settings.Current.MusicVolume = value;
            SendVolume();
            RaiseVolume();
        }
    }

    /// <summary>Silent, with the volume kept for when it's turned on again.</summary>
    public bool IsMuted
    {
        get => _isMuted;
        set
        {
            if (_isMuted == value) return;
            _isMuted = value;
            SendVolume();
            RaiseVolume();
        }
    }

    /// <summary>The volume as 0 – 1 (the bars).</summary>
    public double VolumeFraction => Volume / 100;

    [RelayCommand]
    private void SetVolumeFraction(double fraction) => Volume = fraction * 100;

    /// <summary>What's heard: the volume, 0 while muted.</summary>
    public double HeardVolume => _isMuted ? 0 : Volume;
    public string VolumeText => _isMuted ? "Muted" : $"{Volume:0}";
    public string VolumeTip => _isMuted ? "Muted — click to hear it again" : $"Volume {Volume:0} — click to mute, scroll to change it";
    public string VolumeGlyph => HeardVolume <= 0 ? "" : HeardVolume < 34 ? "" : HeardVolume < 67 ? "" : "";

    private void SendVolume() => _player?.SetVolume(HeardVolume * _fade);

    private void RaiseVolume()
    {
        OnPropertyChanged(nameof(Volume));
        OnPropertyChanged(nameof(VolumeFraction));
        OnPropertyChanged(nameof(IsMuted));
        OnPropertyChanged(nameof(HeardVolume));
        OnPropertyChanged(nameof(VolumeText));
        OnPropertyChanged(nameof(VolumeTip));
        OnPropertyChanged(nameof(VolumeGlyph));
    }

    [RelayCommand]
    private void ToggleMute()
    {
        // Muted with the slider at nothing: there'd be nothing to hear when it's turned on again.
        if (_isMuted && Volume < 1) _settings.Current.MusicVolume = 40;
        else if (!_isMuted && Volume < 1) { Volume = 40; return; }
        IsMuted = !IsMuted;
    }

    public void ChangeVolume(double delta) => Volume += delta;

    /// <summary>Changed in YouTube's own controls (the video on the Music page): the sliders follow; nothing is sent back.</summary>
    private void OnPlayerVolume(double volume, bool muted)
    {
        if (_fade < 1) return;
        _isMuted = muted;
        if (volume > 0 || !muted) _settings.Current.MusicVolume = Math.Clamp(Math.Round(volume), 0, 100);
        RaiseVolume();
    }

    // ----- shuffle, repeat, speed -----

    public bool Shuffle
    {
        get => _settings.Current.MusicShuffle;
        set
        {
            if (_settings.Current.MusicShuffle == value) return;
            _settings.Current.MusicShuffle = value;
            OnPropertyChanged();
            Reorder();
        }
    }

    /// <summary>"off", "all" or "one".</summary>
    public string RepeatMode
    {
        get => _settings.Current.MusicRepeat;
        set
        {
            _settings.Current.MusicRepeat = value is "off" or "one" ? value : "all";
            OnPropertyChanged();
            OnPropertyChanged(nameof(RepeatGlyph));
            OnPropertyChanged(nameof(RepeatOn));
            OnPropertyChanged(nameof(RepeatTip));
            OnPropertyChanged(nameof(HasNext));
        }
    }

    public bool RepeatOn => RepeatMode != "off";
    public string RepeatGlyph => RepeatMode == "one" ? "" : "";
    public string RepeatTip => RepeatMode switch { "one" => "Repeating this song — click for no repeat", "all" => "Repeating the whole queue — click to repeat one song", _ => "No repeat — click to repeat the queue" };

    public static IReadOnlyList<double> Speeds { get; } = [0.5, 0.75, 1, 1.25, 1.5, 2];
    public static string SpeedLabel(double s) => s == 1 ? "1×" : $"{s:0.##}×";

    /// <summary>Playback speed (1.5.15). 2.0.0: while a book plays, the book's own speed (kept with the book).</summary>
    public double Speed
    {
        get => PlayingBook is { } book ? BookSpeed(book) : _settings.Current.MusicSpeed;
        set
        {
            if (PlayingBook is { } book)
            {
                book.Speed = Math.Clamp(value, 0.25, 3);
                _ = _books.SaveSpeedAsync(book);
            }
            else _settings.Current.MusicSpeed = Math.Clamp(value, 0.25, 2);
            _player?.SetRate(Speed);
            OnPropertyChanged();
            OnPropertyChanged(nameof(SpeedText));
        }
    }

    public string SpeedText => SpeedLabel(Speed);

    [RelayCommand]
    private void SetSpeed(object? value)
    {
        if (value is double d) Speed = d;
        else if (value is string s && double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p)) Speed = p;
    }

    /// <summary>The main window hands over the hidden player once it's loaded.</summary>
    public void Attach(YouTubePlayer player)
    {
        _player = player;
        player.StateChanged += OnState;
        player.TimeChanged += OnTime;
        player.ErrorOccurred += OnError;
        player.VideoInfo += OnInfo;
        player.VolumeChanged += OnPlayerVolume;
        player.RateChanged += rate =>
        {
            // the speed was changed in YouTube's own menu
            if (PlayingBook is { } book)
            {
                if (Math.Abs(book.Speed - rate) < 0.001) return;
                book.Speed = rate;
                _ = _books.SaveSpeedAsync(book);
            }
            else
            {
                // a book's speed still on its way back from the page (the book just ended) isn't the music's
                if (DateTime.Now - _bookLeft < TimeSpan.FromSeconds(2) || rate < 0.25 || rate > 2) return;
                _settings.Current.MusicSpeed = rate;
            }
            OnPropertyChanged(nameof(Speed));
            OnPropertyChanged(nameof(SpeedText));
        };
        SendVolume();
        if (Speed != 1) player.SetRate(Speed);
    }

    /// <summary>The visible "Show video" surface (Music page) — the same hidden player, shown over a slot on the page.</summary>
    public YouTubePlayer? Player => _player;

    // ----- playing -----

    private int Index => Current == null ? -1 : _queue.IndexOf(Current);

    /// <summary>Plays these tracks, from <paramref name="start"/> (one of them), as the new queue.</summary>
    public void PlayList(IEnumerable<MusicTrack> tracks, MusicTrack? start, string sourceName)
    {
        var entries = new List<MusicTrack>();
        MusicTrack? first = null;
        foreach (var t in tracks)
        {
            if (string.IsNullOrEmpty(t.YoutubeId)) continue;
            var entry = t.Copy();
            entries.Add(entry);
            if (first == null && start != null && ReferenceEquals(t, start)) first = entry;
        }
        if (entries.Count == 0) return;
        LeaveBook();
        SourceName = sourceName;
        _listOrder = entries;
        _queue = [.. entries];
        if (Shuffle)
        {
            var rest = entries.Where(t => !ReferenceEquals(t, first)).ToList();
            Mix(rest);
            _queue = first != null ? [first, .. rest] : rest;
        }
        _failuresInRow = 0;
        PlayEntry(first ?? _queue[0]);
    }

    public void PlayOne(MusicTrack track) => PlayList([track], track, track.DisplayTitle);

    private static void Mix<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Shared.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    /// <summary>Adds tracks after the current one (or starts playing when nothing is).</summary>
    public void PlayNext(IEnumerable<MusicTrack> tracks)
    {
        var list = tracks.Where(t => !string.IsNullOrEmpty(t.YoutubeId)).Select(t => t.Copy()).ToList();
        if (list.Count == 0) return;
        // a book's queue is the book: songs start a queue of their own
        if (Current == null || PlayingBook != null) { PlayList(list, list[0], "Queue"); return; }
        _queue.InsertRange(Index + 1, list);
        _listOrder.InsertRange(_listOrder.IndexOf(Current) + 1, list);
        RaiseQueue();
        _toasts.Success(list.Count == 1 ? "Plays next" : $"{list.Count:#,0} tracks play next");
    }

    /// <summary>Adds tracks at the end of the queue (or starts playing when nothing is).</summary>
    public void AddToQueue(IEnumerable<MusicTrack> tracks)
    {
        var list = tracks.Where(t => !string.IsNullOrEmpty(t.YoutubeId)).Select(t => t.Copy()).ToList();
        if (list.Count == 0) return;
        if (Current == null || PlayingBook != null) { PlayList(list, list[0], "Queue"); return; }
        _queue.AddRange(list);
        _listOrder.AddRange(list);
        RaiseQueue();
        _toasts.Success(list.Count == 1 ? "Added to the queue" : $"{list.Count:#,0} tracks added to the queue");
    }

    private void PlayEntry(MusicTrack entry, double start = 0)
    {
        foreach (var t in _queue) t.IsCurrent = ReferenceEquals(t, entry);
        Current = entry;
        Position = start;
        Duration = entry.Duration;
        IsBuffering = true;
        OnBookEntry(entry, start);
        RaiseQueue();
        if (_player == null) { _toasts.Warning("The music player isn't ready yet"); return; }
        SendVolume();
        // playing before it loads: a file that can't be played says so at once (and stops it)
        IsPlaying = true;
        LoadEntry(entry, start, autoplay: true);
    }

    /// <summary>A song from YouTube, or (2.0.0) a book's file from the disk.</summary>
    private void LoadEntry(MusicTrack entry, double start, bool autoplay)
    {
        if (_player == null) return;
        if (entry.IsBookPart) _player.LoadFile(entry.FilePath, start, autoplay);
        else _player.Load(entry.YoutubeId, start, autoplay);
    }

    [RelayCommand]
    public void PlayPause()
    {
        if (_player == null) return;
        if (Current == null)
        {
            if (_queue.Count > 0) PlayEntry(_queue[0]);
            return;
        }
        if (IsPlaying) _player.Pause();
        else _player.Play();
        IsPlaying = !IsPlaying;
    }

    [RelayCommand]
    public void Next()
    {
        if (BookStep(+1)) return;
        Step(+1);
    }

    [RelayCommand]
    public void Previous()
    {
        if (BookStep(-1)) return;
        if (Position > 4 && Current != null) { _player?.Seek(0); Position = 0; return; }
        Step(-1);
    }

    /// <summary>To the next (or previous) track; past the end the queue starts again, unless it ended by itself with repeat off.</summary>
    private void Step(int delta, bool byItself = false)
    {
        if (_queue.Count == 0) return;
        int next = Index + delta;
        if (PlayingBook != null)
        {
            // a book: in order, and its end is the end
            if (next >= _queue.Count) { FinishBook(); return; }
            PlayEntry(_queue[Math.Max(0, next)]);
            SaveBookPlace();
            return;
        }
        if (next >= _queue.Count)
        {
            if (byItself && RepeatMode == "off") { Stopped(); return; }
            if (Shuffle && _queue.Count > 1)
            {
                // Another order for the next round — not starting with the song that has just been heard.
                var last = Current;
                var again = _queue.ToList();
                Mix(again);
                if (ReferenceEquals(again[0], last)) (again[0], again[^1]) = (again[^1], again[0]);
                _queue = again;
            }
            next = 0;
        }
        if (next < 0) next = _queue.Count - 1;
        PlayEntry(_queue[next]);
    }

    private void Stopped()
    {
        IsPlaying = false;
        IsBuffering = false;
        Position = 0;
    }

    [RelayCommand]
    public void Stop()
    {
        LeaveBook();
        _player?.Halt();
        foreach (var t in _queue) t.IsCurrent = false;
        Current = null;
        _queue = [];
        _listOrder = [];
        IsPlaying = false;
        IsBuffering = false;
        Position = Duration = 0;
        SourceName = "";
        SetSleep("");
        RaiseQueue();
    }

    public void Seek(double seconds)
    {
        if (_player == null || Current == null) return;
        Position = seconds;
        _player.Seek(seconds);
        IsPlaying = true;
    }

    public void SeekFraction(double fraction)
    {
        if (Duration > 0) Seek(Math.Clamp(fraction, 0, 1) * Duration);
    }

    [RelayCommand]
    private void SeekTo(double fraction) => SeekFraction(fraction);

    /// <summary>Forward (or back) by some seconds.</summary>
    public void Skip(double seconds)
    {
        if (Current == null) return;
        double to = Math.Max(0, Position + seconds);
        if (Duration > 1) to = Math.Min(to, Duration - 0.5);
        Seek(to);
    }

    [RelayCommand]
    private void JumpTo(MusicTrack? track)
    {
        if (track == null || !_queue.Contains(track)) return;
        PlayEntry(track);
    }

    [RelayCommand]
    private void RemoveFromQueue(MusicTrack? track)
    {
        if (track != null) RemoveFromQueue([track]);
    }

    /// <summary>Takes entries out of the queue; the one playing goes on to what's left after it.</summary>
    public void RemoveFromQueue(IReadOnlyCollection<MusicTrack> entries)
    {
        var out_ = entries.Where(_queue.Contains).ToHashSet();
        if (out_.Count == 0) return;
        bool current = Current != null && out_.Contains(Current);
        int at = Index;
        var after = current ? _queue.Skip(at + 1).FirstOrDefault(t => !out_.Contains(t)) ?? _queue.FirstOrDefault(t => !out_.Contains(t)) : null;
        _queue.RemoveAll(out_.Contains);
        _listOrder.RemoveAll(out_.Contains);
        if (current)
        {
            if (after == null) { Stop(); return; }
            if (IsPlaying) { PlayEntry(after); return; }
            // paused: it stays paused, on the next one
            foreach (var t in _queue) t.IsCurrent = ReferenceEquals(t, after);
            Current = after;
            Position = 0;
            Duration = after.Duration;
            LoadEntry(after, 0, autoplay: false);
        }
        RaiseQueue();
    }

    /// <summary>Everything after the current track leaves the queue.</summary>
    [RelayCommand]
    private void ClearUpNext()
    {
        if (Current == null) return;
        int at = Index;
        if (at < 0 || at == _queue.Count - 1) return;
        var gone = _queue.Skip(at + 1).ToList();
        _queue.RemoveRange(at + 1, _queue.Count - at - 1);
        _listOrder.RemoveAll(gone.Contains);
        RaiseQueue();
    }

    /// <summary>The queue in another order (dragged on the Music page); the same entries.</summary>
    public void SetQueueOrder(IEnumerable<MusicTrack> order)
    {
        var list = order.Where(_queue.Contains).ToList();
        if (list.Count != _queue.Count) return;
        _queue = list;
        // dragged while not shuffled, that's the order shuffle off goes back to too
        if (!Shuffle) _listOrder = [.. list];
        RaiseQueue();
    }

    [RelayCommand]
    private void ToggleShuffle() => Shuffle = !Shuffle;

    [RelayCommand]
    private void CycleRepeat() => RepeatMode = RepeatMode switch { "all" => "one", "one" => "off", _ => "all" };

    private void Reorder()
    {
        // a book stays in its order
        if (_queue.Count < 2 || PlayingBook != null) return;
        if (Shuffle)
        {
            var rest = _queue.Where(t => !ReferenceEquals(t, Current)).ToList();
            Mix(rest);
            _queue = Current != null ? [Current, .. rest] : rest;
        }
        else _queue = [.. _listOrder];
        RaiseQueue();
    }

    private void RaiseQueue()
    {
        QueueCount = _queue.Count;
        int at = Index;
        for (int i = 0; i < _queue.Count; i++) _queue[i].IsPast = i < at;
        var next = _queue.Skip(at + 1).Take(50).ToList();
        if (!next.SequenceEqual(UpNext))
        {
            UpNext.Clear();
            foreach (var t in next) UpNext.Add(t);
        }
        int left = Math.Max(0, _queue.Count - at - 1);
        double seconds = _queue.Skip(at + 1).Sum(t => t.Duration);
        UpNextText = left == 0 ? "Nothing after this song" : $"{left:#,0} after this song{(seconds > 0 ? " · " + LengthText(seconds) : "")}";
        RaiseList();
        OnPropertyChanged(nameof(HasNext));
        OnPropertyChanged(nameof(Queue));
        QueueChanged?.Invoke();
    }

    /// <summary>"3 h 20 min", "42 min", "50 s".</summary>
    public static string LengthText(double seconds)
    {
        if (seconds <= 0) return "";
        int minutes = (int)Math.Round(seconds / 60);
        if (minutes >= 60) return minutes % 60 == 0 ? $"{minutes / 60:#,0} h" : $"{minutes / 60:#,0} h {minutes % 60} min";
        return minutes >= 1 ? $"{minutes} min" : $"{Math.Round(seconds):0} s";
    }

    // ----- sleep timer (1.5.15) -----

    public static IReadOnlyList<Choice<string>> SleepChoices { get; } =
    [
        new("", "Off"), new("song", "At the end of this song"), new("15", "In 15 minutes"), new("30", "In 30 minutes"), new("45", "In 45 minutes"), new("60", "In an hour"), new("90", "In an hour and a half"),
        new("120", "In two hours")
    ];

    private string _sleepMode = "";
    private DateTime? _sleepAt;

    /// <summary>"" (off), "song", or minutes.</summary>
    public string SleepMode
    {
        get => _sleepMode;
        set => SetSleep(value ?? "");
    }

    public bool IsSleeping => _sleepMode.Length > 0;

    public string SleepText
    {
        get
        {
            if (_sleepMode == "song") return PlayingBook != null ? "Stops after this chapter" : "Stops after this song";
            if (_sleepAt is not { } at) return "";
            double left = Math.Max(0, (at - DateTime.Now).TotalSeconds);
            return left >= 60 ? $"Stops in {Math.Ceiling(left / 60):0} min" : $"Stops in {Math.Ceiling(left):0} s";
        }
    }

    [RelayCommand]
    private void SetSleep(string? mode)
    {
        mode ??= "";
        _sleepMode = mode;
        _sleepAt = double.TryParse(mode, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var minutes) ? DateTime.Now.AddMinutes(minutes) : null;
        if (_sleepAt != null) _sleepTimer.Start();
        else _sleepTimer.Stop();
        if (_fade < 1) { _fade = 1; SendVolume(); }
        RaiseSleep();
    }

    private void RaiseSleep()
    {
        OnPropertyChanged(nameof(SleepMode));
        OnPropertyChanged(nameof(IsSleeping));
        OnPropertyChanged(nameof(SleepText));
    }

    private void OnSleepTick()
    {
        if (_sleepAt is not { } at) { _sleepTimer.Stop(); return; }
        double left = (at - DateTime.Now).TotalSeconds;
        OnPropertyChanged(nameof(SleepText));
        if (left <= 0) { FallAsleep(); return; }
        // the last ten seconds get quieter
        if (left <= 10 && IsPlaying)
        {
            _fade = Math.Clamp(left / 10, 0.05, 1);
            SendVolume();
        }
    }

    private void FallAsleep()
    {
        if (IsPlaying && _player != null)
        {
            _player.Pause();
            IsPlaying = false;
            SaveBookPlace();
            _toasts.Info(PlayingBook != null ? "Sleep timer: the book is paused" : "Sleep timer: the music is paused");
        }
        SetSleep("");
    }

    // ----- player events -----

    private void OnState(int state, double time, double duration)
    {
        switch (state)
        {
            case 0: // ended
                MarkPlayed();
                if (_sleepMode == "song" && PlayingBook != null && Index + 1 < _queue.Count)
                {
                    // the next chapter waits (and Continue starts there)
                    SetSleep("");
                    MoveTo(_queue[Index + 1]);
                    Stopped();
                    SaveBookPlace();
                    _toasts.Info("Sleep timer: the book stopped at the end of the chapter");
                }
                else if (_sleepMode == "song")
                {
                    SetSleep("");
                    Stopped();
                    _toasts.Info("Sleep timer: the music stopped after that song");
                }
                else if (RepeatMode == "one" && PlayingBook == null) _player?.Seek(0);
                else Step(+1, byItself: true);
                break;
            case 1:
                IsPlaying = true;
                IsBuffering = false;
                _failuresInRow = 0;
                break;
            case 2:
                IsPlaying = false;
                IsBuffering = false;
                if (PlayingBook != null && time >= 0) { Position = time; SaveBookPlace(); }
                break;
            case 3:
                IsBuffering = true;
                break;
        }
        // playing: the length is this song's (before that it can still be the last one's)
        if (state == 1) LearnLength(duration);
        else if (duration > 0) Duration = duration;
        if (time >= 0 && state != 0) Position = time;
    }

    private void OnTime(double time, double duration)
    {
        Position = time;
        LearnLength(duration);
        BookTick();
    }

    /// <summary>How long the song is, as the player says: kept for the lists (a song added by its link comes without a length).</summary>
    private void LearnLength(double duration)
    {
        if (duration <= 0) return;
        if (Math.Abs(Duration - duration) > 0.5) Duration = duration;
        if (Current is not { } t || Math.Abs(t.Duration - duration) <= 1) return;
        if (t.IsBookPart) { LearnBookLength(t, duration); return; }
        double length = t.Duration = Math.Round(duration);
        SaveNumbers(t, s => s.SetProperty(x => x.Duration, length));
    }

    private void OnInfo(string id, string title, string author)
    {
        if (Current is not { } t || t.YoutubeId != id) return;
        var changed = new List<string>();
        if ((t.Title.Length == 0 || t.Title == "YouTube track") && title.Length > 0) { t.Title = title; changed.Add(nameof(MusicTrack.Title)); }
        if (t.Artist.Length == 0 && author.Length > 0) { t.Artist = CleanArtist(author); changed.Add(nameof(MusicTrack.Artist)); }
        if (changed.Count == 0) return;
        RaiseCurrent();
        SaveText(t, changed);
    }

    private void RaiseCurrent()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Artist));
        OnPropertyChanged(nameof(HasArtist));
        OnPropertyChanged(nameof(CurrentTags));
    }

    private void OnError(int code)
    {
        if (Current is not { } t) return;
        if (BookError(code)) return;
        _failuresInRow++;
        if (code is 101 or 150 or 152 or 153 && !t.CannotEmbed)
        {
            t.CannotEmbed = true;
            SaveNumbers(t, s => s.SetProperty(x => x.CannotEmbed, true));
        }
        _toasts.Warning($"Skipped “{t.DisplayTitle}” — {YouTubePlayer.ErrorText(code).TrimEnd('.').ToLowerInvariant()}.");
        // A song that can't be played is never repeated, and a queue of them doesn't go round and round.
        if (_failuresInRow >= Math.Min(_queue.Count, 5)) { Stopped(); return; }
        Step(+1, byItself: true);
    }

    private void MarkPlayed()
    {
        if (Current is not { } t) return;
        t.PlayCount++;
        t.LastPlayedAt = DateTime.Now;
        var at = t.LastPlayedAt;
        SaveNumbers(t, s => s.SetProperty(x => x.PlayCount, x => x.PlayCount + 1).SetProperty(x => x.LastPlayedAt, at));
    }

    // ----- what playing learns about a track -----
    // Only what changed is written, never the whole row: the queue's copy may be older than the stored one (it was renamed,
    // tagged or moved meanwhile), and writing all of it back undid that.

    /// <summary>A track's numbers as the player learned them (its length, how often it was played).</summary>
    public event Action<MusicTrack>? TrackPlayed;

    private async void SaveNumbers(MusicTrack t, Expression<Func<SetPropertyCalls<MusicTrack>, SetPropertyCalls<MusicTrack>>> set)
    {
        if (t.Id == 0) return;
        int id = t.Id;
        TrackPlayed?.Invoke(t);
        using var quiet = DataChanges.Quiet();
        try { await _store.RunAsync(db => { db.MusicTracks.IgnoreQueryFilters().Where(x => x.Id == id).ExecuteUpdate(set); }); }
        catch { /* best effort: the music goes on */ }
    }

    private async void SaveText(MusicTrack t, IReadOnlyList<string> columns)
    {
        // Titles are encrypted: only while unlocked (music keeps playing on the lock screen).
        if (t.Id == 0 || !Crypto.IsUnlocked) return;
        TrackPlayed?.Invoke(t);
        int id = t.Id;
        var (title, artist) = (t.Title, t.Artist);
        using var quiet = DataChanges.Quiet();
        try
        {
            await _store.RunAsync(db =>
            {
                var row = db.MusicTracks.IgnoreQueryFilters().AsTracking().FirstOrDefault(x => x.Id == id);
                if (row == null) return;
                if (columns.Contains(nameof(MusicTrack.Title))) row.Title = title;
                if (columns.Contains(nameof(MusicTrack.Artist))) row.Artist = artist;
                db.SaveChanges();
            });
        }
        catch { /* best effort */ }
    }

    // ----- privacy -----

    private async void OnPrivacyChanged()
    {
        try { await DropHiddenAsync(); }
        catch { /* locked meanwhile */ }
    }

    /// <summary>Tracks that can't be seen any more leave the queue; the music stops when that's the one playing.</summary>
    public async Task DropHiddenAsync()
    {
        if (_queue.Count == 0 || _privacy.ShowPrivate || !Crypto.IsUnlocked || PrivacyState.IsTabHidden("Music")) return;
        if (PlayingBook is { } book)
        {
            // 2.0.0: a book that's just been made private stops (its name must not stay on screen)
            int bookId = book.Id;
            if (!await _store.RunAsync(db => db.Audiobooks.Any(b => b.Id == bookId))) Stop();
            return;
        }
        var ids =_queue.Select(t => t.Id).Where(id => id != 0).Distinct().ToList();
        var (all, seen) = await _store.RunAsync(db => (db.MusicTracks.IgnoreQueryFilters().Where(t => ids.Contains(t.Id)).Select(t => t.Id).ToHashSet(),
            db.MusicTracks.Where(t => ids.Contains(t.Id)).Select(t => t.Id).ToHashSet()));
        var hidden = _queue.Where(t => all.Contains(t.Id) && !seen.Contains(t.Id)).ToList();
        if (hidden.Count == 0) return;
        if (Current is { } c && hidden.Contains(c))
        {
            var rest = _queue.Where(t => !hidden.Contains(t)).ToList();
            var listOrder = _listOrder.Where(t => !hidden.Contains(t)).ToList();
            Stop();
            _queue = rest;
            _listOrder = listOrder;
            RaiseQueue();
        }
        else RemoveFromQueue(hidden);
    }

    // ----- adding tracks from links -----

    [GeneratedRegex(@"[?&]list=([A-Za-z0-9_-]{10,})")]
    private static partial Regex ListRegex();

    public static string? PlaylistId(string? url) => url == null ? null : ListRegex().Match(url) is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>Title, channel and thumbnail of a video (oEmbed — no API key).</summary>
    public async Task<MusicTrack> FetchTrackAsync(string videoId)
    {
        var track = new MusicTrack { YoutubeId = videoId, Title = "YouTube track" };
        if (!_web.IsAvailable) return track;
        var json = await _web.GetStringAsync($"https://www.youtube.com/oembed?url={Uri.EscapeDataString(YouTube.WatchUrl(videoId))}&format=json");
        if (json != null)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("title", out var t)) track.Title = t.GetString() ?? track.Title;
                if (doc.RootElement.TryGetProperty("author_name", out var a)) track.Artist = CleanArtist(a.GetString() ?? "");
            }
            catch (JsonException) { }
        }
        track.Thumbnail = await _web.GetImageAsync(YouTube.ThumbnailUrl(videoId), 320);
        return track;
    }

    /// <summary>
    /// Every video of a YouTube (or YouTube Music) playlist, in order — the whole list, read page by page
    /// (<see cref="YouTubePlaylists"/>). <paramref name="progress"/> gets the count read so far.
    /// </summary>
    public async Task<(string Title, List<MusicTrack> Tracks, bool Partial)?> FetchPlaylistAsync(string listId, IProgress<int>? progress = null, CancellationToken ct = default)
    {
        if (!_web.IsAvailable) return null;
        var list = await YouTubePlaylists.FetchAsync(_web, listId, ct, progress);
        if (list == null || list.Items.Count == 0) return null;
        var tracks = list.Items.Select(i => new MusicTrack { YoutubeId = i.Id, Title = i.Title.Length > 0 ? i.Title : "YouTube track", Artist = CleanArtist(i.Author), Duration = i.Duration }).ToList();
        return (list.Title, tracks, list.Partial);
    }

    /// <summary>"Artist - Topic" (YouTube Music auto channels) → "Artist".</summary>
    public static string CleanArtist(string author) =>
        author.EndsWith(" - Topic", StringComparison.OrdinalIgnoreCase) ? author[..^8] : author.Replace("VEVO", "", StringComparison.Ordinal).Trim();
}
